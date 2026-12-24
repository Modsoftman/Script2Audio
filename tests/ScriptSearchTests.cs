// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for find and replace without the GUI: what each scope has in it, and that replacing names
// keeps the characters and the sounds.

using System;
using System.Linq;
using System.Text;
using Xunit;

public class ScriptSearchTests {
    const string Script = """
        Mara's bell

        Voices

        Mara: Nadia; volume=50
        Tom: Victor

        Sounds

        bell: bell.mp3

        Script

        ## Mara and the bell

        Mara: [ringing a bell] The bell! [sad] Tom, the Bell [#title] rang.

        {bell; under}

        tom: Doorbells, Mara?

        """;

    readonly ScriptDocument document =
        ScriptDocumentFile.Read(Encoding.UTF8.GetBytes(Script.ReplaceLineEndings("\n")));
    readonly ScriptSearch search;

    public ScriptSearchTests() {
        search = new ScriptSearch(document);
    }

    // Returns what is around each match, with the match itself in angle brackets.
    string[] Find(SearchOptions options) => search.FindAll(options).Select(match => {
        string text = match.Entry?.Text ?? document.Title;
        return text[Math.Max(0, match.Start - 4)..match.Start] + "<" +
               text[match.Start..match.End] + ">";
    }).ToArray();

    string[] Texts => document.Entries.Select(entry => entry.Text).ToArray();

    [Fact]
    public void EachScopeHasItsOwnParts() {
        Assert.Equal(["ra's< bell>"], Find(new SearchOptions(" bell"))[..1]);
        Assert.Equal(["a's <bell>", "<bell>", "ll: <bell>", "the <bell>", "g a <bell>",
                      "The <bell>", "the <Bell>", "{<bell>", "Door<bell>"],
                     Find(new SearchOptions("bell")));
        Assert.Equal(["the <bell>", "g a <bell>", "The <bell>", "the <Bell>", "{<bell>",
                      "Door<bell>"],
                     Find(new SearchOptions("bell", SearchScope.Script)));
        Assert.Equal(["The <bell>", "the <Bell>", "Door<bell>"],
                     Find(new SearchOptions("bell", SearchScope.Dialog)));
        // Neither the names, nor what refers to a heading.
        Assert.Equal(["ls, <Mara>"], Find(new SearchOptions("mara", SearchScope.Dialog)));
        Assert.Empty(Find(new SearchOptions("title", SearchScope.Dialog)));
        Assert.Empty(Find(new SearchOptions("")));
    }

    // Also when the new name has the old one in it, which must not be replaced again, and when the
    // script has the name in another case.
    [Theory]
    [InlineData("Tom", "Old Tom", false)]
    [InlineData("Tom", "Old Tom", true)]
    [InlineData("Tom", "Bill", false)]
    [InlineData("Tom", "Bill", true)]
    public void ACharacterCanBeRenamedEverywhere(string name, string newName, bool matchCase) {
        VoiceEntry tom = document.Voices[1];
        search.ReplaceAll(new SearchOptions(name, MatchCase: matchCase), newName);
        document.AddMissing();
        Assert.Equal([document.Voices[0], tom], document.Voices);
        Assert.Equal((newName, "Victor"), (tom.Name, tom.Voice));
        Assert.Same(tom, document.Entries[^1].Speaker);
        Assert.Equal($"{newName}: Doorbells, Mara?", Texts[^1]);
        Assert.Contains($"] {newName}, the", Texts[1]);
    }

    [Fact]
    public void ReplacesASoundAndTheTitle() {
        Assert.Equal(9, search.ReplaceAll(new SearchOptions("bell"), "gong"));
        document.AddMissing();
        Assert.Equal("Mara's gong", document.Title);
        Assert.Equal("gong: gong.mp3", Assert.Single(document.Sounds).Text);
        Assert.Same(document.Sounds[0], document.Entries[2].Cue.Sound);
        Assert.Equal("{gong; under}", Texts[2]);
    }

    // Where the lines of a dialog end makes no difference to how it sounds.
    [Theory]
    [InlineData(SearchScope.Dialog)]
    [InlineData(SearchScope.Everywhere)]
    public void ANewLineInADialogIsABlank(SearchScope scope) {
        document.Entries[^1].Text = "Tom: Open the\nold  \n door. The old\ndoors!";
        var options = new SearchOptions("the old door", scope, WholeWords: true);
        SearchMatch match = Assert.Single(search.FindAll(options));
        Assert.Equal("the\nold  \n door", Texts[^1][match.Start..match.End]);
        search.Replace(match, "a gate");
        Assert.Equal("Tom: Open a gate. The old\ndoors!", Texts[^1]);
        // Only blanks do that, and what isn't in the match stays on its line.
        Assert.Empty(search.FindAll(new SearchOptions("olddoors", scope)));
        search.ReplaceAll(new SearchOptions("doors", scope), "gates");
        Assert.Equal("Tom: Open a gate. The old\ngates!", Texts[^1]);
    }

    // It would become two dialogs the next time that it is edited.
    [Fact]
    public void LeavesNoBlankLineInADialog() {
        document.Entries[^1].Text = "Tom: One\nbell\ntwo.";
        search.ReplaceAll(new SearchOptions("bell", SearchScope.Dialog), "");
        Assert.Equal("Tom: One\ntwo.", Texts[^1]);
    }
}
