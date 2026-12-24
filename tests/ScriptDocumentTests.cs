// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for editing scripts without the GUI: reading and writing the whole format, choosing
// default voices, and checking what the user types.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

public class ScriptDocumentTests {
    // The start of a good script, before its first dialog.
    const string Header =
        "Title\n\nVoices\n\nMara: Nadia\n\nSounds\n\ndoor: a.mp3\n\nScript\n\n";

    static ScriptDocument Read(string text) {
        return ScriptDocumentFile.Read(Encoding.UTF8.GetBytes(text));
    }

    static string Write(ScriptDocument document) {
        return Encoding.UTF8.GetString(ScriptDocumentFile.Write(document));
    }

    [Fact]
    public void WritesTheExampleBackUnchanged() {
        byte[] file = File.ReadAllBytes(
            Path.Combine(AppContext.BaseDirectory, "example_script.s2a"));
        ScriptDocument document = ScriptDocumentFile.Read(file);
        Assert.Equal(file, ScriptDocumentFile.Write(document));
    }

    // Each ^ is a place where a vocal sound can go, and there are no others.
    [Theory]
    [InlineData("Mara:^ ^Well,^ ^no.^")]
    [InlineData("Mara: [sad; speed=0.9]^ ^No^ ^[quietly]^ ^way.^")]
    [InlineData("Mara: No [pause=1]^ ^way.^")]
    [InlineData("Mara:^ ^No^\n// Not here\n^way.^")]
    [InlineData("{door}")]
    [InlineData("Nobody says this.")]
    public void PutsAVocalSoundAmongTheWords(string marked) {
        string text = marked.Replace("^", "");
        ScriptEntry entry = Read(Header + text + "\n").Entries[0];
        int[] places = Enumerable.Range(0, text.Length + 1).Where(entry.CanInsertSound).ToArray();
        string found = text;
        foreach(int place in places.Reverse()) found = found.Insert(place, "^");
        Assert.Equal(marked, found);

        // Wherever it goes, the script can still be read, and TaskAGI is sent the sound.
        foreach(int place in places) {
            ScriptDocument document = Read(Header + text + "\n");
            document.Entries[0].InsertSound("gasp", place);
            CheckResult result = ScriptParser.Parse(ScriptDocumentFile.Write(document));
            Dialog dialog = result.Script.Dialogs.Single();
            Assert.Contains("[gasp]", $"[{dialog.Mood}] {dialog.Text}");
        }
    }

    // The section is written before Voices, wherever it was, and keeps what it doesn't know.
    [Fact]
    public void ReadsAndWritesTheMetadata() {
        ScriptDocument document = Read(
            "Title\n[tempo=1.1]\n\nMetadata\n\nAuthor: Zoé; and others\nWriter: Me\nYear\n\n" +
            "Voices\nMara: Nadia\n\nScript\n\nMara: Hi.\n");
        Assert.Equal([("Author", "Zoé; and others"), ("Writer", "Me"), ("Year", "")],
                     document.Metadata.Select(entry => (entry.Field, entry.Value)));
        Assert.Equal("Title\n[tempo=1.1]\n\nMetadata\n\nAuthor: Zoé; and others\nWriter: Me\n" +
                     "Year:\n\nVoices\n\nMara: Nadia\n\nScript\n\nMara: Hi.\n", Write(document));

        // A comment is kept where it is, and isn't a field.
        string commented = "Title\n\nMetadata\n\n// Who made it\nAuthor: Zoé\n\n// To do\n\n" +
                           "Voices\n\nMara: Nadia\n\nScript\n\nMara: Hi.\n";
        ScriptDocument withComments = Read(commented);
        Assert.Equal(commented, Write(withComments));
        Assert.Equal(new BookMetadata { Author = "Zoé" }, withComments.FindBookMetadata(null));
        Assert.Empty(ScriptDocumentChecker.Check(withComments, null));

        MetadataEntry author = document.Metadata[0];
        author.Field = "Narrator";
        Assert.Equal("Narrator: Zoé; and others", author.Text);
        author.Text = "Narrator:  The Cast ";
        Assert.Equal("The Cast", author.Value);
        Assert.Equal(new BookMetadata { Narrator = "The Cast" }, document.FindBookMetadata(null));

        // A new one is empty, for the field to be chosen.
        Assert.Equal("", document.AddMetadata().Text);
        Assert.DoesNotContain("Metadata",
                              Write(Read("Title\nVoices\nMara: Nadia\nScript\nMara: Hi.")));
    }

    [Fact]
    public void ChecksTheMetadata() {
        ScriptDocument document = Read("Title\nMetadata\nAuthor: Me\nAuthor: You\nYear: soon\n" +
                                       "Writer: Me\nCover: none.jpg\nGenre\n: Me\n" +
                                       "Voices\nMara: Nadia\nScript\nMara: Hi.");
        Assert.Equal([
            "Author: it is given already.",
            "Year: it must be a year, such as 2026, or a date, such as 2026-12-21.",
            "Metadata: 'Writer' isn't a metadata field. The fields are Author, Narrator, Cover, " +
            "Year, Genre, Description, Copyright and Publisher.",
            "Genre: it is empty.",
            "Metadata: expected 'Field: value', such as 'Author: Jane Doe'.",
        ], ScriptDocumentChecker.Check(document, null).Select(problem => problem.Message));
        Assert.Contains(ScriptDocumentChecker.Check(document, Path.GetTempPath()),
                        problem => problem.Message.StartsWith("Cover: the picture can't be used."));
        Assert.Equal(new BookMetadata { Author = "Me" },
                     document.FindBookMetadata(Path.GetTempPath()));
    }

    // Mistakes are kept, so that opening and saving a file never loses any of it.
    [Theory]
    [InlineData("Mara: [sad; speed=1.2; volume=50; delay=-0.5; pause=0] Hi.")]
    [InlineData("Mara: [speed=1.2; tempo=1.1; volume=50] Hi.")]
    [InlineData("Mara: [sad; tempo=1.1; pitch=-2.5; volume=50] Hi.")]
    [InlineData("Mara: [speed=1.2; pich=3] Hi.")]
    [InlineData("Mara: [sad; volume=50; language=fr; delay=1] Hi.")]
    [InlineData("Mara: [language=xx] Hi.")]
    [InlineData("Mara: [sad; pause=1; take=2; #mark Best] Hi.")]
    [InlineData("Mara: [take=two] Hi.")]
    [InlineData("Mara: [sad Hi.")]
    [InlineData("Mara: [pich=3] Hi.")]
    [InlineData("Mara: [[sad] Hi.")]
    [InlineData("Mara: [sad] [happy] Hi {there.")]
    [InlineData("Mara: Hi. [sad] [slowly, with menace] Bye.\n[laugh]")]
    [InlineData("Mara: [sad; speed=1.2] [sigh] Hi. [happy] Bye.")]
    [InlineData("Mara: [speed=1.2] Hi. [happy; speed=1] Bye.")]
    [InlineData("Mara: Hi. [sad; pich=3] Bye. [happy")]
    [InlineData("Mara: Hi. [pich=3; speed=1] Bye. []")]
    [InlineData("Mara: wait{door}ing {door; stop; volume=4}\nand {door; under; loop} waiting")]
    [InlineData("Mara:")]
    [InlineData("{door; under; loop=2.5; fade}")]
    [InlineData("{door; wait}")]
    [InlineData("Mara: [#mark] Hi.")]
    [InlineData("Mara: [sad; speed=0.9; #mark] Hi.")]
    [InlineData("Mara: [speed=0.9; pich=3; #mark] Hi.")]
    [InlineData("Mara: [sad] [#mark] Hi. [#mark] Bye.")]
    [InlineData("Mara: [#mark=3] Hi.")]
    [InlineData("{door; under; loop; #mark}")]
    [InlineData("{door; wait; fade; #mark}")]
    [InlineData("{pause 2; #mark}")]
    [InlineData("Mara: [#mark foobar is my name] Hi.")]
    [InlineData("Mara: [sad; #mark Act 2; speed=3, at last: go] Hi.")]
    [InlineData("{door; under; #mark Act 2; volume=3}")]
    [InlineData("{pause 2; #mark The [long] wait}")]
    [InlineData("Mara: [mark] Hi.")]
    [InlineData("Mara: [#marked] Hi.")]
    [InlineData("{door; wait; under; seconds=3}")]
    [InlineData("{pause 12.38}")]
    [InlineData("{Pause x; under; loop=3; volume=20}")]
    [InlineData("{pause}")]
    [InlineData("{door} {door}\n{door; loop}")]
    [InlineData("Mara: Hi.\n{door}")]
    [InlineData("This line, after a stray blank one, has a colon: here.")]
    [InlineData("{door} Nobody says this.")]
    [InlineData("{} {;under}")]
    [InlineData("## The Storm")]
    [InlineData("### Midnight: part {2} [of 3]; Zoé's")]
    [InlineData("## # 1")]
    [InlineData("##")]
    [InlineData("#### Mara: too deep")]
    [InlineData("Mara: Hi.\n## The Storm")]
    public void WritesEntriesBackUnchanged(string entry) {
        Assert.Equal(Header + entry + "\n", Write(Read(Header + entry + "\n")));
    }

