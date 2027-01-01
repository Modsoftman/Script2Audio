// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for comments without the GUI: what each reader makes of them and on which lines, that
// writing a script keeps every one where it was, and that nothing that is heard or sent changes.

using System.Collections.Generic;
using System.Linq;
using System.Text;
using Xunit;

public class ScriptCommentsTests {
    // The start of a good script. Its 13 lines put the first block on line 14.
    const string Header = "Title\n\nVoices\n\nMara: Nadia\nTom: Victor\n\nSounds\n\n" +
                          "door: door.mp3\n\nScript\n\n";

    // A script with comments everywhere that they can be, of both kinds, alone and touching
    // entries, and with what would mean something elsewhere in them.
    const string Everywhere = """
        // Title? No, line 1 is always the title.
        // About it: {not a cue} [not=options] ## not a heading
        [tempo=1.1]
        // Under the options

        /*
        Voices
        */

        Voices
        // For all the voices:
        [volume=90]

        // Mara is the narrator.
        Mara: Nadia; volume=80
        Tom: Victor
        // Tom's voice is a clone.

        // Alone in Voices

        Sounds

        // Nothing for all the sounds.

        door: door.mp3
        // Old: bell: bell.mp3

        Pronunciations

        // Say it the old way.
        Hello: Hullo

        Script

        // Before the first chapter

        ## One: the start
        // Under the heading

        // Above the dialog
        Mara: [sad] Who's there?
        // Between its lines: [happy] {door}
        Hello?
        // Below the dialog

        /* Commented out:

        {door; under}

        ## Two

        Tom: Me. */

        /*
        // Inside one
        */

        {door}
        // Under the cue

        Tom: Hi. // spoken

        """;

    // Everywhere without its comments, as ScriptParser should see it.
    const string Bare = """
        // Title? No, line 1 is always the title.
        [tempo=1.1]

        Voices
        [volume=90]

        Mara: Nadia; volume=80
        Tom: Victor

        Sounds

        door: door.mp3

        Pronunciations

        Hello: Hullo

        Script

        ## One: the start

        Mara: [sad] Who's there?
        Hello?

        {door}

        Tom: Hi. // spoken
        """;

    static CheckResult Parse(string text) => ScriptParser.Parse(Encoding.UTF8.GetBytes(text));

    static ScriptDocument Read(string text) {
        return ScriptDocumentFile.Read(Encoding.UTF8.GetBytes(text));
    }

    static string Write(ScriptDocument document) {
        return Encoding.UTF8.GetString(ScriptDocumentFile.Write(document));
    }

    // Returns the block without the numbers of its lines, so that blocks from different files can
    // be compared.
    static Block WithoutLines(Block block) => block switch {
        Dialog dialog => dialog with { Line = 0, Character = dialog.Character with { Line = 0 } },
        Cue cue       => cue with { Line = 0, Sound = cue.Sound with { Line = 0 } },
        _             => block with { Line = 0 },
    };

    // Checks that the text has exactly one error, on that line, and that it contains the message.
    static void AssertError(string text, int line, string message) {
        CheckResult result = Parse(text);
        Assert.Null(result.Script);
        Problem error = Assert.Single(result.Problems, p => p.Severity == Severity.Error);
        Assert.Equal((line, true), (error.Line, error.Message.Contains(message)));
    }

    static string[] Check(ScriptDocument document) {
        return ScriptDocumentChecker.Check(document, null).Select(p => p.Message).ToArray();
    }

    [Fact]
    public void TheStrictReaderLeavesThemOut() {
        CheckResult result = Parse(Everywhere);
        Assert.Empty(result.Problems);
        CheckResult bare = Parse(Bare);
        Assert.Equal(bare.Script.Title, result.Script.Title);
        Assert.Equal(bare.Script.Tempo, result.Script.Tempo);
        Assert.Equal(bare.Script.Blocks.Select(WithoutLines),
                     result.Script.Blocks.Select(WithoutLines));
        Assert.Equal(bare.Script.Dialogs.Select(SpeechCache.FileName),
                     result.Script.Dialogs.Select(SpeechCache.FileName));
        Assert.Equal("Who's there? Hullo?", result.Script.Dialogs[0].Text);
        Assert.Equal("Hi. // spoken", result.Script.Dialogs[1].Text);
    }

    [Fact]
    public void OnlyTheStartOfALineMakesAComment() {
        Script script = Parse(Header + "Mara: // hello\n\nTom: https://example.com\n\n{door}")
            .Script;
        Assert.Equal(["// hello", "https://example.com"], script.Dialogs.Select(d => d.Text));
        // A path can have them too.
        Assert.Equal("a/*b*/.mp3", Parse(Header.Replace("door.mp3", "a/*b*/.mp3") +
                                         "{door}\n\nMara: Hi.\n\nTom: Hi.").Script.Sounds[0].Path);
        // So can the title.
        Assert.Equal("/* T */", Parse("/* T */\n\nVoices\n\nA: Amina\n\nScript\n\nA: Hi.")
                                    .Script.Title);
    }

