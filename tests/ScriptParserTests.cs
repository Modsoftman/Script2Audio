// SPDX-License-Identifier: MIT
//
// Tests for reading script files: what a good one becomes, and that each mistake is reported
// on the right line.

using System.Linq;
using System.Text;
using Xunit;

public class ScriptParserTests {
    // The start of a good script. Its 9 lines put the first dialog on line 10.
    const string Header = "Title\n\nVoices\n\nMara: Nadia\nOld Tom: Victor\n\nScript\n\n";

    static CheckResult Parse(string text) {
        return ScriptParser.Parse(Encoding.UTF8.GetBytes(text));
    }

    // Checks that "text" has exactly one error, on "line", and that it contains "message".
    static void AssertError(string text, int line, string message) {
        CheckResult result = Parse(text);
        Assert.Null(result.Script);
        Problem error = Assert.Single(result.Problems, p => p.Severity == Severity.Error);
        Assert.Equal(line, error.Line);
        Assert.Contains(message, error.Message);
    }

    // Covers accents, upper and lower case, Windows line endings, stray spaces, colons and
    // semicolons in the words, and words that start on the line after the name.
    [Fact]
    public void ParsesAScript() {
        CheckResult result = Parse(
            "The Visitor\r\n\r\nVOICES\r\n\r\n  Zoé : Hélène  \r\nOld Tom: clone_42\r\n \r\n" +
            "script\r\n\r\nZOÉ: One thing: it's late;\r\n  come in.  \r\n   \r\n" +
            "Old Tom:\r\nThanks.\r\n");

        Assert.Empty(result.Problems);
        Assert.Equal("The Visitor", result.Script.Title);
        var zoe = new Character("Zoé", "Hélène", 5);
        var tom = new Character("Old Tom", "clone_42", 6);
        Assert.Equal([zoe, tom], result.Script.Characters);
        Assert.Equal([
            new Dialog(zoe, "One thing: it's late; come in.", 10),
            new Dialog(tom, "Thanks.", 13),
        ], result.Script.Dialogs);
    }

    [Fact]
    public void AcceptsAByteOrderMark() {
        byte[] text = Encoding.UTF8.GetBytes(Header + "Mara: Hi.\n\nOld Tom: Hi.");
        CheckResult result = ScriptParser.Parse([.. Encoding.UTF8.Preamble, .. text]);
        Assert.Equal("Title", result.Script.Title);
    }

    [Fact]
    public void ReportsInvalidUtf8WithItsLine() {
        byte[] latin1 = Encoding.Latin1.GetBytes("Title\n\nVoices\nZoé: Amina\n");
        Assert.Equal(4, Assert.Single(ScriptParser.Parse(latin1).Problems).Line);
    }

    // One of these mistakes can lead to others, so only the one that matters is looked for.
    [Theory]
    [InlineData("", 1, "title is missing")]
    [InlineData("\nVoices\nA: B\nScript\nA: Hi.", 1, "title is missing")]
    [InlineData("Voices\nA: B\nScript\nA: Hi.", 1, "title is missing")]
    [InlineData("Title\nScript\nA: Hi.", 2, "Voices section is missing")]
    [InlineData("Title\nScript\nA: Hi.\n\nVoices\nA: B", 5, "out of order")]
    [InlineData("Title\nBy me\nVoices\nA: B\nScript\nA: Hi.", 2, "Only blank lines")]
    [InlineData("Title\nVoices\nA: B", 3, "Script section is missing")]
    [InlineData("Title\nVoices\nA: B\nScript\n", 4, "no dialog")]
    [InlineData("Title\nVoices\nA: B\nScript\nA: Hi.\n\nVoices", 7, "out of order")]
    public void ReportsLayoutMistakes(string text, int line, string message) {
        CheckResult result = Parse(text);
        Assert.Null(result.Script);
        Assert.Contains(result.Problems, p => p.Line == line && p.Message.Contains(message));
    }

    [Theory]
    [InlineData("A", "Expected 'Name: voice'")]
    [InlineData(": B", "Expected 'Name: voice'")]
    [InlineData("A:", "no voice")]
    [InlineData("MARA: Amina", "already listed on line 3")]
    [InlineData("A{b: Amina", "can't contain")]
    [InlineData("A: Amina; speed=0.9", "aren't supported yet")]
    [InlineData("A: Amina [sad]", "aren't supported yet")]
    public void ReportsVoiceMistakes(string entry, string message) {
        AssertError($"Title\nVoices\nMara: Nadia\n{entry}\nScript\nMara: Hi.", 4, message);
    }

    [Theory]
    [InlineData("I'm not expecting anyone.", 10, "stray blank line")]
    [InlineData("Nobody: Hi.", 10, "stray blank line")]
    [InlineData("Mara: Hi.\nold tom: Hello.", 11, "needs a blank line")]
    [InlineData("Mara:", 10, "no words")]
    [InlineData("Mara: ...", 10, "no words")]
    [InlineData("Mara: [sad] Hi.", 10, "Directions")]
    [InlineData("Mara: Hi.\nCome {knock} in.", 11, "Sound cues")]
    [InlineData("{knock}", 10, "Sound cues")]
    public void ReportsDialogMistakes(string block, int line, string message) {
        AssertError(Header + block, line, message);
    }

    [Fact]
    public void ReportsTheSoundsSectionOnce() {
        AssertError("Title\nVoices\nA: B\nSounds\nknock: k.mp3\nScript\nA: Hi.", 4,
                    "Sounds section isn't supported");
    }

    [Fact]
    public void ReportsEveryMistakeInLineOrder() {
        CheckResult result =
            Parse("Title\nVoices\nA: B; speed=1\nScript\nA: [sad] Hi.\n\nNobody: Hi.");
        Assert.Equal([3, 5, 7], result.Problems.Select(p => p.Line));
    }

    // An emoji is one character, though it takes two chars. The line break counts as a space.
    [Fact]
    public void LimitsDialogsTo2000Characters() {
        Assert.NotNull(Parse(Header + "Mara: " + new string('a', 1998) + "\n😀").Script);
        AssertError(Header + "Mara: " + new string('a', 1999) + "\n😀", 10,
                    "2,001 characters");
    }

    [Fact]
    public void WarnsAboutUnusedCharacters() {
        CheckResult result = Parse(Header + "Mara: Hi.");
        Assert.NotNull(result.Script);
        Assert.Equal(new Problem(Severity.Warning, 6, "'Old Tom' is never used in the script."),
                     Assert.Single(result.Problems));
    }
}
