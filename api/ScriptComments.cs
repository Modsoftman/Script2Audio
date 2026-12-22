// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Finds the comments in a script: notes, and blocks that are turned off, which are never spoken,
// sent to TaskAGI or heard. Everything that needs to know what is a comment asks this, as the
// strict reader, the forgiving one, the checker, the search and the GUI all do, so that they
// always agree.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;


// COMMENT SPAN
// The lines of one comment, from index "First" to "Last". A // comment is always one line, and a
// /* */ one, which IsBlock says it is, can be many. IsClosed is false for a /* without its */.
//
public readonly record struct CommentSpan(int First, int Last, bool IsBlock, bool IsClosed);


// COMMENT LINE
// A line of a comment that is part of an entry, as TextEntry keeps it apart from what the entry
// says: "Text" is the line as it is written, and "Before" is the index of the line of the rest
// that it comes before, or the number of those if it comes after them all.
//
public readonly record struct CommentLine(int Before, string Text);


// COMMENT PROBLEM
// A mistake in the comments of some lines: "Line" is the index of the line that it is about.
//
public readonly record struct CommentProblem(int Line, string Message);


// SCRIPT COMMENTS
// What is a comment, and what is wrong with one.
//
public static class ScriptComments {
    // What starts a comment of one line, and what starts and ends one of many. Each is only that at
    // the start of a line, or the end for the last, so that a web address isn't a comment.
    public const string LineStart = "//", BlockStart = "/*", BlockEnd = "*/";

    // What is wrong with a /* that has no */.
    public const string Unclosed =
        "The comment that starts here isn't closed. End it with */ at the end of a line.";

    // What is wrong with a /* */ that touches something else.
    public const string NotAlone =
        "A comment in /* */ has to stand alone, with a blank line before and after it.";

    // What is wrong with /* or */ among the words of a dialog.
    public const string InDialog =
        "/* and */ would be read out loud here. A comment in /* */ starts a line with /* and " +
        "ends one with */, and stands alone, with a blank line before and after it.";

    // What is wrong with a dialog whose first line is a comment, if that is a character's.
    public const string NameCommented =
        "This has no character. Is the line with its name commented out?";


    // IS LINE COMMENT
    // Returns whether "line" is a comment of one line, which starts with // after any blanks.
    //
    public static bool IsLineComment(string line) => line.TrimStart().StartsWith(LineStart);


    // STARTS BLOCK
    // Returns whether "line" starts a comment of many lines, which it does with /* after any
    // blanks, unless it is a comment of one line already.
    //
    static bool StartsBlock(string line) {
        return line.TrimStart().StartsWith(BlockStart) && !IsLineComment(line);
    }


    // ENDS BLOCK
    // Returns whether "line" ends a comment of many lines. "isFirst" is whether it is the line that
    // starts it too, whose /* can't be the start of its */ as well, as in "/*/".
    //
    static bool EndsBlock(string line, bool isFirst) {
        string text = line.Trim();
        return text.EndsWith(BlockEnd) && (!isFirst || text.Length >= 4);
    }


    // FIND
    // Returns the comments in "lines", from index "start" on, in order. A /* that is never closed
    // goes on to the end of "lines" if "isEntry" is true, as it does in an entry that is being
    // typed, so that it changes no other. Otherwise, as in a file, it only goes on to the next
    // blank line, so that everything after it is still read.
    //
    public static List<CommentSpan> Find(IReadOnlyList<string> lines, int start, bool isEntry) {
        var spans = new List<CommentSpan>();
        for(int i = start; i < lines.Count; i++) {
            if(IsLineComment(lines[i])) {
                spans.Add(new CommentSpan(i, i, false, true));
                continue;
            }
            if(!StartsBlock(lines[i])) continue;
            int last = i;
            while(!EndsBlock(lines[last], last == i) && last + 1 < lines.Count) last++;
            if(EndsBlock(lines[last], last == i)) {
                spans.Add(new CommentSpan(i, last, true, true));
            } else {
                if(!isEntry) {
                    last = i;
                    while(last + 1 < lines.Count && lines[last + 1].Trim() != "") last++;
                }
                spans.Add(new CommentSpan(i, last, true, false));
            }
            i = last;
        }
        return spans;
    }