    // A heading that is commented out isn't counted, and a dialog doesn't use its character.
    [Fact]
    public void WhatIsCommentedOutIsNotThere() {
        CheckResult result = Parse(Header + "/*\n## Off\n*/\n\n## On\n\n// Tom: Hi.\n\n" +
                                   "Mara: Chapter [##].\n\n{door}");
        Assert.Equal("Chapter 1.", result.Script.Dialogs[0].Text);
        Problem unused = Assert.Single(result.Problems);
        Assert.Equal((6, "'Tom' is never used in the script."), (unused.Line, unused.Message));
    }

    // A sound plays through a comment, and the dialog after one still interrupts it.
    [Fact]
    public void ACommentChangesNothingThatIsHeard() {
        string with = Header + "{door; under}\n\n// Still looping\n\nMara: Hi.\n\n" +
                      "/*\n{door; stop}\n*/\n\nTom: [delay=-0.5] Hi.\n\n{door; stop}";
        string without = Header + "{door; under}\n\nMara: Hi.\n\nTom: [delay=-0.5] Hi.\n\n" +
                         "{door; stop}";
        Assert.Equal(Parse(without).Script.Blocks.Select(WithoutLines),
                     Parse(with).Script.Blocks.Select(WithoutLines));
    }

    [Theory]
    [InlineData("Mara: Hi.\n\n/* off\nTom: Hi.\n\nTom: Bye.\n\n{door}", 16, "isn't closed")]
    [InlineData("Mara: Hi /* off */\n\n{door}\n\nTom: Hi.", 14, "read out loud")]
    [InlineData("Mara: Hi\n*/ there.\n\n{door}\n\nTom: Hi.", 15, "read out loud")]
    [InlineData("// Mara: Hi\nthere.\n\n{door}\n\nTom: Hi.", 15, "Is the line with its name")]
    public void ReportsMistakesInTheScript(string script, int line, string message) {
        AssertError(Header + script, line, message);
    }

    [Fact]
    public void FilesAreWrittenBackExactly() {
        foreach(string text in new[] { Everywhere, Everywhere.ReplaceLineEndings("\r\n") }) {
            ScriptDocument document = Read(text);
            Assert.Equal(text, Write(document));
            Assert.Equal(text, Write(Read(Write(document))));
        }
    }

    [Fact]
    public void CommentsBelongToWhatTheyTouch() {
        ScriptDocument document = Read(Everywhere);
        Assert.Equal("// Mara is the narrator.\nMara: Nadia; volume=80",
                     document.Voices[0].Text);
        Assert.Equal("Tom: Victor\n// Tom's voice is a clone.", document.Voices[1].Text);
        Assert.True(document.Voices[2].IsComment);
        Assert.Equal("door: door.mp3\n// Old: bell: bell.mp3", document.Sounds[0].Text);
        Assert.Equal("// Say it the old way.\nHello: Hullo", document.Pronunciations[0].Text);
        Assert.Equal(["// Before the first chapter", "## One: the start\n// Under the heading",
                      "// Above the dialog\nMara: [sad] Who's there?\n" +
                      "// Between its lines: [happy] {door}\nHello?\n// Below the dialog"],
                     document.Entries.Take(3).Select(e => e.Text));
        Assert.Equal([true, false, false, true, true, false, false],
                     document.Entries.Select(e => e.IsComment));
        Assert.Equal("Mara: [sad] Who's there?\nHello?", document.Entries[2].Content);
        Assert.Equal(("sad", "Who's there? Hello?"),
                     (document.Entries[2].Mood, document.Entries[2].Words.Replace('\n', ' ')));
        Assert.Equal("{door}\n// Under the cue", document.Entries[5].Text);
        Assert.Equal("Tom: Hi. // spoken", document.Entries[6].Text);
        Assert.Equal("1.1", document.Options.Tempo);
        Assert.Equal("90", document.VoiceOptions.Volume);
        Assert.DoesNotContain(Check(document), m => !m.Contains("file"));
    }

    // In a list, a comment between two entries is about the one below.
    [Fact]
    public void InAListACommentBelongsToTheEntryBelow() {
        ScriptDocument document = Read("T\n\nVoices\n\nMara: Nadia\n// Tom\nTom: Victor\n\n" +
                                       "Script\n\nMara: Hi.\n\nTom: Hi.");
        Assert.Equal(["Mara: Nadia", "// Tom\nTom: Victor"], document.Voices.Select(v => v.Text));
    }

