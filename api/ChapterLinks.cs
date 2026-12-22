// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// A chapter can be in a file of its own, which the script links to, and which says which script it
// belongs to. This is how both links are written, and what is wrong with a chapter's file. The
// strict reader and the forgiving one, the checker and the GUI all ask it, so that they agree.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;


// CHAPTER TEXT
// The file that a link leads to. "FullPath" is where it is, or null if the link can't be a path.
// "Bytes" is what is in it, or null if it can't be read, and "Lines" the same as text. "Mistake" is
// why the link can't be followed, or null if it can, and "MistakeLine" the line of the chapter's
// file that this is about, or 0 if it is about the link itself.
//
public sealed record ChapterText(string FullPath, byte[] Bytes, IReadOnlyList<string> Lines,
                                 string Mistake, int MistakeLine = 0) {
    // What is wrong with the chapter's own link, on its line 2, if the chapter can be used all the
    // same, or null. It is only a warning if IsStale is true, as when the script was renamed.
    public string BackMistake { get; init; }
    public bool IsStale { get; init; }

    // The title of the chapter, if it has no mistake.
    public string Title => ScriptParser.SplitDivision(Lines[0])?.Title;

    // The link to another script that exists, if that is the mistake, or null.
    public string Owner { get; init; }

    // Whether line 2 is a link to a script, right or wrong, and not part of the chapter.
    public bool HasBackLink { get; init; }
}


// CHAPTER LINKS
// Links between a script and the files of its chapters.
//
public static class ChapterLinks {
    // What the name of a chapter's file must end in, in upper or lower case.
    public const string FileExtension = ".s2b";

    static readonly Regex Link =
        new Regex(@"^\[([^\[\]]*\.s2b)\]$", RegexOptions.IgnoreCase);
    static readonly Regex LinkAndMore =
        new Regex(@"^\[[^\[\]]*\.s2b\]?.*$", RegexOptions.IgnoreCase);
    static readonly Regex BackLink =
        new Regex(@"^\[([^\[\]]*\.s2a)\]$", RegexOptions.IgnoreCase);
    // A title that comes after its number, with something to divide them.
    static readonly Regex NumberAndTitle =
        new Regex(@"^[^#]*#+\s*[:.,)\-–—]\s*(.*\w.*)$");
    // One with nothing else, or only a word such as Chapter in front of it.
    static readonly Regex OnlyNumber = new Regex(@"^\s*\w*\s*#+\W*$");
    static readonly Regex InBrackets = new Regex(@"\[[^\[\]]*\]");
    static readonly Regex Word = new Regex(@"[\w\p{M}]+");
    static readonly Regex AnyLink =
        new Regex(@"\[[^\[\]]*\.s2[ab]\]", RegexOptions.IgnoreCase);


    // SPLIT
    // Returns the path in "title", what comes after the ## of a chapter's heading, if that is a
    // link to a file, as in [storm.s2b], or null if it is only a title.
    //
    public static string Split(string title) {
        Match match = Link.Match(title.Trim());
        return match.Success ? match.Groups[1].Value.Trim() : null;
    }


    // IS MISWRITTEN
    // Returns whether "title" was meant as a link, but has something after it or isn't closed.
    //
    public static bool IsMiswritten(string title) {
        return Split(title) is null && LinkAndMore.IsMatch(title.Trim());
    }

    // What is wrong with one of those.
    internal const string Miswritten =
        "A link to a chapter's file has nothing else on its line, as in '## [storm.s2b]'. The " +
        "title of the chapter is in its file.";


    // HAS LINK
    // Returns whether there is a link of either kind anywhere in "text".
    //
    internal static bool HasLink(string text) => AnyLink.IsMatch(text);

    // What is wrong with one in the heading of a section, or on a line of its own.
    internal const string InSection =
        "a section can't be in a file of its own, so it can't have a link. Only a chapter can.";
    internal const string Misplaced =
        "A link to a script can only be on line 2 of a chapter's file, under its title. A " +
        "section can't have one.";


    // SPLIT BACK
    // Returns the path in "line", line 2 of a chapter's file, if it is a link to a script, or null.
    //
    public static string SplitBack(string line) {
        Match match = BackLink.Match(line.Trim());
        return match.Success ? match.Groups[1].Value.Trim() : null;
    }


    // RESOLVE
    // Returns the full path of "link", which is relative to "folder", or null if it can't be one.
    // Links can be written with either slash, and mean the same on every system.
    //
    public static string Resolve(string folder, string link) {
        string path = link.Replace('\\', '/');
        if(path.StartsWith('/') || path.Contains(':')) return null;
        try {
            return Path.GetFullPath(Path.Combine(folder, path));
        } catch(Exception ex) when(ex is ArgumentException or NotSupportedException or
                                   IOException) {
            return null;
        }
    }


