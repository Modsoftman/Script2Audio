// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for rhythms that are tapped, drawn or typed. Lengths are written as they are typed there,
// such as 4 8 R:4.

using System.Linq;
using Xunit;

public class RhythmTests {
    static readonly Fraction Eighth = new(1, 2);

    // At 120, a step of an eighth note is a quarter of a second.
    static string Round(string taps, bool hasTicks = true, bool areDrums = false,
                        Fraction? length = null, Fraction? step = null) {
        var tapped = new TappedRhythm(
            taps.Split(' ').Select(tap => tap.Split('_').Select(ReadNumber).ToArray())
                .Select(times => new Tap(times[0], times[1])).ToList(),
            120, RhythmGrid.Plain(step ?? Eighth), length, hasTicks, areDrums);
        return tapped.Round(out _).Text;

        static double ReadNumber(string text) =>
            double.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
    }

    static Rhythm Read(string text, bool areDrums = false) {
        Rhythm rhythm = Rhythm.TryParse(text, areDrums, out string mistake, out _);
        Assert.Null(mistake);
        return rhythm;
    }

    [Theory]
    [InlineData("0.03_0.47 0.52_0.71 0.77_0.95 1.49_2.46", "4 8 8 R:4 2")]
    // Letting go a little early isn't a rest, and holding on over the next one changes nothing.
    [InlineData("0_0.16 0.25_0.6 0.5_0.98", "8 8 4")]
    // One that comes late in the bar has a rest in front, and one that is early is on the beat.
    [InlineData("1.5_1.9", "R:2. 4")]
    [InlineData("-0.1_0.4", "4")]
    // Two keys together are one note, and notes that are too fast are all kept.
    [InlineData("0_0.2 0.02_0.5 0.5_0.6 0.58_0.7 0.66_0.9", "4 8 8 8")]
    public void TapsAreRoundedToTheGrid(string taps, string expected) {
        Assert.Equal(expected, Round(taps));
    }

    // Somebody who can't hear the beat drifts away from it, but still means quarter notes.
    [Theory]
    [InlineData(1.05)]
    [InlineData(0.95)]
    public void TheGridFollowsWhoeverHasNoTicks(double slowness) {
        string taps = string.Join(' ', Enumerable.Range(0, 24).Select(i => string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"{3 + i * 0.5 * slowness:0.000}_{3 + (i * 0.5 + 0.45) * slowness:0.000}")));
        Assert.Equal(string.Join(' ', Enumerable.Repeat("4", 24)), Round(taps, hasTicks: false));
        Assert.NotEqual(string.Join(' ', Enumerable.Repeat("4", 24)), Round(taps));
    }

    [Fact]
    public void AFixedLengthIsFilled() {
        var bar = new Fraction(4, 1);
        Assert.Equal("4 R:2.", Round("0_0.5", length: bar));
        Assert.Equal("2 2", Round("0_1 1_3.2", length: bar));
        Assert.Equal("4 2.", Round("0_0.1 0.5_0.6", areDrums: true, length: bar));
        Assert.Equal("8t 8t 8t", Round("0_0.16 0.17_0.33 0.33_0.5", step: new Fraction(1, 3)));
    }

    // With the mouse, nothing but the note that is changed moves.
    [Fact]
    public void ChangesWithTheMouseMoveNothingElse() {
        RhythmGrid grid = RhythmGrid.Plain(Eighth);
        Rhythm rhythm = Read("4 8 8 R:4 2");
        Assert.Equal("8 R:8 8 8 R:4 2", rhythm.MoveEnd(0, 0.6, grid).Text);
        Assert.Equal("4 8 4 R:8 2", rhythm.MoveEnd(2, 2.4, grid).Text);
        Assert.Equal("4 8 4. 2", rhythm.MoveEnd(2, 9, grid).Text);
        Assert.Equal("4 8 R:8 8 R:8 2", rhythm.Move(2, 2.1, grid).Text);
        Assert.Equal("4 8 8 2 R:4", rhythm.Move(3, 0, grid).Text);
        Assert.Equal("4 R:8 8 R:4 2", rhythm.Delete(1).Text);
        Assert.Equal("4 8 8 R:4 4 4", rhythm.Divide(3, 3.9, grid).Text);
        Assert.Equal("4 8 8 R:8 8 2", rhythm.Add(2.7, grid, out int added).Text);
        Assert.Equal(3, added);
        Assert.Equal("4 8 8 R:4 2 R:4 8", rhythm.Add(6.2, grid, out _).Text);

        // A hit goes on until the next one.
        Rhythm drums = Read("4 8 8 2", areDrums: true);
        Assert.Equal("4 4 2", drums.Delete(2).Text);
        Assert.Equal("4 8 8 4 4", drums.Add(3.1, grid, out added).Text);
        Assert.Equal(4, added);
        Assert.Equal("4 8 8 2. 8", drums.Add(5.1, grid, out _).Text);
        Assert.Equal("4 8 8*5 8", drums.Move(3, 4.1, grid).Text);
        Assert.Equal("4. 8*5", drums.Delete(2).Delete(1).Move(1, 1.6, grid).Text);
    }

    // What is typed goes in as it is, and is written in the same way as in a recipe.
    [Fact]
    public void LengthsCanBeTyped() {
        const string Text = "1*2 2. 4t 8*5 4*5/3 R:16. R:4";
        Assert.Equal(Text, Read("  1*2 2.\n4t 8*5 4*5/3 R:16. R ").Text);
        Assert.Null(Rhythm.TryParse("4 8x 2", false, out string mistake, out (int, int) blamed));
        Assert.NotNull(mistake);
        Assert.Equal((2, 4), blamed);
    }

    // It goes in the recipe with the durations that it has, and as the first notes to fill in.
    [Theory]
    [InlineData("piano, d=8 G4 ", "", "4 8 R:8 2", null, "piano, d=8 G4 G4:4 G4 R G4:2 ")]
    [InlineData("piano, G4 ", "C4 C4 A4", "R:2. 4", "4/4",
                "piano, G4 m=4/4 R:2. G4 C4 C4 A4")]
    [InlineData("drums, { kick | ", "}", "4 8*5", null, "drums, { kick | kick kick:8*5 }")]
    public void ARhythmGoesInTheRecipe(string before, string after, string typed, string meter,
                                       string expected) {
        var editor = new SynthEditor();
        editor.Set(before + after, before.Length, before.Length);
        Rhythm rhythm = Read(typed);
        editor.InsertRhythm(rhythm, meter);
        Assert.Equal(expected, editor.Text);
        Assert.Null(editor.Mistake);
        Assert.Equal(rhythm.Notes.Count, editor.NotesLeft.Count);
        Assert.True(editor.IsCurrentLeft);
    }
}
