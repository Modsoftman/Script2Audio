// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Makes the online help: web pages of the documents that users read, each with a table of contents
// on its left. The documents are Markdown, so that they can be read in the repository as well, and
// so that there is only one copy of the script format.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Extensions.Tables;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;


// HELP PAGES
// Turns the folder of documents that comes with the GUI into a folder of pages for a web browser.
//
public static class HelpPages {
    // The documents that the Help menu opens. These are paths in the folder of documents. The pages
    // are all in one folder, under the names of the files.
    public const string Help = "help/HELP.md";
    public const string ScriptFormat = "SCRIPT_FORMAT.md";

    // The address of the heading in the help that the Help menu goes straight to.
    public const string StoryHeading = "turn-a-story-into-a-script-with-ai";

    // The one that the About window opens.
    public const string Notices = "THIRD_PARTY_NOTICES.md";

    // Every document, in the order that the pages list them. The API, the examples and the
    // instructions for an AI agent are there because the others link to them, and the voices
    // because the instructions do.
    static readonly string[] Documents =
        [Help, ScriptFormat, "MUSIC_NOTATION.md", "INSTRUMENTS.md",
         "agents/STORY_TO_SCRIPT.md", "agents/SCRIPT_BASICS.md", "agents/SCRIPT_SOUNDS.md",
         "agents/SOUND_CHEAT_SHEET.md", "agents/DIRECT_VOICES.md", "agents/LONG_STORIES.md",
         "agents/MAKE_COVER.md", "agents/voices/VOICES.md", "TASKAGI_API.md",
         "example/example_script.s2a", "example/effects.s2a",
         "example/synthesized_music.s2a", "example/synthesized_sound_effects.s2a", Notices];

    // Where the lists of voices are. Those of the languages have pages too, but only VOICES.md,
    // which links to them, is in the table of contents, as there are so many.
    const string VoicesFolder = "agents/voices";

    // Where the screenshots and the logo are: beside the help, which has links to them, and beside
    // its page.
    const string ImageFolder = "screenshots";

    // The logo, which is at the top of every page.
    const string Logo = "logo.svg";

    // The headings that the table of contents has. The title of the document is level 1.
    const int FirstLevel = 2, LastLevel = 3;

    // This gives the headings the same addresses as GitHub does, so that links work in both.
    static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables().UseAutoIdentifiers(AutoIdentifierOptions.GitHub).Build();

    const string Style = """
        :root { color-scheme: light dark; --line: light-dark(#d8dce2, #3c4048);
                --soft: light-dark(#f4f6f8, #22252a); --link: light-dark(#1a5fb4, #8ab8f5); }
        body { margin: 0; font: 16px/1.55 "Segoe UI", system-ui, sans-serif;
               background: light-dark(#fff, #181a1e); color: light-dark(#1d2025, #e2e4e8); }
        a { color: var(--link); }
        nav { position: fixed; top: 0; bottom: 0; left: 0; width: 270px; box-sizing: border-box;
              padding: 20px 16px 40px; overflow-y: auto; background: var(--soft);
              border-right: 1px solid var(--line); font-size: 14px; line-height: 1.35; }
        nav ul { list-style: none; margin: 0; padding: 0; }
        nav li li { padding-left: 14px; }
        nav a { display: block; padding: 4px 6px; border-radius: 4px; color: inherit;
                text-decoration: none; }
        nav a:hover { background: var(--line); }
        nav .document { margin-top: 8px; font-weight: 600; }
        nav [aria-current] { color: var(--link); }
        main { margin-left: 270px; padding: 24px 48px 80px; }
        main > * { max-width: 860px; }
        h1 { margin-top: 0; }
        h2 { margin-top: 2.2em; padding-bottom: 6px; border-bottom: 1px solid var(--line); }
        h3 { margin-top: 1.8em; }
        h1, h2, h3, h4 { line-height: 1.25; scroll-margin-top: 16px; }
        img { max-width: 100%; height: auto; border: 1px solid var(--line); border-radius: 6px; }
        .logo { display: block; width: 96px; margin-bottom: 12px; border: 0; border-radius: 0; }
        code { font: 0.9em Consolas, monospace; background: var(--soft); padding: 1px 4px;
               border-radius: 3px; }
        pre { background: var(--soft); border: 1px solid var(--line); border-radius: 6px;
              padding: 12px 14px; overflow-x: auto; }
        pre code { background: none; padding: 0; }
        pre .language-prompt { white-space: pre-wrap; overflow-wrap: anywhere; }
        table { border-collapse: collapse; display: block; overflow-x: auto; }
        th, td { border: 1px solid var(--line); padding: 6px 10px; text-align: left;
                 vertical-align: top; }
        thead { background: var(--soft); }
        @media (max-width: 760px) {
            nav { position: static; width: auto; border-right: 0;
                  border-bottom: 1px solid var(--line); }
            main { margin-left: 0; padding: 20px; }
        }
        @media print { nav { display: none; } main { margin-left: 0; padding: 0; } }
        """;


