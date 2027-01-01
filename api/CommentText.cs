// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Selects, validates and wraps individual comments without changing the text around them.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;


// COMMENT TEXT
// One selectable run or block. "Start" and "Length" are in the entire entry including indents,
// with the line break that follows the comment left out.
//
public readonly record struct CommentText(int Start, int Length, bool IsBlock, bool IsClosed) {
    public int End => Start + Length;
    public string Read(TextEntry entry) => entry.Text[Start..End];

    static readonly Regex Words = new(@"\S+");


    // FIND
    // Returns the comments in the whole text of an entry, in order.
    //
    public static List<CommentText> Find(string text) {
        string[] lines = text.Split('\n');
        int[] starts = new int[lines.Length];
        for(int i = 1; i < lines.Length; i++) starts[i] = starts[i - 1] + lines[i - 1].Length + 1;
        List<CommentSpan> spans = ScriptComments.Find(lines, 0, isEntry: true);
        var comments = new List<CommentText>();
        for(int i = 0; i < spans.Count; i++) {
            CommentSpan span = spans[i];
            int last = span.Last;
            while(!span.IsBlock && i + 1 < spans.Count && !spans[i + 1].IsBlock &&
                  spans[i + 1].First == last + 1) {
                last = spans[++i].Last;
            }
            int start = starts[span.First];
            comments.Add(new(start, starts[last] + lines[last].Length - start,
                             span.IsBlock, span.IsClosed));
        }
        return comments;
    }


    // AT
    // Returns the comment that has the position in it or at either end, or null.
    //
    public static CommentText? At(string text, int position) {
        foreach(CommentText comment in Find(text)) {
            if(position >= comment.Start && position <= comment.End) return comment;
        }
        return null;
    }

    // Whether the text is one comment that is closed, and nothing else.
    public static bool IsComplete(string text) {
        return Find(text) is [{ Start: 0, IsClosed: true } one] && one.End == text.Length;
    }


    // REPLACE
    // Validates the whole edit before touching the entry. "folded" is the sound's visible portion
    // while its recipe is hidden. Returns whether the text is safe to accept.
    //
    public bool Replace(TextEntry entry, string text, FoldedSound folded = null) {
        text = text.ReplaceLineEndings("\n");
        if(!IsComplete(text) || !Find(entry.Text).Contains(this)) return false;
        string replaced = entry.Text[..Start] + text + entry.Text[End..];
        if(folded is not null && entry is SoundEntry sound) {
            bool below = folded.Below is not null && Start >= folded.BelowStart;
            string original = below ? folded.Below : folded.Comment;
            int offset = below ? folded.BelowStart : 0;
            if(original is null || End - offset > original.Length) return false;
            string visible = original[..(Start - offset)] + text + original[(End - offset)..];
            replaced = folded.ReplaceComment(sound, visible, below);
            if(replaced is null) return false;
        }
        entry.Text = replaced;
        return true;
    }

    // Returns the text of the entry without the comment and its line break.
    public string Without(TextEntry entry) {
        string text = entry.Text;
        if(End < text.Length) return text.Remove(Start, Length + 1);
        return text[..Math.Max(0, Start - 1)];
    }

    static string Body(string line) {
        string body = line.TrimStart()[2..];
        return body.StartsWith(' ') ? body[1..] : body;
    }


    // REWRAP
    // Reflows a run using "fits" on the full line including its prefix.
    //
    public static string Rewrap(string text, Func<string, bool> fits) {
        var result = new List<string>();
        string prefix = null, line = null;
        void FinishLine() {
            if(line is not null) result.Add(line);
            line = null;
        }
        string[] before = text.Split('\n');
        foreach(string original in before) {
            int marker = original.IndexOf(ScriptComments.LineStart) + 2;
            Match word = Words.Match(original, marker);
            if(!word.Success) {
                FinishLine();
                result.Add(original);
                prefix = null;
                continue;
            }
            prefix ??= original[..word.Index];
            string space = " ";
            while(word.Success) {
                if(line is not null && !fits(line + space + word.Value)) FinishLine();
                line = line is null ? prefix + word.Value : line + space + word.Value;
                int end = word.Index + word.Length;
                word = word.NextMatch();
                if(word.Success) space = original[end..word.Index];
            }
        }
        FinishLine();
        if(result.Count == before.Length &&
           result.Select(line => Body(line).Trim()).SequenceEqual(
               before.Select(line => Body(line).Trim()))) return text;
        return string.Join('\n', result);
    }
}
