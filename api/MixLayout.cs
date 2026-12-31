// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Works out when everything in a script starts and ends, as docs/SCRIPT_FORMAT.md describes. This
// takes next to no time once the speech and the sounds have been decoded, so it can be done again
// after every change to the script. MixRenderer then makes audio of any part of it.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using NAudio.Wave;


// MIX PART
// Where one block of a script is in its mix, in seconds. It begins at Start, which is before any
// delay that it has, and the script goes on at Next. SoundEnd is when the sound that it starts
// ends or is stopped, which can be long after Next, or null if it doesn't start one.
//
public record MixPart(double Start, double Next, double? SoundEnd) {
    // When the sound that it starts is first heard, which is after Start if it has a delay.
    public double SoundStart { get; init; } = Start;

    // How the sound that it starts goes on, or null if it doesn't start one.
    public SoundRun Run { get; init; }
}


// SOUND RUN
// How a sound that has been started goes through what it plays, the file or the recipe at "Path",
// from "TrimStart" seconds into that on, "Tempo" times faster. "Repeat" is how many seconds of
// audio it takes to start again, or null if it doesn't loop, and "Offset" how many had already gone
// by when it started, which is for a loop that carries on another.
//
public record SoundRun(string Path, double TrimStart, double Tempo, double? Repeat,
                       double Offset = 0) {
    // PLACE AT
    // Returns how many seconds into the file or the recipe it is, "played" seconds after it was
    // started.
    //
    public double PlaceAt(double played) {
        double heard = Offset + played;
        if(Repeat > 0) heard %= Repeat.Value;
        return TrimStart + heard * Tempo;
    }
}


// MIX CHAPTER
// One chapter of a script in its mix, from Start to End, in samples of each channel. Number is 1
// for the first. What comes before that, if there is anything, is another one, with the number 0.
//
public record MixChapter(int Number, string Title, long Start, long End);


// CLIP AUDIO
// Some speech or a sound that has been decoded, at the rate of the mix.
//
public class ClipAudio {
    // Anything below -50 decibels is the silence that TaskAGI ends its speech with.
    const double Quiet = 0.00316 * short.MaxValue;

    const int MostQueues = 16;

    // The sound laid out for each way that it has been played, so that its samples aren't copied
    // again each time that the script is laid out.
    readonly Dictionary<(bool, double?, long, bool, bool), SoundQueue> queues = new();

    readonly byte[] wav;
    readonly Lazy<ClipLoudness> measured;
    float[] peaks;

    // How loud it is, as it was decoded. Measuring a long sound takes a while, which the first to
    // ask for this waits for. It can be asked from any thread.
    public ClipLoudness Measured => measured.Value;

    // For a sound, how far from silence each step of the limiter goes, before any volume. These are
    // found along with Measured.
    internal IReadOnlyList<float> Peaks {
        get {
            _ = measured.Value;
            return peaks;
        }
    }

    // For speech, all of its samples, how many there are of each channel, and how many of those
    // come before the silence at its end.
    internal IReadOnlyList<SoundPiece> Pieces { get; }
    internal int Channels { get; }
    internal long Length { get; }
    internal long SpokenLength { get; private init; }

    // For speech, its samples without any effect, as an effect can hide where the words are.
    internal byte[] Plain { get; private init; }

    // Only the echoes that its effect has, from when it starts, or null if there are none or if it
    // is a sound that repeats, which has them in it. They go on after it, but nothing waits for
    // them, so they have to be apart.
    internal ClipAudio Echoes { get; private init; }

    // For a sound that is hit, what it takes to stop it without cutting off a hit, or null.
    internal HitEndings Endings { get; private init; }

    // Whether it is a sound that is still to be found, which is silent.
    internal bool IsTbd { get; private init; }

    // For a sound, what was decoded.
    SoundSample Sample { get; init; }

    // For a sound, how many seconds it takes, once.
    internal double SoundSeconds { get; private init; }


    // PEAKS AT
    // Returns Peaks as they are at "pan". Unless that is the middle, this goes through the sound.
    //
    internal IReadOnlyList<float> PeaksAt(double pan) {
        if(pan == 0) return Peaks;
        using var reader = new WaveFileReader(new MemoryStream(wav));
        int channels = reader.WaveFormat.Channels;
        Panning panning = Panning.Find(pan, channels);
        var buffer = new byte[MixLayout.Step * reader.WaveFormat.BlockAlign];
        var mix = new float[MixLayout.Step * 2];
        var found = new List<float>();
        int count;
        while((count = reader.Read(buffer, 0, buffer.Length)) > 0) {
            ReadOnlySpan<short> samples = MemoryMarshal.Cast<byte, short>(buffer.AsSpan(0, count));
            Span<float> step = mix.AsSpan(0, samples.Length / channels * 2);
            step.Clear();
            panning.Add(step, samples, channels, 1f / short.MaxValue);
            float peak = 0;
            foreach(float sample in step) peak = Math.Max(peak, Math.Abs(sample));
            found.Add(peak);
        }
        return found;
    }


    // CONSTRUCTOR
    // Is for speech if "samples", which are 16-bit, isn't null, and otherwise for "wav", a sound.
    //
    ClipAudio(byte[] wav, byte[] samples, int channels) {
        this.wav = wav;
        measured = new Lazy<ClipLoudness>(Measure);
        if(samples is null) return;
        Pieces = [new SoundPiece(samples)];
        Channels = channels;
        Length = samples.Length / sizeof(short) / channels;
    }


