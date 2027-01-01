// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The source editor shows the recipe as written, including the comments inside its brackets.

using System;
using System.Linq;


// RECIPE SOURCE
// Maps the as-written recipe to the entry's text while its parsed Path stays comment-free.
//
internal static class RecipeSource {
    static SoundEntry SoundOf(TextEntry entry) => entry switch {
        SoundEntry sound => sound,
        ScriptEntry { Cue: { IsInline: true, Sound: var sound } } => sound,
        _ => null,
    };


    // FIND
    // Returns where the recipe is in the text of the entry, or null if it has none. One that is
    // still being typed, without its closing bracket, ends where its Path does.
    //
    public static (int Start, int End)? Find(TextEntry entry) {
        SoundEntry sound = SoundOf(entry);
        if(sound is null || !sound.IsRecipe) return null;
        string text = entry.Text;
        string masked = ScriptComments.Mask(text);
        int from = entry is SoundEntry ? masked.IndexOf(':') + 1 : 0;
        int start = masked.IndexOf('[', from);
        if(start < 0) return null;
        int close = masked.IndexOf(']', start + 1);
        if(close >= 0) return (start, close + 1);

        // The parsed path leaves out comment lines. Skip them when finding its end in a draft.
        var comments = CommentText.Find(text).ToDictionary(comment => comment.Start);
        int end = start;
        for(int length = 0; length < sound.Path.Length && end < text.Length; length++, end++) {
            while(text[end] == '\n' && comments.TryGetValue(end + 1, out CommentText comment)) {
                end = comment.End;
                if(end == text.Length) return (start, end);
            }
        }
        while(end < text.Length && text[end] == '\n' &&
              comments.TryGetValue(end + 1, out CommentText last)) {
            end = last.End;
        }
        return (start, end);
    }

    public static string Read(TextEntry entry) {
        if(entry.AttachedComments.Count > 0 && Find(entry) is (int start, int end)) {
            return entry.Text[start..end];
        }
        return SoundOf(entry)?.Path ?? "";
    }


    // CHANGE
    // Replaces the recipe or the path, comments and all. Does nothing while a comment in "value"
    // would take in what comes after the recipe, or is outside its brackets.
    //
    public static void Change(TextEntry entry, string value) {
        SoundEntry sound = SoundOf(entry);
        if(sound is null) return;
        value = (value ?? "").ReplaceLineEndings("\n");
        if(value == Read(entry)) return;
        var comments = CommentText.Find(value);
        // Let a missing delimiter stay in the editor until it can't absorb text outside the box.
        if(comments.Exists(comment => !comment.IsClosed) ||
           comments.Count > 0 && comments[^1].End == value.Length) return;
        string masked = ScriptComments.Mask(value).TrimStart();
        bool isRecipe = masked.StartsWith('[');
        int close = isRecipe ? masked.IndexOf(']') : -1;
        if(close >= 0 && masked[(close + 1)..].Trim() != "") return;
        if(comments.Count > 0) {
            int open = value.Length - value.TrimStart().Length;
            if(close >= 0) close += value.Length - masked.Length;
            if(!isRecipe || comments[0].Start <= open ||
               close >= 0 && comments[^1].End > close) return;
        }
        var range = Find(entry);
        if(range is null) {
            sound.Path = ScriptComments.Separate(value).Content;
            if(comments.Count == 0) return;
            range = Find(entry);
        }
        if(range is not (int start, int end)) return;
        if(!isRecipe) {
            value = value.ReplaceLineEndings(" ").Trim();
            if(entry is ScriptEntry && sound.Name.Trim() == "") value = $"[{value}]";
        }
        entry.Text = entry.Text[..start] + value + entry.Text[end..];
    }
}
