// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for the notation of the notes that synthesized sounds play.

using System;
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
    [InlineData("A4:4t d=8t A4 A4 A4 d=4 A4", 1.333333,
                "0-333:440 333-167:440 500-167:440 667-167:440 833-500:440")]
    [InlineData("(C#4 A4):4.~ (A4 Db4)", 1.25, "0-1250:277+440")]
    [InlineData("(C4 E4 G4)~ (A4 C4 F4)", 1, "0-1000:262+330>500:349+392>500:440")]
    [InlineData("{ A3:1 | C4 { E4:2 | G4 G4 G4 } A4 } C5", 3,
                "0-2000:220 0-500:262 500-1000:330 500-500:392 1000-500:392 1500-500:392 " +
                "2000-500:440 2500-500:523")]
    [InlineData("t=60 t~ { A3:1 | A4:2 R d=8 A4 A4 } t=120", 2.772589,
                "0-2773:220 0-1622:440 2238-276:440 2514-258:440")]
    [InlineData("d=8*4/5 A4 R (A4 C5) A4 A4:8*8/10~ A4:4", 1.5,
                "0-200:440 400-200:440+523 600-200:440 800-700:440")]
    [InlineData("(C4 E4)~ C4/G4~ (E4 G4)", 1.5,
                "0-1500:262>500:262/392@1000 0-500:330 1000-500:330")]
    public void ReadsNotes(string text, double seconds, string notes) {
        SynthTune tune = Read(text);
        Assert.Equal(seconds, tune.Seconds, 6);
        Assert.Equal(notes, Describe(tune));
    }

    // A repeat is the same as writing it out, whatever is in it or around it.
    [Theory]
    [InlineData("2{ C4 3{ E4 G4 } C5 }", "C4 E4 G4 E4 G4 E4 G4 C5 C4 E4 G4 E4 G4 E4 G4 C5")]
    [InlineData("2{ p=9 C4 p~ D4 } p=-9", "p=9 C4 p~ D4 p=9 C4 p~ D4 p=-9")]
    public void RepeatsAreWrittenOut(string text, string expanded) {
        (SynthTune tune, SynthTune expected) = (Read(text), Read(expanded));
        Assert.Equal(expected.Seconds, tune.Seconds);
        Assert.Equal(Describe(expected), Describe(tune));
        Assert.Equal(expected.Volumes, tune.Volumes);
        Assert.Equal(expected.Pans, tune.Pans);
    }

    [Theory]
    [InlineData("C4 H4", "'H4' isn't")]
    [InlineData("C4:3", "'C4:3'")]
    [InlineData("{ C4 | E4", "{ without a }")]
    [InlineData("C4 t~ C4", "needs an end")]
    [InlineData("C4~ R", "tied to a rest")]
    [InlineData("99999999999999999999999{ C4 }", "at most 500")]
    [InlineData("t~ 99{ { R | 99{ { R | 99{ R } } } } } t=9", "at most 500")]
    public void SaysWhatIsWrong(string text, string message) {
        Assert.Null(SynthTune.TryParse(text, out string mistake));
        Assert.Contains(message, mistake);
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
