// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Finds where the limiter turns down the mix of a script, which entries that is for, and what
// volume each of them would need for it not to happen. This goes through the whole mix, so it is
// done in the background.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;


// LIMIT INFO
// What the limiter does to an entry. It turns it down for Percent of the time that it is heard. At
// a volume of Volume or less, in whole percent, it wouldn't, if nothing else changes. If not
// IsFixable, the rest is too loud even without this entry. IsOnlySounds means that only sounds are
// turned down, to make room, and IsAlone that a sound is only too loud when it is played by itself.
//
public record LimitInfo(double Percent, double Volume, bool IsFixable, bool IsOnlySounds,
                        bool IsAlone);


// LIMIT TARGET
// Something with a volume to change: an entry of the script, a character, a sound, or the options
// of a section or of everything. Volume is its own now, without those that multiply it, and Blocks are
// the indexes of the blocks that it changes.
//
record LimitTarget(TextEntry Entry, double Volume, IReadOnlyList<int> Blocks);


// SOUND ALONE
// A sound of the script as it is when it is played by itself, at Pan. Volume is all of its volumes
// multiplied, and Levels are the entries that those are of, each with its own.
//
record SoundAlone(double Volume, double Pan, ClipAudio Audio, IReadOnlyList<SoundLevel> Levels);

record SoundLevel(TextEntry Entry, double Volume);


// MIX LIMITS
// One search through a mix.
//
class MixLimits {
    // The limiter is heard on both sides, as the player always is.
    const int Channels = 2;

    // Rounding can leave the sum of speech and sounds a hair too loud after the sounds have made
    // room for it. Turning it down by less than this isn't worth telling anyone about.
    internal const float Unchanged = 0.9999f;

