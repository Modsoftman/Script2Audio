// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests that the blank lines of a file are kept, and that what is new or has moved gets the ones
// that suit where it is.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Xunit;

public class SpacingTests {
    static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    static ScriptDocument Read(string text) => ScriptDocumentFile.Read(Bytes(text));

    static string Write(ScriptDocument document) {
        return Encoding.UTF8.GetString(ScriptDocumentFile.Write(document));
    }

    [Fact]
    public void AFileKeepsItsBlankLines() {
        string text = "T\n\n\n[tempo=1.1]\n\n\n\nVoices\n// all\n\n[volume=90]\nA: Amina\n" +
                      "\n\n// b\nB: Victor\n// under\n\n\n// alone\n\nC: Nadia\nSOUNDS\n" +
                      "\n\nbell: [harp,\n  C4]\ndoor: [tbd]\n\n\n\nSCRIPT\nA: Hi.\n" +
                      "\n\n/* x\n\n\ny */\n\n## One\n\n\n\nB: Hi.\n\n{bell}\n" +
                      "\n\n### Two\n\nC: Hi.\n\n\n";
        foreach(string file in new[] { text, text.ReplaceLineEndings("\r\n") }) {
            ScriptDocument document = Read(file);
            Assert.Equal(file, Write(document));
            // Undo gives back the same file.
            var history = new ScriptHistory(document, "Start");
            history.Do(() => document.Entries.RemoveAt(2));
            history.Do(() => document.Voices.Insert(1, new VoiceEntry { Text = "D: Tom" }));
            Assert.NotEqual(file, Write(document));
            history.GoTo(0);
            Assert.Equal(file, Write(document));
        }
    }

    // The blank lines around the link are in the script, and the others in the chapter's file.
    [Fact]
    public void AChapterInAFileKeepsItsBlankLines() {
        var files = new Dictionary<string, string> {
            ["s.s2a"] = "T\n\nVoices\n\nA: Amina\n\nScript\n\nA: Hi.\n\n\n\n" +
                        "// c\n## [one.s2b]\n\n\n## Two\n\nA: Bye.\n## [two.s2b]\n## End\n",
            ["one.s2b"] = "## One\n[s.s2a]\n\n\nA: In.\n\n\n\nA: Out.\n\n",
            // These touch, and so does the link to it.
            ["two.s2b"] = "## Three\n[s.s2a]\nA: In.\n{pause 1}\nA: Out.\n",
        };
        string folder = OperatingSystem.IsWindows() ? @"C:\x" : "/x";
        string script = System.IO.Path.Combine(folder, "s.s2a");
        (ScriptDocument document, IReadOnlySet<ChapterFile> unsettled) =
            ScriptDocumentFile.ReadFiles(
                script, path => Bytes(files[System.IO.Path.GetFileName(path)]));
        Assert.Empty(unsettled);
        var written = ScriptDocumentFile.WriteFiles(document, script)
            .ToDictionary(file => file.File?.Path ?? "s.s2a",
                          file => Encoding.UTF8.GetString(file.Contents));
        Assert.Equal(files, written);
    }

    // The ~ is a new line, and each | divides two entries, with none in the file. Both ways of
    // reading a script have to agree, and nothing changes when it is saved.
    [Theory]
    [InlineData("A: a~|{pause 1}~|{pause 2}~|A: b~c~|## X~|{pause 3}~|### Y~|A: d")]
    [InlineData("A: a~// in~b~|// c~{pause 1}~|/* d~~e */~A: f~// g")]
    [InlineData("## X~// x~|A: a~|// c~### Y")]
    [InlineData("{[organ,~  4{ C4 }~]}~|A: a~|{gale: [wind]; under; loop}~|{gale; stop}")]
    [InlineData("{[wind]; under}~|// c~{[wind]}~|A: a")]
    public void WhatCanTouchIsReadApart(string script) {
        string text = "T~~Voices~A: Amina~Sounds~x: [organ,~  C4]~y: [wind]~Script~"
            .Replace('~', '\n') + script.Replace("|", "").Replace('~', '\n') + "\n";
        string[] entries = script.Split("~|").Select(e => e.Replace('~', '\n')).ToArray();
        ScriptDocument document = Read(text);
        Assert.Equal(entries, document.Entries.Select(entry => entry.Text));
        Assert.Equal(text, Write(document));
        CheckResult result = ScriptParser.Parse(Bytes(text));
        Assert.DoesNotContain(result.Problems, problem => problem.Severity == Severity.Error);
        Assert.Equal(entries.Length, result.Script.Blocks.Count);
        // Pasting it does the same.
        var pasted = new ScriptEntry(document, "A: p\n" + string.Join('\n', entries));
        document.Entries.Clear();
        document.Entries.Add(pasted);
        if(entries[0][0] is '{' or '#') {
            document.Split(pasted, addsNames: false);
            Assert.Equal(entries.Prepend("A: p"), document.Entries.Select(entry => entry.Text));
        }
    }

