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
}
