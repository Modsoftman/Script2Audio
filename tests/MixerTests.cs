// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for mixing a script: that everything in it is heard when it should be, and how loud. Each
// character and sound is a tone of its own.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

public sealed class MixerTests: IDisposable {
    // The pitches. Each is a whole number of waves in what Tones.Level measures.
    const int Mara = 1000, Tom = 1500, Storm = 2000, Knock = 3000;

    const double Full = 0.25; // how loud each of them is

    // What a volume of 50 or 200 makes of that: 10 decibels less or more.
    const double Half = 0.0791, Twice = 0.791;

    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;

    public MixerTests() {
        File.WriteAllBytes(Path.Combine(folder, "storm.wav"), Tones.Wav(Storm, 1));
        File.WriteAllBytes(Path.Combine(folder, "knock.mp3"), Tones.Mp3(Knock, 0.5));
    }

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    Script Read(string blocks, string options = "", string toms = "") {
        CheckResult check = ScriptParser.Parse(Encoding.UTF8.GetBytes(
            $"Title\n{options}Voices\nMara: Nadia\nTom: Amina{toms}\nSounds\nstorm: storm.wav\n" +
            $"knock: knock.mp3; volume=50\nScript\n{blocks}"), folder);
        Assert.NotNull(check.Script);
        return check.Script;
    }

    // Mixes "blocks", the Script section. Each dialog has a second of its character's tone and then
    // 0.4 seconds of silence.
    float[] Mix(string blocks, double level = Full) {
        Script script = Read(blocks);
        return Tones.Decode(MakeMp3(script, Speech(script, level))).Samples;
    }

    static readonly ExportOptions Mp3 = new ExportOptions(AudioFormat.Mp3);

    byte[] MakeMp3(Script script, IReadOnlyList<byte[]> speech) {
        using var output = new MemoryStream();
        Mixer.Mix(script, speech, folder, Mp3, output);
        return output.ToArray();
    }

    static IReadOnlyList<byte[]> Speech(Script script, double level = Full) {
        return script.Dialogs.Select(dialog => Tones.Mp3(
            dialog.Character.Name == "Mara" ? Mara : Tom, 1, 0.4, level)).ToList();
    }

    // Checks that "pitch" is heard from "start" to "end" at "level", and not outside them, looking
    // only at the times between "from" and "until".
    static void AssertHeard(float[] mix, int pitch, double start, double end, double level = Full,
                            double from = 0, double until = double.MaxValue) {
        const double near = 0.08;
        for(double time = 0.03; time < Tones.Length(mix) - 0.03; time += 0.02) {
            if(time < from || time > until) continue;
            if(Math.Abs(time - start) < near || Math.Abs(time - end) < near) continue;
            double expected = time > start && time < end ? level : 0;
            Assert.InRange(Tones.Level(mix, pitch, time), expected - 0.02, expected + 0.02);
        }
        Assert.True(Tones.Length(mix) > end - near);
    }

    static void AssertLength(double seconds, float[] mix) {
        Assert.Equal(seconds, Tones.Length(mix), 0.06);
    }

    [Fact]
    public void DialogsAndSoundsFollowEachOther() {
        float[] mix = Mix("Mara: Hi.\n\n{knock}\n\nTom: [volume=200] Hi.");
        AssertHeard(mix, Mara, 0, 1);
        AssertHeard(mix, Knock, 1.4, 1.9, Half);
        AssertHeard(mix, Tom, 1.9, 2.9, Twice);
        AssertLength(3.3, mix);
    }

    // The natural pause gets shorter with the words, but a pause that was asked for doesn't, and
    // neither do the sounds.
    [Fact]
    public void ADialogsTempoIsOnlyForItsSpeech() {
        float[] mix = Mix("Mara: [tempo=2] Hi.\n\n{knock}\n\nTom: [tempo=0.8; pause=0.5] Hi." +
                          "\n\nMara: Hi.");
        AssertHeard(mix, Mara, 0, 0.5, until: 2);
        AssertHeard(mix, Knock, 0.7, 1.2, Half);
        AssertHeard(mix, Tom, 1.2, 2.45);
        AssertHeard(mix, Mara, 2.95, 3.95, from: 1);
        AssertLength(4.35, mix);
    }

    // Nothing else changes, or moves.
    [Fact]
    public void ADialogsPitchIsOnlyForItsSpeech() {
        float[] mix = Mix("Mara: [pitch=-12] Hi.\n\n{knock}\n\nTom: Hi.");
        AssertHeard(mix, Mara / 2, 0, 1);
        AssertHeard(mix, Knock, 1.4, 1.9, Half);
        AssertHeard(mix, Tom, 1.9, 2.9);
        AssertLength(3.3, mix);
    }

    // The pitch leaves the length as it is, and the tempo the pitch.
    [Fact]
    public void ACuesTempoAndPitchAreOnlyForThatCue() {
        float[] mix = Mix("{knock; pitch=-12}\n\n{knock; tempo=0.5}\n\n{pause 0.4}\n\n{knock}");
        AssertHeard(mix, Knock / 2, 0, 0.5, Half);
        AssertHeard(mix, Knock, 0.5, 1.5, Half, until: 1.7);
        AssertHeard(mix, Knock, 1.9, 2.4, Half, from: 1.7);
        AssertLength(2.4, mix);
    }

    // A loop that only sets the volume has no pitch of its own, and mustn't break this off.
    [Theory]
    [InlineData("{storm; loop=0.7; pitch=1}\n\n{storm; loop=0}\n\n{storm; loop=1.4; pitch=1}")]
    [InlineData("{storm; loop=0}\n\n{storm; loop=0.7; pitch=1}\n\n{storm; loop=1.4; pitch=1}")]
    public void ALoopWithAPitchCarriesOn(string blocks) {
        Assert.Equal(Mix("{storm; loop=2.1; pitch=1}"), Mix(blocks));
    }

