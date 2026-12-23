// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for sounds that are made from a recipe instead of a file.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using NAudio.Wave;
using Xunit;

public class SynthesizerTests {
    const int Rate = 48000;

    // Returns the samples of the left side of "recipe", or of the right, as the mix gets them.
    // The last sound that was made, as the other side of it is often wanted next.
    static (SoundSample Sample, byte[] Wav) last;

    static float[] Load(string recipe, bool loop = false, double tempo = 1,
                        bool isRight = false) {
        var sample = new SoundSample(recipe, 100, loop, null) { Tempo = tempo };
        if(last.Sample != sample) last = (sample, SoundSampler.Load(sample));
        byte[] wav = last.Wav;
        using var reader = new WaveFileReader(new MemoryStream(wav));
        Assert.Equal((Rate, 2), (reader.WaveFormat.SampleRate, reader.WaveFormat.Channels));
        var bytes = new byte[reader.Length];
        reader.ReadExactly(bytes);
        short[] samples = MemoryMarshal.Cast<byte, short>(bytes).ToArray();
        return samples.Where((_, i) => i % 2 == (isRight ? 1 : 0))
                      .Select(s => s / 32768f).ToArray();
    }

    static CheckResult Parse(string sound, string folder = null) {
        return ScriptParser.Parse(Encoding.UTF8.GetBytes(
            $"T\n\nVoices\n\nA: Amina\n\nSounds\n\ns: {sound}\n\n" +
            "Script\n\nA: Hi.\n\n{s}\n"), folder);
    }

    [Theory]
    [InlineData("[wind]")]
    [InlineData("[ Music  Box ,t=90 C4 Bb3:8 R (F#4 A4):2.~ t=60 (Gb4 A4) ]")]
    [InlineData("[harp, C2 C7]")]
    [InlineData("[morse, Yes, no?]")]
    [InlineData("[drums, d=8 2{ (kick hat) hat:16. { snare | v=50 R open } }]")]
    public void ReadsARecipe(string recipe) {
        CheckResult result = Parse(recipe + "; volume=50");
        Assert.Empty(result.Problems);
        Assert.Equal((recipe, 50), (result.Script.Sounds[0].Path, result.Script.Sounds[0].Volume));
    }

    [Theory]
    [InlineData("[]", "Say what")]
    [InlineData("[trumpet, C4]", "'trumpet' can't")]
    [InlineData("[wind, C4]", "Nothing can come after")]
    [InlineData("[harp, C4 H4]", "'H4' isn't")]
    [InlineData("[harp, C4 kick]", "'kick' isn't")]
    [InlineData("[drums, kick C4]", "'C4' isn't a drum")]
    [InlineData("[drums, kick~ kick]", "'kick~' can't be tied")]
    [InlineData("[drums, high/low:2]", "'high/low:2' can't be tied or glide")]
    [InlineData("[harp, t=1 C4:2.]", "180 seconds")]
    [InlineData("[morse, S%S]", "'%'")]
    [InlineData("[synth wind]", "'synth wind' can't")]
    [InlineData("[wind", "isn't closed")]
    [InlineData("[harp, C4; volume=50", "isn't closed")]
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

    const string Laid = "T\n\nSounds\n\nlow: [pad, t=60 // no\n    { C3:1\n  // Above it\n" +
                        "    | C4 E4 }\n]; volume=50\nstorm: storm.wav\n// Later\n" +
                        "hail: [\n  tbd ]\n\nScript\n\n{low}\n\n{storm}\n\n{hail}\n";

