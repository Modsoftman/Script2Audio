// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Works out how a sound that is made of separate hits, such as knocks, can be stopped without
// cutting one off or starting another.

using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;


// HIT ENDINGS
// The endings that one sound can have. Places are in samples of the mix from the start of the
// sound, and go on through the repeats of a loop. All of this is quick, as the audio of an ending
// is only made once something reads it, so it can be asked whenever the script is laid out. It can
// be used from any thread.
//
class HitEndings {
    // If the next hit was due within this many seconds, the script goes on then, to keep the beat.
    const double LongestBeat = 1;

    // How much of the sound before an ending is made along with it, in seconds of the recipe, when
    // that is changed afterwards, as what does that has to have settled.
    const double LeadIn = 0.5, EchoLeadIn = 3;

    const int MostKept = 64;

    readonly SoundSample sample;
    readonly SynthRecipe recipe;
    readonly List<Synthesizer.FoleyHit> hits;

    // How long the sound is once, in samples of the mix.
    readonly long once;

    readonly ConcurrentDictionary<long, LazyPieces> kept = new();


    // CONSTRUCTOR
    // Use Find.
    //
    HitEndings(SoundSample sample, SynthRecipe recipe, double seconds) {
        this.sample = sample;
        this.recipe = recipe;
        hits = Synthesizer.PlanFoley(recipe);
        once = Math.Max(1, MixLayout.Samples(seconds));
        // This finds how long they ring, which takes a moment the first time.
        foreach(Synthesizer.FoleyHit hit in hits) _ = hit.Ring;
    }


    // FIND
    // Returns null if the sound isn't foley. "seconds" is how long it is, as the sample plays it.
    //
    public static HitEndings Find(SoundSample sample, double seconds) {
        if(SoundSampler.IsFile(sample.Path) || SoundSampler.IsTbd(sample.Path)) return null;
        SynthRecipe recipe = SynthRecipe.Parse(sample.Path);
        return recipe.Hits == SynthRecipe.Foley ? new HitEndings(sample, recipe, seconds) : null;
    }


    // FIND WAIT
    // Returns how many samples after "place", where the sound is stopped, the script goes on: when
    // the next hit was due, if that is soon, or otherwise when the last one has died away.
    //
    public long FindWait(long place) {
        double at = ToRecipe(place), ring = 0, next = double.PositiveInfinity;
        // Before the first hit, there is no beat to keep.
        if(place < once && !hits.Exists(hit => hit.Start < at)) return 0;
        foreach((Synthesizer.FoleyHit hit, double moved) in FindHeard(at)) {
            ring = Math.Max(ring, hit.Start + moved + hit.Ring - at);
        }
        foreach(Synthesizer.FoleyHit hit in hits) {
            if(hit.Start >= at) next = Math.Min(next, hit.Start - at);
            if(sample.Loop) next = Math.Min(next, hit.Start + Period - at);
        }
        next /= sample.Tempo;
        return MixLayout.Samples(next <= LongestBeat ? next : ring / sample.Tempo);
    }


    // FIND LENGTH
    // Returns for at most how many samples the ending at "place" goes on, from a step before that.
    //
    public long FindLength(long place) {
        double at = ToRecipe(place);
        double end = FindHeard(at).Select(h => h.Hit.Start + h.Moved + h.Hit.Seconds - at)
                                  .DefaultIfEmpty(0).Max();
        if(end <= 0) return 0;
        double echoes = VoiceEffect.HasEchoes(sample.Effect) ? EchoLeadIn : 0;
        return MixLayout.Step + MixLayout.Samples(end / sample.Tempo + echoes);
    }


    // GET PIECES
    // Returns the ending at "place", which starts a step before that.
    //
    public IReadOnlyList<SoundPiece> GetPieces(long place) {
        if(sample.Loop) place %= once;
        // Trying out other times shouldn't use more and more memory.
        if(kept.Count >= MostKept) kept.Clear();
        return kept.GetOrAdd(place, _ => new LazyPieces(() => Make(place)));
    }


    // MAKE
    // Returns the samples of that, for two channels.
    //
    byte[] Make(long place) {
        double at = ToRecipe(place), step = MixLayout.ToSeconds(MixLayout.Step) * sample.Tempo;
        bool isChanged = sample.Tempo != 1 || sample.Pitch != 0 || sample.Effect is not null;
        double lead = !isChanged ? 0 : VoiceEffect.HasEchoes(sample.Effect) ? EchoLeadIn : LeadIn;
        short[] samples = Synthesizer.RenderEnding(recipe, FindHeard(at), at - step - lead);
        if(sample.Tempo != 1 || sample.Pitch != 0) {
            samples = TempoChanger.Change(samples, Synthesizer.Channels, MixLayout.Rate,
                                          sample.Tempo, sample.Pitch, isSpeech: false);
        }
        VoiceEffect.Apply(sample.Effect, samples, Synthesizer.Channels, MixLayout.Rate);
        if(VoiceEffect.FindEchoes(sample.Effect, samples, Synthesizer.Channels) is short[] echoes) {
            for(int i = 0; i < echoes.Length && i < samples.Length; i++) {
                echoes[i] = (short)Math.Clamp(echoes[i] + samples[i], short.MinValue,
                                              short.MaxValue);
            }
            samples = echoes;
        }
        int skip = (int)MixLayout.Samples(lead / sample.Tempo) * Synthesizer.Channels;
        return MemoryMarshal.AsBytes(samples.AsSpan(Math.Min(skip, samples.Length))).ToArray();
    }


    // FIND HEARD
    // Returns the hits that started before "at", in seconds of the recipe, and may still be heard,
    // each with how many seconds to move it by. In a loop, those are also from the time before.
    //
    List<(Synthesizer.FoleyHit Hit, double Moved)> FindHeard(double at) {
        var heard = new List<(Synthesizer.FoleyHit, double)>();
        foreach(Synthesizer.FoleyHit hit in hits) {
            if(hit.Start < at) heard.Add((hit, 0));
            if(!sample.Loop) continue;
            for(double moved = -Period; hit.Start + moved + hit.Seconds > at - EchoLeadIn * 2;
                moved -= Period) {
                heard.Add((hit, moved));
            }
        }
        return heard;
    }

    // How many seconds of the recipe it takes to repeat.
    double Period => MixLayout.ToSeconds(once) * sample.Tempo;

    double ToRecipe(long place) {
        return sample.TrimStart +
               MixLayout.ToSeconds(sample.Loop ? place % once : place) * sample.Tempo;
    }


    // LAZY PIECES
    // A single piece that is made when it is first read.
    //
    class LazyPieces(Func<byte[]> make): IReadOnlyList<SoundPiece> {
        readonly Lazy<SoundPiece> piece = new(() => new SoundPiece(make()));

        public int Count => 1;
        public SoundPiece this[int index] => piece.Value;

        public IEnumerator<SoundPiece> GetEnumerator() {
            yield return piece.Value;
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
