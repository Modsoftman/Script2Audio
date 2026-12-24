// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for pronunciations: which words are replaced, how the section is read and written, and the
// mistakes that can be in it.

using System;
using System.Linq;
using System.Text;
using Xunit;

public class PronouncerTests {
    // Returns the pronouncer for lines that are as in a file, without any of its checks.
    static Pronouncer Read(params string[] lines) {
        return new Pronouncer(lines.Select(line => new PronunciationEntry { Text = line })
                                   .Select(entry => entry.Pronunciation));
    }

    static byte[] File(string pronunciations, string dialogs = "Mara: Hi, Siobhan.") {
        return Encoding.UTF8.GetBytes($"T\n\nVoices\n\nMara: Nadia\n\nPronunciations\n\n" +
                                      $"{pronunciations}\n\nScript\n\n{dialogs}\n");
    }

    [Theory]
    [InlineData("Hi, Siobhan.", "Hi, shi-VAWN.")]
    [InlineData("Siobhan's SIOBHAN’S siobhan", "shi-VAWN's shi-VAWN’S shi-VAWN")]
    [InlineData("Siobhans MacSiobhan Siobhan_1", "Siobhans MacSiobhan Siobhan_1")]
    [InlineData("a well-Siobhan-ish", "a well-shi-VAWN-ish")]
    [InlineData("[siobhan] Hi [Siobhan] [#mark Siobhan]", "[siobhan] Hi [Siobhan] [#mark Siobhan]")]
    [InlineData("the Gull\nRock, gull   rock", "the gull rawk, gull rawk")]
    [InlineData("Gull [sad] Rock", "gel [sad] Rock")]
    [InlineData("O'Neil and O’Neil", "oh neel and oh neel")]
    [InlineData("C++ isn't C", "see plus plus isn't C")]
    [InlineData("Us in the US.", "Us in the you ess.")]
    [InlineData("私は東京です", "私はトーキョーです")]
    [InlineData("서울에서", "서 울에서")]
    public void ReplacesWholeWords(string text, string expected) {
        Pronouncer pronouncer = Read(
            "Siobhan: shi-VAWN", "Gull: gel", "Gull Rock: gull rawk", "O'Neil: oh neel",
            "C++: see plus plus", "US: you ess; match-case", "東京: トーキョー", "서울: 서 울");
        Assert.Equal(expected, pronouncer.Apply(text, null));
    }