    // MARK
    // Returns whether each of "lines" is part of one of "spans", which are comments in them.
    //
    public static bool[] Mark(IReadOnlyList<string> lines, IEnumerable<CommentSpan> spans) {
        var marks = new bool[lines.Count];
        foreach(CommentSpan span in spans) {
            for(int i = span.First; i <= span.Last; i++) marks[i] = true;
        }
        return marks;
    }


    // FIND PROBLEMS
    // Returns what is wrong with "spans", which Find found in "lines": a /* that isn't closed, or
    // one that doesn't stand alone, as a blank line or the start or end of "lines" on each side of
    // it. Index 0 isn't blank, as the title is always there.
    //
    public static List<CommentProblem> FindProblems(IReadOnlyList<string> lines,
                                                    IEnumerable<CommentSpan> spans) {
        var problems = new List<CommentProblem>();
        foreach(CommentSpan span in spans.Where(span => span.IsBlock)) {
            if(!span.IsClosed) {
                problems.Add(new CommentProblem(span.First, Unclosed));
            } else if(span.First > 0 && lines[span.First - 1].Trim() != "" ||
                      span.Last + 1 < lines.Count && lines[span.Last + 1].Trim() != "") {
                problems.Add(new CommentProblem(span.First, NotAlone));
            }
        }
        return problems;
    }


    // IS IN DIALOG
    // Returns whether "line", one that isn't a comment, of a dialog, has /* or */ in it, which
    // would be read out loud.
    //
    public static bool IsInDialog(string line) {
        return line.Contains(BlockStart) || line.Contains(BlockEnd);
    }


    // SEPARATE
    // Divides "text", the whole of an entry, into the lines that aren't comments, joined, and the
    // comments, each with where it goes among the others. Weave puts them back together.
    //
    public static (string Content, List<CommentLine> Comments) Separate(string text) {
        string[] lines = text.Split('\n');
        List<CommentSpan> spans = Find(lines, 0, isEntry: true);
        var comments = new List<CommentLine>();
        if(spans.Count == 0) return (text, comments);

        bool[] marks = Mark(lines, spans);
        var content = new List<string>();
        for(int i = 0; i < lines.Length; i++) {
            if(marks[i]) {
                comments.Add(new CommentLine(content.Count, lines[i]));
            } else {
                content.Add(lines[i]);
            }
        }
        return (string.Join('\n', content), comments);
    }


    // WEAVE
    // Returns "content", the lines of an entry that aren't comments, with "comments" among them,
    // as Separate found them. If the content has fewer lines than it did, those that came after
    // its last line still do. Empty content gives only the comments.
    //
    public static string Weave(string content, IReadOnlyList<CommentLine> comments) {
        if(comments.Count == 0) return content;
        string[] lines = content == "" ? [] : content.Split('\n');
        var result = new List<string>();
        int next = 0;
        for(int i = 0; i <= lines.Length; i++) {
            while(next < comments.Count && (comments[next].Before <= i || i == lines.Length)) {
                result.Add(comments[next++].Text);
            }
            if(i < lines.Length) result.Add(lines[i]);
        }
        return string.Join('\n', result);
    }


    // ENDS WITH COMMENT
    // Returns whether the last line of "text", the whole of an entry, is part of a comment.
    //
    public static bool EndsWithComment(string text) {
        if(!HasAny(text)) return false;
        string[] lines = text.Split('\n');
        return Mark(lines, Find(lines, 0, isEntry: true))[^1];
    }


    // HAS ANY
    // Returns whether "text", the whole of an entry, has a comment in it.
    //
    public static bool HasAny(string text) {
        return text.Contains(LineStart) || text.Contains(BlockStart)
            ? Find(text.Split('\n'), 0, isEntry: true).Count > 0 : false;
    }