    // A list is written without blank lines, so a comment by itself has them around it.
    [Fact]
    public void ACommentAloneInAListIsWrittenWithBlankLines() {
        ScriptDocument document = Read(Header + "Mara: Hi.\n\nTom: Hi.\n\n{door}");
        document.Voices.Insert(1, new VoiceEntry { Text = "// alone" });
        document.Sounds[0].Text = "door: door.mp3\n// below";
        Assert.Equal("Title\n\nVoices\n\nMara: Nadia\n\n// alone\n\nTom: Victor\n\nSounds\n\n" +
                     "door: door.mp3\n// below\n\nScript\n\nMara: Hi.\n\nTom: Hi.\n\n{door}\n",
                     Write(document));
        Assert.Equal(Write(document), Write(Read(Write(document))));
    }

    [Fact]
    public void ASectionWithOnlyCommentsIsKept() {
        string text = "T\n\nVoices\n\nA: Amina\n\nSounds\n\n// None yet\n\nPronunciations\n\n" +
                      "// None\n\nScript\n\nA: Hi.\n";
        Assert.Equal(text, Write(Read(text)));
    }

    // A file with a /* that isn't closed still has everything after it, and says what is wrong.
    [Fact]
    public void AnUnclosedCommentKeepsWhatComesAfter() {
        string text = Header + "/* off\nTom: Hi.\n\nMara: Bye.\n\n{door}\n";
        ScriptDocument document = Read(text);
        Assert.Equal(["/* off\nTom: Hi.", "Mara: Bye.", "{door}"],
                     document.Entries.Select(e => e.Text));
        Assert.True(document.Entries[0].IsComment);
        Assert.Contains(Check(document), m => m.Contains("isn't closed"));
        Assert.Equal(text, Write(document));
    }

    // Typing a /* only makes a comment of the entry that it is in.
    [Fact]
    public void AnUnclosedCommentThatIsTypedStaysInItsEntry() {
        ScriptDocument document = Read(Header + "Mara: Hi.\n\nTom: Hi.\n\n{door}");
        document.Entries[0].Text = "/* Mara: Hi.";
        Assert.Equal([true, false, false], document.Entries.Select(e => e.IsComment));
        Assert.Contains(Check(document), m => m.Contains("isn't closed"));
        Assert.Equal("Tom", document.Entries[1].Speaker.Name);
    }

    // A comment is never joined to a line of the text when a setting changes.
    [Theory]
    [InlineData("Mood", "happy", "Mara: [happy] Who's there?")]
    [InlineData("Mood", "", "Mara: Who's there?")]
    [InlineData("Speed", "1.2", "Mara: [sad; speed=1.2] Who's there?")]
    [InlineData("Tempo", "1.2", "Mara: [sad; tempo=1.2] Who's there?")]
    [InlineData("Pitch", "2", "Mara: [sad; pitch=2] Who's there?")]
    [InlineData("Volume", "50", "Mara: [sad; volume=50] Who's there?")]
    [InlineData("Language", "fr", "Mara: [sad; language=fr] Who's there?")]
    [InlineData("Delay", "1", "Mara: [sad; delay=1] Who's there?")]
    [InlineData("Pause", "2", "Mara: [sad; pause=2] Who's there?")]
    [InlineData("Take", "2", "Mara: [sad; take=2] Who's there?")]
    public void ChangingASettingKeepsTheComments(string setting, string value, string first) {
        ScriptDocument document = Read(Header + "// above\nMara: [sad] Who's there?\n" +
                                       "// between [happy]\nHello?\n// below\n");
        ScriptEntry dialog = document.Entries[0];
        typeof(ScriptEntry).GetProperty(setting).SetValue(dialog, value);
        Assert.Equal($"// above\n{first}\n// between [happy]\nHello?\n// below", dialog.Text);
        Assert.Equal(value, (string)typeof(ScriptEntry).GetProperty(setting).GetValue(dialog));
    }

    // Words that start under the name stay there, so that a comment between them does too.
    [Fact]
    public void ACommentUnderTheNameStaysThere() {
        ScriptDocument document = Read(Header + "Mara: [sad]\n// note\nHello.\n");
        ScriptEntry dialog = document.Entries[0];
        dialog.Mood = "happy";
        Assert.Equal("Mara: [happy]\n// note\nHello.", dialog.Text);
        dialog.Mood = "";
        Assert.Equal("Mara:\n// note\nHello.", dialog.Text);
        dialog.Speaker = document.Voices[1];
        Assert.Equal("Tom:\n// note\nHello.", dialog.Text);
        dialog.IsMarked = true;
        Assert.Equal("Tom: [#mark]\n// note\nHello.", dialog.Text);
        dialog.Words = "Goodbye.";
        Assert.Contains("// note", dialog.Text);
    }