    // LOAD SPEECH
    // Decodes an MP3, and makes it "tempo" times faster and "pitch" semitones higher, with
    // "effect", which may be null. Throws if it can't be used.
    //
    public static ClipAudio LoadSpeech(byte[] speech, double tempo = 1, double pitch = 0,
                                       string effect = null) {
        byte[] wav = SoundSampler.LoadMp3(
            speech, new SoundSample(null, 100, Loop: false, Seconds: null), MixLayout.Rate);
        using var reader = new WaveFileReader(new MemoryStream(wav));
        var samples = new byte[reader.Length];
        reader.ReadExactly(samples);
        int channels = reader.WaveFormat.Channels;
        if(tempo != 1 || pitch != 0) {
            short[] changed = TempoChanger.Change(MemoryMarshal.Cast<byte, short>(samples),
                                                  channels, MixLayout.Rate, tempo, pitch);
            samples = MemoryMarshal.AsBytes(changed.AsSpan()).ToArray();
        }
        // An effect can make the last sounds so quiet that they would count as silence, so this
        // finds where the speech ends first. A dialog must never move because of its effect.
        byte[] plain = effect is null ? samples : (byte[])samples.Clone();
        long spoken = FindEnd(samples, channels);
        VoiceEffect.Apply(effect, MemoryMarshal.Cast<byte, short>(samples.AsSpan()), channels,
                          MixLayout.Rate);
        return new ClipAudio(null, samples, channels) {
            SpokenLength = spoken,
            Plain        = plain,
            Echoes       = FindEchoes(effect, samples, channels),
        };
    }


    // LOAD SOUND
    // Decodes the sound's file, trimmed, at its tempo and pitch, with its effect, and ready to
    // repeat if it loops. Its volume and its seconds don't matter here. "sounds" is as for
    // SoundSampler.Load. Throws if the file can't be used.
    //
    public static ClipAudio LoadSound(SoundSample sample, SoundCache sounds = null) {
        byte[] wav = SoundSampler.Load(sample, MixLayout.Rate, sounds);
        ClipAudio echoes = null;
        if(!sample.Loop && VoiceEffect.HasEchoes(sample.Effect)) {
            using var reader = new WaveFileReader(new MemoryStream(wav));
            var samples = new byte[reader.Length];
            reader.ReadExactly(samples);
            echoes = FindEchoes(sample.Effect, samples, reader.WaveFormat.Channels);
        }
        double seconds = SoundSampler.FindSeconds(wav);
        return new ClipAudio(wav, null, 0) {
            Sample       = sample,
            Echoes       = echoes,
            Endings      = HitEndings.Find(sample, seconds),
            IsTbd        = SoundSampler.IsTbd(sample.Path),
            SoundSeconds = seconds,
        };
    }


    // FIND ECHOES
    // Does what VoiceEffect.FindEchoes does.
    //
    static ClipAudio FindEchoes(string effect, byte[] samples, int channels) {
        short[] echoes = VoiceEffect.FindEchoes(
            effect, MemoryMarshal.Cast<byte, short>(samples.AsSpan()), channels);
        return echoes is null ? null
            : new ClipAudio(null, MemoryMarshal.AsBytes(echoes.AsSpan()).ToArray(), 2);
    }


    // IS SAME BUT FOR EFFECT
    // Returns whether this and "other", which are sounds, only differ in their effects, if at all.
    // Then the same place in both is the same moment of the sound, as an effect takes no time.
    //
    internal bool IsSameButForEffect(ClipAudio other) {
        return this == other ||
               Sample with { Effect = null } == other.Sample with { Effect = null };
    }


    // GET QUEUE
    // Returns the sound laid out to play. The parameters are as for SoundQueue.
    //
    internal SoundQueue GetQueue(bool loop, double? seconds, long start, bool fadeIn,
                                 bool fadeOut) {
        var key = (loop, seconds, start, fadeIn, fadeOut);
        if(!queues.TryGetValue(key, out SoundQueue queue)) {
            // Trying out lengths and times shouldn't use more and more memory.
            if(queues.Count >= MostQueues) queues.Clear();
            queues[key] = queue = new SoundQueue(wav, loop, seconds, start, fadeIn, fadeOut);
        }
        return queue;
    }


    // MEASURE
    // Returns how loud all of it is, and finds the peaks of a sound.
    //
    ClipLoudness Measure() {
        if(wav is null) {
            ReadOnlySpan<short> spoken = MemoryMarshal.Cast<byte, short>(Pieces[0].Samples.Span);
            var speech = new LoudnessMeter(Echoes is null ? Channels : 2);
            if(Echoes is null) {
                speech.Add(spoken);
                return speech.Measure();
            }
            // With some effects, part of the voice itself is along with the echoes.
            ReadOnlySpan<short> echoes =
                MemoryMarshal.Cast<byte, short>(Echoes.Pieces[0].Samples.Span);
            var both = new float[Length * 2];
            for(int i = 0; i < both.Length; i++) {
                float voice = spoken[i / 2 * Channels + i % 2 * (Channels - 1)];
                both[i] = (voice + (i < echoes.Length ? echoes[i] : 0)) / 32768;
            }
            speech.Add(both);
            return speech.Measure();
        }
        using var reader = new WaveFileReader(new MemoryStream(wav));
        var meter = new LoudnessMeter(reader.WaveFormat.Channels);
        var buffer = new byte[MixLayout.Step * reader.WaveFormat.BlockAlign];
        var found = new List<float>();
        int count;
        while((count = reader.Read(buffer, 0, buffer.Length)) > 0) {
            ReadOnlySpan<short> samples = MemoryMarshal.Cast<byte, short>(buffer.AsSpan(0, count));
            meter.Add(samples);
            int peak = 0;
            foreach(short sample in samples) peak = Math.Max(peak, Math.Abs((int)sample));
            found.Add((float)peak / short.MaxValue);
        }
        peaks = found.ToArray();
        return meter.Measure();
    }


