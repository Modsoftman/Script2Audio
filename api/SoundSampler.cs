// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Gets sounds ready to be played or mixed. It lets a writer hear one before the whole script is
// turned into audio: as it is listed, or as one of the script's cues plays it.

using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NLayer;
using NVorbis;


// SOUND SAMPLE
// What to play: the file at "Path", at "Volume", a percentage that can be up to 400. If "Loop" is
// true it repeats, for "Seconds" in total, or until it is stopped if that is null. TrimStart and
// TrimEnd are the seconds to leave out at each end of the file, every time it repeats.
//
public record SoundSample(string Path, double Volume, bool Loop, double? Seconds) {
    public double TrimStart { get; init; }
    public double TrimEnd { get; init; }
}


// SOUND SAMPLER
// Works out what a sound or a cue plays, and gets its audio ready. Nothing here uses TaskAGI.
//
public static class SoundSampler {
    // How long the end of a loop takes to fade into its start, which hides the cut between them.
    const double LoopFadeSeconds = 0.01;

    // READ
    // Returns what "sound" plays, at its default volume. Its path is relative to "folder", the
    // script's, which is null if the script has never been saved. Throws if no file is chosen, or
    // if the volume or a trim isn't valid.
    //
    public static SoundSample Read(SoundEntry sound, string folder) {
        return TryRead(sound, folder, out string problem) ??
               throw new InvalidDataException(problem);
    }


    // READ
    // Returns what "cue" plays, with "folder" as for a sound. Its volume multiplies the sound's. A
    // loop without a length is allowed even if the script would wait for it forever, because here
    // it can be stopped by hand. Throws if the cue doesn't play its sound, or has a mistake in
    // what it would play.
    //
    public static SoundSample Read(SoundCue cue, string folder) {
        return TryRead(cue, folder, out string problem) ??
               throw new InvalidDataException(problem);
    }


    // TRY READ
    // Does the same as Read for "sound" and "folder", but returns null instead of throwing, and
    // sets "problem" to what Read would have said, or to null if there is nothing wrong. The GUI
    // asks this after every letter that is typed, when a mistake is only to be expected, and an
    // exception each time would be slow and would get in the way of debugging.
    //
    public static SoundSample TryRead(SoundEntry sound, string folder, out string problem) {
        string path = FindFile(sound, folder, out problem);
        double? volume = ReadVolume(sound.Volume, ref problem);
        double trimStart = ReadTrim("trim-start", sound.TrimStart, ref problem);
        double trimEnd = ReadTrim("trim-end", sound.TrimEnd, ref problem);
        if(problem is not null) return null;
        return new SoundSample(path, volume ?? 100, Loop: false, Seconds: null) {
            TrimStart = trimStart,
            TrimEnd   = trimEnd,
        };
    }


    // TRY READ
    // Does the same for "cue", with "folder" and "problem" as for a sound.
    //
    public static SoundSample TryRead(SoundCue cue, string folder, out string problem) {
        problem = cue switch {
            { IsPause: true } => "A pause has no sound.",
            { Stop: true }    => "The cue stops the sound.",
            { Wait: true }    => "The cue waits for the sound to end.",
            _                 => null,
        };
        if(problem is not null) return null;
        SoundSample sound = TryRead(cue.Sound, folder, out problem);
        double? volume = ReadVolume(cue.Volume, ref problem);
        double? seconds = cue.Loop ? ReadNumber(cue.LoopSeconds) : null;
        if(seconds is not null && !(seconds > 0 && seconds <= double.MaxValue)) {
            problem ??= "The loop must be a number of seconds above 0.";
        }
        if(problem is not null) return null;
        return sound with {
            Volume  = sound.Volume * (volume ?? 100) / 100,
            Loop    = cue.Loop,
            Seconds = seconds,
        };
    }


    // LOAD
    // Returns the audio of "sample", trimmed but as loud as it is in its file, as a WAV with 16-bit
    // samples, for a SoundQueue to play once or repeat. If it repeats, its end leads into its
    // start. "rate" is how many samples a second to have, or null for as many as the file has.
    // Throws if its file can't be read, or isn't an MP3, Ogg Vorbis file or WAV that can be used,
    // or if the trims leave nothing of it.
    //
    public static byte[] Load(SoundSample sample, int? rate = null) {
        byte[] file = ReadSound(sample.Path);
        if(!IsWav(file)) return LoadMp3(file, sample, rate);
        return UseWav(file, wav => WriteWav(wav.ToSampleProvider(), wav.TotalTime.TotalSeconds,
                                            sample, rate));
    }


