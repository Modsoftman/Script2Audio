// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for sounds whose recipe is in a cue: that both ways of reading a script agree about them,
// that a name lasts only while its sound plays, and that listing one changes nothing that is heard.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

public class InlineSoundTests {
    const string Start =
        "T\n\nVoices\n\nMara: Nadia\n\nSounds\n\nknock: [marimba, C4]\n\nScript\n\n";
    const int FirstLine = 13;

    static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    static CheckResult Parse(string script) => ScriptParser.Parse(Bytes(Start + script + "\n"));

    static ScriptDocument Read(string script) =>
        ScriptDocumentFile.Read(Bytes(Start + script + "\n"));

    static string Write(ScriptDocument document) {
        string text = Encoding.UTF8.GetString(ScriptDocumentFile.Write(document));
        return text[(text.IndexOf("Script\n\n") + "Script\n\n".Length)..].TrimEnd('\n');
    }

    static List<string> Check(ScriptDocument document) =>
        ScriptDocumentChecker.Check(document, null).Select(problem => problem.Message).ToList();

    static MixLayout Mix(byte[] file) {
        CheckResult check = ScriptParser.Parse(file);
        Assert.DoesNotContain(check.Problems, problem => problem.Severity == Severity.Error);
        return new MixLayout(check.Script, block => block is Cue { Stop: false, Wait: false } cue
            ? ClipAudio.LoadSound(Mixer.ReadSample(cue, null)) : null);
    }

    static float[] Render(MixLayout layout) {
        using var output = new MemoryStream();
        Mixer.Encode(layout, new(AudioFormat.Wav), output);
        return Tones.DecodeWav(output.ToArray()).Samples;
    }

    [Theory]
    [InlineData("{[wind]}", "", "[wind]")]
    [InlineData("{gale: [wind]; under; loop; volume=60; ramp-end=2}", "gale", "[wind]")]
    [InlineData("{[harp, 2{ C4 E4 }]; volume=60; #mark Act 2; the harp: again}", "",
                "[harp, 2{ C4 E4 }]")]
    [InlineData("// Above\n{a b: [pad,\n    C3:2\n  // Higher\n    E3:2\n]; under}\n// Below", "a b",
                "[pad,\n    C3:2\n    E3:2\n]")]
    [InlineData("{[tbd]}", "", "[tbd]")]
    [InlineData("{[morse, A: B]}", "", "[morse, A: B]")]
    public void BothReadersAgree(string cue, string name, string path) {
        CheckResult result = Parse(cue + "\n\nMara: Hi.\n\n{knock}");
        Assert.Empty(result.Problems);
        var parsed = (Cue)result.Script.Blocks[0];
        ScriptDocument document = Read(cue + "\n\nMara: Hi.\n\n{knock}");
        SoundCue read = document.Entries[0].Cue;
        Assert.True(read.IsInline && parsed.Sound.IsInline);
        Assert.Equal((name, path), (read.Sound.Name, read.Sound.Path));
        Assert.Equal(name, parsed.Sound.Name);
        // The strict reader doesn't keep how the lines are laid out.
        Assert.Equal(path.Replace("    ", ""), parsed.Sound.Path);
        Assert.Equal(read.Under, parsed.Under);
        Assert.Equal("knock", Assert.Single(document.Sounds).Name);
        Assert.Empty(Check(document));
        Assert.Equal(cue + "\n\nMara: Hi.\n\n{knock}", Write(document));
        Assert.False(ScriptDocument.CanSplit(document.Entries[0]));
    }

    // Each is on the second block, so that its line number shows.
    [Theory]
    [InlineData("{knock: [wind]}", "already a sound called 'knock'", "used twice")]
    [InlineData("{bang: bang.mp3}", "Only a sound to synthesize", "only a sound to synthesize")]
    [InlineData("{[harp, H4]}", "H4", "H4")]
    [InlineData("{[wind]; stop}", "so it can't stop it", "so it can't stop it")]
    [InlineData("{pause 2: [wind]}", "for pauses", "for pauses")]
    [InlineData("{[wind]; loop}", "loop forever", "loop forever")]
    [InlineData("{[wind], volume=5}", "Only a sound", "only a sound")]
    [InlineData("{[wind}", "bracket isn't closed", "bracket isn't closed")]
    public void ReportsMistakes(string cue, string strict, string forgiving) {
        Problem problem = Assert.Single(Parse("Mara: Hi.\n\n" + cue).Problems,
                                        problem => problem.Severity == Severity.Error);
        Assert.Contains(strict, problem.Message);
        Assert.Equal(FirstLine + 2, problem.Line);
        ScriptDocument document = Read("Mara: Hi.\n\n" + cue);
        if(cue != "{[wind}") Assert.Equal("Mara: Hi.\n\n" + cue, Write(document));
        Assert.Contains(Check(document), message => message.Contains(forgiving));
    }