    // FIND END
    // Returns how long some speech is without the silence after it. The bytes are 16-bit samples.
    //
    static long FindEnd(byte[] bytes, int channels) {
        ReadOnlySpan<short> samples = MemoryMarshal.Cast<byte, short>(bytes);
        int last = samples.Length - 1;
        while(last >= 0 && Math.Abs((int)samples[last]) < Quiet) last--;
        return last < 0 ? 0 : last / channels + 1;
    }
}


// MIX CLIP
// Some speech or a sound, at its place in the mix. The places and lengths are counted in samples
// of each channel. Pieces are its samples, and Gain is what to multiply them by, except where Ramp
// changes that. It stops at End, even if there is more of it. Two are equal if they sound the same.
//
record MixClip {
    public IReadOnlyList<SoundPiece> Pieces { get; set; }
    public int Channels { get; init; }
    public float Gain { get; init; }
    public Ramp Ramp { get; set; }
    public long Start { get; init; }
    public long End { get; set; }

    // Where it is, from -100, the left, to 100, the right. A loop that carries on one that was
    // somewhere else goes there evenly from PanFrom, which takes the first PanLength samples of it.
    public double Pan { get; init; }
    public double PanFrom { get; init; }
    public long PanLength { get; init; }

    // A loop that carries on one with another effect starts as that, and becomes itself evenly over
    // the first BlendLength samples of it. BlendAudio is what the other one was made from, and
    // BlendPieces is that from the same place on. All of this is only there for such a loop.
    public ClipAudio BlendAudio { get; init; }
    public IReadOnlyList<SoundPiece> BlendPieces { get; init; }
    public long BlendLength { get; set; }

    // What it sounds like where it ends. If it has no length, that is still what came before it.
    public ClipAudio LastHeard => End > Start ? Audio : BlendAudio ?? Audio;

    public bool IsPanned => Pan != 0 || PanLength > 0;

    // At least the most that any of it is multiplied by. If this is 0, all of it is silent. On its
    // way from one pan to another, nothing is louder than at one of the two.
    public float MostGain => Math.Max(Gain, Ramp?.Most ?? 0) *
        (!IsPanned ? 1 : Math.Max(Panning.Find(Pan, Channels).Most,
                                  PanLength > 0 ? Panning.Find(PanFrom, Channels).Most : 0));

    // Whether it was stopped early, so that it has to fade.
    public bool IsCut { get; set; }

    public bool IsSpeech { get; init; }

    // Another clip with only the echoes of this one, or null if it has none. That has no pan, as a
    // room is on both sides of whoever is in it, and it ends later than this.
    public MixClip Echoes { get; init; }

    // Another clip with what still rings of the last hit once this has been stopped, or null. It
    // fades in as this fades out, and they are the same until then.
    public MixClip Ending { get; set; }

    // For speech, ClipAudio.Plain.
    public byte[] Plain { get; init; }

    // For a sound, what it was made from, so that a loop that follows on can join it: its audio,
    // how it loops, how far into the sound it began, and whether it joined one before it.
    public ClipAudio Audio { get; init; }
    public bool Loop { get; init; }
    public double? LoopSeconds { get; init; }
    public long Offset { get; init; }
    public bool Joins { get; init; }


    // GAIN AT
    // Returns what to multiply the sample at "position" by, before any fade for a cut.
    //
    public float GainAt(long position) => Ramp?.At(position) ?? Gain;

    public double PanAt(long position) {
        if(position >= Start + PanLength) return Pan;
        return PanFrom + (Pan - PanFrom) * (position - Start) / PanLength;
    }


    // ADD TO
    // Adds the part of the clip that is heard from "position" on. One channel is heard on both
    // sides.
    //
    public void AddTo(Span<float> mix, int channels, long position) {
        if(BlendLength > 0) AddPieces(BlendPieces, mix, channels, position, isLeaving: true);
        AddPieces(Pieces, mix, channels, position, isLeaving: false);
    }


