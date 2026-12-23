// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for making a script of its own from a chapter: that it has all that the chapter needs, and
// nothing else.

using System;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

public sealed class ChapterExporterTests: IDisposable {
    const string Script =
        "Title\n// About it all\n[tempo=1.1]\n\nMetadata\n\nAuthor: Jane\nCover: art/a.png\n\n" +
        "Voices\n[pitch=-1]\n\n// Wry\nMara: Nadia; speed=0.9 [wry]\nTom: Victor\n\n" +
        "Sounds\n\nknock: sounds/knock.wav; volume=80\nstorm: sounds/storm.wav\n\n" +
        "Pronunciations\n\nGull: gawl\nSiobhan: shi-VAWN\nOther: uther\n\n" +
        "Script\n\n## One\n\nTom: Other.\n\n{storm}\n\n" +
        "## Siobhan\n\n// Alone\n\nmara: [sad; take=2] [##title] and the gull.\n\n{knock}\n\n" +
        "{pause 2}\n\n### Inside\n\nMara: Bye.\n\n## Three\n\nTom: Hi.\n";

    readonly string folder = Directory.CreateTempSubdirectory("script2audio").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    string PathOf(string name) => Path.Combine(folder, name);

    void Write(string name, string text) {
        Directory.CreateDirectory(Path.GetDirectoryName(PathOf(name)));
        File.WriteAllText(PathOf(name), text);
    }

    string Export(string title, string newName) {
        (ScriptDocument document, _) = ScriptFiles.Open(PathOf("book.s2a"));
        ScriptEntry heading = document.Entries.Single(e => e.StartsChapter && e.Title == title);
        return Encoding.UTF8.GetString(
            ChapterExporter.Export(document, heading, folder, PathOf(newName)));
    }

    [Fact]
    public void HasOnlyWhatTheChapterUses() {
        Write("book.s2a", Script);
        // Siobhan is only said through the reference to the heading.
        Assert.Equal(
            "Title\n[tempo=1.1]\n\nMetadata\n\nAuthor: Jane\nCover: ../art/a.png\n\n" +
            "Voices\n[pitch=-1]\n\n// Wry\nMara: Nadia; speed=0.9 [wry]\n\n" +
            "Sounds\n\nknock: ../sounds/knock.wav; volume=80\n\n" +
            "Pronunciations\n\nGull: gawl\nSiobhan: shi-VAWN\n\n" +
            "Script\n\n## Siobhan\n\n// Alone\n\nMara: [sad; take=2] [##title] and the gull.\n\n" +
            "{knock}\n\n{pause 2}\n\n### Inside\n\nMara: Bye.\n",
            Export("Siobhan", "out/new.s2a"));
    }

    [Theory]
    [InlineData("[tbd]")]
    [InlineData("[harp, C4]")]
    public void ASoundWithoutAFileStaysSo(string path) {
        Write("book.s2a", Script.Replace("sounds/knock.wav", path));
        Assert.Contains($"\nknock: {path}; volume=80\n", Export("Siobhan", "out/new.s2a"));
    }

    [Fact]
    public void PutsALinkedChapterInTheFile() {
        Write("book.s2a", "Title\n\nVoices\n\nMara: Nadia\n\nScript\n\n## [a.s2b]\n\n// After\n");
        Write("a.s2b", "## Storm\n[book.s2a]\n\nMara: Two.\n");
        string exported = Export("Storm", "new.s2a");
        Assert.Equal("Title\n\nVoices\n\nMara: Nadia\n\nScript\n\n## Storm\n\nMara: Two.\n",
                     exported);
        CheckResult result = ScriptParser.Parse(Encoding.UTF8.GetBytes(exported));
        Assert.Empty(result.Problems);
    }
}
