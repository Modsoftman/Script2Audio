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
public record MixPart(double Start, double Next, double? SoundEnd);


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
    internal long SpokenLength { get; }


    // CONSTRUCTOR
    // Is for speech if "samples", its 16-bit samples of "channels" channels, isn't null, and
    // otherwise for "wav", a sound.
    //
    ClipAudio(byte[] wav, byte[] samples, int channels) {
        this.wav = wav;
        measured = new Lazy<ClipLoudness>(Measure);
        if(samples is null) return;
        Pieces = [new SoundPiece(samples)];
        Channels = channels;
        Length = samples.Length / sizeof(short) / channels;
        SpokenLength = FindEnd(samples, channels);
    }


    // LOAD SPEECH
    // Decodes "speech", an MP3, and makes it "tempo" times faster. Throws if it can't be used.
    //
    public static ClipAudio LoadSpeech(byte[] speech, double tempo = 1) {
        byte[] wav = SoundSampler.LoadMp3(
            speech, new SoundSample(null, 100, Loop: false, Seconds: null), MixLayout.Rate);
        using var reader = new WaveFileReader(new MemoryStream(wav));
        var samples = new byte[reader.Length];
        reader.ReadExactly(samples);
        int channels = reader.WaveFormat.Channels;
        if(tempo != 1) {
            short[] changed = TempoChanger.Change(MemoryMarshal.Cast<byte, short>(samples),
                                                  channels, MixLayout.Rate, tempo);
            samples = MemoryMarshal.AsBytes(changed.AsSpan()).ToArray();
        }
        return new ClipAudio(null, samples, channels);
    }


    // LOAD SOUND
    // Decodes the file of "sample", trimmed, at its tempo, and ready to repeat if it loops. Its
    // volume and its seconds don't matter here. Throws if the file can't be used.
    //
    public static ClipAudio LoadSound(SoundSample sample) {
        return new ClipAudio(SoundSampler.Load(sample, MixLayout.Rate), null, 0);
    }


    // GET QUEUE
    // Returns the sound laid out to play. The parameters are those of SoundQueue, which says what
    // "loop", "seconds", "start", "fadeIn" and "fadeOut" are.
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
            var speech = new LoudnessMeter(Channels);
            speech.Add(MemoryMarshal.Cast<byte, short>(Pieces[0].Samples));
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
    // Returns how long the speech in "bytes", which are 16-bit samples of "channels" channels, is
    // without the silence after it.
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
// of each channel. Pieces are its samples, and Gain is what to multiply them by. It starts at
// FromGain, though, and changes to Gain over its first Change samples. It stops at End, even if
// there is more of it. Two are equal if they sound the same.
//
record MixClip {
    public IReadOnlyList<SoundPiece> Pieces { get; set; }
    public int Channels { get; init; }
    public float Gain { get; init; }
    public float FromGain { get; init; }
    public long Change { get; init; }
    public long Start { get; init; }
    public long End { get; set; }
    public bool IsEndless { get; init; }

    // Whether it was stopped early, so that it has to fade.
    public bool IsCut { get; set; }

    public bool IsSpeech => Audio is null;

    // For a sound, what it was made from, so that a loop that follows on can join it: its audio,
    // how it loops, how far into the sound it began, and whether it joined one before it.
    public ClipAudio Audio { get; init; }
    public bool Loop { get; init; }
    public double? LoopSeconds { get; init; }
    public long Offset { get; init; }
    public bool Joins { get; init; }


    // GAIN AT
    // Returns what to multiply the sample at "position" by, before any fade for a cut. It
    // changes evenly in decibels, so that it sounds even, unless one end is silence.
    //
    public float GainAt(long position) {
        long into = position - Start;
        if(into >= Change) return Gain;
        float part = (float)into / Change;
        if(FromGain <= 0 || Gain <= 0) return FromGain + (Gain - FromGain) * part;
        return FromGain * MathF.Pow(Gain / FromGain, part);
    }


    // ADD TO
    // Adds the part of the clip that is heard from "position" to "mix", which has "channels"
    // channels. One channel is heard on both sides.
    //
    public void AddTo(Span<float> mix, int channels, long position) {
        long first = Math.Max(position, Start);
        long last = Math.Min(position + mix.Length / channels, End);
        long pieceStart = Start;
        foreach(SoundPiece piece in Pieces) {
            if(first >= last) return;
            ReadOnlySpan<short> samples = MemoryMarshal.Cast<byte, short>(piece.Samples);
            int length = samples.Length / Channels;
            long pieceEnd = piece.Times is int times ? pieceStart + (long)length * times
                                                     : long.MaxValue;
            while(first < Math.Min(last, pieceEnd)) {
                // This goes as far as the piece does before it repeats, and as the gain stays the
                // same, or otherwise by one sample.
                int from = (int)((first - pieceStart) % length);
                long end = Math.Min(Math.Min(last, pieceEnd), first + length - from);
                if(IsCut) end = Math.Min(end, End - MixLayout.Step + 1);
                float gain = Gain;
                if(first < Start + Change || end <= first) {
                    end = first + 1;
                    gain = GainAt(first);
                    if(IsCut) gain *= Math.Min(1, (float)(End - first) / MixLayout.Step);
                }
                int count = (int)(end - first);
                AddSamples(mix.Slice((int)(first - position) * channels, count * channels),
                           channels, samples.Slice(from * Channels, count * Channels), gain);
                first = end;
            }
            pieceStart = pieceEnd;
        }
    }


