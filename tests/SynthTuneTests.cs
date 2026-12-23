// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for the notation of the notes that synthesized sounds play.

using System;
using System.Globalization;
using System.Linq;
using Xunit;

public class SynthTuneTests {
    static SynthTune Read(string text) {
        SynthTune tune = SynthTune.TryParse(text, out string mistake);
        Assert.Null(mistake);
        return tune;
    }

    // Writes the notes of "tune" as when each starts and how long it is, in milliseconds, with its
    // pitch in Hz, and after a > when it changes to another. Those of a chord have + between them.
    static string Describe(SynthTune tune) => string.Join(" ", tune.Notes
        .GroupBy(note => (note.Start, note.Seconds))
        .Select(chord => FormattableString.Invariant(
                             $"{chord.Key.Start * 1000:0}-{chord.Key.Seconds * 1000:0}:") +
                         string.Join('+', chord.Select(DescribePitches))));

    // A glide has a / before the pitch that it ends at, and when it does.
    static string DescribePitches(SynthNote note) => string.Join('>', note.Pitches.Select(
        (pitch, i) => (i == 0 ? "" : FormattableString.Invariant($"{pitch.Start * 1000:0}:")) +
                      FormattableString.Invariant($"{pitch.Frequency:0}") +
                      (pitch.End == pitch.Start ? "" : FormattableString.Invariant(
                          $"/{pitch.EndFrequency:0}@{pitch.End * 1000:0}"))));

    [Theory]
    // Notes and pitches
    [InlineData("C4 A4", 1, "0-500:262 500-500:440")]
    [InlineData("C#4 Db4 Cb4 B3 B#4 C5", 3,
                "0-500:277 500-500:277 1000-500:247 1500-500:247 2000-500:523 2500-500:523")]
    // Lengths, of which one of its own is only for that note
    [InlineData("A4:1 A4:2 A4:16 A4:64", 3.15625,
                "0-2000:440 2000-1000:440 3000-125:440 3125-31:440")]
    [InlineData("d=4 A4 A4:8 A4 d=8 A4", 1.5, "0-500:440 500-250:440 750-500:440 1250-250:440")]
    [InlineData("A4:4. A4:4.. A4:4... d=2. A4", 4.0625,
                "0-750:440 750-875:440 1625-938:440 2563-1500:440")]
    [InlineData("A4:4t d=8t A4 A4 A4 d=4 A4", 1.333333,
                "0-333:440 333-167:440 500-167:440 667-167:440 833-500:440")]
    // Rests, chords and tempos
    [InlineData("R:2 A4 R:8t R", 2.166667, "1000-500:440")]
    [InlineData("(C4 E4 A4):2 A4", 1.5, "0-1000:262+330+440 1000-500:440")]
    // Ties
    [InlineData("A4:1~ A4:1~ A4:2", 5, "0-5000:440")]
    [InlineData("t=120 A4:2~ t=60 v=50 A4:2", 3, "0-3000:440")]
    [InlineData("(C#4 A4):4.~ (A4 Db4)", 1.25, "0-1250:277+440")]
    // Ties to different notes
    [InlineData("A4~ C5~ A4 A4", 2, "0-1500:440>500:523>1000:440 1500-500:440")]
    [InlineData("(C4 E4 G4)~ (A4 C4 F4)", 1, "0-1000:262+330>500:349+392>500:440")]
    [InlineData("A4~ (C4 C5)~ (C4 A4)", 1.5, "0-1500:440>500:523>1000:440 500-1000:262")]
    public void ReadsNotes(string text, double seconds, string notes) {
        SynthTune tune = Read(text);
        Assert.Equal(seconds, tune.Seconds, 6);
        Assert.Equal(notes, Describe(tune));
    }