    // ADD PIECES
    // Does the same with only "pieces", which are Pieces or, if "isLeaving", BlendPieces. While the
    // two blend, they add up to the whole gain, as they are the same sound at the same moment.
    //
    void AddPieces(IReadOnlyList<SoundPiece> pieces, Span<float> mix, int channels, long position,
                   bool isLeaving) {
        long blendEnd = Start + BlendLength;
        long first = Math.Max(position, Start);
        long last = Math.Min(position + mix.Length / channels,
                             isLeaving ? Math.Min(blendEnd, End) : End);
        long pieceStart = Start, panEnd = Start + PanLength;
        // With one channel, there are no sides to choose from.
        bool isPanned = IsPanned && channels == 2;
        Panning settled = isPanned ? Panning.Find(Pan, Channels) : default;
        foreach(SoundPiece piece in pieces) {
            if(first >= last) return;
            ReadOnlySpan<short> samples = MemoryMarshal.Cast<byte, short>(piece.Samples.Span);
            int length = samples.Length / Channels;
            long pieceEnd = piece.Times is int times ? pieceStart + (long)length * times
                                                     : long.MaxValue;
            while(first < Math.Min(last, pieceEnd)) {
                // This goes as far as the piece does before it repeats, and as the gain stays the
                // same, or otherwise by one sample.
                int from = (int)((first - pieceStart) % length);
                long end = Math.Min(Math.Min(last, pieceEnd), first + length - from);
                if(IsCut) end = Math.Min(end, End - MixLayout.Step + 1);
                if(Ramp is not null) end = Math.Min(end, Ramp.SteadyUntil(first));
                bool isMoving = isPanned && first < panEnd;
                if(isMoving || first < blendEnd) end = first;
                float gain = GainAt(first);
                if(first < blendEnd) {
                    float part = (float)(first - Start) / BlendLength;
                    gain *= isLeaving ? 1 - part : part;
                }
                if(end <= first) {
                    end = first + 1;
                    if(IsCut) gain *= Math.Min(1, (float)(End - first) / MixLayout.Step);
                }
                int count = (int)(end - first);
                Span<float> to = mix.Slice((int)(first - position) * channels, count * channels);
                ReadOnlySpan<short> some = samples.Slice(from * Channels, count * Channels);
                if(isPanned) {
                    Panning panning = isMoving ? Panning.Find(PanAt(first), Channels) : settled;
                    panning.Add(to, some, Channels, gain);
                } else {
                    AddSamples(to, channels, some, gain);
                }
                first = end;
            }
            pieceStart = pieceEnd;
        }
    }


    // ADD SAMPLES
    // Adds all of the samples to "mix", which is as long. Every moment of every mix goes through
    // this, so the usual cases are kept simple.
    //
    void AddSamples(Span<float> mix, int channels, ReadOnlySpan<short> samples, float gain) {
        if(Channels == channels) {
            for(int i = 0; i < mix.Length && i < samples.Length; i++) mix[i] += samples[i] * gain;
            return;
        }
        for(int i = 0, to = 0; to < mix.Length; i += Channels) {
            for(int c = 0; c < channels; c++) {
                mix[to++] += samples[i + Math.Min(c, Channels - 1)] * gain;
            }
        }
    }
}


// MIX LAYOUT
// Where everything in a script is in its mix. It never changes once it is made, so any thread can
// use it.
//
public class MixLayout {
    // TaskAGI's library voices have this rate, so that most speech doesn't have to be converted.
    public const int Rate = 48000;

    // The mix is made in the steps of the limiter, a hundredth of a second, which is also how long
    // a sound that is stopped takes to fade out.
    internal const int Step = Rate / Limiter.StepsPerSecond;

    // Where a loop carries on at another volume, with no ramp to say how, it changes at this many
    // decibels a second, which sounds as even for a small change as for a large one. It takes at
    // least long enough not to click, and at most long enough that a change to or from almost
    // nothing doesn't drag on.
    const double DecibelsPerSecond = 15, ShortestChange = 0.01, LongestChange = 2;

    // Where it carries on at another pan or with another effect, it takes this long to get there,
    // or as long as its ramp-start if that is longer.
    const double SettleSeconds = 0.25;

    readonly List<MixClip> clips = new();

    // SOUND PLAY
    // What a cue that plays its sound has started. Before and After are the loops that it carries
    // on from and that carry on from it, if any. Stops is where each cue that stops it with a ramp
    // is, and where that ramp ends.
    //
    class SoundPlay {
        public Cue Cue { get; init; }
        public MixClip Clip { get; init; }
        public SoundPlay Before { get; init; }
        public SoundPlay After { get; set; }
        public List<(long At, long End)> Stops { get; } = new();

        // Whether a cue has stopped it without a ramp.
        public bool IsStopped { get; set; }

        // Puts what its sound last played back to how it was before this cut that off or carried
        // it on, for when this turns out never to start.
        public Action Undo { get; init; }

        // How long its ramps are, once they fit, and how much of the change to the volume of After
        // comes before that starts.
        public long StartLength { get; set; }
        public long EndLength { get; set; }
        public long Handover { get; set; }

        // Whether it only sets the volume that its loop has at that moment, with loop=0.
        public bool IsMoment => Cue.LoopSeconds == 0;
    }

    // Everything that the cues have started, in the order of the cues, and the last of each sound,
    // which is the only one that can still be playing after it has started. With a delay, that can
    // be later than where the script has got to. Those of one sound start in the same order.
    readonly List<SoundPlay> plays = new();
    readonly Dictionary<Sound, SoundPlay> playing = new();

    // The script's tempo, which its seconds are for.
    readonly double tempo;

    // Where the script continues, and the start of what it last waited for.
    long now, lastStart;

    // Everything that can be heard, in the order that it starts.
    internal IReadOnlyList<MixClip> Clips { get; }

    // How many samples of each channel there are, and how many channels.
    internal long Length { get; }
    public int Channels { get; }

    public double Seconds => ToSeconds(Length);

    // Where each block of the script is.
    public IReadOnlyList<MixPart> Parts { get; }

    // The speech or the sound that each block starts, or null if it doesn't start any.
    internal IReadOnlyList<MixClip> BlockClips { get; }

    // The dialogs that can be heard, with their speech, in the order that they start.
    internal IReadOnlyList<(Dialog Dialog, MixClip Clip)> Speech { get; }

    // A track for each character and each sound that can be heard, in the order that they start,
    // with the characters first.
    public IReadOnlyList<MixTrack> Tracks { get; }

    // The chapters that have any time of their own, in order. Together they are the whole mix.
    // There are none if the script has no chapters.
    public IReadOnlyList<MixChapter> Chapters { get; }

    // The volume of the whole script, as a percentage. The clips have it already.
    public double Volume { get; }