    [Fact]
    public void ChangingTheOtherEntriesKeepsTheirComments() {
        ScriptDocument document = Read(Everywhere);
        document.Voices[0].Voice = "Amina";
        Assert.Equal("// Mara is the narrator.\nMara: Amina; volume=80", document.Voices[0].Text);
        document.Voices[1].Volume = "70";
        Assert.Equal("Tom: Victor; volume=70\n// Tom's voice is a clone.",
                     document.Voices[1].Text);
        document.Sounds[0].Volume = "60";
        Assert.Equal("door: door.mp3; volume=60\n// Old: bell: bell.mp3",
                     document.Sounds[0].Text);
        document.Pronunciations[0].Replacement = "Hulloo";
        Assert.Equal("// Say it the old way.\nHello: Hulloo", document.Pronunciations[0].Text);
        document.Entries[1].Title = "Uno";
        Assert.Equal("## Uno\n// Under the heading", document.Entries[1].Text);
        document.Entries[5].Cue.Under = true;
        Assert.Equal("{door; under}\n// Under the cue", document.Entries[5].Text);
        document.Options.Volume = "90";
        document.VoiceOptions.Tempo = "1.1";
        document.SoundOptions.Volume = "50";
        string written = Write(document);
        foreach(string line in Everywhere.Split('\n').Where(ScriptComments.IsLineComment)) {
            Assert.Contains(line + "\n", written);
        }
        Assert.Equal(written, Write(Read(written)));
    }

    // Brackets, braces and colons in a comment mean nothing.
    [Fact]
    public void WhatIsInACommentMeansNothing() {
        ScriptDocument document = Read(Header + "// Tom: [happy] {door}\nMara: Hi.\n");
        ScriptEntry dialog = document.Entries[0];
        Assert.Equal(("Mara", "", "Hi."), (dialog.Speaker.Name, dialog.Mood, dialog.Words));
        Assert.Null(document.StartCue(Read(Header + "// a {").Entries[0], 4));
        var comment = new ScriptEntry(document, "// ##");
        Assert.False(ScriptDocument.StartsDivision(comment, 5));
        Assert.True(ScriptDocument.StartsDivision(new ScriptEntry(document, "a\n##"), 4));
        Assert.Empty(ScriptCompletion.Find(document, "// Ma", 5));
        Assert.Empty(ScriptCompletion.Find(document, "// a\nMa", 7));
    }

    // Split never divides a /* */, nor separates a comment from what it touches, nor gives one a
    // name.
    [Fact]
    public void SplittingKeepsTheComments() {
        ScriptDocument document = Read(Header + "Mara: Hi.\n");
        ScriptEntry dialog = document.Entries[0];
        dialog.Text = "Mara: Hi.\n\n/* a\n\nb */\n\n// alone\n\n// note\nthere.";
        Assert.True(ScriptDocument.CanSplit(dialog));
        document.Split(dialog);
        Assert.Equal(["Mara: Hi.", "/* a\n\nb */", "// alone", "// note\nMara: there."],
                     document.Entries.Select(e => e.Text));
        VoiceEntry voices = document.Voices[0];
        voices.Text = "Mara: Nadia\n// Tom\nTom: Victor\n// after";
        document.Split(voices);
        Assert.Equal(["Mara: Nadia", "// Tom\nTom: Victor\n// after", "Tom: Victor"],
                     document.Voices.Select(v => v.Text));
        // A new line after a cue or a heading starts another entry, unless it is a comment.
        foreach(string text in new[] { "{door}", "## Two" }) {
            ScriptEntry entry = new(document, text);
            document.Entries.Insert(0, entry);
            entry.Text += "\n// under";
            Assert.False(ScriptDocument.CanSplit(entry));
            entry.Text += "\n";
            document.Split(entry);
            Assert.Equal([text + "\n// under", ""], document.Entries.Take(2).Select(e => e.Text));
        }
    }

    // The dialogs and cues keep the character and the sound when a comment is divided from it, or
    // attached to it again, and a chapter keeps its file.
    [Fact]
    public void ACommentNeverTakesTheNameThatTheScriptUses() {
        ScriptDocument document = Read(Header + "Mara: Hi.\n\n{door; under}\n\n## One\n");
        string[] script = document.Entries.Select(e => e.Text).ToArray();
        document.MoveToFile(document.Entries[2], "one.s2b");
        foreach(TextEntry entry in new TextEntry[] {
            document.Voices[0], document.Sounds[0], document.Entries[2],
        }) {
            string text = entry.Text;
            System.Collections.IList list = document.ListOf(entry);
            int index = list.IndexOf(entry);
            entry.Text = "// note\n\n" + text;
            document.Split(entry);
            Assert.Same(entry, list[index + 1]);
            Assert.Equal(text, entry.Text);
            Assert.Equal(script, document.Entries.Where(e => !e.IsComment).Select(e => e.Text));
            if(entry is ScriptEntry) continue;

            var joined = document.JoinComment((TextEntry)list[index], entry);
            Assert.Equal((entry, 8), joined);
            Assert.Equal("// note\n" + text, entry.Text);
            // A / that is all there is left of a comment isn't the name.
            entry.Text = "/\n" + text;
            document.Split(entry);
            Assert.Equal(text, entry.Text);
            Assert.Equal(script, document.Entries.Select(e => e.Text));
        }
        Assert.True(document.Entries[^1].IsLinked);
    }