    [Fact]
    public void ASoundCanGoOverSeveralLinesAndKeepsThem() {
        string text = Laid.Replace(" // no", "");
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
    [InlineData("low: [pad,\n  C3\nhigh: [wind]", 2)]
    [InlineData("low: [pad,\n  C3:2\nhigh: a.mp3; volume=5", 2)]
    [InlineData("low: [pad,\n  C3\n\nhigh: [wind]", 2)]
    [InlineData("high: [wind]\nlow: [pad, C3", 2)]
    public void ABracketThatIsNotClosedEndsWithItsSound(string sounds, int count) {
        byte[] file = Encoding.UTF8.GetBytes(
            $"T\n\nSounds\n\n{sounds}\nScript\n\n{{low}}\n\n{{high}}\n");
        Problem problem = Assert.Single(ScriptParser.Parse(file, null).Problems);
        Assert.Contains("isn't closed", problem.Message);
        Assert.Equal(sounds.StartsWith("low") ? 5 : 6, problem.Line);
        ScriptDocument document = ScriptDocumentFile.Read(file);
        Assert.Equal((count, 2), (document.Sounds.Count, document.Entries.Count));
    }

    // Enter starts a new sound only where one can't go on.
    [Theory]
    [InlineData("s: [pad,\n", 1)]
    [InlineData("s: [pad,\n  C4\n", 1)]
    [InlineData("s: [pad,\n  C4\n\n", 2)]
    [InlineData("s: [pad, C4\n E4]", 1)]
    [InlineData("s: [pad, C4]\n", 2)]
    [InlineData("s: a.mp3\nt: [pad,\nC4]; volume=5\nu: [wind]", 3)]
    public void ANewLineOnlyEndsASoundOutsideItsBrackets(string text, int count) {
        var document = new ScriptDocument();
        document.Sounds.Add(new SoundEntry { Text = text });
        document.Split(document.Sounds[0]);
        Assert.Equal(count, document.Sounds.Count);
        Assert.Equal(text.Trim(), string.Join('\n', document.Sounds.Select(s => s.Text)).Trim());
    }

    [Theory]
    [InlineData("[old] pad.wav")]
    [InlineData("[old/storm.MP3")]
    [InlineData("harp")]
    [InlineData("tbd")]
    [InlineData("[wind] 2")]
    public void WhatIsNotAllInBracketsIsAFile(string path) {
        Assert.True(SoundSampler.IsFile(path));
        Assert.Contains("There is no file", Assert.Single(
            Parse(path, Path.GetTempPath()).Problems).Message);
    }

    [Fact]
    public void TrimsHaveToLeaveSomethingOfARecipe() {
        string folder = Path.GetTempPath();
        Assert.Empty(Parse("[ringing]; trim-end=1", folder).Problems);
        Assert.Contains("Nothing is left",
                        Assert.Single(Parse("[ringing]; trim-end=3", folder).Problems).Message);
    }

    // Each instrument has to be in tune over its whole range, at the first note and at the last.
    [Theory]
    [InlineData("harp")]
    [InlineData("music box")]
    [InlineData("bell")]
    [InlineData("chime")]
    [InlineData("pad")]
    [InlineData("guitar")]
    [InlineData("marimba")]
    [InlineData("flute")]
    [InlineData("organ")]
    [InlineData("choir")]
    [InlineData("choir ooh")]
    [InlineData("strings")]
    [InlineData("timpani")]
    public void InstrumentsAreInTune(string name) {
        foreach((string note, double pitch) in new[] {
            ("C2", 65.406), ("A3", 220), ("F#5", 739.989), ("C7", 2093.005),
        }) {
            // Those that play together are each a little off, and drift, so it is the middle of
            // them over some seconds that counts, on both sides.
            double best;
            if(IsGroup(name)) {
                string recipe = $"[{name}, t=30 {note}:1]";
                float[][] sides = [Load(recipe), Load(recipe, isRight: true)];
                var levels = Enumerable.Range(-12, 25).Select(i => 5 * i).ToDictionary(
                    cents => cents, cents => sides.Sum(side => Enumerable.Range(1, 6).Sum(
                        second => LevelAt(side[(second * Rate)..((second + 1) * Rate)],
                                          pitch * Math.Pow(2, cents / 1200.0)))));
                best = levels.Sum(level => level.Key * level.Value) / levels.Values.Sum();
            } else {
                float[] samples = Load($"[{name}, t=60 {note}:2]")[4800..52800];
                best = Enumerable.Range(-30, 61)
                    .MaxBy(cents => LevelAt(samples, pitch * Math.Pow(2, cents / 1200.0)));
            }
            // The echoes get in the way of measuring a low note, and the skin of a kettledrum is
            // tighter just after it is hit.
            int most = pitch < 100 || name == "timpani" || IsGroup(name) ? 6 : 3;
            Assert.True(Math.Abs(best) <= most, $"{note} is {best} cents off");
        }
    }

    // Whether it is several at once that aren't quite in tune with each other.
    static bool IsGroup(string name) => name is "pad" or "choir" or "choir ooh" or "strings";

    // All but the drums, which have no notes.
    static IEnumerable<string> Pitched =>
        SynthRecipe.Instruments.Where(name => name != SynthRecipe.DrumsName);

    // Returns how much of "samples" is a tone of "pitch" Hz.
    static double LevelAt(float[] samples, double pitch) {
        double turn = 2 * Math.PI * pitch / Rate, sine = 0, cosine = 0;
        for(int i = 0; i < samples.Length; i++) {
            double sample = samples[i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / samples.Length));
            sine += sample * Math.Sin(turn * i);
            cosine += sample * Math.Cos(turn * i);
        }
        return sine * sine + cosine * cosine;
    }

