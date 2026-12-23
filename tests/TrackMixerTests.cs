// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for exporting a track for each character and sound: that they add up to the mix, with or
// without its limiting, and what their files are called. Each of them is a tone of its own.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Xunit;

public sealed class TrackMixerTests: IDisposable {
    const int Mara = 1000, Tom = 1500, Storm = 2000, Knock = 3000;

    // The storm is too loud for the speech, and Mara and Tom are too loud together. The length
    // isn't a whole number of the limiter's steps.
    const string Loud = "{storm; under; loop}\n\nMara: [pause=0] Hi.\n\n" +
                        "Tom: [delay=-0.5; pause=0] Hi.\n\n{knock}\n\n{pause 0.2531}\n\n" +
                        "Mara: [pause=0.1] Hi.";

    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;

    string TracksFolder => Path.Combine(folder, "tracks");

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    MixLayout LayOut(string blocks, string options = "", double level = 0.7, int channels = 1) {
        File.WriteAllBytes(Path.Combine(folder, "storm.wav"),
                           Tones.Wav(Storm, 1, 0.8, channels: channels));
        File.WriteAllBytes(Path.Combine(folder, "knock.wav"), Tones.Wav(Knock, 0.5, 0.3));
        return LayOutFile($"Title\n{options}Voices\nMara: Nadia\nTom: Amina\nSounds\n" +
                          "storm: storm.wav\nknock: knock.wav\nunused: knock.wav\n" +
                          $"Script\n{blocks}", level);
    }

    MixLayout LayOutFile(string text, double level) {
        CheckResult check = ScriptParser.Parse(Encoding.UTF8.GetBytes(text), folder);
        Assert.True(check.Script is not null, string.Join("\n", check.Problems));
        return new MixLayout(check.Script, block => block is Cue cue
            ? ClipAudio.LoadSound(Mixer.ReadSample(cue, folder))
            : ClipAudio.LoadSpeech(Tones.Mp3(
                ((Dialog)block).Character.Name == "Mara" ? Mara : Tom, 1, 0.1, level)));
    }

    static List<float[]> Encode(MixLayout layout, TrackOptions options) {
        List<MemoryStream> outputs = layout.Tracks.Select(_ => new MemoryStream()).ToList();
        TrackMixer.Encode(layout, options, outputs);
        return outputs.Select(output => {
            byte[] file = output.ToArray();
            (float[] samples, int channels) = options.Format == AudioFormat.Flac
                ? Tones.DecodeFlac(file) : Tones.DecodeWav(file);
            Assert.Equal(layout.Channels, channels);
            return samples;
        }).ToList();
    }

    static float[] Add(List<float[]> tracks) {
        Assert.All(tracks, track => Assert.Equal(tracks[0].Length, track.Length));
        return Enumerable.Range(0, tracks[0].Length).Select(i => tracks.Sum(t => t[i])).ToArray();
    }

    static float[] EncodeMix(MixLayout layout) {
        using var output = new MemoryStream();
        Mixer.Encode(layout, new(AudioFormat.Wav), output);
        return Tones.DecodeWav(output.ToArray()).Samples;
    }

    static void AssertSame(float[] expected, float[] actual) {
        Assert.Equal(expected.Length, actual.Length);
        // Each track is rounded by itself.
        Assert.InRange(expected.Zip(actual, (a, b) => Math.Abs(a - b)).Max(), 0, 0.00015);
    }

    [Theory]
    [InlineData(AudioFormat.Flac, 1)]
    [InlineData(AudioFormat.Flac, 2)]
    [InlineData(AudioFormat.Wav, 1)]
    public void WithLimitingTheTracksAddUpToTheMix(AudioFormat format, int channels) {
        MixLayout layout = LayOut(Loud, channels: channels);
        float[] mix = EncodeMix(layout);
        AssertSame(mix, Add(Encode(layout, new TrackOptions(format, AvoidLimiting: false))));
        // The limiter does have something to do.
        Assert.InRange(mix.Max(Math.Abs), 0.9, 0.9501);
        Assert.InRange(TrackMixer.FindVolume(layout), 1, 80);
    }