    // ADD SAMPLES
    // Adds all of "samples", multiplied by "gain", to "mix", which is as long, and has "channels"
    // channels. Every moment of every mix goes through this, so the usual cases are kept simple.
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

    // Where a loop carries on at another volume, it changes at this many decibels a second, which
    // sounds as even for a small change as for a large one. It takes at least long enough not to
    // click, and at most long enough that a change to or from almost nothing doesn't drag on.
    const double DecibelsPerSecond = 15, ShortestChange = 0.01, LongestChange = 2;

    readonly List<MixClip> clips = new();

    // The last clip that each sound started, which is the only one that can still be playing.
    readonly Dictionary<Sound, MixClip> playing = new();

    // The clip of each sound that a cue last stopped, which a loop can still carry on from.
    readonly Dictionary<Sound, MixClip> stopped = new();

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

    // A track for each character and each sound that can be heard, in the order that they start,
    // with the characters first.
    public IReadOnlyList<MixTrack> Tracks { get; }

    // The volume of the whole script, as a percentage. The clips have it already.
    public double Volume { get; }


    // CONSTRUCTOR
    // Lays out "script". "findAudio" returns the audio of a dialog, or of a cue that plays its
    // sound. It is called for each of them in order, and can return null for one to be left out: it
    // then takes no time. "beforeBlock" is called with the index of each block before it is laid
    // out; it may be null. Throws only what those throw.
    //
    public MixLayout(Script script, Func<Block, ClipAudio> findAudio,
                     Action<int> beforeBlock = null) {
        tempo = script.Tempo;
        Volume = script.Volume;
        var places = new List<(long Start, long Next, MixClip Clip, bool IsSound)>();
        for(int i = 0; i < script.Blocks.Count; i++) {
            beforeBlock?.Invoke(i);
            Block block = script.Blocks[i];
            int clipCount = clips.Count;
            long start = now;
            if(block is Dialog dialog) {
                if(findAudio(dialog) is ClipAudio speech) Add(dialog, speech);
            } else if(block is PauseCue pause) {
                now += Samples(pause.Seconds / tempo);
            } else {
                var cue = (Cue)block;
                ClipAudio sound = cue.Stop || cue.Wait ? null : findAudio(cue);
                if(cue.Stop || cue.Wait || sound is not null) Add(cue, sound);
            }
            // A dialog that interrupts begins before the script had got to it.
            MixClip clip = clips.Count > clipCount ? clips[^1] : null;
            if(clip is not null) start = Math.Min(start, clip.Start);
            places.Add((start, now, clip, block is Cue));
        }

        // Sounds that repeat until they are stopped end with the script. Others finish.
        foreach(MixClip clip in clips.Where(clip => clip.IsEndless)) StopAt(now, clip);
        Length = clips.Select(clip => clip.End).Append(now).Max();
        Channels = clips.Any(clip => clip.Channels > 1) ? 2 : 1;
        Clips = clips.OrderBy(clip => clip.Start).ToList();

        // Only now is it known when every sound is stopped.
        Parts = places.Select(place => new MixPart(
            ToSeconds(place.Start), ToSeconds(place.Next),
            place.IsSound && place.Clip is not null ? ToSeconds(place.Clip.End) : null)).ToList();
        BlockClips = places.Select(place => place.Clip).ToList();
        Tracks = FindTracks(script);
    }


    // FIND TRACKS
    // Returns what Tracks is, for "script".
    //
    List<MixTrack> FindTracks(Script script) {
        var owners = new Dictionary<(bool IsVoice, string Name), List<MixClip>>();
        foreach((Block block, MixClip clip) in script.Blocks.Zip(BlockClips)
                                                     .Where(pair => pair.Second is not null)
                                                     .OrderBy(pair => pair.Second.Start)) {
            if(clip.End <= clip.Start || clip.Gain == 0 && clip.FromGain == 0) continue;
            (bool, string) owner = block is Dialog dialog ? (true, dialog.Character.Name)
                                                          : (false, ((Cue)block).Sound.Name);
            if(!owners.ContainsKey(owner)) owners[owner] = new List<MixClip>();
            owners[owner].Add(clip);
        }
        return owners.OrderBy(pair => !pair.Key.IsVoice)
            .Select(pair => new MixTrack(pair.Key.Name, pair.Key.IsVoice, pair.Value)).ToList();
    }


