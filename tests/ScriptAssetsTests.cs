// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for copying the sounds, the cover and the speech along with a script: that the copy has all
// of them, and that nothing that was there before is lost.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

public sealed class ScriptAssetsTests: IDisposable {
    readonly string folder = Directory.CreateTempSubdirectory("script2audio").FullName;

    ScriptDocument document;
    ScriptFiles files;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    string PathOf(string name) => Path.Combine(folder, name);

    void Write(string name, string text) {
        Directory.CreateDirectory(Path.GetDirectoryName(PathOf(name)));
        File.WriteAllText(PathOf(name), text);
    }

    string Read(string name) => File.ReadAllText(PathOf(name));

    // Makes and opens a script in the folder "old", with "sounds", the lines of its Sounds section.
    void Open(string sounds, string cover = "art/a.png") {
        Write("old/book.s2a", $"Title\n\nMetadata\n\nCover: {cover}\n\nVoices\n\nMara: Nadia\n\n" +
                              $"Sounds\n\n{sounds}\n\nScript\n\n## [parts/a.s2b]\n");
        Write("old/parts/a.s2b", "## Storm\n[../book.s2a]\n\nMara: Two.\n");
        (document, files) = ScriptFiles.Open(PathOf("old/book.s2a"));
    }

    ScriptAssets Copy(AssetFolders folders = null, params string[] speech) {
        var assets = new ScriptAssets(document, PathOf("old"), PathOf("new"),
                                      folders ?? new AssetFolders(), speech);
        assets.Copy();
        assets.Apply();
        return assets;
    }

    Dictionary<string, string> ReadAll(string name) {
        return Directory.GetFiles(PathOf(name), "*", SearchOption.AllDirectories)
                        .ToDictionary(path => path, File.ReadAllText);
    }

    [Fact]
    public void CopiesEverythingAndLeavesTheOriginalAlone() {
        Write("old/sounds/knock.wav", "knock");
        Write("old/full.wav", "full");
        Write("far/storm.wav", "storm");
        Write("far/a.png", "cover");
        Open("knock: sounds\\knock.wav; volume=80\nfull: " + PathOf("old/full.wav") +
             "\nstorm: ../far/storm.wav; volume=50", "../far/a.png");
        Dictionary<string, string> before = ReadAll("old");

        Assert.Empty(Copy(new AssetFolders("", "art", "text/all")).Missing);
        files.SaveAs(document, PathOf("new/book.s2a"), "text/all");

        Assert.Equal(before, ReadAll("old"));
        Assert.Contains("knock: knock.wav; volume=80\nfull: full.wav\n" +
                        "storm: storm.wav; volume=50\n", Read("new/book.s2a"));
        Assert.Contains("Cover: art/a.png\n", Read("new/book.s2a"));
        Assert.Equal(["knock", "full", "storm", "cover"],
                     new[] { "knock.wav", "full.wav", "storm.wav", "art/a.png" }
                         .Select(name => Read("new/" + name)));
        Assert.Contains("## [text/all/a.s2b]", Read("new/book.s2a"));
        Assert.StartsWith("## Storm\n[../../book.s2a]\n", Read("new/text/all/a.s2b"));
    }

    [Theory]
    [InlineData("[tbd]")]
    [InlineData("[harp, C4]")]
    public void HasNothingToCopyForASoundWithoutAFile(string path) {
        Open("later: " + path, "");
        Assert.Empty(Copy().Missing);
        Assert.Equal(path, document.Sounds[0].Path);
    }

    [Fact]
    public void NeverReplacesAFile() {
        Write("old/a.wav", "mine");
        Write("old/b.wav", "same");
        Write("far/b.wav", "OTHER");
        Write("new/sounds/a.wav", "else");
        Write("new/sounds/b.wav", "same");
        Open("a: a.wav\nagain: ./a.wav\nb: b.wav\nfar: ../far/b.wav\ngone: gone.wav", "");
        Assert.Equal(["gone.wav"], Copy().Missing);
        Assert.Equal(["sounds/a_2.wav", "sounds/a_2.wav", "sounds/b.wav", "sounds/b_2.wav",
                      "gone.wav"], document.Sounds.Select(sound => sound.Path));
        Assert.Equal(["else", "mine", "same", "OTHER"],
                     new[] { "a.wav", "a_2.wav", "b.wav", "b_2.wav" }
                         .Select(name => Read("new/sounds/" + name)));
        Assert.Equal(4, ReadAll("new").Count);
    }

    // The name of a take can't change, so the copy has to have the performance that is kept now.
    [Fact]
    public void CopiesTheSpeechOnlyIfAsked() {
        Write("cache/x.mp3", "new take");
        Write("new/genspeech/x.mp3", "old take");
        Open("", "");
        Copy(new AssetFolders(), PathOf("cache/x.mp3"));
        Assert.Equal("old take", Read("new/genspeech/x.mp3"));
        Copy(new AssetFolders(Speech: true), PathOf("cache/x.mp3"));
        Assert.Equal("new take", Read("new/genspeech/x.mp3"));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("audio/my sounds", true)]
    [InlineData("../sounds", false)]
    [InlineData("C:/sounds", false)]
    [InlineData("/sounds", false)]
    [InlineData("a;b", false)]
    [InlineData("a//b", false)]
    public void KeepsFoldersInTheNewOne(string name, bool isGood) {
        Assert.Equal(isGood, AssetFolders.DescribeMistake(name) is null);
    }

    [Fact]
    public void LeavesNothingBehindIfItFails() {
        Write("old/a.wav", "a");
        Write("old/b.wav", "b");
        Write("far/c.wav", "c");
        Open("c:../far/c.wav\na: a.wav\nb: b.wav", "");
        string text = document.Sounds[0].Text;

        // The script itself couldn't be saved.
        Copy().Undo();
        Assert.Equal(text, document.Sounds[0].Text);
        Assert.False(files.IsModified(document));
        Assert.False(Directory.Exists(PathOf("new")));

        // One of the sounds can't be copied, as there is a file where its folder should be.
        Write("new/sounds", "");
        Assert.ThrowsAny<IOException>(() => Copy());
        Assert.False(files.IsModified(document));
        Assert.Equal([Path.GetFullPath(PathOf("new/sounds"))], Directory.GetFileSystemEntries(
            PathOf("new"), "*", SearchOption.AllDirectories).Select(Path.GetFullPath));
    }
}
