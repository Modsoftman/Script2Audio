// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for working out what a sound or a cue plays, and for getting its audio ready.

using System;
using System.IO;
using System.Linq;
using NAudio.Wave;
using Xunit;

public sealed class SoundSamplerTests: IDisposable {
    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    // Reads the cue "text" in a script whose only sound is "sound".
    SoundSample ReadCue(string sound, string text) {
        var document = new ScriptDocument();
        document.Sounds.Add(new SoundEntry { Text = sound });
        return SoundSampler.Read(new ScriptEntry(document, text).Cue, folder);
    }

    [Theory]
    [InlineData("1.25", 4)]
    [InlineData("9", 5)]
    public void TheScriptsTempoShortensATimedLoop(string tempo, double seconds) {
        var document = new ScriptDocument { Options = { Tempo = tempo } };
        document.Sounds.Add(new SoundEntry { Text = "a: a.mp3; trim-start=1" });
        SoundSample sample = SoundSampler.TryRead(new ScriptEntry(document, "{a; loop=5}").Cue,
                                                  folder, out _, document);
        Assert.Equal((seconds, 1), (sample.Seconds, sample.TrimStart));
    }

    [Fact]
    public void ASoundPlaysOnceAtItsOwnVolume() {
        string path = Path.Combine(folder, "a.mp3");
        Assert.Equal(new SoundSample(path, 100, false, null),
                     SoundSampler.Read(new SoundEntry { Text = "a: a.mp3" }, folder));
        Assert.Equal(new SoundSample(path, 80, false, null),
                     SoundSampler.Read(new SoundEntry { Text = "a: a.mp3; volume=80" }, folder));
        // A full path doesn't need the script to have been saved.
        Assert.Equal(path, SoundSampler.Read(new SoundEntry { Path = path }, null).Path);
    }

    [Theory]
    [InlineData("{a}", 80, false, null)]
    [InlineData("{a; under; volume=50}", 40, false, null)]
    [InlineData("{a; volume=200}", 160, false, null)]
    [InlineData("{a; loop=2.5}", 80, true, 2.5)]
    [InlineData("{a; under; loop}", 80, true, null)]
    [InlineData("{a; loop}", 80, true, null)]
    public void ACuePlaysWithItsOptions(string cue, double volume, bool loop, double? seconds) {
        Assert.Equal(new SoundSample(Path.Combine(folder, "a.mp3"), volume, loop, seconds),
                     ReadCue("a: a.mp3; volume=80", cue));
    }

    [Theory]
    [InlineData("a: a.mp3", "{a; stop}", "stops")]
    [InlineData("a: a.mp3", "{a; wait}", "waits")]
    [InlineData("a: a.mp3", "{pause 1}", "no sound")]
    [InlineData("a:", "{a}", "No file is chosen for 'a'")]
    [InlineData("a: a.mp3; volume=201", "{a}", "volume")]
    [InlineData("a: a.mp3", "{a; volume=loud}", "volume")]
    [InlineData("a: a.mp3; trim-start=-1", "{a}", "trim-start")]
    [InlineData("a: a.mp3; trim-end=1s", "{a}", "trim-end")]
    [InlineData("a: a.mp3", "{a; loop=0}", "nothing to play")]
    [InlineData("a: a.mp3", "{a; loop=-1}", "loop")]
    [InlineData("a: a.mp3", "{a; ramp-start=x}", "ramp-start")]
    [InlineData("a: a.mp3", "{a; loop=1; ramp-end=2}", "take 2 seconds")]
    [InlineData("a: a.mp3", "{a; loop=NaN}", "loop")]
    public void ExplainsMistakes(string sound, string cue, string message) {
        Assert.Contains(message, Assert.Throws<InvalidDataException>(
            () => ReadCue(sound, cue)).Message);

        // TryRead says the same without throwing.
        var document = new ScriptDocument();
        document.Sounds.Add(new SoundEntry { Text = sound });
        Assert.Null(SoundSampler.TryRead(new ScriptEntry(document, cue).Cue, folder,
                                         out string problem));
        Assert.Contains(message, problem);
    }

