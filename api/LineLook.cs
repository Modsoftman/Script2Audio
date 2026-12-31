// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Which parts of an entry of the script are the character's name, directions and so on, so that the
// GUI can give each its own look while it is typed. It only says where they are.

using System.Collections.Generic;
using System.Text.RegularExpressions;

// What a part of an entry is. All of an entry is Words, Cue, Chapter, Section or Comment, apart
// from the parts of it that are something else.
public enum LineStyle { Words, Speaker, Directions, Cue, Chapter, Section, Signs, Comment }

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
    // a name without its colon or brackets that aren't closed, is only Words. The comments in an
    // entry look like the rest of it here, as CommentShades dims them.
    //
    public static LineLook Read(ScriptEntry entry, string text) {
        if(entry.IsComment) return new LineLook(LineStyle.Comment, []);
        if(entry.Cue is not null) return new LineLook(LineStyle.Cue, []);
        LineStyle style = entry.Level switch {
            DivisionLevel.Chapter => LineStyle.Chapter,
            DivisionLevel.Section => LineStyle.Section,
            _                     => LineStyle.Words,
        };
        var parts = new List<LinePart>();
        string said = ScriptComments.Mask(text);
        int start = said.Length - said.TrimStart().Length;
        if(style != LineStyle.Words) {
            int end = start;
            while(end < said.Length && said[end] == '#') end++;
            if(end > start) parts.Add(new LinePart(start, end - start, LineStyle.Signs));
        } else if(entry.Speaker is not null && said.IndexOf(':') is int colon && colon > start) {
            parts.Add(new LinePart(start, colon + 1 - start, LineStyle.Speaker));
            foreach(Match match in Brackets.Matches(said, colon + 1)) {
                parts.Add(new LinePart(match.Index, match.Length, LineStyle.Directions));
            }
        }
        return new LineLook(style, parts);
    }
}