    // All the seconds in the script get shorter with it. The sounds here are as they were without
    // it, to show that only the seconds are divided.
    [Fact]
    public void TheScriptsTempoIsForEverySecond() {
        Script script = Read("Mara: [pause=1] Hi.\n\n{pause 2}\n\nTom: [delay=0.5; pause=0] Hi." +
                             "\n\nMara: [delay=-0.4] Hi.\n\n{storm; loop=3}\n\n{storm; loop=1}" +
                             "\n\n{knock}", "[tempo=2]\n");
        byte[] speech = Tones.Mp3(Mara, 1);
        var layout = new MixLayout(script, block => block is Cue cue
            ? ClipAudio.LoadSound(new SoundSample(Path.Combine(folder, cue.Sound.Path), 100,
                                                  Loop: false, Seconds: null))
            : ClipAudio.LoadSpeech(speech, 2));
        // The speech is half a second long, with no pause of its own.
        // A part starts before any delay of its own, unless that is negative.
        double[] starts = [0, 1, 2, 2.55, 3.05, 4.55, 5.05];
        Assert.Equal(starts.Length, layout.Parts.Count);
        for(int i = 0; i < starts.Length; i++) {
            Assert.Equal(starts[i], layout.Parts[i].Start, 0.06);
        }
        Assert.Equal(5.55, layout.Seconds, 0.12);
    }

    [Fact]
    public void ASoundPlaysUnderTheScriptUntilItIsStopped() {
        float[] mix = Mix("{storm; under; loop; volume=50}\n\nMara: Hi.\n\n{storm; stop}\n\n" +
                          "Tom: Hi.");
        AssertHeard(mix, Storm, 0, 1.4, Half);
        AssertHeard(mix, Mara, 0, 1);
        AssertHeard(mix, Tom, 1.4, 2.4);
    }

    // The storm is a second long, so these repeat it, cut it off, and play it as it is.
    [Theory]
    [InlineData("{storm; under; loop=2.5}", 2.5, 2.5)]
    [InlineData("{storm; under; loop=0.5}", 0.5, 1.4)]
    [InlineData("{storm; under}", 1, 1.4)]
    [InlineData("{storm; under; loop}", 1.4, 1.4)]
    public void OnlyPlainLoopsStopWithTheScript(string cue, double end, double length) {
        float[] mix = Mix($"{cue}\n\nMara: Hi.");
        AssertHeard(mix, Storm, 0, end);
        AssertHeard(mix, Mara, 0, 1);
        AssertLength(length, mix);
    }

    // If both copies of the storm played, it would be louder or quieter.
    [Fact]
    public void StartingASoundAgainReplacesIt() {
        float[] mix = Mix("{storm; under; loop}\n\nMara: Hi.\n\n{storm; volume=50}\n\nTom: Hi.");
        for(double time = 0.1; time < 1.3; time += 0.1) {
            Assert.Equal(Full, Tones.Level(mix, Storm, time), 0.02);
        }
        for(double time = 1.5; time < 2.3; time += 0.1) {
            Assert.Equal(Half, Tones.Level(mix, Storm, time), 0.02);
        }
        AssertHeard(mix, Tom, 2.4, 3.4);
        Assert.Equal(0, Tones.Level(mix, Storm, 2.6), 0.02);
    }

    // Starting the storm again would fade it out and in, and start it from the beginning.
    [Theory]
    [InlineData("{storm; loop=0.7}\n\n{storm; loop=0.7}\n\n{storm; loop=0.7}")]
    [InlineData("{storm; under; loop=0.7}\n\n{pause 0.7}\n\n{storm; loop=1.4}")]
    [InlineData("{storm; under; loop=2}\n\n{pause 0.7}\n\n{storm; loop=1.4}")]
    public void ALoopThatFollowsOnCarriesOn(string blocks) {
        float[] joined = Mix($"{blocks}\n\nMara: Hi.");
        float[] whole = Mix("{storm; loop=2.1}\n\nMara: Hi.");
        Assert.Equal(whole.Length, joined.Length);
        for(int i = 0; i < whole.Length; i++) Assert.Equal(whole[i], joined[i], 0.001);
    }

    // Going down by 20 decibels takes 4/3 of a second, and is 10 decibels down halfway. It is the
    // same whether the first loop has ended or is still playing.
    [Theory]
    [InlineData("{storm; loop=1}")]
    [InlineData("{storm; under; loop=5}\n\n{pause 1}")]
    public void ALoopThatFollowsOnChangesVolumeGradually(string first) {
        float[] mix = Mix($"{first}\n\n{{storm; loop=3; volume=25}}\n\nMara: Hi.");
        Assert.Equal(Full, Tones.Level(mix, Storm, 0.9), 0.02);
        Assert.Equal(Full * Math.Pow(10, -3.0 / 20), Tones.Level(mix, Storm, 1.2), 0.02);
        Assert.Equal(Full * Math.Pow(10, -10.0 / 20), Tones.Level(mix, Storm, 1 + 2.0 / 3), 0.02);
        Assert.Equal(Full / 10, Tones.Level(mix, Storm, 3), 0.01);
    }

    // A loop too short for the change hands on the volume that it got to.
    [Fact]
    public void AChangeOfVolumeCarriesOnAcrossShortLoops() {
        float[] joined = Mix("{storm; loop=1}\n\n{storm; loop=0.5; volume=25}\n\n" +
                             "{storm; loop=2.5; volume=25}\n\nMara: Hi.");
        float[] whole = Mix("{storm; loop=1}\n\n{storm; loop=3; volume=25}\n\nMara: Hi.");
        Assert.Equal(whole.Length, joined.Length);
        for(int i = 0; i < whole.Length; i++) Assert.Equal(whole[i], joined[i], 0.001);
    }