    // RELATE
    // Returns the link from a file in "folder" to the one at "path".
    //
    public static string Relate(string folder, string path) {
        return Path.GetRelativePath(folder, path).Replace('\\', '/');
    }


    // IS SAME FILE
    // Returns whether "a" and "b", which are full paths, are the same.
    //
    public static bool IsSameFile(string a, string b) {
        return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }


    // SUGGEST NAME
    // Returns a name, without its extension, for the file of a chapter called "title", which can
    // have number signs in it. "words" is what is said in it, a dialog at a time. The number is
    // left out, as it changes when chapters are moved: only what comes after it is used, as in
    // The_Storm for "Chapter #: The Storm". With nothing but a number, as in "Chapter #", it is the
    // first words that are said. "isTaken" returns whether a name can't be used.
    //
    public static string SuggestName(string title, IEnumerable<string> words,
                                     Func<string, bool> isTaken) {
        Match match = NumberAndTitle.Match(title);
        string name = match.Success ? match.Groups[1].Value
            : OnlyNumber.IsMatch(title) ? words.Select(FirstWords).FirstOrDefault(s => s != "")
            : title.Replace("#", "");
        name = string.Join(' ', (name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return FindFreeName(
            ExportFolder.Shorten(ExportFolder.CleanName(name == "" ? "Chapter" : name)), isTaken);
    }

    // Returns "start", with a number after it if "isTaken" says that it can't be used.
    public static string FindFreeName(string start, Func<string, bool> isTaken) {
        string name = start;
        for(int i = 2; isTaken(name); i++) name = $"{start}_{i}";
        return name;
    }

    // The first few words of "text", without punctuation or anything in square brackets.
    static string FirstWords(string text) {
        text = InBrackets.Replace(text, " ").Replace("'", "").Replace("’", "");
        return string.Join(' ', Word.Matches(text).Take(6).Select(match => match.Value));
    }


    // IS CHAPTER FILE
    // Returns whether "path" has the name of a chapter's file.
    //
    public static bool IsChapterFile(string path) {
        return Path.GetExtension(path).Equals(FileExtension, StringComparison.OrdinalIgnoreCase);
    }


    // OPEN
    // Follows "link", which is in the script at "scriptPath", and returns what it leads to. "read"
    // returns the bytes of a file, and throws if it can't be read. "used" has the full paths of the
    // chapters before it, and gets this one. Mistakes don't throw.
    //
    public static ChapterText Open(string scriptPath, string link, Func<string, byte[]> read,
                                   HashSet<string> used) {
        string path = Resolve(Path.GetDirectoryName(scriptPath), link);
        byte[] bytes = null;
        ChapterText Fail(string mistake, int line = 0) => new(path, bytes, null, mistake, line);
        if(path is null) {
            return Fail($"'{link}' can't be used. The path of a chapter's file has to be " +
                        "relative to the script, as in chapters/storm.s2b.");
        }
        if(!used.Add(path.ToUpperInvariant())) {
            return Fail($"'{link}' is already in the script. A chapter's file can only be " +
                        "linked to once.");
        }
        try {
            bytes = read(path);
        } catch(Exception ex) when(ex is FileNotFoundException or DirectoryNotFoundException) {
            return Fail($"The chapter's file '{link}' doesn't exist.");
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return Fail($"The chapter's file '{link}' can't be read. {ex.Message}");
        }

        var problems = new List<Problem>();
        List<string> lines = ScriptParser.DecodeLines(bytes, problems);
        if(lines is null) return Fail(problems[0].Message, problems[0].Line);
        if(ScriptParser.SplitDivision(lines[0]) is not (DivisionLevel.Chapter, not "") title ||
           Split(title.Title) is not null) {
            return Fail("A chapter's file starts with its title, on line 1, as in " +
                        "'## The Storm'.", 1);
        }
        for(int i = 1; i < lines.Count; i++) {
            if(ScriptParser.SplitDivision(lines[i]) is (DivisionLevel.Chapter, string other) &&
               Split(other) is not null) {
                return Fail("A chapter's file can't link to another. Only the script can.", i + 1);
            }
        }

        string back = lines.Count > 1 ? SplitBack(lines[1]) : null;
        var chapter = new ChapterText(path, bytes, lines, null) { HasBackLink = back is not null };
        string right = Relate(Path.GetDirectoryName(path), scriptPath);
        if(back is null) {
            return chapter with {
                BackMistake = $"Line 2 has to say which script this chapter is in: [{right}]",
            };
        }
        string owner = Resolve(Path.GetDirectoryName(path), back);
        if(owner is not null && IsSameFile(owner, Path.GetFullPath(scriptPath))) return chapter;
        if(owner is not null && File.Exists(owner)) {
            return Fail($"This chapter is in another script, '{back}'. To have it in both, make " +
                        $"a copy of it. To move it, change this line to [{right}].", 2) with {
                Owner = back,
            };
        }
        return chapter with {
            BackMistake = $"There is no script at '{back}'. This line should be [{right}].",
            IsStale     = owner is not null,
        };
    }


    // HAS OTHER CHAPTERS
    // Returns whether "lines", those of a chapter's file, have another chapter after the first.
    //
    public static bool HasOtherChapters(IReadOnlyList<string> lines) {
        bool[] isComment = ScriptComments.Mark(lines, ScriptComments.Find(lines, 1, false));
        return Enumerable.Range(1, lines.Count - 1).Any(
            i => !isComment[i] &&
                 ScriptParser.SplitDivision(lines[i]) is (DivisionLevel.Chapter, _));
    }


    // MAKE COPY
    // Returns "file", what is in a chapter's file, as it should be in one at "path" that belongs to
    // the script at "scriptPath": the same, apart from the link on line 2.
    //
    public static byte[] MakeCopy(byte[] file, string path, string scriptPath) {
        // Open says what is wrong with it.
        if(ScriptParser.DecodeLines(file, new List<Problem>()) is null) return file;
        List<string> lines = Encoding.UTF8.GetString(file).Split('\n').ToList();
        string end = lines[0].EndsWith('\r') ? "\r" : "";
        string link = $"[{Relate(Path.GetDirectoryName(path), scriptPath)}]{end}";
        if(lines.Count > 1 && SplitBack(lines[1]) is not null) {
            lines[1] = link;
        } else {
            lines.Insert(1, link);
        }
        return Encoding.UTF8.GetBytes(string.Join('\n', lines));
    }


    // FIND SCRIPT
    // Returns the full path of the script that the chapter's file at "path" belongs to. Throws if
    // it can't be read, doesn't say, or the script isn't there or doesn't link to it.
    //
    public static string FindScript(string path) {
        (string script, bool hasLink) = FindOwner(path);
        if(hasLink) return script;
        throw new InvalidDataException(
            $"{Path.GetFileName(path)} says that it is a chapter of " +
            $"'{Path.GetFileName(script)}', but that has no link to it.");
    }


    // FIND OWNER
    // Returns the full path of the script that the chapter's file at "path" belongs to, and whether
    // that has a link to it. Throws if either can't be read, or line 2 doesn't say.
    //
    public static (string ScriptPath, bool HasLink) FindOwner(string path) {
        path = Path.GetFullPath(path);
        string name = Path.GetFileName(path);
        var problems = new List<Problem>();
        List<string> lines = ScriptParser.DecodeLines(File.ReadAllBytes(path), problems);
        if(lines is null) throw new InvalidDataException($"{name}: {problems[0]}");
        if(lines.Count < 2 || SplitBack(lines[1]) is not string back) {
            throw new InvalidDataException(
                $"{name} doesn't say which script it is a chapter of. Its line 2 has to, as in " +
                "[book.s2a].");
        }
        string script = Resolve(Path.GetDirectoryName(path), back);
        if(script is null || !File.Exists(script)) {
            throw new InvalidDataException(
                $"{name} is a chapter of '{back}', which doesn't exist.");
        }
        List<string> book = ScriptParser.DecodeLines(File.ReadAllBytes(script), problems) ??
                            throw new InvalidDataException($"{back}: {problems[0]}");
        return (script, FindLinks(book).Any(link => IsSameFile(
            Resolve(Path.GetDirectoryName(script), link.Path), path)));
    }


    // FIND LINKS
    // Returns the links in "lines", the whole of a script, that aren't in a comment, with the index
    // of the line of each.
    //
    public static List<(int Index, string Path)> FindLinks(IReadOnlyList<string> lines) {
        bool[] isComment = ScriptComments.Mark(lines, ScriptComments.Find(lines, 1, false));
        var links = new List<(int, string)>();
        bool isScript = false, isStart = true;
        for(int i = 1; i < lines.Count; i++) {
            if(isComment[i]) continue;
            if(!isScript) {
                isScript = ScriptParser.IsHeading(lines[i], "Script");
                continue;
            }
            // In the middle of a dialog, it is a mistake that the parser reports.
            if(isStart && ScriptParser.SplitDivision(lines[i]) is
                              (DivisionLevel.Chapter, string title) &&
               Split(title) is string path) {
                links.Add((i, path));
            }
            isStart = lines[i] == "";
        }
        return links;
    }
}
