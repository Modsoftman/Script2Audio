// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for putting a copy of another script in a chapter: that everything in it arrives, that only
// what really differs is asked about, and that the other script is left alone.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

public sealed class ScriptImporterTests: IDisposable {
    const string Book =
        "Book\n\nMetadata\n\nAuthor: Jane\nCover: art/a.png\n\n" +
        "Voices\n\n// Ours\nMara: Nadia; volume=80\nTom: Victor\n\n" +
        "Sounds\n\nknock: sounds/knock.wav\n\nPronunciations\n\nGull: gawl\n\n" +
        "Script\n\n## First\n\nMara: One.\n\n{knock}\n\n## Empty\n\n## Last\n\nTom: Four.\n";

    readonly string folder = Directory.CreateTempSubdirectory("script2audio").FullName;

    ScriptDocument document;
    ScriptFiles files;

    // What goes on after the last import.
    IReadOnlyList<string> stillPlaying;

    public ScriptImporterTests() {
        Write("book/book.s2a", Book);
        (document, files) = ScriptFiles.Open(PathOf("book/book.s2a"));
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);

    string PathOf(string name) => Path.Combine(folder, name);

    void Write(string name, string text) {
        Directory.CreateDirectory(Path.GetDirectoryName(PathOf(name)));
        File.WriteAllText(PathOf(name), text);
    }

    string Read(string name) => File.ReadAllText(PathOf(name));

    // Imports the script with "text", which is in another folder, and answers every conflict with
    // "choice" and the name that is suggested. Returns the conflicts.
    IReadOnlyList<ImportConflict> Import(string text,
                                         ImportChoice choice = ImportChoice.KeepOwn) {
        Write("other/other.s2a", text);
        ScriptImporter importer = ScriptImporter.Open(PathOf("other/other.s2a"));
        ScriptEntry heading = document.Entries.Single(entry => entry.Title == "Empty");
        IReadOnlyList<ImportConflict> conflicts =
            importer.FindConflicts(document, PathOf("book"), heading);
        foreach(ImportConflict conflict in conflicts) {
            conflict.Choice = choice;
            if(conflict.CanRename) {
                conflict.NewName = importer.SuggestName(conflict);
                Assert.Null(importer.DescribeMistake(conflict, conflict.NewName));
            }
        }
        importer.Apply(heading);
        stillPlaying = importer.StillPlaying;
        Assert.Equal(text, Read("other/other.s2a"));
        return conflicts;
    }

    static string With(string script, string voices = "Mara: Nadia; volume=80") {
        return $"Other #\n\nVoices\n\n{voices}\n\nScript\n\n{script}";
    }

    // The entries between the first chapter and the last, which were there before.
    string[] Imported => document.Entries.Select(entry => entry.Text)
        .SkipWhile(text => text != "{knock}").Skip(1)
        .TakeWhile(text => text != "## Last").ToArray();

    string Written => Encoding.UTF8.GetString(ScriptDocumentFile.Write(document));

    // A name that is given in a cue is only for that, so one that both scripts have is listed.
    [Theory]
    [InlineData("", "{knock: [wind]; under}|{knock; stop}", "knock: [wind]", "{knock; under}")]
    [InlineData("{gale: [surf]; under}", "{gale: [wind]; under}|{gale; stop}", "gale: [wind]",
                "{gale; under}")]
    [InlineData("", "{gale: [wind]; under}|{gale; stop}", null, "{gale: [wind]; under}")]
    public void ANameInACueCanClash(string own, string imported, string sound, string cue) {
        if(own != "") document.Entries.Insert(0, new ScriptEntry(document, own));
        IReadOnlyList<ImportConflict> conflicts = Import(
            With("## A\n\n" + imported.Replace("|", "\n\n") + "\n"), ImportChoice.RenameImported);
        Assert.Equal(sound is null ? 0 : 1, conflicts.Count);
        string name = sound?.Split(':')[0];
        Assert.Equal(sound is null ? cue : cue.Replace(name, name + " 2"), Imported[1]);
        if(sound is not null) {
            Assert.Contains(sound.Replace(name, name + " 2"), document.Sounds.Select(s => s.Text));
        }
        Assert.DoesNotContain(ScriptDocumentChecker.Check(document, PathOf("book")),
                              problem => problem.Message.Contains("twice"));
        if(own != "") Assert.Equal("{gale; under}", document.Entries[0].Text);
    }

