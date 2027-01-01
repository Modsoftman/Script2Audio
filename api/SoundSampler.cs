// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Gets sounds ready to be played or mixed. It lets a writer hear one before the whole script is
// turned into audio: as it is listed, or as one of the script's cues plays it.

using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NLayer;
using NVorbis;


// SOUND SAMPLE
// What to play: the file at "Path", or what the recipe there makes, at "Volume", a percentage that
// can be up to 400. If "Loop" is true it repeats, for "Seconds" in total, or until it is stopped if
// that is null. TrimStart and TrimEnd are the seconds to leave out at each end, every time it
// repeats. What is left is played Tempo times faster, Pitch semitones higher, with Effect, one of
// VoiceEffect.Names or null, and at Pan, from -100, the left, to 100, the right. Load leaves out
// the volume and the pan. RampStart and RampEnd are the seconds that it takes, with every repeat,
// to rise from silence and to fall to it. Its player has to do that.
//
public record SoundSample(string Path, double Volume, bool Loop, double? Seconds) {
    public double Tempo { get; init; } = 1;
    public double Pitch { get; init; }
    public double Pan { get; init; }
    public string Effect { get; init; }
    public double TrimStart { get; init; }
    public double TrimEnd { get; init; }
    public double RampStart { get; init; }
    public double RampEnd { get; init; }
}


// SOUND SAMPLER
// Works out what a sound or a cue plays, and gets its audio ready. Nothing here uses TaskAGI.
//
public static class SoundSampler {
    // How long the end of a loop takes to fade into its start, which hides the cut between them.
    internal const double LoopFadeSeconds = 0.01;

    // How much silence a loop of a sound that is still to be found repeats.
    const double TbdLoopSeconds = 0.1;

    // What a script has in place of the path of a sound that is still to be found.
    public const string Tbd = "[tbd]";


    // IS TBD
    // Returns whether the path of a sound says that it is still to be found, in upper or lower
    // case. It is then a sound of 0 seconds, but a loop of it still takes its time, in silence.
    //
    public static bool IsTbd(string path) {
        return SynthRecipe.IsRecipe(path) && SynthRecipe.Unwrap(path).Trim().Equals(
            SynthRecipe.TbdName, StringComparison.OrdinalIgnoreCase);
    }


    // IS FILE
    // Returns whether the path of a sound is that of a file, even if it is empty. Otherwise it is a
    // recipe to synthesize, which can also say that the sound is still to be found.
    //
    public static bool IsFile(string path) => !SynthRecipe.IsRecipe(path);


    // RESOLVE
    // Returns the full path of one that is relative to "folder", or to the current one if that is
    // null. Returns what isn't a file as it is, whatever the folder.
    //
    public static string Resolve(string folder, string path) {
        return IsTbd(path) ? Tbd : IsFile(path) ? Path.Combine(folder ?? "", path.Trim())
                                                : path.Trim();
    }


    // READ
    // Returns what the sound plays, at its default volume. Its path is relative to "folder", the
    // script's, which is null if the script has never been saved. Throws if no file is chosen, or
    // if the volume or a trim isn't valid.
    //
    public static SoundSample Read(SoundEntry sound, string folder) {
        return TryRead(sound, folder, out string problem) ??
               throw new InvalidDataException(problem);
    }


    // READ
    // Returns what the cue plays, with "folder" as for a sound. Its volume multiplies the sound's.
    // A loop without a length is allowed even if the script would wait for it forever, because here
    // it can be stopped by hand. Throws if the cue doesn't play its sound, or has a mistake in what
    // it would play.
    //
    public static SoundSample Read(SoundCue cue, string folder) {
        return TryRead(cue, folder, out string problem) ??
               throw new InvalidDataException(problem);
    }


