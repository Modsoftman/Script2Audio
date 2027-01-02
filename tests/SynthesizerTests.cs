// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for sounds that are made from a recipe instead of a file.

using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using NAudio.Wave;
using Xunit;

public class SynthesizerTests {
    const int Rate = 48000;

    // Returns the samples of the left side of the recipe, as the mix gets them.
    static float[] Load(string recipe, bool loop = false) {
        byte[] wav = SoundSampler.Load(new SoundSample(recipe, 100, loop, null));
        using var reader = new WaveFileReader(new MemoryStream(wav));
        Assert.Equal((Rate, 2), (reader.WaveFormat.SampleRate, reader.WaveFormat.Channels));
        var bytes = new byte[reader.Length];
        reader.ReadExactly(bytes);
        short[] samples = MemoryMarshal.Cast<byte, short>(bytes).ToArray();
        return samples.Where((_, i) => i % 2 == 0).Select(s => s / 32768f).ToArray();
    }

    static CheckResult Parse(string sound, string folder = null) {
        return ScriptParser.Parse(Encoding.UTF8.GetBytes(
            $"T\n\nVoices\n\nA: Amina\n\nSounds\n\ns: {sound}\n\n" +
            "Script\n\nA: Hi.\n\n{s}\n"), folder);
    }

    [Theory]
    [InlineData("[kazoo, C4]", "'kazoo' can't")]
    [InlineData("[harp, C4 H4]", "'H4' isn't")]
    [InlineData("[wind", "isn't closed")]
    [InlineData("[harp, C4; volume=50]", "go after the ]")]
    public void BothReadersReportAMistakeInARecipe(string recipe, string message) {
        Problem problem = Assert.Single(Parse(recipe).Problems);
        Assert.Contains(message, problem.Message);
        Assert.Equal(9, problem.Line);

        var document = new ScriptDocument();
        document.Sounds.Add(new SoundEntry { Text = "s: " + recipe });
        Assert.Contains(ScriptDocumentChecker.Check(document, null),
                        p => p.Message.Contains(message, StringComparison.OrdinalIgnoreCase));
        Assert.Null(SoundSampler.TryRead(document.Sounds[0], null, out string problemToPlay));
        Assert.Contains(message, problemToPlay);
    }

    [Fact]
    public void ASoundCanGoOverSeveralLinesAndKeepsThem() {
        const string text =
            "T\n\nSounds\n\nlow: [pad, t=60\n    { C3:1\n  // Above it\n    | C4 E4 }\n]; " +
            "volume=50\nstorm: storm.wav\n// Later\nhail: [\n  tbd ]\n\nScript\n\n{low}\n\n" +
            "{storm}\n\n{hail}\n";
        Script script = ScriptParser.Parse(Encoding.UTF8.GetBytes(text), null).Script;
        Assert.Equal([("low", 5, 50), ("storm", 10, 100), ("hail", 12, 100)],
                     script.Sounds.Select(sound => (sound.Name, sound.Line, sound.Volume)));
        Assert.Equal(4, SynthRecipe.Parse(script.Sounds[0].Path).Seconds);
        Assert.True(SoundSampler.IsTbd(script.Sounds[2].Path));

        ScriptDocument document = ScriptDocumentFile.Read(Encoding.UTF8.GetBytes(text));
        Assert.Equal(text, Encoding.UTF8.GetString(ScriptDocumentFile.Write(document)));
        Assert.Equal(["low", "storm", "hail"], document.Sounds.Select(sound => sound.Name));
        Assert.False(ScriptDocument.CanSplit(document.Sounds[0]));
        // Changing a setting leaves the rest as it was.
        document.Sounds[0].Volume = "70";
        Assert.Equal(text.Replace("=50", "=70"),
                     Encoding.UTF8.GetString(ScriptDocumentFile.Write(document)));
    }

