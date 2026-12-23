// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for editing scripts with chapters in files of their own: that each file gets what belongs
// in it, and that nothing is lost, whatever happens to the files.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

public sealed class ScriptFilesTests: IDisposable {
    const string Header = "Title\n\nVoices\n\nMara: Nadia\n\nScript\n\n";
    const string Script = Header + "Mara: One.\n\n// Before\n## [chapters/a.s2b]\n// After\n\n" +
                          "// Alone\n\n## [b.s2b]\n\n## Last\n\nMara: Four.\n";
    const string A = "## Storm #\n[../book.s2a]\n// Note\n\n### Inside\n\nMara: Two.\n\n// End\n";
    const string B = "\uFEFF## Rain\r\n[book.s2a]\r\n\r\nMara: Three.\r\n";

    readonly string folder = Directory.CreateTempSubdirectory("script2audio").FullName;

    ScriptDocument document;
    ScriptFiles files;

    string BookPath => PathOf("book.s2a");

    public ScriptFilesTests() {
        Write("book.s2a", Script);
        Write("chapters/a.s2b", A);
        Write("b.s2b", B);
        Open();
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);

    string PathOf(string name) => Path.Combine(folder, name);

    void Write(string name, string text) {
        Directory.CreateDirectory(Path.GetDirectoryName(PathOf(name)));
        File.WriteAllBytes(PathOf(name), Encoding.UTF8.GetBytes(text));
    }

    string Read(string name) => Encoding.UTF8.GetString(File.ReadAllBytes(PathOf(name)));

    void Open() => (document, files) = ScriptFiles.Open(BookPath);

    ScriptEntry Find(string text) => document.Entries.Single(entry => entry.Text.Contains(text));

    void AssertUntouched(string script = Script, string a = A, string b = B) {
        Assert.Equal(script, Read("book.s2a"));
        Assert.Equal(a, Read("chapters/a.s2b"));
        Assert.Equal(b, Read("b.s2b"));
    }

    // The comment and the options of a cue go with it, in whichever file it is.
    [Fact]
    public void DeletesASoundWithItsCuesInEveryFile() {
        string script = Script.Replace("Script\n\n", "Sounds\n\nhail: hail.wav\n\nScript\n\n");
        string sound = "// Loud\nknock: [tbd]\n";
        Write("book.s2a", script.Replace("hail: hail.wav\n", "hail: hail.wav\n" + sound)
                                .Replace("Mara: One.\n\n",
                                         "{hail}\n\n{knock; under}\n\nMara: One.\n\n"));
        Write("chapters/a.s2b", A.Replace("Mara: Two.\n\n",
            "Mara: Two.\n\n// Again\n{KNOCK; volume=50}\n\n"));
        Open();
        var history = new ScriptHistory(document, "Start");
        string before = Encoding.UTF8.GetString(ScriptDocumentFile.Write(document));
        history.Do(() => document.DeleteSound(document.FindSound("knock")));
        files.Save(document);
        AssertUntouched(script.Replace("Mara: One.\n\n", "{hail}\n\nMara: One.\n\n"));

        history.GoTo(0);
        Assert.Equal(before, Encoding.UTF8.GetString(ScriptDocumentFile.Write(document)));
    }

    // What was before a cue can have gone, or changed, since.
    [Fact]
    public void ADeletedSoundComesBackAmongLaterChanges() {
        Write("book.s2a", Header.Replace(
                  "Script", "Sounds\n\nknock: [tbd]\nhail: [tbd]\n\nScript") +
              "{knock; under}\n\nMara: One.\n\nMara: Two.\n\n{knock; stop}\n\n{knock}\n\n" +
              "## [chapters/a.s2b]\n");
        Write("chapters/a.s2b", "## Storm\n[../book.s2a]\n\n{knock; loop=1}\n\nMara: Three.\n");
        Open();
        DeletedSound gone = document.DeleteSound(document.FindSound("knock"));
        document.Entries.Remove(Find("Two."));
        Find("One.").Words = "Uno.";
        document.Entries.Insert(1, new ScriptEntry(document, "{hail}"));
        document.RestoreSound(gone);
        Assert.Equal(["{knock; under}", "Mara: Uno.", "{knock; stop}", "{knock}", "{hail}",
                      "Storm", "{knock; loop=1}", "Mara: Three."],
                     document.Entries.Select(e => e.IsDivision ? e.Title : e.Text));
        Assert.Equal(["knock", "hail"], document.Sounds.Select(sound => sound.Name));
    }

