// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// What can be seen and typed of a sound while the lines of its recipe are hidden: the comment above
// it, and its name. Whatever is typed or pasted there, the recipe and everything after the name
// stay exactly as they are.

using System;
using System.Collections.Generic;
using System.Linq;


// FOLDED SOUND
// The comment is null if there is none. Otherwise it is all of the entry's text before the line
// with the name. "NameStart" is where the name starts in that text. The name goes on to the colon.
//
public record FoldedSound(string Comment, string Name, int NameStart) {
    public int NameEnd => NameStart + Name.Length;


    // READ
    // Returns null if the sound has no recipe, or one of only one line, as nothing is hidden then.
    //
    public static FoldedSound Read(SoundEntry sound) {
        if(!sound.IsRecipe || !sound.Content.Trim().Contains('\n')) return null;
        string[] lines = sound.Text.Split('\n');
        bool[] marks = ScriptComments.Mark(lines, ScriptComments.Find(lines, 0, isEntry: true));
        int index = 0, start = 0;
        while(marks[index] || lines[index].Trim() == "") start += lines[index++].Length + 1;
        string line = lines[index];
        int colon = line.IndexOf(':'), indent = line.Length - line.TrimStart().Length;
        if(colon < 0) return null;
        string comment = marks.Take(index).Any(mark => mark) ? sound.Text[..(start - 1)] : null;
        return new FoldedSound(comment, line[indent..colon], start + indent);
    }


    // SHOWS
    // Returns whether that part of the entry's text can be seen: it is in the comment, or in the
    // name, with or without the colon.
    //
    public bool Shows(int start, int length) {
        int end = start + length;
        return Comment is not null && end <= Comment.Length ||
               start >= NameStart && end <= NameEnd + 1;
    }


    // FIT COMMENT
    // Returns what was typed or pasted in place of the comment as one that takes in nothing else,
    // and where the cursor goes for "position": each line that isn't a comment gets a //, and a /*
    // that isn't closed its */. It is empty if there is nothing to keep, or only the first / of
    // what is still to be typed.
    //
    public static (string Text, int Position) FitComment(string text, int position) {
        (text, position) = JoinLineEndings(text, position);
        if(text.Trim() is "" or "/") return ("", 0);
        string[] lines = text.Split('\n');
        List<CommentSpan> spans = ScriptComments.Find(lines, 0, isEntry: true);
        bool[] marks = ScriptComments.Mark(lines, spans);
        if(spans.Count > 0 && !spans[^1].IsClosed) lines[^1] += " " + ScriptComments.BlockEnd;

        // Blank lines would divide the entry. Those at the ends are left out.
        bool IsNeeded(int i) => marks[i] || lines[i].Trim() != "";
        int first = 0, last = lines.Length - 1;
        while(!IsNeeded(first)) first++;
        while(!IsNeeded(last)) last--;
        var fitted = new List<string>();
        int start = lines.Take(first).Sum(line => line.Length + 1), length = 0, moved = 0;
        for(int i = first; i <= last; i++) {
            string added = marks[i] ? "" : ScriptComments.LineStart + " ";
            string line = marks[i] ? lines[i] : (added + lines[i]).TrimEnd();
            int column = position - start;
            if(column >= 0) moved = length + Math.Min(column + added.Length, line.Length);
            fitted.Add(line);
            start += lines[i].Length + 1;
            length += line.Length + 1;
        }
        return (string.Join('\n', fitted), moved);
    }


    // FIT NAME
    // Does the same for the name, which is one line without a colon, as that would end it.
    //
    public static (string Text, int Position) FitName(string text, int position) {
        (text, position) = JoinLineEndings(text, position);
        static string Fit(string part) => part.Replace(":", "").Replace('\n', ' ').TrimStart();
        string name = Fit(text);
        return (name, Math.Min(Fit(text[..position]).Length, name.Length));
    }


    // REPLACE COMMENT
    // Returns the whole text of the sound, which this is from, with another comment that FitComment
    // returned, or without one if that is empty.
    //
    public string ReplaceComment(SoundEntry sound, string comment) {
        string rest = Comment is null ? sound.Text : sound.Text[(Comment.Length + 1)..];
        return Check(sound, comment == "" ? rest : comment + "\n" + rest);
    }


    // REPLACE NAME
    // Does the same for a name that FitName returned. Returns null if the sound can't have it,
    // because it would start a comment, and that would take in the recipe.
    //
    public string ReplaceName(SoundEntry sound, string name) {
        return Check(sound, sound.Text[..NameStart] + name + sound.Text[NameEnd..]);
    }

    // Returns the text, or null if it isn't the same from the colon on, however it is read.
    string Check(SoundEntry sound, string text) {
        var changed = new SoundEntry { Text = text };
        return changed.Folded is FoldedSound now && text[now.NameEnd..] == sound.Text[NameEnd..]
            ? text : null;
    }

    static (string Text, int Position) JoinLineEndings(string text, int position) {
        return (text.ReplaceLineEndings("\n"), text[..position].ReplaceLineEndings("\n").Length);
    }
}