    [Theory]
    [InlineData("Mara: Nadia, speed=0.9")]
    [InlineData("Mara: Nadia; pich=3; speed")]
    [InlineData("Mara: Nadia [sad; speed=2]")]
    [InlineData("Mara:")]
    public void WritesVoicesBackUnchanged(string voice) {
        string text = $"Title\n\nVoices\n\n{voice}\n\nScript\n\nMara: Hi.\n";
        ScriptDocument document = Read(text);
        Assert.Equal("Mara", Assert.Single(document.Voices).Name);
        string written = Write(document);
        // The order of the options isn't kept.
        Assert.Equal(text.Length, written.Length);
        Assert.Equal(written, Write(Read(written)));
    }

    [Theory]
    [InlineData("[tempo=1.2]", "1.2")]
    [InlineData("[tempo=fast; pich=3]", "fast")]
    [InlineData("[tempo=1.2; volume=loud; pich=3]", "1.2")]
    public void KeepsTheScriptsOptions(string line, string tempo) {
        string text = Header.Replace("Title\n", $"Title\n{line}\n") + "Mara: Hi.\n";
        ScriptDocument document = Read(text);
        Assert.Equal(tempo, document.Options.Tempo);
        Assert.Equal(text, Write(document));
        document.Options.Text = "";
        Assert.Equal(Header + "Mara: Hi.\n", Write(document));
    }

    // The line for all the sounds is kept, even if there are none yet, and so is one out of place.
    [Theory]
    [InlineData("[tempo=1.2]\n\ndoor: door.mp3; tempo=1.5; volume=50", "1.2")]
    [InlineData("[tempo=fast; other]", "fast")]
    [InlineData("door: door.mp3\n[tempo=1.2]:", "")]
    public void KeepsTheOptionsOfTheSounds(string sounds, string tempo) {
        string text = $"Title\n\nVoices\n\nMara: Nadia\n\nSounds\n" +
                      $"{(tempo == "" ? "\n" : "")}{sounds}\n\nScript\n\nMara: Hi.\n";
        ScriptDocument document = Read(text);
        Assert.Equal(tempo, document.SoundOptions.Tempo);
        Assert.Equal(text, Write(document));
    }

    [Theory]
    [InlineData("[tempo=1.2]\n\nMara: Nadia", "1.2")]
    [InlineData("[tempo=fast; other]\n\nMara: Nadia", "fast")]
    [InlineData("\nMara: Nadia\n[tempo=1.2]: Sarah", "")]
    public void KeepsTheOptionsOfTheVoices(string voices, string tempo) {
        string text = $"Title\n[tempo=2]\n\nVoices\n{voices}\n\nScript\n\nMara: Hi.\n";
        ScriptDocument document = Read(text);
        Assert.Equal(("2", tempo), (document.Options.Tempo, document.VoiceOptions.Tempo));
        Assert.Equal(text, Write(document));
    }

    [Fact]
    public void TheOptionsAreTheSameAsTextAndSettings() {
        OptionsEntry options = new ScriptDocument().Options;
        options.Text = "tempo=1.2";
        Assert.Equal("1.2", options.Tempo);
        options.Finish();
        Assert.Equal("[tempo=1.2]", options.Text);
        options.Tempo = "1.5";
        Assert.Equal("[tempo=1.5]", options.Text);
        options.Volume = "80";
        Assert.Equal("[tempo=1.5; volume=80]", options.Text);
        options.Text = "[volume=50]";
        Assert.Equal(("", "50"), (options.Tempo, options.Volume));
        options.Text = "[tempo=0.8\n; other";
        options.Finish();
        Assert.Equal("[tempo=0.8; other]", options.Text);
        Assert.Equal("other", options.Unrecognized);
        options.Text = "[]";
        options.Finish();
        Assert.Equal("", options.Text);
    }

    // Anywhere else it is a mistake, which is kept like any other.
    [Theory]
    [InlineData("Title\n[tempo=1]\n\n[tempo=2]\n\nVoices\n\nMara: Nadia\n\nScript\n\nMara: Hi.\n")]
    [InlineData("Title\ntempo=1\n\nVoices\n\nMara: Nadia\n\nScript\n\nMara: Hi.\n")]
    [InlineData("Title\n\nVoices\n\nMara: Nadia\n\nScript\n\n[tempo=1.2]\n\nMara: Hi.\n")]
    public void KeepsMisplacedOptions(string text) {
        static IEnumerable<string> Lines(string file) {
            return file.Split('\n').Where(line => line != "").Order();
        }
        Assert.Equal(Lines(text), Lines(Write(Read(text))));
    }

    [Theory]
    [InlineData("fast", "", "", "Script options: the tempo must be a number from 0.5 to 2.")]
    [InlineData("1.5", "3", "", "Voice 'Mara': the tempo must be a number from 0.5 to 2.")]
    [InlineData("1.5", "", "0", "Entry 1: the tempo must be a number from 0.5 to 2.")]
    [InlineData("1.5", "1.2", "1.2", "Entry 1: the tempos of the script, all the voices, the " +
                                     "character and the dialog multiply to 2.16, which must be " +
                                     "from 0.5 to 2.")]
    public void FindsTempoMistakes(string script, string voice, string entry, string message) {
        ScriptDocument document = Read(Header + "Mara: Hi.\n\n{door}");
        Assert.Empty(ScriptDocumentChecker.Check(document, null));
        document.Options.Tempo = script;
        document.Voices[0].Tempo = voice;
        document.Entries[0].Tempo = entry;
        DocumentProblem problem = Assert.Single(ScriptDocumentChecker.Check(document, null));
        Assert.Equal((message, false), (problem.Message, problem.BlocksSaving));
    }