    [Theory]
    [InlineData("## A\n\nMara: Two.\n\n## B\n\nMara: Three.\n",
                "## A|Mara: Two.|## B|Mara: Three.")]
    [InlineData("// Touches\n## A\n\nMara: Two.\n", "// Touches\n## A|Mara: Two.")]
    [InlineData("// Alone\n\n## B\n", "## Other #|// Alone|## B")]
    [InlineData("", "## Other #")]
    public void NamesTheFirstChapter(string script, string expected) {
        Assert.Empty(Import(With(script)));
        Assert.Equal(expected.Split('|'), Imported);
        Assert.Equal("Tom: Four.", document.Entries[^1].Text);
    }

    // Opens the script with "script" in place of its first chapter.
    void Reopen(string script) {
        Write("book/book.s2a", Book.Replace("## First\n\nMara: One.\n\n{knock}", script));
        (document, files) = ScriptFiles.Open(PathOf("book/book.s2a"));
    }

    [Theory]
    [InlineData("{knock; under; loop; volume=40}", "{knock; stop}")]
    [InlineData("{gale: [wind]; under; loop}", "{gale; stop}")]
    [InlineData("{[wind]; under; loop}", "Mara: Hi.")]
    public void AnExportedChapterComesBackTheSame(string cue, string chapter) {
        Reopen($"## First\n\n{cue}\n\n## Empty\n\n{chapter}\n\n{{knock}}");
        // The one that is there already is the chapter to export.
        document.Entries.Remove(document.Entries.Last(entry => entry.Title == "Empty"));
        string before = Written;
        ScriptEntry heading = document.Entries.Single(entry => entry.Title == "Empty");
        string exported = Encoding.UTF8.GetString(ChapterExporter.Export(
            document, heading, PathOf("book"), PathOf("other/other.s2a")));
        Assert.Contains($"{cue}\n\n## Empty", exported);
        int next = document.Entries.IndexOf(heading) + 1;
        while(!document.Entries[next].StartsChapter) document.Entries.RemoveAt(next);
        Assert.Empty(Import(exported));
        Assert.Equal(before, Written);
        Assert.Empty(stillPlaying);
    }

    [Theory]
    [InlineData("{storm; under; loop}\n\n## A\n\nMara: Two.\n",
                "## A|{storm; under; loop}|Mara: Two.", "storm")]
    [InlineData("{storm; under; loop}\n\n## A\n\n{storm; stop}\n",
                "## A|{storm; under; loop}|{storm; stop}", "")]
    [InlineData("// Mine\n{storm; under; loop}\n\n## A\n",
                "## Other|// Mine\n{storm; under; loop}|## A", "storm")]
    [InlineData("{storm; under; loop}\n\nMara: Hi.\n\n## A\n",
                "## Other|{storm; under; loop}|Mara: Hi.|## A", "storm")]
    public void LoopsBeforeTheFirstChapterGoInIt(string script, string expected, string playing) {
        Assert.Empty(Import("Other\n\nVoices\n\nMara: Nadia; volume=80\n\nSounds\n\n" +
                            "storm: [wind]\n\nScript\n\n" + script));
        Assert.Equal(expected.Split('|'), Imported);
        Assert.Equal(playing, string.Join(", ", stillPlaying));
    }