    // It is the same as if the user had given the whole script that volume.
    [Theory]
    [InlineData("", 1)]
    [InlineData("", 2)]
    [InlineData("[volume=87]\n", 1)]
    [InlineData("[volume=150]\n", 1)]
    public void WithoutLimitingTheTracksAreAQuieterScript(string options, int channels) {
        MixLayout layout = LayOut(Loud, options, channels: channels);
        double volume = TrackMixer.FindVolume(layout);
        Assert.Equal(Math.Floor(volume), volume);
        // What the script has now doesn't change what it has to be.
        Assert.Equal(TrackMixer.FindVolume(LayOut(Loud, channels: channels)), volume, 1.0);

        MixLayout quieter = LayOut(Loud, $"[volume={volume}]\n", channels: channels);
        Assert.Equal(volume, TrackMixer.FindVolume(quieter));
        float[] sum = Add(Encode(layout, new TrackOptions()));
        AssertSame(EncodeMix(quieter), sum);
        AssertSame(Add(Encode(quieter, new TrackOptions(AvoidLimiting: false))), sum);

        // It is the highest that does it.
        MixLayout louder = LayOut(Loud, $"[volume={volume + 1}]\n", channels: channels);
        Assert.Equal(volume, TrackMixer.FindVolume(louder));
    }

    [Fact]
    public void BothAreTheSameIfNothingIsTooLoud() {
        MixLayout layout = LayOut("{knock; under}\n\nMara: Hi.", "[volume=90.5]\n", level: 0.3);
        Assert.Equal(90.5, TrackMixer.FindVolume(layout));
        Assert.Equal(Encode(layout, new TrackOptions(AvoidLimiting: false)),
                     Encode(layout, new TrackOptions()));
    }

    // Each has only its own tone, where it plays.
    [Fact]
    public void EachTrackHasOneCharacterOrSound() {
        MixLayout layout = LayOut(Loud, level: 0.2);
        Assert.Equal([("Mara", true), ("Tom", true), ("storm", false), ("knock", false)],
                     layout.Tracks.Select(track => (track.Name, track.IsVoice)));
        List<float[]> tracks = Encode(layout, new TrackOptions());
        double gain = Loudness.ToGain(TrackMixer.FindVolume(layout));
        (int Pitch, double Level, double[] Times)[] expected = [
            (Mara, 0.2, [0.2, 0.7, 2.7]), (Tom, 0.2, [0.7, 1.2]),
            (Storm, 0.8, [0.2, 0.7, 1.2, 1.7, 2.1, 2.7]), (Knock, 0.3, [1.7]),
        ];
        for(int track = 0; track < tracks.Count; track++) {
            foreach((int pitch, double level, double[] times) in expected) {
                foreach(double time in expected[2].Times) {
                    bool isHeard = pitch == expected[track].Pitch && times.Contains(time);
                    Assert.Equal(isHeard ? level * gain : 0,
                                 Tones.Level(tracks[track], pitch, time), 0.02);
                }
            }
        }
    }

    [Fact]
    public void WhatIsNeverHeardHasNoTrack() {
        MixLayout layout = LayOut("{storm; under; volume=0}\n\n{knock; under}\n\n{knock; stop}" +
                                  "\n\nMara: [volume=0] Hi.\n\nTom: Hi.");
        Assert.Equal(["Tom"], layout.Tracks.Select(track => track.Name));
    }

    [Fact]
    public void ASoundWithoutAFileHasNoTrack() {
        MixLayout layout = LayOutFile("Title\nVoices\nTom: Amina\nSounds\nlater: [tbd]\nScript\n" +
                                      "{later; under; loop=1}\n\nTom: Hi.", 0.5);
        Assert.Equal(["Tom"], layout.Tracks.Select(track => track.Name));
    }

    [Fact]
    public void TheFilesHaveTheNamesOfTheTracks() {
        LayOut("Mara: Hi."); // writes the sounds
        string longName = new string('x', 120);
        MixLayout layout = LayOutFile(
            $"T\nVoices\nMara: Nadia\nA/B?: Amina\nA_B_: Amina\n{longName}: Amina\nSounds\n" +
            $"mara: knock.wav\nScript\n{{mara}}\n\nMara: Hi.\n\nA/B?: Hi.\n\nA_B_: Hi.\n\n" +
            $"{longName}: Hi.", 0.2);
        Assert.Equal(["Voice-Mara.flac", "Voice-A_B_.flac", "Voice-A_B_-2.flac",
                      $"Voice-{longName[..100]}.flac", "Sound-mara.flac"],
                     TrackMixer.FindFileNames(layout, new TrackOptions()));
    }