    // The order of the lines makes no difference to any of this.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheClosestLineIsUsed(bool isReversed) {
        string[] lines = [
            "one: two", "two: three", "one two: four", "polish: a", "Polish: b; match-case",
            "polish: c; language=DE", "chat: shah; language=fr",
        ];
        if(isReversed) lines = lines.Reverse().ToArray();
        Pronouncer pronouncer = Read(lines);
        // What is put in isn't replaced again.
        Assert.Equal("four four", pronouncer.Apply("one two one two", ""));
        Assert.Equal("two, three, four", pronouncer.Apply("one, two, one two", ""));
        Assert.Equal("a b", pronouncer.Apply("polish Polish", "en"));
        Assert.Equal("c c", pronouncer.Apply("polish Polish", " de "));
        Assert.Equal("chat", pronouncer.Apply("chat", null));
        Assert.Equal("chat", pronouncer.Apply("chat", "en"));
        Assert.Equal("shah", pronouncer.Apply("chat", "FR"));
    }

    [Fact]
    public void OnlyChangesWhatIsSpoken() {
        CheckResult result = ScriptParser.Parse(Encoding.UTF8.GetBytes(
            "T\n\nVoices\n\nMara: Nadia [mara]\nTom: Victor; language=fr\n\nSounds\n\n" +
            "mara: a.mp3\n\nPronunciations\n\nMara: MAH-ra\nchat: shah; language=fr\n\nScript\n\n" +
            "## For Mara\n\nMara: Mara, [##title]. [mara] Chat.\n\n{mara}\n\nTom: Chat.\n\n" +
            "Mara: [language=FR] Chat.\n\nTom: [language=en] Chat."));
        Assert.Empty(result.Problems);
        Assert.Equal(["[mara] MAH-ra, For MAH-ra. [mara] Chat.", "shah.", "[mara] shah.", "Chat."],
                     result.Script.Dialogs.Select(d => d.RequestText));
        Assert.Equal([null, "fr", "fr", "en"],
                     result.Script.Dialogs.Select(d => d.Language is "" ? null : d.Language));
        Assert.Equal("For Mara", result.Script.Blocks.OfType<Division>().Single().Title);
    }

    [Theory]
    [InlineData("Siobhan", "Expected 'word or phrase")]
    [InlineData("Siobhan:", "It has no pronunciation")]
    [InlineData("Siobhan: language=fr", "It has no pronunciation")]
    [InlineData("Siobhan: ...", "has nothing to say")]
    [InlineData(": shi-VAWN", "It needs a word")]
    [InlineData("Siobhan [sad]: shi-VAWN", "can't contain '['")]
    [InlineData("Siobhan: shi {VAWN", "can't contain '{'")]
    [InlineData("Siobhan: shi-VAWN;", "semicolon with no option")]
    [InlineData("Siobhan: shi-VAWN; speed=2", "'speed=2' isn't an option")]
    [InlineData("Siobhan: shi-VAWN; match-case=1", "isn't an option")]
    [InlineData("Siobhan: shi-VAWN; match-case; match-case", "more than once")]
    [InlineData("Siobhan: shi-VAWN; language=xx", "The language must be one of")]
    [InlineData("Siobhan: shi-VAWN\nSIOBHAN: chi-vonne", "already listed on line 9", 10)]
    [InlineData("Siobhan: shi-VAWN\n\nSounds", "out of order", 11)]
    public void ReportsMistakes(string pronunciations, string message, int line = 9) {
        byte[] file = File(pronunciations);
        CheckResult result = ScriptParser.Parse(file);
        Assert.Null(result.Script);
        Problem error = Assert.Single(result.Problems, p => p.Severity == Severity.Error);
        Assert.Equal(line, error.Line);
        Assert.Contains(message, error.Message);

        // The GUI finds the same ones, unless it reads the file as something else.
        ScriptDocument document = ScriptDocumentFile.Read(file);
        bool isTidied = pronunciations.EndsWith(';') || pronunciations.EndsWith("Sounds") ||
                        message == "more than once";
        Assert.Equal(isTidied, !ScriptDocumentChecker.Check(document, null)
            .Any(problem => problem.Item is PronunciationEntry));
    }

    // TaskAGI's limit is for what it is sent.
    [Fact]
    public void TheLimitIsForWhatIsSent() {
        string words = string.Join(' ', Enumerable.Repeat("ab", 600));
        Assert.NotNull(ScriptParser.Parse(File("c: d", $"Mara: {words}")).Script);
        Assert.Contains(ScriptParser.Parse(File("ab: abcdef", $"Mara: {words}")).Problems,
                        problem => problem.Message.Contains("The limit is"));
    }

    [Theory]
    [InlineData("Siobhan: shi-VAWN")]
    [InlineData("Gull Rock: gull rawk: the island; match-case; language=fr; other=3")]
    [InlineData("Siobhan:\n: shi\nSiobhan: a, b; language=xx\nsiobhan: a, b; language=xx")]
    [InlineData("[tempo=2]:")]
    public void WritesTheSectionBackUnchanged(string pronunciations) {
        byte[] file = File(pronunciations);
        ScriptDocument document = ScriptDocumentFile.Read(file);
        Assert.Equal(pronunciations.Split('\n').Length, document.Pronunciations.Count);
        Assert.Equal(Encoding.UTF8.GetString(file),
                     Encoding.UTF8.GetString(ScriptDocumentFile.Write(document)));
        document.Pronunciations.Clear();
        Assert.DoesNotContain("Pronunciations",
                              Encoding.UTF8.GetString(ScriptDocumentFile.Write(document)));
    }
}