    // Whatever comes after a bracket that isn't closed still has to be read.
    [Theory]
    [InlineData("low: [pad,\n  C3:2\nhigh: a.mp3; volume=5")]
    [InlineData("low: [pad,\n  C3\n\nhigh: [wind]")]
    public void ABracketThatIsNotClosedEndsWithItsSound(string sounds) {
        byte[] file = Encoding.UTF8.GetBytes(
            $"T\n\nSounds\n\n{sounds}\nScript\n\n{{low}}\n\n{{high}}\n");
        Problem problem = Assert.Single(ScriptParser.Parse(file, null).Problems);
        Assert.Contains("isn't closed", problem.Message);
        Assert.Equal(5, problem.Line);
        ScriptDocument document = ScriptDocumentFile.Read(file);
        Assert.Equal((2, 2), (document.Sounds.Count, document.Entries.Count));
    }

    [Theory]
    [InlineData("[old] pad.wav")]
    [InlineData("[old/storm.MP3")]
    public void WhatIsNotAllInBracketsIsAFile(string path) {
        Assert.True(SoundSampler.IsFile(path));
        Assert.Contains("There is no file", Assert.Single(
            Parse(path, Path.GetTempPath()).Problems).Message);
    }

    [Theory]
    [InlineData("[harp, t=100 C3:2 (E3 G3) R:8]", 2.1)]
    [InlineData("[morse, E T]", 1.44)]
    [InlineData("[drums, t=100 { kick:2 R | i=strings (E3 G3):8 R:2 }]", 1.8)]
    public void ALoopIsAsLongAsItsNotesAndHasTheEndOverItsStart(string recipe, double seconds) {
        float[] once = Load(recipe), loop = Load(recipe, loop: true);
        Assert.Equal(seconds, (double)loop.Length / Rate, 4);
        var expected = new float[loop.Length];
        for(int i = 0; i < once.Length; i++) expected[i % loop.Length] += once[i];
        // Playing it once leaves out what is too quiet to hear.
        Assert.InRange(expected.Zip(loop, (a, b) => Math.Abs(a - b)).Max(), 0, 0.01);
    }