    // TRY READ
    // Does the same as Read, but returns null instead of throwing, and sets "problem" to what Read
    // would have said, or to null if there is nothing wrong. The GUI asks this after every letter
    // that is typed, when a mistake is only to be expected, and an exception each time would be
    // slow and would get in the way of debugging. "document" has the tempos, volumes and
    // pitch of the script and of all the sounds. Each is left out if it has a mistake, and all are
    // if that is null.
    //
    public static SoundSample TryRead(SoundEntry sound, string folder, out string problem,
                                      ScriptDocument document = null) {
        string path = FindFile(sound, folder, out problem);
        double tempo = (ScriptParser.ReadTempo(document?.Options.Tempo ?? "") ?? 1) *
                       (ScriptParser.ReadTempo(document?.SoundOptions.Tempo ?? "") ?? 1) *
                       ReadTempo(sound.Tempo, ref problem);
        if(!ScriptParser.IsTempo(tempo)) {
            problem ??= "There is a mistake: " +
                        ScriptParser.DescribeTempo(ScriptParser.SoundTempos, tempo);
        }
        double pitch = (ScriptParser.ReadPitch(document?.SoundOptions.Pitch ?? "") ?? 0) +
                       ReadPitch(sound.Pitch, ref problem);
        if(!ScriptParser.IsPitch(pitch)) {
            problem ??= "There is a mistake: " +
                        ScriptParser.DescribePitch(ScriptParser.SoundPitches, pitch);
        }
        double? pan = ReadPan(sound.Pan, ref problem);
        string effect = ReadEffect(sound.Effect, ref problem);
        double? volume = ReadVolume(sound.Volume, ref problem);
        double trimStart = ReadTrim("trim-start", sound.TrimStart, ref problem);
        double trimEnd = ReadTrim("trim-end", sound.TrimEnd, ref problem);
        if(problem is not null) return null;
        return new SoundSample(path, SharedVolume(document) * (volume ?? 100) / 100, Loop: false,
                               Seconds: null) {
            Tempo     = tempo,
            Pitch     = pitch,
            Pan       = pan ?? 0,
            Effect    = effect,
            TrimStart = trimStart,
            TrimEnd   = trimEnd,
        };
    }


    // SHARED VOLUME
    // Returns the percentage that the volume of every sound is multiplied by, which is those of the
    // script and of all the sounds together. Each is left out if it has a mistake, and both are if
    // "document" is null.
    //
    public static double SharedVolume(ScriptDocument document) {
        return (ScriptParser.ReadVolume(document?.Options.Volume ?? "") ?? 100) *
               (ScriptParser.ReadVolume(document?.SoundOptions.Volume ?? "") ?? 100) / 100;
    }


    // READ TEMPO
    // Returns 1 if the text isn't a tempo that can be used, and says so in "problem" unless there
    // is one already or the text isn't a number at all.
    //
    static double ReadTempo(string text, ref string problem) {
        if(ScriptParser.ReadTempo(text) is double tempo) return tempo;
        if(ReadNumber(text) is not null) {
            problem ??= "The tempo must be a number " +
                $"{ScriptParser.DescribeRange(ScriptParser.MinTempo, ScriptParser.MaxTempo)}.";
        }
        return 1;
    }


    // READ PITCH
    // Does the same for a pitch, but returns 0 if it can't be used.
    //
    static double ReadPitch(string text, ref string problem) {
        if(ScriptParser.ReadPitch(text) is double pitch) return pitch;
        if(ReadNumber(text) is not null) {
            problem ??= "The pitch must be a number " +
                $"{ScriptParser.DescribeRange(ScriptParser.MinPitch, ScriptParser.MaxPitch)}.";
        }
        return 0;
    }


    // READ PAN
    // Does the same for a pan, but returns null if there is none that can be used.
    //
    static double? ReadPan(string text, ref string problem) {
        if(ScriptParser.ReadPan(text) is double pan) return pan;
        if(ReadNumber(text) is not null) {
            problem ??= "The pan must be a number " +
                $"{ScriptParser.DescribeRange(ScriptParser.MinPan, ScriptParser.MaxPan)}.";
        }
        return null;
    }