    // What is for all the voices isn't for the script or the sounds, which keep it as a mistake.
    [Fact]
    public void KeepsThePitches() {
        string text = "Title\n[pitch=1]\n\nVoices\n[tempo=1.1; pitch=-1; volume=80]\n\n" +
                      "Mara: Nadia; tempo=1.2; pitch=-5; volume=90 [sad]\n\nSounds\n[pitch=2]\n\n" +
                      "door: door.mp3\n\nScript\n\nMara: [pitch=2] Hi.\n\n{door}\n";
        ScriptDocument document = Read(text);
        Assert.Equal(("-1", "-5", "2"), (document.VoiceOptions.Pitch, document.Voices[0].Pitch,
                                         document.Entries[0].Pitch));
        Assert.Equal(("pitch=1", "pitch=2"), (document.Options.Unrecognized,
                                              document.SoundOptions.Unrecognized));
        Assert.Equal(text, Write(document));
        document.Voices[0].Pitch = "3";
        Assert.Equal("Mara: Nadia; tempo=1.2; pitch=3; volume=90 [sad]", document.Voices[0].Text);
        document.VoiceOptions.Text = "[pitch=4]";
        Assert.Equal("4", document.VoiceOptions.Pitch);
    }

    [Theory]
    [InlineData("low", "", "", "Options of all the voices: the pitch must be a number " +
                               "from -12 to 12.")]
    [InlineData("", "13", "", "Voice 'Mara': the pitch must be a number from -12 to 12.")]
    [InlineData("", "", "-13", "Entry 1: the pitch must be a number from -12 to 12.")]
    [InlineData("5", "5", "5", "Entry 1: the pitches of all the voices, the character and the " +
                               "dialog add up to 15, which must be from -12 to 12.")]
    public void FindsPitchMistakes(string voices, string voice, string entry, string message) {
        ScriptDocument document = Read(Header + "Mara: Hi.\n\n{door}");
        document.VoiceOptions.Pitch = voices;
        document.Voices[0].Pitch = voice;
        document.Entries[0].Pitch = entry;
        DocumentProblem problem = Assert.Single(ScriptDocumentChecker.Check(document, null));
        Assert.Equal((message, false), (problem.Message, problem.BlocksSaving));
    }

    [Fact]
    public void KeepsLineEndingsAndTheByteOrderMark() {
        byte[] file = [.. Encoding.UTF8.Preamble,
                       .. Encoding.UTF8.GetBytes(Header.Replace("\n", "\r\n") + "Mara: Zoé\r\n")];
        Assert.Equal(file, ScriptDocumentFile.Write(ScriptDocumentFile.Read(file)));
    }

    [Fact]
    public void RejectsInvalidUtf8() {
        Assert.Throws<InvalidDataException>(() => ScriptDocumentFile.Read([65, 10, 0xE9, 10]));
    }

    [Fact]
    public void ReadsAnEmptyFile() {
        Assert.Equal("\n", Write(Read("")));
    }

    // A blank line would end the dialog, and what came after it would be nobody's.
    [Fact]
    public void LeavesOutBlankLinesInDialogs() {
        ScriptDocument document = Read(Header + "Mara: Hi.");
        document.Entries[0].Text = "\nMara: One.\r\n\r\n  Two.\n";
        Assert.Equal(Header + "Mara: One.\nTwo.\n", Write(document));
    }

    [Fact]
    public void RenamingACharacterOrSoundChangesTheScriptToo() {
        ScriptDocument document = Read(Header + "Mara: Hi.\n\n{door}");
        document.Voices[0].Name = "Zoé";
        document.Sounds[0].Name = "gate";
        Assert.Contains("Zoé: Nadia\n", Write(document));
        Assert.Contains("gate: a.mp3", Write(document));
        Assert.Equal(["Zoé: Hi.", "{gate}"], document.Entries.Select(entry => entry.Text));
        Assert.EndsWith("Zoé: Hi.\n\n{gate}\n", Write(document));
    }

    [Fact]
    public void ChangingASettingChangesTheText() {
        ScriptDocument document = Read(Header + "Mara: Hi.\n\n{door}");
        ScriptEntry entry = document.Entries[0];
        entry.Mood = "sad";
        Assert.Equal("Mara: [sad] Hi.", entry.Text);
        entry.Delay = "-1";
        entry.Speed = "0.8";
        Assert.Equal("Mara: [sad; speed=0.8; delay=-1] Hi.", entry.Text);
        entry.Mood = entry.Speed = entry.Delay = "";
        Assert.Equal("Mara: Hi.", entry.Text);
        entry.Speaker = document.AddVoice();
        Assert.Equal("Character 1: Hi.", entry.Text);

        SoundCue cue = document.Entries[1].Cue;
        cue.Under = true;
        cue.Loop = true;
        cue.RampEnd = "2";
        cue.RampStart = "0.5";
        Assert.Equal("{door; under; loop; ramp-start=0.5; ramp-end=2}", document.Entries[1].Text);
        document.Entries[1].Text = "{door; Ramp-Start = 3}";
        Assert.Equal(("3", "", ""), (cue.RampStart, cue.RampEnd, cue.Unrecognized));
    }

    // Only the mood that a dialog starts with is a setting. The others are part of the words.
    [Fact]
    public void MoodsCanBeAmongTheWords() {
        ScriptEntry entry = Read(Header + "Mara: Hi. [sad; speed=0.8] Bye.").Entries[0];
        AssertSettings("", "0.8", "Hi. [sad] Bye.");
        Assert.Equal("Mara: Hi. [sad; speed=0.8] Bye.", entry.Text); // until a setting changes
        entry.Volume = "50";
        Assert.Equal("Mara: [speed=0.8; volume=50] Hi. [sad] Bye.", entry.Text);
        AssertSettings("", "0.8", "Hi. [sad] Bye.");

        entry.Text = "Mara: [speed=0.8] [sigh] [sad] Hi.";
        AssertSettings("sigh", "0.8", "[sad] Hi.");
        entry.Mood = "happy";
        Assert.Equal("Mara: [happy; speed=0.8] [sad] Hi.", entry.Text);

        // Without its first mood, it starts with the second.
        entry.Mood = "";
        AssertSettings("sad", "0.8", "Hi.");
        entry.Speed = "";
        Assert.Equal("Mara: [sad] Hi.", entry.Text);

        void AssertSettings(string mood, string speed, string words) {
            Assert.Equal((mood, speed, words), (entry.Mood, entry.Speed, entry.Words));
        }
    }

    [Fact]
    public void VoicesAndSoundsHaveTextTooAndItChangesWithTheirSettings() {
        ScriptDocument document = Read(Header + "{door}");
        VoiceEntry voice = document.Voices[0];
        voice.Text = "Zoé:Hélène; language=fr;speed=1.1 [sad]";
        Assert.Equal(("Zoé", "Hélène", "fr", "1.1", "sad"),
                     (voice.Name, voice.Voice, voice.Language, voice.Speed, voice.Mood));
        voice.Speed = "1.2";
        Assert.Equal("Zoé: Hélène; speed=1.2; language=fr [sad]", voice.Text);

        SoundEntry sound = document.Sounds[0];
        sound.Text = "gate: b c.wav; volume=20";
        Assert.Equal(("gate", "b c.wav", "20"), (sound.Name, sound.Path, sound.Volume));
        sound.Volume = "";
        sound.TrimEnd = "1.5";
        sound.TrimStart = "0.25";
        Assert.Equal("gate: b c.wav; trim-start=0.25; trim-end=1.5", sound.Text);
        sound.Text = "gate: b c.wav; Trim-End = 2";
        Assert.Equal(("", "2", ""), (sound.TrimStart, sound.TrimEnd, sound.Unrecognized));
        sound.TrimEnd = "";
        Assert.Equal("gate: b c.wav", sound.Text);
        Assert.Equal("{gate}", document.Entries[0].Text);
    }

