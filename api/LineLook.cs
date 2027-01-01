// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Which parts of a line of a script are the name, the settings and so on, so that the GUI can give
// each its own look while it is typed: an entry of the script or of the lists above it, or a recipe
// by itself. It only says where they are.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

// What a part of an entry is. All of an entry is Words, Cue, Chapter, Section, Comment or, in the
// lists above the script, Definition, apart from the parts of it that are something else. A Remark
// is a comment that is part of something else.
public enum LineStyle {
    Words, Speaker, Directions, Cue, Chapter, Section, Signs, Comment, Definition, Name, Settings,
    Instrument, Remark,
}

public readonly record struct LinePart(int Start, int Length, LineStyle Style);


// LINE LOOK
// "Style" is that of the whole entry, and "Parts" are the parts that have another, in order. They
// never overlap.
//
public record LineLook(LineStyle Style, IReadOnlyList<LinePart> Parts) {
    // References to headings are directions here too, as they aren't spoken as they are written.
    static readonly Regex Brackets = new Regex(@"\[[^\[\]]*\]");


    // READ
    // "text" is usually that of "entry", which says what kind of entry it is, but can be a moment
    // older or newer, or have the number of a heading in it. Whatever is still being typed, such as
    // a name without its colon or brackets that aren't closed, looks like the entry as a whole.
    //
    public static LineLook Read(TextEntry entry, string text) {
        if(entry.IsComment) return new LineLook(LineStyle.Comment, []);
        string said = ScriptComments.Mask(text);
        var painted = new Painted(said, entry is ScriptEntry block ? StyleOf(block)
                                                                   : LineStyle.Definition);
        if(entry is ScriptEntry shown) {
            PaintBlock(painted, shown);
        } else {
            PaintDefinition(painted, entry);
        }
        PaintComments(painted, text);
        return painted.Look;
    }


    // READ SOURCE
    // Does the same for the source of a sound by itself, which is a recipe in its brackets or the
    // path of a file.
    //
    public static LineLook ReadSource(string text) {
        var painted = new Painted(ScriptComments.Mask(text), LineStyle.Definition);
        PaintSource(painted, 0);
        PaintComments(painted, text);
        return painted.Look;
    }

    static void PaintComments(Painted painted, string text) {
        foreach((int start, int length) in ScriptComments.FindRanges(text)) {
            painted.Paint(start, start + length, LineStyle.Remark);
        }
    }


    // READ RECIPE
    // Does the same for a recipe without its brackets.
    //
    public static LineLook ReadRecipe(string text) {
        var painted = new Painted(text, LineStyle.Definition);
        PaintRecipe(painted, 0, text.Length);
        return painted.Look;
    }


    // PAINTED
    // The style of each character of "text", which is that of the whole at first. So parts can be
    // in others, in any order, and none can ever get lost.
    //
    class Painted {
        readonly LineStyle whole;
        readonly LineStyle[] styles;

        public Painted(string text, LineStyle whole) {
            (Text, this.whole, styles) = (text, whole, new LineStyle[text.Length]);
            Array.Fill(styles, whole);
        }

        // Without its comments.
        public string Text { get; }

        // Where the text starts, after any blanks and comments.
        public int Start => Text.Length - Text.TrimStart().Length;

        public void Paint(int start, int end, LineStyle style) {
            if(end > start) Array.Fill(styles, style, start, end - start);
        }

        public LineLook Look {
            get {
                var parts = new List<LinePart>();
                for(int i = 0, start = 0; i < styles.Length; start = i) {
                    while(i < styles.Length && styles[i] == styles[start]) i++;
                    if(styles[start] == whole) continue;
                    parts.Add(new LinePart(start, i - start, styles[start]));
                }
                return new LineLook(whole, parts);
            }
        }
    }

    static LineStyle StyleOf(ScriptEntry entry) => entry.Level switch {
        DivisionLevel.Chapter => LineStyle.Chapter,
        DivisionLevel.Section => LineStyle.Section,
        _                     => entry.Cue is not null ? LineStyle.Cue : LineStyle.Words,
    };


    // FIND COLON
    // Returns the index of the colon after the name that the text starts with, or -1 if there is no
    // name, or its line has no colon yet.
    //
    static int FindColon(Painted painted) {
        int start = painted.Start;
        int length = painted.Text.AsSpan(start).IndexOfAny(':', '\n');
        return length > 0 && painted.Text[start + length] == ':' ? start + length : -1;
    }

