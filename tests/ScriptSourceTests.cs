// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for scripts with chapters in files of their own: that they are the same script as one in a
// single file, and that each mistake is reported in the right file, on the right line.

using System;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

public sealed class ScriptSourceTests: IDisposable {
    const string Header = "Title\n\nVoices\n\nMara: Nadia\n\nScript\n\n";

    // The start of a good chapter in the folder "chapters".
    const string Top = "## Storm #\n[../book.s2a]\n\n";

    readonly string folder = Directory.CreateTempSubdirectory("script2audio").FullName;

    string BookPath => Path.Combine(folder, "book.s2a");

    public void Dispose() => Directory.Delete(folder, recursive: true);

    void Write(string name, string text) {
        string path = Path.Combine(folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, text);
    }

    CheckResult Parse(string script, string chapter = null) {
        Write("book.s2a", Header + script);
        if(chapter is not null) Write("chapters/a.s2b", chapter);
        return ScriptParser.Parse(ScriptSource.Load(BookPath));
    }

    [Fact]
    public void IsTheSameScriptAsInOneFile() {
        const string a = "### Inside #\n\nMara: This is [##title], [###].\n// A note.\nBye.";
        const string b = "// First\n\nMara: Two.";
        Write("b.s2b", $"## Rain #\r\n[BOOK.s2a]\r\n{b}");
        CheckResult linked = Parse(
            "## One\n\nMara: Hi.\n\n// Before\n## [chapters\\a.s2b]\n// After\n\n// Alone\n\n" +
            "## [b.s2b]\n\n// ## [gone.s2b]\n\n## Last #\n\nMara: [##].", $"{Top}{a}");
        CheckResult whole = ScriptParser.Parse(Encoding.UTF8.GetBytes(
            $"{Header}## One\n\nMara: Hi.\n\n## Storm #\n\n{a}\n\n## Rain #\n\n{b}\n\n" +
            "## Last #\n\nMara: [##]."));

        Assert.Empty(linked.Problems);
        Assert.Equal(whole.Script.Blocks.Select(block => block with { Line = 0 }),
                     linked.Script.Blocks.Select(block => block with { Line = 0 }));
        Assert.Equal("4.", linked.Script.Dialogs[^1].Text);
    }

    // "file" is the one that the only error is in, or null for the script. Its header has 8 lines.
    [Theory]
    [InlineData("## [gone.s2b]", null, null, 9, "doesn't exist")]
    [InlineData("## [C:/a.s2b]", null, null, 9, "relative to the script")]
    [InlineData("## [chapters/a.s2b] The storm\n\nMara: Hi.", Top, null, 9, "nothing else")]
    [InlineData("## [chapters/a.s2b]\n\n## [chapters/A.s2b]", Top + "Mara: Hi.", null, 11,
                "only be linked to once")]
    [InlineData("## [chapters/a.s2b]\n\n### More", Top + "Mara: Hi.", null, 11, "after a link")]
    [InlineData("## [chapters/a.s2b]\nMara: Hi.", Top + "Mara: Hi.", null, 10, "after a link")]
    [InlineData("## [chapters/a.s2b]", "Mara: Hi.", "chapters/a.s2b", 1, "starts with its title")]
    [InlineData("## [chapters/a.s2b]", "## Storm\n\nMara: Hi.", "chapters/a.s2b", 2,
                "[../book.s2a]")]
    [InlineData("## [chapters/a.s2b]", Top + "Mara: Hi.\n\n## Two", "chapters/a.s2b", 6,
                "only one chapter")]
    [InlineData("## [chapters/a.s2b]", Top + "Mara: Hi.\n\n## [b.s2b]", "chapters/a.s2b", 6,
                "can't link to another")]
    [InlineData("## [chapters/a.s2b]", Top + "Tom: Hi.\n\nMara: Hi.", "chapters/a.s2b", 4,
                "name of a cha")]
    [InlineData("### [chapters/a.s2b]\n\nMara: Hi.", null, null, 9, "A section can't")]
    [InlineData("### Night\n\n[book.s2a]", null, null, 11, "only be on line 2")]
    [InlineData("## [chapters/a.s2b]", Top + "### Night\n\n[../book.s2a]", "chapters/a.s2b", 6,
                "only be on line 2")]
    // The comment would otherwise end in the script.
    [InlineData("## [chapters/a.s2b]\n\n## B\n\n/* x */\n\nMara: Hi.", Top + "/* Hi.",
                "chapters/a.s2b", 4, "isn't closed")]
    public void ReportsAMistakeWhereItIs(string script, string chapter, string file, int line,
                                         string message) {
        // Something always speaks, as having no dialog is a mistake of its own.
        CheckResult result = Parse($"Mara: Hi.\n\n{script}", chapter);
        Assert.Null(result.Script);
        Problem error = Assert.Single(result.Problems, p => p.Severity == Severity.Error);
        Assert.Equal((file, file is null ? line + 2 : line), (error.File, error.Line));
        Assert.Contains(message, error.Message);
    }