    // How many steps to go through at a time, which is a minute. The parts are done side by side,
    // on half of the processors, as the rest of the app needs some too.
    const int PartSteps = 60 * Limiter.StepsPerSecond;
    static ParallelOptions Workers => new() {
        MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 16),
        TaskScheduler          = TaskScheduler.Current,
    };

    // A clip of the mix that is playing, and the part of the step that it is heard in, with its
    // samples there if they are needed.
    class ActiveClip {
        public MixClip Clip;
        public int First, Last;
        public readonly float[] Samples = new float[MixLayout.Step * Channels];
        public readonly List<Tally> Tallies = new();
    }

    // What AddStep works in, so that it doesn't need new memory for every step.
    class Buffers {
        public readonly float[] Mix = new float[MixLayout.Step * Channels];
        public readonly float[] Sounds = new float[MixLayout.Step * Channels];
        public readonly float[] Voices = new float[MixLayout.Step * Channels];
        public readonly float[] Own = new float[MixLayout.Step * Channels];
    }

    // What has been found about a target so far. Most is the most that its samples can be
    // multiplied by. The times are in samples of each channel.
    class Tally {
        public LimitTarget Target;
        public bool IsVoice, IsOver, IsEverythingLowered;
        public long Length, Lowered;
        public double Least = 0, Most = 1;
    }

    // How far from silence each step of the samples of a SoundPiece goes. They are the same ones
    // after most changes to a script.
    static readonly ConditionalWeakTable<SoundPiece, float[]> piecePeaks = new();

    readonly MixLayout layout;
    readonly IReadOnlyList<LimitTarget> targets;
    readonly IReadOnlyList<SoundAlone> sounds;


    // CONSTRUCTOR
    // Is for finding what happens to the targets in the mix, and to the sounds by themselves.
    //
    public MixLimits(MixLayout layout, IReadOnlyList<LimitTarget> targets,
                     IReadOnlyList<SoundAlone> sounds) {
        this.layout = layout;
        this.targets = targets;
        this.sounds = sounds;
    }


    // IS SAME AS
    // Returns whether the other would find just the same.
    //
    public bool IsSameAs(MixLimits other) {
        return targets.Count == other.targets.Count && sounds.Count == other.sounds.Count &&
               sounds.Zip(other.sounds).All(
                   pair => pair.First.Volume == pair.Second.Volume &&
                           pair.First.Pan == pair.Second.Pan &&
                           pair.First.Audio == pair.Second.Audio &&
                           pair.First.Levels.SequenceEqual(pair.Second.Levels)) &&
               targets.Zip(other.targets).All(
                   pair => pair.First.Entry == pair.Second.Entry &&
                           pair.First.Volume == pair.Second.Volume &&
                           pair.First.Blocks.SequenceEqual(pair.Second.Blocks)) &&
               layout.SoundsLike(other.layout);
    }


    // FIND
    // Returns what the limiter does to each of the targets and the sounds that it does anything to.
    // Throws if cancelled.
    //
    public Dictionary<TextEntry, LimitInfo> Find(CancellationToken cancel) {
        var result = new Dictionary<TextEntry, LimitInfo>();
        foreach(Tally tally in Search(cancel).Where(tally => tally.IsOver)) {
            bool isFixable = tally.Most >= tally.Least;
            result[tally.Target.Entry] = new LimitInfo(
                100.0 * tally.Lowered / tally.Length,
                isFixable ? LowerVolume(tally.Target.Volume, tally.Most) : 0, isFixable,
                IsOnlySounds: !tally.IsEverythingLowered, IsAlone: false);
        }
        foreach(SoundAlone sound in sounds) {
            cancel.ThrowIfCancellationRequested();
            if(FindAlone(sound) is not (double percent, double gain)) continue;
            foreach(SoundLevel level in sound.Levels) {
                double volume = LowerVolume(level.Volume, gain);
                // The volume has to be low enough for the mix and for every sound.
                result[level.Entry] = result.TryGetValue(level.Entry, out LimitInfo known)
                    ? known with {
                        Volume = Math.Min(known.Volume, volume),
                        Percent = known.IsAlone ? Math.Max(known.Percent, percent) : known.Percent,
                    }
                    : new LimitInfo(percent, volume, IsFixable: true, IsOnlySounds: true,
                                    IsAlone: true);
            }
        }
        return result;
    }


    // LOWER VOLUME
    // Returns the volume that makes audio which is at "volume" now "gain" times what it is. It is
    // rounded down, so that it is never too high.
    //
    static double LowerVolume(double volume, double gain) {
        return Math.Floor(volume * Loudness.ToVolume(gain) / 100);
    }


    // FIND ALONE
    // Returns for how many percent of the time the limiter turns down the sound by itself, and what
    // it could be multiplied by for that not to happen, or null if it doesn't.
    //
    static (double Percent, double Gain)? FindAlone(SoundAlone sound) {
        IReadOnlyList<float> peaks = sound.Audio.PeaksAt(sound.Pan);
        double level = Loudness.ToGain(sound.Volume);
        double loudest = peaks.DefaultIfEmpty(0).Max() * level;
        if(loudest <= Limiter.Ceiling) return null;
        var limiter = new Limiter();
        limiter.Follow((float)(peaks[0] * level));
        int lowered = 0;
        for(int i = 0; i < peaks.Count; i++) {
            double next = i + 1 < peaks.Count ? peaks[i + 1] * level : 0;
            (float from, float to) = limiter.Follow((float)next);
            if(Math.Min(from, to) < Unchanged) lowered++;
        }
        return (100.0 * lowered / peaks.Count, Limiter.Ceiling / loudest);
    }


    // SEARCH
    // Goes through the mix, as far as it can be too loud, and returns what it finds about each
    // target. Throws if cancelled.
    //
    List<Tally> Search(CancellationToken cancel) {
        bool[] isNeeded = FindLoudSteps(cancel);
        var parts = new List<Tally>[(isNeeded.Length + PartSteps - 1) / PartSteps];
        Parallel.For(0, parts.Length, Workers, part => {
            int first = part * PartSteps, last = Math.Min(first + PartSteps, isNeeded.Length);
            if(isNeeded.AsSpan(first, last - first).Contains(true)) {
                parts[part] = SearchPart(first, last, isNeeded, cancel);
            }
        });
        cancel.ThrowIfCancellationRequested();

        List<Tally> result = null;
        foreach(List<Tally> part in parts.Where(part => part is not null)) {
            if(result is null) {
                result = part;
                continue;
            }
            foreach((Tally total, Tally tally) in result.Zip(part)) {
                total.IsOver |= tally.IsOver;
                total.IsEverythingLowered |= tally.IsEverythingLowered;
                total.Lowered += tally.Lowered;
                total.Least = Math.Max(total.Least, tally.Least);
                total.Most = Math.Min(total.Most, tally.Most);
            }
        }
        return result ?? new List<Tally>();
    }


    // SEARCH PART
    // Does that for the steps from "first" to just before "last". "isNeeded" is whether each step
    // of the mix has to be looked at. Stops early if cancelled, without throwing.
    //
    List<Tally> SearchPart(int first, int last, bool[] isNeeded, CancellationToken cancel) {
        // Clips that are the same can play at different times, or even at once.
        var owners = new Dictionary<MixClip, List<Tally>>(ReferenceEqualityComparer.Instance);
        var tallies = new List<Tally>();
        foreach(LimitTarget target in targets) {
            var tally = new Tally {
                Target  = target,
                IsVoice = target.Entry is VoiceEntry or VoiceOptionsEntry,
            };
            tallies.Add(tally);
            long until = 0;
            foreach(MixClip clip in target.Blocks
                        .Select(block => layout.BlockClips[block])
                        .SelectMany(clip => new[] { clip, clip.Echoes, clip.Ending })
                        .Where(clip => clip is not null).OrderBy(clip => clip.Start)) {
                // A lower volume can't help with what is silent anyway.
                if(clip.MostGain == 0) continue;
                // Where several play at once, the time only counts once.
                tally.Length += Math.Max(0, clip.End - Math.Max(clip.Start, until));
                until = Math.Max(until, clip.End);
                if(!owners.ContainsKey(clip)) owners[clip] = new List<Tally>();
                owners[clip].Add(tally);
            }
        }

        MixRenderer renderer = null;
        var buffers = new Buffers();
        var active = new List<ActiveClip>();
        int next = 0;
        for(int step = first; step < last && !cancel.IsCancellationRequested; step++) {
            long place = (long)step * MixLayout.Step;
            while(next < layout.Clips.Count &&
                  layout.Clips[next].Start < place + MixLayout.Step) {
                MixClip clip = layout.Clips[next++];
                if(clip.End <= place) continue;
                var added = new ActiveClip { Clip = clip };
                if(owners.TryGetValue(clip, out List<Tally> its)) added.Tallies.AddRange(its);
                active.Add(added);
            }
            active.RemoveAll(playing => playing.Clip.End <= place);
            if(!isNeeded[step]) {
                renderer = null;
                continue;
            }
            renderer ??= new MixRenderer(layout, place, Channels);
            renderer.Read();
            bool isAllLowered = renderer.Gain.Least < Unchanged;
            bool isLowered = isAllLowered || renderer.SoundGain.Least < Unchanged &&
                                             active.Exists(playing => !playing.Clip.IsSpeech);
            if(isLowered) AddStep(place, active, isAllLowered, buffers);
        }
        return tallies;
    }


    // FIND LOUD STEPS
    // Returns, for each step of the mix, whether the limiter could turn anything down in it. This
    // is much faster than mixing it, and is usually only so for a small part. Throws if cancelled.
    //
    bool[] FindLoudSteps(CancellationToken cancel) {
        // Everything together can't be louder than if all of its peaks came at once.
        var most = new float[(layout.Length + MixLayout.Step - 1) / MixLayout.Step];
        foreach(MixClip clip in layout.Clips) {
            cancel.ThrowIfCancellationRequested();
            AddPeaks(clip, most);
        }

        // A step can be quieter because of the one after it, and of those before it.
        var result = new bool[most.Length];
        int until = -1;
        for(int i = 0; i < most.Length; i++) {
            if(most[i] > Limiter.Ceiling * Unchanged) {
                until = i + MixRenderer.StepsBefore;
                if(i > 0) result[i - 1] = true;
            }
            result[i] = i <= until;
        }
        return result;
    }


    // ADD PEAKS
    // Adds at least as much to each step of "most" as the clip goes from silence in it.
    //
    static void AddPeaks(MixClip clip, float[] most) {
        float gain = clip.MostGain;
        long place = clip.Start, pieceStart = clip.Start, step = -1;
        float highest = 0;
        foreach(SoundPiece piece in clip.Pieces) {
            int length = piece.Samples.Length / sizeof(short) / clip.Channels;
            if(length == 0) continue;
            float[] peaks = piecePeaks.GetValue(
                piece, it => FindPeaks(it.Samples.Span, MixLayout.Step * clip.Channels));
            long pieceEnd = piece.Times is int times ? pieceStart + (long)length * times
                                                     : long.MaxValue;
            long end = Math.Min(clip.End, pieceEnd);
            while(place < end) {
                if(place / MixLayout.Step != step) {
                    if(step >= 0) most[step] += highest * gain;
                    (step, highest) = (place / MixLayout.Step, 0);
                }
                int from = (int)((place - pieceStart) % length);
                highest = Math.Max(highest, peaks[from / MixLayout.Step]);
                // The steps of the piece hardly ever start along with those of the mix.
                place += Math.Min(Math.Min(MixLayout.Step - place % MixLayout.Step, length - from),
                                  MixLayout.Step - from % MixLayout.Step);
            }
            pieceStart = pieceEnd;
            if(place >= clip.End) break;
        }
        if(step >= 0) most[step] += highest * gain;
    }


    // FIND PEAKS
    // Returns how far from silence each "size" of the 16-bit samples go.
    //
    static float[] FindPeaks(ReadOnlySpan<byte> bytes, int size) {
        ReadOnlySpan<short> samples = MemoryMarshal.Cast<byte, short>(bytes);
        var peaks = new float[(samples.Length + size - 1) / size];
        for(int i = 0; i < peaks.Length; i++) {
            ReadOnlySpan<short> step = samples[(i * size)..];
            int low = 0, high = 0;
            foreach(short sample in step[..Math.Min(size, step.Length)]) {
                low = Math.Min(low, sample);
                high = Math.Max(high, sample);
            }
            peaks[i] = Math.Max(-low, high);
        }
        return peaks;
    }


    // ADD STEP
    // Adds what happens in the step at "place", where the limiter turns something down, to what is
    // known. "active" is what plays in it, and "isAllLowered" is whether more than the sounds is
    // turned down. "buffers" is to work in.
    //
    static void AddStep(long place, List<ActiveClip> active, bool isAllLowered, Buffers buffers) {
        // All of it together, as it is, and with the sounds as low as they go to make room.
        float[] mix = buffers.Mix, sounds = buffers.Sounds, voices = buffers.Voices;
        Array.Clear(mix);
        Array.Clear(sounds);
        foreach(ActiveClip playing in active) {
            playing.First = (int)Math.Max(0, playing.Clip.Start - place);
            playing.Last = (int)Math.Min(MixLayout.Step, playing.Clip.End - place);
            Array.Clear(playing.Samples);
            playing.Clip.AddTo(playing.Samples, Channels, place);
            float[] into = playing.Clip.IsSpeech ? mix : sounds;
            for(int i = 0; i < into.Length; i++) into[i] += playing.Samples[i];
        }
        float loudest = 0;
        foreach(float sample in sounds) loudest = Math.Max(loudest, Math.Abs(sample));
        float least = Limiter.FindLeastSoundGain(loudest);
        for(int i = 0; i < mix.Length; i++) {
            voices[i] = mix[i] + sounds[i] * least;
            mix[i] += sounds[i];
        }

        foreach(Tally tally in active.SelectMany(playing => playing.Tallies).Distinct()) {
            List<ActiveClip> own = active.Where(p => p.Tallies.Contains(tally)).ToList();
            // A character isn't turned down when only the sounds are.
            if(isAllLowered || !tally.IsVoice) {
                tally.Lowered += own.Max(p => p.Last) - own.Min(p => p.First);
                tally.IsEverythingLowered |= isAllLowered;
            }
            float[] all = tally.IsVoice ? voices : mix, its = own[0].Samples;
            if(own.Count > 1) {
                its = buffers.Own;
                Array.Clear(its);
                foreach(ActiveClip playing in own) {
                    for(int i = 0; i < its.Length; i++) its[i] += playing.Samples[i];
                }
            }
            foreach(ActiveClip playing in own) {
                for(int i = playing.First * Channels; i < playing.Last * Channels; i++) {
                    float rest = all[i] - its[i];
                    // If neither is too loud, nor is anything between them.
                    if(Math.Abs(all[i]) <= Limiter.Ceiling &&
                       Math.Abs(rest) <= Limiter.Ceiling) continue;
                    AddSample(tally, rest, its[i], all[i]);
                }
            }
        }
    }


    // ADD SAMPLE
    // Finds what "its", a sample of what "tally" is about, can be multiplied by without being too
    // loud along with "rest", the others at the same time. "sum" is what they come to now.
    //
    static void AddSample(Tally tally, float rest, float its, float sum) {
        const float ceiling = Limiter.Ceiling;
        if(Math.Abs(sum) > ceiling) tally.IsOver = true;
        if(its == 0) {
            if(Math.Abs(rest) > ceiling) tally.Most = -1;
            return;
        }
        double up = ((double)ceiling - rest) / its, down = (-(double)ceiling - rest) / its;
        tally.Most = Math.Min(tally.Most, Math.Max(up, down));
        tally.Least = Math.Max(tally.Least, Math.Min(up, down));
    }
}