    // People's scripts have only the recipes, so what they sound like must never change. If this
    // fails, it is the synthesizer that has to be put right, and not these numbers, unless the
    // sound hasn't been in a release yet. They are how long each lasts, how loud it is, and how
    // loud its high tones are.
    [Theory]
    [InlineData("harp, C4 (E4 G4)", 4.69, -20.5, -36.9)]
    [InlineData("bell, v=30 v~ p=80 p~ t=90 t~ C5/G5~ G5 E5:2 v=100 p=-80 t=60",
                6.51, -24.2, -43.7)]
    [InlineData("piano, C4 (E6 G6)", 4.69, -26.2, -43.6)]
    [InlineData("piano, v=35 C4 (E4 G4) v=100 R:8", 2.77, -32.9, -54.8)]
    [InlineData("music box, C5 (E5 G5)", 2.99, -17.7, -39.3)]
    [InlineData("bell, C4 (E4 G4)", 7.14, -22.6, -47.7)]
    [InlineData("chime, E5 C5", 3.03, -17.7, -39.3)]
    [InlineData("pad, C4 (E4 G4)", 3.40, -19.8, -44.0)]
    [InlineData("guitar, C4 (E4 G4)", 2.70, -21.3, -43.2)]
    [InlineData("marimba, C4 (E4 G4)", 1.97, -17.8, -45.4)]
    [InlineData("flute, C5 (E5 G5)", 3.03, -16.5, -37.2)]
    [InlineData("organ, C4 (E4 G4)", 6.80, -23.2, -41.4)]
    [InlineData("choir, C4 (E4 G4)", 4.53, -24.2, -42.6)]
    [InlineData("choir ooh, C4 (E4 G4)", 4.89, -20.5, -47.8)]
    [InlineData("strings, C4 (E4 G4)", 3.60, -19.5, -39.5)]
    [InlineData("violin, G3~ D4 v=90 B4 E5/B5:2 E6", 4.42, -19.4, -31.3)]
    [InlineData("viola, G3~ D4~ B4 v=90 C4 G4/D5:2 A5", 4.98, -18.3, -33.1)]
    [InlineData("cello, C3~ D3 v=90 C4 D4/A4:2 C5", 4.99, -18.6, -31.2)]
    [InlineData("double bass, E1~ B1~ G2 v=90 D2 A2/D3:2 G3", 5.09, -14.0, -41.1)]
    [InlineData("timpani, v=20 v~ 8{ D2:32 } v=100 D2 C4/A3", 6.76, -21.0, -49.1)]
    [InlineData("trumpet, v=30 C4~ E4 v=20 v~ G4:2 v=100 (C5 E5)", 3.46, -23.7, -36.2)]
    [InlineData("horn, C4 (E4 G4)", 2.03, -15.0, -37.6)]
    [InlineData("trombone, C4 (E4 G4)", 2.03, -15.9, -33.8)]
    [InlineData("tuba, C4 (E4 G4)", 2.03, -14.8, -38.2)]
    [InlineData("clarinet, C4 (E4 G4)", 2.03, -15.8, -34.0)]
    [InlineData("oboe, C4 (E4 G4)", 1.98, -18.3, -31.6)]
    [InlineData("bassoon, C4 (E4 G4)", 2.03, -15.6, -33.9)]
    [InlineData("drums, d=8 kick hat snare open clap high mid low ride crash", 4.23, -19.0, -23.1)]
    [InlineData("guitar, d=8 { (C3 G3 E4):2 | i=drums v=60 kick hat snare hat }",
                1.92, -20.9, -38.2)]
    [InlineData("harp, C3 i=piano v=30 C4 v=60 (E4 G4) v=80 D5 v=100 F6 d=16 A0 C5 E5 C5",
                7.03, -22.6, -39.6)]
    [InlineData("foley, t=120 f=0 f~ 7{ woodstep } f=100 woodstep", 4.09, -24.75, -50.0)]
    [InlineData("foley, t=120 f=0 f~ 7{ stonestep } f=100 stonestep", 4.07, -24.87, -47.33)]
    [InlineData("foley, t=120 d=0.5 f=0 f~ 4{ slap } f=70 slap", 1.48, -27.52, -28.73)]
    [InlineData("foley, f=0 f~ 7{ dooropen:1.5 } f=100 dooropen", 11.50, -34.3, -50.3)]
    [InlineData("foley, f=0 f~ 7{ doorshut:1.5 } f=100 doorshut", 11.60, -30.3, -41.7)]
    [InlineData("foley, t=120 f=0 f~ 7{ knock } f=100 knock", 4.04, -30.3, -39.8)]
    [InlineData("foley, f=0 f~ 7{ eww } f=100 eww", 8.32, -26.2, -40.8)]
    [InlineData("foley, f=0 f~ s=-6 s~ 7{ yuck } f=100 s=9 yuck", 8.00, -29.9, -45.0)]
    [InlineData("foley, f=30..90 4?{ stonestep:0.5 T:0.125..0.5 }", 3.54, -28.04, -47.94)]
    [InlineData("foley, f=30?10?50 4?{ stonestep:0.5 T:0.125..0.25..1?0.125?-50 }",
                2.79, -29.42, -53.17)]
    [InlineData("weather, t=60 f=5 f~ rain:4 f=95", 4.40, -30.8, -43.4)]
    [InlineData("weather, t=60 f=5 f~ wind:4 f=95", 4.40, -30.2, -35.0)]
    [InlineData("weather, t=60 f=0..100 6?{ thunder T:1..2 }", 23.56, -25.7, -45.9)]
    [InlineData("monitor", 3.62, -16.4, -34.2)]
    [InlineData("ringing", 2.00, -9.2, -33.6)]
    [InlineData("phone", 5.16, -18.9, -28.6)]
    [InlineData("morse, SOS", 2.85, -10.5, -31.9)]
    [InlineData("wind", 24.00, -23.1, -35.6)]
    [InlineData("surf", 27.00, -23.1, -22.6)]
    [InlineData("static", 12.00, -29.4, -37.2)]
    [InlineData("drone", 20.00, -22.4, -55.9)]
    [InlineData("heartbeat", 5.53, -20.3, -59.6)]
    public void SoundsTheSameInEveryVersion(string recipe, double seconds, double level,
                                            double high) {
        float[] samples = Load($"[{recipe}]");
        double ToDecibels(double power) => 10 * Math.Log10(power);
        Assert.Equal(seconds, (double)samples.Length / Rate, 0.01);
        Assert.Equal(level, ToDecibels(samples.Average(s => (double)s * s)), 0.15);
        double changes = samples.Skip(1).Zip(samples, (b, a) => Math.Pow(b - a, 2)).Average();
        Assert.Equal(high, ToDecibels(changes), 0.15);
    }