    // Parts that are played together, whose notes are in the order that they are read in
    [Theory]
    [InlineData("t=120 C4 { C3:1 | E4 G4 } C5", 3,
                "0-500:262 500-2000:131 500-500:330 1000-500:392 2500-500:523")]
    [InlineData("{C3:1|R:2 E4 G4}", 2, "0-2000:131 1000-500:330 1500-500:392")]
    [InlineData("d=8 { d=2 t=60 A4 | A4 } A4", 2.25, "0-2000:440 0-250:440 2000-250:440")]
    [InlineData("{ A3:1 | C4 { E4:2 | G4 G4 G4 } A4 } C5", 3,
                "0-2000:220 0-500:262 500-1000:330 500-500:392 1000-500:392 1500-500:392 " +
                "2000-500:440 2500-500:523")]
    // Ramps of the tempo, by the formula 60 / k * ln((T0 + k * b) / T0)
    [InlineData("t=60 t~ A4 A4 A4 A4 t=120 A4", 3.272589,
                "0-893:440 893-729:440 1622-617:440 2238-534:440 2773-500:440")]
    [InlineData("t=60 t~ A4:1 t=120", 2.772589, "0-2773:440")]
    [InlineData("t=60 t~ A4:1~ A4:1 t=120", 5.545177, "0-5545:440")]
    [InlineData("t=60 t~ { A3:1 | A4:2 R d=8 A4 A4 } t=120", 2.772589,
                "0-2773:220 0-1622:440 2238-276:440 2514-258:440")]
    [InlineData("{ t=60 t~ A3:1 t=120 | t=90 A4:1 } A4", 3.272589,
                "0-2773:220 0-2667:440 2773-500:440")]
    // Fractions
    [InlineData("A4:8*2/3 A4:8t A4:4*3/2 A4:1*2/1", 5.083333,
                "0-167:440 167-167:440 333-750:440 1083-4000:440")]
    [InlineData("d=8*4/5 A4 R (A4 C5) A4 A4:8*8/10~ A4:4", 1.5,
                "0-200:440 400-200:440+523 600-200:440 800-700:440")]
    public void ReadsPartsRampsAndFractions(string text, double seconds, string notes) {
        SynthTune tune = Read(text);
        Assert.Equal(seconds, tune.Seconds, 6);
        Assert.Equal(notes, Describe(tune));
    }

    // A repeat is the same as writing it out, whatever is in it or around it.
    [Theory]
    [InlineData("4{ C4 E4 G4 E4 }", "C4 E4 G4 E4 C4 E4 G4 E4 C4 E4 G4 E4 C4 E4 G4 E4")]
    [InlineData("d=4 3{ C4 d=8 D4 } E4", "d=4 C4 d=8 D4 C4 d=8 D4 C4 d=8 D4 E4")]
    [InlineData("2{ C4 3{ E4 G4 } C5 }", "C4 E4 G4 E4 G4 E4 G4 C5 C4 E4 G4 E4 G4 E4 G4 C5")]
    [InlineData("{ 2{C3 G3} | v=5 2{ C4 D4 } }", "{ C3 G3 C3 G3 | v=5 C4 D4 C4 D4 }")]
    [InlineData("2{ t=60 t~ C4 t=120 }", "t=60 t~ C4 t=120 t=60 t~ C4 t=120")]
    // The ramp ends the next time round, or after the last
    [InlineData("2{ t=90 C4 t~ D4 } t=60", "t=90 C4 t~ D4 t=90 C4 t~ D4 t=60")]
    [InlineData("2{ p=9 C4 p~ D4 } p=-9", "p=9 C4 p~ D4 p=9 C4 p~ D4 p=-9")]
    public void RepeatsAreWrittenOut(string text, string expanded) {
        (SynthTune tune, SynthTune expected) = (Read(text), Read(expanded));
        Assert.Equal(expected.Seconds, tune.Seconds);
        Assert.Equal(Describe(expected), Describe(tune));
        Assert.Equal(expected.Volumes, tune.Volumes);
        Assert.Equal(expected.Pans, tune.Pans);
    }