    // What would be read as one entry is kept apart, whatever is deleted, and so is what is new,
    // apart from a cue beside others, even where those are apart.
    [Theory]
    [InlineData("A: a~{pause 1}~A: b", 1, null, "A: a~~A: b")]
    [InlineData("A: a~{pause 1}~A: b", 1, "{pause 2}", "A: a~~{pause 2}~~A: b")]
    [InlineData("A: a~{pause 1}~A: b", 1, "// c", "A: a~~// c~~A: b")]
    [InlineData("{pause 1}~{pause 2}~{pause 3}", 1, "A: n", "{pause 1}~~A: n~~{pause 3}")]
    [InlineData("## X~{pause 2}~### Y", 1, "A: n", "## X~~A: n~~### Y")]
    [InlineData("{pause 1}~{pause 2}", 0, "A: n", "~A: n~~{pause 2}")]
    [InlineData("{pause 1}~~A: a~~{pause 3}", 1, "{pause 2}", "{pause 1}~{pause 2}~~{pause 3}")]
    [InlineData("A: a~~A: b~~{pause 3}", 1, "{pause 2}", "A: a~~{pause 2}~{pause 3}")]
    [InlineData("## X~{pause 2}~### Y", 1, "{pause 1}", "## X~~{pause 1}~~### Y")]
    public void WhatCannotTouchGetsABlankLine(string script, int index, string replacement,
                                              string expected) {
        const string Before = "T\n\nVoices\nA: Amina\n\nScript\n";
        ScriptDocument document = Read(Before + script.Replace('~', '\n') + "\n");
        document.Entries.RemoveAt(index);
        if(replacement is not null) document.Entries.Insert(index, new(document, replacement));
        Assert.Equal(Before + expected.Replace('~', '\n') + "\n", Write(document));
    }

    // "from" is what is moved to "to", or null for a new entry.
    [Theory]
    [InlineData("A: a~B: b", null, 2, "A: a~B: b~N: n")]
    [InlineData("A: a~~B: b~~C: c", null, 3, "A: a~~B: b~~C: c~~N: n")]
    [InlineData("A: a~~B: b~~C: c", null, 0, "N: n~~A: a~~B: b~~C: c")]
    [InlineData("A: a~B: b~~~C: c~D: d", null, 2, "A: a~B: b~N: n~~~C: c~D: d")]
    [InlineData("A: a~B: b~~~C: c~D: d", null, 4, "A: a~B: b~~~C: c~D: d~N: n")]
    [InlineData("A: a~B: b~C: c", 2, 0, "C: c~A: a~B: b")]
    [InlineData("A: a~~B: b~~C: c", 0, 2, "B: b~~C: c~~A: a")]
    // What sets two groups apart stays there when an entry beside it moves away.
    [InlineData("A: a~B: b~~~C: c~D: d~E: e", 1, 3, "A: a~~~C: c~D: d~B: b~E: e")]
    [InlineData("A: a~B: b~~~C: c~D: d~E: e", 2, 0, "C: c~A: a~B: b~~~D: d~E: e")]
    public void AnEntryFitsInWhereItGoes(string voices, int? from, int to, string expected) {
        const string Before = "T\n\nVoices\n\n", After = "\n\n\n\n\nScript\n\n\nA: Hi.\n";
        ScriptDocument document = Read(Before + voices.Replace('~', '\n') + After);
        var entry = new VoiceEntry { Text = "N: n" };
        if(from is int index) {
            entry = document.Voices[index];
            document.Voices.RemoveAt(index);
        }
        document.Voices.Insert(to, entry);
        // The headings keep theirs.
        Assert.Equal(Before + expected.Replace('~', '\n') + After, Write(document));
    }

