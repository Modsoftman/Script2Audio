// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for how the dialog for synthesized sounds edits the text of a recipe. In the texts here, |
// is the cursor, and two of them are the ends of what is selected.

using System;
using System.Linq;
using Xunit;

public class SynthEditorTests {
    static SynthEditor Open(string marked) {
        int start = marked.IndexOf('|'), end = marked.LastIndexOf('|');
        string text = marked.Replace("|", "");
        var editor = new SynthEditor();
        editor.Set(text, start, end == start ? start : end - 1);
        return editor;
    }

    // Does the same for a text with a | of its own, in which ^ is the cursor.
    static SynthEditor OpenParts(string marked) {
        int place = marked.IndexOf('^');
        var editor = new SynthEditor();
        editor.Set(marked.Remove(place, 1), place, place);
        return editor;
    }

    static string Show(SynthEditor editor) {
        string text = editor.Text.Insert(editor.SelectionEnd, "|");
        return editor.SelectionStart == editor.SelectionEnd
            ? text : text.Insert(editor.SelectionStart, "|");
    }

    static SynthKind Kind(string name) => SynthKind.All.Single(kind => kind.Name == name);

    [Fact]
    public void EverySoundIsListedAndItsExampleIsGood() {
        Assert.Equal(SynthRecipe.Names.Order(), SynthKind.All.Select(kind => kind.Name).Order());
        Assert.All(SynthKind.All, kind => {
            var editor = new SynthEditor();
            editor.Choose(kind);
            Assert.Equal(kind, editor.Kind);
            editor.InsertExample();
            Assert.Null(editor.Mistake);
        });
    }

    [Theory]
    [InlineData("harp|", "C4", "harp, C4 |")]
    [InlineData("harp, C4| E4", "D4", "harp, C4 D4| E4")]
    [InlineData("harp, C4 |E4", "D4", "harp, C4 D4| E4")]
    [InlineData("ha|rp, C4", "D4", "harp, C4 D4 |")]
    [InlineData("harp, C4 |E4:2~| G4", "D4", "harp, C4 |D4:2| G4")]
    [InlineData("harp, C|4:2 (E|4 G4) A4", "D4", "harp, |D4:2| A4")]
    [InlineData("harp, C4 v=8|0 E4", "D4", "harp, C4 v=80 D4| E4")]
    public void AKeyAddsANoteOrChangesTheSelection(string before, string key, string after) {
        SynthEditor editor = Open(before);
        editor.Press(SynthRecipe.ReadKey(key).Value, isChord: false);
        Assert.Equal(after, Show(editor));
    }

    [Theory]
    [InlineData("drums|", "kick", false, "drums, kick |")]
    [InlineData("drums, kick:8 |", "hat", true, "drums, (kick hat):8 |")]
    [InlineData("drums, (kick hat)| snare", "kick", true, "drums, hat| snare")]
    [InlineData("drums, |kick| snare", "ride", false, "drums, |ride| snare")]
    public void APadAddsADrum(string before, string drum, bool isChord, string after) {
        SynthEditor editor = Open(before);
        editor.Press(SynthRecipe.ReadKey(drum, isDrums: true).Value, isChord);
        Assert.Equal(after, Show(editor));
        Assert.Null(editor.Mistake);
        Assert.False(editor.CanTie || editor.CanGlide);
        Assert.NotNull(editor.Preview(isBefore: true, out _));
    }

    // The drums can't play the notes of the other instruments, nor the other way round.
    [Fact]
    public void NotesAreNotKeptForTheDrums() {
        SynthEditor editor = Open("harp, C4 E4|");
        editor.Choose(Kind("drums"));
        Assert.Equal("", editor.Settings);
        editor.InsertExample();
        editor.Choose(Kind("organ"));
        Assert.Equal("", editor.Settings);
    }

    [Theory]
    [InlineData("pad, A3:2~ |", "C4", "pad, (A3 C4):2~ |")]
    [InlineData("pad, A|3 E4", "C4", "pad, (|A3 C4) E4")]
    [InlineData("pad, (A3 Gb4):2 |", "F#4", "pad, A3:2 |")]
    [InlineData("pad, C4 A3| E4", "A3", "pad, C4 |E4")]
    [InlineData("pad, R |", "A3", "pad, R A3 |")]
    public void AKeyAddsToAChordOrTakesOut(string before, string key, string after) {
        SynthEditor editor = Open(before);
        editor.Press(SynthRecipe.ReadKey(key).Value, isChord: true);
        Assert.Equal(after, Show(editor));
    }