    [Theory]
    [InlineData("C#4/G4:8t Bb3/F#4:4. C4/C4", 1.416667,
                "0-167:277/392@167 167-750:233/370@917 917-500:262")]
    [InlineData("C4:2~ C4/G4:2", 2, "0-2000:262>1000:262/392@2000")]
    [InlineData("C4/G4:2~ G4:2 G4", 2.5, "0-2000:262/392@1000 2000-500:392")]
    [InlineData("C4/G4~ G4/C4~ C4~ D4", 2,
                "0-2000:262/392@500>500:392/262@1000>1500:294")]
    [InlineData("(C4 E4)~ C4/G4~ (E4 G4)", 1.5,
                "0-1500:262>500:262/392@1000 0-500:330 1000-500:330")]
    [InlineData("t=60 t~ A4/A5:1 t=120", 2.772589, "0-2773:440/880@2773")]
    public void ReadsGlides(string text, double seconds, string notes) {
        SynthTune tune = Read(text);
        Assert.Equal(seconds, tune.Seconds, 6);
        Assert.Equal(notes, Describe(tune));
    }

    [Fact]
    public void ThePanIsLikeTheVolume() {
        SynthTune tune = Read("p=+50 C4 { p=-100 p~ C3:1 p=100 | E4 } p=-0 C5");
        Assert.Equal([0, 1, 0, 0], tune.Notes.Select(note => note.Pan));
        Assert.Equal([new(0, 2.5, 50, 50), new(2.5, double.PositiveInfinity, 0, 0)],
                     tune.Pans[0]);
        Assert.Equal([new(0.5, 2.5, -100, 100), new(2.5, double.PositiveInfinity, 100, 100)],
                     tune.Pans[1]);
        Assert.Single(tune.Volumes);
    }

    // Whatever the tuplets are, parts that are as long as each other have to end at the same time.
    [Fact]
    public void TupletsMeetAgainExactly() {
        string Repeat(string text, int count) => string.Join(' ', Enumerable.Repeat(text, count));
        SynthTune tune = Read($"t=97 t~ {{ d=8*4/7 {Repeat("A4", 70)} A3 | d=4t " +
                              $"{Repeat("C4", 30)} C3 | d=1 {Repeat("E4", 5)} E3 }} t=211");
        double[] last = tune.Notes.Where(note => note.Pitches[0].Frequency is < 225 and > 215 or
                                                 < 170).Select(note => note.Start).ToArray();
        Assert.Equal(3, last.Length);
        Assert.Single(last.Distinct());
    }

    [Fact]
    public void EachPartHasItsOwnVolumeOrTheOneAroundIt() {
        SynthTune tune = Read("v=80 { v=0 v~ C3:1 v=60 | E4 | v=90 G4 } C5");
        Assert.Equal([1, 0, 2, 0], tune.Notes.Select(note => note.Volume));
        Assert.Equal([new(0, double.PositiveInfinity, 80, 80)], tune.Volumes[0]);
        Assert.Equal([new(0, 2, 0, 60), new(2, double.PositiveInfinity, 60, 60)], tune.Volumes[1]);
        Assert.Equal([new(0, double.PositiveInfinity, 90, 90)], tune.Volumes[2]);
    }

    // The volume follows the time, and the tempo the notes.
    [Fact]
    public void ARampOfTheVolumeCanBeAroundPartsAndWithOneOfTheTempo() {
        SynthTune tune = Read("t=60 v=0 t~ v~ { C3:1 | E4 G4 } t=120 v=100");
        Assert.Equal(new SynthSpan(0, 4 * Math.Log(2), 0, 100), tune.Volumes[0][0]);
        Assert.All(tune.Notes, note => Assert.Equal(0, note.Volume));
    }

