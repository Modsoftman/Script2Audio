// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for what the tutorial says, made with the real example script.

using System;
using System.IO;
using System.Linq;
using Xunit;

public sealed class TutorialTests {
    static ScriptDocument ReadExample() => ScriptDocumentFile.Read(File.ReadAllBytes(
        ExampleScript.PathIn(Path.Combine(AppContext.BaseDirectory, "docs", "example"))));

    // After a change to the example, change what the tutorial says about it, and the page about the
    // app on modsoftman.com.
    [Fact]
    public void EverythingThatItExplainsIsInTheExample() {
        var tutorial = new Tutorial(ReadExample());
        Assert.Empty(tutorial.Missing);
        Assert.NotEmpty(tutorial.Tips);
    }

    [Fact]
    public void AnExampleThatHasChangedLosesOnlyThoseTips() {
        ScriptDocument document = ReadExample();
        int all = new Tutorial(document).Tips.Count;
        document.Voices[0].Text = "Narrator: Rupert";
        var tutorial = new Tutorial(document);
        Assert.Single(tutorial.Missing);
        Assert.InRange(tutorial.Tips.Count, all - 10, all - 1);
    }

    [Fact]
    public void TheTourCanBeJoinedAnywhere() {
        var tutorial = new Tutorial(ReadExample());
        Assert.Null(tutorial.StopBefore(tutorial.Stops[0]));
        Assert.Null(tutorial.StopAfter(tutorial.Stops[^1]));
        TutorialTip tip = tutorial.Tips.First(t => !t.IsStop && t.Text.StartsWith("Repeats"));
        Assert.Equal(0, tutorial.NumberOf(tip));
        int before = tutorial.NumberOf(tutorial.StopBefore(tip));
        Assert.Equal(before + 1, tutorial.NumberOf(tutorial.StopAfter(tip)));
    }
}