    // Checks how loud the storm is, as a percentage, at each of the times in "levels", written as
    // "time:volume".
    static void AssertVolumes(float[] mix, string levels) {
        foreach(string level in levels.Split(' ')) {
            double[] pair = level.Split(':').Select(
                text => double.Parse(text, CultureInfo.InvariantCulture)).ToArray();
            double expected = Full * Loudness.ToGain(pair[1]);
            double actual = Tones.Level(mix, Storm, pair[0]);
            Assert.True(Math.Abs(expected - actual) < 0.012,
                        $"At {pair[0]} seconds it is {actual}, not {expected}.");
        }
    }

    // A ramp is even in volume, so it is at half of it halfway.
    [Theory]
    // At both ends of a loop, and of a sound that plays once, which is a second long.
    [InlineData("{storm; loop=5; ramp-start=2; ramp-end=1}",
                "0.1:5 1:50 1.8:90 2.5:100 3.9:100 4.5:50 4.9:10")]
    [InlineData("{storm; ramp-start=0.4; ramp-end=0.4}", "0.2:50 0.5:100 0.8:50")]
    // They are shortened by as much if they don't fit.
    [InlineData("{storm; ramp-start=3; ramp-end=1}", "0.375:50 0.6:80 0.875:50")]
    // Two loops make one ramp, from either side of where they join, or both.
    [InlineData("{storm; loop=5; ramp-end=2}\n\n{storm; loop=5; ramp-start=3; volume=50}",
                "2.9:100 4:90 5:80 6:70 7:60 8.1:50 9.8:50")]
    [InlineData("{storm; loop=2; ramp-end=1}\n\n{storm; loop=2; volume=50}",
                "0.9:100 1.5:75 2.1:50 3.8:50")]
    [InlineData("{storm; loop=2}\n\n{storm; loop=2; volume=50; ramp-start=1}",
                "1.9:100 2.5:75 3.1:50")]
    [InlineData("{storm; loop=1}\n\n{storm; loop=1; volume=50; ramp-start=0}", "0.9:100 1.1:50")]
    // That is the same for one that is taken over while it plays, which hadn't got to its end.
    [InlineData("{storm; under; loop; ramp-end=1}\n\n{pause 2}\n\n" +
                "{storm; loop=3; volume=50; ramp-start=1}",
                "0.9:100 1.5:87.5 2:75 2.5:62.5 3.1:50")]
    [InlineData("{storm; under; loop=9; ramp-end=1}\n\n{pause 2}\n\n{storm; loop=1; volume=50}",
                "0.9:100 1.5:75 2.1:50")]
    // A loop of no length sets the volume at one moment.
    [InlineData("{storm; loop=3; ramp-end=2}\n\n{storm; loop=0; volume=0}\n\n" +
                "{storm; loop=3; volume=50; ramp-start=2}", "0.9:100 2:50 3:0 4:25 5.1:50")]
    [InlineData("{storm; loop=2}\n\n{storm; loop=0; volume=0}\n\n" +
                "{storm; loop=3; volume=50; ramp-start=2}", "1.9:100 2.1:2.5 3:25 4.1:50")]
    [InlineData("{storm; under; loop; ramp-end=1}\n\n{pause 2}\n\n{storm; loop=0; volume=50}",
                "0.9:100 1.5:75 1.9:55")]
    [InlineData("{storm; loop=0; volume=0}\n\n{storm; loop=3; ramp-start=2}", "1:50 2.1:100")]
    // Before a stop or the end of the script, it goes to silence.
    [InlineData("{storm; under; loop; ramp-end=1}\n\n{pause 2}\n\n{storm; stop}\n\n{pause 1}",
                "0.9:100 1.5:50 1.9:10 2.1:0")]
    // A stop can have a ramp, which joins the one before it.
    [InlineData("{storm; under; loop}\n\n{pause 1}\n\n{storm; stop; ramp-start=2}",
                "0.9:100 2:50 2.9:5")]
    [InlineData("{storm; under; loop; ramp-end=1}\n\n{pause 2}\n\n{storm; stop; ramp-start=1}",
                "0.9:100 1.5:75 2:50 2.5:25")]
    // It can't make a sound any longer.
    [InlineData("{storm; under}\n\n{pause 0.5}\n\n{storm; stop; ramp-start=5}\n\n{pause 1}",
                "0.4:100 0.75:50 1.1:0")]
    // Until it ends, the sound can be stopped again, or go on.
    [InlineData("{storm; under; loop}\n\n{storm; stop; under; ramp-start=4}\n\n{pause 2}\n\n" +
                "{storm; stop; ramp-start=1}\n\n{pause 1}", "1:75 2:50 2.5:25 3.1:0")]
    [InlineData("{storm; under; loop}\n\n{storm; stop; under; ramp-start=4}\n\n{pause 2}\n\n" +
                "{storm; loop=3; ramp-start=2}", "1:75 2:50 3:75 4.1:100")]
    public void RampsChangeTheVolumeEvenly(string blocks, string levels) {
        AssertVolumes(Mix(blocks + "\n\nMara: Hi."), levels);
    }

    // The script waits for a ramp that stops a sound, or goes on over it, or waits for it later.
    [Theory]
    [InlineData("{storm; stop; ramp-start=2}", "", 3)]
    [InlineData("{storm; stop; ramp-start=2}", "[delay=-0.5] ", 2.5)]
    [InlineData("{storm; stop; ramp-start=2}", "[delay=-9] ", 1)]
    [InlineData("{storm; stop; under; ramp-start=2}", "", 1)]
    [InlineData("{storm; stop; under; ramp-start=2}\n\n{storm; wait}", "", 3)]
    [InlineData("{storm; stop}", "", 1)]
    public void AStopWithARampTakesTime(string stop, string directions, double start) {
        float[] mix = Mix("{storm; under; loop}\n\n{pause 1}\n\n" +
                          $"{stop}\n\nMara: {directions}Hi.");
        AssertHeard(mix, Mara, start, start + 1);
    }

    [Fact]
    public void ARampGoesOnAfterTheScript() {
        float[] mix = Mix("{storm; under; loop}\n\nMara: [pause=0] Hi.\n\n" +
                          "{storm; stop; under; ramp-start=2}");
        AssertLength(3, mix);
        AssertVolumes(mix, "0.9:100 2:50 2.8:10");
    }

