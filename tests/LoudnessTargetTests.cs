// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for bringing an export to a loudness: that the files really have it once they are decoded,
// that their peaks stay below the limit, and that nothing else about them changes.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using NVorbis;
using Xunit;

public sealed class LoudnessTargetTests: IDisposable {
    const int Rate = MixLayout.Rate;

    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    // Lays out "blocks", in which {sound} plays "samples", in stereo.
    MixLayout LayOut(float[] samples, string blocks = "{sound}") {
        var format = new WaveFormat(Rate, 16, 2);
        using(var writer = new WaveFileWriter(Path.Combine(folder, "sound.wav"), format)) {
            writer.WriteSamples(samples, 0, samples.Length);
        }
        string text = "Title\nVoices\nMara: Nadia\nSounds\nsound: sound.wav\nScript\n" + blocks +
                      "\n\nMara: Hi.";
        CheckResult check = ScriptParser.Parse(Encoding.UTF8.GetBytes(text), folder);
        Assert.True(check.Script is not null, string.Join("\n", check.Problems));
        return new MixLayout(check.Script, block => block is Cue cue
            ? ClipAudio.LoadSound(Mixer.ReadSample(cue, folder)) : null);
    }

    // Returns something like speech, in stereo with a little more on one side: syllables of a buzz
    // and of noise, some louder than others, with a pause after every few. "level" is about how far
    // it goes from silence.
    static float[] Babble(double seconds, double level) {
        var random = new Random(7);
        var samples = new float[(int)(seconds * Rate) * 2];
        double loudness = 0, low = 0, noise = 0;
        for(int i = 0; i < samples.Length / 2; i++) {
            double time = (double)i / Rate, syllable = time * 5 % 1;
            if(i % (Rate / 5) == 0) loudness = 0.3 + 0.7 * random.NextDouble();
            bool isPause = time % 3 > 2.4;
            double shape = isPause ? 0 : loudness * Math.Pow(Math.Sin(Math.PI * syllable), 2);
            double buzz = Enumerable.Range(1, 6).Sum(
                n => Math.Sin(2 * Math.PI * 140 * n * time) / n) / 2;
            // Like that of speech, the noise has little in it that an encoder would leave out.
            low += 0.4 * (2 * random.NextDouble() - 1 - low);
            noise += 0.4 * (low - noise);
            double value = level * shape * (0.6 * buzz + noise);
            samples[2 * i] = (float)Math.Clamp(value, -1, 1);
            samples[2 * i + 1] = (float)Math.Clamp(0.8 * value, -1, 1);
        }
        return samples;
    }

    static (byte[] File, LoudnessPlan Plan) Export(MixLayout layout, ExportOptions options) {
        using var output = new MemoryStream();
        LoudnessPlan plan = Mixer.Export(layout, options, output);
        return (output.ToArray(), plan);
    }

    // Returns all the samples of "file", with the channels of each moment together.
    static (float[] Samples, int Channels) Decode(byte[] file, AudioFormat format) {
        if(format == AudioFormat.Flac) {
            (short[] all, int channels) = FlacReader.Read(file);
            return (all.Select(sample => sample / 32768f).ToArray(), channels);
        }
        if(format == AudioFormat.Ogg) {
            using var ogg = new VorbisReader(new MemoryStream(file));
            // Otherwise it would hide what is too loud.
            ogg.ClipSamples = false;
            var samples = new List<float>();
            var buffer = new float[4096 * ogg.Channels];
            int count;
            while((count = ogg.ReadSamples(buffer, 0, buffer.Length)) > 0) {
                samples.AddRange(buffer[..count]);
            }
            return (samples.ToArray(), ogg.Channels);
        }
        // Its decoder doesn't hide what is too loud either.
        if(format == AudioFormat.M4b) return Mp4Reader.Read(file);
        if(format == AudioFormat.Mp3) {
            file = SoundSampler.LoadMp3(file, new SoundSample(null, 100, false, null));
        }
        using var reader = new WaveFileReader(new MemoryStream(file));
        var bytes = new byte[reader.Length];
        reader.ReadExactly(bytes);
        return (MemoryMarshal.Cast<byte, short>(bytes).ToArray()
                             .Select(sample => sample / 32768f).ToArray(),
                reader.WaveFormat.Channels);
    }

