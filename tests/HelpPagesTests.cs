// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for the online help, made from the real documents, which the build copies next to the GUI.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
}