    [Theory]
    [InlineData("[harp, t=100 C3:2 (E3 G3) R:8]", 2.1)]
    [InlineData("[pad, v=20 v~ C4:2 v=90 E4]", 1.5)]
    [InlineData("[choir, t=100 C3:2 (E3 G3) R:8]", 2.1)]
    [InlineData("[drums, kick (snare crash)]", 1)]
    [InlineData("[morse, E T]", 1.44)]
    public void ALoopIsAsLongAsItsNotesAndHasTheEndOverItsStart(string recipe, double seconds) {
        float[] once = Load(recipe), loop = Load(recipe, loop: true);
        Assert.Equal(seconds, (double)loop.Length / Rate, 4);
        var expected = new float[loop.Length];
        for(int i = 0; i < once.Length; i++) expected[i % loop.Length] += once[i];
        // Playing it once leaves out what is too quiet to hear.
        Assert.InRange(expected.Zip(loop, (a, b) => Math.Abs(a - b)).Max(), 0, 0.01);
    }

    [Theory]
    [InlineData("wind")]
    [InlineData("drone")]
    [InlineData("pad, d=1 (C3 G3) (D3 A3)")]
    public void NothingJumpsWhereALoopRepeats(string name) {
        float[] loop = Load($"[{name}]", loop: true);
        float largest = loop.Skip(1).Zip(loop, (b, a) => Math.Abs(b - a)).Max();
        Assert.InRange(Math.Abs(loop[0] - loop[^1]), 0, largest);
        double Level(float[] part) => 10 * Math.Log10(part.Average(s => s * s) + 1e-9);
        // Only the noises stay as loud from one moment to the next.
        if(name.Contains(',')) return;
        Assert.InRange(Level(loop[..9600]) - Level(loop[^9600..]), -5, 5);
    }

    // People's scripts have only the recipes, so what they sound like must never change. If this
    // fails, it is the synthesizer that has to be put right, and not these numbers, unless the
    // sound hasn't been in a release yet. They are how long each lasts, how loud it is, and how
    // loud its high tones are.
    [Theory]
    [InlineData("harp, C4 (E4 G4)", 4.69, -20.5, -36.9)]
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
    [InlineData("timpani, C3 G2", 3.98, -15.3, -47.4)]
    [InlineData("drums, d=8 kick hat snare open clap high mid low ride crash", 4.02, -24.1, -28.8)]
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

    // How loud the "count" parts of "samples" are, one after the other, in decibels.
    static double[] LevelsOf(float[] samples, double seconds, int count) {
        return Enumerable.Range(0, count).Select(i => 10 * Math.Log10(samples
            .Skip((int)(i * seconds * Rate)).Take((int)(seconds * Rate))
            .Average(s => (double)s * s) + 1e-12)).ToArray();
    }

