// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for the example script that comes with the GUI, made with the real one, which the build
// copies next to the GUI with the documents.

using System;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

public sealed class ExampleScriptTests: IDisposable {
    static readonly string Source = Path.Combine(AppContext.BaseDirectory, "docs",
                                                  "example");
    static readonly string Knocking = Path.Combine("sounds", "knocking.mp3");

    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;
    readonly ExampleScript example = new(Source);

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    // Reads the example as it is after it has been copied, with its sounds.
    Script Copy() {
        example.CopyTo(folder);
        string path = ExampleScript.PathIn(folder);
        CheckResult result = ScriptParser.Parse(File.ReadAllBytes(path), folder);
        Assert.Empty(result.Problems);
        return result.Script;
    }

    // Any difference would make the user pay for the example's speech, or install files for
    // nothing. After a change to the example, generate its speech, and copy the files that this
    // names from the folder of the speech cache to docs/example/speech, or delete them there. A
    // dialog with a later take also has the ones before it, so that a copy can go back to them.
    [Fact]
    public void ItsSpeechIsThatOfItsDialogs() {
        var takes = Copy().Dialogs.SelectMany(
            dialog => Enumerable.Range(1, dialog.Take).Select(take => dialog with { Take = take }));
        Assert.Equal(takes.Select(SpeechCache.FileName).Distinct().Order(),
                     Directory.GetFiles(example.SpeechFolder).Select(Path.GetFileName).Order());
    }

    // An AI agent copies how it is written, so a change to the format mustn't leave it wrong.
    [Fact]
    public void TheScriptInTheInstructionsForAnAgentHasNoMistakes() {
        string text = File.ReadAllText(Path.Combine(Source, "..", "STORY_TO_SCRIPT.md"));
        string script = text.ReplaceLineEndings("\n").Split("```text\n")[^1].Split("```")[0];
        CheckResult result = ScriptParser.Parse(Encoding.UTF8.GetBytes(script));
        Assert.Empty(result.Problems);
        Assert.Equal("The Late Train.", result.Script.Dialogs.First().Text);
    }

    [Fact]
    public void OnlyFilesThatWouldBeLostCountAsChanged() {
        Assert.Empty(example.FindChanged(folder));
        Copy();
        Assert.Empty(example.FindChanged(folder));
        File.WriteAllText(Path.Combine(folder, Knocking), "mine");
        Assert.Equal([Knocking], example.FindChanged(folder));
        Copy();
        Assert.Empty(example.FindChanged(folder));
    }

    [Fact]
    public void AddingItsSpeechKeepsWhatIsThere() {
        Script script = Copy();
        string speech = Path.Combine(folder, "speech");
        Directory.CreateDirectory(speech);
        string paidFor = Path.Combine(speech, SpeechCache.FileName(script.Dialogs[0]));
        byte[] mine = FakeMp3.Clip(3);
        File.WriteAllBytes(paidFor, mine);

        var speeches = new SpeechCache(null, speech);
        speeches.Add(example.SpeechFolder);
        Assert.Empty(speeches.FindMissing(script.Dialogs));
        Assert.Equal(mine, File.ReadAllBytes(paidFor));

        // Whatever else is in such a folder isn't speech of ours.
        File.WriteAllBytes(Path.Combine(folder, "song.mp3"), mine);
        speeches.Add(folder);
        Assert.False(File.Exists(Path.Combine(speech, "song.mp3")));
    }

    // It has every sound that can be synthesized, and the examples of the notation in the help.
    [Fact]
    public void TheSynthesizedSoundsHaveNoMistakes() {
        CheckResult result = ScriptParser.Parse(File.ReadAllBytes(
            Path.Combine(AppContext.BaseDirectory, "synthesized_sounds.s2a")), folder);
        Assert.Empty(result.Problems);
        Assert.Empty(SynthRecipe.Names.Except([SynthRecipe.TbdName]).Except(
            result.Script.Blocks.OfType<Cue>().Select(
                cue => SynthRecipe.Parse(cue.Sound.Path).Name)));
    }
}