    [Theory]
    [InlineData("{gale: [wind]; under; loop}|{gale; stop}")]
    [InlineData("{gale: [wind]; under; loop=5}|## Later|{gale; wait}")]
    [InlineData("{gale: [wind]; under; loop}|{gale; under; loop; volume=40}|" +
                "{gale; loop=0; volume=0}|{gale; under; loop; ramp-start=2}|" +
                "{gale; stop; under; ramp-start=2}|{gale; wait}")]
    public void ANameCanBeUsedWhileItsSoundPlays(string cues) {
        string script = cues.Replace("|", "\n\n");
        Assert.DoesNotContain(Parse(script).Problems, p => p.Severity == Severity.Error);
        Assert.Empty(Check(Read(script)));
    }

    [Theory]
    [InlineData("{gale; stop}|{gale: [wind]; under}", 0, "isn't playing")]
    [InlineData("{gale: [wind]}|{gale; wait}", 1, "isn't playing")]
    [InlineData("{gale: [wind]; under}|{gale}", 1, "can't be played again")]
    [InlineData("{gale: [wind]; under; loop=5}|{gale; under; loop=5}", 1, "can't be played again")]
    [InlineData("{gale: [wind]; under; loop}|{gale; stop}|{gale; stop}", 2, "has been stopped")]
    [InlineData("{gale: [wind]; under; loop}|{gale; stop}|{gale; under; loop}", 2,
                "has been stopped")]
    [InlineData("{gale: [wind]; under; loop}|{gale; wait}", 1, "wait forever")]
    // It is still reserved.
    [InlineData("{gale: [wind]; under}|{gale; stop}|{gale: [surf]}", 2, "gale")]
    public void ANameCannotBeUsedAtOtherTimes(string cues, int mistaken, string expected) {
        string script = cues.Replace("|", "\n\n");
        Problem problem = Assert.Single(Parse(script).Problems, p => p.Severity == Severity.Error);
        Assert.Contains(expected, problem.Message);
        Assert.Equal(FirstLine + 2 * mistaken, problem.Line);
        ScriptDocument document = Read(script);
        DocumentProblem found = Assert.Single(ScriptDocumentChecker.Check(document, null));
        Assert.Same(document.Entries[mistaken], found.Item);
        Assert.Equal(script, Write(document));
        Assert.Single(document.Sounds);
    }

    [Fact]
    public void KeepsWhatIsTyped() {
        const string cue = "{gale: [pad,\n  2{ C3 E3 }\n]; under; volume=60}";
        ScriptDocument document = Read("Mara: Hi.");
        var entry = new ScriptEntry(document, "");
        document.Entries.Add(entry);
        for(int length = 1; length <= cue.Length; length++) {
            entry.Text = cue[..length];
            Assert.Equal(cue[..length], entry.Text);
            Assert.False(ScriptDocument.CanSplit(entry));
            Assert.Equal(length < cue.Length, entry.IsUnfinished);
        }
        Assert.Single(document.Sounds);
        Assert.Empty(Check(document));
        // A new line after the cue ends it, and one in a recipe that isn't closed doesn't.
        entry.Text = "{[wind]}\n";
        Assert.True(ScriptDocument.CanSplit(entry));
        entry.Text = "{[harp, C4";
        entry.Finish();
        Assert.Equal("{[harp, C4]}", entry.Text);
        entry.Finish();
        Assert.Equal("{[harp, C4]}", entry.Text);
    }

    [Fact]
    public void AnotherNameChangesTheCuesThatUseIt() {
        ScriptDocument document = Read("{gale; stop}\n\n{gale: [wind]; under}\n\n{gale; stop}");
        document.Entries[1].Text = "{storm: [surf]; under}";
        Assert.Equal("{storm; stop}\n\n{storm: [surf]; under}\n\n{storm; stop}", Write(document));
        document.Entries[1].Cue.Sound.Name = "sea";
        Assert.Equal("{sea; stop}\n\n{sea: [surf]; under}\n\n{sea; stop}", Write(document));
    }

    [Fact]
    public void ACueThatIsMovedKeepsItsSound() {
        ScriptDocument document = Read("{gale: [wind]; under}\n\n{gale; stop}");
        string cue = document.Entries[0].Text;
        document.Entries.RemoveAt(0);
        document.AddMissing();
        document.Entries[0].Text = "{gale; stop; under; ramp-start=2}";
        document.AddMissing();
        Assert.Single(document.Sounds);
        Assert.Contains("has gone", Assert.Single(Check(document)));
        document.Entries.Insert(0, new ScriptEntry(document, cue));
        document.AddMissing();
        Assert.Empty(Check(document));
        document.Entries[0].Cue.Sound.Name = "storm";
        Assert.StartsWith("{storm; ", document.Entries[1].Text);
    }