    [Fact]
    public void WritesTheSameBytes() {
        Assert.Equal(["One.", "Two.", "Three.", "Four."],
                     document.Entries.Where(e => e.IsDialog).Select(e => e.Words));
        Assert.Equal(["Storm 1", "Inside", "Rain", "Last"],
                     document.Outline.Select(item => item.Name));
        Assert.False(files.IsModified(document));
        document.Title = "Title ";
        files.Save(document);
        document.Title = "Title";
        foreach(string name in new[] { "Two.", "Three." }) {
            ScriptEntry entry = Find(name);
            entry.Words += "!";
            files.Save(document);
            entry.Words = name;
        }
        files.Save(document);
        AssertUntouched();
    }

    [Fact]
    public void WritesOnlyTheFileThatChanged() {
        // It would be written over if it were saved.
        Write("b.s2b", "x");
        Find("Two.").Words = "Second.";
        Assert.True(files.IsModified(document));
        files.Save(document);
        Assert.False(files.IsModified(document));
        AssertUntouched(a: A.Replace("Two.", "Second."), b: "x");
        Assert.Equal(3, Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Length);
    }

    // These have to be moved when the script is saved, even if nothing else changes.
    [Fact]
    public void MovesWhatIsInTheWrongFile() {
        Write("book.s2a", Header + "## [b.s2b]\n\nMara: Stray.\n");
        Write("b.s2b", "## Rain\n\nMara: Hi.\n\n## Snow\n\nMara: Bye.\n");
        Open();
        Assert.True(files.IsModified(document));
        files.Save(document);
        Assert.Equal(Header + "## [b.s2b]\n\n## Snow\n\nMara: Bye.\n\nMara: Stray.\n",
                     Read("book.s2a"));
        Assert.Equal("## Rain\n[book.s2a]\n\nMara: Hi.\n", Read("b.s2b"));

        Write("book.s2a", Header + "## [b.s2b]\n\nMara: Stray.\n");
        Open();
        files.Save(document);
        Assert.Equal("## Rain\n[book.s2a]\n\nMara: Hi.\n\nMara: Stray.\n", Read("b.s2b"));
        Assert.Equal(Header + "## [b.s2b]\n", Read("book.s2a"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Mara: No title.\n")]
    [InlineData("## Rain\n[other.s2a]\n\nMara: Hi.\n")]
    [InlineData("## Rain\n[book.s2a]\n\n## [c.s2b]\n")]
    public void LeavesAChapterThatCantBeUsedAlone(string chapter) {
        Write("other.s2a", Header);
        if(chapter is null) {
            File.Delete(PathOf("b.s2b"));
        } else {
            Write("b.s2b", chapter);
        }
        Open();
        Assert.Contains(ScriptDocumentChecker.Check(document, folder),
                        problem => problem.Item == Find("b.s2b"));
        Find("Four.").Words = "Fourth.";
        files.Save(document);
        Assert.Equal(Script.Replace("Four.", "Fourth."), Read("book.s2a"));
        Assert.Equal(chapter is not null, File.Exists(PathOf("b.s2b")));
        if(chapter is not null) Assert.Equal(chapter, Read("b.s2b"));
    }

    [Fact]
    public void MovesAChapterToAFileAndBack() {
        var history = new ScriptHistory(document, "Opened");
        ScriptEntry last = Find("## Last");
        document.MoveToFile(last, "new/last.s2b");
        history.Record();
        Assert.Equal("Move chapter “Last” to a file", history.Steps[^1].Description);
        files.Save(document);
        Assert.Equal("## Last\n[../book.s2a]\n\nMara: Four.\n", Read("new/last.s2b"));
        Assert.EndsWith("## [b.s2b]\n\n## [new/last.s2b]\n", Read("book.s2a"));

        history.GoTo(0);
        Assert.False(last.IsLinked);
        files.Save(document);
        AssertUntouched();
        history.GoTo(1);
        Assert.True(last.IsLinked);
        last.File = null;
        history.Record();
        Assert.Equal("Bring chapter “Last” back into the script", history.Steps[^1].Description);
    }

    [Fact]
    public void LinksAnEmptyChapterToAFile() {
        Assert.False(document.CanLinkToFile(Find("## Last")));
        ScriptEntry heading = new(document, "## Chapter #"), comment = new(document, "// Mine");
        document.Entries.Add(heading);
        document.Entries.Add(new ScriptEntry(document, ""));
        Assert.True(document.CanLinkToFile(heading));
        document.Entries.Add(comment);
        Assert.False(document.CanLinkToFile(heading));
        document.Entries.Remove(comment);

        // It belongs to another script, so this one gets a copy.
        const string text = "## Theirs\r\n[other.s2a]\r\n\r\nTom: Hi.\r\n";
        Write("other.s2a", Header);
        ChapterText Open(byte[] file) =>
            ChapterLinks.Open(BookPath, "chapters/c.s2b", _ => file, new HashSet<string>());
        Write("chapters/c.s2b", text.Replace("[", "[../"));
        byte[] theirs = File.ReadAllBytes(PathOf("chapters/c.s2b"));
        Assert.Equal("../other.s2a", Open(theirs).Owner);
        byte[] copy = ChapterLinks.MakeCopy(theirs, PathOf("chapters/c.s2b"), BookPath);
        ChapterText chapter = Open(copy);
        Assert.Null(chapter.Mistake ?? chapter.BackMistake);
        File.WriteAllBytes(chapter.FullPath, copy);

        files.Accept(chapter.FullPath);
        document.LinkToFile(heading, "chapters/c.s2b", chapter);
        Assert.Equal("Theirs", document.Outline[^1].Name);
        Assert.Contains(document.Voices, voice => voice.Name == "Tom");
        files.Save(document);
        Assert.EndsWith("Mara: Four.\n\n## [chapters/c.s2b]\n", Read("book.s2a"));
        Assert.Equal(text.Replace("[other", "[../book"), Read("chapters/c.s2b"));
    }

    [Fact]
    public void SavesOnlyANewChapter() {
        Find("Two.").Words = "Second.";
        ScriptEntry last = Find("## Last");
        document.MoveToFile(last, "last.s2b");
        files.SaveChapter(document, last.File);
        AssertUntouched();
        Assert.Equal("## Last\n[book.s2a]\n\nMara: Four.\n", Read("last.s2b"));
        Assert.True(files.IsModified(document));
        Assert.Empty(files.FindChanged(document));
        Assert.Empty(files.FindConflicts(document));
        files.Save(document);
        Assert.False(files.IsModified(document));
        Assert.EndsWith("## [last.s2b]\n", Read("book.s2a"));
        Assert.Contains("Second.", Read("chapters/a.s2b"));
    }

    [Fact]
    public void ANewChapterEndsTheFileOfTheLast() {
        document.Entries.Insert(document.Entries.IndexOf(Find("### Inside")),
                                new ScriptEntry(document, "## New"));
        files.Save(document);
        Assert.Equal("## Storm #\n[../book.s2a]\n// Note\n", Read("chapters/a.s2b"));
        Assert.Contains("// After\n\n## New\n\n### Inside\n\nMara: Two.\n\n// End\n\n" +
                        "// Alone\n\n", Read("book.s2a"));
    }

    // Undo must never bring back a link to a file of the script that this was a copy of.
    [Fact]
    public void SaveAsLeavesTheOtherScriptAlone() {
        var history = new ScriptHistory(document, "Opened");
        Find("## Storm").File = null;
        history.Record();
        Write("copy/b.s2b", "Taken");
        files.SaveAs(document, PathOf("copy/copy.s2a"));
        AssertUntouched();
        Assert.Equal(B.Replace("[book", "[copy"), Read("copy/b_2.s2b"));
        Assert.Contains("## [b_2.s2b]", Read("copy/copy.s2a"));

        history.GoTo(0);
        Find("Two.").Words = "Second.";
        Find("Three.").Words = "Third.";
        files.Save(document);
        AssertUntouched();
        Assert.Equal("Taken", Read("copy/b.s2b"));
        Assert.Contains("Second.", Read("copy/chapters/a.s2b"));
        Assert.Contains("[../copy.s2a]", Read("copy/chapters/a.s2b"));

        // In the same folder, all the names are taken.
        Open();
        files.SaveAs(document, PathOf("copy.s2a"));
        AssertUntouched();
        Assert.Contains("[../copy.s2a]", Read("chapters/a_2.s2b"));
    }

    [Fact]
    public void ReloadsOnlyWhatChangedOnDisk() {
        Find("Two.").Words = "Second.";
        Assert.Empty(files.FindConflicts(document));
        File.SetLastWriteTimeUtc(PathOf("b.s2b"), DateTime.UtcNow.AddMinutes(1));
        Assert.Empty(files.FindChanged(document));
        Write("b.s2b", B.Replace("Three.", "Third."));
        ChangedFile changed = Assert.Single(files.FindChanged(document));
        Assert.Equal(("b.s2b", false), (changed.Name, changed.IsEdited));

        (document, files) = files.Reload(document, [changed]);
        Assert.Equal(["One.", "Second.", "Third.", "Four."],
                     document.Entries.Where(e => e.IsDialog).Select(e => e.Words));
        Assert.Empty(files.FindChanged(document));
        Assert.True(files.IsModified(document));
        files.Save(document);
        AssertUntouched(a: A.Replace("Two.", "Second."), b: B.Replace("Three.", "Third."));
    }

    [Fact]
    public void AReloadSaysWhatTheScriptNoLongerHas() {
        Find("Two.").Words = "Second.";
        Write("book.s2a", Script.Replace("## [chapters", "// ## [chapters"));
        (_, ScriptFiles next) = files.Reload(document, files.FindChanged(document));
        Assert.Equal(["chapters/a.s2b"], files.FindDropped(document, next));
    }

    [Fact]
    public void KnowsWhatSavingWouldWriteOver() {
        Write("chapters/a.s2b", "## Other\n[../book.s2a]\n");
        Assert.Empty(files.FindConflicts(document));
        Find("Two.").Words = "Second.";
        Assert.True(Assert.Single(files.FindChanged(document)).IsEdited);
        Assert.Equal(["chapters/a.s2b"], files.FindConflicts(document));
        files.Accept(PathOf("chapters/a.s2b"));
        Assert.Empty(files.FindConflicts(document));
        Assert.Empty(files.FindChanged(document));
        files.Save(document);
        AssertUntouched(a: A.Replace("Two.", "Second."));

        Write("new.s2b", "Mine");
        document.MoveToFile(Find("## Last"), "new.s2b");
        Assert.Equal(["new.s2b"], files.FindConflicts(document));
    }

    [Fact]
    public void SavesAgainWhatHasGone() {
        File.Delete(PathOf("b.s2b"));
        Assert.Empty(files.FindChanged(document));
        Assert.True(files.IsModified(document));
        files.Save(document);
        AssertUntouched();
    }

    [Fact]
    public void RecoversEveryFile() {
        string copies = PathOf("recovery");
        Find("Two.").Words = "Second.";
        using(var store = new RecoveryStore(copies)) {
            Assert.True(store.Keep(BookPath, files.Pack(document)));
        }
        using var next = new RecoveryStore(copies);
        using(RecoveryCopy copy = Assert.Single(next.FindLeftBehind())) {
            (document, files) = ScriptFiles.Recover(copy.ScriptPath, File.ReadAllBytes(copy.File));
        }
        Assert.True(files.IsModified(document));
        AssertUntouched();
        files.Save(document);
        AssertUntouched(a: A.Replace("Two.", "Second."));
        // There is nothing to recover now.
        Assert.Empty(next.FindLeftBehind());
    }

    [Fact]
    public void DeletesAnUnwantedFileOnlyWhenTheScriptIsSaved() {
        var history = new ScriptHistory(document, "Opened");
        void Delete(string title) {
            ScriptEntry heading = Find(title);
            files.SetUnwanted(heading.File, true);
            IReadOnlyList<ScriptEntry> chapter =
                document.FindChapter(document.Entries.IndexOf(heading));
            history.Do(() => {
                foreach(ScriptEntry entry in chapter) document.Entries.Remove(entry);
            });
        }
        Delete("## Storm");
        Assert.Equal("Delete chapter “Storm #” and all that is in it",
                     history.Steps[^1].Description);
        AssertUntouched();
        // It is back before the script is saved.
        history.GoTo(history.Index - 1);
        Assert.Empty(files.Save(document));
        AssertUntouched();

        Delete("## Storm");
        Assert.Empty(files.Save(document));
        Assert.False(File.Exists(PathOf("chapters/a.s2b")));
        Assert.Equal(Script.Replace("// Before\n## [chapters/a.s2b]\n// After\n\n", ""),
                     Read("book.s2a"));
        Assert.Equal(B, Read("b.s2b"));
        Assert.False(files.IsModified(document));
        history.GoTo(history.Index - 1);
        files.Save(document);
        AssertUntouched();

        // What another app has written is never deleted.
        Delete("## Rain");
        Write("b.s2b", "Theirs");
        Assert.Equal(["b.s2b"], files.Save(document));
        Assert.Equal("Theirs", Read("b.s2b"));
    }

    [Theory]
    [InlineData("### [b.s2b]")]
    [InlineData("### Night\n[book.s2a]")]
    [InlineData("[book.s2a]")]
    public void ASectionCantHaveALink(string text) {
        ScriptEntry entry = Find("Four.");
        entry.Text = text;
        Assert.Contains(ScriptDocumentChecker.Check(document, folder),
                        p => p.Item == entry && p.Message.Contains("section can't"));
    }

    [Fact]
    public void KeepsTheFileWhileTheHeadingIsTyped() {
        ScriptEntry storm = Find("## Storm");
        ChapterFile file = storm.File;
        storm.Text = "# Storm";
        Assert.False(storm.IsLinked);
        foreach(string text in new[] { "# Storm", "### Storm", "// ## Storm", "" }) {
            storm.Text = text;
            Assert.Contains(ScriptDocumentChecker.Check(document, folder),
                            problem => problem.Item == storm && problem.BlocksSaving);
        }
        storm.Text = "## Storm #\n// Note";
        Assert.Same(file, storm.File);
        Assert.False(files.IsModified(document));
        storm.Title = "";
        Assert.Contains(ScriptDocumentChecker.Check(document, folder),
                        problem => problem.Item == storm && problem.BlocksSaving);
    }
}