    // MASK
    // Returns "text", the whole of an entry, with blanks in place of its comments, but the same new
    // lines, so that everything else is where it was. Something that looks for places in the text
    // of an entry looks in this, so that it never finds anything in a comment.
    //
    public static string Mask(string text) {
        if(!HasAny(text)) return text;
        string[] lines = text.Split('\n');
        bool[] marks = Mark(lines, Find(lines, 0, isEntry: true));
        for(int i = 0; i < lines.Length; i++) {
            if(marks[i]) lines[i] = new string(' ', lines[i].Length);
        }
        return string.Join('\n', lines);
    }


    // FIND RANGES
    // Returns where each line of a comment in "text", the whole of an entry, starts, and how long
    // it is, in order.
    //
    public static List<(int Start, int Length)> FindRanges(string text) {
        var ranges = new List<(int, int)>();
        if(!HasAny(text)) return ranges;
        string[] lines = text.Split('\n');
        bool[] marks = Mark(lines, Find(lines, 0, isEntry: true));
        int start = 0;
        for(int i = 0; i < lines.Length; i++) {
            if(marks[i]) ranges.Add((start, lines[i].Length));
            start += lines[i].Length + 1;
        }
        return ranges;
    }


    // IS IN COMMENT
    // Returns whether "position" in "text", the whole of an entry, is in a comment, after the
    // blanks that its line starts with, so that what is typed there is part of it.
    //
    public static bool IsInComment(string text, int position) {
        foreach((int start, int length) in FindRanges(text)) {
            int indent = text.AsSpan(start, length).IndexOfAnyExcept(" \t");
            if(position > start + Math.Max(0, indent) && position <= start + length) return true;
        }
        return false;
    }


    // IS COMMENT
    // Returns whether "text", the whole of an entry, is only a comment: it has one, and nothing
    // else but blank lines.
    //
    public static bool IsComment(string text) {
        if(!HasAny(text)) return false;
        (string content, _) = Separate(text);
        return content.Trim() == "";
    }


    // COMMENT OUT
    // Returns "text", the whole of an entry, with // in front of every line that isn't blank,
    // including those that are comments already, so that UncommentText gives it back as it was.
    //
    public static string CommentOut(string text) {
        return string.Join('\n', text.Split('\n').Select(
            line => line.Trim() == "" ? line : LineStart + " " + line));
    }


    // UNCOMMENT
    // Returns "text", the whole of an entry, with one level of comments taken off: the // in front
    // of each line that has one, with the blank after it that CommentOut adds, and the marks of a
    // /* */, with what was inside left as it was. Lines that aren't comments stay as they are.
    // Returns the text unchanged if it has no comments.
    //
    public static string Uncomment(string text) {
        string[] lines = text.Split('\n');
        List<CommentSpan> spans = Find(lines, 0, isEntry: true);
        foreach(CommentSpan span in spans) {
            if(!span.IsBlock) {
                string line = lines[span.First];
                int at = line.IndexOf(LineStart);
                string after = line[(at + LineStart.Length)..];
                if(after.StartsWith(' ')) after = after[1..];
                lines[span.First] = line[..at] + after;
                continue;
            }
            string first = lines[span.First];
            int open = first.IndexOf(BlockStart);
            lines[span.First] = first[..open] + first[(open + BlockStart.Length)..];
            if(span.IsClosed) {
                string last = lines[span.Last];
                int close = last.LastIndexOf(BlockEnd);
                lines[span.Last] = last[..close] + last[(close + BlockEnd.Length)..];
            }
        }
        // The lines of the marks are left out once they are empty.
        var result = new List<string>();
        var marks = new HashSet<int>(spans.Where(s => s.IsBlock)
                                          .SelectMany(s => new[] { s.First, s.Last }));
        for(int i = 0; i < lines.Length; i++) {
            if(marks.Contains(i) && lines[i].Trim() == "") continue;
            result.Add(marks.Contains(i) ? lines[i].Trim() : lines[i]);
        }
        return string.Join('\n', result);
    }
}
