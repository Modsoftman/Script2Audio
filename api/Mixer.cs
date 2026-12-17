// SPDX-License-Identifier: MIT
//
// Puts the speech and the sounds of a script together as one MP3. It first works out when each of
// them starts and ends, as docs/SCRIPT_FORMAT.md describes, and then adds together whatever is
// playing at each moment.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.Lame;
using NAudio.Wave;


// MIX PART
// Where one block of a script is in its mix, in seconds. It begins at Start, which is before any
// delay that it has, and the script goes on at Next. SoundEnd is when the sound that it starts
// ends or is stopped, which can be long after Next, or null if it doesn't start one.
//
public record MixPart(double Start, double Next, double? SoundEnd);


// MIXED SCRIPT
// A whole script as audio: the contents of an MP3 file, and where each of its blocks is, in order.
//
public record MixedScript(byte[] Audio, IReadOnlyList<MixPart> Parts);


// MIXER
// Mixes one script. The places and lengths in here are counted in samples of each channel.
//
public class Mixer {
    // TaskAGI's library voices have this rate, so that most speech doesn't have to be converted.
    const int Rate = 48000;

    const int MonoKilobits = 128, StereoKilobits = 192;

    // LAME makes everything this much quieter unless it is told to make it louder by as much.
    const float EncoderVolume = 0.95f;

    // The loudest that the mix can be. This leaves a little room, as an MP3 isn't an exact copy.
    const float Ceiling = 0.95f;

    // The mix is made in steps of this length, a hundredth of a second, which is also how long a
    // sound that is stopped takes to fade out.
    const int Step = Rate / 100;

    // Anything below -50 decibels is the silence that TaskAGI ends its speech with.
    const double Quiet = 0.00316 * short.MaxValue;

    // After something too loud, this is how much of the volume comes back in each step. All of it
    // takes half a second, because a faster change can be heard.
    const float Recovery = 0.02f;

    // Decoding the clips takes about this much of the time, going by a script of ten minutes, and
    // encoding the mix the rest.
    const double DecodingPart = 0.35;

    readonly List<Clip> clips = new List<Clip>();

    // The sounds that are ready to play, so that a file that is used often is only read once.
    readonly Dictionary<SoundSample, byte[]> loaded = new();

    // The last clip that each sound started, which is the only one that can still be playing.
    readonly Dictionary<Sound, Clip> playing = new();

    // Where the script continues, and the start of what it last waited for.
    long now, lastStart;


    // CLIP
    // Some speech or a sound, at its place in the mix. Pieces are its samples, and Gain is what to
    // multiply them by. It stops at End, even if there is more of it.
    //
    class Clip {
        public IReadOnlyList<SoundPiece> Pieces { get; init; }
        public int Channels { get; init; }
        public float Gain { get; init; }
        public long Start { get; init; }
        public long End { get; set; }
        public bool IsEndless { get; init; }

