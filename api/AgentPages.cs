// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Makes the part of the website that is for AI agents: the documents as plain Markdown, and the
// long ones also in parts, a file for each heading. An agent that reads web pages gets the whole of
// each, so this way it only reads what it needs, and keeps the rest of its context for the story.
// There is still only one copy of each document to look after.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;


// AGENT PAGES
// Turns the folder of documents into a folder of Markdown files for AI agents.
//
public static class AgentPages {
    // The folder of the documents that are only for agents, all of which are published.
    const string OwnFolder = "agents/";

    // The folder of the example scripts, all of which are published too.
    const string ExampleFolder = "example";

    // The others that agents need, as paths in the folder of documents.
    static readonly string[] Others =
        ["SCRIPT_FORMAT.md", "MUSIC_NOTATION.md", "INSTRUMENTS.md", "TASKAGI_API.md"];

    // The ones that are also written in parts. They are for looking things up, not for reading.
    static readonly string[] Divided =
        ["SCRIPT_FORMAT.md", "MUSIC_NOTATION.md", "INSTRUMENTS.md"];

    // The headings that start a part. The title of the document is level 1.
    const int FirstLevel = 2, LastLevel = 4;

    static readonly Regex Heading = new(@"^(#{2,6}) (.+)$");
    static readonly Regex Link = new(@"\]\((?!https?:)([^)#\s]*)(#[^)\s]+)?\)");

    // One part of a document. "Slug" is the address of its heading, and "Level" how deep that is.
    sealed record Part(string Document, string Slug, string Title, int Level, string Text) {
        public string Path => $"{Document[..^3]}/{Slug}.md";
    }


    // WRITE
    // Writes the files to the folder "target". "address" is where that will be on the web, without
    // a slash at the end, and "helpAddress" the web page of the help. All links are full ones, as
    // many assistants can only open an address that they have been given. Throws if a document
    // can't be read or a file can't be written.
    //
    public static void Write(string source, string target, string address, string helpAddress) {
        IEnumerable<string> own = Directory.GetFiles(
            Path.Combine(source, OwnFolder), "*.md", SearchOption.AllDirectories);
        IEnumerable<string> examples = Directory.GetFiles(
            Path.Combine(source, ExampleFolder), "*" + ScriptParser.FileExtension);
        List<string> names = Others.Concat(own.Concat(examples)
            .Select(path => Path.GetRelativePath(source, path).Replace('\\', '/'))).ToList();
        var texts = names.ToDictionary(name => name, name => File.ReadAllText(
            Path.Combine(source, name)).ReplaceLineEndings("\n"));

        var parts = new List<Part>();
        // The part that each heading of a divided document is in, by its document and address.
        var places = new Dictionary<string, Part>();
        foreach(string name in Divided) parts.AddRange(Divide(name, texts[name], places));

        // Where a link in "document" goes to. Links in a whole document to itself stay short.
        string Follow(Match link, string document, bool isPart) {
            string path = link.Groups[1].Value, heading = link.Groups[2].Value;
            if(path == "" && !isPart) return link.Value;
            string folder = Path.GetDirectoryName(document);
            string to = path == "" ? document
                                   : Path.GetRelativePath(".", Path.Combine(folder, path))
                                         .Replace('\\', '/');
            if(to == HelpPages.Help) return $"]({helpAddress}{heading})";
            if(places.TryGetValue(to + heading, out Part part)) {
                bool isItsOwn = heading == "#" + part.Slug;
                return $"]({address}/{part.Path}{(isItsOwn ? "" : heading)})";
            }
            return $"]({address}/{Publish(to)}{heading})";
        }

        foreach((string name, string text) in texts) {
            Save(target, Publish(name), name.EndsWith(".md")
                ? Link.Replace(text, link => Follow(link, name, isPart: false)) : text);
        }
        foreach(Part part in parts) {
            string body = Link.Replace(part.Text, link => Follow(link, part.Document, true));
            var text = new StringBuilder($"# {part.Title}\n\n{body.Trim('\n')}\n");
            Part[] under = parts.SkipWhile(other => other != part).Skip(1)
                .TakeWhile(other => other.Document == part.Document && other.Level > part.Level)
                .ToArray();
            if(under.Length > 0) {
                text.Append("\nUnder this heading:\n\n");
                foreach(Part other in under) {
                    text.Append($"- [{other.Title}]({address}/{other.Path})\n");
                }
            }
            text.Append($"\n---\n\nEnd of {part.Path}\n");
            Save(target, part.Path, text.ToString());
        }
    }


    // DIVIDE
    // Returns the parts of a document, and adds each of its headings to "places". What is before
    // the first heading, such as the introduction, is only in the whole document.
    //
    static List<Part> Divide(string name, string text, Dictionary<string, Part> places) {
        var parts = new List<Part>();
        var headings = new List<string>();
        var lines = new List<string>();
        string title = null;
        int level = 0;
        bool isCode = false;

        void Finish() {
            if(title is not null) {
                var part = new Part(name, SlugOf(title), title, level, string.Join('\n', lines));
                parts.Add(part);
                foreach(string heading in headings) places.Add($"{name}#{heading}", part);
            }
            headings.Clear();
            lines.Clear();
        }

        // The line at the end says that the whole document is there, which is not for a part.
        string end = $"\n---\n\nEnd of {name}\n";
        if(text.EndsWith(end)) text = text[..^end.Length];
        foreach(string line in text.Split('\n')) {
            if(line.StartsWith("```")) isCode = !isCode;
            Match heading = isCode ? Match.Empty : Heading.Match(line);
            int depth = heading.Groups[1].Length;
            if(heading.Success && depth is >= FirstLevel and <= LastLevel) {
                Finish();
                title = heading.Groups[2].Value;
                level = depth;
            } else {
                lines.Add(line);
            }
            if(heading.Success) headings.Add(SlugOf(heading.Groups[2].Value));
        }
        Finish();
        return parts;
    }


    // SLUG OF
    // Returns the address that GitHub and HelpPages give a heading.
    //
    static string SlugOf(string heading) {
        string plain = Regex.Replace(heading.ToLowerInvariant(), @"[^\p{L}\p{N}\s_-]", "");
        return plain.Replace(' ', '-');
    }


    // Returns the path that a document has on the website. The folder of the agents' own documents
    // is left out, as it was made later, and links in older versions of the help go to them.
    static string Publish(string document) {
        return document.StartsWith(OwnFolder) ? document[OwnFolder.Length..] : document;
    }

    static void Save(string folder, string name, string text) {
        string path = Path.Combine(folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, text);
    }
}