    [Fact]
    public void TryReadGivesTheFirstMistake() {
        var sound = new SoundEntry { Text = "a:; volume=201; trim-end=x" };
        Assert.Null(SoundSampler.TryRead(sound, folder, out string problem));
        Assert.Equal("No file is chosen for 'a'.", problem);
        sound = new SoundEntry { Text = "a: a.mp3; volume=201; trim-end=x" };
        Assert.Null(SoundSampler.TryRead(sound, folder, out problem));
        Assert.Contains("volume", problem);
    }

    [Fact]
    public void TryReadSaysNothingIsWrong() {
        var sound = new SoundEntry { Text = "a: a.mp3; volume=80" };
        Assert.Equal(SoundSampler.Read(sound, folder),
                     SoundSampler.TryRead(sound, folder, out string problem));
        Assert.Null(problem);
    }

    [Fact]
    public void ARelativePathNeedsAFolder() {
        Assert.Contains("Save the script first", Assert.Throws<InvalidDataException>(
            () => SoundSampler.Read(new SoundEntry { Text = "a: a.mp3" }, null)).Message);
    }

    [Fact]
    public void ACueTrimsAsItsSoundSays() {
        SoundSample sample = ReadCue("a: a.mp3; trim-start=0.5; trim-end=1.25", "{a; loop}");
        Assert.Equal((0.5, 1.25, true), (sample.TrimStart, sample.TrimEnd, sample.Loop));
    }

    static byte[] LoadToPlay(SoundSample sample) {
        return SoundSampler.LoadToPlay(new SoundCache().Get(sample.Path), sample);
    }

    // What is played by itself is made in another way from what is mixed, but sounds the same.
    [Theory]
    [InlineData("mp3", 0, 0, false)]
    [InlineData("mp3", 0.3, 0.2, true)]
    [InlineData("ogg", 0, 0, true)]
    [InlineData("ogg", 0.3, 0.2, false)]
    [InlineData("flac", 0, 0, true)]
    [InlineData("flac", 0.3, 0.2, false)]
    [InlineData("wav", 0, 0, true)]
    [InlineData("wav", 0.3, 0.2, true)]
    [InlineData("float", 0.3, 0.2, false)]
    public void PlaysTheSameAsTheMix(string kind, double trimStart, double trimEnd, bool loop) {
        string path = Path.Combine(folder, "a");
        byte[] wav = Tones.Wav(400, 1, 0.5, rate: 48000, channels: 2);
        File.WriteAllBytes(path, kind switch {
            "mp3"   => Tones.Mp3(400, 1, level: 0.5),
            "ogg"   => Ogg(wav),
            "flac"  => Encode(wav, AudioFormat.Flac),
            "float" => FloatWav(wav),
            _       => wav,
        });
        var sample = new SoundSample(path, 100, loop, null) {
            TrimStart = trimStart,
            TrimEnd   = trimEnd,
        };
        float[] mixed = Samples(SoundSampler.Load(sample)), played = Samples(LoadToPlay(sample));
        Assert.InRange(played.Length, mixed.Length - 2, mixed.Length + 2);
        Assert.InRange(mixed.Zip(played, (a, b) => Math.Abs(a - b)).Max(), 0, 4 / 32768f);
    }