    // A loop that nothing stops falls to silence before the script ends.
    [Fact]
    public void ALoopCanEndWithTheScript() {
        float[] mix = Mix("Mara: [pause=0] Hi.\n\n{storm; under; loop; ramp-end=1}\n\n{pause 2}");
        AssertLength(3, mix);
        AssertVolumes(mix, "1.9:100 2.5:50 2.9:10");
    }

    // The storm gets louder as it goes on, so that where it is in its file can be heard.
    [Theory]
    [InlineData("{storm; stop}", 2)]
    [InlineData("{storm; stop; ramp-start=0.5}", 2.5)]
    public void AStoppedSoundStartsFromTheBeginning(string stop, double start) {
        File.WriteAllBytes(Path.Combine(folder, "storm.wav"),
                           Tones.Wav(Storm, 5, time => 0.1 * time));
        float[] mix = Mix($"{{storm; under; loop}}\n\n{{pause 2}}\n\n{stop}\n\n" +
                          "{storm; loop=3}\n\nMara: Hi.");
        Assert.Equal(0.1, Tones.Level(mix, Storm, start + 1), 0.01);
        Assert.Equal(0.25, Tones.Level(mix, Storm, start + 2.5), 0.01);
    }

    // One that a loop of no length comes between carries on from the same place.
    [Fact]
    public void AMomentOfSilenceDoesNotStartASoundAgain() {
        float[] joined = Mix("{storm; loop=0.7}\n\n{storm; loop=0}\n\n{storm; loop=1.4}\n\n" +
                             "Mara: Hi.");
        float[] whole = Mix("{storm; loop=2.1}\n\nMara: Hi.");
        Assert.Equal(whole.Length, joined.Length);
        for(int i = 0; i < whole.Length; i++) Assert.Equal(whole[i], joined[i], 0.001);
    }

    // The tempo of the script makes ramps shorter too.
    [Fact]
    public void TheTempoIsForRampsToo() {
        Script script = Read("{storm; loop=6; ramp-start=4}\n\nMara: [pause=0] Hi.", "[tempo=2]\n");
        float[] mix = Tones.Decode(MakeMp3(script, Speech(script))).Samples;
        AssertHeard(mix, Mara, 3, 3.5);
        AssertVolumes(mix, "0.5:25 1:50 2.1:100");
    }

    [Theory]
    [InlineData("pause=0", "volume=100", 1)]
    [InlineData("pause=0.2", "volume=100", 1.2)]
    [InlineData("pause=2", "volume=100", 3)]
    [InlineData("volume=100", "delay=0.5", 1.9)]
    [InlineData("pause=1", "delay=0.5", 2.5)]
    [InlineData("volume=100", "delay=-0.2", 1.2)]
    [InlineData("pause=0", "delay=-0.6", 0.4)]
    [InlineData("pause=0", "delay=-9", 0)]
    public void DelayAndPauseMoveTheNextDialog(string first, string second, double start) {
        float[] mix = Mix($"Mara: [{first}] Hi.\n\nTom: [{second}] Hi.");
        AssertHeard(mix, Mara, 0, 1);
        AssertHeard(mix, Tom, start, start + 1);
        AssertLength(start + 1.4, mix);
    }

    // The storm lasts a second, or as long as it loops, and the knock half a second. The dialogs
    // last a second. Each sound that is heard is listed with when it starts and ends, in the order
    // of the cues, and then when the script goes on.
    [Theory]
    [InlineData("{storm; delay=0.5; pause=0.7}", "storm 0.5-1.5", 2.2)]
    [InlineData("{storm; under; delay=0.5}", "storm 0.5-1.5", 0)]
    [InlineData("Mara: [pause=0] Hi.\n\n{storm; delay=-0.4}", "storm 0.6-1.6", 1.6)]
    [InlineData("Mara: [pause=0] Hi.\n\n{storm; under; delay=-0.4}", "storm 0.6-1.6", 1)]
    [InlineData("Mara: [pause=0] Hi.\n\n{knock; delay=-0.8}", "knock 0.2-0.7", 1)]
    [InlineData("Mara: [pause=0] Hi.\n\n{knock; delay=-9}", "knock 0-0.5", 1)]
    // Each cuts off the one before when it starts, and not when it is cued.
    [InlineData("{storm; under; delay=1}\n\n{storm; under; delay=1.5}",
                "storm 1-1.5, storm 1.5-2.5", 0)]
    [InlineData("{storm; under; delay=2}\n\n{storm; under; delay=1}", "storm 1-2", 0)]
    [InlineData("{storm; under; loop=3}\n\n{storm; under; delay=2}\n\n{storm; delay=1}",
                "storm 0-1, storm 1-2", 2)]
    // It is stopped before it starts, so it doesn't cut off what was playing either.
    [InlineData("{storm; under; delay=1}\n\n{storm; stop}\n\n{pause 2}", "", 2)]
    [InlineData("{storm; under; loop}\n\n{storm; under; delay=2}\n\n{pause 1}\n\n" +
                "{storm; stop}\n\n{pause 3}", "storm 0-1", 4)]
    [InlineData("{storm; under; loop}\n\n{storm; under; loop; delay=9; volume=50}\n\n{pause 1}",
                "storm 0-1", 1)]
    [InlineData("{storm; under; delay=1}\n\n{storm; wait}", "storm 1-2", 2)]
    // It starts before the stop, so there is nothing left to stop.
    [InlineData("{storm; under; loop}\n\nMara: [pause=0] Hi.\n\n{storm; stop}\n\n" +
                "{storm; loop=2; delay=-0.5}", "storm 0-0.5, storm 0.5-2.5", 2.5)]
    public void ADelayMovesASound(string blocks, string sounds, double end) {
        Script script = Read(blocks);
        MixLayout layout = LayOut(script);
        Assert.Equal(sounds, string.Join(", ", script.Blocks.Zip(layout.Parts)
            .Where(pair => pair.Second.SoundEnd > pair.Second.SoundStart)
            .Select(pair => string.Create(CultureInfo.InvariantCulture,
                $"{((Cue)pair.First).Sound.Name} {Math.Round(pair.Second.SoundStart, 1)}-" +
                $"{Math.Round(pair.Second.SoundEnd.Value, 1)}"))));
        Assert.Equal(end, layout.Parts[^1].Next, 0.03);
    }