    static double Peak(float[] samples) => 20 * Math.Log10(samples.Max(Math.Abs));

    static double Level(float[] samples, int channels, LoudnessUnit unit) {
        if(unit == LoudnessUnit.Rms) {
            return 10 * Math.Log10(samples.Average(sample => (double)sample * sample));
        }
        var meter = new LoudnessMeter(channels);
        meter.Add(samples);
        return 10 * Math.Log10(meter.Measure().Power);
    }

    // Each encodes a file of every kind, which takes seconds, so these are only the hardest: YouTube
    // is the loudest, and Audiobook is the only one in RMS. Between them, they find a PeakMargin
    // that is too small for any format.
    [Theory]
    [InlineData(LoudnessChoice.YouTube, false, 1.4)]
    [InlineData(LoudnessChoice.YouTube, true, 0.03)]
    [InlineData(LoudnessChoice.Audiobook, true, 0.03)]
    public void PresetsAreReachedInEveryFormat(LoudnessChoice choice, bool mono, double level) {
        MixLayout layout = LayOut(Babble(5, level));
        LoudnessTarget target = LoudnessTarget.Find(choice, 0);
        var all = from format in ExportOptions.Formats
                  from quality in Enum.GetValues<AudioQuality>()
                  where format is not (AudioFormat.Flac or AudioFormat.Wav) ||
                        quality == AudioQuality.Standard
                  select new ExportOptions(format, mono, quality, Loudness: choice);
        var wrong = new ConcurrentQueue<string>();
        Parallel.ForEach(all, options => {
            (byte[] file, LoudnessPlan plan) = Export(layout, options);
            (float[] samples, int channels) = Decode(file, options.Format);
            double reached = Level(samples, channels, target.Unit);
            if(!plan.IsReached || Math.Abs(reached - target.Level) > 0.5 ||
               Peak(samples) > target.HighestPeak) {
                wrong.Enqueue($"{options.Format} {options.Quality}: {reached:0.00}, " +
                              $"peak {Peak(samples):0.00}. {plan.Describe()}");
            }
        });
        Assert.True(wrong.IsEmpty, string.Join("\n", wrong));
    }

    // The mix is measured in parts at once, and must be just as loud as when it isn't.
    [Fact]
    public void ThePlanSaysHowLoudTheFilesAre() {
        MixLayout layout = LayOut(Babble(12, 1), "{sound}\n\n## One\n\n{sound; loop=11.2345}\n\n" +
                                                 "## Two\n\n{sound; volume=20}");
        foreach(LoudnessChoice choice in new[] { LoudnessChoice.Off, LoudnessChoice.YouTube }) {
            var options = new ExportOptions(AudioFormat.Wav, Loudness: choice);
            LoudnessPlan plan = LoudnessAnalysis.FindPlan(layout, 2, options.Target);
            void AssertLevels(MixLevels levels, MixChapter chapter) {
                using var output = new MemoryStream();
                Mixer.Encode(layout, options, output, chapter: chapter, plan: plan);
                (float[] samples, int channels) = Decode(output.ToArray(), AudioFormat.Wav);
                Assert.Equal(Level(samples, channels, LoudnessUnit.Lufs), levels.Lufs, 0.03);
                Assert.Equal(Level(samples, channels, LoudnessUnit.Rms), levels.Rms, 0.03);
                Assert.Equal(Peak(samples), levels.Peak, 0.03);
            }
            AssertLevels(plan.Levels, null);
            Assert.Equal(3, plan.Chapters.Count);
            foreach(ChapterLevels chapter in plan.Chapters) {
                AssertLevels(chapter.Levels, chapter.Chapter);
            }
        }
    }