    // The | is the cursor. What is null does what the key always does.
    [Theory]
    [InlineData("Enter", "// a|\ndoor: x.mp3", "// a\n// |\ndoor: x.mp3")]
    [InlineData("Enter", "//a |b\ndoor: x.mp3", "//a\n// |b\ndoor: x.mp3")]
    [InlineData("Enter", "door: x.mp3\n// a|", "door: x.mp3\n// a\n// |")]
    [InlineData("Enter", "// a\n|door: x.mp3", null)]
    [InlineData("Enter", "/* a| */\ndoor: x.mp3", "/* a\n| */\ndoor: x.mp3")]
    [InlineData("Enter", "/* a */|\ndoor: x.mp3", "/* a */\n|door: x.mp3")]
    [InlineData("Enter", "/* a */|", null)]
    [InlineData("/", "/|door: x.mp3", "//|\ndoor: x.mp3")]
    [InlineData("/", "// a\n/|door: [organ\n  { C4 }]", "// a\n//|\ndoor: [organ\n  { C4 }]")]
    [InlineData("/", "door: [organ\n  /|{ C4 }]", null)]
    [InlineData("/", "|door: x.mp3", null)]
    [InlineData("/", "/* a *| */\ndoor: x.mp3", "/* a */|\ndoor: x.mp3")]
    [InlineData("*", "/|", "/*| */")]
    [InlineData("*", "/|door: x.mp3", "/*| */\ndoor: x.mp3")]
    [InlineData("*", "door: a/|", null)]
    [InlineData("*", "/* a| */", null)]
    [InlineData("b", "/* a */|\ndoor: x.mp3", "/* a b| */\ndoor: x.mp3")]
    [InlineData("b", "/* a */|", "/* a */\nb|")]
    [InlineData("Back", "// a\n// |\ndoor: x.mp3", "// a|\ndoor: x.mp3")]
    [InlineData("Back", "//|\ndoor: x.mp3", "|door: x.mp3")]
    [InlineData("Back", "// a\n// |", "// a\n|")]
    [InlineData("Back", "/* a */\n// |", "/* a */\n|")]
    [InlineData("Back", "// a\n// |door: x.mp3", "// a\n|door: x.mp3")]
    [InlineData("Back", "// a\n// |b\ndoor: x.mp3", null)]
    [InlineData("Back", "// a|\ndoor: x.mp3", null)]
    [InlineData("Back", "/*| */\ndoor: x.mp3", "|door: x.mp3")]
    [InlineData("Back", "/* a */|\ndoor: x.mp3", "/* a| */\ndoor: x.mp3")]
    public void TypingACommentLeavesTheRestOfTheEntryAlone(string key, string text,
                                                           string expected) {
        ScriptDocument document = Read(Header + "{door}\n");
        SoundEntry sound = document.Sounds[0];
        int position = text.IndexOf('|');
        sound.Text = text.Remove(position, 1);
        (string Text, int Position)? typed = key switch {
            "Enter" => CommentTyping.Enter(sound, position),
            "Back"  => CommentTyping.Backspace(sound, position),
            _       => CommentTyping.Type(document, sound, position, key),
        };
        Assert.Equal(expected, typed?.Text.Insert(typed.Value.Position, "|"));
    }

    // The | is before what is deleted.
    [Theory]
    [InlineData("// a|\ndoor: x.mp3", true)]
    [InlineData("/|/ a: b\ndoor: x.mp3", true)]
    [InlineData("/* a *|/\ndoor: x.mp3", true)]
    [InlineData("/|* a\nb: c */\ndoor: x.mp3", true)]
    [InlineData("// |a\ndoor: x.mp3", false)]
    [InlineData("// a|\n// b\ndoor: x.mp3", false)]
    [InlineData("// a\n|door: x.mp3", false)]
    public void DeletingInACommentCannotLoseTheName(string text, bool isStopped) {
        ScriptDocument document = Read(Header + "{door}\n");
        SoundEntry sound = document.Sounds[0];
        int position = text.IndexOf('|');
        sound.Text = text.Remove(position, 1);
        Assert.Equal(isStopped, CommentTyping.BreaksName(document, sound, position));
    }