    // LOAD TO PLAY
    // Returns the same at the volume of "sample", to play by itself. Like Mixer, it turns down what
    // would be too loud. Throws as Load does.
    //
    public static byte[] LoadToPlay(SoundSample sample) {
        using var reader = new WaveFileReader(new MemoryStream(Load(sample)));
        var bytes = new byte[reader.Length];
        reader.ReadExactly(bytes);
        Span<short> samples = MemoryMarshal.Cast<byte, short>(bytes.AsSpan());
        var louder = new float[samples.Length];
        float gain = (float)(sample.Volume / 100 / short.MaxValue);
        for(int i = 0; i < louder.Length; i++) louder[i] = samples[i] * gain;
        Limiter.LimitAll(louder, reader.WaveFormat.Channels, reader.WaveFormat.SampleRate);
        for(int i = 0; i < louder.Length; i++) {
            samples[i] = (short)Math.Round(louder[i] * short.MaxValue);
        }
        using var output = new MemoryStream();
        using(var writer = new WaveFileWriter(output, reader.WaveFormat)) writer.Write(bytes);
        return output.ToArray();
    }


    // LOAD MP3
    // Returns the audio of "file", the contents of an MP3, with the rest of "sample" and "rate" as
    // for Load. Throws if it isn't an MP3, or if the trims leave nothing of it.
    //
    public static byte[] LoadMp3(byte[] file, SoundSample sample, int? rate = null) {
        var audio = new Mp3Joiner();
        audio.Add(file);
        sample = sample with {
            TrimStart = Math.Max(sample.TrimStart, audio.Padding.Start),
            TrimEnd   = Math.Max(sample.TrimEnd, audio.Padding.End),
        };

        // An MP3 can only be cut between frames, which are about 25 ms long, and a frame can need
        // data from the ones before it. It can't be faded either. So it is decoded.
        using var mp3 = new MpegFile(new MemoryStream(audio.ToArray()));
        return WriteWav(new Mp3Samples(mp3), audio.Seconds, sample, rate);
    }


    // MEASURE
    // Returns how many seconds long the sound file at "path" is, before any trimming. Throws if it
    // can't be read, or isn't one that can be used.
    //
    public static double Measure(string path) {
        byte[] file = ReadSound(path);
        if(IsWav(file)) return UseWav(file, wav => wav.TotalTime.TotalSeconds);
        var audio = new Mp3Joiner();
        audio.Add(file);
        return audio.Seconds;
    }


    // READ WAVEFORM
    // Returns the shape of the sound file at "path", before any trimming, with its times the same
    // as those that the trims count. Throws if it can't be read, or isn't one that can be used.
    //
    public static Waveform ReadWaveform(string path) {
        byte[] file = ReadSound(path);
        if(IsWav(file)) {
            return UseWav(file, wav => new Waveform(wav.ToSampleProvider(),
                                                    wav.TotalTime.TotalSeconds));
        }
        var audio = new Mp3Joiner();
        audio.Add(file);
        using var mp3 = new MpegFile(new MemoryStream(audio.ToArray()));
        return new Waveform(new Mp3Samples(mp3), audio.Seconds, audio.Padding.Start);
    }


    // READ SOUND
    // Returns the contents of the file at "path", as a WAV if it is an Ogg file, so that only MP3s
    // and WAVs have to be handled from there. Throws if there is none, it can't be read, or it is
    // an Ogg file that can't be used.
    //
    static byte[] ReadSound(string path) {
        if(!File.Exists(path)) throw new InvalidDataException($"There is no file '{path}'.");
        byte[] file = File.ReadAllBytes(path);
        return file.AsSpan().StartsWith("OggS"u8) ? DecodeOgg(file) : file;
    }