    // The volume has to change while one note is held, and not only from note to note.
    [Fact]
    public void ARampGoesOnThroughOneNoteAndEndsWhereItSays() {
        float[] steady = Load("[pad, t=60 C4:1~ C4:1]");
        float[] ramp = Load("[pad, t=60 v=0 v~ C4:1~ v=100 v~ C4:1 v=0]");
        // They differ only in the volume, and in how loud the loudest place may be, so each sample
        // shows what that is.
        double fit = ramp[(4 * Rate - 50)..(4 * Rate + 50)].Max(Math.Abs) /
                     steady[(4 * Rate - 50)..(4 * Rate + 50)].Max(Math.Abs);
        Assert.InRange(fit, 1, 2);
        double worst = Enumerable.Range(0, 8 * Rate).Max(i => {
            double time = (double)i / Rate, volume = 100 * Math.Min(time, 8 - time) / 4;
            return Math.Abs(ramp.ElementAtOrDefault(i) -
                            steady[i] * fit * Loudness.ToGain(volume));
        });
        Assert.InRange(worst, 0, 0.005);
        Assert.True(steady[(4 * Rate)..(5 * Rate)].Max() > 0.1);
        // It is silent after that, so the pad doesn't fade away as it does without a ramp.
        Assert.Equal(8, (double)ramp.Length / Rate, 0.02);
        Assert.True((double)steady.Length / Rate > 9);
    }

    [Fact]
    public void ATiedNoteIsOneNote() {
        foreach(string name in Pitched) {
            Assert.Equal(Load($"[{name}, C4:2]"), Load($"[{name}, C4~ v=100 C4:8~ B#3:8]"));
        }
    }

    // A tie to a different note changes the pitch, and strikes nothing.
    [Fact]
    public void ATieToAnotherNoteChangesOnlyThePitch() {
        // The marimba has died away by then.
        foreach(string name in Pitched.Where(name => name != "marimba")) {
            // Real players vary their pitch, and the last note echoes in their room for longer.
            bool isVaried = IsGroup(name) && name != "pad";
            int least = isVaried ? 5 : 20;
            float[] tied = Load($"[{name}, t=60 C5~ E5:2]");
            float[] before = tied[24000..46000];
            float[] after = isVaried ? tied[108000..130000] : tied[50000..72000];
            Assert.True(Tone(before, 523.251) > least * Tone(before, 659.255), name);
            Assert.True(Tone(after, 659.255) > least * Tone(after, 523.251), name);
            // It never gets louder than it was, as it would if it were struck, nor stops. A group
            // comes and goes a little all the time, also without a tie.
            double[] levels = LevelsOf(tied[43200..52800], 0.02, 10);
            Assert.True(IsGroup(name) || levels[5..].Max() < levels[..5].Max() + 1, name);
            Assert.True(levels.Min() > levels.Max() - (IsGroup(name) ? 20 : 10), name);

            double Tone(float[] part, double pitch) => !isVaried
                ? LevelAt(part, pitch)
                : new[] { -40, -30, -20, -10, 0, 10, 20, 30, 40 }.Sum(
                      cents => LevelAt(part, pitch * Math.Pow(2, cents / 1200.0)));
        }
    }

    [Fact]
    public void AVolumeThatJumpsDoesNotClick() {
        float[] samples = Load("[pad, C3:1 v=10 R:1]");
        float usual = samples[..90000].Skip(1).Zip(samples, (b, a) => Math.Abs(b - a)).Max();
        float[] jump = samples[95000..97000];
        Assert.InRange(jump.Skip(1).Zip(jump, (b, a) => Math.Abs(b - a)).Max(), 0, 1.5f * usual);
    }

    [Theory]
    [InlineData("[harp, v=0 C4:1]", 2)]
    [InlineData("[music box, C6 R:1 R:1 R:1]", 6.5)]
    public void RestsAndSilenceTakeTheirTime(string recipe, double seconds) {
        Assert.Equal(seconds, (double)Load(recipe).Length / Rate, 4);
        Assert.Equal(seconds, (double)Load(recipe, loop: true).Length / Rate, 4);
    }

