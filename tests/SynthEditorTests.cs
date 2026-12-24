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
    [InlineData("harp^", "C4", "harp, C4 ^")]
    [InlineData("harp, C^4:2 (E^4 G4) A4", "D4", "harp, ^D4:2^ A4")]
    [InlineData("harp, C4 v=8^0 E4", "D4", "harp, C4 v=80 D4^ E4")]
    public void AKeyAddsANoteOrChangesTheSelection(string before, string key, string after) {
        SynthEditor editor = Open(before);
        editor.Press(SynthRecipe.ReadKey(key).Value, isChord: false);
        Assert.Equal(after, Show(editor));
    }

    // What is pressed is a key, a + and a key to do so with Chord on, a : and a duration to choose,
    // a setting to insert, a ramp to start, or the name of a button.
    [Theory]
    [InlineData("pad^", "C4 +E4 :2 rest G4", "pad, (C4 E4) R:2 G4:2 ^")]
    [InlineData("pad, (A3 Gb4):2 ^", "+F#4", "pad, A3:2 ^")]
    [InlineData("pad, A3^ E4", "chord +C4", "pad, (A3 C4)^ E4")]
    [InlineData("harp, C4 { ^ E4 | G4 }", "+A4", "harp, C4 { A4^ E4 | G4 }")]
    [InlineData("harp, ^C4 (E4 G4):2^ G4", ":8t", "harp, ^C4:8t (E4 G4):8t^ G4")]
    [InlineData("harp, C4 E4^ G4", "tie", "harp, C4 E4~^ G4")]
    [InlineData("harp, C^4:2~ G4", "glide +G4", "harp, C4/G4:2~^ G4")]
    [InlineData("harp, C4 ^E4 G4^", "v=40", "harp, C4 v=40 ^E4 G4^")]
    [InlineData("harp, C4 v=9 t=80 ^ E4", "v=40", "harp, C4 v=40 t=80 ^ E4")]
    [InlineData("pad, v=20 ^", "v~ C4 v=60 p~ E4 p=50", "pad, v=20 v~ C4 v=60 p~ E4 p=50 ^")]
    [InlineData("harp, C4 ^E4 G^4 A4", "parallel C5", "harp, C4 { E4 G4 | C5^ } A4")]
    [InlineData("harp, ^C4 E4^ G4", "repeat", "harp, ^2^{ C4 E4 } G4")]
    [InlineData("harp, C4 E4:2 ^", "delete", "harp, C4 ^")]
    public void EachButtonWritesTheNotation(string before, string pressed, string after) {
        SynthEditor editor = Open(before);
        foreach(string button in pressed.Split(' ')) {
            switch(button) {
                case "chord":    editor.StartChord();     break;
                case "tie":      editor.SwitchTie();      break;
                case "glide":    editor.SwitchGlide();    break;
                case "rest":     editor.InsertRest();     break;
                case "parallel": editor.InsertParallel(); break;
                case "repeat":   editor.InsertRepeat();   break;
                case "delete":   editor.DeleteNote();     break;
                case [':', ..]:  editor.Length = button[1..]; break;
                case [_, '=', ..]: editor.InsertSetting(button[..2], button[2..]); break;
                case [_, '~']:   editor.StartRamp(button[..1] + "="); break;
                default:
                    int key = SynthRecipe.ReadKey(button.TrimStart('+')).Value;
                    editor.Press(key, isChord: button.StartsWith('+'));
                    break;
            }
        }
        Assert.Equal(after, Show(editor));
        Assert.Null(editor.Mistake);
    }

    [Fact]
    public void AnotherInstrumentTakesOverTheNotesUnlessItHasItsOwn() {
        SynthEditor editor = Open("harp, t=90 C4 E4^");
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