    static void PaintBlock(Painted painted, ScriptEntry entry) {
        string text = painted.Text;
        int start = painted.Start;
        if(entry.IsDivision) {
            int end = start;
            while(end < text.Length && text[end] == '#') end++;
            painted.Paint(start, end, LineStyle.Signs);
        } else if(entry.Cue is null && entry.Speaker is not null &&
                  FindColon(painted) is >= 0 and int colon) {
            painted.Paint(start, colon + 1, LineStyle.Speaker);
            foreach(Match match in Brackets.Matches(text, colon + 1)) {
                painted.Paint(match.Index, match.Index + match.Length, LineStyle.Directions);
            }
        }
    }


    // PAINT DEFINITION
    // Is for a line of the lists above the script. The metadata has no settings: all that comes
    // after the colon is the value.
    //
    static void PaintDefinition(Painted painted, TextEntry entry) {
        string text = painted.Text;
        int start = painted.Start, end = text.TrimEnd().Length;
        bool isClosed = end > start && text[end - 1] == ']';
        if(entry is OptionsEntry) {
            if(isClosed && text[start] == '[') painted.Paint(start, end, LineStyle.Settings);
            return;
        }
        int colon = FindColon(painted);
        if(colon < 0) return;
        painted.Paint(start, colon + 1, LineStyle.Name);
        if(entry is VoiceEntry) {
            int mood = text.IndexOf('[', colon);
            PaintSettings(painted, colon, mood < 0 ? end : mood);
            if(mood >= 0 && isClosed) painted.Paint(mood, end, LineStyle.Settings);
        } else if(entry is PronunciationEntry) {
            PaintSettings(painted, colon, end);
        } else if(entry is SoundEntry) {
            PaintSource(painted, colon + 1);
        }
    }

    // The settings go from the first semicolon up to "end".
    static void PaintSettings(Painted painted, int start, int end) {
        int length = painted.Text.AsSpan(start, end - start).IndexOf(';');
        if(length >= 0) painted.Paint(start + length, end, LineStyle.Settings);
    }


    // PAINT SOURCE
    // Is for what comes after the name of a sound, from the index "start" on. A recipe that isn't
    // closed yet goes on to the end or the first semicolon.
    //
    static void PaintSource(Painted painted, int start) {
        string text = painted.Text;
        (string path, string settings) = SynthRecipe.Split(text[start..]);
        int end = text.TrimEnd().Length;
        if(settings is not null) {
            int semicolon = end - settings.Length - 1;
            painted.Paint(semicolon, end, LineStyle.Settings);
            end = semicolon;
        }
        if(!SynthRecipe.IsRecipe(path)) return;
        int open = text.IndexOf('[', start), close = text.IndexOf(']', open);
        if(close < 0) close = end;
        painted.Paint(open, open + 1, LineStyle.Settings);
        painted.Paint(close, end, LineStyle.Settings);
        PaintRecipe(painted, open + 1, close);
    }


    // PAINT RECIPE
    // Is for what is in the brackets of a recipe, from the index "start" up to "end". What sounds
    // is left as it is: notes, rests, the words of Morse code, and whatever has a mistake.
    //
    static void PaintRecipe(Painted painted, int start, int end) {
        string text = painted.Text[..end];
        int comma = text.IndexOf(',', start);
        string name = SynthRecipe.TidyName(text[start..(comma < 0 ? end : comma)]);
        bool isKnown = SynthRecipe.Names.Contains(name);
        if(isKnown) painted.Paint(start, comma < 0 ? end : comma, LineStyle.Instrument);
        if(comma < 0) return;
        int notes = SynthRecipe.FindSeed(text, comma + 1, name).End;
        painted.Paint(comma, notes, LineStyle.Settings);
        // While the name is typed again, the notes after it keep their look.
        if(isKnown && !SynthRecipe.HasTune(name)) return;
        foreach(SynthToken token in SynthTune.FindTokens(text, notes)) {
            if(token.Text.StartsWith("i=") && IsInstrument(token.Text[2..])) {
                painted.Paint(token.Start, token.End, LineStyle.Instrument);
            } else if(!token.IsEvent) {
                painted.Paint(token.Start, token.End, LineStyle.Settings);
            }
        }
    }

    static bool IsInstrument(string name) =>
        name == SynthRecipe.DefaultName || SynthRecipe.FindInstrument(name) is not null;
}