    [Fact]
    public void LeavesOutEmptyLinesAndAnEmptySoundsSection() {
        ScriptDocument document = Read("T\n\nVoices\n\nMara: Nadia\n\nScript\n\nMara: Hi.\n");
        string before = Write(document);
        document.Voices.Insert(0, new VoiceEntry());
        document.Sounds.Add(new SoundEntry());
        Assert.Equal(before, Write(document));
        Assert.Empty(VoiceDefaults.Apply(document));
        Assert.Empty(ScriptDocumentChecker.Check(document, null));
    }

    // Whatever uses a line has to go on using the same one.
    [Fact]
    public void SplitsLinesOfTheListsAtNewLines() {
        ScriptDocument document = Read(Header + "Mara: Hi.");
        VoiceEntry mara = document.Voices[0];
        mara.Text = "\nMara: Nadia\n\nBob: Alex";
        document.Split(mara);
        Assert.Equal(["", "Mara: Nadia", "Bob: Alex"], document.Voices.Select(v => v.Text));
        Assert.Same(mara, document.Voices[1]);
        Assert.Equal("Mara: Hi.", document.Entries[0].Text);
    }

    [Fact]
    public void ChangingTheTextChangesTheSettings() {
        ScriptDocument document = Read(Header + "Mara: Hi.");
        ScriptEntry entry = document.Entries[0];
        entry.Text = "mara:[sad;speed = 0.8]  Hi";
        Assert.Same(document.Voices[0], entry.Speaker);
        Assert.Equal(("sad", "0.8", "Hi"), (entry.Mood, entry.Speed, entry.Words));
        // It stays as it was typed, until a setting changes.
        Assert.Equal("mara:[sad;speed = 0.8]  Hi", entry.Text);

        entry.Text = "{door;loop=3}";
        Assert.False(entry.IsDialog);
        Assert.Null(entry.Speaker);
        Assert.Equal(("", ""), (entry.Mood, entry.Words));
        Assert.Same(document.Sounds[0], entry.Cue.Sound);
        Assert.Equal((true, "3"), (entry.Cue.Loop, entry.Cue.LoopSeconds));

        entry.Text = "Mara: {door}";
        Assert.True(entry.IsDialog);
    }

    // Otherwise every letter typed in a name would add another character.
    [Fact]
    public void ListsNewNamesOnlyWhenAsked() {
        ScriptDocument document = Read(Header + "Mara: Hi.");
        document.Entries[0].Text = "Bo: Hi.";
        document.Entries[0].Text = "Bob: Hi.";
        document.Entries.Add(new ScriptEntry(document, "BOB: Me too."));
        document.Entries.Add(new ScriptEntry(document, "{bell}"));
        Assert.Single(document.Voices);
        Assert.Single(document.Sounds);

        document.AddMissing();
        Assert.Equal(["Mara", "Bob"], document.Voices.Select(v => v.Name));
        Assert.Equal(["door", "bell"], document.Sounds.Select(v => v.Name));
        Assert.All(document.Entries.Take(2),
                   entry => Assert.Same(document.Voices[1], entry.Speaker));
    }

    [Fact]
    public void SplitsEntriesAtBlankLines() {
        ScriptDocument document = Read(Header + "Mara: One.\n\nMara: Last.");
        document.Entries[0].Text = "Mara: One.\n \n\nMara: Two.\nThree.\n\n";
        var pieces = document.Split(document.Entries[0]);
        Assert.Equal([0, 14, 33], pieces.Select(piece => piece.Start));
        Assert.Equal(["Mara: One.", "Mara: Two.\nThree.", "", "Mara: Last."],
                     document.Entries.Select(entry => entry.Text));
    }

    // Words split off a dialog are still the same character's, but a blank line at the end
    // starts an empty entry, for anything.
    [Fact]
    public void GivesASplitDialogThePreviousName() {
        ScriptDocument document = Read(Header + "Mara: One.");
        document.Entries[0].Text = "Mara: One.\n\nTwo.\n\nBob: Three.\n\n[sad] Four.\n\n{door}\n\n";
        var pieces = document.Split(document.Entries[0]);
        Assert.Equal(["Mara: One.", "Mara: Two.", "Bob: Three.", "Bob: [sad] Four.", "{door}", ""],
                     document.Entries.Select(entry => entry.Text));
        Assert.Equal([0, 6, 0, 5, 0, 0], pieces.Select(piece => piece.Added));
        Assert.Same(document.Voices[0], document.Entries[1].Speaker);

        // Joined back, the name isn't said twice.
        ScriptEntry[] e = [.. document.Entries];
        Assert.Equal("Two.", ScriptDocument.TextToJoin(e[0], e[1]));
        Assert.Equal("Bob: Three.", ScriptDocument.TextToJoin(e[1], e[2]));
        Assert.Equal("[sad] Four.", ScriptDocument.TextToJoin(e[2], e[3]));
        Assert.Equal("{door}", ScriptDocument.TextToJoin(e[3], e[4]));
    }

    // "|" is where it is divided. Joined back, it is as it was.
    [Theory]
    [InlineData("[sad; speed=0.9; tempo=1.2; pitch=1; volume=80; language=en] One.|Two.",
                "[sad; speed=0.9; tempo=1.2; pitch=1; volume=80; language=en] Two.")]
    [InlineData("[sad] One. [slowly, with menace] Two. [sigh] Three.|Four.",
                "[slowly, with menace] Four.")]
    [InlineData("[laugh] One.|Two.", "Two.")]
    [InlineData("[sad] One.|[angry] Two.", "[angry] Two.")]
    [InlineData("[sad] One.|[sigh] Two.", "[sad] [sigh] Two.")]
    [InlineData("One.|[sigh] Two.", "[wry] [sigh] Two.")]
    public void ASplitDialogKeepsItsSettings(string words, string second) {
        ScriptDocument document = Read(Header + "Mara: One.");
        document.Voices[0].Mood = "wry";
        ScriptEntry entry = document.Entries[0];
        entry.Text = "Mara: " + words.Replace("|", "\n\n");
        string whole = entry.Text;
        var pieces = document.Split(entry);
        ScriptEntry last = document.Entries[1];
        Assert.Equal("Mara: " + second, last.Text);
        // The cursor goes in front of the same letter.
        string rest = whole[pieces[1].Start..];
        Assert.Equal(rest, last.Text[pieces[1].Added..]);

        ScriptDocument.DropSharedSettings(entry, last);
        Assert.Equal("Mara: " + words.Replace('|', '\n'),
                     entry.Text + "\n" + ScriptDocument.TextToJoin(entry, last));
    }