    // Scripts rely on a seed giving the same sound each time, and Regenerate on another one giving
    // another sound, with the rest of the recipe as it was.
    [Theory]
    [InlineData("[foley,\n  f=20..90 3?{ slap T:0..2 }]", "")]
    [InlineData("[wind]", ",")]
    public void OnlyAnotherSeedMakesAnotherSound(string recipe, string comma) {
        string first = SynthRecipe.Reseed(recipe), second = SynthRecipe.Reseed(first);
        Assert.Equal(recipe, Regex.Replace(first, comma + " seed=[0-9]+", ""));
        float[] samples = Load(first);
        Assert.Equal(samples, Load(first));
        Assert.NotEqual(samples, Load(recipe));
        Assert.NotEqual(samples, Load(second));
    }

    // Whether an instrument is the default or comes after "music," must not change anything, not
    // even the rests that are left to chance.
    [Theory]
    [InlineData("music, i=harp C4 T:0..2 i=piano v=60 (E4 G4) T:0..2 C5",
                "harp, C4 T:0..2 i=piano v=60 (E4 G4) T:0..2 C5")]
    [InlineData("music, seed=5 { i=harp C4 T:0..2 E4 | i=drums kick T:0..2 hat }",
                "harp, seed=5 { C4 T:0..2 E4 | i=drums kick T:0..2 hat }")]
    public void MusicSoundsLikeItsFirstInstrument(string music, string expected) {
        Assert.Equal(Load($"[{expected}]"), Load($"[{music}]"));
    }

    // Without a ?, what was picked is repeated exactly, and scripts rely on both.
    [Fact]
    public void OnlyARepeatWithAQuestionMarkPicksAnewEachTime() {
        // How many forces there are, and how many lengths of time from one slap to the next.
        (int, int) Count(string text) {
            SynthTune tune = SynthRecipe.Parse($"[foley, f=0..100 {text}]").Tune;
            double slap = tune.Notes[0].Pitches[0].Frequency;
            double[] slaps = tune.Notes.Where(note => note.Pitches[0].Frequency == slap)
                                       .Select(note => note.Start).ToArray();
            return (tune.Notes.Select(note => tune.Forces[note.Force].Last(
                        span => span.Start <= note.Start + 1e-9).To).Distinct().Count(),
                    slaps.Skip(1).Zip(slaps, (next, last) => Math.Round(next - last, 6))
                         .Distinct().Count());
        }
        Assert.Equal((2, 1), Count("4{ slap woodstep T:1..4 }"));
        Assert.Equal((8, 3), Count("4?{ slap woodstep T:1..4 }"));
        Assert.Equal((4, 2), Count("2?{ 2{ slap woodstep T:1..4 } }"));
        Assert.Equal((4, 2), Count("2{ 2?{ slap woodstep T:1..4 } }"));
    }

    // A drum take is reused three hits later. Choking one must leave the others alone.
    [Fact]
    public void AChokedCymbalLeavesTheBeatAndTheNextCrashAlone() {
        float[] normal = Load("[drums, t=120 4{ crash }]");
        float[] shortHit = Load("[drums, t=120 crash!! 3{ crash }]");
        Assert.Equal(shortHit, Load("[drums, t=120 !! crash !0 3{ crash }]"));
        Assert.True(Energy(shortHit, 0.2) < Energy(normal, 0.2) / 4);
        Assert.True(Energy(shortHit, 1.7) > Energy(normal, 1.7) / 2);

        static double Energy(float[] audio, double start) =>
            audio.Skip((int)(start * Rate)).Take(Rate / 10).Sum(x => x * x);
    }

    // They are made several at a time, which mustn't change what comes of it.
    [Fact]
    public void ManyNotesAtOnceAreTheSameEachTime() {
        const string recipe = "[strings, t=200 6{ (C3 E3 G3) (D3 F3 A3) }]";
        float[] first = Load(recipe);
        Assert.Equal(first, Load(recipe));
    }
}