    // READ EFFECT
    // Returns null for no effect, and also if the text isn't the name of one, which it says in
    // "problem" unless there is one already.
    //
    static string ReadEffect(string text, ref string problem) {
        if(VoiceEffect.TryRead(text, out string effect)) return effect;
        problem ??= $"T{ScriptParser.WrongEffect[1..]}.";
        return null;
    }


    // TRY READ
    // Does the same for a cue, whose own tempo and pitch go with those of its sound, and whose pan
    // and effect replace it. The tempo of the script makes a loop with a length, and the ramps,
    // shorter or longer too.
    //
    public static SoundSample TryRead(SoundCue cue, string folder, out string problem,
                                      ScriptDocument document = null) {
        problem = cue switch {
            { IsPause: true } => "A pause has no sound.",
            { Stop: true }    => "The cue stops the sound.",
            { Wait: true }    => "The cue waits for the sound to end.",
            _                 => null,
        };
        if(problem is not null) return null;
        SoundSample sound = TryRead(cue.Sound, folder, out problem, document);
        double tempo = (sound?.Tempo ?? 1) * ReadTempo(cue.Tempo, ref problem);
        double pitch = (sound?.Pitch ?? 0) + ReadPitch(cue.Pitch, ref problem);
        if(!ScriptParser.IsTempo(tempo)) {
            problem ??= "There is a mistake: " +
                        ScriptParser.DescribeTempo(ScriptParser.CueTempos, tempo);
        }
        if(!ScriptParser.IsPitch(pitch)) {
            problem ??= "There is a mistake: " +
                        ScriptParser.DescribePitch(ScriptParser.CuePitches, pitch);
        }
        double? pan = ReadPan(cue.Pan, ref problem);
        string effect = ReadEffect(cue.Effect, ref problem);
        double? volume = ReadVolume(cue.Volume, ref problem);
        double? seconds = cue.Loop ? ReadNumber(cue.LoopSeconds) : null;
        if(seconds is not null && !(seconds >= 0 && seconds <= double.MaxValue)) {
            problem ??= "The loop must be a number of seconds, 0 or more.";
        }
        double rampStart = ReadTrim("ramp-start", cue.RampStart, ref problem);
        double rampEnd = ReadTrim("ramp-end", cue.RampEnd, ref problem);
        if(ScriptParser.DescribeRampMistake(stop: false, cue.Loop, seconds, rampStart,
                                            rampEnd) is string mistake) {
            problem ??= "There is a mistake: " + mistake;
        }
        if(seconds == 0) {
            problem ??= "A loop of 0 seconds only sets the volume, so there is nothing to play.";
        }
        if(problem is not null) return null;
        double timing = ScriptParser.ReadTempo(document?.Options.Tempo ?? "") ?? 1;
        return sound with {
            Volume    = sound.Volume * (volume ?? 100) / 100,
            Loop      = cue.Loop,
            Seconds   = seconds / timing,
            Tempo     = tempo,
            Pitch     = pitch,
            Pan       = pan ?? sound.Pan,
            Effect    = cue.Effect.Trim() == "" ? sound.Effect : effect,
            RampStart = rampStart / timing,
            RampEnd   = rampEnd / timing,
        };
    }


    // LOAD
    // Returns the audio of the sound, trimmed and at its tempo and pitch but as loud as it is in
    // its file, as a WAV with 16-bit samples, for a SoundQueue to play once or repeat. If it
    // repeats, its end leads into its start. "rate" is how many samples a second to have, or null
    // for as many as the file has. One that is still to be found has no samples, or some silence to
    // repeat if it loops, and its trims don't matter. Throws if its file can't be read, or isn't an
    // MP3, Ogg Vorbis file, FLAC or WAV that can be used, or if the trims leave nothing of it. A
    // recipe is taken from "sounds", unless that is null, so that it is only made once.
    //
    public static byte[] Load(SoundSample sample, int? rate = null, SoundCache sounds = null) {
        if(IsTbd(sample.Path)) return MakeTbd(sample, rate ?? MixLayout.Rate);
        if(sounds is not null && !IsFile(sample.Path)) {
            DecodedSound made = sounds.Get(sample.Path, sample.Loop);
            using var stream = new RawSourceWaveStream(new MemoryStream(made.Samples), made.Format);
            return WriteWav(stream.ToSampleProvider(), made.Seconds, sample, rate);
        }
        byte[] file = ReadSound(sample.Path, sample.Loop);
        if(!IsWav(file)) return LoadMp3(file, sample, rate);
        return UseWav(file, wav => WriteWav(wav.ToSampleProvider(), wav.TotalTime.TotalSeconds,
                                            sample, rate));
    }