    // A /* */ can touch anything that a // can, with blank lines and headings in it too, and is
    // written back as it was.
    [Fact]
    public void ABlockCanBePartOfAnEntry() {
        string text = "T\n/* o */\n[tempo=1.1]\n\nVoices\n\n/* m\n\nSounds */\nMara: Nadia\n" +
                      "Tom: Victor\n/* t */\n\nSounds\n\n/* b */\nbell: [harp,\n/* n\n\n] */\n" +
                      "  C4]\n\nScript\n\n/* h\n\n## No */\n## One\n/* u */\n\n" +
                      "Mara: Hi\n/* x\n\nTom: No. */\nthere.\n/* y */\n\n" +
                      "/* c */\n{bell}\n\nTom: Bye.\n";
        CheckResult result = Parse(text);
        Assert.Empty(result.Problems);
        Assert.Equal(["Hi there.", "Bye."], result.Script.Dialogs.Select(d => d.Text));
        ScriptDocument document = Read(text);
        Assert.Equal(text, Write(document));
        Assert.Equal((2, 1, 4),
                     (document.Voices.Count, document.Sounds.Count, document.Entries.Count));
        Assert.Empty(Check(document));
        foreach(TextEntry entry in document.Page) Assert.False(ScriptDocument.CanSplit(entry));
        ScriptEntry dialog = document.Entries[1];
        dialog.Mood = "sad";
        Assert.Equal("Mara: [sad] Hi\n/* x\n\nTom: No. */\nthere.\n/* y */", dialog.Text);
        document.ToggleComment(dialog);
        Assert.False(ScriptDocument.CanSplit(dialog));
        document.ToggleComment(dialog);
        Assert.Equal("Mara: [sad] Hi\n/* x\n\nTom: No. */\nthere.\n/* y */", dialog.Text);
    }

    // Joining after a split gives back the same text.
    [Fact]
    public void JoiningKeepsTheComments() {
        ScriptDocument document = Read(Header + "Mara: Hi.\n\n// note\nMara: there.\n");
        Assert.Equal("// note\nthere.", ScriptDocument.TextToJoin(document.Entries[0],
                                                                  document.Entries[1]));
    }

    // Commenting out and back gives back exactly what there was, for every kind of entry.
    [Theory]
    [InlineData(0, "Mara: [sad] Hi.")]
    [InlineData(0, "// above\nMara: [sad] Hi.\n// between\nthere.\n// below")]
    [InlineData(0, "{door; under}")]
    [InlineData(0, "{door}\n// under")]
    [InlineData(0, "## One")]
    [InlineData(0, "## One\n// under")]
    [InlineData(1, "Tom: Victor; volume=80")]
    [InlineData(1, "// a clone\nTom: Victor")]
    [InlineData(2, "bell: bell.mp3")]
    [InlineData(2, "bell: bell.mp3\n// old")]
    [InlineData(3, "Mara: Mah-ra")]
    [InlineData(3, "// the old way\nMara: Mah-ra")]
    public void CommentingOutTwiceGivesBackTheEntry(int list, string text) {
        ScriptDocument document = Read(Header + "Mara: Hi.\n\n{door}\n\nTom: Hi.\n");
        TextEntry entry = list switch {
            0 => new ScriptEntry(document, text),
            1 => new VoiceEntry { Text = text },
            2 => new SoundEntry { Text = text },
            _ => new PronunciationEntry { Text = text },
        };
        ((System.Collections.IList)(list switch {
            0 => document.Entries,
            1 => document.Voices,
            2 => document.Sounds,
            _ => (System.Collections.IList)document.Pronunciations,
        })).Add(entry);
        string before = Write(document);
        var history = new ScriptHistory(document, "Start");

        history.Do(() => document.ToggleComment(entry));
        Assert.True(entry.IsComment);
        Assert.All(entry.Text.Split('\n'), line => Assert.StartsWith("// ", line));
        string commented = Write(document);
        Assert.Equal(commented, Write(Read(commented)));
        Assert.True(ScriptParser.Parse(ScriptDocumentFile.Write(document)).Script is not null);

        history.Do(() => document.ToggleComment(entry));
        Assert.Equal(text, entry.Text);
        Assert.Equal(before, Write(document));
        history.GoTo(history.Index - 1);
        Assert.Equal(commented, Write(document));
        history.GoTo(history.Index - 1);
        Assert.Equal(before, Write(document));
    }

    // Uncommenting a /* */ makes entries of what was in it, as a file would have them.
    [Fact]
    public void UncommentingABlockMakesItsEntries() {
        ScriptDocument document = Read(Header + "Mara: Hi.\n\n/* {door}\n\n## Two\n\n" +
                                       "Tom: Me.\nAgain. */\n");
        IReadOnlyList<TextEntry> became = document.ToggleComment(document.Entries[1]);
        Assert.Equal(["{door}", "## Two", "Tom: Me.\nAgain."], became.Select(e => e.Text));
        Assert.Same(document.Entries[1], became[0]);
        Assert.Equal(4, document.Entries.Count);
        Assert.DoesNotContain(Check(document), m => !m.Contains("file"));
    }

