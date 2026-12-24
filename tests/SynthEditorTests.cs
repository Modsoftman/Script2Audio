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
