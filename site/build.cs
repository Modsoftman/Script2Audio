// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Writes the website to site/out: a start page, the pages of the online help, which HelpPages
// makes as it does for the GUI, and in the folder "agents" the same documents as plain Markdown,
// which AgentPages makes, with a start page of their own. Run it from the top folder:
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
using System.Text.RegularExpressions;

string address = (args.Length > 0 ? args[0] : "https://modsoftman.github.io/Script2Audio")
    .TrimEnd('/');
string version = File.ReadAllText("VERSION").Trim();
string output = Path.Combine("site", "out"), agents = Path.Combine(output, "agents");

if(Directory.Exists(output)) Directory.Delete(output, recursive: true);
HelpPages.Write("docs", output, HelpPages.Help, home: "index.html");
File.Copy(Path.Combine("gui", "logo.svg"), Path.Combine(output, "screenshots", "logo.svg"));
WritePage("index.html", Path.Combine(output, "index.html"));

AgentPages.Write("docs", agents, $"{address}/agents", $"{address}/HELP.html");
WritePage("agents.html", Path.Combine(agents, "index.html"));
Console.WriteLine($"Wrote the site for {address} to {output}");

// Writes the page "name" of the folder "site" to "path", with the version and the address in it,
// and the size of a file for agents in place of its name, as in "{size:SCRIPT_BASICS.md}".
void WritePage(string name, string path) {
    string page = File.ReadAllText(Path.Combine("site", name))
        .Replace("{version}", version).Replace("{address}", address);
    File.WriteAllText(path, Regex.Replace(page, @"\{size:([^}]+)\}", size =>
        $"{new FileInfo(Path.Combine(agents, size.Groups[1].Value)).Length / 1000.0:0} KB"));
}