    // A dialog by itself is sent and kept just as it would be without its comments.
    [Fact]
    public void ADialogIsSentWithoutItsComments() {
        ScriptDocument with = Read(Header + "// above\nMara: [sad] Who's\n// between\nthere?\n" +
                                   "// below");
        ScriptDocument without = Read(Header + "Mara: [sad] Who's\nthere?");
        Dialog dialog = DialogSampler.ReadDialog(with.Entries[0]);
        Assert.Equal("Who's there?", dialog.Text);
        Assert.Equal(SpeechCache.FileName(DialogSampler.ReadDialog(without.Entries[0])),
                     SpeechCache.FileName(dialog));
        Assert.Empty(DialogSampler.ReadDialog(Read(Header + "// Hi").Entries[0])?.Text ?? "");
    }

    [Fact]
    public void ACommentEditKeepsItsLayoutAndTheUsedSound() {
        const string note = "  /*  \n   | Hold until the cue. |  \n\t\n   */ ";
        string script = Header.Replace("door: door.mp3", note + "\ndoor: door.mp3") + "{door}\n";
        ScriptDocument document = Read(script);
        SoundEntry sound = document.Sounds.Single();
        var comment = Assert.Single(CommentText.Find(sound.Text));
        Assert.Equal(note, comment.Read(sound));
        Assert.Equal(script, Write(document));

        Assert.False(comment.Replace(sound, "/* Incomplete"));
        Assert.False(comment.Replace(sound, "// A note\nbell: bell.mp3"));
        Assert.Equal(script, Write(document));
        Assert.True(comment.Replace(sound, "  // Wait for the cue.  \n  //"));
        Assert.Same(sound, document.Entries.Single().Cue.Sound);
        Assert.Equal("door: door.mp3", sound.Content);
        Assert.Equal(Write(document), Write(Read(Write(document))));
    }

    [Fact]
    public void ClosingAndOpeningACommentGapKeepsTheUsedSoundAndOtherGaps() {
        const string note = "// Close to the door.";
        string script = Header.Replace("door: door.mp3", note + "\n\n\n\ndoor: door.mp3") +
                        "{door}\n";
        ScriptDocument document = Read(script);
        SoundEntry sound = document.Sounds.Single(entry => !entry.IsComment);
        TextEntry standalone = document.Page.Single(entry => entry.IsComment);
        var lines = new BlankLines(document);
        var history = new ScriptHistory(document, "Start");
        CommentText comment = Assert.Single(CommentText.Find(standalone.Text));

        history.Do(() => lines.SetAround(standalone, comment, above: false, 0));
        Assert.Same(sound, document.Entries.Single().Cue.Sound);
        Assert.Equal(note + "\ndoor: door.mp3", sound.Text);
        Assert.Equal(script.Replace(note + "\n\n\n\n", note + "\n"), Write(document));
        history.GoTo(history.Index - 1);
        Assert.Equal(script, Write(document));
        history.GoTo(history.Index + 1);
        lines.Renew();

        comment = Assert.Single(CommentText.Find(sound.Text));
        history.Do(() => lines.SetAround(sound, comment, above: false, 3));
        Assert.Same(sound, document.Entries.Single().Cue.Sound);
        Assert.Equal(script, Write(document));
    }

    [Fact]
    public void ACommentTouchingTwoCuesBelongsToTheLowerCue() {
        const string note = "  // Leave a beat.";
        const string firstCue = "{door}";
        const string secondCue = "{door; delay=1}";
        string script = Header + firstCue + "\n\n" + note + "\n\n" + secondCue + "\n";
        ScriptDocument document = Read(script);
        ScriptEntry first = document.Entries[0], second = document.Entries[2];
        ScriptEntry standalone = document.Entries[1];
        var gaps = new BlankLines(document);

        var comment = Assert.Single(CommentText.Find(standalone.Text));
        Assert.Equal((first, firstCue.Length + 1), gaps.SetAround(standalone, comment, true, 0));
        Assert.Equal(Header + firstCue + "\n" + note + "\n\n" + secondCue + "\n",
                     Write(document));

        comment = Assert.Single(CommentText.Find(first.Text));
        Assert.Equal((second, 0), gaps.SetAround(first, comment, false, 0));
        Assert.Equal(firstCue, first.Text);
        Assert.Equal(note + "\n" + secondCue, second.Text);
        Assert.Equal(document.Entries.Select(entry => entry.Text),
                     Read(Write(document)).Entries.Select(entry => entry.Text));
    }