    // SOUNDS LIKE
    // Returns whether the mix is exactly the same as that of "other".
    //
    public bool SoundsLike(MixLayout other) {
        return Length == other.Length && Clips.SequenceEqual(other.Clips);
    }


    // ADD
    // Puts "dialog" where the script has got to, which then continues after it. "speech" is its
    // audio.
    //
    void Add(Dialog dialog, ClipAudio speech) {
        long length = speech.Length;
        if(dialog.Pause is double pause) {
            length = speech.SpokenLength + Samples(pause / tempo);
        }

        // A long interruption starts with what it interrupts, and not before.
        long start = now + Samples(dialog.Delay / tempo);
        if(dialog.Delay < 0) start = Math.Max(start, lastStart);
        clips.Add(new MixClip {
            Pieces   = speech.Pieces,
            Channels = speech.Channels,
            Gain     = (float)(Loudness.ToGain(dialog.Volume) / short.MaxValue),
            Start    = start,
            End      = start + length,
        });
        lastStart = start;
        now = Math.Max(now, start + length);
    }


    // ADD
    // Does what "cue" says where the script has got to. "sound" is the audio that it plays, or null
    // if it doesn't play any.
    //
    void Add(Cue cue, ClipAudio sound) {
        if(cue.Wait) {
            if(!playing.TryGetValue(cue.Sound, out MixClip awaited)) return;
            // A dialog can now overlap the sound, but still can't start before the last dialog.
            lastStart = Math.Max(lastStart, awaited.Start);
            now = Math.Max(now, awaited.End);
            return;
        }

        // A sound only plays one copy at a time, so starting it again while it plays stops it
        // too. What a stop ends is kept, as a loop can carry on from it.
        stopped.Remove(cue.Sound, out MixClip earlier);
        if(playing.Remove(cue.Sound, out MixClip last)) {
            StopAt(now, last);
            earlier = last;
        }
        if(cue.Stop) {
            if(earlier is not null) stopped[cue.Sound] = earlier;
            return;
        }

        // A loop that is cued while the same loop plays, just as it ends or just after it is
        // stopped, carries on from where that got to, with no fade between them, so that it
        // doesn't break off and start again. Anything else starts from the beginning.
        long offset = 0;
        double? loopSeconds = cue.LoopSeconds / tempo;
        bool joins = cue.Loop && earlier is { Loop: true } && earlier.End == now &&
                     earlier.Audio == sound;
        if(joins) {
            earlier.IsCut = false;
            offset = earlier.Offset + (earlier.End - earlier.Start);
            earlier.Pieces = sound.GetQueue(loop: true, earlier.LoopSeconds, earlier.Offset,
                                            fadeIn: !earlier.Joins, fadeOut: false).Pieces;
        }
        SoundQueue queue = sound.GetQueue(cue.Loop, loopSeconds, offset, fadeIn: !joins,
                                          fadeOut: true);

        // A loop that carries on goes from the volume that the last had got to, which may still
        // have been changing.
        float gain = (float)(Loudness.ToGain(cue.Volume) / short.MaxValue);
        float from = joins ? earlier.GainAt(earlier.End) : gain;
        var clip = new MixClip {
            Pieces      = queue.Pieces,
            Channels    = queue.Format.Channels,
            Gain        = gain,
            FromGain    = from,
            Change      = Samples(ChangeSeconds(from, gain)),
            Start       = now,
            End         = queue.Length is long length ? now + length : long.MaxValue,
            IsEndless   = queue.Length is null,
            Audio       = sound,
            Loop        = cue.Loop,
            LoopSeconds = loopSeconds,
            Offset      = offset,
            Joins       = joins,
        };
        clips.Add(clip);
        playing[cue.Sound] = clip;
        if(cue.Under) return;
        lastStart = now;
        now = clip.End;
    }


    // STOP AT
    // Stops "clip" at "position", if it is still playing then.
    //
    static void StopAt(long position, MixClip clip) {
        if(clip.End <= position) return;
        clip.End = position;
        clip.IsCut = true;
    }


    // CHANGE SECONDS
    // Returns how long a change of volume from "from" to "to" takes, which is none if they are the
    // same.
    //
    static double ChangeSeconds(float from, float to) {
        if(from == to) return 0;
        if(from <= 0 || to <= 0) return LongestChange;
        double decibels = Math.Abs(20 * Math.Log10(to / from));
        return Math.Clamp(decibels / DecibelsPerSecond, ShortestChange, LongestChange);
    }


    // SAMPLES
    // Returns how many samples of each channel there are in "seconds".
    //
    internal static long Samples(double seconds) {
        return (long)Math.Round(seconds * Rate);
    }


    // TO SECONDS
    // Returns how many seconds "samples" of each channel last for.
    //
    internal static double ToSeconds(long samples) {
        return (double)samples / Rate;
    }
}
