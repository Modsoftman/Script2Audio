// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Writes the website to site/out: a start page, the pages of the online help, which HelpPages
// makes as it does for the GUI, and in the folder "agents" the same documents as plain Markdown,
// with a start page of their own. Run it from the top folder:
//
//   dotnet run site/build.cs [<address>]
//
// The address is where the site will be, for the full links that chat assistants need.

#:project ../api/Script2Audio.Api.csproj
#:property PublishAot=false
#:property ImplicitUsings=disable
#:property Nullable=disable

using System;
using System.IO;
using System.Linq;

string address = (args.Length > 0 ? args[0] : "https://modsoftman.github.io/Script2Audio")
    .TrimEnd('/');
string version = File.ReadAllText("VERSION").Trim();
string output = Path.Combine("site", "out"), agents = Path.Combine(output, "agents");

if(Directory.Exists(output)) Directory.Delete(output, recursive: true);
HelpPages.Write("docs", output, HelpPages.Help, home: "index.html");
File.Copy(Path.Combine("gui", "logo.svg"), Path.Combine(output, "screenshots", "logo.svg"));
WritePage("index.html", Path.Combine(output, "index.html"));

// They keep their folders, so that the links between them work. The help isn't one of them, as it
// is about the window, so the links to it go to its web page.
string[] documents = ["STORY_TO_SCRIPT.md", "SCRIPT_FORMAT.md", "MUSIC_NOTATION.md",
                      "INSTRUMENTS.md", "TASKAGI_API.md", "example/example_script.s2a",
                      "example/synthesized_sounds.s2a", "example/piano_pieces.s2a",
                      "example/string_pieces.s2a"];
foreach(string name in documents.Concat(
            Directory.GetFiles(Path.Combine("docs", "voices"), "*.md")
                     .Select(path => $"voices/{Path.GetFileName(path)}"))) {
    string target = Path.Combine(agents, name);
    Directory.CreateDirectory(Path.GetDirectoryName(target));
    File.WriteAllText(target, File.ReadAllText(Path.Combine("docs", name))
        .Replace("](help/HELP.md", "](../HELP.html"));
}
WritePage("agents.html", Path.Combine(agents, "index.html"));
Console.WriteLine($"Wrote the site for {address} to {output}");

// Writes the page "name" of the folder "site" to "path", with the version and the address in it.
void WritePage(string name, string path) {
    File.WriteAllText(path, File.ReadAllText(Path.Combine("site", name))
        .Replace("{version}", version).Replace("{address}", address));
}