    [Fact]
    public void WarnsOfALinkBackToAScriptThatWasRenamed() {
        const string chapter = "## Storm\n[../old.s2a]\n\nMara: Hi.";
        CheckResult result = Parse("## [chapters/a.s2b]", chapter);
        Assert.NotNull(result.Script);
        Problem warning = Assert.Single(result.Problems);
        Assert.Equal((Severity.Warning, "chapters/a.s2b", 2),
                     (warning.Severity, warning.File, warning.Line));

        // If it is there, the chapter is that one's.
        Write("old.s2a", Header);
        result = Parse("## [chapters/a.s2b]\n\n## B\n\nMara: Hi.", chapter);
        Assert.Null(result.Script);
        Assert.Contains(result.Problems, p => p.Message.Contains("is in another script"));
    }

    [Fact]
    public void NamesTheFileOfALineInAMessage() {
        Write("book.s2a", "Title\nVoices\nMara: Nadia\nSounds\nrain: a.wav\nScript\n\n" +
                          "## [chapters/a.s2b]\n\n## B\n\n{rain; wait}\n\nMara: Hi.");
        Write("chapters/a.s2b", $"{Top}{{rain; under; loop}}");
        Problem error = Assert.Single(ScriptParser.Parse(ScriptSource.Load(BookPath)).Problems,
                                      p => p.Message.Contains("forever"));
        Assert.Equal((null, 12), (error.File, error.Line));
        Assert.Contains("the cue on line 4 of chapters/a.s2b loops", error.Message);
    }

    // The GUI turns what it has into audio without going through the files.
    [Fact]
    public void NeverLeavesAChapterOutSilently() {
        CheckResult result = ScriptParser.Parse(
            Encoding.UTF8.GetBytes($"{Header}Mara: Hi.\n\n## [a.s2b]"));
        Assert.Equal(11, Assert.Single(result.Problems).Line);
        Assert.Null(result.Script);
    }

    [Theory]
    [InlineData("Chapter #: The Storm", "The_Storm")]
    [InlineData("# - Rain: a story", "Rain__a_story")]
    [InlineData("The # storms", "The_storms")]
    [InlineData("The Storm", "The_Storm")]
    [InlineData("Chapter #", "Its_a_little_after_midnight_Été")]
    [InlineData("#", "Its_a_little_after_midnight_Été")]
    public void SuggestsANameWithoutTheNumber(string title, string name) {
        string[] words = ["[##title].", "[softly] It's a little; after midnight. Été, then."];
        Assert.Equal(name, ChapterLinks.SuggestName(title, words, _ => false));
        Assert.Equal($"{name}_3",
                     ChapterLinks.SuggestName(title, words, s => s == name || s == $"{name}_2"));
        // There may be nothing in it yet.
        Assert.Equal("Chapter", ChapterLinks.SuggestName("Chapter #", [], _ => false));
    }

    [Fact]
    public void FindsTheScriptOfAChapter() {
        Parse("// ## [chapters/a.s2b]", $"{Top}Mara: Hi.");
        string chapter = Path.Combine(folder, "chapters", "a.s2b");
        Assert.Contains("has no link to it",
            Assert.Throws<InvalidDataException>(() => ChapterLinks.FindScript(chapter)).Message);
        Parse("## [chapters/a.s2b]");
        Assert.Equal(BookPath, ChapterLinks.FindScript(chapter));
    }
}