    // The first second is another tone, and the trim takes away exactly that, whatever the tempo.
    [Theory]
    [InlineData("1.25", false)]
    [InlineData("1.25", true)]
    [InlineData("1.5", false)]
    public void ASoundPlaysAtItsTempoAfterItIsTrimmed(string own, bool loop) {
        File.WriteAllBytes(Path.Combine(folder, "a.wav"), [
            .. Tones.Wav(400, 3, time => time < 1 ? 0 : 0.5, rate: 48000)]);
        var document = new ScriptDocument {
            Options = { Tempo = "2" },
            SoundOptions = { Tempo = "0.75" },
            VoiceOptions = { Tempo = "0.5" }, // which isn't for sounds
        };
        document.Sounds.Add(new SoundEntry { Text = $"a: a.wav; tempo={own}; trim-start=1" });
        SoundSample sample = SoundSampler.TryRead(
            new ScriptEntry(document, loop ? "{a; loop}" : "{a}").Cue, folder, out string problem,
            document);
        if(own == "1.5") {
            Assert.Contains("multiply to 2.25", problem);
            return;
        }
        foreach(byte[] wav in new[] { SoundSampler.Load(sample), LoadToPlay(sample) }) {
            float[] samples = Samples(wav);
            Assert.Equal(2 / 1.875, Tones.Length(samples), 0.02);
            Assert.Equal(0.5, Tones.Level(samples, 400, 0.05), 0.02);
            Assert.Equal(0.5, Tones.Level(samples, 400, 0.95), 0.02);
        }
    }

    static byte[] FloatWav(byte[] wav) {
        using var reader = new WaveFileReader(new MemoryStream(wav));
        using var output = new MemoryStream();
        WaveFileWriter.WriteWavFileToStream(output, reader.ToSampleProvider().ToWaveProvider());
        return output.ToArray();
    }

    // Writes "file", and returns it as it is loaded at "volume" with these trims.
    byte[] Load(byte[] file, double volume, double trimStart = 0, double trimEnd = 0) {
        string path = Path.Combine(folder, "a");
        File.WriteAllBytes(path, file);
        return LoadToPlay(new SoundSample(path, volume, false, null) {
            TrimStart = trimStart,
            TrimEnd   = trimEnd,
        });
    }

    // The WAV is ten stereo samples, at 1000 a second.
    [Theory]
    [InlineData(0, 0, 0, 10)]
    [InlineData(0.003, 0, 3, 7)]
    [InlineData(0, 0.002, 0, 8)]
    [InlineData(0.003, 0.002, 3, 5)]
    [InlineData(0.009, 0, 9, 1)]
    public void TrimsAWav(double trimStart, double trimEnd, int first, int count) {
        byte[] wav = StereoWav();
        float[] samples = Samples(Load(wav, 100, trimStart, trimEnd));
        Assert.Equal(Enumerable.Range(first * 2, count * 2),
                     samples.Select(sample => (int)Math.Round(sample * 100)));
        Assert.Equal(0.01, SoundSampler.Measure(Path.Combine(folder, "a")), 6);
    }

    static byte[] StereoWav() {
        using var output = new MemoryStream();
        using(var writer = new WaveFileWriter(output, new WaveFormat(1000, 16, 2))) {
            for(int i = 0; i < 20; i++) writer.WriteSample(i / 100f);
        }
        return output.ToArray();
    }

    // Each frame of the fake MP3 is 24 ms, so this cuts between frames and inside them.
    [Theory]
    [InlineData(0.048, 0, 0.192)]
    [InlineData(0.01, 0.05, 0.18)]
    public void TrimsAnMp3(double trimStart, double trimEnd, double seconds) {
        byte[] wav = Load(FakeMp3.Clip(10), 100, trimStart, trimEnd);
        Assert.Equal(0.24, SoundSampler.Measure(Path.Combine(folder, "a")), 6);
        Assert.Equal(48000 * seconds, Samples(wav).Length, 1.0);
    }

    // Returns "wav", which has 48000 samples a second, as an Ogg Vorbis file. "damaged" is which of
    // its bytes to change, if any.
    static byte[] Ogg(byte[] wav, int damaged = -1) {
        byte[] file = Encode(wav, AudioFormat.Ogg);
        if(damaged >= 0) file[damaged] ^= 255;
        return file;
    }