    // CONSTRUCTOR
    // "findAudio" returns the audio of a dialog, or of a cue that plays its sound. It is called for
    // each of them in order, and can return null for one to be left out: it then takes no time.
    // "beforeBlock" is called with the index of each block before it is laid out; it may be null.
    // Throws only what those throw.
    //
    public MixLayout(Script script, Func<Block, ClipAudio> findAudio,
                     Action<int> beforeBlock = null) {
        tempo = script.Tempo;
        Volume = script.Volume;
        var places = new List<(long Start, long Next, MixClip Clip, bool IsSound)>();
        for(int i = 0; i < script.Blocks.Count; i++) {
            beforeBlock?.Invoke(i);
            Block block = script.Blocks[i];
            long start = now;
            MixClip clip = null;
            if(block is Dialog dialog) {
                if(findAudio(dialog) is ClipAudio speech) clip = Add(dialog, speech);
            } else if(block is PauseCue pause) {
                now += Samples(pause.Seconds / tempo);
            } else if(block is Cue cue) {
                ClipAudio sound = cue.Stop || cue.Wait ? null : findAudio(cue);
                if(cue.Stop || cue.Wait || sound is not null) clip = Add(cue, sound);
            }
            // What has a negative delay begins before the script had got to it.
            if(clip is not null) start = Math.Min(start, clip.Start);
            places.Add((start, now, clip, block is Cue));
        }

        // One that repeats until it is stopped never starts if its delay goes on for longer than
        // the script, so what it would have cut off goes on until then.
        foreach(Sound sound in playing.Keys.ToList()) {
            while(playing.TryGetValue(sound, out SoundPlay last) &&
                  last.Clip.End == long.MaxValue && last.Clip.Start > now) Cancel(last);
        }
        // Sounds that repeat until they are stopped end with the script. Others finish.
        foreach(SoundPlay play in plays.Where(play => play.Clip.End == long.MaxValue)) {
            StopAt(now, play.Clip);
            play.IsStopped = true;
        }
        // Where a ramp is can depend on what comes after it.
        foreach(SoundPlay play in plays) FitRamps(play);
        foreach(SoundPlay play in plays) AddRamps(play);
        foreach(SoundPlay play in plays.Where(play => play.Clip.Echoes is not null)) {
            play.Clip.Echoes.Ramp = play.Clip.Ramp;
        }
        // Only now is it known when every sound is stopped.
        Parts = places.Zip(script.Blocks, (place, block) => new MixPart(
            ToSeconds(place.Start), ToSeconds(place.Next),
            place.IsSound && place.Clip is not null ? ToSeconds(place.Clip.End) : null) {
            SoundStart = ToSeconds(place.Clip?.Start ?? place.Start),
            Run        = FindRun(block as Cue, place.Clip),
        }).ToList();
        foreach(SoundPlay play in plays) AddEnding(play);
        Length = clips.Select(clip => clip.End).Append(now).Max();
        Channels = clips.Any(clip => clip.Channels > 1 || clip.IsPanned) ? 2 : 1;
        Clips = clips.OrderBy(clip => clip.Start).ToList();
        BlockClips = places.Select(place => place.Clip).ToList();
        Speech = script.Blocks.Zip(BlockClips)
            .Where(pair => pair.First is Dialog && pair.Second is { MostGain: > 0 })
            .Select(pair => ((Dialog)pair.First, pair.Second))
            .OrderBy(pair => pair.Second.Start).ToList();
        Tracks = FindTracks(script);
        Chapters = FindChapters(script, places.Select(place => place.Start).ToList());
    }


    // FIND RUN
    // Returns null if the cue is null or didn't start anything, and "clip" is then null too.
    //
    static SoundRun FindRun(Cue cue, MixClip clip) {
        if(cue is null || clip is null) return null;
        return new SoundRun(cue.Sound.Path, cue.Sound.TrimStart, cue.Tempo,
                            clip.Loop ? clip.Audio.SoundSeconds : null, ToSeconds(clip.Offset));
    }


    // FIND CHAPTERS
    // "places" is where each block of the script starts.
    //
    List<MixChapter> FindChapters(Script script, List<long> places) {
        const string opening = "Opening";
        List<(string Title, long Start)> starts = [(opening, 0)];
        for(int i = 0; i < places.Count; i++) {
            if(script.Blocks[i] is not Division { Level: DivisionLevel.Chapter } chapter) continue;
            // An interruption can take the script back to before the last chapter.
            starts.Add((chapter.Title, Math.Max(starts[^1].Start, places[i])));
        }

        var chapters = new List<MixChapter>();
        for(int i = 0; i < starts.Count; i++) {
            long end = i + 1 < starts.Count ? starts[i + 1].Start : Length;
            if(end <= starts[i].Start) continue;
            int number = i == 0 ? 0 : chapters.Count(chapter => chapter.Number > 0) + 1;
            chapters.Add(new MixChapter(number, starts[i].Title, starts[i].Start, end));
        }
        return chapters.Exists(chapter => chapter.Number > 0) ? chapters : [];
    }