    // MAKE TBD
    // Returns what Load does for a sound that is still to be found.
    //
    static byte[] MakeTbd(SoundSample sample, int rate) {
        using var output = new MemoryStream();
        using(var writer = new WaveFileWriter(output, new WaveFormat(rate, 16, 1))) {
            if(sample.Loop) writer.Write(new byte[(int)(TbdLoopSeconds * rate) * sizeof(short)]);
        }
        return output.ToArray();
    }


    // LOAD TO PLAY
    // Returns the part of the sound that the sample plays, at its tempo, pitch, pan and volume and
    // with its effect, as a WAV with 16-bit samples, to play by itself. If it repeats, its end
    // leads into its start. Like Mixer, this turns down what would be too loud. Throws if the trims
    // leave nothing of it.
    //
    public static byte[] LoadToPlay(DecodedSound sound, SoundSample sample) {
        if(VoiceEffect.HasEchoes(sample.Effect)) sound = ToMixRate(sound);
        (int channels, int rate) = (sound.Format.Channels, sound.Format.SampleRate);
        double trimStart = Math.Max(sample.TrimStart, sound.Padding.Start);
        double trimEnd = Math.Max(sample.TrimEnd, sound.Padding.End);
        ReadOnlySpan<short> kept = MemoryMarshal.Cast<byte, short>(sound.Samples);
        if(trimStart > 0 || trimEnd > 0) {
            double left = sound.Seconds - trimStart - trimEnd;
            if(left * rate < 1) throw new InvalidDataException(NothingLeft(sound.Seconds));
            kept = kept[(int)Math.Min(Count(trimStart), kept.Length)..];
            kept = kept[..(int)Math.Min(Count(left), kept.Length)];
        }

        // This is a copy, as the sound is kept.
        if(sample.Tempo != 1 || sample.Pitch != 0) {
            kept = TempoChanger.Change(kept, channels, rate, sample.Tempo, sample.Pitch,
                                       isSpeech: false);
        }
        byte[] bytes = MemoryMarshal.AsBytes(kept).ToArray();
        Span<short> samples = MemoryMarshal.Cast<byte, short>(bytes.AsSpan());
        if(sample.Loop) samples = samples[..JoinEnds(samples, channels, rate)];
        VoiceEffect.Apply(sample.Effect, samples, channels, rate, sample.Loop);
        short[] echoes = sample.Loop ? null
                                     : VoiceEffect.FindEchoes(sample.Effect, samples, channels);
        double level = Loudness.ToGain(sample.Volume);
        WaveFormat format = sound.Format;
        if(sample.Pan != 0) {
            Panning panning = Panning.Find(sample.Pan, channels);
            bytes = MemoryMarshal.AsBytes(panning.Apply(samples, channels).AsSpan()).ToArray();
            samples = MemoryMarshal.Cast<byte, short>(bytes.AsSpan());
            level *= panning.Most;
            channels = 2;
            format = new WaveFormat(rate, 16, channels);
        }
        if(echoes is not null) {
            // The echoes aren't panned. Both are halved, so that there is room for them together.
            double most = sample.Pan == 0
                ? 1 : Panning.Find(sample.Pan, sound.Format.Channels).Most;
            for(int i = 0; i < echoes.Length; i++) {
                int from = i / 2 * channels + i % 2 * (channels - 1);
                double dry = from < samples.Length ? samples[from] : 0;
                echoes[i] = (short)Math.Round((dry + echoes[i] / most) / 2);
            }
            bytes = MemoryMarshal.AsBytes(echoes.AsSpan()).ToArray();
            samples = MemoryMarshal.Cast<byte, short>(bytes.AsSpan());
            level *= 2;
            channels = 2;
            format = new WaveFormat(rate, 16, channels);
        }
        Limiter.LimitAll(samples, level, channels, rate);
        using var output = new MemoryStream(bytes.Length + 100); // with room for the header
        using(var writer = new WaveFileWriter(output, format)) {
            writer.Write(bytes, 0, samples.Length * sizeof(short));
        }
        return output.ToArray();

        // Returns how many samples there are in "seconds". A TimeSpan rounds them first, as a
        // double can be just below what was meant.
        long Count(double seconds) {
            return (long)(TimeSpan.FromSeconds(seconds).TotalSeconds * rate) * channels;
        }
    }