    [Fact]
    public void NamingASoundListsItAndSoundsTheSame() {
        const string script =
            "// Soft\n{[pad, t=120\n  C3\n  // Up\n  E3]; under; volume=60}\n\n{pause 0.3}\n\n" +
            "{low: [bell, E3]; under; loop}\n\n{pause 0.5}\n\n{low; stop; ramp-start=0.2}";
        ScriptDocument document = Read(script);
        var history = new ScriptHistory(document, "Start");
        float[] before = Render(Mix(ScriptDocumentFile.Write(document)));
        Assert.Equal("pad", document.SuggestSoundName(document.Entries[0].Cue.Sound));
        history.Do(() => document.NameSound(document.Entries[0], "soft pad"));
        history.Do(() => document.NameSound(document.Entries[2], "low"));
        Assert.Equal(["knock", "soft pad", "low"], document.Sounds.Select(sound => sound.Name));
        Assert.Equal("soft pad: [pad, t=120\n  C3\n  // Up\n  E3]", document.Sounds[1].Text);
        Assert.Equal("// Soft\n{soft pad; under; volume=60}\n\n{pause 0.3}\n\n" +
                     "{low; under; loop}\n\n{pause 0.5}\n\n{low; stop; ramp-start=0.2}",
                     Write(document));
        Assert.Empty(Check(document));
        Assert.Equal(before, Render(Mix(ScriptDocumentFile.Write(document))));

        // Undo makes it part of the cue again, and the cue that stops it still knows it.
        history.GoTo(history.Index - 1);
        history.GoTo(history.Index - 1);
        Assert.Equal(script, Write(document));
        Assert.Single(document.Sounds);
        document.Entries[2].Cue.Sound.Name = "deep";
        Assert.StartsWith("{deep; stop", document.Entries[4].Text);
        document.Entries[2].Cue.Sound.Name = "low";
        history.GoTo(history.Index + 1);
        history.GoTo(history.Index + 1);
        Assert.Equal(3, document.Sounds.Count);
        document.Sounds[2].Name = "deep";
        Assert.StartsWith("{deep; stop", document.Entries[4].Text);
    }

    [Fact]
    public void CuesWithoutANameOverlap() {
        const string bell = "{[bell, E3]; under}";
        MixLayout two = Mix(Bytes(Start + bell + "\n\n{pause 0.2}\n\n" + bell + "\n"));
        MixPart first = two.Parts[0], second = two.Parts[2];
        Assert.True(second.Start < first.SoundEnd);
        Assert.Equal(first.SoundEnd.Value - first.Start,
                     second.SoundEnd.Value - second.Start, 0.001);
        // They share a track, which isn't that of a sound with the same name.
        MixLayout named = Mix(Bytes(Start + bell + "\n\n" + bell + "\n\n{bell: [wind]; under}\n"));
        Assert.Equal(["bell", "bell"], named.Tracks.Select(track => track.Name));
    }

    [Theory]
    [InlineData("harp", null)]
    [InlineData(" ", "It needs a name.")]
    [InlineData("KNOCK", "There is already a sound with this name.")]
    [InlineData("gale", "There is already a sound with this name.")]
    [InlineData("a;b", "The name can't contain ';'.")]
    [InlineData("pause it", "A name that starts with 'pause' is for pauses.")]
    public void DescribesANameThatCannotBeUsed(string name, string mistake) {
        ScriptDocument document = Read("{gale: [wind]}\n\n{[harp, C4]}");
        Assert.Equal(mistake, ScriptDocumentChecker.DescribeNameMistake(
            document, document.Entries[1].Cue.Sound, name));
    }

    [Fact]
    public void AnExportedChapterHasTheSoundsThatItUses() {
        ScriptDocument document = Read(
            "## A\n\n{gale: [wind]; under; loop}\n\n## B\n\n{sea: [surf]; under}\n\n{gale; stop}");
        ScriptDocument Export(int heading) => ScriptDocumentFile.Read(ChapterExporter.Export(
            document, document.Entries[heading], null, Path.GetFullPath("b.s2a")));
        ScriptDocument second = Export(2);
        Assert.Empty(second.Sounds);
        Assert.Equal("{gale: [wind]; under; loop}\n\n## B\n\n{sea: [surf]; under}\n\n" +
                     "{gale; stop}", Write(second));
        Assert.Empty(Export(0).Sounds);

        // Once another cue has taken it over, the one with its recipe is too early to copy.
        document.Entries.Insert(2, new ScriptEntry(document, "{gale; under; loop; volume=20}"));
        second = Export(3);
        Assert.Equal("gale: [wind]", Assert.Single(second.Sounds).Text);
        Assert.StartsWith("{gale; under; loop; volume=20}\n\n## B", Write(second));
    }

    [Fact]
    public void KeepsTheLayoutInAChaptersFile() {
        string folder = Directory.CreateTempSubdirectory("script2audio").FullName;
        try {
            string script = Path.Combine(folder, "a.s2a");
            const string chapter =
                "## B\n[a.s2a]\n\n{[pad,\n    C3\n    E3\n]}\n\n{gale; stop}\n";
            File.WriteAllText(script, "T\n\nScript\n\n{gale: [wind]; under}\n\n## [b.s2b]\n");
            File.WriteAllText(Path.Combine(folder, "b.s2b"), chapter);
            (ScriptDocument document, _) = ScriptFiles.Open(script);
            Assert.Empty(Check(document));
            Assert.Equal(chapter, Encoding.UTF8.GetString(
                ScriptDocumentFile.WriteFiles(document, script)[0].Contents));
            Assert.DoesNotContain(ScriptParser.Parse(ScriptSource.Load(script)).Problems,
                                  problem => problem.Severity == Severity.Error);
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }
}
