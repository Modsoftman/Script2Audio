// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for the notation of the notes that synthesized sounds play.

using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

public class SynthTuneTests {
    static SynthTune Read(string text) {
        SynthTune tune = SynthTune.TryParse(text, out string mistake);
        Assert.Null(mistake);
        return tune;
    }

    // Writes the notes as when each starts and how long it is, in milliseconds, with its pitch in
    // Hz, and after a > when it changes to another. Those of a chord have + between them.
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
    [InlineData("A4:4t d=8t A4 A4 A4 d=4 A4", 1.333333,
                "0-333:440 333-167:440 500-167:440 667-167:440 833-500:440")]
    [InlineData("(C#4 A4):4.~ (A4 Db4)", 1.25, "0-1250:277+440")]
    [InlineData("(C4 E4 G4)~ (A4 C4 F4)", 1, "0-1000:262+330>500:349+392>500:440")]
    [InlineData("{ A3:1 | C4 { E4:2 | G4 G4 G4 } A4 } C5", 3,
                "0-2000:220 0-500:262 500-1000:330 500-500:392 1000-500:392 1500-500:392 " +
                "2000-500:440 2500-500:523")]
    [InlineData("t=60 t~ { A3:1 | A4:2 R d=8 A4 A4 } t=120", 2.772589,
                "0-2773:220 0-1622:440 2238-276:440 2514-258:440")]
    [InlineData("d=8*4/5 A4 R (A4 C5) A4 A4:8*8/10~ A4:8*2", 1.5,
                "0-200:440 400-200:440+523 600-200:440 800-700:440")]
    [InlineData("t=60 d=8 A4 T A4 T:2.5 A4", 5, "0-500:440 1500-500:440 4500-500:440")]
    [InlineData("(C4 E4)~ C4/G4~ (E4 G4)", 1.5,
                "0-1500:262>500:262/392@1000 0-500:330 1000-500:330")]
    public void ReadsNotes(string text, double seconds, string notes) {
        SynthTune tune = Read(text);
        Assert.Equal(seconds, tune.Seconds, 6);
        Assert.Equal(notes, Describe(tune));
    }

    // A pedal change can fall inside a rest or a tied note. Only the notes whose keys
    // have come up should stop. Use a changing tempo to catch rounding to seconds.
    [Fact]
    public void ThePedalFollowsTheBarThroughRestsAndTies() {
        const string text = "[piano, m=3/4 t=60 t~ ped=bar C3 D4:2~ D4 R:2. t=120]";
        SynthTune tune = SynthRecipe.Parse(text).Tune;
        Assert.Equal(tune.Words[2].Start, tune.Notes[0].Seconds, 8);
        var plain = SynthRecipe.Parse("[piano, t=60 t~ R:2. R:2. E4 t=120]").Tune;
        Assert.Equal(plain.Notes[0].Start, tune.Notes[1].Start + tune.Notes[1].Seconds, 8);
        Assert.Equal(plain.Seconds, tune.Seconds);
    }

    // Writes the force and the volume of each hit.
    static string DescribeHits(string text) {
        SynthTune tune = SynthTune.TryParse(text, out string mistake, SynthRecipe.FoleyName);
        Assert.Null(mistake);
        return string.Join(" ", tune.Notes.Select(note => FormattableString.Invariant(
            $"{LevelAt(tune.Forces[note.Force], note.Start) * note.ForceShare:0}/") +
            FormattableString.Invariant(
                $"{LevelAt(tune.Volumes[note.Volume], note.Start) * note.Strength:0}")));

        static double LevelAt(IReadOnlyList<SynthSpan> spans, double at) {
            SynthSpan span = spans.Last(span => span.Start <= at);
            return span.From + (span.To == span.From ? 0
                : (span.To - span.From) * (at - span.Start) / (span.End - span.Start));
        }
    }

    // A sound with a percentage of its own follows the others, also up a ramp, and one with a value
    // of its own doesn't.
    [Theory]
    [InlineData("f=50%/slap f=80 slap f=20 f~ slap knock slap f=80 slap f=/slap slap",
                "40/100 10/100 40/100 30/100 40/100 80/100")]
    [InlineData("v=150/slap v=50%/knock f=30/knock v=60 2{ slap knock } v=/slap slap",
                "70/150 30/30 70/150 30/30 70/60")]
    [InlineData("v~ { f=20/slap v=40/slap slap | (slap knock) } slap v=0 slap",
                "20/40 70/100 70/100 70/50 70/0")]
    public void ASoundCanHaveSettingsOfItsOwn(string text, string hits) {
        Assert.Equal(hits, DescribeHits(text));
    }