    [Fact]
    public void ThePauseGoesToTheLastPart() {
        ScriptDocument document = Read(Header + "Mara: One.");
        ScriptEntry entry = document.Entries[0];
        entry.Text = "Mara: [sad; delay=1; pause=2; take=3; #mark] One.\n\nTwo.\n\nThree.";
        document.Split(entry);
        Assert.Equal(["Mara: [sad; delay=1; take=3; #mark] One.", "Mara: [sad] Two.",
                      "Mara: [sad; pause=2] Three."], document.Entries.Select(e => e.Text));

        // Only the user can say which speed is right.
        document.Entries[2].Speed = "0.8";
        ScriptDocument.DropSharedSettings(document.Entries[1], document.Entries[2]);
        Assert.Equal("Mara: [sad; speed=0.8; pause=2] Three.", document.Entries[2].Text);
        document.Entries[2].Speed = "";
        ScriptDocument.DropSharedSettings(document.Entries[1], document.Entries[2]);
        Assert.Equal(["Mara: [sad; pause=2] Two.", "Mara: Three."],
                     document.Entries.Skip(1).Select(e => e.Text));
    }

    // Only one sound can go in an entry, so it doesn't need a blank line to end it.
    [Fact]
    public void SplitsSoundsAtNewLines() {
        ScriptDocument document = Read(Header + "{door}");
        ScriptEntry door = document.Entries[0];
        door.Text = "{door}\n";
        document.Split(door);
        Assert.Equal(["{door}", ""], document.Entries.Select(entry => entry.Text));
        Assert.Same(door, document.Entries[0]);
    }

    // "|" is between entries.
    [Theory]
    [InlineData(0, "{|Mara: Hi.\nBye.")]
    [InlineData(14, "Mara: Hi.\nBye.|{")]
    [InlineData(10, null)]
    public void StartsSoundsBeforeOrAfterADialogButNotInIt(int position, string expected) {
        ScriptDocument document = Read(Header + "Mara: Hi.\nBye.");
        ScriptEntry cue = document.StartCue(document.Entries[0], position);
        Assert.Equal(expected is null, cue is null);
        Assert.Equal((expected ?? "Mara: Hi.\nBye.").Split('|'),
                     document.Entries.Select(entry => entry.Text));
    }

    [Fact]
    public void ReportsEveryChange() {
        ScriptDocument document = Read(Header + "Mara: Hi.\n\n{door}");
        ScriptEntry entry = document.Entries[0];
        int changes = 0;
        document.Changed += () => changes++;

        AssertChanges(() => document.Title = "New");
        AssertChanges(() => document.Voices[0].Speed = "1.1");
        AssertChanges(() => document.Sounds[0].Volume = "50");
        AssertChanges(() => entry.Text = "Mara: Hello.");
        AssertChanges(() => document.Entries[1].Cue.Under = true);
        AssertChanges(() => document.Entries.Clear());
        changes = 0;
        entry.Mood = "sad"; // no longer in the document
        Assert.Equal(0, changes);

        void AssertChanges(Action change) {
            changes = 0;
            change();
            Assert.NotEqual(0, changes);
        }
    }

    // Covers a character with no voice, one with only options, one with no colon, and one who
    // speaks without being listed.
    [Fact]
    public void ChoosesVoicesForCharactersWithoutOne() {
        ScriptDocument document = Read(
            "T\n\nVoices\n\nNarrator:\nMara: speed=0.9\nOld Tom\nAda: Nadia\n" +
            "Zoé: ; language=fr\n\nScript\n\nMr. Grey: [slowly, with menace] Hi.");
        Assert.Equal(["Narrator", "Mara", "Old Tom", "Zoé", "Mr. Grey"],
                     VoiceDefaults.Apply(document).Select(v => v.Name));

        Assert.Equal(["Rupert", "Sarah", "Victor", "Nadia", "Hélène", "James"],
                     document.Voices.Select(v => v.Voice));
        Assert.Equal("0.9", document.Voices[1].Speed);
        Assert.Empty(VoiceDefaults.Apply(document));
    }

    [Fact]
    public void ManyCharactersCanShareVoices() {
        var document = new ScriptDocument();
        for(int i = 0; i < 50; i++) document.AddVoice();
        Assert.Equal(50, document.Voices.Select(v => v.Name).Distinct().Count());
        Assert.Equal(19, document.Voices.Select(v => v.Voice).Distinct().Count());
    }

    [Theory]
    [InlineData("Mara: [speed=2] Hi.", "speed must be a number from 0.5 to 1.5")]
    [InlineData("Mara: [pause=-1] Hi.", "pause must be a number of seconds, 0 or more")]
    [InlineData("Mara: [delay=x] Hi.", "delay must be a number of seconds")]
    [InlineData("Mara: [take=1.5] Hi.", "take must be a whole number from 1 to 99")]
    [InlineData("Mara: [pich=3; speed=1; tone=2] Hi.", "'pich=3; tone=2' isn't an option")]
    [InlineData("Mara: Hi] there", "square bracket without another")]
    [InlineData("Mara: [sad] Hi [] there", "no mood in them")]
    [InlineData("Mara: [sad] Hi [happy; speed=1] there", "can only have a mood")]
    [InlineData("Mara: Hi [speed=2] there", "speed must be a number from 0.5 to 1.5")]
    [InlineData("Mara: Hi {there", "on a line of its own")]
    [InlineData("{door} {door}", "on a line of its own")]
    [InlineData("{door}\nMara: Hi.", "on a line of its own")]
    [InlineData("Mara:", "no words")]
    [InlineData("No, nobody says this.", "doesn't start with a character's name")]
    [InlineData("{door; loop}", "loop forever")]
    [InlineData("{door; loop=-1}", "0 or more")]
    [InlineData("{door; ramp-start=soon}", "ramp-start must be a number")]
    [InlineData("{door; wait; ramp-start=1}", "can't have other options")]
    [InlineData("{door; stop; ramp-end=1}", "can't have a ramp-end")]
    [InlineData("{door; stop; under}", "needs a ramp-start")]
    [InlineData("{door; stop; loop=1}", "can't have other options")]
    [InlineData("{door; under; loop}\n\n{door; wait}", "Entry 2: this would wait forever")]
    [InlineData("{door; seconds=3}", "'seconds=3' isn't an option")]
    [InlineData("{pause}", "needs a number of seconds")]
    [InlineData("{pause -1}", "seconds must be a number of seconds, 0 or more")]
    [InlineData("{pause 1; under}", "'under' isn't an option")]
    [InlineData("Bob: Hi.", "no voice is chosen")]
    [InlineData("{bell}", "no file is chosen")]
    [InlineData("Mara: Hi.\nMara: Hi.", "needs a blank line before it")]
    public void FindsMistakes(string entry, string message) {
        Assert.Contains(ScriptDocumentChecker.Check(Read(Header + entry), null),
                        problem => problem.Message.Contains(message));
    }

    // A clone reads moods out, so they are mistakes for it, and the panel dims them.
    [Theory]
    [InlineData("Dad: clone_Dad [sad]", "Dad: Hi.", "Voice 'Dad': the voice is a clone")]
    [InlineData("Dad: clone_Dad", "Dad: [sad] Hi.", "Entry 1: 'Dad' has a cloned voice")]
    [InlineData("Dad: clone_Dad", "Dad: [speed=1] Hi. [laugh]", "'Dad' has a cloned voice")]
    public void FindsMoodsForAClone(string voice, string entry, string message) {
        ScriptDocument document = Read($"Title\n\nVoices\n\n{voice}\n\nScript\n\n{entry}");
        Assert.Contains(message,
                        Assert.Single(ScriptDocumentChecker.Check(document, null)).Message);
    }

