// SPDX-License-Identifier: MIT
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
    [InlineData("a: a.mp3", "{pause; seconds=1}", "no sound")]
    [InlineData("a:", "{a}", "No file is chosen for 'a'")]
    [InlineData("a: a.mp3; volume=201", "{a}", "volume")]
    [InlineData("a: a.mp3", "{a; volume=loud}", "volume")]
    [InlineData("a: a.mp3; trim-start=-1", "{a}", "trim-start")]
    [InlineData("a: a.mp3; trim-end=1s", "{a}", "trim-end")]
    [InlineData("a: a.mp3", "{a; loop=0}", "loop")]
    [InlineData("a: a.mp3", "{a; loop=NaN}", "loop")]
    public void ExplainsMistakes(string sound, string cue, string message) {
        Assert.Contains(message, Assert.Throws<InvalidDataException>(
            () => ReadCue(sound, cue)).Message);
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

    // Writes "file", and returns it as it is loaded at "volume" with these trims.
    byte[] Load(byte[] file, double volume, double trimStart = 0, double trimEnd = 0) {
        string path = Path.Combine(folder, "a");
        File.WriteAllBytes(path, file);
        return SoundSampler.Load(new SoundSample(path, volume, false, null) {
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
        AssertSamples(50, 0, 0.125f, -0.375f);
        AssertSamples(200, 0, 0.5f, -1); // clipped, not wrapped around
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