    List<MixTrack> FindTracks(Script script) {
        // Sounds in cues that have no name share a track with those of the same instrument, but not
        // with one that has that as its name.
        var owners = new Dictionary<(bool IsVoice, string Name, bool IsNamed), List<MixClip>>();
        foreach((Block block, MixClip clip) in script.Blocks.Zip(BlockClips)
                                                     .Where(pair => pair.Second is not null)
                                                     .OrderBy(pair => pair.Second.Start)) {
            if(clip.End <= clip.Start || clip.MostGain == 0 || clip.Audio is { IsTbd: true }) {
                continue;
            }
            Sound sound = (block as Cue)?.Sound;
            (bool, string, bool) owner = block is Dialog dialog
                ? (true, dialog.Character.Name, true) : (false, sound.Label, sound.Name != "");
            if(!owners.ContainsKey(owner)) owners[owner] = new List<MixClip>();
            owners[owner].Add(clip);
            if(clip.Echoes is not null) owners[owner].Add(clip.Echoes);
            if(clip.Ending is not null) owners[owner].Add(clip.Ending);
        }
        return owners.OrderBy(pair => !pair.Key.IsVoice)
            .Select(pair => new MixTrack(pair.Key.Name, pair.Key.IsVoice, pair.Value)).ToList();
    }


    // SOUNDS LIKE
    // Returns whether the two mixes are exactly the same.
    //
    public bool SoundsLike(MixLayout other) {
        return Length == other.Length && Clips.SequenceEqual(other.Clips);
    }


    // ADD
    // Puts the dialog where the script has got to, which then continues after it. Returns its clip.
    //
    MixClip Add(Dialog dialog, ClipAudio speech) {
        long length = speech.Length;
        if(dialog.Pause is double pause) {
            length = speech.SpokenLength + Samples(pause / tempo);
        }

        long start = FindStart(dialog.Delay);
        float gain = (float)(Loudness.ToGain(dialog.Volume) / short.MaxValue);
        MixClip clip = Add(new MixClip {
            IsSpeech = true,
            Pieces   = speech.Pieces,
            Plain    = speech.Plain,
            Channels = speech.Channels,
            Gain     = gain,
            Pan      = dialog.Pan,
            Start    = start,
            End      = start + length,
            Echoes   = MakeEchoes(speech, isSpeech: true, gain, start),
        });
        lastStart = start;
        now = Math.Max(now, start + length);
        return clip;
    }


    // FIND START
    // Returns where something with this delay starts, if the script has got to it. If it overlaps
    // something for a long time, it starts along with that, and not before.
    //
    long FindStart(double delay) {
        long start = now + Samples(delay / tempo);
        return delay < 0 ? Math.Max(start, lastStart) : start;
    }


    // ADD
    // Does what the cue says where the script has got to. "sound" is the audio that it plays, or
    // null if it doesn't play any. Returns the clip of that, or null.
    //
    MixClip Add(Cue cue, ClipAudio sound) {
        if(cue.Wait) {
            if(!playing.TryGetValue(cue.Sound, out SoundPlay heard) || heard.IsStopped) return null;
            // A dialog can now overlap the sound, but still can't start before the last dialog.
            lastStart = Math.Max(lastStart, heard.Clip.Start);
            now = Math.Max(now, heard.Clip.End);
            return null;
        }
        if(cue.Stop) {
            if(FindLast(cue.Sound, now) is SoundPlay stopped) Stop(cue, stopped);
            return null;
        }
        long start = FindStart(cue.Delay);
        SoundPlay last = FindLast(cue.Sound, start);
        Action undo = Remember(cue.Sound, last);

        // A loop that is cued while the same loop plays, or just as it ends, carries on from where
        // that got to, with no fade between them, so that it doesn't break off and start again.
        // Once a ramp has stopped it, it is over, though. Anything else starts from the beginning,
        // and so does a loop with another tempo or pitch, as its places are other moments. One that
        // only sets the volume has no settings but that, so it takes those of the loop beside it.
        // With a negative delay, it can start before a cue that stopped the sound, which then
        // stopped nothing.
        last?.Stops.RemoveAll(stop => stop.At > start);
        bool isOver = last is null || last.Clip.End < start ||
                      last.Clip.End == start && (last.Stops.Count > 0 || last.IsStopped);
        bool joins = !isOver && cue.Loop && last.Clip.Loop &&
                     (cue.LoopSeconds == 0 || last.Clip.Audio.IsSameButForEffect(sound) ||
                      last is { IsMoment: true, Before: null });
        if(joins && cue.LoopSeconds == 0) sound = last.Clip.Audio;

        // A sound only plays one copy at a time, so starting it again while it plays stops it too.
        if(last is not null) StopAt(start, last.Clip);
        long offset = 0;
        double? loopSeconds = cue.LoopSeconds / tempo;
        bool fadesIn = true;
        double pan = cue.Pan, panFrom = 0;
        long panLength = 0, blendLength = 0;
        ClipAudio blended = null;
        if(joins) {
            MixClip earlier = last.Clip;
            earlier.IsCut = false;
            offset = earlier.Offset + (earlier.End - earlier.Start);
            earlier.Pieces = earlier.Audio.GetQueue(
                loop: true, earlier.LoopSeconds, earlier.Offset, fadeIn: !earlier.Joins,
                fadeOut: false).Pieces;
            // It has to have become itself by its end, as only that is carried on.
            earlier.BlendLength = Math.Min(earlier.BlendLength, earlier.End - earlier.Start);
            // After one that only sets the volume, it can still be the first that is heard.
            fadesIn = !earlier.Joins && earlier.End == earlier.Start;
            double place = earlier.PanAt(earlier.End);
            // One that only sets the volume has no pan of its own either.
            if(cue.LoopSeconds == 0) pan = place;
            long settling = Samples(Math.Max(SettleSeconds, (cue.RampStart ?? 0) / tempo));
            if(pan != place && !fadesIn) {
                panFrom = place;
                panLength = settling;
            }
            if(earlier.LastHeard != sound && !fadesIn) {
                blended = earlier.LastHeard;
                blendLength = settling;
            }
        }
        SoundQueue queue = sound.GetQueue(cue.Loop, loopSeconds, offset, fadesIn, fadeOut: true);
        long end = queue.Length is long length ? start + length : long.MaxValue;
        float gain = (float)(Loudness.ToGain(cue.Volume) / short.MaxValue);
        var play = new SoundPlay {
            Cue    = cue,
            Before = joins ? last : null,
            Undo   = undo,
            Clip   = new MixClip {
                Pieces      = queue.Pieces,
                Channels    = queue.Format.Channels,
                Gain        = gain,
                Pan         = pan,
                PanFrom     = panFrom,
                PanLength   = panLength,
                BlendAudio  = blended,
                BlendPieces = blended?.GetQueue(loop: true, seconds: null, offset, fadeIn: false,
                                              fadeOut: false).Pieces,
                BlendLength = blendLength,
                Start       = start,
                End         = cue.LoopSeconds == 0 ? start : end,
                Audio       = sound,
                Loop        = cue.Loop,
                LoopSeconds = loopSeconds,
                Offset      = offset,
                Joins       = !fadesIn,
                Echoes      = MakeEchoes(sound, isSpeech: false, gain, start),
            },
        };
        if(joins) last.After = play;
        plays.Add(play);
        Add(play.Clip);
        playing[cue.Sound] = play;
        if(cue.Under) return play.Clip;
        lastStart = start;
        now = Math.Max(now, play.Clip.End + Samples(cue.Pause / tempo));
        return play.Clip;
    }