    // Each volume is written as when it starts and ends, and from what to what it goes.
    [Theory]
    [InlineData("C4", "0-:100-100")]
    [InlineData("v=40 C4 v=70 v=80 C4", "0-0.5:40-40 0.5-:80-80")]
    [InlineData("v=20 v~ C4 C4 v=100 G4", "0-1:20-100 1-:100-100")]
    [InlineData("v=0 v~ C4:2~ v=80 C4:1~ v~ C4:2 v=0", "0-1:0-80 1-3:80-80 3-4:80-0 4-:0-0")]
    public void ReadsVolumes(string text, string volumes) {
        Assert.Equal(volumes, string.Join(" ", Read(text).Volumes[0].Select(part => {
            string end = double.IsInfinity(part.End) ? ""
                : part.End.ToString(CultureInfo.InvariantCulture);
            return string.Create(CultureInfo.InvariantCulture,
                                 $"{part.Start}-{end}:{part.From}-{part.To}");
        })));
    }

    [Theory]
    [InlineData("", "no notes")]
    [InlineData("t=90 v~ v=3", "no notes")]
    [InlineData("C4 H4", "'H4' isn't")]
    [InlineData("c4", "'c4' isn't")]
    [InlineData("C8", "'C8' isn't")]
    [InlineData("C4+E4", "'C4+E4' isn't")]
    [InlineData("x=3 C4", "'x=3' isn't")]
    [InlineData("C4~:2", "'C4~:2' isn't")]
    [InlineData("C4:", "'C4:'")]
    [InlineData("C4:3", "'C4:3'")]
    [InlineData("d=6 C4", "'d=6'")]
    [InlineData("C4:4.t", "only one")]
    [InlineData("C4:8t*4/5", "only one")]
    [InlineData("C4:8*", "a fraction of two")]
    [InlineData("C4:8*0/5", "a fraction of two")]
    [InlineData("d=8*1.5/2 C4", "a fraction of two")]
    [InlineData("C4 }", "} without a {")]
    [InlineData("{ C4 | E4", "{ without a }")]
    [InlineData("{ C4 }", "must be a |")]
    [InlineData("{ C4 | }", "in one of the parts")]
    [InlineData("{ C4 | v=30 }", "in one of the parts")]
    [InlineData("C4 | E4", "only be between")]
    [InlineData("C4~ { C4 | E4 }", "'C4~' is tied to a {")]
    [InlineData("{ C4~ | E4 }", "tied to nothing")]
    [InlineData("{ C4 | E4 }~ C4", "can't come after a }")]
    [InlineData("v~ { v=5 C4 | E4 } v=9", "'v=5' can't be between")]
    [InlineData("v~ { C4 | { E4 | v~ E4 } } v=9", "'v~' can't be between")]
    [InlineData("t~ { t=50 C4 | E4 } t=90", "'t=50' can't be between")]
    [InlineData("t~ { C4 | t~ E4 } t=90", "'t~' can't be between")]
    [InlineData("{ t~ C4 | E4 t=90 }", "needs an end")]
    [InlineData("C4 t~ C4", "needs an end")]
    [InlineData("t~ C4 t~ C4 t=90", "second t~")]
    [InlineData("C4 t~ v=9 t=90 C4", "between t~ and 't=90'")]
    [InlineData("t~ C4 H4 t=90", "'H4' isn't")]
    [InlineData("t=0 C4", "'t=0'")]
    [InlineData("t=99999999999999999999 C4", "'t=9")]
    [InlineData("t=9999999 C4", "too short")]
    [InlineData("v=101 C4", "'v=101'")]
    [InlineData("v=5.5 C4", "'v=5.5'")]
    [InlineData("(C4)", "two notes")]
    [InlineData("D4 (C4 E4", "no )")]
    [InlineData("C4 E4)", "'E4)' isn't")]
    [InlineData("(C4:2 E4)", "'C4:2' is in a chord")]
    [InlineData("(C4 R)", "'R' isn't")]
    [InlineData("C4~ R", "tied to a rest")]
    [InlineData("R~", "can't be tied")]
    [InlineData("C4:2~", "tied to nothing")]
    [InlineData("C4 v~ t=90 v=5 C4", "between v~ and 'v=5'")]
    [InlineData("0{ C4 }", "count in '0{'")]
    [InlineData("1.5{ C4 }", "count in '1.5{'")]
    [InlineData("4 { C4 }", "a blank between '4'")]
    [InlineData("4{ }", "no notes between '4{'")]
    [InlineData("4{ v=5 2{ } }", "no notes between '2{'")]
    [InlineData("4{ C3:1 | C4 D4 }", "of their own")]
    [InlineData("2{ C4 C4~ }", "tied to nothing")]
    [InlineData("2{ C4 v~ C4 } v=5", "second v~")]
    [InlineData("501{ C4 }", "at most 500")]
    [InlineData("99999999999999999999999{ C4 }", "at most 500")]
    [InlineData("t~ 99{ 99{ 99{ R } } } t=9", "at most 500")]
    [InlineData("t~ 99{ { R | 99{ { R | 99{ R } } } } } t=9", "at most 500")]
    [InlineData("p=101 C4", "from -100 to 100")]
    [InlineData("p=5.5 C4", "from -100 to 100")]
    [InlineData("v=+5 C4", "'v=+5'")]
    [InlineData("p~ C4", "pan ramp that starts at the last p~ needs an end")]
    [InlineData("p~ { p=5 C4 | E4 } p=9", "'p=5' can't be between")]
    [InlineData("/G4", "on each side")]
    [InlineData("C4/R", "on each side")]
    [InlineData("C4/G", "'G' isn't")]
    [InlineData("C4/E4/G4", "only glide once")]
    [InlineData("(C4/D4 E4)", "can't glide in a chord")]
    [InlineData("C4/G4:2~ A4:2", "can't be tied to 'A4:2'")]
    [InlineData("A4~ C4/G4", "can't be tied to 'C4/G4'")]
    public void SaysWhatIsWrong(string text, string message) {
        Assert.Null(SynthTune.TryParse(text, out string mistake));
        Assert.Contains(message, mistake);
    }

