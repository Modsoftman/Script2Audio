// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for what the tutorial says, made with the real example script.

using System;
using System.IO;
using Xunit;

public sealed class TutorialTests {
    static ScriptDocument ReadExample() => ScriptDocumentFile.Read(File.ReadAllBytes(
        ExampleScript.TutorialIn(Path.Combine(AppContext.BaseDirectory, "docs", "example"))));

    // After a change to the example, change what the tutorial says about it, and the page about the
    // app on modsoftman.com.
    [Fact]
    public void EverythingThatItExplainsIsInTheExample() {
        var tutorial = new Tutorial(ReadExample());
        Assert.Empty(tutorial.Missing);
        Assert.NotEmpty(tutorial.Tips);
    }
}
