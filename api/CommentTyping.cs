// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// What the keys do in and around the comments of an entry as it is typed. A comment that is started
// or changed must never take in, or give away, a line that the entry needs, and above all not the
// name of a character or a sound that the script uses. ScriptComments says what a comment is.

using System.Linq;


// COMMENT TYPING
// Each method that returns a text and a position returns the whole text that the entry then has,
// and where the cursor goes, or null if the key does what it always does. "position" is where the
// cursor is in the entry's text.
//
public static class CommentTyping {
    // TYPE
    // Is for "typed", which is one character. The * after a / that starts a line makes a whole
    // /* */ on a line of its own, as everything below would be part of one that isn't closed. A
    // second / in front of a name that has to stay does the same with a //. The / of a */ that is
    // typed just before that one takes its place. Nothing can come after a */ on its line, so what
    // is typed there goes in the comment if there is something under it, or else under it.
    //
    public static (string Text, int Position)? Type(ScriptDocument document, TextEntry entry,
                                                    int position, string typed) {
        string[] lines = entry.Text.Split('\n');
        (int index, int column) = FindLine(lines, position);
        string line = lines[index], before = line[..column], after = line[column..];
        if(FindSpan(lines, index) is not CommentSpan span) {
            string start = before.Trim() + typed;
            bool isLine = ScriptComments.IsLineComment(before + typed + after);
            if(start == ScriptComments.BlockStart && !isLine) {
                string comment = before + typed + " " + ScriptComments.BlockEnd;
                lines[index] = comment + (after.Trim() == "" ? "" : "\n" + after.TrimStart());
                return (string.Join('\n', lines), position + 1);
            }
            return typed == "/" && isLine ? StartLine(document, entry, lines, index, column) : null;
        }
        if(!span.IsBlock || !span.IsClosed || index != span.Last) return null;

        int end = line.LastIndexOf(ScriptComments.BlockEnd);
        if(typed == "/" && after.Trim() == ScriptComments.BlockEnd && before.EndsWith('*') &&
           column > StartOfText(lines, span, index)) {
            lines[index] = before + typed;
            return (string.Join('\n', lines), position + 1);
        }
        if(column < end + ScriptComments.BlockEnd.Length || typed.Trim() == "") return null;
        int lineStart = position - column;
        if(HasLineUnder(lines, index) || entry is OptionsEntry) {
            lines[index] = line[..end] + typed + " " + ScriptComments.BlockEnd;
            return (string.Join('\n', lines), lineStart + end + typed.Length);
        }
        lines[index] = line.TrimEnd() + "\n" + typed;
        return (string.Join('\n', lines), lineStart + lines[index].Length);
    }


    // START LINE
    // Returns the text once a / that makes a // is typed in front of a name that has to stay, with
    // the name on the next line, or null if there is none.
    //
    static (string Text, int Position)? StartLine(ScriptDocument document, TextEntry entry,
                                                  string[] lines, int index, int column) {
        if(!NeedsNameLine(document, entry) || index != FindNameLine(lines)) return null;
        string typed = lines[index].Insert(column, "/");
        int marker = AfterMarker(typed), start = lines.Take(index).Sum(line => line.Length + 1);
        string rest = typed[marker..].TrimStart();
        if(rest == "") return null;
        lines[index] = typed[..marker] + "\n" + rest;
        return (string.Join('\n', lines), start + marker);
    }


    // ENTER
    // Goes on with the comment: a // on the next line too, with what was after the cursor, or just
    // a new line in a /* */. After a */ that has something under it, only the cursor moves there,
    // as a blank line would divide the entry.
    //
    public static (string Text, int Position)? Enter(TextEntry entry, int position) {
        string[] lines = entry.Text.Split('\n');
        (int index, int column) = FindLine(lines, position);
        if(FindSpan(lines, index) is not CommentSpan span ||
           column < StartOfText(lines, span, index)) {
            return null;
        }
        string line = lines[index];
        if(!span.IsBlock) {
            int marker = AfterMarker(line);
            bool hasBlank = marker == line.Length || char.IsWhiteSpace(line[marker]);
            string start = line[..marker] + (hasBlank ? " " : "");
            string before = line[..column].TrimEnd();
            lines[index] = before + "\n" + start + line[column..].Trim();
            return (string.Join('\n', lines),
                    position - column + before.Length + 1 + start.Length);
        }

        int lineStart = position - column;
        if(span.IsClosed && index == span.Last) {
            int end = line.LastIndexOf(ScriptComments.BlockEnd);
            if(column >= end + ScriptComments.BlockEnd.Length) {
                return HasLineUnder(lines, index)
                    ? (entry.Text, lineStart + line.Length + 1) : null;
            }
            // Never between the two signs of the mark.
            if(column > end) column = end;
        }
        lines[index] = line[..column] + "\n" + line[column..];
        return (string.Join('\n', lines), lineStart + column + 1);
    }