    // LOAD TO PLAY
    // Returns an MP3 at "tempo" times its speed, "pitch" semitones higher and at "volume", a
    // percentage, as a WAV to play by itself, at "pan" and with "effect", as for a sound. Throws if
    // it can't be used.
    //
    public static byte[] LoadToPlay(byte[] speech, double tempo, double pitch, double volume,
                                    double pan = 0, string effect = null) {
        ClipAudio clip = ClipAudio.LoadSpeech(speech, tempo, pitch);
        var format = new WaveFormat(MixLayout.Rate, 16, clip.Channels);
        var sound = new DecodedSound(clip.Pieces[0].Samples.ToArray(), format,
                                     MixLayout.ToSeconds(clip.Length), default);
        return LoadToPlay(sound, new SoundSample(null, volume, Loop: false, Seconds: null) {
            Pan    = pan,
            Effect = effect,
        });
    }


    // TO MIX RATE
    // Returns the sound at the rate of the mix, which is the same one if it has that already.
    //
    static DecodedSound ToMixRate(DecodedSound sound) {
        if(sound.Format.SampleRate == MixLayout.Rate) return sound;
        using var stream = new RawSourceWaveStream(new MemoryStream(sound.Samples), sound.Format);
        var resampled = new WdlResamplingSampleProvider(stream.ToSampleProvider(), MixLayout.Rate);
        return new DecodedSound(ReadSamples(resampled), Make16Bit(resampled.WaveFormat),
                                sound.Seconds, sound.Padding);
    }


    // ADD SILENCE
    // The WAV has to have 16-bit samples.
    //
    internal static byte[] AddSilence(byte[] wav, double seconds) {
        using var reader = new WaveFileReader(new MemoryStream(wav));
        using var output = new MemoryStream();
        using(var writer = new WaveFileWriter(output, reader.WaveFormat)) {
            reader.CopyTo(writer);
            writer.Write(new byte[(int)(seconds * reader.WaveFormat.SampleRate) *
                                  reader.WaveFormat.BlockAlign]);
        }
        return output.ToArray();
    }


    // FIND SECONDS
    // Returns how long the contents of a WAV are.
    //
    public static double FindSeconds(byte[] wav) {
        using var reader = new WaveFileReader(new MemoryStream(wav));
        return reader.TotalTime.TotalSeconds;
    }


    // LOAD MP3
    // Returns the audio of the contents of an MP3, with the rest as for Load. Throws if it isn't an
    // MP3, or if the trims leave nothing of it.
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
    // Returns how many seconds long a sound file is, before any trimming, or a recipe that is
    // played once. Throws if it can't be read, or isn't one that can be used.
    //
    public static double Measure(string path) {
        byte[] file = ReadSound(path);
        if(IsWav(file)) return UseWav(file, wav => wav.TotalTime.TotalSeconds);
        var audio = new Mp3Joiner();
        audio.Add(file);
        return audio.Seconds;
    }