    // One channel is heard on both sides, so it counts twice in LUFS, but not in RMS.
    [Fact]
    public void MonoIsAsLoudAsStereo() {
        float[] tone = Enumerable.Range(0, 3 * Rate).SelectMany(i => Enumerable.Repeat(
            (float)(0.1 * Math.Sin(2 * Math.PI * 997 * i / Rate)), 2)).ToArray();
        MixLayout layout = LayOut(tone);
        foreach(int channels in new[] { 1, 2 }) {
            MixLevels levels = LoudnessAnalysis.FindPlan(layout, channels, null).Levels;
            Assert.Equal(-20, levels.Lufs, 0.1);
            Assert.Equal(-23, levels.Rms, 0.1);
            Assert.Equal(-20, levels.Peak, 0.1);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OffChangesNothing(bool mono) {
        MixLayout layout = LayOut(Babble(3, 1.4), "{sound; under; loop}\n\n{pause 4.0012}");
        int length = (int)Math.Round(layout.Seconds * Rate);
        var renderer = new MixRenderer(layout, 0, 2);
        var expected = new List<float>();
        while(renderer.Read() is { IsEmpty: false } samples) expected.AddRange(samples.ToArray());
        expected.RemoveRange(length * 2, expected.Count - length * 2);
        if(mono) {
            expected = expected.Chunk(2).Select(pair => (pair[0] + pair[1]) / 2).ToList();
        }
        using var output = new MemoryStream();
        using(var encoder = AudioEncoder.Create(output, new(AudioFormat.Wav), mono ? 1 : 2,
                                                length, default)) {
            encoder.Write(expected.ToArray());
            encoder.Finish();
        }
        (byte[] file, LoudnessPlan plan) = Export(layout, new(AudioFormat.Wav, mono));
        Assert.Equal(output.ToArray(), file);
        Assert.StartsWith("The loudness is -", plan.Describe());
    }

    // LAME changes the volume by itself, by a different amount for each bit rate.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnMp3IsAsLoudAsTheMixWhenOff(bool mono) {
        MixLayout layout = LayOut(Babble(5, 0.5));
        foreach(AudioQuality quality in Enum.GetValues<AudioQuality>()) {
            var options = new ExportOptions(AudioFormat.Mp3, mono, quality);
            (byte[] file, LoudnessPlan plan) = Export(layout, options);
            (float[] samples, int channels) = Decode(file, AudioFormat.Mp3);
            Assert.Equal(plan.Levels.Lufs, Level(samples, channels, LoudnessUnit.Lufs), 0.1);
        }
    }

    // The limiter is busy where the second and third chapters start.
    [Fact]
    public void TheFilesOfTheChaptersAreTheWholeMix() {
        MixLayout layout = LayOut(
            Babble(4, 0.6), "{sound; loop; under}\n\n{pause 1.31}\n\n## One\n\n" +
                            "{pause 2.11234}\n\n## Two\n\n{pause 0.013}\n\n## Three\n\n{pause 2}");
        var options = new ExportOptions(AudioFormat.Wav, Loudness: LoudnessChoice.Custom,
                                        CustomLevel: -10);
        string target = Path.Combine(folder, "a-Chapters");
        double done = 0;
        LoudnessPlan plan = ChapterMixer.WriteFiles(layout, options, target, part => {
            Assert.InRange(part, done, 1);
            done = part;
        });
        Assert.Equal(1, done, 6);
        Assert.InRange(plan.Gain * Math.Pow(10, LoudnessAnalysis.FindPlan(
            layout, 2, null).Levels.Peak / 20), 1.2 * plan.Ceiling.Value, 100);
        (byte[] whole, _) = Export(layout, options);
        Assert.Equal(Decode(whole, AudioFormat.Wav).Samples,
                     Directory.GetFiles(target).Order().SelectMany(
                         file => Decode(File.ReadAllBytes(file), AudioFormat.Wav).Samples));
    }

    // With one gain, a chapter that is much quieter than the others stays that way.
    [Fact]
    public void SaysWhichChaptersAreOutsideTheRange() {
        MixLayout layout = LayOut(Babble(4, 0.5), "{sound}\n\n## Good\n\n{sound}\n\n## Whispers" +
                                                  "\n\n{sound; volume=50}\n\n## Nothing\n\n" +
                                                  "{pause 1}");
        LoudnessPlan plan = LoudnessAnalysis.FindPlan(layout, 2, LoudnessTarget.Audiobook);
        Assert.True(plan.IsReached);
        Assert.Equal(["Whispers", "Nothing"],
                     plan.ChaptersOutside.Select(outside => outside.Chapter.Title));
        Assert.Matches(@"Whispers \(-2\d\.\d dB RMS\), Nothing \(silent\)",
                       plan.DescribeChapters());
        // The others have no range to be in.
        Assert.Null(LoudnessAnalysis.FindPlan(layout, 2, LoudnessTarget.Podcast)
                                    .DescribeChapters());
        Assert.Null(LoudnessAnalysis.FindPlan(layout, 2, null).DescribeChapters());
    }

    // What is too quiet to be heard at all must not become loud noise.
    [Theory]
    [InlineData(1, 0)]
    [InlineData(1, 0.0001)]
    [InlineData(0, 0)]
    public void NeverAmplifiesSilence(double seconds, double level) {
        MixLayout layout = LayOut(Babble(1, level),
                                  seconds == 0 ? "{sound; loop=0; under}" : "{sound}");
        Assert.Equal(seconds, layout.Seconds);
        foreach(LoudnessChoice choice in Enum.GetValues<LoudnessChoice>()) {
            var options = new ExportOptions(AudioFormat.Wav, Loudness: choice);
            (byte[] file, LoudnessPlan plan) = Export(layout, options);
            Assert.Equal(1, plan.Gain);
            Assert.Contains("silent", plan.Describe());
            Assert.Equal(Export(layout, new(AudioFormat.Wav)).File, file);
        }
    }

    [Fact]
    public void AMixCanBeShorterThanTheStandardMeasures() {
        MixLayout layout = LayOut(Babble(0.12, 0.2));
        var options = new ExportOptions(AudioFormat.Wav, Loudness: LoudnessChoice.Podcast);
        (byte[] file, LoudnessPlan plan) = Export(layout, options);
        Assert.True(plan.IsReached, plan.Describe());
        Assert.Equal(-16, Level(Decode(file, AudioFormat.Wav).Samples, 2, LoudnessUnit.Lufs), 0.5);
    }

    // There is next to nothing between these clicks, so only limiting them could make it louder.
    [Fact]
    public void StopsShortOfHeavyLimiting() {
        var clicks = new float[10 * Rate * 2];
        for(int i = 0; i < clicks.Length; i += Rate / 5) clicks[i] = clicks[i + 1] = 0.9f;
        MixLayout layout = LayOut(clicks);
        var options = new ExportOptions(AudioFormat.Wav, Loudness: LoudnessChoice.YouTube);
        (byte[] file, LoudnessPlan plan) = Export(layout, options);
        Assert.False(plan.IsReached);
        Assert.Contains("wasn't reached", plan.Describe());
        MixLevels before = LoudnessAnalysis.FindPlan(layout, 2, null).Levels;
        // This is how much the limiter took away.
        Assert.InRange(before.Lufs + 20 * Math.Log10(plan.Gain) - plan.Levels.Lufs, 0, 3.2);
        Assert.InRange(Peak(Decode(file, AudioFormat.Wav).Samples), -10, -1);
    }

    [Theory]
    [InlineData(0.001)]
    [InlineData(0.9)]
    public void CanBeCancelledWhileItMeasuresOrEncodes(double when) {
        MixLayout layout = LayOut(Babble(3, 1), "{sound; loop=60}");
        var options = new ExportOptions(AudioFormat.Wav, Loudness: LoudnessChoice.Podcast);
        using var cancellation = new CancellationTokenSource();
        using var output = new MemoryStream();
        Assert.ThrowsAny<OperationCanceledException>(() => Mixer.Export(
            layout, options, output, part => {
                if(part >= when) cancellation.Cancel();
            }, cancellation.Token));
        // Nothing is written until it has been measured.
        Assert.Equal(when > 0.5, output.Length > 0);
    }

    [Theory]
    [InlineData("-30", -30.0)]
    [InlineData("-10", -10.0)]
    [InlineData(" -16.5 ", -16.5)]
    [InlineData("-16,5", -16.5)]
    [InlineData("-30.1", null)]
    [InlineData("-9.9", null)]
    [InlineData("16", null)]
    [InlineData("loud", null)]
    [InlineData("NaN", null)]
    [InlineData("-1,6.5", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ReadsACustomLevel(string text, double? expected) {
        CultureInfo before = CultureInfo.CurrentCulture;
        try {
            foreach(string culture in new[] { "en-US", "de-DE" }) {
                CultureInfo.CurrentCulture = new CultureInfo(culture);
                Assert.Equal(expected, LoudnessTarget.ReadCustom(text));
            }
        } finally {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData(-30)]
    [InlineData(-10)]
    public void ACustomLevelIsReached(double level) {
        MixLayout layout = LayOut(Babble(6, 0.8));
        var options = new ExportOptions(AudioFormat.Wav, Loudness: LoudnessChoice.Custom,
                                        CustomLevel: level);
        (byte[] file, LoudnessPlan plan) = Export(layout, options);
        double reached = Level(Decode(file, AudioFormat.Wav).Samples, 2, LoudnessUnit.Lufs);
        Assert.Equal(plan.Levels.Lufs, reached, 0.01);
        // The loudest is too much for this, which is fine as long as the user is told.
        Assert.Equal(plan.IsReached, Math.Abs(reached - level) <= 0.5);
        if(level < -10) Assert.True(plan.IsReached);
    }

    [Fact]
    public void RemembersTheLoudness() {
        string settingsFolder = Path.Combine(folder, "settings");
        string path = Path.Combine(settingsFolder, "export.txt");
        var settings = new ExportSettings(settingsFolder);
        CultureInfo before = CultureInfo.CurrentCulture;
        try {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            // The level stays even while another choice is selected.
            var options = new ExportOptions(AudioFormat.Wav, Loudness: LoudnessChoice.YouTube,
                                            CustomLevel: -18.5);
            settings.Write(options);
            Assert.Equal(options, settings.Read());
            Assert.Contains("CustomLevel=-18.5\n", File.ReadAllText(path));
        } finally {
            CultureInfo.CurrentCulture = before;
        }

        // From before there was one, and with what makes no sense.
        File.WriteAllText(path, "Format=Wav\nMono=True\nQuality=High\nChapterMarks=False\n");
        var old = new ExportOptions(AudioFormat.Wav, true, AudioQuality.High, false);
        Assert.Equal(old, settings.Read());
        Assert.Equal((LoudnessChoice.Off, -16), (old.Loudness, old.CustomLevel));
        File.AppendAllText(path, "Loudness=9\nCustomLevel=-99\n");
        Assert.Equal(old, settings.Read());
    }

    // Otherwise a caller that forgets the plan would make a file with the wrong loudness.
    [Fact]
    public void NeedsThePlanForItsLoudness() {
        Assert.Throws<ArgumentException>(() => Mixer.Encode(
            LayOut(Babble(0.1, 1)), new(AudioFormat.Wav, Loudness: LoudnessChoice.Podcast),
            Stream.Null));
    }
}