    // Returns "wav", which has 48000 samples a second, as a file of "format".
    static byte[] Encode(byte[] wav, AudioFormat format) {
        using var reader = new WaveFileReader(new MemoryStream(wav));
        int channels = reader.WaveFormat.Channels;
        var samples = new float[reader.Length / sizeof(short)];
        int count = reader.ToSampleProvider().Read(samples);
        using var output = new MemoryStream();
        var options = new ExportOptions(format);
        using(var encoder = AudioEncoder.Create(output, options, channels, count / channels,
                                                default)) {
            encoder.Write(samples.AsSpan(0, count));
            encoder.Finish();
        }
        return output.ToArray();
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0.3, 0.5)]
    public void LoadsAndTrimsAnOggFile(double trimStart, double trimEnd) {
        byte[] ogg = Ogg(Tones.Wav(400, 2, time => time < 1 ? 0.2 : 0, 48000));
        float[] samples = Samples(Load(ogg, 100, trimStart, trimEnd));
        Assert.Equal(2, SoundSampler.Measure(Path.Combine(folder, "a")), 6);
        // It has two channels, and Samples gives both.
        Assert.Equal((2 - trimStart - trimEnd) * 96000, samples.Length, 2.0);
        float[] left = samples.Where((_, i) => i % 2 == 0).ToArray();
        Assert.Equal(0.2, Tones.Level(left, 400, 0.5), 0.01);
        Assert.Equal(0, Tones.Level(left, 400, 1.1), 0.01);
    }

    // The decoder doesn't say so when it leaves out some of the audio.
    [Fact]
    public void RefusesAnOggFileThatItCantPlayAllOf() {
        byte[] wav = Tones.Wav(400, 20, 0.2, 48000), ogg = Ogg(wav);
        string Problem(byte[] file) {
            return Assert.Throws<InvalidDataException>(() => Load(file, 100)).Message;
        }
        Assert.Contains("damaged", Problem(Ogg(wav, ogg.Length / 2)));
        Assert.Contains("isn't complete", Problem(ogg[..(ogg.Length / 2)]));
        Assert.Contains("several", Problem([.. ogg, .. ogg]));
        Assert.Contains("has to be Ogg Vorbis", Problem([.. "OggSomething else"u8]));
    }

    // Made by ffmpeg, as FlacEncoder doesn't make any like it. It has 24 bits, weights for each
    // prediction, and zeros that are left out of one channel. The test has the same samples.
    static readonly byte[] OtherFlac = Convert.FromBase64String(
        "ZkxhQwAAACISABIAAAOnAAOnCsRDcAAAASxDU2wlIZOV+LdGaMZLLeZ1hAAADgYAAABmZm1wZWcAAAAA//h5" +
        "HAABK5pPEAAA9xWe7WTnQh4FkNobHUiEz6CeYyNohijreLsGhPjGCff4KkjxXCIT++6vi8/j6/C0mCWLpKk8" +
        "hiBPgghnAAAANbhElsUnsmd3NLh1YyG453S4mmu00juB+6+kVN+LyFHHcAAAB0gdM+yZ26x+TLTCS2nO73m8" +
        "3c5WvphmPqoyTsEnL8d8UgAs0DT38fPZUNwLcc3wfIE/VZZFpWZWVESdAUt2XpfuqBZu/1d4AEqSJcUfw5Ld" +
        "LV9KUEynRtZ2XZ9h1LOsZw9QF7b4hRXjeCRGRgAR+dYufMJrmq36Vi+JkzVT1gWhaFfU1MkPRzUOO9SkVert" +
        "ShwO6AUgTGhy3YqgW6J2hSO57qmxbPsmsaHk2AZcsrTPcUAzR/TQAAfHidIxBBssUXX8owVKlHVtZlpWNVE9" +
        "RxC893fuqDVatvI7TwABURuKDtJPbrX3s5NJDZ83vebzd3l7HHZ1okcagoh8hsgwgAGpAAG7DkFH+Uzinnus" +
        "Tnl81XG6XM2mMqUGq/FUV1S7iVj4jBgAAAsz6USDQCn4TiVaC1HE7Pk8/h6e7zeMXz4JwAAAH0wp3qCLff09" +
        "PWIm3M9UfETSO8KH3MZPUSFRj/DEDwHwjBBX9vSV6LCkeakQZzvEBBehun0Y8d8TTrznx9MerafdPcM8niTG" +
        "uxtoLUS4QYRS8k/MpYXULvFuBXwf9AAAAAAAPEqSAZvjd8OGkYb/6njxHiVOZMWTYR2nMkt4jFCSX3sDIvdw" +
        "rN4zNkMl10THydRd2Ay/2N7t418gpMfL2LqktnuAAkMAAawIwysiPm6Cu27Ch6HGhKnWGCWO1mWOm3HmjOxH" +
        "OubHYWfewfEeZue+0WEmHGZWlqMO4Cyapzfzl7cBLkn+TINdFZoAAAW1xgC4ekTS+LaI2dmsmHaHCLGyCD26" +
        "RdZEzmHF2lB2TV71A2kUh2HVVEY1Vkukc8dkQdiMttiO6NzqJflNGWuVVLstwAciAACSJhqZ7R/zpQ01mQ+U" +
        "HRQTnwJSX22ys0147y3660M2t5m0p1t4wzLz52kw5VuyaRUQJ2NWlU8b8cpbZKJvjGKTHz8kAAAfhqanAqTM" +
        "5LGLkU7x7TphfvDFcI7dE3pYBDz2mDlXK9Jsd6uV+LbkstdV6nDbbb8N8mpZ9PULfraZJHnnzP4lOAAAILAA" +
        "AAACRgVDAtJ0fh1A99Rsw5Ki483PGyXx6gjf3c6aebeWpz5P26jLNlFuPtO8UzSALiA=");

    static int OtherSample(int i) {
        (int time, bool isRight) = (i / 2, i % 2 == 1);
        int x = time * (isRight ? 23 : 37) % 2048 - 1024;
        return x * (1024 - Math.Abs(x)) * 16 + (isRight ? time * 7919 % 97 : 0);
    }

    // Some programs put a tag before it, and some put one after it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LoadsAFlacFromAnotherProgram(bool hasTags) {
        byte[] file = hasTags ? [.. "ID3"u8, 4, 0, 0, 0, 0, 1, 2, .. new byte[130], .. OtherFlac,
                                 .. "TAG"u8, .. new byte[125]]
                              : OtherFlac;
        float[] samples = Samples(Load(file, 100));
        Assert.Equal(600, samples.Length);
        Assert.Equal(300 / 44100.0, SoundSampler.Measure(Path.Combine(folder, "a")), 6);
        for(int i = 0; i < samples.Length; i++) {
            Assert.Equal(OtherSample(i) / 256.0, samples[i] * 32768.0, 1.01);
        }
    }

    [Fact]
    public void RefusesAFlacThatItCantPlayAllOf() {
        string Problem(byte[] file) {
            return Assert.Throws<InvalidDataException>(() => Load(file, 100)).Message;
        }
        Assert.Contains("several", Problem([.. OtherFlac, .. OtherFlac]));
        // Wherever it is cut off after its name, or damaged in its last frame, it says so.
        for(int i = 4; i < OtherFlac.Length; i++) {
            Assert.Contains("isn't complete", Problem(OtherFlac[..i]));
        }
        int frame = OtherFlac.AsSpan().IndexOf([(byte)0xFF, (byte)0xF8]);
        for(int i = frame; i < OtherFlac.Length; i++) {
            byte[] file = [.. OtherFlac];
            file[i] ^= 0x55;
            Assert.Contains("The FLAC file can't be used", Problem(file));
        }
    }

    // The tone starts and ends with silence, so this shows that the times are right.
    [Theory]
    [InlineData("mp3")]
    [InlineData("ogg")]
    [InlineData("flac")]
    [InlineData("wav")]
    public void ReadsTheWaveform(string kind) {
        string path = Path.Combine(folder, "tone");
        File.WriteAllBytes(path, kind switch {
            "mp3"  => Tones.Mp3(400, 1, silence: 1, level: 0.2),
            "ogg"  => Ogg(Tones.Wav(400, 2, time => time < 1 ? 0.2 : 0, rate: 48000)),
            "flac" => Encode(Tones.Wav(400, 2, time => time < 1 ? 0.2 : 0, rate: 48000),
                             AudioFormat.Flac),
            _      => Tones.Wav(400, 2, time => time < 1 ? 0.2 : 0, rate: 44100, channels: 2),
        });
        Waveform waveform = new SoundCache().Get(path).Waveform;
        Assert.Equal(2, waveform.Seconds, 0.1);

        (double low, double high) = waveform.FindRange(0.2, 0.8);
        Assert.Equal(-0.2, low, 0.02);
        Assert.Equal(0.2, high, 0.02);
        (low, high) = waveform.FindRange(1.2, 1.8);
        Assert.InRange(high - low, 0, 0.004);
        Assert.Equal((0, 0), waveform.FindRange(5, 6));
    }

    // At 200%, a tone at 0.9 would be far too loud. Clipping it would add others. It is quieter
    // before and after, so this also shows that the limiter lets go again.
    [Fact]
    public void ALoudSoundIsTurnedDownAsTheWaveformShows() {
        string path = Path.Combine(folder, "a");
        File.WriteAllBytes(path, Tones.Wav(400, 3, time => time is > 1 and < 1.5 ? 0.9 : 0.1,
                                           rate: 48000));
        const double start = 0.25, end = 2.75;
        double volume = Loudness.ToVolume(2);
        float[] samples = Samples(LoadToPlay(new SoundSample(path, volume, false, null) {
            TrimStart = start,
            TrimEnd   = 3 - end,
        }));
        Assert.InRange(samples.Max(Math.Abs), 0.94, 0.951);
        Assert.InRange(Tones.Level(samples, 1200, 1), 0, 0.01);
        Assert.Equal(0.2, Tones.Level(samples, 400, 0.3), 0.01);
        Assert.Equal(0.2, Tones.Level(samples, 400, 2.3), 0.01);

        Waveform waveform = new SoundCache().Get(path).Waveform;
        LimiterCurve limiting = waveform.FindLimiting(start, end, level: 2);
        Assert.Equal(0.95 / 1.8, limiting.Lowest, 0.01);
        Assert.Equal(1, limiting.FindGain(0.1));
        for(double time = start; time < end - 0.1; time += 0.05) {
            (double low, double high) = waveform.FindRange(time, time + 0.05, limiting);
            int first = (int)((time - start) * 48000);
            float loudest = samples.AsSpan(first, 2400).ToArray().Max(Math.Abs);
            Assert.Equal(loudest, 2 * Math.Max(-low, high), 0.02);
        }
        Assert.Equal(1, waveform.FindLimiting(start, end, level: 1).Lowest);
    }

    byte[] LoadLoop(byte[] file, double trimEnd = 0) {
        string path = Path.Combine(folder, "a");
        File.WriteAllBytes(path, file);
        return SoundSampler.Load(new SoundSample(path, 100, true, null) { TrimEnd = trimEnd });
    }

    // A tone that is cut off a quarter of the way through a wave would jump back to the start of
    // one. The steps between samples must be no bigger at the loop point than in the tone.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ALoopHasNoJumpWhereItRepeats(int channels) {
        using var output = new MemoryStream();
        using(var writer = new WaveFileWriter(output, new WaveFormat(48000, 16, channels))) {
            for(int i = 0; i < 48000 * channels; i++) {
                writer.WriteSample((float)(0.5 * Math.Sin(i / channels * 2 * Math.PI / 480)));
            }
        }
        // 120 samples are a quarter of a wave.
        float[] samples = Samples(LoadLoop(output.ToArray(), trimEnd: 360 / 48000.0));
        Assert.Equal((48000 - 360 - 480) * channels, samples.Length);
        float[] twice = [.. samples, .. samples];
        double biggest = Enumerable.Range(channels, twice.Length - channels)
                                   .Max(i => Math.Abs(twice[i] - twice[i - channels]));
        Assert.InRange(biggest, 0, 0.5 * 2 * Math.PI / 480 * 1.5);
    }

    // A header says how much silence the encoder added, and that is left out.
    [Theory]
    [InlineData(false, 11520)]
    [InlineData(true, 11520 - 1105 - 671)]
    public void LeavesOutTheSilenceOfAnMp3(bool hasHeader, int expected) {
        byte[] header = [];
        if(hasHeader) {
            header = FakeMp3.Frame();
            "Info\0\0\0\0LAME3.100"u8.CopyTo(header.AsSpan(21));
            // 576 samples at the start and 1200 at the end, of which decoding moves 529.
            new byte[] { 0x24, 0x04, 0xB0 }.CopyTo(header, 21 + 8 + 21);
        }
        byte[] mp3 = [.. header, .. FakeMp3.Clip(10)];
        Assert.Equal(expected, Samples(Load(mp3, 100)).Length, 2.0);
        Assert.Equal(expected - 480, Samples(LoadLoop(mp3)).Length, 2.0);
    }

    [Fact]
    public void TrimsMustLeaveSomething() {
        foreach((double start, double end) in new[] { (0.01, 0), (0.005, 0.005), (0, 99.0) }) {
            Assert.Contains("Nothing is left", Assert.Throws<InvalidDataException>(
                () => Load(StereoWav(), 100, start, end)).Message);
        }
    }

    static float[] Samples(byte[] wav) {
        using var reader = new WaveFileReader(new MemoryStream(wav));
        Assert.Equal(16, reader.WaveFormat.BitsPerSample);
        var samples = new float[reader.SampleCount * reader.WaveFormat.Channels];
        reader.ToSampleProvider().Read(samples);
        return samples;
    }

    [Theory]
    [InlineData(16)]
    [InlineData(24)]
    [InlineData(32)]
    public void ChangesTheVolumeOfAWav(int bits) {
        using var output = new MemoryStream();
        WaveFormat format = bits == 32 ? WaveFormat.CreateIeeeFloatWaveFormat(8000, 1)
                                       : new WaveFormat(8000, bits, 1);
        using(var writer = new WaveFileWriter(output, format)) {
            foreach(float sample in new[] { 0f, 0.25f, -0.75f }) writer.WriteSample(sample);
        }
        void AssertSamples(double volume, params float[] expected) {
            float[] actual = Samples(Load(output.ToArray(), volume));
            Assert.Equal(expected.Length, actual.Length);
            Assert.All(expected.Zip(actual), pair => Assert.Equal(pair.First, pair.Second, 0.001));
        }
        AssertSamples(100, 0, 0.25f, -0.75f);
        AssertSamples(50, 0, 0.0791f, -0.2372f);
        // This would be 0.79 and -2.37, so the limiter turns both down.
        AssertSamples(200, 0, 0.95f / 3, -0.95f);
        AssertSamples(0, 0, 0, 0);
    }

    [Fact]
    public void LoadsAnMp3() {
        Assert.Equal(3 * 1152, Samples(Load(FakeMp3.Clip(3), 100)).Length);
    }

    [Theory]
    [InlineData("This is text.")]
    [InlineData("RIFF but nothing else")]
    [InlineData("")]
    public void RejectsOtherFiles(string contents) {
        Assert.Throws<InvalidDataException>(
            () => Load(System.Text.Encoding.ASCII.GetBytes(contents), 100));
    }
}
