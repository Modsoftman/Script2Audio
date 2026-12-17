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
    [InlineData("a:", "{a}", "No file is chosen for 'a'")]
    [InlineData("a: a.mp3; volume=201", "{a}", "volume")]
    [InlineData("a: a.mp3", "{a; volume=loud}", "volume")]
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

    // Writes "file", and returns it as it is loaded at "volume".
    byte[] Load(byte[] file, double volume) {
        string path = Path.Combine(folder, "a");
        File.WriteAllBytes(path, file);
        return SoundSampler.Load(new SoundSample(path, volume, false, null));
    }

    static float[] Samples(byte[] wav) {
        using var reader = new WaveFileReader(new MemoryStream(wav));
        Assert.Equal(16, reader.WaveFormat.BitsPerSample);
        var samples = new float[reader.SampleCount];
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
        Assert.Equal(FakeMp3.Clip(3), Load(FakeMp3.Clip(3), 100));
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