    // ADD
    // Adds the clip to the mix, and its echoes after it. Returns the clip.
    //
    MixClip Add(MixClip clip) {
        clips.Add(clip);
        if(clip.Echoes is not null) clips.Add(clip.Echoes);
        return clip;
    }


    // FIND LAST
    // Returns what the sound last played that has started by "time", or null if there is none.
    // Anything that would start later, because of its delay, never does.
    //
    SoundPlay FindLast(Sound sound, long time) {
        while(playing.TryGetValue(sound, out SoundPlay last)) {
            if(last.Clip.Start <= time) return last;
            Cancel(last);
        }
        return null;
    }


    // CANCEL
    // Takes out what a cue would have played, which must be the last of its sound.
    //
    void Cancel(SoundPlay play) {
        // Clips that sound the same are equal.
        clips.RemoveAll(clip => ReferenceEquals(clip, play.Clip) ||
                                ReferenceEquals(clip, play.Clip.Echoes));
        plays.Remove(play);
        play.Clip.End = play.Clip.Start;
        if(play.Clip.Echoes is MixClip echoes) echoes.End = echoes.Start;
        play.Undo();
    }


    // REMEMBER
    // Returns what puts "last", what the sound last played, back to how it is now. It can be null.
    //
    Action Remember(Sound sound, SoundPlay last) {
        if(last is null) return () => playing.Remove(sound);
        MixClip clip = last.Clip, was = clip with { };
        MixClip echoes = clip.Echoes, echoesWere = echoes is null ? null : echoes with { };
        List<(long, long)> stops = last.Stops.ToList();
        return () => {
            (clip.Pieces, clip.End, clip.IsCut, clip.BlendLength) =
                (was.Pieces, was.End, was.IsCut, was.BlendLength);
            if(echoes is not null) (echoes.End, echoes.IsCut) = (echoesWere.End, echoesWere.IsCut);
            last.Stops.Clear();
            last.Stops.AddRange(stops);
            last.After = null;
            playing[sound] = last;
        };
    }


    // MAKE ECHOES
    // Returns the clip with the echoes of one that is made from "audio" and begins at "start", or
    // null if that has none.
    //
    static MixClip MakeEchoes(ClipAudio audio, bool isSpeech, float gain, long start) {
        if(audio.Echoes is not ClipAudio echoes) return null;
        return new MixClip {
            IsSpeech = isSpeech,
            Pieces   = echoes.Pieces,
            Channels = echoes.Channels,
            Gain     = gain,
            Start    = start,
            End      = start + echoes.Length,
        };
    }


    // STOP
    // Stops "last", what the cue's sound last played, where the script has got to. With a ramp, it
    // plays on until that ends, if it is as long as that. The script waits for it, or without a
    // ramp for the last hit of a sound that has hits, unless it is under the script.
    //
    void Stop(Cue cue, SoundPlay last) {
        MixClip clip = last.Clip;
        if(clip.End <= now || !(cue.RampStart > 0)) {
            bool isHeard = clip.End > now && last.Cue.Volume > 0 && !(last.Cue.RampEnd > 0);
            StopAt(now, clip);
            last.IsStopped = true;
            if(isHeard && !cue.Under && clip.Audio.Endings is HitEndings endings) {
                now += endings.FindWait(clip.Offset + now - clip.Start);
            }
            return;
        }
        long length = Samples(cue.RampStart.Value / tempo);
        if(length < clip.End - now) StopAt(now + length, clip);
        last.Stops.Add((now, clip.End));
        if(cue.Under) return;
        lastStart = now;
        now = clip.End;
    }