    [Theory]
    [InlineData("Mara: [slowly; speed=0.8; delay=-1.5; pause=0] [sigh] Hi. [happily] Bye." +
                "\n\n{door; under; loop}")]
    [InlineData("{door; under; loop=3}\n\n{door; wait}")]
    [InlineData("{door; under; loop}\n\n{door; stop}\n\n{door; wait}")]
    [InlineData("{door; under; loop; ramp-end=2}\n\n{door; stop; under; ramp-start=4}\n\n" +
                "{door; wait}")]
    [InlineData("{door; loop=0}\n\n{door; loop=3; ramp-start=2; ramp-end=1}")]
    [InlineData("{pause 12.38}")]
    public void FindsNoProblemsInGoodScripts(string entries) {
        Assert.Empty(ScriptDocumentChecker.Check(Read(Header + entries), null));
    }

    // A pause isn't a sound, so it is never listed, even if a sound has its name by mistake.
    [Fact]
    public void APauseIsNotASound() {
        ScriptDocument document = Read(Header + "{pause 2}");
        SoundCue pause = document.Entries[0].Cue;
        Assert.Equal((true, false, "2"), (pause.IsPause, pause.PlaysSound, pause.Seconds));
        Assert.Equal(["door"], document.Sounds.Select(sound => sound.Name));
        pause.Seconds = "3.5";
        Assert.Equal("{pause 3.5}", document.Entries[0].Text);

        document.Sounds[0].Name = "Pause";
        document.Entries[0].Text = "{pause 4}";
        Assert.False(document.IsUsed(document.Sounds[0]));
        DocumentProblem problem =
            Assert.Single(ScriptDocumentChecker.Check(document, null));
        Assert.Equal((document.Sounds[0], false), (problem.Item, problem.BlocksSaving));
        Assert.Contains("is for pauses", problem.Message);
    }

    [Theory]
    [InlineData("trim-start=-0.1", "trim-start must be a number of seconds, 0 or more")]
    [InlineData("trim-end=1s", "trim-end must be a number of seconds, 0 or more")]
    public void FindsMistakesInSounds(string option, string message) {
        ScriptDocument document = Read(Header + "{door}");
        document.Sounds[0].Text += "; " + option;
        Assert.Contains(ScriptDocumentChecker.Check(document, null),
                        problem => problem.Message.Contains(message));
    }

    [Fact]
    public void FindsMissingSoundFiles() {
        ScriptDocument document = Read(Header + "Mara: Hi.");
        DocumentProblem problem =
            Assert.Single(ScriptDocumentChecker.Check(document, AppContext.BaseDirectory));
        Assert.Equal("Sound 'door': there is no file 'a.mp3'.", problem.Message);
    }

    [Theory]
    [InlineData("[tbd]")]
    [InlineData("[wind]")]
    public void ASoundWithoutAFileIsNoMistake(string path) {
        ScriptDocument document = Read(Header + "{door}");
        document.Sounds[0].Path = path;
        Assert.Empty(ScriptDocumentChecker.Check(document, AppContext.BaseDirectory));
        Assert.Equal(Readiness.Ready, ScriptDocumentChecker.GetReadiness(
            document.Entries[0], document, [], AppContext.BaseDirectory));
    }

    // Each of these would be read back as something other than what was typed.
    [Fact]
    public void FindsWhatCantBeSaved() {
        AssertBlocks(document => document.Title = "Script");
        AssertBlocks(document => document.Voices[0].Name = "");
        AssertBlocks(document => document.Voices[0].Text = "");
        AssertBlocks(document => document.Voices[0].Name = "A: B");
        AssertBlocks(document => document.AddVoice().Name = "MARA");
        AssertBlocks(document => document.Voices[0].Voice = "Nadia [sad]");
        AssertBlocks(document => document.Sounds[0].Name = "a;b");
        AssertBlocks(document => document.Sounds[0].Path = "a;b.mp3");
        AssertBlocks(document => {
            document.Entries.Add(new ScriptEntry(document, "{door}"));
            document.Sounds[0].Name = "pause";
        });
        AssertBlocks(document => document.Entries[0].Mood = "sad; happy");
        AssertBlocks(document => document.Entries[0].Mood = "speed=1");
        AssertBlocks(document => document.Entries[0].Speed = "1]");
        AssertBlocks(document => document.Entries[0].Text = "Voices");

        static void AssertBlocks(Action<ScriptDocument> edit) {
            ScriptDocument document = Read(Header + "Mara: Hi.");
            edit(document);
            Assert.Contains(ScriptDocumentChecker.Check(document, null), p => p.BlocksSaving);
        }
    }

    [Theory]
    [InlineData("", "Mara Old Tom door doorbell pause chapter section")]
    [InlineData("  d", "door doorbell")]
    [InlineData("o", "Old Tom")]
    [InlineData("{", "door doorbell pause")]
    [InlineData("{P", "pause")]
    [InlineData("{m", "")]
    [InlineData("Mara:", "")]
    [InlineData("Mara\n", "")]
    [InlineData("{door}", "")]
    [InlineData("{door;", "")]
    public void OffersWhatANewBlockCanStartWith(string typed, string names) {
        Assert.Equal(names, string.Join(" ", ScriptCompletion.Find(Names, typed, typed.Length)
                                                  .Select(c => c.Name)));
    }

    // The bar is the cursor. The fields that other lines give are left out, and the value is
    // kept.
    [Theory]
    [InlineData("|", "Narrator: ; Cover: ; Year: ; Genre: ; Description: ; Copyright: ; Publisher: ")]
    [InlineData("  p|", "Publisher: ")]
    [InlineData("C|: Me", "Cover: Me; Copyright: Me")]
    [InlineData("A|", "")]
    [InlineData("Year|: 2026", "")]
    [InlineData("Genre:| x", "")]
    public void OffersTheMetadataFields(string typed, string texts) {
        ScriptDocument document = Read("T\n\nMetadata\n\nAuthor: Zoé\n\nVoices\n\nM: Nadia\n");
        int position = typed.IndexOf('|');
        MetadataEntry entry = document.AddMetadata();
        entry.Text = typed.Remove(position, 1);
        Assert.Equal(texts, string.Join("; ", ScriptCompletion.FindField(document, entry, position)
                                                  .Select(c => c.Text)));
        // One that is right already is offered when the list is asked for.
        if(typed == "Year|: 2026") {
            Assert.Equal("Year: 2026", Assert.Single(
                ScriptCompletion.FindField(document, entry, position, true)).Text);
        }
    }

    static readonly ScriptDocument Names = Read(
        "T\n\nVoices\n\nMara: Nadia\nOld Tom: Victor\n\n" +
        "Sounds\n\ndoor: a.mp3\ndoorbell: b.mp3\n\nScript\n\n");

    // The cursor is at the bar, which isn't part of the text. Only the characters are offered
    // while there is more to the dialog, which is kept.
    [Theory]
    [InlineData("|", "Mara: ; Old Tom: ; {door}; {doorbell}; {pause 1}; " +
                    "## Chapter #; ### Section #")]
    [InlineData("M|: Hi.", "Mara: Hi.")]
    [InlineData("m|a: [sad] Hi.", "Mara: [sad] Hi.")]
    [InlineData("|: Hi.", "Mara: Hi.; Old Tom: Hi.")]
    [InlineData("|[sad] Hi.", "Mara: [sad] Hi.; Old Tom: [sad] Hi.")]
    [InlineData("o|ld:", "Old Tom: ")]
    [InlineData("d|", "{door}; {doorbell}")]
    [InlineData("Ma|ra: Hi.", "")]
    [InlineData("Mara: H|i.", "")]
    [InlineData("Mara: Hi.\nM|", "")]
    [InlineData("{d|oor}", "")]
    [InlineData("{d|}", "{door}; {doorbell}")]
    [InlineData("{|}", "{door}; {doorbell}; {pause 1}")]
    [InlineData("{do|r; under; loop}", "{door; under; loop}; {doorbell; under; loop}")]
    [InlineData("{|; stop}", "{door; stop}; {doorbell; stop}")]
    [InlineData("{d|oorbel; volume=50}", "{door; volume=50}; {doorbell; volume=50}")]
    [InlineData("{pause 3|}", "")]
    [InlineData("{door; un|der}", "")]
    public void OffersNamesWhereTheCursorIs(string typed, string texts) {
        int position = typed.IndexOf('|');
        string text = typed.Remove(position, 1);
        Assert.Equal(texts, string.Join("; ", ScriptCompletion.Find(Names, text, position)
                                                  .Select(c => c.Text)));
    }