    // WRITE
    // Makes the pages of all the documents in the folder "source", in place of any that were made
    // in "target" before. Returns the path of the page of "document", which is one of the names
    // above. "home" is the page that the website starts with, which the table of contents then
    // links to, or null in the app, which has none. Throws if a document can't be read, or a page
    // can't be written.
    //
    public static string Write(string source, string target, string document,
                               string home = null) {
        Directory.CreateDirectory(Path.Combine(target, ImageFolder));
        foreach(string image in Directory.GetFiles(
                    Path.Combine(source, Path.GetDirectoryName(Help), ImageFolder))) {
            File.Copy(image, Path.Combine(target, ImageFolder, Path.GetFileName(image)),
                      overwrite: true);
        }

        List<string> names = Documents.Union(
            Directory.GetFiles(Path.Combine(source, VoicesFolder), "*.md")
                     .Select(path => $"{VoicesFolder}/{Path.GetFileName(path)}")).ToList();
        List<(string Name, MarkdownDocument Contents)> all =
            names.Select(name => (name, Read(source, name, names))).ToList();
        var listed = all.Where(document => Documents.Contains(document.Name)).ToList();
        foreach((string name, MarkdownDocument contents) in all) {
            File.WriteAllText(Path.Combine(target, PageOf(name)),
                              MakePage(name, contents, listed, home));
        }
        return Path.Combine(target, PageOf(document));
    }


    // WRITE JUMP
    // Makes a page that goes straight on to "heading", the address of a heading in the page at the
    // path "page", and returns its path. It is needed because Windows opens a file in the browser
    // without the part of its address after the #. Its name has both in it, as several pages can
    // have the same heading, and a heading can be called the same as a page. Throws if it can't be
    // written.
    //
    public static string WriteJump(string page, string heading) {
        string path = Path.Combine(
            Path.GetDirectoryName(page),
            $"{Path.GetFileNameWithoutExtension(page)}-{heading}.html");
        string target = $"{Path.GetFileName(page)}#{heading}";
        File.WriteAllText(path, $"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
            <meta charset="utf-8">
            <meta http-equiv="refresh" content="0; url={target}">
            <title>script2audio Help</title>
            </head>
            <body><a href="{target}">Go to the help</a></body>
            </html>

            """);
        return path;
    }


    // READ
    // Returns the document with its links to others of "names", all the documents, changed to be to
    // their pages. A script becomes a document that shows its text. Throws if it can't be read.
    //
    static MarkdownDocument Read(string source, string name, List<string> names) {
        string path = Path.Combine(source, name);
        string text = File.ReadAllText(path);
        if(Path.GetExtension(path) == ScriptParser.FileExtension) {
            text = $"# Example: {Path.GetFileName(path)}\n\n```text\n{text}\n```\n";
        }
        MarkdownDocument contents = Markdown.Parse(text, Pipeline);

        // A | in a table has to be written as \|, which GitHub shows without the backslash, but
        // Markdig doesn't if it is in code.
        foreach(CodeInline code in contents.Descendants<TableCell>()
                                           .SelectMany(cell => cell.Descendants<CodeInline>())) {
            code.Content = code.Content.Replace("\\|", "|");
        }
        foreach(LinkInline link in contents.Descendants<LinkInline>()) {
            string[] parts = link.Url.Split('#', 2);
            if(parts[0] == "" || Uri.IsWellFormedUriString(parts[0], UriKind.Absolute)) continue;
            // A link is from the folder that the document is in.
            string linked = Path.GetRelativePath(
                source, Path.Combine(Path.GetDirectoryName(path), parts[0])).Replace('\\', '/');
            if(!names.Contains(linked)) continue;
            parts[0] = PageOf(linked);
            link.Url = string.Join('#', parts);
        }
        return contents;
    }

    static string PageOf(string document) {
        return Path.GetFileNameWithoutExtension(document) + ".html";
    }


    // MAKE PAGE
    // "all" is the documents that the table of contents has, and "home" is as for Write.
    //
    static string MakePage(string name, MarkdownDocument contents,
                           IEnumerable<(string Name, MarkdownDocument Contents)> all,
                           string home) {
        var list = new StringBuilder();
        if(home is not null) {
            list.Append($"<li><a class=\"document\" href=\"{home}\">Start page</a></li>\n");
        }
        foreach((string other, MarkdownDocument otherContents) in all) {
            string current = other == name ? " aria-current=\"page\"" : "";
            string title = ToHtml(FindTitle(otherContents).Inline);
            list.Append($"<li><a class=\"document\" href=\"{PageOf(other)}\"{current}>{title}</a>");
            if(other == name) AddHeadings(list, contents);
            list.Append("</li>\n");
        }
        return $"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>{ToHtml(FindTitle(contents).Inline)}</title>
            <style>
            {Style}
            </style>
            </head>
            <body>
            <nav aria-label="Contents">
            <ul>
            {list}</ul>
            </nav>
            <main>
            <img class="logo" src="{ImageFolder}/{Logo}" alt="script2audio">
            {contents.ToHtml(Pipeline)}</main>
            </body>
            </html>

            """;
    }

    static HeadingBlock FindTitle(MarkdownDocument contents) {
        return contents.Descendants<HeadingBlock>().First(heading => heading.Level == 1);
    }


    // ADD HEADINGS
    // Adds links to the headings to "list", as lists inside lists.
    //
    static void AddHeadings(StringBuilder list, MarkdownDocument contents) {
        int level = FirstLevel - 1;
        foreach(HeadingBlock heading in contents.Descendants<HeadingBlock>()) {
            if(heading.Level is < FirstLevel or > LastLevel) continue;
            if(heading.Level <= level) list.Append("</li>\n");
            for(; level < heading.Level; level++) list.Append("<ul>\n");
            for(; level > heading.Level; level--) list.Append("</ul></li>\n");
            list.Append($"<li><a href=\"#{WebUtility.HtmlEncode(heading.GetAttributes().Id)}\">" +
                        $"{ToHtml(heading.Inline)}</a>");
        }
        for(; level >= FirstLevel; level--) list.Append("</li></ul>\n");
    }

    static string ToHtml(ContainerInline text) {
        using var writer = new StringWriter();
        var renderer = new HtmlRenderer(writer);
        Pipeline.Setup(renderer);
        renderer.WriteChildren(text);
        return writer.ToString();
    }
}
