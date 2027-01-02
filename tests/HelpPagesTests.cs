// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for the online help, made from the real documents, which the build copies next to the GUI.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

public sealed class HelpPagesTests: IDisposable {
    static readonly string Source = Path.Combine(AppContext.BaseDirectory, "docs");

    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    static string[] FindAll(string page, string pattern) {
        return Regex.Matches(page, pattern).Select(match => match.Groups[1].Value).ToArray();
    }

    // The heading can be renamed in the help without anyone thinking of the menu.
    [Fact]
    public void TheMenuGoesToAHeadingThatIsThere() {
        string page = HelpPages.Write(Source, folder, HelpPages.Help);
        string jump = File.ReadAllText(HelpPages.WriteJump(page, HelpPages.StoryHeading));
        string[] target = FindAll(jump, "href=\"([^\"]*)\"")[0].Split('#');
        Assert.Contains($"id=\"{target[1]}\"", File.ReadAllText(Path.Combine(folder, target[0])));
    }

    // A heading that is renamed, or a document that isn't included, would break a link.
    [Fact]
    public void EveryLinkAndImageGoesSomewhere() {
        HelpPages.Write(Source, folder, HelpPages.Help);
        Dictionary<string, string> pages = Directory.GetFiles(folder, "*.html")
            .ToDictionary(Path.GetFileName, File.ReadAllText);
        Assert.Contains("English.html", pages.Keys);
        foreach((string name, string page) in pages) {
            Assert.Contains("src=\"screenshots/logo.svg\"", page);
            foreach(string link in FindAll(page, "(?:href|src)=\"([^\"]*)\"")) {
                if(link.StartsWith("https://")) continue;
                string[] parts = link.Split('#');
                string target = parts[0] == "" ? name : parts[0];
                Assert.True(File.Exists(Path.Combine(folder, target)), $"{name}: {link}");
                if(parts.Length > 1) Assert.Contains($"id=\"{parts[1]}\"", pages[target]);
            }
        }
    }

    // An agent can't tell that a link is broken from what it reads, and goes on without the file.
    [Fact]
    public void EveryLinkForAnAgentGoesSomewhere() {
        const string Address = "https://example.com/agents";
        AgentPages.Write(Source, folder, Address, "https://example.com/HELP.html");
        string[] files = Directory.GetFiles(folder, "*.md", SearchOption.AllDirectories);
        Assert.Contains(Path.Combine(folder, "SCRIPT_FORMAT", "ramps.md"), files);
        foreach(string file in files) {
            string text = File.ReadAllText(file);
            foreach(string link in FindAll(text, @"\]\((" + Address + @"[^)#]*)")) {
                Assert.True(File.Exists(folder + link[Address.Length..]), $"{file}: {link}");
            }
        }
    }

    // F1 goes to the wrong place, and says nothing, if a heading is renamed that a window or the
    // code goes to.
    [Fact]
    public void EveryHelpTopicIsThere() {
        HelpPages.Write(Source, folder, HelpPages.Help);
        string gui = Path.Combine(Path.GetDirectoryName(ThisFile()), "../gui");
        List<HelpTopic> topics = Directory.GetFiles(gui, "*.axaml")
            .SelectMany(path => FindAll(File.ReadAllText(path), "HelpLink.Topic=\"([^\"]*)\""))
            .Select(HelpTopic.Parse).ToList();
        Assert.NotEmpty(topics);
        topics.AddRange(Directory.GetFiles(gui, "*.cs")
            .SelectMany(path => FindAll(File.ReadAllText(path), "SetTopic\\(this, \"([^\"]*)\""))
            .Select(HelpTopic.Parse));
        topics.AddRange(SynthRecipe.Names.Append("nothing").Select(HelpTopic.ForInstrument));
        topics.AddRange(Recipes.Select(row => new HelpTopic("MUSIC_NOTATION.md", (string)row[1])));
        topics.AddRange(Entries.Select(row => HelpTopic.Parse((string)row[1])));
        foreach(HelpTopic topic in topics.Distinct()) {
            string page = Path.GetFileNameWithoutExtension(topic.Document) + ".html";
            Assert.Contains($"id=\"{topic.Heading}\"",
                            File.ReadAllText(Path.Combine(folder, page)));
        }
    }

    static string ThisFile([CallerFilePath] string path = null) => path;