    [Theory]
    [InlineData(1, 1, "A: a~~~C: c~D: d~~~~E: e")]
    [InlineData(2, 1, "A: a~B: b~~~D: d~~~~E: e")]
    [InlineData(2, 2, "A: a~B: b~~~~E: e")]
    public void GroupsStayApartWhenEntriesAreDeleted(int first, int count, string expected) {
        const string Before = "T\n\nVoices\n\n", After = "\n\nScript\n\nA: Hi.\n";
        ScriptDocument document =
            Read(Before + "A: a\nB: b\n\n\nC: c\nD: d\n\n\n\nE: e" + After);
        for(int i = 0; i < count; i++) document.Voices.RemoveAt(first);
        Assert.Equal(Before + expected.Replace('~', '\n') + After, Write(document));
    }

    // Several that move together keep what is between them, but not what was around them.
    [Fact]
    public void EntriesThatMoveTogetherKeepTheirGaps() {
        const string Before = "T\n\nVoices\n\n", After = "\n\nScript\n\nA: Hi.\n";
        ScriptDocument document = Read(
            Before + "A: a\nB: b\n\n\nC: c\n\nD: d\n\n\n\nE: e\nF: f\nG: g" + After);
        VoiceEntry[] moved = [document.Voices[2], document.Voices[3]];
        foreach(VoiceEntry entry in moved) document.Voices.Remove(entry);
        foreach(VoiceEntry entry in moved) document.Voices.Add(entry);
        Assert.Equal(Before + "A: a\nB: b\n\n\n\nE: e\nF: f\nG: g\nC: c\n\nD: d" + After,
                     Write(document));
    }

    [Theory]
    [InlineData("A: 1~~A: 2~~~~## X~~~A: 3", 1, 3, "A: 1~~~~## X~~~A: 3~~A: 2")]
    [InlineData("A: 1~~A: 2~~~~## X~~~A: 3", 2, 0, "## X~~~A: 1~~A: 2~~A: 3")]
    [InlineData("A: 1~~~~## X~~~A: 3", null, 3, "A: 1~~~~## X~~~A: 3~~~~## N")]
    public void AHeadingKeepsTheSpaceAroundIt(string script, int? from, int to, string expected) {
        const string Before = "T\n\nVoices\n\nA: Amina\n\nScript\n\n";
        ScriptDocument document = Read(Before + script.Replace('~', '\n') + "\n");
        ScriptEntry entry = from is int index ? document.Entries[index] : new(document, "## N");
        document.Entries.Remove(entry);
        document.Entries.Insert(to, entry);
        Assert.Equal(Before + expected.Replace('~', '\n') + "\n", Write(document));
    }

    // Only the blank lines that the user changes are any different, even beside something new, which
    // has a guess for its own, and undo gives back the same file each time.
    [Fact]
    public void TheUserCanChangeTheBlankLines() {
        ScriptDocument document = Read("T\n\nVoices\nA: Amina\n\n\nB: Victor\nScript\n\n\n" +
                                       "A: Hi.\n\n\n\n{x}\n## One\nB: Hi.\n");
        var history = new ScriptHistory(document, "Start");
        history.Do(() => document.Entries.Insert(4, new ScriptEntry(document, "{x; stop}")));
        var texts = new List<string> { Write(document) };
        var blanks = new BlankLines(document);
        void Change(Action change, string old, string now) {
            history.Amend(blanks.Settle);
            Assert.Equal(texts[^1], Write(document));
            history.Do(change);
            Assert.Equal(texts[^1].Replace(old, now), Write(document));
            texts.Add(Write(document));
        }
        BlankGap Above(TextEntry entry) => new(entry);
        Change(() => blanks.SetCount(Above(document.Entries[4]), 0), "Hi.\n\n{x;", "Hi.\n{x;");
        Change(() => blanks.SetCount(new BlankGap(null, "Sounds"), 2), "\nScript", "\n\n\nScript");
        Change(() => blanks.Start(Above(document.Entries[1]), 1, "B: New."),
               "\n\n\n\n{x}", "\n\nB: New.\n\n{x}");
        Change(() => {
            document.Voices[1].Text = "B: Tom";
            blanks.SetCount(Above(document.Entries[1]), 0);
        }, "B: Victor", "B: Tom");
        Change(() => Assert.True(document.SetHeading("Voices", "VOICES")), "Voices", "VOICES");
        Assert.False(document.SetHeading("Voices", "Voice"));
        for(int i = texts.Count - 1; i >= 0; i--) {
            history.GoTo(i + 1);
            Assert.Equal(texts[i], Write(document));
        }
    }
}