    // Another sound with the same name isn't the one that is playing.
    [Theory]
    [InlineData(ImportChoice.KeepOwn, "## A")]
    [InlineData(ImportChoice.RenameImported, "## A|{knock 2; under; loop}")]
    public void ALoopFollowsWhatIsChosenForItsSound(ImportChoice choice, string expected) {
        Reopen("## First\n\n{knock; under; loop}\n\nMara: One.");
        Assert.Single(Import("Other\n\nSounds\n\nknock: [wind]\n\nScript\n\n" +
                             "{knock; under; loop}\n\n## A\n", choice));
        Assert.Equal(expected.Split('|'), document.Entries.Select(entry => entry.Text)
            .SkipWhile(text => text != "## A").TakeWhile(text => text != "## Last"));
    }

    [Fact]
    public void MergesWhatIsTheSameWithoutAsking() {
        Assert.Empty(Import(
            "Other\n// About it\n[tempo=1.0]\n\nMetadata\n\nauthor: Jane\n" +
            "Cover: ../book/art/a.png\nYear: 2026\n\n" +
            "Voices\n// Cast\n\n// Theirs\nMARA: Nadia; volume=80.0; speed=1\nAnn: Zoe\n\n" +
            "Sounds\n\nKnock: ../book/sounds/knock.wav; volume=100\nbell: bell.wav\n\n" +
            "Pronunciations\n\ngull: gawl\ngull: goéland; language=fr\n\n" +
            "Script\n\n## A\n\nMARA: Two.\n\n{Knock}\n\nTom: Hi.\n"));
        Assert.Equal(
            "Book\n\nMetadata\n\nAuthor: Jane\nCover: art/a.png\nYear: 2026\n\n" +
            "Voices\n\n// Ours\nMara: Nadia; volume=80\nTom: Victor\n\n// Cast\n\nAnn: Zoe\n\n" +
            "Sounds\n\nknock: sounds/knock.wav\nbell: ../other/bell.wav\n\n" +
            "Pronunciations\n\nGull: gawl\ngull: goéland; language=fr\n\n" +
            "Script\n\n## First\n\nMara: One.\n\n{knock}\n\n## A\n\n// About it\n\n" +
            "Mara: Two.\n\n{knock}\n\nTom: Hi.\n\n## Last\n\nTom: Four.\n", Written);
    }

    const string Different =
        "Other\n[tempo=1.2]\n\nMetadata\n\nAuthor: Joe\n\n" +
        "Voices\n[pitch=2]\n\nMara: Zoe\n\nSounds\n[volume=50]\n\nknock: knock.wav\n\n" +
        "Pronunciations\n\nGull: gull\n\nScript\n\n## A\n\nMara: Two.\n\n{knock}\n";

    [Fact]
    public void KeepsItsOwn() {
        Assert.Equal(7, Import(Different).Count);
        Assert.Equal(Book.Replace("## Empty", "## A\n\nMara: Two.\n\n{knock}"), Written);
    }

    [Fact]
    public void UsesTheImported() {
        Import(Different, ImportChoice.UseImported);
        Assert.Equal(
            "Book\n[tempo=1.2]\n\nMetadata\n\nAuthor: Joe\nCover: art/a.png\n\n" +
            "Voices\n[pitch=2]\n\n// Ours\nMara: Zoe\nTom: Victor\n\n" +
            "Sounds\n[volume=50]\n\nknock: ../other/knock.wav\n\nPronunciations\n\nGull: gull\n\n" +
            "Script\n\n## First\n\nMara: One.\n\n{knock}\n\n## A\n\nMara: Two.\n\n{knock}\n\n" +
            "## Last\n\nTom: Four.\n", Written);
    }

    [Theory]
    [InlineData(ImportChoice.RenameImported, "Mara", "knock", "Mara 2", "knock 2")]
    [InlineData(ImportChoice.RenameOwn, "Mara 2", "knock 2", "Mara", "knock")]
    public void RenamesOne(ImportChoice choice, string ownVoice, string ownSound,
                           string voice, string sound) {
        Import(Different, choice);
        Assert.Equal([$"{ownVoice}: One.", $"{{{ownSound}}}"],
                     document.Entries.Skip(1).Take(2).Select(entry => entry.Text));
        Assert.Equal([$"{voice}: Two.", $"{{{sound}}}"],
                     document.Entries.Skip(4).Take(2).Select(entry => entry.Text));
        Assert.Equal("Nadia", document.FindVoice(ownVoice).Voice);
        Assert.Equal("Zoe", document.FindVoice(voice).Voice);
        Assert.Equal("sounds/knock.wav", document.FindSound(ownSound).Path);
        Assert.Equal("../other/knock.wav", document.FindSound(sound).Path);
        Assert.Same(document.FindVoice(voice), document.Entries[4].Speaker);
    }