    // Each part has only its own volume, and together they are the sum of both.
    [Fact]
    public void PartsAreMixedWithTheirOwnVolumes() {
        float[] both = Load("[bell, { v=0 C5:1 | v=0 v~ E5:1 v=100 }]");
        float[] same = Load("[bell, v=0 v~ { C5:1 | E5:1 } v=100]");
        float[] first = Load("[bell, { v=0 v~ C5:1 v=100 | v=0 E5:1 }]");
        Assert.True(LevelAt(both[48000..96000], 659.255) >
                    1000 * LevelAt(both[48000..96000], 523.251));

        // Each is made as loud as it can be, so they only add up once that is undone.
        double Fit(float[] part, double pitch) {
            return LevelAt(same[48000..96000], pitch) / LevelAt(part[48000..96000], pitch);
        }
        (double toBoth, double toFirst) = (Fit(both, 659.255), Fit(first, 523.251));
        Assert.InRange(Enumerable.Range(0, 96000).Max(
            i => Math.Abs(both[i] * toBoth + first[i] * toFirst - same[i])), 0, 0.005);
    }

    // The slow notes at the start pile up, but are turned down, so they must not keep the end from
    // being as loud as it can be.
    [Theory]
    [InlineData("pad")]
    [InlineData("harp")]
    public void ACrescendoGetsAsLoudAsItCan(string name) {
        const string notes = "C3 D3 E3 F3 G3 A3 B3 C4 D4 E4 F4 G4 A4 B4 C5:1";
        float[] samples = Load($"[{name}, t=60 v=20 t~ v~ {notes} t=200 v=100]");
        float[] steady = Load($"[{name}, t=60 t~ {notes} t=200]");
        double Level(float[] all, int start) {
            return Math.Sqrt(all.Skip(start).Take(Rate).Average(sample => sample * sample));
        }
        Assert.InRange(Level(samples, 7 * Rate) / Level(steady, 7 * Rate), 0.8, 1.6);
        Assert.InRange(Level(samples, Rate) / Level(steady, Rate), 0.05, 0.4);
    }

    // Short notes on the pad have to get as loud as long ones.
    [Fact]
    public void ThePadIsAsLoudForShortNotes() {
        const string recipe = "[pad, t=200 C4 R:1 E4 R:1 G4 R:1 C5:1]";
        float[][] sides = [Load(recipe), Load(recipe, isRight: true)];
        // How loud the loudest tenth of a second is, on either side.
        double Strongest(double start) {
            return sides.Max(side => LevelsOf(side[(int)(start * Rate)..], 0.1, 10).Max());
        }
        Assert.All([0, 1.5, 3], start => Assert.Equal(Strongest(4.5), Strongest(start), 5.0));
    }

    // A glide has to go through all the pitches in between at the right time. The echoes of what
    // came before get in the way of measuring that, but the chime has few.
    [Theory]
    [InlineData("A5/A4:2", 880, 440)]
    [InlineData("A4/A6:2", 440, 1760)]
    public void AGlideGoesEvenlyThroughEveryPitch(string note, double from, double to) {
        float[] samples = Load($"[chime, t=60 {note}]");
        foreach(double time in new[] { 0.25, 0.5, 1, 1.5 }) {
            double expected = from * Math.Pow(to / from, time / 2);
            float[] part = samples[(int)((time - 0.03) * Rate)..(int)((time + 0.03) * Rate)];
            double best = Enumerable.Range(-60, 121).MaxBy(
                cents => LevelAt(part, expected * Math.Pow(2, cents * 10 / 1200.0)));
            Assert.True(Math.Abs(best) <= 3, $"{best * 10} cents off at {time}");
        }
    }

    // What it ends as is as much in tune as a note that never glided, and nothing is struck there.
    [Theory]
    [InlineData("harp")]
    [InlineData("bell")]
    [InlineData("pad")]
    public void AGlideArrivesInTune(string name) {
        float[] samples = Load($"[{name}, t=60 A3/A4:4~ A4:1]");
        float[] end = samples[(2 * Rate)..(3 * Rate)];
        double best = Enumerable.Range(-60, 121)
            .MaxBy(cents => LevelAt(end, 440 * Math.Pow(2, cents / 1200.0)));
        Assert.InRange(best, name == "pad" ? -12 : -4, name == "pad" ? 12 : 4);
        double[] levels = LevelsOf(samples[(int)(0.9 * Rate)..], 0.1, 3);
        Assert.InRange(levels[2] - levels[0], -20, 3);
    }