    [Fact]
    public void MovingACommentKeepsTheUsedSoundAndWhatStandsAlone() {
        const string note = "// Close to the door.";
        ScriptDocument document = Read(Header.Replace(
            "door: door.mp3", "// Alone.\n\n" + note + "\ndoor: door.mp3") + "{door}\n");
        SoundEntry sound = document.Entries.Single().Cue.Sound;
        TextEntry Move(TextEntry entry, int direction) {
            CommentText comment = Assert.Single(CommentText.Find(entry.Text));
            TextEntry moved = new BlankLines(document).MoveComment(entry, comment, direction).Entry;
            Assert.Same(sound, document.Entries.Single().Cue.Sound);
            Assert.Equal("door: door.mp3", sound.Content);
            Assert.Equal(document.Page.Where(row => row.Text != "").Select(row => row.Text),
                         Read(Write(document)).Page.Where(row => row.Text != "")
                                              .Select(row => row.Text));
            return moved;
        }
        Assert.Same(sound, Move(sound, 1));
        Assert.Equal("door: door.mp3\n" + note, sound.Text);
        TextEntry alone = Move(document.Page.First(row => row.IsComment), 1);
        Assert.Equal("// Alone.", alone.Text);
        Assert.Equal("door: door.mp3\n" + note, sound.Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARecipeCommentEditKeepsTheSoundAndSurvivesSaving(bool inline) {
        const string oldRecipe = "[weather, t=60\n  rain:4\n  // Wait here.\n  wind:4]";
        const string newRecipe =
            "[weather, t=60\n  rain:4\n  /* Hold\n     for the wind. */\n  wind:4]";
        string script = inline ? Header + "{" + oldRecipe + "; under}\n"
            : Header.Replace("door.mp3", oldRecipe) + "{door}\n";
        ScriptDocument document = Read(script);
        TextEntry entry = inline ? document.Entries.Single() : document.Sounds.Single();
        Assert.Equal(oldRecipe, entry.SourceText);
        Assert.Equal((0, 0), document.WrapComments((_, _) => true));
        entry.SourceText = newRecipe;
        Assert.Equal(newRecipe, entry.SourceText);
        string saved = Write(document);
        Assert.Equal(script.Replace(oldRecipe, newRecipe), saved);
        Assert.Equal(saved, Write(Read(saved)));
        Assert.Equal(Parse(script).Script.Blocks.Select(WithoutLines),
                     Parse(saved).Script.Blocks.Select(WithoutLines));
    }

    [Fact]
    public void BulkWrapReflowsBothEndsOfASoundAndLeavesItsRecipeAlone() {
        const string recipe = "door: [weather, t=60\n  rain:4\n  // Wait for the wind.\n  wind:4]";
        const string above = "// Timing: Leave a moment after the first line.";
        const string below = "// Playback: Keep the sound under the conversation.";
        const string disabled = "// Old door: sounds/door.wav\n// A version to keep.";
        string script = Header.Replace("door: door.mp3", $"{above}\n{recipe}\n{below}") +
                        "{door}\n";
        script = script.Replace("\n\nScript", $"\n\n{disabled}\nbackup: backup.wav\n\nScript");
        ScriptDocument document = Read(script);
        SoundEntry sound = document.Entries.Single().Cue.Sound;
        string path = sound.Path;

        Assert.Equal((2, 1), document.WrapComments((_, line) => line.Length <= 28));
        string wrapped = Write(document);
        Assert.Contains("// Timing: Leave a moment\n// after the first line.", wrapped);
        Assert.Contains("// Playback: Keep the sound\n// under the conversation.", wrapped);
        Assert.Contains(recipe, wrapped);
        Assert.Contains(disabled, wrapped);
        Assert.Same(sound, document.Entries.Single().Cue.Sound);
        Assert.Equal(path, sound.Path);
        Assert.Equal(wrapped, Write(Read(wrapped)));
    }

    [Fact]
    public void BulkWrapKeepsDisabledScriptAndDeliberateLayoutIntact() {
        const string prose = "// The door opens slowly.\n// A shadow crosses the floor.\n";
        const string disabled = "// Stop here.\n// {door}\n// Mara: Wait for me.\n";
        const string columns = "//   Name   Time\n//   Door   Later\n";
        const string notes = "// C4 E4 G4 C5\n";
        const string continuation = "Mara: A long line.\n// Skip these words for now.\nCarry on.\n";
        string script = Header + prose + "\n" + disabled + "\n" + columns + "\n" + notes +
                        "\n" + continuation;
        ScriptDocument document = Read(script);
        Assert.Equal((1, 4), document.WrapComments((_, line) => line.Length <= 72));
        const string wrapped = "// The door opens slowly. A shadow crosses the floor.\n";
        Assert.Equal(script.Replace(prose, wrapped), Write(document));
    }
}
