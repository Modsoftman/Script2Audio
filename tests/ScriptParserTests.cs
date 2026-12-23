// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for reading script files: what a good one becomes, and that each mistake is reported
// on the right line.

using System.IO;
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
    [InlineData("Title\nA: Hi.", 2, "under the heading Script")]
    [InlineData("Title\nScript\nA: Hi.\n\nVoices\nA: B", 5, "out of order")]
    [InlineData("Title\nBy me\nVoices\nA: B\nScript\nA: Hi.", 2, "Only blank lines")]
    [InlineData("Title\n[tempo=1]\n[tempo=1]\nVoices\nA: B\nScript\nA: Hi.", 3, "one line of")]
    [InlineData("Title\ntempo=1\nVoices\nA: B\nScript\nA: Hi.", 2, "as in [tempo=1.2]")]
    [InlineData("Title\n[tempo=1\nVoices\nA: B\nScript\nA: Hi.", 2, "isn't closed")]
    [InlineData("Title\n[tempo=1] a\nVoices\nA: B\nScript\nA: Hi.", 2, "Nothing can come")]
    [InlineData("Title\n[]\nVoices\nA: B\nScript\nA: Hi.", 2, "is empty")]
    [InlineData("Title\n[pich=1]\nVoices\nA: B\nScript\nA: Hi.", 2, "'pich=1' isn't an option")]
    [InlineData("Title\n[tempo=1; tempo=1]\nVoices\nA: B\nScript\nA: Hi.", 2, "more than once")]
    [InlineData("Title\n[tempo=x]\nVoices\nA: B\nScript\nA: Hi.", 2, "from 0.5 to 2, not 'x'")]
    [InlineData("Title\nVoices\nA: B\nScript\nA: Hi.\n\nVoices", 7, "out of order")]
    [InlineData("Metadata\nAuthor: Me\nVoices\nA: B\nScript\nA: Hi.", 1,
                "before the Metadata section")]
    [InlineData("Title\nMetadata\nAuthor: Me\nSounds\nVoices\nA: B\nScript\nA: Hi.", 5,
                "out of order")]
    [InlineData("Title\nVoices\nA: B\nMetadata\nAuthor: Me\nScript\nA: Hi.", 4,
                "'Metadata' section is repeated or out of order")]
    [InlineData("Title\nVoices\nA: B\nSounds\nMetadata\nScript\nA: Hi.", 5,
                "'Metadata' section is repeated or out of order")]
    public void ReportsLayoutMistakes(string text, int line, string message) {
        CheckResult result = Parse(text);
        Assert.Null(result.Script);
        Assert.Contains(result.Problems, p => p.Line == line && p.Message.Contains(message));
    }

    [Theory]
    [InlineData("Title", 0)]
    [InlineData("Title\n[tempo=1]\n\n// Nothing yet", 0)]
    [InlineData("Title\nMetadata\nAuthor: Me", 0)]
    [InlineData("Title\nVoices\nA: B", 0)]
    [InlineData("Title\nPronunciations\na: b", 0)]
    [InlineData("Title\nSounds\ns: [tbd]\nScript\n\n## One\n\n{s}", 2)]
    [InlineData("Title\nScript\n\n{pause 1}", 1)]
    public void OnlyTheTitleIsNeeded(string text, int blocks) {
        CheckResult result = Parse(text);
        Assert.DoesNotContain(result.Problems, p => p.Severity == Severity.Error);
        Assert.Equal(blocks, result.Script.Blocks.Count);
        // It is written back with no headings of its own.
        string written = Encoding.UTF8.GetString(ScriptDocumentFile.Write(
            ScriptDocumentFile.Read(Encoding.UTF8.GetBytes(text))));
        Assert.Equal(text.Split('\n').Where(line => line != ""),
                     written.Split('\n').Where(line => line != ""));
    }

    [Theory]
    [InlineData("A", "Expected 'Name: voice'")]
    [InlineData(": B", "Expected 'Name: voice'")]
    [InlineData("A:", "no voice")]
    [InlineData("MARA: Amina", "already listed on line 3")]
    [InlineData("A{b: Amina", "can't contain")]
    [InlineData("A: Amina; tone=2", "'tone=2' isn't a voice option")]
    [InlineData("A: Amina;", "no option after it")]
    [InlineData("A: Amina; speed=1; SPEED=1", "more than once")]
    [InlineData("A: Amina; speed=0.49", "from 0.5 to 1.5, not '0.49'")]
    [InlineData("A: Amina; volume=201", "from 0 to 200")]
    [InlineData("A: Amina; language=nl", "must be one of en, fr")]
    [InlineData("A: Amina, speed=0.9", "Use a semicolon")]
    [InlineData("A: Amina [sad; volume=80]", "Only a mood")]
    [InlineData("A: Amina [sad]; speed=0.9", "must come last")]
    [InlineData("A: Amina [sad", "isn't closed")]
    [InlineData("A: Amina []", "no mood")]
    [InlineData("A: Amina [a [b]", "can't contain")]
    public void ReportsVoiceMistakes(string entry, string message) {
        AssertError($"Title\nVoices\nMara: Nadia\n{entry}\nScript\nMara: Hi.", 4, message);
    }

    // The value is the whole rest of the line, so it can have semicolons and brackets.
    [Fact]
    public void ReadsTheMetadata() {
        CheckResult result = Parse(
            "Title\n[tempo=1.1]\n\nMETADATA\n\nauthor : Zoé Doe\n// Voices\nNarrator: The Cast\n" +
            "Cover: art/cover.jpg\nYear: 2026-12-21\nGenre: Audiobook\n" +
            "Description: A storm; a knock [at midnight].\nCopyright: © 2026\nPublisher: Me\n\n" +
            Header[7..] + "Mara: Hi.\n\nOld Tom: Hi.");
        Assert.Empty(result.Problems);
        Assert.Equal(new BookMetadata {
            Author = "Zoé Doe", Narrator = "The Cast", Cover = "art/cover.jpg",
            Year = "2026-12-21", Genre = "Audiobook",
            Description = "A storm; a knock [at midnight].", Copyright = "© 2026",
            Publisher = "Me",
        }, result.Script.Metadata);
        Assert.Equal(1.1, result.Script.Tempo);

        // They change nothing that is sent or heard.
        Script plain = Parse("Title\n[tempo=1.1]\n\n" + Header[7..] +
                             "Mara: Hi.\n\nOld Tom: Hi.").Script;
        Assert.Equal(BookMetadata.None, plain.Metadata);
        Assert.Equal(plain.Dialogs.Select(d => (d.Text, d.Tempo, d.Character.Name)),
                     result.Script.Dialogs.Select(d => (d.Text, d.Tempo, d.Character.Name)));
        Assert.Equal(plain.Dialogs.Select(d => d.Line + 12),
                     result.Script.Dialogs.Select(d => d.Line));
    }

    [Theory]
    [InlineData(": Me", "Expected 'Field: value'")]
    [InlineData("Author", "It is empty")]
    [InlineData("Writer: Me", "'Writer' isn't a metadata field. The fields are Author")]
    [InlineData("Author:", "It is empty")]
    [InlineData("Author: Me\nAUTHOR: You", "Author is already given on line 3", 4)]
    [InlineData("Year: 26", "It must be a year")]
    [InlineData("Year: 2026-02-30", "It must be a year")]
    public void ReportsMetadataMistakes(string lines, string message, int line = 3) {
        AssertError($"Title\nMetadata\n{lines}\nVoices\nMara: Nadia\nScript\nMara: Hi.", line,
                    message);
    }

    [Fact]
    public void ChecksTheCoverInTheScriptsFolder() {
        string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;
        try {
            byte[] text = Encoding.UTF8.GetBytes("Title\nMetadata\nCover: cover.jpg\n" +
                                                 "Voices\nMara: Nadia\nScript\nMara: Hi.");
            Problem problem = Assert.Single(ScriptParser.Parse(text, folder).Problems);
            Assert.Equal(3, problem.Line);
            Assert.Contains("The picture can't be used", problem.Message);
            // Without a folder, it isn't looked for.
            Assert.Empty(ScriptParser.Parse(text).Problems);
            File.WriteAllBytes(Path.Combine(folder, "cover.jpg"), [0xFF, 0xD8, 0xFF, 0xE0]);
            Assert.Equal("cover.jpg", ScriptParser.Parse(text, folder).Script.Metadata.Cover);
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void MultipliesTheTempos() {
        CheckResult result = Parse(
            "Title\n\n[Tempo = 1.25]\n\nVoices\n" +
            "A: Nadia; tempo=1.2; speed=1.1\nB: Amina\nScript\n" +
            "A: Hi.\n\nA: [sad; tempo=0.5] Hi.\n\nB: Hi.\n\nB: [TEMPO=1.6] Hi.");
        Assert.Empty(result.Problems);
        Assert.Equal(1.25, result.Script.Tempo);
        Assert.Equal([1.5, 0.75, 1.25, 2], result.Script.Dialogs.Select(d => d.Tempo));
        Assert.Equal(1.1, result.Script.Dialogs[0].Speed);
        Assert.Equal(1, Parse(Header + "Mara: Hi.\n\nOld Tom: Hi.").Script.Dialogs[0].Tempo);
    }

    // The title's is for everything, and a section's only for what is in it. So the seconds can be
    // changed by themselves.
    [Fact]
    public void ASectionsTempoIsOnlyForThatSection() {
        Script script = Parse("Title\n[tempo=2]\nVoices\n[tempo=0.5]\nA: B\nC: D; tempo=1.5\n" +
                              "Sounds\n[tempo=0.75]\ne: e.mp3\nf: f.mp3; tempo=0.5\n" +
                              "Script\nA: Hi.\n\nC: Hi.\n\n{e}\n\n{f}").Script;
        Assert.Equal(2, script.Tempo);
        Assert.Equal([1, 1.5], script.Dialogs.Select(dialog => dialog.Tempo));
        Assert.Equal([1.5, 0.75], script.Sounds.Select(sound => sound.Tempo));
    }

    // The result can be more than any one of them can be.
    [Fact]
    public void MultipliesTheVolumes() {
        Script script = Parse("Title\n[tempo=1.5; volume=50]\nVoices\n[Volume = 200]\nA: B\n" +
                              "C: D; volume=200\nSounds\n[volume=40]\ne: e.mp3\n" +
                              "f: f.mp3; volume=50\nScript\nA: Hi.\n\nC: [volume=150] Hi.\n\n" +
                              "{e}\n\n{f; volume=200}").Script;
        Assert.Equal([100, 300], script.Dialogs.Select(dialog => dialog.Volume));
        Assert.Equal([20, 10], script.Sounds.Select(sound => sound.Volume));
        Assert.Equal([20, 20], script.Blocks.OfType<Cue>().Select(cue => cue.Volume));
    }

    // A sound can be out of range without a tempo of its own.
    [Theory]
    [InlineData("A: B\n[tempo=1]\nSounds\ne: e.mp3", 5, "straight under the heading")]
    [InlineData("A: B\nSounds\ne: e.mp3\n[tempo=1]", 7, "straight under the heading")]
    [InlineData("A: B\nSounds\n[tempo=1.5]\ne: e.mp3", 7, "multiply to 3,")]
    [InlineData("[tempo=0.2]\nA: B\nSounds\ne: e.mp3", 4, "not '0.2'")]
    [InlineData("[volume=201]\nA: B\nSounds\ne: e.mp3", 4, "from 0 to 200, not '201'")]
    [InlineData("A: B\nSounds\n[tone=2]\ne: e.mp3", 6, "tempo=number and volume=number")]
    public void ReportsMistakesInASectionsOptions(string sections, int line, string message) {
        AssertError($"Title\n[tempo=2]\nVoices\n{sections}\nScript\nA: Hi.\n\n{{e}}", line,
                    message);
    }

    [Fact]
    public void AddsThePitches() {
        Script script = Parse("Title\nVoices\n[Pitch = -1]\nA: Nadia; pitch=-5.5\nB: Amina\n" +
                              "Script\nA: Hi.\n\nA: [sad; pitch=2] Hi.\n\nB: Hi.\n\n" +
                              "B: [PITCH=+12] Hi.").Script;
        Assert.Equal([-6.5, -4.5, -1, 11], script.Dialogs.Select(d => d.Pitch));
        Assert.Equal(0, Parse(Header + "Mara: Hi.\n\nOld Tom: Hi.").Script.Dialogs[0].Pitch);
    }

    // Each can be in range when their sum isn't. Only speech can have one.
    [Theory]
    [InlineData("[pitch=13]\nA: B", "A: Hi.", 3, "pitch must be a number from -12 to 12, not '13'")]
    [InlineData("[pitch=-4]\nA: B; pitch=-5", "A: [pitch=-4] Hi.", 6,
                "The pitches of all the voices, the character and the dialog add up to -13, " +
                "which must be from -12 to 12.")]
    [InlineData("[tone=1]\nA: B", "A: Hi.", 3, "tempo=number, pitch=number and volume=number")]
    [InlineData("A: B\nSounds\n[pitch=1]\ne: e.mp3", "A: Hi.\n\n{e}", 5,
                "isn't an option of all the sounds")]
    [InlineData("A: B\nSounds\ne: e.mp3; pitch=1", "A: Hi.\n\n{e}", 5, "isn't a sound option")]
    public void ReportsPitchMistakes(string voices, string script, int line, string message) {
        AssertError($"Title\nVoices\n{voices}\nScript\n{script}", line, message);
    }

    // Only what is really wrong is reported, and where it is.
    [Theory]
    [InlineData("", "tempo=3", 5, "tempo must be a number from 0.5 to 2, not '3'")]
    [InlineData("tempo=0.4", "", 3, "tempo must be a number from 0.5 to 2, not '0.4'")]
    [InlineData("tempo=1.5", "tempo=1.5", 5,
                "The tempos of the script, all the voices, the character and the dialog multiply " +
                "to 2.25, which must be from 0.5 to 2.")]
    public void ReportsTempoMistakes(string voice, string dialog, int line, string message) {
        AssertError($"Title\nVoices\nA: B{(voice == "" ? "" : "; " + voice)}\nScript\n" +
                    $"A: {(dialog == "" ? "" : $"[{dialog}] ")}Hi.", line, message);
    }

    [Fact]
    public void ReadsVoiceOptions() {
        CheckResult result = Parse(
            "Title\nVoices\n" +
            "A: Nadia; speed=0.95; volume=80; language=en [wry, a little tired]\n" +
            "B: Nadia;LANGUAGE = FR;Volume=0;speed=1.5[Sad]\n" +
            "C: Amina [whispering]\n" +
            "D: Amina\n" +
            "Script\nA: Hi.\n\nB: Hi.\n\nC: Hi.\n\nD: Hi.");

        Assert.Empty(result.Problems);
        Assert.Equal([
            new Character("A", "Nadia", 3) {
                Speed    = 0.95,
                Volume   = 80,
                Language = "en",
                Mood     = "wry, a little tired",
            },
            new Character("B", "Nadia", 4) {
                Speed    = 1.5,
                Volume   = 0,
                Language = "fr",
                Mood     = "sad",
            },
            new Character("C", "Amina", 5) { Mood = "whispering" },
            new Character("D", "Amina", 6),
        ], result.Script.Characters);
        Assert.Equal(["[wry, a little tired] Hi.", "[sad] Hi.", "[whispering] Hi.", "Hi."],
                     result.Script.Dialogs.Select(d => d.RequestText));
    }

    // A clone reads out what is in square brackets, so it can't have a mood anywhere, but the
    // settings in the first brackets aren't sent, so it can have those.
    [Theory]
    [InlineData("Dad: clone_Dad [sad]", "Dad: Hi.", 3, "'Dad' has a cloned voice, so can't")]
    [InlineData("Dad: CLONE_42 [sad]", "Dad: Hi.", 3, "can't have a default mood")]
    [InlineData("Dad: clone_Dad", "Dad: [sad] Hi.", 5, "this dialog can't have a mood")]
    [InlineData("Dad: clone_Dad", "Dad: [sad; speed=0.9] Hi.", 5, "can still have a speed")]
    [InlineData("Dad: clone_Dad", "Dad: Hi. [laugh]", 5, "reads out whatever")]
    public void ReportsMoodsForAClone(string voice, string block, int line, string message) {
        AssertError($"Title\nVoices\n{voice}\nScript\n{block}", line, message);
    }

    [Fact]
    public void AClonesDialogCanHaveSettings() {
        CheckResult result = Parse(
            "Title\nVoices\nDad: clone_Dad; speed=0.9\nScript\n" +
            "Dad: [speed=1.2; volume=50; delay=1; pause=0] Hi.");
        Assert.Empty(result.Problems);
        Dialog dialog = Assert.Single(result.Script.Dialogs);
        Assert.Equal(("Hi.", 1.2, 50.0), (dialog.RequestText, dialog.Speed, dialog.Volume));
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
    [InlineData("Mara: [sad] [happy; speed=1] Hi.", 10, "Only the first")]
    [InlineData("Mara: Hi [sad] there.\nSo [pause=1] hi.", 11, "Only the first")]
    [InlineData("Mara: [sad] Hi.\n[ ] Hi.", 11, "no mood")]
    [InlineData("Mara: Hi.\n[speed=2] Hi.", 11, "from 0.5 to 1.5")]
    [InlineData("Mara: [sad] Hi.\nSo [happy hi.", 11, "isn't closed")]
    [InlineData("Mara: Hi.\nSo happy] hi.", 11, "closes nothing")]
    [InlineData("Mara: [a [b] Hi.", 10, "isn't closed")]
    [InlineData("Mara: [sad] [happy]", 10, "no words")]
    [InlineData("Mara: [] Hi.", 10, "no directions")]
    [InlineData("Mara: [sad, speed=0.8] Hi.", 10, "Use a semicolon")]
    [InlineData("Mara: [; speed=1] Hi.", 10, "semicolon without")]
    [InlineData("Mara: [speed=1; sad] Hi.", 10, "a mood, which comes first")]
    [InlineData("Mara: [tone=1] Hi.", 10, "'tone=1' isn't a direction")]
    [InlineData("Mara: [speed=1; speed=1] Hi.", 10, "more than once")]
    [InlineData("Mara: [speed=NaN] Hi.", 10, "from 0.5 to 1.5")]
    [InlineData("Mara: [delay=soon] Hi.", 10, "The delay must be a number of seconds")]
    [InlineData("Mara: [take=0] Hi.", 10, "The take must be a whole number from 1 to 99")]
    [InlineData("Mara: [take=1.5] Hi.", 10, "whole number")]
    [InlineData("Mara: [take=100] Hi.", 10, "whole number")]
    [InlineData("Mara: [sad, take=2] Hi.", 10, "Use a semicolon")]
    [InlineData("Mara: [sad; pause=-1] Hi.", 10, "of seconds, 0 or more")]
    [InlineData("Mara: [delay=-1] Hi.", 10, "no dialog or sound before")]
    [InlineData("{knock}", 10, "'knock' isn't listed in Sounds")]
    [InlineData("{}", 10, "no sound in them")]
    [InlineData("{knock", 10, "isn't closed")]
    [InlineData("Mara: Hi.\nCome {knock} in.", 11, "on a line of its own")]
    [InlineData("{knock}\nHi.", 10, "on a line of its own")]
    [InlineData("{knock} {knock}", 10, "on a line of its own")]
    public void ReportsDialogMistakes(string block, int line, string message) {
        AssertError(Header + block, line, message);
    }

    [Fact]
    public void DirectionsReplaceTheDefaultsAndMultiplyTheVolume() {
        CheckResult result = Parse(
            "Title\nVoices\nA: Nadia; speed=0.9; volume=80 [wry]\nScript\n" +
            "A: [SAD] Hi.\n\nA:\n[slowly, with\nmenace; Volume = 50]\nSit\ndown.\n\n" +
            "A: [speed=1.2]Hi.");
        Assert.Empty(result.Problems);
        Assert.Equal(["[sad] Hi.", "[slowly, with menace] Sit down.", "[wry] Hi."],
                     result.Script.Dialogs.Select(d => d.RequestText));
        Assert.Equal([0.9, 0.9, 1.2], result.Script.Dialogs.Select(d => d.Speed.Value));
        Assert.Equal([80, 40, 80], result.Script.Dialogs.Select(d => d.Volume));
    }

    // The first brackets can have settings wherever they are. The character's mood is only for
    // dialogs that don't start with one.
    [Theory]
    [InlineData("[sad] Hi. [slowly, with menace] Bye.", "[sad] Hi. [slowly, with menace] Bye.")]
    [InlineData("[sigh][SAD] [ a bit\nhappier ] Hi.", "[sigh] [sad] [a bit happier] Hi.")]
    [InlineData("Hi. [Sad] Bye. [laugh]", "[wry] Hi. [sad] Bye. [laugh]")]
    [InlineData("[speed=0.8] [sad] Hi.", "[sad] Hi.", 0.8)]
    [InlineData("[speed=0.8] Hi. [sad] Bye.", "[wry] Hi. [sad] Bye.", 0.8)]
    [InlineData("Hi. [sad; speed=0.8] Bye. [happy] So.", "[wry] Hi. [sad] Bye. [happy] So.", 0.8)]
    [InlineData("Hi.\n[speed=0.8]\nBye.", "[wry] Hi. Bye.", 0.8)]
    public void MoodsCanBeAnywhere(string words, string sent, double? speed = null) {
        CheckResult result = Parse($"Title\nVoices\nA: Amina [wry]\nScript\nA: {words}");
        Assert.Empty(result.Problems);
        Dialog dialog = Assert.Single(result.Script.Dialogs);
        Assert.Equal((sent, speed), (dialog.RequestText, dialog.Speed));
    }

    // Otherwise a stray blank would have the speech generated again. A space that doesn't break is
    // there on purpose.
    [Theory]
    [InlineData("Hi.  Come \t in.", "[very sad] Hi. Come in.")]
    [InlineData("Hi. [a  bit   happier]  Bye.", "[very sad] Hi. [a bit happier] Bye.")]
    [InlineData("[so \t so]  Hi.", "[so so] Hi.")]
    [InlineData("Hi, Siobhan.", "[very sad] Hi, shi vawn.")]
    [InlineData("Hi\u00a0!", "[very sad] Hi\u00a0!")]
    public void RunsOfBlanksAreSentAsOne(string words, string sent) {
        CheckResult result = Parse("Title\nVoices\nA: Amina [very  sad]\nPronunciations\n" +
                                   $"Siobhan: shi   vawn\nScript\nA: {words}");
        Assert.DoesNotContain(result.Problems, p => p.Severity == Severity.Error);
        Assert.Equal(sent, Assert.Single(result.Script.Dialogs).RequestText);
    }

    // A script with a sound on line 5, and "block" on line 7.
    static string WithSound(string sound, string block) {
        return $"Title\nVoices\nA: B\nSounds\n{sound}\nScript\n{block}\n\nA: Hi.";
    }

    [Theory]
    [InlineData("knock", "Expected 'name: path to file'")]
    [InlineData("knock:", "no file")]
    [InlineData("a;b: k.mp3", "can't contain")]
    [InlineData("knock: k.mp3; tempo=2.5", "tempo must be a number from 0.5 to 2, not '2.5'")]
    [InlineData("knock: k.mp3; loud", "'loud' isn't a sound option")]
    [InlineData("knock: k.mp3; speed=1", "'speed=1' isn't a sound option")]
    [InlineData("knock: k.mp3;", "no option after it")]
    [InlineData("knock: k.mp3, volume=50", "Use a semicolon")]
    [InlineData("knock: k.mp3; volume=50; volume=50", "more than once")]
    [InlineData("knock: k.mp3; volume=201", "from 0 to 200")]
    [InlineData("knock: k.mp3; trim-start=-1", "of seconds, 0 or more")]
    [InlineData("Pause: k.mp3", "can't be called 'Pause'")]
    [InlineData("pause 2: k.mp3", "can't be called 'pause 2'")]
    [InlineData("knock: k.mp3\nKNOCK: k.mp3", "already listed on line 5")]
    public void ReportsSoundMistakes(string sound, string message) {
        AssertError(WithSound(sound, ""), sound.Contains('\n') ? 6 : 5, message);
    }

    [Theory]
    [InlineData("{knock; loud}", "'loud' isn't a cue option")]
    [InlineData("{knock; under=1}", "isn't a cue option")]
    [InlineData("{knock;}", "no option after it")]
    [InlineData("{knock; under; under}", "more than once")]
    [InlineData("{knock, volume=50}", "Use a semicolon")]
    [InlineData("{knock; volume=201}", "from 0 to 200")]
    [InlineData("{knock; loop=-1}", "of seconds, 0 or more")]
    [InlineData("{knock; ramp-start}", "isn't a cue option")]
    [InlineData("{knock; ramp-end=-1}", "ramp-end must be a number of seconds, 0 or more")]
    [InlineData("{knock; wait; ramp-start=1}", "can't have other options")]
    [InlineData("{knock; stop; ramp-end=1}", "can't have a ramp-end. Use ramp-start")]
    [InlineData("{knock; stop; under}", "needs a ramp-start")]
    [InlineData("{knock; loop=0; ramp-end=1}", "no time for a ramp")]
    [InlineData("{knock; loop=3; ramp-start=2; ramp-end=1.5}",
                "take 3.5 seconds, but the loop only 3.")]
    [InlineData("{knock; loop}", "loop forever")]
    [InlineData("{knock; stop; volume=50}", "can't have other options")]
    [InlineData("{knock; under; loop}\n\n{knock; wait}", "wait forever, because the cue on line 7")]
    [InlineData("{pause}", "needs a number of seconds")]
    [InlineData("{pause -1}", "of seconds, 0 or more")]
    [InlineData("{pause 1; under}", "'under' isn't a pause option")]
    [InlineData("{pause, seconds=1}", "Use a semicolon")]
    [InlineData("{pause 1}\n\nA: [delay=-1] Hi.", "no dialog or sound before")]
    // The sound plays under the script, so nothing waits for it to end.
    [InlineData("{knock; under}\n\nA: [delay=-1] Hi.", "no dialog or sound before")]
    public void ReportsCueMistakes(string block, string message) {
        AssertError(WithSound("knock: k.mp3", block), block.Contains('\n') ? 9 : 7, message);
    }

    [Fact]
    public void ReadsSoundsCuesAndTiming() {
        CheckResult result = Parse(WithSound(
            "Big Storm: my sounds/a, b.wav; trim-end=1.5; VOLUME=80; trim-start=0.25",
            "{big storm; loop; under; volume=50}\n\nA: [pause=0; delay=1.5] Hi.\n\n" +
            "{BIG STORM; stop}\n\n{big storm; loop=2.5}\n\nA: [delay=-0.5] Hi."));
        Assert.Empty(result.Problems);
        var sound = new Sound("Big Storm", "my sounds/a, b.wav", 5) {
            Volume    = 80,
            TrimStart = 0.25,
            TrimEnd   = 1.5,
        };
        Character a = result.Script.Characters[0];
        Assert.Equal([sound], result.Script.Sounds);
        Assert.Equal([
            new Cue(sound, 7) { Under = true, Loop = true, Volume = 40 },
            new Dialog(a, "Hi.", 9) { Delay = 1.5, Pause = 0 },
            new Cue(sound, 11) { Stop = true },
            new Cue(sound, 13) { Loop = true, LoopSeconds = 2.5 },
            new Dialog(a, "Hi.", 15) { Delay = -0.5 },
            new Dialog(a, "Hi.", 17),
        ], result.Script.Blocks);
    }

    [Theory]
    [InlineData("{knock; stop}", 7)]
    [InlineData("{knock}\n\n{knock; stop}", 9)]
    [InlineData("{knock; under}\n\n{knock; stop}\n\n{knock; stop}", 11)]
    [InlineData("{knock; wait}", 7, "nothing to wait for")]
    [InlineData("{knock; under; loop}\n\n{knock; stop}\n\n{knock; wait}", 11,
                "nothing to wait for")]
    [InlineData("{knock; under}\n\n{knock; wait}\n\n{knock; stop}", 11)]
    public void WarnsIfThereIsNothingToStopOrWaitFor(string blocks, int line,
                                                     string message = "nothing to stop") {
        CheckResult result = Parse(WithSound("knock: k.mp3", blocks));
        Assert.NotNull(result.Script);
        Problem warning = Assert.Single(result.Problems);
        Assert.Equal((Severity.Warning, line), (warning.Severity, warning.Line));
        Assert.Contains(message, warning.Message);
    }

    [Fact]
    public void ReadsRamps() {
        CheckResult result = Parse(WithSound("knock: k.mp3",
            "{knock; loop=3; ramp-start=1.5; Ramp-End = 1.5}\n\n{knock; loop=0}\n\n" +
            "{knock; under; loop; ramp-end=2}\n\n{knock; stop; under; ramp-start=4}\n\n" +
            "{knock; stop; ramp-start=2}\n\nA: [delay=-1] Hi."));
        Assert.Empty(result.Problems);
        Sound knock = result.Script.Sounds[0];
        Assert.Equal([
            new Cue(knock, 7) { Loop = true, LoopSeconds = 3, RampStart = 1.5, RampEnd = 1.5 },
            new Cue(knock, 9) { Loop = true, LoopSeconds = 0 },
            new Cue(knock, 11) { Under = true, Loop = true, RampEnd = 2 },
            new Cue(knock, 13) { Stop = true, Under = true, RampStart = 4 },
            new Cue(knock, 15) { Stop = true, RampStart = 2 },
        ], result.Script.Blocks.Where(block => block is not Dialog));
    }

    // A sound can be waited for while a ramp stops it, but not after that.
    [Theory]
    [InlineData("{knock; under; loop}\n\n{knock; stop; under; ramp-start=1}\n\n{knock; wait}", 0)]
    [InlineData("{knock; under; loop}\n\n{knock; stop; ramp-start=1}\n\n{knock; wait}", 11,
                "nothing to wait for")]
    [InlineData("{knock; stop; under; ramp-start=1}\n\n{knock; stop}", 9, "nothing to stop")]
    [InlineData("{knock; loop=0}", 7, "does nothing")]
    [InlineData("{knock}\n\n{knock; loop=0}\n\n{knock}", 9, "does nothing")]
    [InlineData("{knock; loop=0}\n\n{knock; loop=1}", 0)]
    public void WarnsAboutRampsAndMoments(string blocks, int line, string message = "") {
        CheckResult result = Parse(WithSound("knock: k.mp3", blocks));
        Assert.NotNull(result.Script);
        Assert.Equal(line, result.Problems.LastOrDefault()?.Line ?? 0);
        Assert.Contains(message, result.Problems.LastOrDefault()?.Message ?? "");
    }

    [Fact]
    public void ReadsWaitsAndPauses() {
        CheckResult result = Parse(WithSound("knock: k.mp3",
            "{knock; under; loop=3}\n\n{KNOCK; Wait}\n\nA: [delay=-1] Hi.\n\n" +
            "{ Pause  12.38 }"));
        Assert.Empty(result.Problems);
        Sound knock = result.Script.Sounds[0];
        Assert.Equal([
            new Cue(knock, 7) { Under = true, Loop = true, LoopSeconds = 3 },
            new Cue(knock, 9) { Wait = true },
            new PauseCue(12.38, 13),
        ], result.Script.Blocks.Where(block => block is not Dialog));
    }

    [Fact]
    public void ChecksTheFilesOfSounds() {
        string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;
        try {
            File.WriteAllBytes(Path.Combine(folder, "k.mp3"), FakeMp3.Clip(10)); // 0.24 seconds
            File.WriteAllText(Path.Combine(folder, "text.mp3"), "This is text.");
            void Check(string sound, string message) {
                byte[] file = Encoding.UTF8.GetBytes(WithSound("knock: " + sound, "{knock}"));
                CheckResult result = ScriptParser.Parse(file, folder);
                if(message is null) {
                    Assert.Empty(result.Problems);
                    return;
                }
                Problem error = Assert.Single(result.Problems);
                Assert.Equal((Severity.Error, 5), (error.Severity, error.Line));
                Assert.Contains(message, error.Message);
            }
            Check("k.mp3; trim-start=0.1; trim-end=0.1", null);
            Check("k.mp3; trim-start=0.2; trim-end=0.1", "Nothing is left");
            Check("other.mp3", "There is no file");
            Check("text.mp3", "isn't an MP3");
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void ReportsEveryMistakeInLineOrder() {
        CheckResult result =
            Parse("Title\nVoices\nA: B; speed=9\nScript\nA: [] Hi.\n\nNobody: Hi.");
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
        Assert.Equal(new Problem(Severity.Warning, 5, "'knock' is never used in the script."),
                     Assert.Single(Parse(WithSound("knock: k.mp3", "")).Problems));
    }

    // A bookmark is only for the GUI, so it changes nothing.
    [Theory]
    [InlineData("Mara: [#mark] Hi.", "Mara: Hi.")]
    [InlineData("Mara: [speed=0.9; #Mark] Hi.", "Mara: [speed=0.9] Hi.")]
    [InlineData("Mara: [sad; speed=0.9; #mark] Hi.", "Mara: [sad; speed=0.9] Hi.")]
    [InlineData("Mara: Hi. [#mark] Bye.", "Mara: Hi. Bye.")]
    [InlineData("Dad: [#mark] Hi.", "Dad: Hi.")]
    [InlineData("{bell; under; #mark}\n\n{bell; wait; #mark}\n\nMara: Hi.",
                "{bell; under}\n\n{bell; wait}\n\nMara: Hi.")]
    [InlineData("{bell; under; loop}\n\n{bell; stop; #mark}\n\nMara: Hi.",
                "{bell; under; loop}\n\n{bell; stop}\n\nMara: Hi.")]
    [InlineData("{pause 2; #mark}\n\nMara: Hi.", "{pause 2}\n\nMara: Hi.")]
    [InlineData("Mara: [#mark foobar is my name] Hi.", "Mara: Hi.")]
    [InlineData("Mara: [sad; #mark Act 2; speed=3,\nvolume=9: go] Hi.", "Mara: [sad] Hi.")]
    [InlineData("{bell; under; #mark Act 2, volume=3}\n\n{pause 2; #mark a; b}\n\nMara: Hi.",
                "{bell; under}\n\n{pause 2}\n\nMara: Hi.")]
    public void ABookmarkChangesNothing(string marked, string plain) {
        const string start = "Title\n\nVoices\n\nMara: Nadia [happy]\nDad: clone_Dad\n\n" +
                             "Sounds\n\nbell: b.mp3\n\nScript\n\n";
        CheckResult result = Parse(start + marked);
        Assert.DoesNotContain(result.Problems, p => p.Severity == Severity.Error);
        Script expected = Parse(start + plain).Script;
        Assert.Equal(expected.Blocks, result.Script.Blocks);
        Assert.Equal(expected.Dialogs.Select(dialog => dialog.RequestText),
                     result.Script.Dialogs.Select(dialog => dialog.RequestText));
    }

    [Fact]
    public void AMoodCanComeAfterABookmark() {
        Script script = Parse(Header + "Mara: [#mark] [sad] Hi.").Script;
        Assert.Equal("[sad] Hi.", Assert.Single(script.Dialogs).RequestText);
    }

    [Theory]
    [InlineData("Mara: [#mark; #mark] Hi.", "'#mark' has to come last")]
    [InlineData("Mara: [sad] Hi. [#mark] Bye.", "is a bookmark, not a mood")]
    [InlineData("Mara: [sad] [#mark] Hi.", "is a bookmark, not a mood")]
    [InlineData("Mara: [#mark; speed=0.9] Hi.", "'#mark' has to come last")]
    [InlineData("Mara: [#mark=3] Hi.", "'#mark=3' isn't a direction")]
    [InlineData("{pause 2; #mark; #mark}\n\nMara: Hi.", "'#mark' has to come last")]
    public void ReportsBookmarkMistakes(string block, string message) {
        AssertError(Header + block, 10, message);
    }

    [Fact]
    public void ADefaultMoodCantBeABookmark() {
        AssertError("Title\nVoices\nA: B [#mark]\nScript\nA: Hi.", 3, "can't be a default mood");
    }

    [Fact]
    public void ReadsChaptersAndSections() {
        Script script = Parse(Header + "## One\n\nMara: Hi.\n\n###  Two: [a] {b} \n\n" +
                              "Old Tom: # Hi.").Script;
        Assert.Equal([
            new Division(DivisionLevel.Chapter, "One", 10),
            new Division(DivisionLevel.Section, "Two: [a] {b}", 14),
        ], script.Blocks.OfType<Division>());
        Assert.Equal(["Hi.", "# Hi."], script.Dialogs.Select(dialog => dialog.RequestText));
    }

    [Theory]
    [InlineData("##\n\nMara: Hi.", 10, "The chapter needs a title")]
    [InlineData("#### One\n\nMara: Hi.", 10, "A heading here starts with '##'")]
    [InlineData("# One\n\nMara: Hi.", 10, "A heading here starts with '##'")]
    [InlineData("## One\nMara: Hi.", 11, "There must be a blank line after a heading")]
    [InlineData("Mara: Hi.\n## One", 11, "A heading needs a blank line before it")]
    public void ReportsHeadingMistakes(string blocks, int line, string message) {
        AssertError(Header + blocks, line, message);
    }

    [Theory]
    [InlineData("The Visitor", "The Visitor")]
    [InlineData("#  The Visitor", "The Visitor")]
    [InlineData("# #5", "#5")]
    [InlineData("#1 Fan", "#1 Fan")]
    public void TheTitleCanHaveASign(string line, string title) {
        Script script = Parse(line + Header["Title".Length..] + "Mara: [#title]").Script;
        Assert.Equal(title, script.Title);
        Assert.Equal(title, Assert.Single(script.Dialogs).RequestText);
    }

    [Fact]
    public void ASignIsNotATitle() {
        AssertError("#" + Header["Title".Length..] + "Mara: Hi.", 1, "The title is missing");
    }

    [Fact]
    public void NumbersHeadingsAndWhatRefersToThem() {
        Script script = Parse(Header + string.Join("\n\n", [
            "### Before #", "Mara: [###], [###title].", "## The Storm", "## Chapter # [a] {b}",
            "### Section #", "### Dawn", "Mara: [sad; speed=0.9] [##TITLE]: [ ### ] [sigh] [##].",
        ])).Script;
        Assert.Equal(["Before 1", "The Storm", "Chapter 2 [a] {b}", "Section 2.1", "Dawn"],
                     script.Blocks.OfType<Division>().Select(division => division.Title));
        Assert.Equal(["1, Before 1.", "[sad] Chapter 2 (a) (b): 2.2 [sigh] 2."],
                     script.Dialogs.Select(dialog => dialog.RequestText));
        Assert.Equal(0.9, script.Dialogs.Last().Speed);
    }

    [Theory]
    [InlineData("Mara: Hi.\n[#] there.", 11, "which has no number")]
    [InlineData("Mara: Hi [##].", 10, "there is no chapter before it")]
    [InlineData("### A\n\n## B\n\nMara: Hi [###].", 14, "no section before it in this chapter")]
    [InlineData("## B\n\nMara: Hi [##name].", 12, "doesn't refer to a heading")]
    public void ReportsReferenceMistakes(string blocks, int line, string message) {
        AssertError(Header + blocks, line, message);
    }

    [Fact]
    public void ANameCanStartWithANumberSign() {
        const string start = "Title\nVoices\n";
        Script script = Parse(start + "#1: Nadia\nScript\n\n#1: Hi.").Script;
        Assert.Equal("#1", Assert.Single(script.Dialogs).Character.Name);
        AssertError(start + "A: B\n## 1: Nadia\nScript\n\nA: Hi.", 4, "is a heading");
    }
}
