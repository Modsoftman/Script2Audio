// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Reads a script from its file and those of its chapters, and makes one script of them, so that
// nothing after this has to know that there was more than one file.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;


// SCRIPT SOURCE
// A script as one file, with each chapter in place of the link to it.
//
public sealed class ScriptSource {
    // Where each line of File came from. Path is null for the script's own file.
    readonly List<(string Path, int Line)> origins = new();
    readonly List<Problem> problems = new();

    // The full path of the script, and its folder, which the paths of its sounds are relative to.
    public string ScriptPath { get; }
    public string Folder => Path.GetDirectoryName(ScriptPath);

    // The whole script, as the bytes of one file. It is the script's own file, unchanged, if that
    // has no links.
    public byte[] File { get; private set; }

    // What is wrong with the links and the files that they lead to. The numbers of the lines are
    // those in File.
    internal IReadOnlyList<Problem> Problems => problems;


    // CONSTRUCTOR
    // "file" is the bytes of the script's own file.
    //
    ScriptSource(string scriptPath, byte[] file) {
        ScriptPath = Path.GetFullPath(scriptPath);
        File = file;
    }


    // LOAD
    // Reads the script and its chapters. Throws if the script itself can't be read. What is wrong
    // with a chapter is for ScriptParser to report.
    //
    public static ScriptSource Load(string path) {
        var source = new ScriptSource(path, System.IO.File.ReadAllBytes(path));
        source.Join();
        return source;
    }


    // LOCATE
    // Returns which file a line of File came from, and its number there. The path is relative to
    // the script's folder, or null if it is the script's own file.
    //
    public (string Path, int Line) Locate(int line) {
        return line >= 1 && line <= origins.Count ? origins[line - 1] : (null, line);
    }


    // DESCRIBE LINE
    // Returns what a message calls a line of File, such as "line 12".
    //
    public string DescribeLine(int line) {
        (string path, int number) = Locate(line);
        return path is null ? $"line {number}" : $"line {number} of {path}";
    }


    // JOIN
    // Puts the chapters in place of the links to them. A link that can't be followed becomes a
    // heading, so that the chapters after it have the right numbers, and what refers to it isn't
    // reported as well.
    //
    void Join() {
        List<string> script = ScriptParser.DecodeLines(File, new List<Problem>());
        // The parser reports what isn't UTF-8.
        if(script is null) return;
        Dictionary<int, string> links =
            ChapterLinks.FindLinks(script).ToDictionary(link => link.Index, link => link.Path);
        if(links.Count == 0) return;

        var joined = new List<string>();
        void Add(string text, string path, int line) {
            joined.Add(text);
            origins.Add((path, line));
        }
        void Report(Severity severity, string message) {
            problems.Add(new Problem(severity, joined.Count, message));
        }

        // Adds the lines of a file, apart from those that "replace" adds instead. A comment that
        // isn't closed is left out, or it would go on into the next file.
        void AddFile(IReadOnlyList<string> lines, string path, Func<int, bool, bool> replace) {
            List<CommentSpan> spans = ScriptComments.Find(lines, 1, isEntry: false);
            bool[] isComment = ScriptComments.Mark(lines, spans);
            Dictionary<int, CommentSpan> unclosed =
                spans.Where(span => !span.IsClosed).ToDictionary(span => span.First);
            for(int i = 0; i < lines.Count; i++) {
                if(unclosed.TryGetValue(i, out CommentSpan span)) {
                    for(; i <= span.Last; i++) {
                        Add("", path, i + 1);
                        if(i == span.First) Report(Severity.Error, ScriptComments.Unclosed);
                    }
                    i--;
                } else if(!replace(i, isComment[i])) {
                    Add(lines[i], path, i + 1);
                }
            }
        }

        var used = new HashSet<string>();
        bool isAfterLink = false;
        AddFile(script, null, (i, isComment) => {
            if(isComment || script[i] == "") return false;
            if(!links.TryGetValue(i, out string link)) {
                if(ScriptParser.SplitDivision(script[i]) is (DivisionLevel.Chapter, _)) {
                    isAfterLink = false;
                } else if(isAfterLink) {
                    isAfterLink = false;
                    Add(script[i], null, i + 1);
                    Report(Severity.Error,
                        "This comes after a link to a chapter's file, so it would be part of " +
                        "that chapter. Put it in the chapter's file, or start another chapter " +
                        "before it.");
                    return true;
                }
                return false;
            }
            isAfterLink = true;
            ChapterText chapter =
                ChapterLinks.Open(ScriptPath, link, System.IO.File.ReadAllBytes, used);
            string path = chapter.FullPath is null
                ? link : ChapterLinks.Relate(Folder, chapter.FullPath);
            if(chapter.Mistake is not null) {
                bool isInChapter = chapter.MistakeLine > 0;
                Add($"## {Path.GetFileNameWithoutExtension(path)}", isInChapter ? path : null,
                    isInChapter ? chapter.MistakeLine : i + 1);
                Report(Severity.Error, chapter.Mistake);
                return true;
            }

            bool isStart = false;
            AddFile(chapter.Lines, path, (j, isChapterComment) => {
                if(j == 0) return false;
                if(j == 1) {
                    // The link back is left out, as a blank line.
                    Add(chapter.HasBackLink ? "" : chapter.Lines[1], path, 2);
                    if(chapter.BackMistake is not null) {
                        Report(chapter.IsStale ? Severity.Warning : Severity.Error,
                               chapter.BackMistake);
                    }
                    isStart = chapter.HasBackLink || chapter.Lines[1] == "";
                    return true;
                }
                if(isChapterComment) return false;
                // Without a title, it is only one where nothing is above it.
                bool isOther = ScriptParser.SplitDivision(chapter.Lines[j]) is
                                   (DivisionLevel.Chapter, string other) &&
                               (isStart || other != "");
                isStart = chapter.Lines[j] == "";
                if(!isOther) return false;
                Add(chapter.Lines[j], path, j + 1);
                Report(Severity.Error,
                    "A chapter's file has only one chapter, so it can't have another '##'. Use " +
                    "'###' for a section, or put the other chapter in the script or in a file " +
                    "of its own.");
                return true;
            });
            if(chapter.Lines.Count == 1) Report(Severity.Error, chapter.BackMistake);
            Add("", path, chapter.Lines.Count);
            return true;
        });
        File = Encoding.UTF8.GetBytes(string.Join('\n', joined));
    }
}