        // Whether it was stopped early, so that it has to fade.
        public bool IsCut { get; set; }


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
                for(; first < Math.Min(last, pieceEnd); first++) {
                    int from = (int)((first - pieceStart) % length) * Channels;
                    int to = (int)(first - position) * channels;
                    float gain = IsCut ? Gain * Math.Min(1, (float)(End - first) / Step) : Gain;
                    for(int c = 0; c < channels; c++) {
                        mix[to + c] += samples[from + Math.Min(c, Channels - 1)] * gain;
                    }
                }
                pieceStart = pieceEnd;
            }
        }
    }


    // CONSTRUCTOR
    // Only Mix makes one, as it is for a single mix.
    //
    Mixer() {
    }


    // MIX
    // Returns "script" as audio, and where everything is in it. "speech" is the MP3 for
    // each of its dialogs, in order, and "folder" is what the paths of its sounds are relative to.
    // "onProgress" is called often, with how much is done, from 0 to 1; it may be null.
    // "cancellation" stops the work. Throws if the speech or a sound can't be used, and the message
    // starts with its line number, or if there is no MP3 encoder for this system.
    //
    public static MixedScript Mix(Script                script,
                                  IReadOnlyList<byte[]> speech,
                                  string                folder,
                                  Action<double>        onProgress = null,
                                  CancellationToken     cancellation = default) {
        var mixer = new Mixer();
        var places = new List<(long Start, long Next, Clip Sound)>();
        int dialogs = 0;
        for(int i = 0; i < script.Blocks.Count; i++) {
            cancellation.ThrowIfCancellationRequested();
            onProgress?.Invoke(DecodingPart * i / script.Blocks.Count);
            Block block = script.Blocks[i];
            int line = block.Line, clipCount = mixer.clips.Count;
            long start = mixer.now;
            try {
                if(block is Dialog dialog) {
                    mixer.Add(dialog, speech[dialogs++]);
                } else if(block is PauseCue pause) {
                    mixer.now += Samples(pause.Seconds);
                } else {
                    var cue = (Cue)block;
                    // If the file is no good, it is the sound's line that needs changing.
                    if(!cue.Stop) line = cue.Sound.Line;
                    mixer.Add(cue, folder);
                }
            } catch(Exception ex) when(ex is IOException or InvalidDataException or
                                       UnauthorizedAccessException) {
                throw new ScriptException(line, ex);
            }
            // A dialog that interrupts begins before the script had got to it.
            Clip clip = mixer.clips.Count > clipCount ? mixer.clips[^1] : null;
            if(clip is not null) start = Math.Min(start, clip.Start);
            places.Add((start, mixer.now, block is Cue ? clip : null));
        }
        byte[] audio = mixer.Encode(
            part => onProgress?.Invoke(DecodingPart + (1 - DecodingPart) * part), cancellation);

        // Only now is it known when every sound is stopped.
        return new MixedScript(audio, places.Select(place => new MixPart(
            Seconds(place.Start), Seconds(place.Next),
            place.Sound is null ? null : Seconds(place.Sound.End))).ToList());
    }


    // ADD
    // Puts "dialog" where the script has got to, which then continues after it. "speech" is its
    // MP3. Throws if that can't be used.
    //
    void Add(Dialog dialog, byte[] speech) {
        byte[] wav = SoundSampler.LoadMp3(
            speech, new SoundSample(null, 100, Loop: false, Seconds: null), Rate);
        using var reader = new WaveFileReader(new MemoryStream(wav));
        var samples = new byte[reader.Length];
        reader.ReadExactly(samples);
        int channels = reader.WaveFormat.Channels;
        long length = samples.Length / reader.WaveFormat.BlockAlign;
        if(dialog.Pause is double pause) length = FindEnd(samples, channels) + Samples(pause);

        // A long interruption starts with what it interrupts, and not before.
        long start = now + Samples(dialog.Delay);
        if(dialog.Delay < 0) start = Math.Max(start, lastStart);
        clips.Add(new Clip {
            Pieces   = [new SoundPiece(samples)],
            Channels = channels,
            Gain     = (float)(dialog.Volume / 100 / short.MaxValue),
            Start    = start,
            End      = start + length,
        });
        lastStart = start;
        now = Math.Max(now, start + length);
    }


    // ADD
    // Does what "cue" says where the script has got to. The path of its sound is relative to
    // "folder". Throws if the file can't be used.
    //
    void Add(Cue cue, string folder) {
        if(cue.Wait) {
            if(!playing.TryGetValue(cue.Sound, out Clip awaited)) return;
            // A dialog can now overlap the sound, but still can't start before the last dialog.
            lastStart = Math.Max(lastStart, awaited.Start);
            now = Math.Max(now, awaited.End);
            return;
        }

        // A sound only plays one copy at a time, so starting it again stops it too.
        if(playing.Remove(cue.Sound, out Clip earlier)) StopAt(now, earlier);
        if(cue.Stop) return;

        var sample = new SoundSample(Path.Combine(folder ?? "", cue.Sound.Path), 100, cue.Loop,
                                     Seconds: null) {
            TrimStart = cue.Sound.TrimStart,
            TrimEnd   = cue.Sound.TrimEnd,
        };
        if(!loaded.TryGetValue(sample, out byte[] wav)) {
            loaded[sample] = wav = SoundSampler.Load(sample, Rate);
        }
        var queue = new SoundQueue(wav, cue.Loop, cue.LoopSeconds);
        var clip = new Clip {
            Pieces    = queue.Pieces,
            Channels  = queue.Format.Channels,
            Gain      = (float)(cue.Volume / 100 / short.MaxValue),
            Start     = now,
            End       = queue.Length is long length ? now + length : long.MaxValue,
            IsEndless = queue.Length is null,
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
    static void StopAt(long position, Clip clip) {
        if(clip.End <= position) return;
        clip.End = position;
        clip.IsCut = true;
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


    // SAMPLES
    // Returns how many samples of each channel there are in "seconds".
    //
    static long Samples(double seconds) {
        return (long)Math.Round(seconds * Rate);
    }


    // SECONDS
    // Returns how many seconds "samples" of each channel last for.
    //
    static double Seconds(long samples) {
        return (double)samples / Rate;
    }


    // ENCODE
    // Adds all the clips together, and returns the contents of an MP3 file of them. "onProgress"
    // and "cancellation" are as for Mix. Throws if there is no encoder for this system.
    //
    byte[] Encode(Action<double> onProgress, CancellationToken cancellation) {
        // Sounds that repeat until they are stopped end with the script. Others finish.
        foreach(Clip clip in clips.Where(clip => clip.IsEndless)) StopAt(now, clip);
        long length = clips.Select(clip => clip.End).Append(now).Max();
        int channels = clips.Any(clip => clip.Channels > 1) ? 2 : 1;

        using var output = new MemoryStream();
        using(LameMP3FileWriter encoder = CreateEncoder(output, channels)) {
            List<Clip> waiting = clips.OrderBy(clip => clip.Start).ToList();
            var current = new List<Clip>();
            int next = 0;

            // Each step waits for the one after it, which can be what it has to get quieter for.
            float[] step = new float[Step * channels], following = new float[step.Length];
            float gain = 1, limit = 1;
            for(long position = 0; position < length + Step; position += Step) {
                cancellation.ThrowIfCancellationRequested();
                onProgress(Math.Min(1, (double)position / length));

                Array.Clear(following);
                while(next < waiting.Count && waiting[next].Start < position + Step) {
                    current.Add(waiting[next++]);
                }
                current.RemoveAll(clip => clip.End <= position);
                foreach(Clip clip in current) clip.AddTo(following, channels, position);

                float followingLimit = FindLimit(following);
                float nextGain = Math.Min(Math.Min(limit, followingLimit), gain + Recovery);
                if(position > 0) {
                    ChangeVolume(step, channels, gain, nextGain);
                    encoder.Write(MemoryMarshal.AsBytes(step.AsSpan()).ToArray(), 0,
                                  step.Length * sizeof(float));
                }
                (gain, limit) = (nextGain, followingLimit);
                (step, following) = (following, step);
            }
        }
        return output.ToArray();
    }


    // FIND LIMIT
    // Returns what "samples" have to be multiplied by for none to be louder than the ceiling, which
    // is 1 if none are.
    //
    static float FindLimit(ReadOnlySpan<float> samples) {
        float loudest = Ceiling;
        foreach(float sample in samples) loudest = Math.Max(loudest, Math.Abs(sample));
        return Ceiling / loudest;
    }


    // CHANGE VOLUME
    // Multiplies "samples", which have "channels" channels, by "from" at their start, changing
    // steadily to "to" at their end.
    //
    static void ChangeVolume(Span<float> samples, int channels, float from, float to) {
        if(from == 1 && to == 1) return;
        for(int i = 0; i < samples.Length; i++) {
            samples[i] *= from + (to - from) * (i / channels) / (samples.Length / channels);
        }
    }


    // CREATE ENCODER
    // Returns an encoder that writes an MP3 with "channels" channels to "output". Throws if there
    // is none for this system.
    //
    static LameMP3FileWriter CreateEncoder(Stream output, int channels) {
        var format = WaveFormat.CreateIeeeFloatWaveFormat(Rate, channels);
        try {
            return new LameMP3FileWriter(output, format, new LameConfig {
                BitRate = channels == 1 ? MonoKilobits : StereoKilobits,
                Scale   = 1 / EncoderVolume,
            });
        } catch(Exception ex) when(ex is DllNotFoundException or TypeInitializationException or
                                   BadImageFormatException) {
            throw new InvalidDataException(
                "The MP3 encoder that script2audio uses only works on Windows.", ex);
        }
    }
}
