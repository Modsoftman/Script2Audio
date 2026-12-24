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

    const string Sounds =
        "Title\n\nSounds\n\nstorm: storm.wav\nfire: fire.wav\nsea: sea.wav\nhum: [drone]\n\n" +
        "Script\n\n## One\n\n";

    [Fact]
    public void CuesTheLoopsThatAreAlreadyPlaying() {
        Write("book.s2a", Sounds +
            "{storm; under; loop}\n\n{fire; under; loop}\n\n{sea; under; loop}\n\n" +
            "{hum; under; loop}\n\n{fire; stop; under; ramp-start=2}\n\n{sea; loop=2}\n\n" +
            "{hum; under; loop=0; volume=0}\n\n// Softer\n" +
            "{storm; under; loop; volume=40; ramp-start=3; ramp-end=1; #mark Act 2}\n\n" +
            "## Two\n\n{storm; stop}\n");
        string exported = Export("Two", "out/new.s2a");
        Assert.Equal(
            "Title\n\nSounds\n\nstorm: ../storm.wav\n\nScript\n\n" +
            "{storm; under; loop; volume=40; ramp-end=1}\n\n## Two\n\n{storm; stop}\n",
            exported);
        Assert.Empty(ScriptParser.Parse(Encoding.UTF8.GetBytes(exported)).Problems);
    }

    [Fact]
    public void NamesTheOtherSoundsThatMayBeCutOff() {
        ScriptDocument document = ScriptDocumentFile.Read(Encoding.UTF8.GetBytes(
            "T\n\nSounds\n\nbell: [harp, t=60 C4]\nhum: [drone]\nsea: [surf]\nwind: [wind]\n\n" +
            "Script\n\n{bell; under}\n\n{sea; under; loop=1}\n\n{sea; wait}\n\n" +
            "{wind; under; loop}\n\n{pause 60}\n\n{hum; under; loop=5}\n\n## Two\n"));
        ScriptEntry heading = document.Entries[^1];
        Assert.Equal(["bell", "hum"], ChapterExporter.FindLeftOut(document, heading, null));

        // The bell is over by then, which only the mix can tell.
        Script script = ScriptParser.Parse(ScriptDocumentFile.Write(document)).Script;
        var layout = new MixLayout(script, block => block is Cue { Stop: false, Wait: false } cue
            ? ClipAudio.LoadSound(Mixer.ReadSample(cue, null)) : null);
        ScriptMix Mix(MixState first) => new(layout, document.Entries, layout.Parts,
            document.Entries.ToDictionary(entry => entry, entry =>
                entry == document.Entries[0] ? first : MixState.Ready));
        Assert.Equal(["hum"],
                     ChapterExporter.FindLeftOut(document, heading, Mix(MixState.Ready)));
        Assert.Equal(["bell", "hum"],
                     ChapterExporter.FindLeftOut(document, heading, Mix(MixState.Preparing)));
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
