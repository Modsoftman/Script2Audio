// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for the kinds of file that the audio can be exported as: that each has the whole mix, at
// the right time and as loud as it should be.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using Xunit;

public sealed class ExportTests: IDisposable {
    const int Tone = 1000;

    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    // Lays out a script that plays "wav", and then pauses for "pause" seconds. It needs a dialog
    // too, which has no speech, so that it takes no time.
    MixLayout LayOut(byte[] wav, double pause = 0.1) {
        File.WriteAllBytes(Path.Combine(folder, "bell.wav"), wav);
        string text = "Title\nVoices\nMara: Nadia\nSounds\nbell: bell.wav\nScript\n{bell}\n\n" +
                      FormattableString.Invariant($"{{pause {pause}}}\n\nMara: Hi.");
        CheckResult check = ScriptParser.Parse(Encoding.UTF8.GetBytes(text), folder);
        Assert.True(check.Script is not null, string.Join("\n", check.Problems));
        return new MixLayout(check.Script, block => block is Cue cue
            ? ClipAudio.LoadSound(Mixer.ReadSample(cue, folder)) : null);
    }

    static byte[] Encode(MixLayout layout, ExportOptions options) {
        using var output = new MemoryStream();
        Mixer.Encode(layout, options, output);
        return output.ToArray();
    }

    static (float[] Samples, int Channels) Decode(byte[] file, AudioFormat format) {
        return format switch {
            AudioFormat.Mp3 => Tones.Decode(file),
            AudioFormat.Ogg => Tones.DecodeOgg(file),
            _               => Tones.DecodeWav(file),
        };
    }

    public static IEnumerable<object[]> AllOptions =>
        from format in ExportOptions.Formats
        from channels in new[] { 1, 2 }
        from mono in new[] { false, true }
        from quality in Enum.GetValues<AudioQuality>()
        select new object[] { format, channels, mono, quality };

    [Theory]
    [MemberData(nameof(AllOptions))]
    public void EveryKindOfFileHasTheWholeMix(AudioFormat format, int channels, bool mono,
                                              AudioQuality quality) {
        MixLayout layout = LayOut(Tones.Wav(Tone, 1, rate: 48000, channels: channels));
        var options = new ExportOptions(format, mono, quality);
        (float[] samples, int made) = Decode(Encode(layout, options), format);
        // An Ogg Vorbis file always has two: see OggEncoder.
        Assert.Equal(format == AudioFormat.Ogg ? 2 : mono ? 1 : channels, made);
        Assert.Equal(1.1, Tones.Length(samples), 0.06);
        if(format != AudioFormat.Mp3) Assert.Equal(52800, samples.Length);
        foreach(double time in new[] { 0.05, 0.5, 0.95 }) {
            Assert.Equal(0.25, Tones.Level(samples, Tone, time), 0.02);
        }
        Assert.Equal(0, Tones.Level(samples, Tone, 1.06), 0.02);
    }

    // At some qualities, the encoder gets some tones wrong.
    [Theory]
    [InlineData(200)]
    [InlineData(1500)]
    [InlineData(3000)]
    [InlineData(5000)]
    [InlineData(8000)]
    public void AnOggFileHasEveryPitch(int pitch) {
        foreach(double level in new[] { 0.05, 0.25, 0.8 }) {
            MixLayout layout = LayOut(Tones.Wav(pitch, 1, level, 48000));
            float[] wav = Tones.DecodeWav(Encode(layout, new(AudioFormat.Wav))).Samples;
            foreach(AudioQuality quality in Enum.GetValues<AudioQuality>()) {
                var options = new ExportOptions(AudioFormat.Ogg, false, quality);
                float[] ogg = Tones.DecodeOgg(Encode(layout, options)).Samples;
                double wrong = Enumerable.Range(4800, 38400).Average(
                    i => Math.Pow(ogg[i] - wav[i], 2));
                // The error is at least 20 decibels below the tone.
                Assert.InRange(wrong, 0, level * level / 2 / 100);
            }
        }
    }

    // Players leave out the start of an Ogg Vorbis file, so the encoder has to make up for it.
    [Fact]
    public void AnOggFileStartsAtTheStart() {
        MixLayout layout = LayOut(Tones.Wav(Tone, 1, time => time is > 0.2 and < 0.3 ? 0.5 : 0,
                                            48000));
        float[] ogg = Tones.DecodeOgg(Encode(layout, new(AudioFormat.Ogg))).Samples;
        float[] wav = Tones.DecodeWav(Encode(layout, new(AudioFormat.Wav))).Samples;
        double Difference(int shift) {
            return Enumerable.Range(9000, 6000).Sum(i => Math.Abs(wav[i] - ogg[i + shift]));
        }
        Assert.Equal(0, Enumerable.Range(-20, 41).MinBy(Difference));
    }