    // The first number is when, in milliseconds. A quarter note takes half a second here.
    [Theory]
    [InlineData("C4 (E4 G4)", 0, "C4")]
    [InlineData("C4 (E4 G4)", 700, "E4 G4")]
    [InlineData("C4 (E4 G4)", 1000, "")]
    [InlineData("C4 R E4", 700, "")]
    // The key comes up before it is struck again, but not if the note is held on.
    [InlineData("C4 C4", 480, "")]
    [InlineData("C4:64 C4:64", 15, "C4")]
    [InlineData("C4~ C4", 480, "C4")]
    [InlineData("C4~ E4", 480, "C4")]
    [InlineData("C4~ E4", 510, "E4")]
    [InlineData("{ C2:2 | R C7 }", 600, "C2 C7")]
    [InlineData("2{ C4 F#4 }", 1600, "F#4")]
    // Halfway through a glide
    [InlineData("C4/C5:2", 500, "F#4")]
    public void KnowsWhichKeysAreDown(string text, int time, string keys) {
        Assert.Equal(keys, string.Join(' ', Read(text).FindKeys(time / 1000.0)
                                                      .Select(SynthRecipe.NameKey)));
    }

    // A mistake like this must never end the app, which running out of stack would.
    [Fact]
    public void SaysSoIfPartsAreTooDeep() {
        const int depth = 100000;
        string text = string.Concat(Enumerable.Repeat("{ C4 | ", depth)) + "C4" +
                      string.Concat(Enumerable.Repeat(" }", depth));
        Assert.Null(SynthTune.TryParse("t~ " + text + " t=90", out string mistake));
        Assert.Contains("too many {", mistake);
        Assert.Equal(200, Read(string.Concat(Enumerable.Repeat("{ C4 | ", 200)) + "C4" +
                               string.Concat(Enumerable.Repeat(" }", 200))).Notes.Count - 1);
    }
}
