// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for pronunciations: which words are replaced, how the section is read and written, and the
// mistakes that can be in it.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Xunit;

public class PronouncerTests {
    // Returns the pronouncer for "lines", as they are in a file, without any of its checks.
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

    [Fact]
    public void AWordCanBeAnySign() {
        Assert.Equal("a tick and tick", Read("': tick", "&: and").Apply("a ' & ’", null));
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
    public void LeavesOutWhatIsWrong() {
        Pronouncer pronouncer = Read("a: b", "A: c", "d: ...", "e:", ": f", "g: h; language=xx");
        Assert.Equal("b b d e f g", pronouncer.Apply("a A d e f g", "en"));
        var used = new List<string>();
        pronouncer.Apply("a [a] a", "", line => used.Add(line.Replacement));
        Assert.Equal(["b", "b"], used);
        PronouncedWord word = Assert.Single(pronouncer.Find("a: [a] a", "", 2));
        Assert.Equal((7, 1), (word.Start, word.Length));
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

    [Fact]
    public void TheSameWordCanBeListedForEachUse() {
        CheckResult result = ScriptParser.Parse(File(
            "Siobhan: shi-VAWN\nSiobhan: a; match-case\nSiobhan: b; language=fr\nTom: tawm"));
        Assert.Equal(["'Siobhan' is never used in the script.", "'Siobhan' is never used in the " +
                      "script.", "'Tom' is never used in the script."],
                     result.Problems.Select(problem => problem.Message));
        Assert.Equal([9, 11, 12], result.Problems.Select(problem => problem.Line));
        Assert.Equal("Hi, a.", Assert.Single(result.Script.Dialogs).Text);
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

    [Fact]
    public void TheTextAndTheSettingsSayTheSame() {
        var entry = new PronunciationEntry { Word = "US", Replacement = "you ess" };
        (entry.MatchCase, entry.Language) = (true, "en");
        Assert.Equal("US: you ess; match-case; language=en", entry.Text);
        entry.Text = "Us: uhs; other";
        Assert.Equal(("Us", "uhs", false, "", "other"),
                     (entry.Word, entry.Replacement, entry.MatchCase, entry.Language,
                      entry.Unrecognized));
    }

    // The places are in the text of the entry, for the GUI to mark.
    [Fact]
    public void FindsThePlacesInADialog() {
        ScriptDocument document = ScriptDocumentFile.Read(File(
            "Mara: MAH-ra\nchat: shah; language=fr",
            "Mara: [Mara] Hi, Mara. Chat.\n\n{Mara}\n\n## Mara"));
        ScriptEntry entry = document.Entries[0];
        string[] Found() => entry.PronouncedWords.Select(
            word => $"{word.Start} {word.Pronunciation.Replacement}").ToArray();
        Assert.Equal(["17 MAH-ra"], Found());
        document.Voices[0].Language = "fr";
        Assert.Equal(["17 MAH-ra", "23 shah"], Found());
        entry.Language = "en";
        Assert.Single(Found());
        document.Pronunciations[0].Replacement = "";
        Assert.Empty(Found());
        document.Pronunciations[0].Replacement = "mar";
        document.Pronunciations[0].Unrecognized = "x";
        Assert.Empty(Found());
        Assert.All(document.Entries.Skip(1), other => Assert.Empty(other.PronouncedWords));
    }

    [Theory]
    [InlineData("Gull\nRock ", "Gull Rock")]
    [InlineData("Hi, Gull", "Hi, Gull")]
    [InlineData("Mara", null)]
    [InlineData("sad", null)]
    [InlineData("sad] Hi", null)]
    [InlineData("Rock :", null)]
    [InlineData("...", null)]
    [InlineData(", ", null)]
    public void ReadsTheWordThatIsSelected(string selected, string expected) {
        ScriptEntry entry = ScriptDocumentFile.Read(File(
            "a: b", "Mara: [sad] Hi, Gull\nRock : ...")).Entries[0];
        int start = entry.Text.IndexOf(selected);
        Assert.Equal(expected, Pronouncer.ReadWord(entry, start, start + selected.Length));
    }

    [Fact]
    public void NewOnesHaveDifferentWords() {
        var document = new ScriptDocument();
        document.AddPronunciation();
        document.AddPronunciation();
        Assert.Equal(2, document.Pronunciations.Select(p => p.Word).Distinct().Count());
        Assert.Equal("Siobhan:", document.AddPronunciation("Siobhan").Text.Trim());
    }
}