    // What is only on one side is half as loud in mono.
    [Fact]
    public void MonoIsTheAverageOfBothSides() {
        using var stereo = new MemoryStream();
        using(var writer = new WaveFileWriter(stereo, new WaveFormat(48000, 16, 2))) {
            for(int i = 0; i < 48000; i++) {
                writer.WriteSample((float)(0.25 * Math.Sin(2 * Math.PI * Tone * i / 48000)));
                writer.WriteSample(0);
            }
        }
        MixLayout layout = LayOut(stereo.ToArray());
        float[] mono = Tones.DecodeWav(Encode(layout, new(AudioFormat.Wav, true))).Samples;
        Assert.Equal(0.125, Tones.Level(mono, Tone, 0.5), 0.005);
    }

    // The encoder shares its tables, so files that are made at once or stopped could spoil others.
    [Fact]
    public async Task OggFilesDontAffectEachOther() {
        MixLayout layout = LayOut(Tones.Wav(Tone, 1));
        ExportOptions[] all = Enum.GetValues<AudioQuality>()
            .Select(quality => new ExportOptions(AudioFormat.Ogg, false, quality)).ToArray();
        byte[][] expected = all.Select(options => Encode(layout, options)).ToArray();
        using var cancellation = new CancellationTokenSource();
        Assert.ThrowsAny<OperationCanceledException>(() => Mixer.Encode(
            layout, all[0], Stream.Null,
            part => {
                if(part > 0.5) cancellation.Cancel();
            }, cancellation.Token));
        byte[][] again = await Task.WhenAll(Enumerable.Range(0, 9).Select(
            i => Task.Run(() => Encode(layout, all[i % all.Length]))));
        for(int i = 0; i < again.Length; i++) Assert.Equal(expected[i % all.Length], again[i]);
    }

    [Fact]
    public void EstimatesTheSize() {
        MixLayout layout = LayOut(Tones.Wav(Tone, 1), pause: 60);
        // That of an Ogg Vorbis file depends on what there is to hear.
        foreach(AudioFormat format in ExportOptions.Formats.Where(f => f != AudioFormat.Ogg)) {
            foreach(AudioQuality quality in Enum.GetValues<AudioQuality>()) {
                var options = new ExportOptions(format, false, quality);
                double size = Encode(layout, options).Length;
                Assert.InRange(options.EstimateSize(layout) / size, 0.98, 1.02);
            }
        }
    }

    // Seven hours in stereo are more than 4 GB.
    [Fact]
    public void RefusesAWavThatIsTooLong() {
        MixLayout layout = LayOut(Tones.Wav(Tone, 1, channels: 2), pause: 7 * 3600);
        var ex = Assert.Throws<InvalidDataException>(() => Mixer.Encode(
            layout, new(AudioFormat.Wav), Stream.Null));
        Assert.Contains("too long", ex.Message);
    }

    [Fact]
    public void OnlyMp3NeedsWindows() {
        Assert.Equal([AudioFormat.Mp3, AudioFormat.Ogg, AudioFormat.Wav],
                     ExportOptions.FormatsFor(isWindows: true));
        Assert.Equal([AudioFormat.Ogg, AudioFormat.Wav],
                     ExportOptions.FormatsFor(isWindows: false));
    }

    [Fact]
    public void RemembersTheLastChoice() {
        var settings = new ExportSettings(Path.Combine(folder, "settings"));
        Assert.Equal(ExportOptions.Default, settings.Read());
        var options = new ExportOptions(AudioFormat.Ogg, true, AudioQuality.High);
        settings.Write(options);
        Assert.Equal(options, settings.Read());

        // Whatever makes no sense is left as the default.
        File.WriteAllText(Path.Combine(folder, "settings", "export.txt"),
                          "Format=7\nMono=perhaps\nQuality=Smaller\nnonsense\n");
        Assert.Equal(ExportOptions.Default with { Quality = AudioQuality.Smaller },
                     settings.Read());
    }

    [Fact]
    public void AFailureLeavesTheOldFile() {
        string path = Path.Combine(folder, "a.wav");
        File.WriteAllText(path, "before");
        Assert.Throws<IOException>(() => Mixer.WriteFile(path, output => {
            output.WriteByte(1);
            throw new IOException("The disk is full.");
        }));
        Assert.Equal("before", File.ReadAllText(path));
        Assert.Equal([path], Directory.GetFiles(folder));
    }
}