    // DECODE OGG
    // Returns the audio of "file", the contents of an Ogg file, as a WAV with 16-bit samples.
    // Throws if it isn't Ogg Vorbis, or if only some of it could be decoded.
    //
    static byte[] DecodeOgg(byte[] file) {
        using var output = new MemoryStream();
        long count = 0;
        bool hasMore;
        try {
            using var reader = new VorbisReader(new MemoryStream(file));
            var buffer = new float[4096 * reader.Channels];
            var format = new WaveFormat(reader.SampleRate, 16, reader.Channels);
            using var writer = new WaveFileWriter(output, format);
            while(reader.ReadSamples(buffer, 0, buffer.Length) is int read and > 0) {
                writer.WriteSamples(buffer, 0, read);
                count += read / reader.Channels;
            }
            hasMore = reader.FindNextStream();
        } catch(Exception ex) when(ex is not OutOfMemoryException) {
            // The library throws many kinds of exception for a file that it can't use.
            throw new InvalidDataException(
                $"The Ogg file can't be used. It has to be Ogg Vorbis. {ex.Message}", ex);
        }
        if(hasMore) {
            throw new InvalidDataException("The Ogg file can't be used, because it has several " +
                                           "recordings in it.");
        }
        // The library doesn't say so if it leaves out a part that is damaged or missing. A file
        // that was cut out of another one can have more than it says, but not less.
        if(count == 0 || count < FindOggEnd(file)) {
            throw new InvalidDataException("The Ogg file can't be used, because it is damaged or " +
                                           "isn't complete.");
        }
        return output.ToArray();
    }


    // FIND OGG END
    // Returns how many samples of each channel "file", the contents of an Ogg Vorbis file, should
    // have, as its last page says, or 0 if that page is cut off before it says so.
    //
    static long FindOggEnd(byte[] file) {
        // A page starts with its name, a version and some flags, and then says this.
        const int place = 6;
        ReadOnlySpan<byte> page = file.AsSpan(file.AsSpan().LastIndexOf("OggS"u8));
        return page.Length < place + sizeof(long)
            ? 0 : BinaryPrimitives.ReadInt64LittleEndian(page[place..]);
    }


    // IS WAV
    // Returns whether "file", the contents of a file, is a WAV. What a file is called can be wrong.
    //
    public static bool IsWav(byte[] file) {
        return file.AsSpan().StartsWith("RIFF"u8);
    }


    // USE WAV
    // Returns what "use" makes of "file", a WAV, which it is given opened. Throws if it can't be
    // read.
    //
    static T UseWav<T>(byte[] file, Func<WaveFileReader, T> use) {
        try {
            using var reader = new WaveFileReader(new MemoryStream(file));
            return use(reader);
        } catch(Exception ex) when(ex is FormatException or ArgumentException or
                                   InvalidOperationException or NotSupportedException or
                                   EndOfStreamException) {
            throw new InvalidDataException($"The WAV file can't be used. {ex.Message}", ex);
        }
    }


    // WRITE WAV
    // Returns "audio", which is "length" seconds long, as a WAV with 16-bit samples. It is trimmed
    // as "sample" says. "rate" is as for Load. If "sample" loops, its ends are joined. Throws if
    // the trims leave nothing.
    //
    static byte[] WriteWav(ISampleProvider audio, double length, SoundSample sample,
                           int? rate) {
        if(sample.TrimStart > 0 || sample.TrimEnd > 0) {
            // Anything shorter than a sample would count as none, which means no limit below.
            double left = length - sample.TrimStart - sample.TrimEnd;
            if(left * audio.WaveFormat.SampleRate < 1) {
                throw new InvalidDataException(NothingLeft(length));
            }
            audio = new OffsetSampleProvider(audio) {
                SkipOver = TimeSpan.FromSeconds(sample.TrimStart),
                Take     = TimeSpan.FromSeconds(left),
            };
        }
        if(rate is int wanted && wanted != audio.WaveFormat.SampleRate) {
            audio = new WdlResamplingSampleProvider(audio, wanted);
        }
        using var output = new MemoryStream();
        WaveFileWriter.WriteWavFileToStream(output, new SampleToWaveProvider16(audio));
        return sample.Loop ? JoinEnds(output.ToArray()) : output.ToArray();
    }


    // NOTHING LEFT
    // Returns the message for trims that leave nothing of a sound that is "length" seconds long.
    //
    internal static string NothingLeft(double length) {
        return string.Create(CultureInfo.InvariantCulture,
            $"Nothing is left after trimming, because it is only {length:0.00}s long.");
    }


