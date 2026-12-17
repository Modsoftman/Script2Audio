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
    [InlineData("A: ; speed=0.9", "no voice")]
    [InlineData("A: Amina; pitch=2", "'pitch=2' isn't a voice option")]
    [InlineData("A: Amina; speed", "'speed' isn't a voice option")]
    [InlineData("A: Amina; directable=yes", "isn't a voice option")]
    [InlineData("A: Amina;", "no option after it")]
    [InlineData("A: Amina; speed=1; SPEED=1", "more than once")]
    [InlineData("A: Amina; speed=0.49", "from 0.5 to 1.5, not '0.49'")]
    [InlineData("A: Amina; speed=1.51", "from 0.5 to 1.5")]
    [InlineData("A: Amina; volume=201", "from 0 to 200")]
    [InlineData("A: Amina; volume=-1", "from 0 to 200")]
    [InlineData("A: Amina; volume=80%", "from 0 to 200")]
    [InlineData("A: Amina; language=nl", "must be one of en, fr")]
    [InlineData("A: Amina, speed=0.9", "Use a semicolon")]
    [InlineData("A: Amina; speed=0.9, volume=80", "Use a semicolon")]
    [InlineData("A: Amina [sad, volume=80]", "Use a semicolon")]
    [InlineData("A: Amina [sad; volume=80]", "Only a mood")]
    [InlineData("A: Amina [sad]; speed=0.9", "must come last")]
    [InlineData("A: Amina [sad", "isn't closed")]
    [InlineData("A: Amina []", "no mood")]
    [InlineData("A: Amina; directable [a [b]", "can't contain")]
    [InlineData("A: Amina [whispring]", "'whispring' isn't one of the moods")]
    public void ReportsVoiceMistakes(string entry, string message) {
        AssertError($"Title\nVoices\nMara: Nadia\n{entry}\nScript\nMara: Hi.", 4, message);
    }

    [Fact]
    public void ReadsVoiceOptions() {
        CheckResult result = Parse(
            "Title\nVoices\n" +
            "A: Nadia; directable; speed=0.95; volume=80; language=en [wry, a little tired]\n" +
            "B: Nadia;LANGUAGE = FR;Volume=0;speed=1.5;Directable[Sad]\n" +
            "C: Amina [whispering]\n" +
            "D: Amina\n" +
            "Script\nA: Hi.\n\nB: Hi.\n\nC: Hi.\n\nD: Hi.");

        Assert.Empty(result.Problems);
        Assert.Equal([
            new Character("A", "Nadia", 3) {
                Directable = true,
                Speed       = 0.95,
                Volume      = 80,
                Language    = "en",
                Mood        = "wry, a little tired",
            },
            new Character("B", "Nadia", 4) {
                Directable = true,
                Speed       = 1.5,
                Volume      = 0,
                Language    = "fr",
                Mood        = "sad",
            },
            new Character("C", "Amina", 5) { Mood = "whispering" },
            new Character("D", "Amina", 6),
        ], result.Script.Characters);
        Assert.Equal(["[wry, a little tired] Hi.", "[sad] Hi.", "[whispering] Hi.", "Hi."],
                     result.Script.Dialogs.Select(d => d.RequestText));
    }

    // The limit is on what is sent, which here starts with "[sad] ", 6 characters.
    [Fact]
    public void CountsTheMoodInTheLengthLimit() {
        const string Start = "Title\nVoices\nA: Amina [sad]\nScript\nA: ";
        Assert.NotNull(Parse(Start + new string('a', 1994)).Script);
        AssertError(Start + new string('a', 1995), 5, "2,001 characters");
    }

    [Theory]
    [InlineData("I'm not expecting anyone.", 10, "stray blank line")]
    [InlineData("Nobody: Hi.", 10, "stray blank line")]
    [InlineData("Mara: Hi.\nold tom: Hello.", 11, "needs a blank line")]
    [InlineData("Mara:", 10, "no words")]
    [InlineData("Mara: ...", 10, "no words")]
    [InlineData("Mara: [sad] [happy] Hi.", 10, "straight after the colon")]
    [InlineData("Mara: Hi.\n[sad] Hi.", 11, "straight after the colon")]
    [InlineData("Mara:\n[sad Hi.", 11, "isn't closed")]
    [InlineData("Mara: [] Hi.", 10, "no directions")]
    [InlineData("Mara: [whispring] Hi.", 10, "'whispring' isn't one of the moods")]
    [InlineData("Mara: [sad, speed=0.8] Hi.", 10, "Use a semicolon")]
    [InlineData("Mara: [sad;] Hi.", 10, "semicolon without")]
    [InlineData("Mara: [; speed=1] Hi.", 10, "semicolon without")]
    [InlineData("Mara: [speed=1; sad] Hi.", 10, "a mood, which comes first")]
    [InlineData("Mara: [pitch=1] Hi.", 10, "'pitch=1' isn't a direction")]
    [InlineData("Mara: [speed=1; speed=1] Hi.", 10, "more than once")]
    [InlineData("Mara: [speed=2] Hi.", 10, "from 0.5 to 1.5")]
    [InlineData("Mara: [volume=201] Hi.", 10, "from 0 to 200")]
    [InlineData("Mara: [delay=-1] Hi.", 10, "delay of a dialog isn't supported yet")]
    [InlineData("Mara: [sad; pause=1] Hi.", 10, "pause of a dialog isn't supported yet")]
    [InlineData("Mara: [sad]", 10, "no words")]
    [InlineData("{knock}", 10, "aren't supported yet")]
    [InlineData("Mara: Hi.\nCome {knock} in.", 11, "on a line of its own")]
    [InlineData("Mara: Hi.\n{knock}", 11, "on a line of its own")]
    [InlineData("{knock}\nHi.", 10, "on a line of its own")]
    [InlineData("{knock} {knock}", 10, "on a line of its own")]
    public void ReportsDialogMistakes(string block, int line, string message) {
        AssertError(Header + block, line, message);
    }

    [Fact]
    public void DirectionsReplaceTheDefaultsAndMultiplyTheVolume() {
        CheckResult result = Parse(
            "Title\nVoices\nA: Nadia; directable; speed=0.9; volume=80 [wry]\nScript\n" +
            "A: [SAD] Hi.\n\nA:\n[slowly, with\nmenace; Volume = 50]\nSit\ndown.\n\n" +
            "A: [speed=1.2]Hi.");
        Assert.Empty(result.Problems);
        Assert.Equal(["[sad] Hi.", "[slowly, with menace] Sit down.", "[wry] Hi."],
                     result.Script.Dialogs.Select(d => d.RequestText));
        Assert.Equal([0.9, 0.9, 1.2], result.Script.Dialogs.Select(d => d.Speed.Value));
        Assert.Equal([80, 40, 80], result.Script.Dialogs.Select(d => d.Volume));
    }

    [Fact]
    public void ReportsTheSoundsSectionOnce() {
        AssertError("Title\nVoices\nA: B\nSounds\nknock: k.mp3\nScript\nA: Hi.", 4,
                    "Sounds section isn't supported");
    }

    [Fact]
    public void ReportsEveryMistakeInLineOrder() {
        CheckResult result =
            Parse("Title\nVoices\nA: B; speed=9\nScript\nA: [wry] Hi.\n\nNobody: Hi.");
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