    // The whole range at once, which would show anything that goes wrong at either end of it.
    [Fact]
    public void AGlideOverFiveOctavesDoesNotClick() {
        foreach(string name in Pitched) {
            foreach(string note in new[] { "C2/C7:1", "C7/C2:1" }) {
                float[] samples = Load($"[{name}, t=60 {note}]");
                Assert.InRange(samples.Max(Math.Abs), 0.3, 0.98);
                Assert.True(samples.Skip(1).Zip(samples, (b, a) => Math.Abs(b - a)).Max() < 0.6,
                            $"{name} {note}");
            }
        }
    }

    // How strong each side of "recipe" is, between two times.
    static (double Left, double Right) SidesOf(string recipe, double from, double to) {
        float[][] sides = [Load(recipe), Load(recipe, isRight: true)];
        double Strength(float[] side) => side[(int)(from * Rate)..(int)(to * Rate)]
            .Average(sample => (double)sample * sample);
        return (Strength(sides[0]), Strength(sides[1]));
    }

    [Theory]
    [InlineData("harp")]
    [InlineData("bell")]
    [InlineData("pad")]
    public void ThePanMovesASoundWithoutChangingHowStrongItIs(string name) {
        (double left, double right) = SidesOf($"[{name}, t=60 C5]", 0, 1);
        double strength = left + right;
        foreach(int pan in new[] { -100, -50, 100 }) {
            (left, right) = SidesOf($"[{name}, t=60 p={pan} C5]", 0, 1);
            Assert.InRange(10 * Math.Log10((left + right) / strength), -2, 2);
            Assert.Equal(pan > 0, right > left);
            if(pan is -100 or 100) Assert.Equal(0, Math.Min(left, right));
        }
    }

    // It goes on through one held note, and what rings on stays put when the pan jumps.
    [Fact]
    public void ARampOfThePanMovesAHeldNoteAndAJumpLeavesTheLastOneAlone() {
        const string ramp = "[pad, t=60 p=-100 p~ C4:1 p=100]";
        double[] parts = new[] { 0.5, 1.5, 2.5, 3.5 }.Select(time => {
            (double left, double right) = SidesOf(ramp, time - 0.2, time + 0.2);
            return right / (left + right);
        }).ToArray();
        Assert.Equal(parts.Order(), parts);
        Assert.True(parts[0] < 0.2 && parts[3] > 0.8);

        const string jump = "[bell, t=60 p=-100 C5 p=100 C3]";
        float[] left = Load(jump)[(int)(1.2 * Rate)..(2 * Rate)];
        float[] right = Load(jump, isRight: true)[(int)(1.2 * Rate)..(2 * Rate)];
        Assert.True(LevelAt(left, 523.251) > 100 * LevelAt(right, 523.251));
        Assert.True(LevelAt(right, 130.813) > 100 * LevelAt(left, 130.813));
    }

    // Each has to be a sound of its own, heard when the notes say, and not be turned down because
    // another is hit with it.
    [Fact]
    public void EveryDrumIsHeardWhenItIsHit() {
        foreach(string drum in SynthRecipe.Drums) {
            float[] samples = Load($"[drums, t=60 R {drum}]");
            Assert.True(samples[..(Rate - 100)].Max(Math.Abs) < 0.001, drum);
            Assert.True(samples[Rate..(Rate + 4800)].Max(Math.Abs) > 0.3, drum);
        }
        float[] both = Load("[drums, t=60 kick (kick hat)]");
        double[] low = new[] { both[..9600], both[Rate..(Rate + 9600)] }
            .Select(part => LevelAt(part, 55)).ToArray();
        Assert.InRange(low[1] / low[0], 0.7, 1.4);
    }

    // They are made several at a time, which mustn't change what comes of it.
    [Fact]
    public void ManyNotesAtOnceAreTheSameEachTime() {
        const string recipe = "[strings, t=200 6{ (C3 E3 G3) (D3 F3 A3) }]";
        float[] first = Load(recipe);
        last = default;
        Assert.Equal(first, Load(recipe));
    }
}
