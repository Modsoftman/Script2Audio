// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for the example scripts that come with the GUI, made with the real ones, which the build
// copies next to the GUI with the documents.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

public sealed class ExampleScriptTests: IDisposable {
    static readonly string Source = Path.Combine(AppContext.BaseDirectory, "docs",
                                                  "example");
    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;
    static readonly string Speech = ExampleScript.SpeechIn(Source);

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    // Reads the script as it is, with the sounds beside it.
    static Script Read(string path) {
        CheckResult result = ScriptParser.Parse(File.ReadAllBytes(path),
                                                Path.GetDirectoryName(path));
        Assert.Empty(result.Problems);
        return result.Script;
    }

    static Script ReadTutorial() => Read(ExampleScript.TutorialIn(Source));

    // Any difference would leave an example without some of its speech, or install files for
    // nothing. After a change to an example, generate its speech, and copy the files that this
    // names from the folder of the speech cache to docs/example/speech, or delete them there. A
    // dialog with a later take also has the ones before it, so that a copy can go back to them.
    [Fact]
    public void TheirSpeechIsThatOfTheirDialogs() {
        IReadOnlyList<ExampleScript> examples = ExampleScript.FindAll(Source);
        Assert.NotEmpty(examples);
        var takes = examples.SelectMany(example => Read(example.FilePath).Dialogs).SelectMany(
            dialog => Enumerable.Range(1, dialog.Take).Select(take => dialog with { Take = take }));
        Assert.Equal(takes.Select(SpeechCache.FileName).Distinct().Order(),
                     Directory.GetFiles(Speech, "*.mp3").Select(Path.GetFileName).Order());
    }

    // It has cues, dialogs and headings that touch, and sounds and comments of every kind.
    [Fact]
    public void OpeningAndSavingTheExampleChangesNothing() {
        byte[] file = File.ReadAllBytes(Path.Combine(Source, "example_script.s2a"));
        ScriptDocument document = ScriptDocumentFile.Read(file);
        Assert.Empty(ScriptDocumentChecker.Check(document, Source));
        Assert.Equal(Encoding.UTF8.GetString(file),
                     Encoding.UTF8.GetString(ScriptDocumentFile.Write(document)));
    }

    // An AI agent copies how it is written, so a change to the format mustn't leave it wrong.
    [Theory]
    [InlineData("STORY_TO_SCRIPT.md", "The Late Train")]
    [InlineData("SCRIPT_BASICS.md", "The Visitor")]
    [InlineData("SCRIPT_SOUNDS.md", "The Storm")]
    [InlineData("DIRECT_VOICES.md", "The Last Ferry")]
    public void TheScriptInTheInstructionsForAnAgentHasNoMistakes(string name, string title) {
        string path = Path.Combine(Source, "..", "agents", name);
        string text = File.ReadAllText(path).ReplaceLineEndings("\n");
        string script = text.Split("```text\n").Single(part => part.StartsWith(title + "\n"))
                            .Split("```")[0];
        CheckResult result = ScriptParser.Parse(Encoding.UTF8.GetBytes(script));
        Assert.Empty(result.Problems);
        Assert.NotEmpty(result.Script.Dialogs);
    }

    // What it is saved over or beside is the user's, and so is everything that they do in it then.
    [Fact]
    public void ACopyHasItsFilesAndLosesNoneOfTheUsers() {
        string sounds = Path.Combine(folder, "sounds"), mine = Path.Combine(sounds, "knocking.mp3");
        Directory.CreateDirectory(sounds);
        File.WriteAllText(mine, "mine");
        string path = ExampleScript.TutorialIn(Source), copy = Path.Combine(folder, "copy.s2a");
        ExampleScript.SaveCopy(path, copy);

        Assert.Equal("mine", File.ReadAllText(mine));
        Assert.Contains(Read(copy).Sounds, sound => sound.Path.EndsWith("knocking_2.mp3"));
        Assert.Equal(File.ReadAllBytes(Path.Combine(Source, "sounds", "knocking.mp3")),
                     File.ReadAllBytes(Path.Combine(sounds, "knocking_2.mp3")));
        Assert.True(File.Exists(Path.Combine(folder, "art", "cover.jpg")));
        byte[] example = File.ReadAllBytes(path);
        Assert.Throws<InvalidDataException>(() => ExampleScript.SaveCopy(path, path));
        Assert.Equal(example, File.ReadAllBytes(path));
    }

    [Fact]
    public void AddingItsSpeechKeepsWhatIsThere() {
        Script script = ReadTutorial();
        string speech = Path.Combine(folder, "speech");
        Directory.CreateDirectory(speech);
        string paidFor = Path.Combine(speech, SpeechCache.FileName(script.Dialogs[0]));
        byte[] mine = FakeMp3.Clip(3);
        File.WriteAllBytes(paidFor, mine);

        var speeches = new SpeechCache(null, speech);
        speeches.Add(Speech);
        Assert.Empty(speeches.FindMissing(script.Dialogs));
        Assert.Equal(mine, File.ReadAllBytes(paidFor));

        // Whatever else is in such a folder isn't speech of ours.
        File.WriteAllBytes(Path.Combine(folder, "song.mp3"), mine);
        speeches.Add(folder);
        Assert.False(File.Exists(Path.Combine(speech, "song.mp3")));
    }

    // It has every sound that can be synthesized, and the examples of the notation in the help.
    // Step 14 of docs/design/ux.md adds one with "music,".
    [Fact]
    public void TheSynthesizedSoundsHaveNoMistakes() {
        CheckResult result = ScriptParser.Parse(File.ReadAllBytes(
            Path.Combine(AppContext.BaseDirectory, "synthesized_sounds.s2a")), folder);
        Assert.Empty(result.Problems);
        string[] missing = [SynthRecipe.TbdName, SynthRecipe.MusicName];
        Assert.Empty(SynthRecipe.Names.Except(missing).Except(
            result.Script.Blocks.OfType<Cue>().Select(
                cue => SynthRecipe.Parse(cue.Sound.Path).Name)));
    }
}
