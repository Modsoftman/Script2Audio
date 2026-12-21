// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for counting and deleting the takes of a whole script.

using System;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

public sealed class ScriptTakesTests: IDisposable {
    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;
    readonly DialogSampler sampler;

    // One dialog uses the second of its takes, two that are the same use different ones, and one
    // has a mistake.
    readonly ScriptDocument document = ScriptDocumentFile.Read(Encoding.UTF8.GetBytes(
        "T\n\nVoices\n\nMara: Nadia\n\nScript\n\nMara: [take=2] One.\n\nMara: [take=1] Two.\n\n" +
        "Mara: [take=3] Two.\n\nMara: [speed=x] Oh."));

    public ScriptTakesTests() {
        sampler = new DialogSampler(new SpeechCache(null, folder));
        Keep(0, 1, 2, 3);
        Keep(1, 1, 2, 3);
        File.WriteAllBytes(Path.Combine(folder, "other.mp3"), FakeMp3.Clip(1));
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);

    string PathOf(int index, int take) => Path.Combine(folder, SpeechCache.FileName(
        DialogSampler.ReadDialog(document.Entries[index]) with { Take = take }));

    // Gives a dialog speech for "takes", each of its own length.
    void Keep(int index, params int[] takes) {
        foreach(int take in takes) File.WriteAllBytes(PathOf(index, take), Clip(index, take));
    }

    static byte[] Clip(int index, int take) => FakeMp3.Clip(10 * (index + 1) + take);

    string Takes => string.Join('|', document.Entries.Select(entry => entry.Take));

    int FileCount => Directory.GetFiles(folder).Length;

    [Fact]
    public void CountsTheTakes() {
        ScriptTakes takes = sampler.FindAllTakes(document);
        Assert.Equal((3, 3, 1), (takes.Used.Count, takes.Unused.Count, takes.MistakenCount));
        Assert.Equal(Clip(0, 2).Length + Clip(1, 1).Length + Clip(1, 3).Length, takes.Used.Bytes);
        Assert.Equal(Clip(0, 1).Length + Clip(0, 3).Length + Clip(1, 2).Length,
                     takes.Unused.Bytes);
        // Each is four characters.
        Assert.Equal(12 / 750.0, takes.Unused.Minutes, 6);
    }

    [Fact]
    public void DeletesTheUnusedTakes() {
        HistoryEffect effect = sampler.FindAllTakes(document).Delete(isAll: false);
        // Those that are the same can't both have the first take, or one would sound different.
        Assert.Equal("||2|", Takes);
        AssertDeleted();
        effect.Undo();
        AssertAllThere();
        effect.Redo();
        AssertDeleted();

        void AssertDeleted() {
            Assert.Equal(4, FileCount);
            Assert.Equal(Clip(0, 2), File.ReadAllBytes(PathOf(0, 1)));
            Assert.Equal(Clip(1, 1), File.ReadAllBytes(PathOf(1, 1)));
            Assert.Equal(Clip(1, 3), File.ReadAllBytes(PathOf(1, 2)));
        }
    }

    // Speech that isn't this script's stays.
    [Fact]
    public void DeletesAllTakes() {
        HistoryEffect effect = sampler.FindAllTakes(document).Delete(isAll: true);
        Assert.Equal("|||", Takes);
        Assert.Equal("other.mp3", Path.GetFileName(Assert.Single(Directory.GetFiles(folder))));
        effect.Undo();
        AssertAllThere();
    }

    // The first dialog's are deleted by the time that this gets to the one that can't be.
    [Fact]
    public void DeletesNoneIfOneCannotBe() {
        ScriptTakes takes = sampler.FindAllTakes(document);
        string before = Takes;
        using(File.Open(PathOf(1, 1), FileMode.Open, FileAccess.Read, FileShare.Read)) {
            Assert.ThrowsAny<IOException>(() => takes.Delete(isAll: true));
        }
        Assert.Equal(before, Takes);
        AssertAllThere();
    }

    // Only what has the name of speech is deleted, whichever script it is for.
    [Fact]
    public void DeletesTheSpeechOfEveryScript() {
        string other = Path.Combine(folder, new string('a', 64));
        File.WriteAllBytes(other + ".mp3", new byte[960_000]);
        File.WriteAllBytes(other + ".old", []);
        var speeches = new SpeechCache(null, folder);
        TakeTotals all = speeches.MeasureAll();
        Assert.Equal(7, all.Count);
        // A minute of audio is about 900 characters.
        Assert.InRange(all.Minutes, 1.2, 1.3);
        Dialog dialog = DialogSampler.ReadDialog(document.Entries[0]);
        string key = speeches.KeyOf(dialog);

        using(File.Open(other + ".mp3", FileMode.Open, FileAccess.Read, FileShare.Read)) {
            Assert.StartsWith("1 of", Assert.Throws<IOException>(
                () => speeches.DeleteAll()).Message);
        }
        Assert.Equal(1, speeches.MeasureAll().Count);
        speeches.DeleteAll();
        Assert.Equal("other.mp3", Path.GetFileName(Assert.Single(Directory.GetFiles(folder))));
        // What is generated next is another performance.
        Assert.NotEqual(key, speeches.KeyOf(dialog));
    }

    // Its unused takes stay too, and the mark of a dialog that was changed.
    [Fact]
    public void CanKeepTheSpeechOfTheScript() {
        string other = Path.Combine(folder, new string('a', 64) + ".mp3");
        File.WriteAllBytes(other, new byte[1000]);
        ScriptDocument changed = ScriptDocumentFile.Read(Encoding.UTF8.GetBytes(
            "T\n\nVoices\n\nMara: Nadia\n\nScript\n\nMara: One.\n\nMara: Two.\n\nMara: New."));
        var speeches = new SpeechCache(null, folder);
        Dialog dialog = DialogSampler.ReadDialog(changed.Entries[2]);
        speeches.MarkOutOfDate(dialog);
        ScriptTakes own = sampler.FindAllTakes(changed);
        Assert.Equal((1, 1000), (speeches.MeasureAll(own.FileNames).Count,
                                 speeches.MeasureAll(own.FileNames).Bytes));

        speeches.DeleteAll(own.FileNames);
        Assert.False(File.Exists(other));
        Assert.True(speeches.IsOutOfDate(dialog));
        speeches.DeleteAll(sampler.FindAllTakes(document).FileNames);
        AssertAllThere();
    }

    void AssertAllThere() {
        Assert.Equal(7, FileCount);
        foreach(int index in new[] { 0, 1 }) {
            for(int take = 1; take <= 3; take++) {
                Assert.Equal(Clip(index, take), File.ReadAllBytes(PathOf(index, take)));
            }
        }
    }
}