    // The loop goes on through all of it, and only its volume changes, where the second cue starts.
    [Theory]
    [InlineData("{storm; under; loop}\n\n{storm; under; loop; volume=50; delay=2}\n\n{pause 4}",
                "0.5:100 1.5:100 3:50 3.8:50")]
    [InlineData("{storm; under; loop}\n\n{knock}\n\n{pause 2.5}\n\n" +
                "{storm; loop=3; volume=50; delay=-1}",
                "0.5:100 1.5:100 3:50 4.8:50")]
    // A stop that comes before the delay is over finds the first one still playing.
    [InlineData("{storm; under; loop}\n\n{storm; under; loop; volume=0; delay=2}\n\n" +
                "{pause 1}\n\n{storm; stop; ramp-start=2}\n\n{pause 1}",
                "0.5:100 2:50 3.5:0")]
    // The ramp of the stop never starts.
    [InlineData("{storm; under; loop}\n\n{knock}\n\n{pause 2.5}\n\n" +
                "{storm; stop; under; ramp-start=4}\n\n" +
                "{storm; loop=3; delay=-1}", "0.5:100 2.5:100 4:100 4.8:100")]
    public void ADelayedLoopCarriesOn(string blocks, string levels) {
        AssertVolumes(Mix(blocks), levels);
    }

    // Tom interrupts and stops first, so the script goes on when Mara has finished.
    [Fact]
    public void ContinuesWhenBothHaveFinished() {
        float[] mix = Mix("Mara: [pause=1] Hi.\n\nTom: [delay=-9; pause=0] Hi.\n\n{knock}");
        AssertHeard(mix, Tom, 0, 1);
        AssertHeard(mix, Knock, 2, 2.5, Half);
    }

    // The storm lasts 2.5 seconds, and the dialog before the wait ends after 1.4.
    [Theory]
    [InlineData("", 2.5)]
    [InlineData("[delay=-0.5] ", 2)]
    [InlineData("[delay=-9] ", 0)]
    public void WaitsForASoundUnderTheScript(string directions, double start) {
        float[] mix = Mix("{storm; under; loop=2.5}\n\nMara: Hi.\n\n{storm; wait}\n\n" +
                          $"Tom: {directions}Hi.");
        AssertHeard(mix, Storm, 0, 2.5);
        AssertHeard(mix, Mara, 0, 1);
        AssertHeard(mix, Tom, start, start + 1);
    }

    // The storm is over before Mara is.
    [Fact]
    public void WaitingForASoundThatHasEndedDoesNothing() {
        float[] mix = Mix("{storm; under}\n\nMara: Hi.\n\n{storm; wait}\n\nTom: Hi.");
        AssertHeard(mix, Storm, 0, 1);
        AssertHeard(mix, Tom, 1.4, 2.4);
    }

    [Fact]
    public void PausesWhileSoundsPlayOn() {
        float[] mix = Mix("{storm; under; loop}\n\nMara: [pause=0] Hi.\n\n" +
                          "{pause 0.75}\n\nTom: Hi.\n\n{pause 1}");
        AssertHeard(mix, Storm, 0, 4.15);
        AssertHeard(mix, Tom, 1.75, 2.75);
        AssertLength(4.15, mix);
    }

    // Four tones at 0.9 would be far too loud together. Clipping them would add other tones.
    [Fact]
    public void GetsQuieterInsteadOfClipping() {
        float[] mix = Mix("{storm; under; volume=200}\n\nMara: [pause=0; volume=200] Hi.\n\n" +
                          "Tom: [delay=-9; volume=200] Hi.", level: 0.9);
        Assert.InRange(mix.Max(Math.Abs), 0.8, 1.0);
        for(double time = 0.2; time < 0.9; time += 0.1) {
            Assert.InRange(Tones.Level(mix, 2500, time), 0, 0.01);
            Assert.Equal(Tones.Level(mix, Mara, time), Tones.Level(mix, Tom, time), 0.03);
        }
    }

    // With Mara at 0.5, there is room for the storm at 0.57, as the peaks of these two tones never
    // come together.
    [Theory]
    [InlineData(50, 0.253)]
    [InlineData(100, 0.57)]
    public void ASoundGivesWayToTheSpeech(int volume, double expected) {
        File.WriteAllBytes(Path.Combine(folder, "storm.wav"), Tones.Wav(Storm, 2, level: 0.8));
        float[] mix = Mix($"{{storm; under; volume={volume}}}\n\nMara: [delay=0.5] Hi.",
                          level: 0.5);
        for(double time = 0.6; time < 1.4; time += 0.1) {
            Assert.Equal(0.5, Tones.Level(mix, Mara, time), 0.03);
            Assert.Equal(expected, Tones.Level(mix, Storm, time), 0.03);
        }
        // By itself, it is as loud as it was made.
        Assert.Equal(0.8 * Loudness.ToGain(volume), Tones.Level(mix, Storm, 0.3), 0.03);
    }

    // The speech leaves no room, but the storm keeps half of its volume, and then both of them are
    // turned down by as much.
    [Fact]
    public void ASoundNeverVanishesUnderLoudSpeech() {
        File.WriteAllBytes(Path.Combine(folder, "storm.wav"), Tones.Wav(Storm, 1, level: 0.4));
        float[] mix = Mix("{storm; under}\n\nMara: Hi.", level: 0.94);
        for(double time = 0.2; time < 0.9; time += 0.1) {
            double speech = Tones.Level(mix, Mara, time), sound = Tones.Level(mix, Storm, time);
            Assert.InRange(speech, 0.75, 0.9);
            Assert.Equal(0.2 / 0.94, sound / speech, 0.03);
        }
    }