    // DECODE
    // Returns the whole of a sound file, or of a recipe, for which "loop" is as for ReadSound.
    // Throws if it can't be read, or isn't one that can be used, or if "cancel" is cancelled while
    // it is made from a recipe. SoundCache calls this, and keeps it.
    //
    internal static DecodedSound Decode(string path, bool loop, CancellationToken cancel) {
        byte[] file = ReadSound(path, loop, cancel);
        if(IsWav(file)) return DecodeWav(file);
        var audio = new Mp3Joiner();
        audio.Add(file);
        using var mp3 = new MpegFile(new MemoryStream(audio.ToArray()));
        var samples = new Mp3Samples(mp3);
        return new DecodedSound(ReadSamples(samples), Make16Bit(samples.WaveFormat), audio.Seconds,
                                audio.Padding);
    }


    // DECODE WAV
    // Does that with the contents of a WAV. "isSlow" is as for DecodedSound.
    //
    internal static DecodedSound DecodeWav(byte[] file, bool isSlow = false) {
        return UseWav(file, wav => new DecodedSound(ReadSamples(wav), Make16Bit(wav.WaveFormat),
                                                    wav.TotalTime.TotalSeconds, default) {
            IsSlow = isSlow,
        });
    }


    // MAKE 16 BIT
    // Returns the format of 16-bit samples with the same channels and rate.
    //
    static WaveFormat Make16Bit(WaveFormat format) {
        return new WaveFormat(format.SampleRate, 16, format.Channels);
    }


    // MAKE 16 BIT
    // Puts the samples into "room" as 16-bit ones, and returns the bytes of those.
    //
    static ReadOnlySpan<byte> Make16Bit(ReadOnlySpan<float> samples, short[] room) {
        for(int i = 0; i < samples.Length; i++) {
            float sample = samples[i];
            room[i] = (short)((sample > 1 ? 1 : sample < -1 ? -1 : sample) * short.MaxValue);
        }
        return MemoryMarshal.AsBytes(room.AsSpan(0, samples.Length));
    }


    // READ SAMPLES
    // Returns all the samples as 16-bit ones.
    //
    static byte[] ReadSamples(WaveFileReader wav) {
        WaveFormat format = wav.WaveFormat;
        if(format.Encoding != WaveFormatEncoding.Pcm || format.BitsPerSample != 16) {
            return ReadSamples(wav.ToSampleProvider());
        }
        var samples = new byte[wav.Length];
        int count = wav.ReadAtLeast(samples, samples.Length, throwOnEndOfStream: false);
        // A file that is cut off can end partway through a sample.
        return samples[..(count - count % format.BlockAlign)];
    }


    // READ SAMPLES
    // Returns all the samples as 16-bit ones.
    //
    static byte[] ReadSamples(ISampleProvider audio) {
        using var output = new MemoryStream();
        var buffer = new float[4096 * audio.WaveFormat.Channels];
        var samples = new short[buffer.Length];
        while(audio.Read(buffer) is int count and > 0) {
            output.Write(Make16Bit(buffer.AsSpan(0, count), samples));
        }
        return output.ToArray();
    }


    // READ SOUND
    // Returns the contents of a file, as a WAV if it is an Ogg file or a FLAC, so that only MP3s
    // and WAVs have to be handled from there. If "path" is a recipe, returns what it makes, also as
    // a WAV, and "loop" is whether that is to be repeated, which only matters here. Throws if there
    // is no file, it can't be read, or it is an Ogg file or a FLAC that can't be used, if the
    // recipe has a mistake, or if "cancel" is cancelled while the recipe is made.
    //
    internal static byte[] ReadSound(string path, bool loop = false,
                                     CancellationToken cancel = default) {
        if(SynthRecipe.IsRecipe(path)) return Synthesize(SynthRecipe.Parse(path), loop, cancel);
        if(!File.Exists(path)) throw new InvalidDataException($"There is no file '{path}'.");
        byte[] file = File.ReadAllBytes(path);
        if(file.AsSpan().StartsWith("OggS"u8)) return DecodeOgg(file);
        int flac = FlacDecoder.FindStart(file);
        return flac >= 0 ? FlacDecoder.Decode(file, flac) : file;
    }