    [Theory]
    [InlineData("visitor", "visitor-Tracks")]
    [InlineData(" Old Tom's $5 & (more) ", "Old_Tom_s__5____more_-Tracks")]
    [InlineData("Zoë\u00a0नमस्ते 1.2", "Zoë_नमस्ते_1.2-Tracks")]
    public void NamesNeedNoQuotesInAShell(string script, string expected) {
        Assert.Equal(expected, TrackMixer.FindFolderName(script));
    }

    [Fact]
    public void EstimatesTheSizeOfWavs() {
        MixLayout layout = LayOut(Loud, channels: 2);
        var options = new TrackOptions(AudioFormat.Wav);
        TrackMixer.WriteFiles(layout, options, TracksFolder);
        double size = Directory.GetFiles(TracksFolder).Sum(path => new FileInfo(path).Length);
        Assert.InRange(TrackMixer.EstimateSize(layout, options) / size, 0.99, 1);
    }

    [Fact]
    public void WritesAllOfTheFilesOrNone() {
        MixLayout layout = LayOut(Loud);
        var options = new TrackOptions();
        void Cancel() {
            using var cancellation = new CancellationTokenSource();
            Assert.ThrowsAny<OperationCanceledException>(() => TrackMixer.WriteFiles(
                layout, options, TracksFolder, part => {
                    if(part > 0.3) cancellation.Cancel();
                }, cancellation.Token));
        }
        Cancel();
        Assert.False(Directory.Exists(TracksFolder));

        var reports = new List<double>();
        TrackMixer.WriteFiles(layout, options, TracksFolder, reports.Add);
        Assert.Equal((0, 1), (reports[0], reports[^1]));
        Assert.Equal(reports.Order(), reports);
        string[] expected = TrackMixer.FindFileNames(layout, options).Order().ToArray();
        Assert.Equal(expected, Directory.GetFiles(TracksFolder).Select(Path.GetFileName).Order());

        // What is there stays, and is only replaced by what is finished.
        string mara = Path.Combine(TracksFolder, "Voice-Mara.flac");
        File.WriteAllText(mara, "before");
        File.WriteAllText(Path.Combine(TracksFolder, "notes.txt"), "mine");
        Cancel();
        Assert.Equal("before", File.ReadAllText(mara));
        TrackMixer.WriteFiles(layout, options, TracksFolder);
        Assert.NotEqual("before", File.ReadAllText(mara));
        Assert.Equal(expected.Length + 1, Directory.GetFiles(TracksFolder).Length);
    }

    // It is refused before anything is written.
    [Fact]
    public void RefusesWavsThatAreTooLong() {
        MixLayout layout = LayOut("{storm}\n\n{pause 25200}\n\nMara: Hi.", channels: 2);
        Assert.Throws<InvalidDataException>(() => TrackMixer.WriteFiles(
            layout, new TrackOptions(AudioFormat.Wav, AvoidLimiting: false), TracksFolder));
        Assert.False(Directory.Exists(TracksFolder));
    }

    [Fact]
    public void RemembersTheLastChoice() {
        var settings = new ExportSettings(Path.Combine(folder, "settings"));
        Assert.Equal(new TrackOptions(), settings.ReadTracks());
        var options = new TrackOptions(AudioFormat.Wav, AvoidLimiting: false);
        settings.Write(options);
        Assert.Equal(options, settings.ReadTracks());

        // The normal export has its own.
        Assert.Equal(ExportOptions.Default, settings.Read());
        settings.Write(new ExportOptions(AudioFormat.Ogg));
        Assert.Equal(options, settings.ReadTracks());

        File.WriteAllText(Path.Combine(folder, "settings", "export-tracks.txt"),
                          "Format=Mp3\nAvoidLimiting=perhaps\n");
        Assert.Equal(new TrackOptions(), settings.ReadTracks());
    }
}