    // Someone who only balances one sound mustn't get other pauses and steps for it.
    [Fact]
    public void SettingsOfOneSoundLeaveTheOthersToTheSameChance() {
        const string rest = "f=20..90 s=0? 5?{ knock T:0..2 slap eww }";
        SynthTune plain = SynthTune.TryParse(rest, out _, SynthRecipe.FoleyName);
        SynthTune own = SynthTune.TryParse($"v=150%/slap f=5..90/slap {rest}", out _,
                                           SynthRecipe.FoleyName);
        Assert.Equal(plain.Notes.Select(note => (note.Start, note.Shift)),
                     own.Notes.Select(note => (note.Start, note.Shift)));
        Assert.Equal(plain.Forces[0], own.Forces[0]);
    }

    // A repeat is the same as writing it out, and whatever is set in braces ends with them. If it
    // went on, everything after them would be wrong.
    [Theory]
    [InlineData("2{ C4 3{ E4 G4 } C5 }", "C4 E4 G4 E4 G4 E4 G4 C5 C4 E4 G4 E4 G4 E4 G4 C5")]
    [InlineData("{ v=50 C4~ } 2{ C4 { d=8 p=9 D4 } E4 t=90 } v~ 2{ d=2 F4 } v=20 A4",
                "v=50 C4~ v=100 C4 d=8 p=9 D4 d=4 p=0 E4 t=90 t=120 " +
                "C4 d=8 p=9 D4 d=4 p=0 E4 t=90 t=120 v~ F4:2 F4:2 v=20 A4")]
    public void RepeatsAreWrittenOut(string text, string expanded) {
        (SynthTune tune, SynthTune expected) = (Read(text), Read(expanded));
        Assert.Equal(expected.Seconds, tune.Seconds);
        Assert.Equal(Describe(expected), Describe(tune));
        Assert.Equal(expected.Volumes, tune.Volumes);
        Assert.Equal(expected.Pans, tune.Pans);
    }

    // Rubato moves the notes off the beat, but whole phrases have to take as long as without it,
    // and parts have to stay together, or loops and music with several parts would fall apart.
    [Fact]
    public void RubatoKeepsPhrasesAndPartsTogether() {
        const string notes = "t=90 m=2/4 {0} 2{{ {{ 24{{ A3:4t }} | d=8 32{{ C4 }} }} }} A4";
        SynthTune even = Read(string.Format(notes, "r=0"));
        SynthTune tune = Read(string.Format(notes, "r=200/8"));
        Assert.Equal(even.Notes[^1].Start, tune.Notes[^1].Start, 9);
        double[] StartsOf(double pitch) => tune.Notes
            .Where(note => Math.Abs(note.Pitches[0].Frequency - pitch) < 1)
            .Select(note => note.Start).ToArray();
        (double[] thirds, double[] eighths) = (StartsOf(220), StartsOf(261.6));
        for(int beat = 0; beat < 16; beat++) {
            // Every two quarter notes, the parts meet.
            if(beat % 2 == 0) Assert.Equal(eighths[2 * beat], thirds[beat * 3 / 2], 9);
        }
        double LengthOf(int i) => eighths[i + 1] - eighths[i];
        Assert.True(LengthOf(31) > 1.2 * LengthOf(12));
        Assert.True(LengthOf(0) > LengthOf(12));
    }

    // A stress that is a beat off spoils the music, and a pickup, a repeat or an odd time signature
    // could each cause it. Each part has its own, and a triplet has none between the beats.
    [Fact]
    public void AccentsAreOnTheirBeats() {
        SynthTune tune = Read("G4 m=7/8 2{ { d=8 a=100/3,5& A3 A3 A3 A3 A3:16 A3:16 A3 A3 " +
                              "| a=50 C4 C4:4t C4:4t C4:4t C4:8 } } m=4/4 a=80 A4 A4 A4 A4");
        string StrengthsOf(double pitch) => string.Join(" ", tune.Notes
            .Where(note => Math.Abs(note.Pitches[0].Frequency - pitch) < 1)
            .Select(note => FormattableString.Invariant($"{note.Strength * 100:0}")));
        Assert.Equal("50 50 100 50 50 100 50 50 50 50 100 50 50 100 50 50", StrengthsOf(220));
        Assert.Equal("100 75 75 75 75 100 75 75 75 75", StrengthsOf(261.6));
        Assert.Equal("100 60 80 60", StrengthsOf(440));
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