    // When the user asks for the list, a name that is listed can be changed for another.
    [Theory]
    [InlineData("|Mara: Hi.", "Mara: Hi.; Old Tom: Hi.")]
    [InlineData("Ma|ra: Hi.", "Mara: Hi.")]
    [InlineData("{d|oor}", "{door}; {doorbell}")]
    [InlineData("{|door; under}", "{door; under}; {doorbell; under}")]
    [InlineData("Mara: H|i.", "")]
    [InlineData("x|", "")]
    public void OffersAListedNameWhenAsked(string typed, string texts) {
        int position = typed.IndexOf('|');
        string text = typed.Remove(position, 1);
        Assert.Equal(texts, string.Join("; ", ScriptCompletion.Find(Names, text, position, true)
                                                  .Select(c => c.Text)));
    }

    [Fact]
    public void ACompletionIsTheWholeStartOfTheBlock() {
        ScriptDocument document = Read(Header);
        Assert.Equal([new ScriptCompletion("Mara", "character", "Mara: ", 6, 0),
                      new ScriptCompletion("door", "sound", "{door}", 6, 0),
                      new ScriptCompletion("pause", "pause", "{pause 1}", 8, 1),
                      new ScriptCompletion("chapter", "heading", "## Chapter #", 12, 9),
                      new ScriptCompletion("section", "heading", "### Section #", 13, 9)],
                     ScriptCompletion.Find(document, "", 0));
    }

    [Theory]
    [InlineData("Mara: [#MARK] Hi.", true, "", "Mara: [#mark] Hi.")]
    [InlineData("Mara: [#mark; speed=0.9] Hi.", true, "", "Mara: [speed=0.9; #mark] Hi.")]
    [InlineData("Mara: [#mark] [sad] Hi.", true, "sad", "Mara: [sad; #mark] Hi.")]
    [InlineData("Mara: Hi. [#mark] Bye.", true, "", "Mara: [#mark] Hi. Bye.")]
    [InlineData("Mara: Hi. [sigh; #mark] Bye.", true, "", "Mara: [#mark] Hi. [sigh] Bye.")]
    [InlineData("Mara: [marked by grief] Hi.", false, "marked by grief",
                "Mara: [marked by grief] Hi.")]
    [InlineData("{door; #mark; under}", true, "", "{door; under; #mark}")]
    public void ReadsBookmarks(string text, bool isMarked, string mood, string written) {
        ScriptDocument document = Read(Header + text + "\n");
        ScriptEntry entry = Assert.Single(document.Entries);
        Assert.Equal((isMarked, mood), (entry.IsMarked, entry.Mood));
        Assert.Equal(Header + written + "\n", Write(document));
    }

    [Fact]
    public void ABookmarkIsTheSameInTheTextAndTheSettings() {
        ScriptDocument document = Read(Header + "Mara: [sad] Hi.\n\n{door; stop}\n\n{pause 2}\n");
        foreach(ScriptEntry entry in document.Entries) entry.IsMarked = true;
        Assert.Equal(["Mara: [sad; #mark] Hi.", "{door; stop; #mark}", "{pause 2; #mark}"],
                     document.Entries.Select(entry => entry.Text));
        document.Entries[0].Mood = "";
        Assert.Equal("Mara: [#mark] Hi.", document.Entries[0].Text);
        foreach(ScriptEntry entry in document.Entries) entry.IsMarked = false;
        Assert.Equal(["Mara: Hi.", "{door; stop}", "{pause 2}"],
                     document.Entries.Select(entry => entry.Text));
        document.Entries[2].Text = "{pause 2; #mark}";
        Assert.True(document.Entries[2].IsMarked);
        document.Entries[2].Text = "Mara: Hi.";
        Assert.False(document.Entries[2].IsMarked);
    }

    [Fact]
    public void ASoundCanStillBeCalledMark() {
        ScriptEntry entry = new ScriptEntry(Read(Header + "Mara: Hi.\n"), "{mark; #mark mark}");
        Assert.Equal(("mark", "mark"), (entry.Cue.Sound.Name, entry.BookmarkName));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("Nobody says this.", false)]
    [InlineData("{doo", false)]
    [InlineData("{door}", true)]
    [InlineData("Mara: ", true)]
    public void SomeTextHasNoPlaceForABookmark(string text, bool canMark) {
        Assert.Equal(canMark, new ScriptEntry(Read(Header + "Mara: Hi.\n"), text).CanMark);
    }

    [Fact]
    public void ListsTheBookmarks() {
        ScriptDocument document = Read(Header + string.Join("\n\n", [
            "Mara: [sad; #mark] Who's\nthere? [sigh] Hello?", "Mara: Hi.", "{door; under; #mark}",
            "{door; stop; #mark}", "{door; wait; #mark}", "{pause 2; #mark}", "{pause 1; #mark}",
        ]) + "\n");
        document.Entries.Insert(1, new ScriptEntry(document, ""));
        Assert.Equal([
            "Mara: Who's there? Hello?", "door", "Stop door", "Wait for door", "Pause 2 seconds",
            "Pause 1 second",
        ], document.Outline.Select(bookmark => bookmark.Name));
        Assert.Same(document.Entries[3], document.Outline[1].Entry);
    }

    [Fact]
    public void ABookmarkCanHaveAName() {
        ScriptDocument document =
            Read(Header + "Mara: [sad; #mark  The end;\n or not ] Hi.\n\n{door; #mark}\n");
        (ScriptEntry dialog, ScriptEntry cue) = (document.Entries[0], document.Entries[1]);
        Assert.Equal(("sad", "The end; or not"), (dialog.Mood, dialog.BookmarkName));
        Assert.Equal(["The end; or not", "door"], document.Outline.Select(b => b.Name));

        cue.BookmarkName = " Knock; knock ";
        dialog.BookmarkName = "";
        Assert.Equal("{door; #mark Knock; knock}", cue.Text);
        Assert.Equal("Mara: [sad; #mark] Hi.", dialog.Text);
        Assert.Equal(["Mara: Hi.", "Knock; knock"], document.Outline.Select(b => b.Name));

        // The name goes with the bookmark.
        cue.IsMarked = false;
        Assert.Equal(("{door}", ""), (cue.Text, cue.BookmarkName));
        cue.IsMarked = true;
        Assert.Equal("{door; #mark}", cue.Text);
    }

    [Theory]
    [InlineData("a]", "can't contain ']'")]
    [InlineData("a}", "can't contain '}'")]
    [InlineData("; speed=2", "can't start with ';'")]
    public void ReportsABookmarksNameThatCantBeWritten(string name, string message) {
        ScriptDocument document = Read(Header + "Mara: [#mark] Hi.\n");
        document.Entries[0].BookmarkName = name;
        DocumentProblem problem = Assert.Single(ScriptDocumentChecker.Check(document, null));
        Assert.Contains(message, problem.Message);
        Assert.True(problem.BlocksSaving);
    }