    [Theory]
    [InlineData("pad, A3 |", "pad, (A3 |) ", "pad, (A3 C4)| ")]
    [InlineData("pad, (A3 C4)|", "pad, (A3 C4 |)", "pad, A3|")]
    public void APlusAddsToTheNoteBefore(string before, string typed, string after) {
        SynthEditor editor = Open(before);
        editor.StartChord();
        Assert.Equal(typed, Show(editor));
        editor.Press(SynthRecipe.ReadKey("C4").Value, isChord: true);
        Assert.Equal(after, Show(editor));
    }

    [Fact]
    public void ABracketOpensAChordAndMovesPastItsEnd() {
        SynthEditor editor = Open("pad, A3| E4");
        editor.OpenChord();
        Assert.Equal(("pad, A3 (|) E4", true), (Show(editor), editor.IsInChord));
        editor.Press(SynthRecipe.ReadKey("C4").Value, isChord: true);
        editor.Press(SynthRecipe.ReadKey("G4").Value, isChord: true);
        Assert.Equal("pad, A3 (C4 G4)| E4", Show(editor));
        Assert.False(editor.CloseChord());
        editor.Length = "2";
        editor.StartChord();
        Assert.True(editor.CloseChord());
        Assert.Equal("pad, A3 (C4 G4 ):2| E4", Show(editor));
    }

    [Theory]
    [InlineData("harp, C4|", "2", "harp, C4:2|")]
    [InlineData("harp, C4:2.~| E4", "4", "harp, C4~| E4")]
    [InlineData("harp, |C4 (E4 G4):2| G4", "8t", "harp, |C4:8t (E4 G4):8t| G4")]
    [InlineData("harp, d=8 C4 d=2 |E4:4", "2", "harp, d=8 C4 d=2 |E4")]
    public void TheLengthIsForWhatIsSelected(string before, string length, string after) {
        SynthEditor editor = Open(before);
        editor.Length = length;
        Assert.Equal((after, length), (Show(editor), editor.Length));
    }

    [Fact]
    public void TheLengthIsForTheNextNotesToo() {
        SynthEditor editor = Open("harp, d=8 C4 |");
        Assert.Equal("8", editor.Length);
        editor.Length = "2";
        editor.InsertRest();
        editor.Press(SynthRecipe.ReadKey("E4").Value, isChord: false);
        Assert.Equal("harp, d=8 C4 R:2 E4:2 |", Show(editor));
        editor.DeleteNote();
        Assert.Equal("harp, d=8 C4 R:2 |", Show(editor));
        editor.Length = "8";
        editor.InsertRest();
        Assert.Equal("harp, d=8 C4 R:2 R |", Show(editor));
    }

    [Theory]
    [InlineData("harp, C4 |E4", "t=90", "harp, C4 t=90 |E4")]
    [InlineData("harp, C4 (E4| G4)", "d=8t", "harp, C4 d=8t (E4| G4)")]
    [InlineData("harp, v=9 C4 |E4 G4|", "v=40", "harp, v=9 C4 v=40 |E4 G4|")]
    [InlineData("harp, C4 v=9 t=80 | E4", "v=40", "harp, C4 v=40 t=80 | E4")]
    [InlineData("harp, C4 | t=80 v=9 E4", "v=40", "harp, C4 | t=80 v=40 E4")]
    [InlineData("harp, v~ | C4 v=9", "v=40", "harp, v=40 v~ | C4 v=9")]
    public void ASettingGoesWhereTheCursorIs(string before, string setting, string after) {
        SynthEditor editor = Open(before);
        editor.InsertSetting(setting[..2], setting[2..]);
        Assert.Equal(after, Show(editor));
    }