    // FIT RAMPS
    // Works out how long the ramps are, now that it is known when what they are on ends.
    //
    void FitRamps(SoundPlay play) {
        MixClip clip = play.Clip;
        bool isStopped = play.Stops.Count > 0;
        bool leadsToMoment = play.After is { IsMoment: true };
        double start = (play.Cue.RampStart ?? 0) / tempo * Rate;
        double end = (play.Cue.RampEnd ?? 0) / tempo * Rate;
        // A loop that only sets the volume has no time to change it, so that has to happen before.
        if(leadsToMoment && !isStopped) end = Math.Max(end, Step);
        long until = isStopped ? play.Stops[0].At : clip.End;
        (play.StartLength, play.EndLength) = Ramp.Shorten(start, end, until - clip.Start);
        if(!isStopped) {
            play.Handover = play.EndLength;
        } else if(leadsToMoment) {
            play.Handover = Math.Min(Step, clip.End - play.Stops[^1].At);
        }

        // If nothing carries on from one that only sets the volume, what came before it ends there.
        if(play.IsMoment && play.After is null) {
            SoundPlay heard = play.Before;
            while(heard is { IsMoment: true }) heard = heard.Before;
            if(heard is not null) heard.Clip.IsCut = true;
        }
    }


    // ADD RAMPS
    // Gives the clip its ramps, and the one after it the ramp that it starts with. What came before
    // it must have been done.
    //
    void AddRamps(SoundPlay play) {
        MixClip clip = play.Clip;
        if(play.Before is null && play.StartLength > 0) {
            clip.Ramp = new Ramp(null, clip.Start, play.StartLength, 0, clip.Gain);
        }

        // The sound's own ramp and that of the first cue that stops it are one.
        bool isStopped = play.Stops.Count > 0;
        long place = (isStopped ? play.Stops[0].At : clip.End) - play.EndLength;
        foreach((long at, long end) in play.Stops) {
            place = Math.Min(place, at);
            clip.Ramp = new Ramp(clip.Ramp, place, end - place, clip.GainAt(place), 0);
            place = long.MaxValue;
        }
        if(play.After is null) {
            if(!isStopped && play.EndLength > 0) {
                clip.Ramp = new Ramp(clip.Ramp, place, play.EndLength, clip.GainAt(place), 0);
            }
            return;
        }

        // It goes from the volume that this has got to, which may still have been changing.
        MixClip after = play.After.Clip;
        place = clip.End - play.Handover;
        float from = play.IsMoment ? clip.Gain : clip.GainAt(place);
        if(from == after.Gain) return;
        bool hasRamp = play.Handover > 0 || !isStopped && play.Cue.RampEnd is not null ||
                       play.After.Cue.RampStart is not null;
        long length = hasRamp ? Math.Max(Step, play.Handover + play.After.StartLength)
                              : Samples(ChangeSeconds(from, after.Gain));
        var ramp = new Ramp(null, place, length, from, after.Gain, IsInDecibels: !hasRamp);
        if(play.Handover > 0) clip.Ramp = ramp with { Before = clip.Ramp };
        if(!play.After.IsMoment && place + length > clip.End) after.Ramp = ramp;
    }


    // ADD ENDING
    // Lets the last hit of a sound that has hits, and has been stopped, ring out. Otherwise it
    // would be cut off, or one that has only just begun would be heard as a click. With a ramp, no
    // hit starts once that has got to half of the volume. Its ramps must have been added.
    //
    void AddEnding(SoundPlay play) {
        MixClip clip = play.Clip;
        bool hasRamp = play.Stops.Count > 0;
        if(play.After is not null || clip.Audio.Endings is not HitEndings endings ||
           !hasRamp && !(play.IsStopped && clip.IsCut)) return;
        long until = clip.End;
        if(hasRamp) {
            long place = play.Stops[0].At;
            float half = clip.GainAt(place) * (float)Loudness.ToGain(50);
            while(place < clip.End && clip.GainAt(place) > half) place += Step;
            StopAt(place, clip);
        }
        float gain = clip.GainAt(clip.End - 1);
        if(clip.End - clip.Start < Step || gain <= 0) return;
        long offset = clip.Offset + clip.End - clip.Start;
        long start = clip.End - Step, length = endings.FindLength(offset);
        if(length <= Step) return;
        clip.Ending = new MixClip {
            Pieces      = endings.GetPieces(offset),
            Channels    = Synthesizer.Channels,
            Gain        = hasRamp ? clip.Gain : gain,
            Ramp        = hasRamp ? clip.Ramp : null,
            Pan         = clip.PanAt(clip.End),
            Start       = start,
            End         = hasRamp ? Math.Min(until, start + length) : start + length,
            BlendPieces = [],
            BlendLength = Step,
        };
        clips.Add(clip.Ending);
    }


    // STOP AT
    // Does nothing if the clip isn't still playing then. Its echoes stop along with it, as they are
    // of all of it, and the rest was never heard.
    //
    static void StopAt(long position, MixClip clip) {
        if(clip.End <= position) return;
        clip.End = position;
        clip.IsCut = true;
        if(clip.Echoes is not null) StopAt(position, clip.Echoes);
    }


    // CHANGE SECONDS
    // Returns how long a change of volume takes, which is no time if there is none.
    //
    static double ChangeSeconds(float from, float to) {
        if(from == to) return 0;
        if(from <= 0 || to <= 0) return LongestChange;
        double decibels = Math.Abs(20 * Math.Log10(to / from));
        return Math.Clamp(decibels / DecibelsPerSecond, ShortestChange, LongestChange);
    }


    // SAMPLES
    // Returns how many samples of each channel there are in that time.
    //
    internal static long Samples(double seconds) {
        return (long)Math.Round(seconds * Rate);
    }

    internal static double ToSeconds(long samples) {
        return (double)samples / Rate;
    }
}