    [Fact]
    public void OffersOnlyNamesThatAreFree() {
        Write("other/other.s2a", With("Mara: Two.\n", "Mara: Zoe\nTom: Levi\nMara 2: Nadia"));
        ScriptImporter importer = ScriptImporter.Open(PathOf("other/other.s2a"));
        IReadOnlyList<ImportConflict> conflicts =
            importer.FindConflicts(document, PathOf("book"),
                                   document.Entries.Single(entry => entry.Title == "Empty"));
        Assert.Equal("Mara 3", importer.SuggestName(conflicts[0]));
        (conflicts[0].Choice, conflicts[0].NewName) = (ImportChoice.RenameOwn, "Ann");
        foreach(string name in new[] { " ", "tom", "MARA 2", "ann", "a:b", "// x", "# 1" }) {
            Assert.NotNull(importer.DescribeMistake(conflicts[1], name));
        }
        Assert.Null(importer.DescribeMistake(conflicts[1], "Old Tom"));
    }

    [Fact]
    public void CopiesTheFilesOfChapters() {
        const string storm = "## Storm\n[../other.s2a]\n\nMara: Two.\n";
        const string rain = "## Rain\r\n[../other/other.s2a]\r\n\r\nMara: Three.\r\n";
        Write("other/ch/storm.s2b", storm);
        Write("away/rain.s2b", rain);
        Write("book/ch/storm.s2b", "Something else");
        var history = new ScriptHistory(document, "");
        string text = With("// Before\n## [ch/storm.s2b]\n\n// After\n\n## [../away/rain.s2b]\n",
                           "Mara: Zoe");
        history.Do(() => Import(text, ImportChoice.RenameImported));

        // Nothing is on the disk until the script is saved.
        history.GoTo(0);
        Assert.Equal(Book, Written);
        history.GoTo(1);
        Assert.Equal(["storm.s2b"], Directory.GetFiles(PathOf("book"), "*.s2b",
            SearchOption.AllDirectories).Select(Path.GetFileName));

        Assert.Empty(files.FindConflicts(document));
        files.Save(document);
        Assert.Contains("// Before\n## [ch/storm_2.s2b]\n\n// After\n\n## [rain.s2b]\n\n## Last",
                        Read("book/book.s2a"));
        Assert.Equal("## Storm\n[../book.s2a]\n\nMara 2: Two.\n", Read("book/ch/storm_2.s2b"));
        Assert.Equal("## Rain\r\n[book.s2a]\r\n\r\nMara 2: Three.\r\n", Read("book/rain.s2b"));
        Assert.Equal("Something else", Read("book/ch/storm.s2b"));
        Assert.Equal(storm, Read("other/ch/storm.s2b"));
        Assert.Equal(rain, Read("away/rain.s2b"));
    }

    [Theory]
    [InlineData("\n\nVoices\n\nMara: Nadia\n\nScript\n\nMara: Hi.\n")]
    [InlineData("Other\n\nVoices\n\nMara: Nadia\nMara: Zoe\n\nScript\n\nMara: Hi.\n")]
    [InlineData("Other\n\nVoices\n\nMara: Nadia\n\nScript\n\n## [gone.s2b]\n")]
    public void RefusesWhatIsNotAProperScript(string text) {
        Write("other/other.s2a", text);
        Assert.Throws<InvalidDataException>(() => ScriptImporter.Open(PathOf("other/other.s2a")));
    }
}