    // However far a sound is turned up, it makes the speech drop no further than one that is as
    // loud as it can be by itself.
    [Fact]
    public void TurningUpASoundTooFarDoesNotTurnDownTheSpeech() {
        double Speech(int volume) {
            File.WriteAllBytes(Path.Combine(folder, "storm.wav"), Tones.Wav(Storm, 1, level: 0.95));
            return Tones.Level(Mix($"{{storm; under; volume={volume}}}\n\nMara: Hi.", level: 0.6),
                               Mara, 0.5);
        }
        Assert.Equal(Speech(100), Speech(200), 0.02);
        Assert.InRange(Speech(200), 0.5, 0.62);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    public void IsOnlyStereoIfASoundIs(int soundChannels, int expected) {
        File.WriteAllBytes(Path.Combine(folder, "storm.wav"),
                           Tones.Wav(Storm, 1, rate: 22050, channels: soundChannels));
        Script script = Read("{storm}\n\nMara: Hi.");
        (float[] mix, int channels) = Tones.Decode(MakeMp3(script, Speech(script)));
        Assert.Equal(expected, channels);
        AssertHeard(mix, Storm, 0, 1);
        AssertHeard(mix, Mara, 1, 2);
    }

    // A sound that is made of hits is never stopped in the middle of one, and never starts another.
    // The script goes on when the next was due, unless it is told not to wait. The slaps are a
    // second apart, and this stops them just after the third.
    [Theory]
    [InlineData("{slaps; stop}", 3)]
    [InlineData("{slaps; stop; under}", 2.05)]
    [InlineData("{slaps; stop; ramp-start=1.5}", 3.55)]
    public void AStopLetsTheLastHitRingOut(string stop, double next) {
        const string start = "{slaps: [foley, t=60 5{ slap }]; under; loop}\n\n{pause 2.05}\n\n";
        (MixLayout layout, float[] stopped) = Render($"{start}{stop}\n\n{{pause 2}}");
        (_, float[] whole) = Render($"{start}{{pause 2}}");
        Assert.Equal(next, layout.Parts[2].Next, 0.01);
        double Loudest(double from, double to, Func<int, float> sample) =>
            Enumerable.Range((int)(from * 96000), (int)((to - from) * 96000))
                      .Max(i => Math.Abs(sample(i)));
        // At the start of a ramp, the volume has hardly changed.
        double alike = stop.Contains("ramp") ? 0.1 : 0.001;
        Assert.InRange(Loudest(2, 2.2, i => stopped[i] - whole[i]), 0, alike);
        Assert.InRange(Loudest(2, 2.2, i => stopped[i]), 0.2, 1);
        Assert.InRange(Loudest(2.95, 4, i => stopped[i]), 0, 0.01);
        Assert.InRange(Loudest(2.95, 4, i => whole[i]), 0.2, 1);

        (MixLayout, float[]) Render(string blocks) {
            MixLayout mix = LayOut(Read(blocks));
            var samples = new List<float>();
            var renderer = new MixRenderer(mix, 0, 2);
            for(var step = renderer.Read(); !step.IsEmpty; step = renderer.Read()) {
                samples.AddRange(step);
            }
            return (mix, samples.ToArray());
        }
    }

    // Every block is listed with when it starts, when the script goes on, and when its sound ends.
    [Fact]
    public void SaysWhereEverythingIs() {
        Script script = Read("{storm; under; loop}\n\nMara: [delay=0.5; pause=0] Hi.\n\n" +
                             "{knock; under}\n\nTom: [delay=-0.2; pause=0] Hi.\n\n" +
                             "{pause 0.25}\n\n{storm; stop}\n\n{knock}\n\n" +
                             "{storm; under; loop=3}");
        MixPart[] expected = [
            new(0, 0, 2.55), new(0, 1.5, null), new(1.5, 1.5, 2), new(1.3, 2.3, null),
            new(2.3, 2.55, null), new(2.55, 2.55, null), new(2.55, 3.05, 3.05),
            new(3.05, 3.05, 6.05),
        ];
        (MixLayout layout, _) = Mixer.Mix(script, Speech(script), folder, Mp3, new MemoryStream());
        IReadOnlyList<MixPart> parts = layout.Parts;
        Assert.Equal(expected.Length, parts.Count);
        for(int i = 0; i < expected.Length; i++) {
            Assert.Equal(expected[i].Start, parts[i].Start, 0.03);
            Assert.Equal(expected[i].Next, parts[i].Next, 0.03);
            Assert.Equal(expected[i].SoundEnd is null, parts[i].SoundEnd is null);
            Assert.Equal(expected[i].SoundEnd ?? 0, parts[i].SoundEnd ?? 0, 0.03);
        }
    }

    // Each sound is only decoded once, as a loop can only carry on one with the same audio.
    MixLayout LayOut(Script script, double level = Full) {
        IReadOnlyList<byte[]> speech = Speech(script, level);
        var sounds = new Dictionary<SoundSample, ClipAudio>();
        int dialogs = 0;
        return new MixLayout(script, block => {
            if(block is Dialog dialog) {
                return ClipAudio.LoadSpeech(speech[dialogs++], effect: dialog.Effect);
            }
            var cue = (Cue)block;
            SoundSample sample = Mixer.ReadSample(cue, folder);
            if(!sounds.ContainsKey(sample)) sounds[sample] = ClipAudio.LoadSound(sample);
            return sounds[sample];
        });
    }

    // Returns how loud "pitch" is on the left and on the right of the mix at "time".
    (double Left, double Right) Sides(Script script, int pitch, double time) {
        var renderer = new MixRenderer(LayOut(script), 0, 2);
        var sides = (Left: new List<float>(), Right: new List<float>());
        for(var step = renderer.Read(); !step.IsEmpty; step = renderer.Read()) {
            for(int i = 0; i < step.Length; i += 2) {
                sides.Left.Add(step[i]);
                sides.Right.Add(step[i + 1]);
            }
        }
        return (Tones.Level(sides.Left.ToArray(), pitch, time),
                Tones.Level(sides.Right.ToArray(), pitch, time));
    }

    // It is as strong everywhere, and the nearest pan counts. The loop goes on where it was, and
    // takes a while to get to the other side. One that only sets the volume mustn't move it.
    [Theory]
    [InlineData("Mara: Hi.", Mara, 0.5, 0.25, 0.25)]
    [InlineData("Mara: [pan=-100] Hi.", Mara, 0.5, 0.3536, 0)]
    [InlineData("Mara: [pan=50] Hi.", Mara, 0.5, 0.1353, 0.3266)]
    [InlineData("Tom: Hi.", Tom, 0.5, 0, 0.3536)]
    [InlineData("Tom: [pan=0] Hi.", Tom, 0.5, 0.25, 0.25)]
    [InlineData("{storm; loop=2; pan=-100}", Storm, 0.5, 0.3536, 0)]
    [InlineData("{storm; loop=1; pan=-100}\n\n{storm; loop=0}\n\n{storm; loop=3; pan=100; " +
                "ramp-start=2}", Storm, 0.5, 0.3536, 0)]
    [InlineData("{storm; loop=1; pan=-100}\n\n{storm; loop=0}\n\n{storm; loop=3; pan=100; " +
                "ramp-start=2}", Storm, 2, 0.25, 0.25)]
    [InlineData("{storm; loop=1; pan=-100}\n\n{storm; loop=0}\n\n{storm; loop=3; pan=100; " +
                "ramp-start=2}", Storm, 3.5, 0, 0.3536)]
    public void APanMovesTheAudio(string blocks, int pitch, double time, double left,
                                  double right) {
        Script script = Read(blocks, "", "; pan=100");
        (double onLeft, double onRight) = Sides(script, pitch, time);
        Assert.Equal(left, onLeft, 0.02);
        Assert.Equal(right, onRight, 0.02);
    }

    // The nearest effect counts, and "none" turns off that of the character. The voices are only
    // tones, each further above what comes through a door than the one before.
    [Theory]
    [InlineData("Tom: Hi.", Tom, 0.044)]
    [InlineData("Tom: [effect=none] Hi.", Tom, 0.25)]
    [InlineData("Mara: Hi.", Mara, 0.25)]
    [InlineData("Mara: [effect=Through-Door] Hi.", Mara, 0.105)]
    [InlineData("{storm; loop=1}", Storm, 0.25)]
    [InlineData("{storm; loop=1; effect=through-door}", Storm, 0.019)]
    public void AnEffectChangesTheAudio(string block, int pitch, double level) {
        Script script = Read(block, "", "; effect=through-door");
        (double left, double right) = Sides(script, pitch, 0.5);
        Assert.Equal(level, left, 0.01);
        Assert.Equal(level, right, 0.01);
    }

    // Over a telephone or a radio, only the middle of a voice is left. It has to stay as loud as it
    // was, or adding the effect would upset the volumes of the whole script.
    [Theory]
    [InlineData("phone", 500)]
    [InlineData("phone", 30000)]
    [InlineData("radio", 500)]
    [InlineData("radio", 30000)]
    public void ASmallSpeakerKeepsAVoiceAsLoud(string effect, int peak) {
        int[] pitches = [120, 1500, 9000];
        short[] samples = Enumerable.Range(0, MixLayout.Rate).Select(i => (short)(peak / 3 *
            pitches.Sum(pitch => Math.Sin(2 * Math.PI * pitch * i / MixLayout.Rate)))).ToArray();
        double Power() {
            var meter = new LoudnessMeter(1);
            meter.Add(samples);
            return meter.Measure().Power;
        }
        double Level(int pitch) => Tones.Level(
            samples.Select(sample => sample / 32768f).ToArray(), pitch, 0.5);
        double before = Power();
        VoiceEffect.Apply(effect, samples, 1, MixLayout.Rate);
        Assert.InRange(Power() / before, 0.95, 1.05);
        Assert.True(Level(1500) > 20 * Math.Max(Level(120), Level(9000)));
    }

    // A pause counts from where the speech ends. A door can leave the last of it so quiet that it
    // would count as silence, but that mustn't move what follows.
    [Theory]
    [InlineData("through-door")]
    [InlineData("thoughts")]
    [InlineData("distant")]
    public void AnEffectMovesNothing(string name) {
        double Seconds(string effect) => LayOut(
            Read($"Tom: [effect={effect}; pause=0] Hi.\n\nMara: Bye."), 0.006).Seconds;
        Assert.Equal(Seconds("none"), Seconds(name));
    }

    // The echoes of a room go on after a dialog that has no pause, and after a sound. If the sound
    // is stopped, so are they.
    [Theory]
    [InlineData("Mara: [effect=room; pause=0] Hi.", Mara, true)]
    [InlineData("{storm; effect=room}", Storm, true)]
    [InlineData("{storm; under; effect=room}\n\n{pause 0.5}\n\n{storm; stop}", Storm, false)]
    public void TheEchoesOfARoomGoOn(string block, int pitch, bool isHeard) {
        MixLayout layout = LayOut(Read(block + "\n\n{pause 1}"));
        double end = layout.Parts[0].SoundEnd ?? layout.Parts[0].Next;
        var renderer = new MixRenderer(layout, (long)Math.Round(end * MixLayout.Rate), 1);
        var samples = new List<float>();
        for(var step = renderer.Read(); !step.IsEmpty; step = renderer.Read()) {
            samples.AddRange(step);
        }
        Assert.Equal(isHeard, Tones.Level(samples.ToArray(), pitch, 0.03) > 0.001);
        Assert.Equal(0, Tones.Level(samples.ToArray(), pitch, 0.7), 0.0001);
    }

    // The door opens while the storm goes on. It has to become the storm that would have been there
    // without a door, at the same moment of it, and get there evenly. Even if another cue comes at
    // once, or sets the volume first, it starts from what was heard.
    [Theory]
    [InlineData("")]
    [InlineData("{storm; loop=0}\n\n")]
    [InlineData("{storm; under; loop}\n\n{storm; under; loop; effect=through-door}\n\n")]
    public void ALoopCarriesOnIntoAnotherEffect(string between) {
        float[] Render(string effect) {
            var renderer = new MixRenderer(LayOut(Read(
                $"{{storm; loop=1.0103; effect={effect}}}\n\n" + between +
                "{storm; loop=3; ramp-start=1}")), 0, 1);
            var samples = new List<float>();
            for(var step = renderer.Read(); !step.IsEmpty; step = renderer.Read()) {
                samples.AddRange(step);
            }
            return samples.ToArray();
        }
        float[] opened = Render("through-door"), clear = Render("none");
        Assert.Equal(clear.Length, opened.Length);
        Assert.Equal(clear[(int)(2.02 * MixLayout.Rate)..], opened[(int)(2.02 * MixLayout.Rate)..]);
        double[] levels = new[] { 0.9, 1.25, 1.5, 1.75, 2.1 }.Select(
            time => Tones.Level(opened, Storm, time)).ToArray();
        Assert.Equal(0.019, levels[0], 0.01);
        Assert.Equal(levels.Order(), levels);
        Assert.InRange(levels[2], 0.09, 0.15);
        Assert.Equal(0.25, levels[^1], 0.01);
    }

    // Playing starts anywhere, and has to sound the same as the whole mix does there. The loud part
    // makes the limiter work, and takes it half a second to get over.
    [Theory]
    [InlineData(1, "", "")]
    [InlineData(2, "", "")]
    [InlineData(2, "; pan=-60", "; pan=40")]
    [InlineData(2, "; effect=through-door", "; pan=40; effect=none")]
    [InlineData(2, "; effect=thoughts", "; pan=40; effect=loudspeaker")]
    public void RendersTheSameFromAnywhere(int channels, string pan, string next) {
        Script script = Read(
            $"{{storm; under; loop=0.8; volume=200; ramp-start=0.5{pan}}}\n\n{{pause 0.6}}\n\n" +
            $"{{storm; under; loop=1.3; volume=200; ramp-start=0.5{next}}}\n\n" +
            $"Mara: [pause=0.1; volume=200{pan}] Hi.\n\n" +
            $"Tom: [delay=-0.3; volume=200{next}] Hi.\n\n{{storm; under}}\n\n{{pause 1}}");
        MixLayout layout = LayOut(script, 0.9);
        float[] Render(long position) {
            var renderer = new MixRenderer(layout, position, channels);
            var samples = new List<float>();
            for(var step = renderer.Read(); !step.IsEmpty; step = renderer.Read()) {
                samples.AddRange(step);
            }
            return samples.ToArray();
        }
        float[] whole = Render(0);
        Assert.InRange(whole.Max(Math.Abs), 0.8f, 0.95001f);
        foreach(int position in new[] { 1, 480, 12345, 48000, 62401, 65000, 70000, 100000 }) {
            Assert.Equal(whole[(position * channels)..], Render(position));
        }
        Assert.Empty(Render(whole.Length / channels));
    }

    // A sound that is still to be found takes no time, but its loops do. The trims, which would
    // leave nothing, don't matter.
    [Theory]
    [InlineData("{later}", 1.4)]
    [InlineData("{later; ramp-start=1}", 1.4)]
    [InlineData("{later; loop=2}", 3.4)]
    [InlineData("{later; under; loop=1; ramp-end=1}", 1.4)]
    [InlineData("{later; under; loop=2}\n\n{later; wait}", 3.4)]
    [InlineData("{later; under; loop}\n\n{pause 1}\n\n{later; stop}", 2.4)]
    [InlineData("{later; loop=1}\n\n{later; loop=1; volume=50}", 3.4)]
    public void ASoundWithoutAFileIsSilentButKeepsItsTime(string cues, double start) {
        CheckResult check = ScriptParser.Parse(Encoding.UTF8.GetBytes(
            "Title\nVoices\nMara: Nadia\nTom: Amina\n" +
            "Sounds\nlater: [TBD]; trim-start=1; tempo=2\n" +
            $"Script\nMara: Hi.\n\n{cues}\n\nTom: Hi."), folder);
        Assert.Empty(check.Problems);
        float[] mix = Tones.Decode(MakeMp3(check.Script, Speech(check.Script))).Samples;
        AssertHeard(mix, Mara, 0, 1);
        AssertHeard(mix, Tom, start, start + 1);
        AssertLength(start + 1.4, mix);
    }

    // They are between loops that join, and between a dialog and the one that interrupts it.
    [Fact]
    public void HeadingsChangeNothingThatIsHeard() {
        string[] blocks = [
            "{storm; under; loop; ramp-end=0.5}", "Mara: [pause=0] Hi.", "Tom: [delay=-0.4] No!",
            "{storm; under; loop; volume=50; ramp-start=0.5}", "{knock}", "{pause 0.3}",
            "Mara: Bye.", "{storm; stop}",
        ];
        Script plain = Read(string.Join("\n\n", blocks));
        Script divided = Read("## One\n\n" + string.Join("\n\n### Mara: [a] {b}\n\n", blocks) +
                              "\n\n## End");
        Assert.Equal(plain.Dialogs.Select(d => (d.RequestText, d.Character.Voice, d.Speed)),
                     divided.Dialogs.Select(d => (d.RequestText, d.Character.Voice, d.Speed)));
        byte[] Make(Script script) {
            using var output = new MemoryStream();
            Mixer.Mix(script, Speech(script), folder, new ExportOptions(AudioFormat.Wav), output);
            return output.ToArray();
        }
        Assert.Equal(Make(plain), Make(divided));
    }
}