    // The ^ is where the cursor is.
    public static TheoryData<string, string> Recipes => new() {
        { "piano, t=58 r=30^/4 C4", "rubato" },
        { "piano, t=58 ^r=30/4 C4", "rubato" },
        { "piano, t=58 r=30/4^ C4", "rubato" },
        { "piano, {r=30/4^}", "rubato" },
        { "piano, m=3/4^ C4", "time-signatures" },
        { "piano, a=50/2,4^ C4", "accents" },
        { "piano, t=5^8 C4", "settings" },
        { "piano, v~^ C4 v=10", "ramps" },
        { "piano, C4 i=dr^ums kick", "several-instruments" },
        { "piano, seed=1^2 C4", "other-choices-with-a-seed" },
        { "wind, seed=1^2", "other-choices-with-a-seed" },
        { "piano, C^4:8", "notes-chords-and-rests" },
        { "piano, C4:8^", "durations" },
        { "piano, (C4 E^4):2~", "notes-chords-and-rests" },
        { "piano, (C4 E4):2~^", "ties" },
        { "piano, !^ C4", "staccato" },
        { "drums, crash:2!!^", "staccato" },
        { "piano, C4/E^4:2", "glides" },
        { "piano, T:4^", "ticks" },
        { "piano, T:1..^4", "left-to-chance" },
        { "piano, T:1..4?^", "mostly-near-a-middle" },
        { "piano, 2^{ C4 }", "repeats" },
        { "piano, 6?^{ C4 }", "left-to-chance" },
        { "piano, { C4 |^ E4 }", "parts-that-are-played-together" },
        { "drums, ki^ck", "drums" },
        { "foley, u=6^ knock", "foley" },
        { "weather, f=6^0 rain:4", "weather" },
        { "weather, f=20..9^0 rain:4", "left-to-chance" },
        { "piano, C4  ^  E4", "in-brief" },
    };

    [Theory]
    [MemberData(nameof(Recipes))]
    public void TheHelpIsAboutTheWordAtTheCursor(string text, string heading) {
        int place = text.IndexOf('^');
        Assert.Equal(new HelpTopic("MUSIC_NOTATION.md", heading),
                     HelpTopic.ForRecipe(text.Remove(place, 1), place));
    }

    public static TheoryData<string, string> Entries => new() {
        { "{[piano, r=30/4^ C4]; under}", "MUSIC_NOTATION.md#rubato" },
        { "// r=30/4\n{[piano, r=30/4^ C4]; under}", "MUSIC_NOTATION.md#rubato" },
        { "// no^te\n{[piano, C4]; under}", "comments" },
        { "{[piano, C4]; un^der}", "cue-a-sound" },
        { "{[piano, C4]; ramp-start=^2}", "SCRIPT_FORMAT.md#ramps" },
        { "{[pi^ano, C4]}", "INSTRUMENTS.md#piano" },
        { "{lo^op; volume=50}", "cue-a-sound" },
        { "{loop; volume=50^}", "SCRIPT_FORMAT.md#volumes" },
        { "{pause ^2}", "pauses" },
        { "Mara: [sad^; pitch=2] Hi.", "SCRIPT_FORMAT.md#moods" },
        { "Mara: [stop^] Hi.", "SCRIPT_FORMAT.md#moods" },
        { "Mara: [sad; pitch=2]^ Hi.", "pitch" },
        { "Mara: [sad; #mark^ The pitch] Hi.", "bookmarks" },
        { "Mara: Hi [si^gh] there.", "add-a-laugh-or-a-sigh" },
        { "Mara: This is [##ti^tle].", "refer-to-a-heading-in-a-dialog" },
        { "Mara: Go; tempo=^2; now.", "dialogs" },
        { "## The St^orm", "chapters-and-sections" },
    };

    [Theory]
    [MemberData(nameof(Entries))]
    public void TheHelpIsAboutThePartOfTheEntryAtTheCursor(string text, string topic) {
        var document = new ScriptDocument();
        document.Voices.Add(new VoiceEntry { Name = "Mara" });
        int place = text.IndexOf('^');
        var entry = new ScriptEntry(document, text.Remove(place, 1));
        Assert.Equal(HelpTopic.Parse(topic), HelpTopic.ForEntry(entry, place));
    }
}