    // SYNTHESIZE
    // Returns a WAV with 16-bit samples. If "loop" is true, it has as much more at the end as
    // JoinEnds takes off, so that it stays in time and nothing changes where it repeats. Throws if
    // "cancel" is cancelled.
    //
    static byte[] Synthesize(SynthRecipe recipe, bool loop, CancellationToken cancel) {
        short[] samples = Synthesizer.Render(recipe, loop,
                                             (int)(LoopFadeSeconds * Synthesizer.Rate), cancel);
        using var output = new MemoryStream();
        var format = new WaveFormat(Synthesizer.Rate, 16, Synthesizer.Channels);
        using(var writer = new WaveFileWriter(output, format)) {
            writer.Write(MemoryMarshal.AsBytes(samples.AsSpan()));
        }
        return output.ToArray();
    }


    // DECODE OGG
    // Returns the audio of the contents of an Ogg file as a WAV with 16-bit samples. Throws if it
    // isn't Ogg Vorbis, or if only some of it could be decoded.
    //
    static byte[] DecodeOgg(byte[] file) {
        using var output = new MemoryStream();
        long count = 0;
        bool hasMore;
        try {
            using var reader = new VorbisReader(new MemoryStream(file));
            var buffer = new float[4096 * reader.Channels];
            var samples = new short[buffer.Length];
            var format = new WaveFormat(reader.SampleRate, 16, reader.Channels);
            using var writer = new WaveFileWriter(output, format);
            while(reader.ReadSamples(buffer, 0, buffer.Length) is int read and > 0) {
                writer.Write(Make16Bit(buffer.AsSpan(0, read), samples));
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
    // Returns how many samples of each channel an Ogg Vorbis file should have, as its last page
    // says, or 0 if that page is cut off before it says so.
    //
    static long FindOggEnd(byte[] file) {
        // A page starts with its name, a version and some flags, and then says this.
        const int place = 6;
        ReadOnlySpan<byte> page = file.AsSpan(file.AsSpan().LastIndexOf("OggS"u8));
        return page.Length < place + sizeof(long)
            ? 0 : BinaryPrimitives.ReadInt64LittleEndian(page[place..]);
    }


    // IS WAV
    // Goes by the contents of the file. What a file is called can be wrong.
    //
    public static bool IsWav(byte[] file) {
        return file.AsSpan().StartsWith("RIFF"u8);
    }


    // USE WAV
    // Returns what "use" makes of a WAV, which it is given opened. Throws if it can't be read.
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
    // Returns audio that is "length" seconds long as a WAV with 16-bit samples. It is trimmed, and
    // then made faster. "rate" is as for Load. If the sample loops, its ends are joined. Throws if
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
        byte[] wav = output.ToArray();
        bool isChanged = sample.Loop || sample.Tempo != 1 || sample.Pitch != 0 ||
                         sample.Effect is not null;
        return isChanged ? Finish(wav, sample) : wav;
    }


    // NOTHING LEFT
    // Returns the message for trims that leave nothing of a sound that is "length" seconds long.
    //
    internal static string NothingLeft(double length) {
        return string.Create(CultureInfo.InvariantCulture,
            $"Nothing is left after trimming, because it is only {length:0.00}s long.");
    }


    // FINISH
    // Returns a WAV with 16-bit samples at the tempo and pitch of the sample and with its effect,
    // and ready to repeat without a click if that loops.
    //
    static byte[] Finish(byte[] wav, SoundSample sample) {
        using var reader = new WaveFileReader(new MemoryStream(wav));
        var bytes = new byte[reader.Length];
        reader.ReadExactly(bytes);
        (int channels, int rate) = (reader.WaveFormat.Channels, reader.WaveFormat.SampleRate);
        Span<short> samples = MemoryMarshal.Cast<byte, short>(bytes.AsSpan());
        if(sample.Tempo != 1 || sample.Pitch != 0) {
            samples = TempoChanger.Change(samples, channels, rate, sample.Tempo, sample.Pitch,
                                          isSpeech: false);
        }
        if(sample.Loop) samples = samples[..JoinEnds(samples, channels, rate)];
        VoiceEffect.Apply(sample.Effect, samples, channels, rate, sample.Loop);
        using var output = new MemoryStream();
        using(var writer = new WaveFileWriter(output, reader.WaveFormat)) {
            writer.Write(MemoryMarshal.AsBytes(samples));
        }
        return output.ToArray();
    }


    // JOIN ENDS
    // Makes the samples ready to repeat without a click: the end is mixed into the start, fading
    // out as the start fades in. "rate" is in samples of each channel a second. Returns how many
    // samples are left without that end.
    //
    static int JoinEnds(Span<short> samples, int channels, int rate) {
        int count = samples.Length / channels;
        int fade = Math.Min((int)(LoopFadeSeconds * rate), count / 2);

        // The end starts at full volume, to follow on from the sample before it.
        for(int i = 0; i < fade * channels; i++) {
            double part = (double)(i / channels) / fade;
            double end = samples[(count - fade) * channels + i];
            samples[i] = (short)Math.Round(samples[i] * part + end * (1 - part));
        }
        return (count - fade) * channels;
    }


    // FIND FILE
    // Returns the full path of the sound's file, which is relative to "folder", or its recipe.
    // Throws if there is no telling what it is, or if the recipe has a mistake.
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
        if(IsTbd(path)) {
            string name = sound.Name.Trim() == "" ? "This sound" : $"'{sound.Name.Trim()}'";
            problem = $"{name} is {Tbd}, so it is silent until you choose a sound.";
            return null;
        }
        if(SynthRecipe.IsRecipe(path)) {
            return SynthRecipe.TryParse(path, out problem) is null ? null : path;
        }
        if(folder is null && !Path.IsPathRooted(path)) {
            problem = $"Save the script first, because '{path}' is relative to its folder.";
            return null;
        }
        problem = null;
        return Path.Combine(folder ?? "", path);
    }


    // READ VOLUME
    // Returns the percentage, or null if the text is empty or isn't valid. If it isn't, and
    // "problem" is null, sets that to what is wrong, so that it keeps the first mistake found.
    //
    static double? ReadVolume(string text, ref string problem) {
        double? volume = ReadNumber(text);
        if(volume is null or (>= 0 and <= ScriptParser.MaxVolume)) return volume;
        problem ??= $"The volume must be a number from 0 to {ScriptParser.MaxVolume}.";
        return null;
    }


    // READ TRIM
    // Returns the seconds that "key" is given, or 0 if the text is empty or isn't valid. Sets
    // "problem" as ReadVolume does.
    //
    static double ReadTrim(string key, string text, ref string problem) {
        double seconds = ReadNumber(text) ?? 0;
        if(seconds is >= 0 and <= double.MaxValue) return seconds;
        problem ??= $"The {key} must be a number of seconds, 0 or more.";
        return 0;
    }


    // READ NUMBER
    // Returns null if the text is empty. Anything but a number gives NaN, which is outside every
    // range.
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
        // The caller disposes of the file.
        //
        public Mp3Samples(MpegFile mp3) {
            this.mp3 = mp3;
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(mp3.SampleRate, mp3.Channels);
        }


        // READ
        // Returns how many samples there were, which is 0 at the end.
        //
        public int Read(Span<float> buffer) {
            var samples = new float[buffer.Length];
            int count = mp3.ReadSamples(samples, 0, samples.Length);
            samples.AsSpan(0, count).CopyTo(buffer);
            return count;
        }
    }
}