    // JOIN ENDS
    // Returns "wav", which has 16-bit samples, ready to repeat without a click: its end is taken
    // off and mixed into its start, fading out as the start fades in. That makes it shorter by the
    // length of the fade.
    //
    static byte[] JoinEnds(byte[] wav) {
        using var reader = new WaveFileReader(new MemoryStream(wav));
        var bytes = new byte[reader.Length];
        reader.ReadExactly(bytes);
        Span<short> samples = MemoryMarshal.Cast<byte, short>(bytes.AsSpan());
        int channels = reader.WaveFormat.Channels;
        int count = samples.Length / channels;
        int fade = Math.Min((int)(LoopFadeSeconds * reader.WaveFormat.SampleRate), count / 2);

        // The end starts at full volume, to follow on from the sample before it.
        for(int i = 0; i < fade * channels; i++) {
            double part = (double)(i / channels) / fade;
            double end = samples[(count - fade) * channels + i];
            samples[i] = (short)Math.Round(samples[i] * part + end * (1 - part));
        }
        using var output = new MemoryStream();
        using(var writer = new WaveFileWriter(output, reader.WaveFormat)) {
            writer.Write(bytes, 0, (count - fade) * channels * sizeof(short));
        }
        return output.ToArray();
    }


    // FIND FILE
    // Returns the full path of the file of "sound", which is relative to "folder". Throws if there
    // is no telling what it is.
    //
    public static string FindFile(SoundEntry sound, string folder) {
        return FindFile(sound, folder, out string problem) ??
               throw new InvalidDataException(problem);
    }


    // FIND FILE
    // Does the same, but returns null instead of throwing, and sets "problem" to what is wrong, or
    // to null if nothing is.
    //
    static string FindFile(SoundEntry sound, string folder, out string problem) {
        string path = sound.Path.Trim();
        if(path == "") {
            problem = sound.Name.Trim() == ""
                ? "No sound is chosen." : $"No file is chosen for '{sound.Name.Trim()}'.";
            return null;
        }
        if(folder is null && !Path.IsPathRooted(path)) {
            problem = $"Save the script first, because '{path}' is relative to its folder.";
            return null;
        }
        problem = null;
        return Path.Combine(folder ?? "", path);
    }


    // READ VOLUME
    // Returns the percentage in "text", or null if it is empty or isn't valid. If it isn't, and
    // "problem" is null, sets that to what is wrong, so that it keeps the first mistake found.
    //
    static double? ReadVolume(string text, ref string problem) {
        double? volume = ReadNumber(text);
        if(volume is null or (>= 0 and <= 200)) return volume;
        problem ??= "The volume must be a number from 0 to 200.";
        return null;
    }


    // READ TRIM
    // Returns the seconds in "text", the value of "key", or 0 if it is empty or isn't valid. Sets
    // "problem" as ReadVolume does.
    //
    static double ReadTrim(string key, string text, ref string problem) {
        double seconds = ReadNumber(text) ?? 0;
        if(seconds is >= 0 and <= double.MaxValue) return seconds;
        problem ??= $"The {key} must be a number of seconds, 0 or more.";
        return 0;
    }


    // READ NUMBER
    // Returns the number in "text", or null if it is empty. Anything else gives NaN, which is
    // outside every range.
    //
    public static double? ReadNumber(string text) {
        text = text.Trim();
        if(text == "") return null;
        const NumberStyles style = NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign;
        return double.TryParse(text, style, CultureInfo.InvariantCulture, out double number)
            ? number : double.NaN;
    }


    // MP3 SAMPLES
    // Gives the samples of an MP3 that NLayer is decoding to NAudio.
    //
    class Mp3Samples: ISampleProvider {
        readonly MpegFile mp3;

        public WaveFormat WaveFormat { get; }


        // CONSTRUCTOR
        // Reads from "mp3", which the caller disposes of.
        //
        public Mp3Samples(MpegFile mp3) {
            this.mp3 = mp3;
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(mp3.SampleRate, mp3.Channels);
        }


        // READ
        // Puts the next samples into "buffer". Returns how many there were, which is 0 at the end.
        //
        public int Read(Span<float> buffer) {
            var samples = new float[buffer.Length];
            int count = mp3.ReadSamples(samples, 0, samples.Length);
            samples.AsSpan(0, count).CopyTo(buffer);
            return count;
        }
    }
}
