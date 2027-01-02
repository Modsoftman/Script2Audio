// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for how the dialog for synthesized sounds edits the text of a recipe. In the texts here, ^
// is the cursor, and two of them are the ends of what is selected.

using System.Linq;
using Xunit;

public class SynthEditorTests {
    static SynthEditor Open(string marked) {
        int start = marked.IndexOf('^'), end = marked.LastIndexOf('^');
        string text = marked.Replace("^", "");
        var editor = new SynthEditor();
        editor.Set(text, start, end == start ? start : end - 1);
        return editor;
    }

    static string Show(SynthEditor editor) {
        string text = editor.Text.Insert(editor.SelectionEnd, "^");
        return editor.SelectionStart == editor.SelectionEnd
            ? text : text.Insert(editor.SelectionStart, "^");
    }

    [Fact]
    public void EverySoundIsListed() {
        Assert.Equal(SynthRecipe.Names.Order(), SynthKind.All.Select(kind => kind.Name).Order());
        Assert.All(SynthKind.All, kind => {
            var editor = new SynthEditor();
            editor.Choose(kind.IsMusic ? SynthKind.Music : kind);
            if(kind.IsMusic) editor.ChooseInstrument(kind);
            Assert.Equal(kind, editor.Kind);
        });
    }

    // Whatever is chosen for the next note is written along with it, and only where it is needed.
    [Theory]
    [InlineData("music, ^", "piano", false, "D3", "music, i=piano D3 ^")]
    [InlineData("harp, 2{ i=cello C3 } ^", "harp", false, "D3", "harp, 2{ i=cello C3 } D3 ^")]
    [InlineData("harp, 2{ i=cello C3 } ^", "cello", false, "D3",
                "harp, 2{ i=cello C3 } i=cello D3 ^")]
    [InlineData("harp, { i=cello C3 | ^ } C4", "choir ooh", false, "D3",
                "harp, { i=cello C3 | i=choir-ooh D3^ } C4")]
    [InlineData("harp, C4 i=flute ^", "cello", false, "D3", "harp, C4 i=cello D3 ^")]
    [InlineData("harp, C4 ^D4^ E4", "cello", false, "D3", "harp, C4 i=cello ^D3^ E4")]
    [InlineData("harp, i=cello C4 ^", "default", false, "D4", "harp, i=cello C4 i=default D4 ^")]
    [InlineData("harp, C4~^", "cello", false, "D3", "harp, C4 i=cello D3 ^")]
    [InlineData("harp, (C4 ^E4)", "cello", true, "D3", "harp, (C4 E4) i=cello D3 ^")]
    [InlineData("harp, C4/^", "cello", false, "D4", "harp, C4/D4^")]
    // A harp can't play what comes after it.
    [InlineData("drums, kick ^snare", "harp", false, "C4", "drums, kick i=harp C4^ i=drums snare")]
    public void ANewNoteGetsTheInstrumentThatIsChosen(string marked, string instrument,
                                                      bool isChord, string key, string expected) {
        SynthEditor editor = Open(marked);
        editor.ChooseNextInstrument(instrument);
        Assert.Equal(marked, Show(editor));
        editor.Press(SynthRecipe.ReadKey(key, editor.Hits).Value, isChord);
        Assert.Equal(expected, Show(editor));
        Assert.Null(editor.Mistake);
    }

    // Settings that were changed go in front of the next note, but never change the ones before it,
    // and wait where the notation doesn't allow them.
    [Theory]
    [InlineData("harp, C4 ^", "v=50 p=0", "D4", "harp, C4 v=50 D4 ^")]
    [InlineData("harp, C4 v=30 ^E4", "v=50", "D4", "harp, C4 v=50 D4^ E4")]
    [InlineData("harp, C4 ^D4^ E4", "v=50", "F4", "harp, C4 v=50 ^F4^ E4")]
    [InlineData("harp, v=0 v~ C4 ^ D4 v=100", "t=120", "F4", "harp, v=0 v~ C4 F4^ D4 v=100")]
    [InlineData("harp, v=0 v~ C4 ^ D4 v=100", "v=20", "F4",
                "harp, v=0 v~ C4 v=50 v=20 F4^ D4 v=100")]
    [InlineData("harp, v=0 v~ C4 ^", "v=20", "F4", "harp, v=0 v~ C4 v=20 F4 ^")]
    [InlineData("harp, v=0 v~ ^C4 v=100", "v=20", "F4", "harp, v=20 v~ F4^ C4 v=100")]
    [InlineData("harp, C4 v~ D4 v=100 ^E4", "v=20", "F4", "harp, C4 v~ D4 v=100 v=20 F4^ E4")]
    [InlineData("harp, v~ 2{ D4 ^} v=0", "v=20 p=30", "F4", "harp, v~ 2{ D4 p=30 F4^ } v=0")]
    [InlineData("harp, { D4 | ^}", "m=3/4 a=30", "F4", "harp, { D4 | a=30 F4^ }")]
    [InlineData("piano, ^", "k=Ab-", "B3", "piano, k=Ab- Cb4 ^")]
    [InlineData("harp, D4 ^ a=50/2,4 D4", "m=2/4", "F4", "harp, D4 F4^ a=50/2,4 D4")]
    public void ANewNoteGetsTheSettingsThatAreChosen(string marked, string settings, string key,
                                                     string expected) {
        SynthEditor editor = Open(marked);
        foreach(string setting in settings.Split(' ')) {
            editor.ChooseNext(setting[..2], setting[2..]);
        }
        Assert.Equal(marked, Show(editor));
        editor.Press(SynthRecipe.ReadKey(key).Value, isChord: false);
        Assert.Equal(expected, Show(editor));
        Assert.Null(editor.Mistake);
    }

    [Fact]
    public void TheRecipeKeepsItsLinesButNoBlankOnes() {
        var editor = new SynthEditor();
        editor.Set("harp, t=90\r\n  { C4  \n\n  | E4 }\n ", 0, 0);
        Assert.Null(editor.Mistake);
        Assert.Equal("[harp, t=90\n  { C4\n  | E4 }\n]", editor.Recipe);
        editor = Open("harp, C4\n^E4");
        editor.Press(SynthRecipe.ReadKey("G4").Value, isChord: false);
        Assert.Equal("harp, C4\nG4^ E4", Show(editor));
    }

    // Whatever goes in the notes of a rhythm, they keep their durations, and undo, which gives the
    // text of before, also brings back which of them are left.
    [Fact]
    public void FillingInKeepsTheRhythm() {
        SynthEditor editor = Open("piano, ^C4! C4:8!! R:8 C4:2~ C4^ C4");
        editor.StartFill();
        Press("E4", false);
        Press("F4", true);
        Press("A4", true);
        // Taking out all of a chord leaves the note there, for another key.
        Press("F4", true);
        Press("A4", true);
        Press("G4", true);
        Assert.True(editor.FinishChord());
        string before = editor.Text;
        Press("B4", false);
        editor.Set(before, 0, 0);
        editor.SelectCurrent();
        Press("D4", false);
        editor.InsertRest();
        Assert.Equal("piano, E4! G4:8!! R:8 D4:2 R^ C4", Show(editor));
        Assert.Null(editor.Fill);

        void Press(string key, bool isChord) {
            bool isHeard = editor.Press(SynthRecipe.ReadKey(key, null).Value, isChord);
            if(isHeard && !isChord) editor.GoOn();
        }
    }
}