    [Fact]
    public void ARampIsMadeFromTheCursorToTheNextVolume() {
        SynthEditor editor = Open("pad, v=20 |");
        editor.StartRamp(SynthEditor.Volume);
        Assert.Equal("pad, v=20 v~ |", Show(editor));
        Assert.False(editor.CanStartRamp(SynthEditor.Volume));
        editor.StartRamp(SynthEditor.Volume);
        editor.Press(SynthRecipe.ReadKey("C4").Value, isChord: false);
        Assert.Contains("needs an end", editor.Mistake);
        editor.InsertSetting(SynthEditor.Volume, "20");
        Assert.Equal("pad, v=20 v~ C4 v=20 |", Show(editor));
        Assert.Null(editor.Mistake);
        editor.StartRamp(SynthEditor.Volume);
        Assert.Equal("pad, v=20 v~ C4 v=20 v~ |", Show(editor));
    }

    [Fact]
    public void AnotherInstrumentTakesOverTheNotesUnlessItHasItsOwn() {
        SynthEditor editor = Open("harp, t=90 C4 E4|");
        editor.Choose(Kind("bell"));
        Assert.Equal("bell, t=90 C4 E4", editor.Text);
        // Moving the cursor doesn't make them its own, but changing them does.
        editor.Set(editor.Text, 0, 0);
        editor.Choose(Kind("harp"));
        editor.Set("harp, G4", 8, 8);
        editor.Choose(Kind("bell"));
        Assert.Equal("bell, G4", editor.Text);
        editor.Set("bell, A4", 8, 8);
        editor.Choose(Kind("harp"));
        Assert.Equal("harp, G4", editor.Text);
        editor.Choose(Kind("bell"));
        Assert.Equal("bell, A4", editor.Text);
    }

    [Fact]
    public void ASoundWithoutNotesStartsBlankAndAllGetTheirOwnBack() {
        SynthEditor editor = Open("harp, t=90 C4 E4|");
        editor.Choose(Kind("morse"));
        Assert.Equal("morse, ", editor.Text);
        editor.Words = "SOS, help";
        editor.Choose(Kind("wind"));
        Assert.Equal("wind", editor.Text);
        editor.Choose(Kind("harp"));
        Assert.Equal("harp, t=90 C4 E4", editor.Text);
        editor.Choose(Kind("morse"));
        Assert.Equal("SOS, help", editor.Words);
    }

    [Theory]
    [InlineData("harp, (A3 Gb4)| C5", false, "A3 F#4")]
    [InlineData("harp, A3 C5 |", true, "C5")]
    [InlineData("harp, H9|", false, "")]
    public void LightsTheKeysOfTheNote(string text, bool isChord, string keys) {
        Assert.Equal(keys, string.Join(' ', Open(text).FindKeys(isChord)
                                                      .Select(SynthRecipe.NameKey)));
    }

    [Theory]
    [InlineData("harp, t=90 A3 (C|4 E4):2~ (C4 E4)", false, "[harp, t=90 (C4 E4):2]")]
    [InlineData("harp, A3 C4 |", true, "[harp, C4:4]")]
    [InlineData("harp, d=8t v=0 v~ C4| v=9", false, "[harp, C4:8t]")]
    [InlineData("harp, A3 R|", false, null)]
    [InlineData("harp, H4| C4", false, null)]
    public void OneNoteCanBeHeardByItself(string text, bool isBefore, string recipe) {
        SynthRecipe preview = Open(text).Preview(isBefore, out string found);
        Assert.Equal(recipe, preview is null ? null : found);
    }

    [Theory]
    [InlineData("harp|", "harp, { | |  } ")]
    [InlineData("harp, C4 |E4 G|4 A4", "harp, C4 { E4 G4 | | } A4")]
    public void PartsAreAddedOrMadeOfTheSelection(string before, string after) {
        SynthEditor editor = Open(before);
        editor.InsertParallel();
        Assert.Equal(after, Show(editor));
        editor.Press(SynthRecipe.ReadKey("C5").Value, isChord: false);
        Assert.Contains(before.Contains("G|4") ? "| C5" : "{ C5", editor.Text);
    }

    [Theory]
    [InlineData("harp, d=8 { d=2 C4 | ^E4 } G4", "8")]
    [InlineData("harp, d=8 { d=2 ^C4 | E4 } G4", "2")]
    [InlineData("harp, d=8 { d=2 C4 | d=1 E4 } ^G4", "8")]
    [InlineData("harp, { { d=2 C4 | E4 } ^A4 | E4 }", "4")]
    [InlineData("harp, d=8 2{ C4 d=2 E4 } G4^", "2")]
    public void ADurationIsOnlyForItsPart(string marked, string length) {
        Assert.Equal(length, OpenParts(marked).Length);
    }