    // BACKSPACE
    // Does the opposite of Enter where the text of a // starts, under another comment: takes the //
    // away, so that the line is for what the comment above it is about. If the entry says something
    // under the line already, or can't have more, an empty comment goes with its whole line, as a
    // blank one would divide the entry. An empty /* */ always goes whole. After a */, the cursor
    // goes into the comment, which would otherwise take in everything below.
    //
    public static (string Text, int Position)? Backspace(TextEntry entry, int position) {
        string[] lines = entry.Text.Split('\n');
        (int index, int column) = FindLine(lines, position);
        if(FindSpan(lines, index) is not CommentSpan span ||
           column < StartOfText(lines, span, index)) {
            return null;
        }
        string line = lines[index];
        (string, int) WithoutLine() => (string.Join('\n', lines.Where((_, i) => i != index)),
                                        index == 0 ? 0 : position - column - 1);
        if(span.IsBlock) {
            if(!span.IsClosed || index != span.Last) return null;
            int start = StartOfText(lines, span, index);
            int end = line.LastIndexOf(ScriptComments.BlockEnd);
            if(column == end + ScriptComments.BlockEnd.Length) {
                if(end > start && line[end - 1] == ' ') end--;
                return (entry.Text, position - column + end);
            }
            return span.First == span.Last && column <= end && line[start..end].Trim() == ""
                ? WithoutLine() : null;
        }

        string rest = line[AfterMarker(line)..].TrimStart();
        if(column != line.Length - rest.Length) return null;
        bool isUnderOne = index > 0 && FindSpan(lines, index - 1) is not null;
        if(rest == "" && (HasLineUnder(lines, index) || isUnderOne && entry is OptionsEntry)) {
            return WithoutLine();
        }
        // Without a name, the rest of a dialog is only what was under the line with it.
        bool saysNothing = entry.IsComment ||
                           entry is ScriptEntry { IsDialog: true, Speaker: null };
        if(!isUnderOne || entry is OptionsEntry || rest != "" && !saysNothing) return null;
        lines[index] = rest;
        return (string.Join('\n', lines), position - column);
    }


    // BREAKS NAME
    // Returns whether deleting the character at "position", in or beside a comment, would change
    // which line has a name that has to stay: the comment would take that in, or what was in the
    // comment would be taken for it.
    //
    public static bool BreaksName(ScriptDocument document, TextEntry entry, int position) {
        if(position < 0 || position >= entry.Text.Length || !NeedsNameLine(document, entry)) {
            return false;
        }
        string[] lines = entry.Text.Split('\n');
        int index = FindLine(lines, position).Index;
        bool isNewLine = entry.Text[position] == '\n';
        if(FindSpan(lines, index) is null &&
           !(isNewLine && FindSpan(lines, index + 1) is not null)) {
            return false;
        }
        string[] now = entry.Text.Remove(position, 1).Split('\n');
        int name = FindNameLine(now);
        return name < 0 || now[name] != lines[FindNameLine(lines)];
    }


    // IS UNDER COMMENT
    // Returns whether "position" is on the last line of an entry that is only comments so far, with
    // nothing on the line but what is typed there now. That stays in the entry, so that the
    // comment is attached to it.
    //
    internal static bool IsUnderComment(TextEntry entry, int position) {
        string[] lines = entry.Text.Split('\n');
        int index = FindLine(lines, position).Index;
        return index > 0 && index == lines.Length - 1 &&
               FindSpan(lines, index - 1) is { IsClosed: true } above && above.Last == index - 1 &&
               ScriptComments.IsComment(string.Join('\n', lines[..index]));
    }


    // NEEDS NAME LINE
    // Returns whether the line with the entry's name can't become a comment by itself: the script
    // would lose a character or a sound that it uses, or a recipe of several lines its start.
    //
    static bool NeedsNameLine(ScriptDocument document, TextEntry entry) {
        return entry is VoiceEntry or SoundEntry && !entry.IsComment &&
               (document.IsUsed(entry) || entry is SoundEntry { Folded: not null });
    }

    // The index of the first line that isn't blank or a comment, or -1.
    static int FindNameLine(string[] lines) {
        bool[] marks = ScriptComments.Mark(lines, ScriptComments.Find(lines, 0, isEntry: true));
        int index = 0;
        while(index < lines.Length && (marks[index] || lines[index].Trim() == "")) index++;
        return index < lines.Length ? index : -1;
    }

    // The index of the line that a position in the text is on, and how far along it that is.
    static (int Index, int Column) FindLine(string[] lines, int position) {
        int index = 0;
        while(position > lines[index].Length && index + 1 < lines.Length) {
            position -= lines[index++].Length + 1;
        }
        return (index, int.Min(position, lines[index].Length));
    }

    // The comment that the line is part of, or null.
    static CommentSpan? FindSpan(string[] lines, int index) {
        foreach(CommentSpan span in ScriptComments.Find(lines, 0, isEntry: true)) {
            if(index >= span.First && index <= span.Last) return span;
        }
        return null;
    }

    // How far along a line the // or /* that it starts with ends.
    static int AfterMarker(string line) => line.Length - line.TrimStart().Length + 2;

    // How far along a line of the comment its text can start.
    static int StartOfText(string[] lines, CommentSpan span, int index) {
        return index == span.First ? AfterMarker(lines[index]) : 0;
    }

    static bool HasLineUnder(string[] lines, int index) {
        return index + 1 < lines.Length && lines[index + 1].Trim() != "";
    }
}