    [Fact]
    public void ReportsABookmarkThatIsOutOfPlace() {
        ScriptDocument document = Read(Header + "Mara: [sad; #mark] Hi.\n");
        Assert.Empty(ScriptDocumentChecker.Check(document, null));
        document.Entries[0].Text = "Mara: [sad] Hi. [#mark] Bye.";
        Assert.Contains("is a bookmark, not a mood", Single());
        document.Entries[0].Text = "Mara: Hi.";
        document.Entries[0].Mood = "#Mark";
        Assert.Contains("so it can't be a mood", Single());
        Assert.True(ScriptDocumentChecker.Check(document, null)[0].BlocksSaving);
        document.Entries[0].Mood = "";
        document.Voices[0].Mood = "#mark";
        Assert.Contains("can't be a default mood", Single());

        string Single() => Assert.Single(ScriptDocumentChecker.Check(document, null)).Message;
    }

    [Theory]
    [InlineData("## The Storm", DivisionLevel.Chapter, "The Storm")]
    [InlineData("###  Mara: gone ", DivisionLevel.Section, "Mara: gone")]
    [InlineData("##", DivisionLevel.Chapter, "")]
    [InlineData("#### Mara: Hi.", DivisionLevel.None, "")]
    [InlineData("#Mara: Hi.", DivisionLevel.None, "")]
    public void ReadsHeadings(string text, DivisionLevel level, string title) {
        ScriptDocument document = Read(Header + text + "\n");
        ScriptEntry entry = Assert.Single(document.Entries);
        Assert.Equal((level, title), (entry.Level, entry.Title));
        Assert.Equal(level == DivisionLevel.None, entry.IsDialog);
        Assert.Equal(text.StartsWith("#Mara"), entry.CanMark);
        Assert.Equal(text.StartsWith("#Mara") ? 2 : 1, document.Voices.Count);
    }

    // Saving puts in the blank line that is missing.
    [Fact]
    public void KeepsWhatIsStraightUnderAHeading() {
        ScriptDocument document = Read(Header + "## One\n### Two\nMara: Hi.\nBye.\n");
        Assert.EndsWith("Script\n\n## One\n\n### Two\n\nMara: Hi.\nBye.\n", Write(document));
    }

    [Fact]
    public void AHeadingIsTheSameAsTextAndSettings() {
        ScriptDocument document = Read(Header + "## One\n");
        ScriptEntry entry = document.Entries[0];
        entry.Level = DivisionLevel.Section;
        Assert.Equal("### One", entry.Text);
        entry.Title = "Two: three";
        Assert.Equal("### Two: three", entry.Text);
        entry.Title = "";
        Assert.Equal("### ", entry.Text);
        Assert.Null(document.StartCue(entry, entry.Text.Length));

        // Enter ends it, as it ends a cue.
        entry.Text = "## One\nMara: Hi.";
        Assert.True(ScriptDocument.CanSplit(entry));
        document.Split(entry);
        Assert.Equal(["## One", "Mara: Hi."], document.Entries.Select(e => e.Text));
    }

    [Fact]
    public void TheOutlineHasEverythingToGoTo() {
        ScriptDocument document = Read(Header + string.Join("\n\n", [
            "{door; #mark}", "### Before", "Mara: [#mark Early] Hi.", "## One", "Mara: [#mark] Hi.",
            "### Two", "{door; under}", "{pause 1; #mark}", "## ",
        ]) + "\n");
        Assert.Equal([
            ("door", 0), ("Before", 0), ("Early", 1), ("One", 0), ("Mara: Hi.", 1), ("Two", 1),
            ("Pause 1 second", 2), ("Chapter", 0),
        ], document.Outline.Select(item => (item.Name, item.Depth)));
        Assert.True(document.HasChapters);
    }

    // The numbers are in the outline, but not in the text. The title of the script is as it was
    // written too, with or without its sign.
    [Theory]
    [InlineData("Title", "Title")]
    [InlineData("# Title #", "Title #")]
    [InlineData("#1 Fan", "#1 Fan")]
    public void NumbersTheOutline(string line, string title) {
        string text = line + Header["Title".Length..] + string.Join("\n\n", [
            "### Section #", "## Chapter #: A", "### ## and #", "## B", "### #", "### #",
            "Mara: [#title], [##title], [###].",
        ]) + "\n";
        ScriptDocument document = Read(text);
        Assert.Equal(title, document.CleanTitle);
        Assert.Equal(["Section 1", "Chapter 1: A", "1.1 and 1.1", "B", "2.1", "2.2"],
                     document.Outline.Select(item => item.Name));
        Assert.Equal(text, Write(document));
        document.Entries.RemoveAt(1);
        Assert.Equal(["Section 1", "2 and 2", "B", "1.1", "1.2"],
                     document.Outline.Select(item => item.Name));
    }

    [Theory]
    [InlineData("Mara: [#] Hi.", "'[#]' is for the script, which has no number.")]
    [InlineData("Mara: [##] Hi.", "'[##]' has nothing to refer to, because there is no chapter")]
    [InlineData("Mara: [###title] Hi.", "there is no section before it in this chapter.")]
    [InlineData("Mara: [#titel] Hi.", "'[#titel]' doesn't refer to a heading.")]
    [InlineData("Mara: [#title]", null)]
    public void FindsReferenceMistakes(string text, string message) {
        IReadOnlyList<DocumentProblem> problems =
            ScriptDocumentChecker.Check(Read(Header + text + "\n"), null);
        if(message is null) Assert.Empty(problems);
        else Assert.Contains(message, Assert.Single(problems).Message);
    }

    [Fact]
    public void ASignIsNotATitle() {
        ScriptDocument document = Read("#" + Header["Title".Length..] + "Mara: Hi.\n");
        Assert.Equal("Title: it is missing.",
                     Assert.Single(ScriptDocumentChecker.Check(document, null)).Message);
    }

    [Theory]
    [InlineData("##", "Entry 1: the chapter needs a title, as in '## The Storm'.")]
    [InlineData("###", "Entry 1: the section needs a title, as in '### Midnight'.")]
    [InlineData("#### A", "Entry 1: a heading here starts with '##' for a chapter, or '###' " +
                          "for a section. One '#' is for the title of the script, on line 1.")]
    [InlineData("Mara: Hi.\n## A", "Entry 1: a heading needs a blank line before it.")]
    [InlineData("## A {b}: [c]", null)]
    public void FindsHeadingMistakes(string text, string message) {
        ScriptDocument document = Read(Header + text + "\n");
        IReadOnlyList<DocumentProblem> problems = ScriptDocumentChecker.Check(document, null);
        Assert.Equal(message is null ? [] : [message], problems.Select(p => p.Message));
        // ScriptParser has the last word, and has to agree.
        string file = Header + text + "\n\nMara: Hi.\n";
        CheckResult result = ScriptParser.Parse(Encoding.UTF8.GetBytes(file));
        Assert.Equal(message is null, result.Script is not null);
    }

    [Fact]
    public void ANameCantLookLikeAHeading() {
        ScriptDocument document = Read(Header + "Mara: Hi.\n");
        document.Voices[0].Name = "## 1";
        Assert.Contains(ScriptDocumentChecker.Check(document, null),
                        problem => problem.BlocksSaving && problem.Message.Contains("heading"));
    }
}