    [Fact]
    public void AChordOrANoteNeverReachesAcrossABracket() {
        var editor = new SynthEditor();
        const string text = "harp, C4 { E4 | G4 }";
        editor.Set(text, text.IndexOf("E4") - 1, text.IndexOf("E4") - 1);
        editor.Press(SynthRecipe.ReadKey("A4").Value, isChord: true);
        Assert.Equal("harp, C4 { A4 E4 | G4 }", editor.Text);
        editor.Set(text, text.IndexOf("E4"), text.Length);
        editor.Press(SynthRecipe.ReadKey("A4").Value, isChord: false);
        Assert.Equal("harp, C4 { A4 | G4 }", editor.Text);
    }

    [Theory]
    [InlineData("harp, t=60 t~ C4 { E4 G4 | A4:2 } t=120", "E4", 0.6694)]
    [InlineData("harp, t=60 { t=90 C4 | E4:2 }", "E4", 2)]
    public void ANoteIsHeardForAsLongAsItLastsThere(string text, string note, double seconds) {
        var editor = new SynthEditor();
        editor.Set(text, text.IndexOf(note), text.IndexOf(note));
        Assert.Equal(seconds, editor.Preview(false, out _).Seconds, 0.01);
    }

    [Theory]
    [InlineData("harp, v~ { C4 ^| E4 } v=9", false, true)]
    [InlineData("harp, { t~ C4 ^| E4 }", true, false)]
    public void ARampCannotStartInsideAnother(string marked, bool volume, bool tempo) {
        SynthEditor editor = OpenParts(marked);
        Assert.Equal((volume, tempo), (editor.CanStartRamp(SynthEditor.Volume),
                                       editor.CanStartRamp(SynthEditor.Tempo)));
    }

    [Fact]
    public void TheRecipeKeepsItsLinesButNoBlankOnes() {
        SynthEditor editor = OpenParts("harp, t=90\r\n  { C4  \n\n  | E4 }\n ^");
        Assert.Null(editor.Mistake);
        Assert.Equal("[harp, t=90\n  { C4\n  | E4 }\n]", editor.Recipe);
        editor = Open("harp, C4\n|E4");
        editor.Press(SynthRecipe.ReadKey("G4").Value, isChord: false);
        Assert.Equal("harp, C4\nG4| E4", Show(editor));
    }

    [Fact]
    public void GlidesToTheNextKey() {
        SynthEditor editor = Open("harp, C4:2~ G4|");
        editor.Set(editor.Text, 7, 7);
        editor.SwitchGlide();
        Assert.Equal("harp, C4/|:2~ G4", Show(editor));
        Assert.True(editor.Press(SynthRecipe.ReadKey("G4").Value, isChord: true));
        Assert.Equal("harp, C4/G4:2~| G4", Show(editor));
        Assert.Equal(["C4", "G4"], editor.FindKeys(false).Select(SynthRecipe.NameKey));
        Assert.Equal(1, editor.Preview(false, out string recipe).Seconds);
        Assert.Equal("[harp, C4/G4:2]", recipe);
        // It can't become a chord.
        Assert.False(editor.Press(SynthRecipe.ReadKey("E4").Value, isChord: true));
        editor.StartChord();
        Assert.Equal("harp, C4/G4:2~| G4", Show(editor));
        editor.SwitchGlide();
        Assert.Equal("harp, C4|:2~ G4", Show(editor));
    }

    [Fact]
    public void RepeatsWhatIsSelectedOrWhatComesNext() {
        SynthEditor editor = Open("harp, |C4 E4| G4");
        editor.InsertRepeat();
        Assert.Equal("harp, |2|{ C4 E4 } G4", Show(editor));
        editor = Open("harp, C4|");
        editor.InsertRepeat();
        editor.Press(SynthRecipe.ReadKey("G4").Value, isChord: false);
        Assert.Null(editor.Mistake);
        Assert.StartsWith("harp, C4 2{ G4", editor.Text);
    }
}
