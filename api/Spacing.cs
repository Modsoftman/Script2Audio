// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// How many blank lines go between the things in a script's file. They mean nothing, but whoever
// wrote them had a reason, so a file that is read keeps them. The user only sees them if they ask
// to, so for whatever is new or has moved, it is a good guess. BlankLines is for changing them.
//
// Each entry has the blank lines that were on each side of it, or null where that isn't known. The
// larger number wins between two entries, so that what sets two groups apart is still there when
// the entries beside it are deleted. An entry that has moved forgets the blank lines on each side
// where it has a new neighbor, or it would take a large gap along. A heading keeps the blank lines
// around it whatever comes next to it: an entry beside one doesn't know about them. A dialog that
// is new or has moved always has a blank line on each side, even among cues that touch. So does a
// cue, except beside another cue, which a new one is grouped with.

using System;
using System.Collections.Generic;
using System.Linq;


// SPACED
// Something that is written with blank lines around it. "Level" is what it is the heading of, or
// None. "NeedsBefore" and "NeedsAfter" are whether there has to be a blank line on that side, or it
// would be read as part of what is there. Those are only for the lists: a block of the script has
// the text that it is read back as in "Read", which ScriptBlocks decides about, or else that is
// null. "Place" is as TextEntry has it. "Entry" is what it is, and "File" is the file of the
// chapter that it starts if it is the link to that, or null.
//
public readonly record struct Spaced(string Text, int? Before, int? After, DivisionLevel Level,
                                     bool NeedsBefore, bool NeedsAfter, string Read,
                                     bool IsDialog, bool IsCue, int? Place,
                                     TextEntry Entry, ChapterFile File = null) {
    public bool IsHeading => Level != DivisionLevel.None;

    // Whether it is a dialog or a cue that wasn't read from a file.
    public bool IsNew => (IsDialog || IsCue) && Place is null;

    // What has the blank lines that this was made with, and those.
    public object Owner => (object)File ?? Entry;
    public EntryBlanks Blanks {
        get => File?.Blanks ?? Entry.Blanks;
        set {
            if(File is not null) File.Blanks = value;
            else Entry.Blanks = value;
        }
    }


    // FROM
    // Is for an entry with this text, which has its comments.
    //
    public static Spaced From(TextEntry entry, string text) {
        var script = entry as ScriptEntry;
        return new Spaced(text, entry.BlanksBefore, entry.BlanksAfter,
                          script is { IsDivision: true } ? script.Level : DivisionLevel.None,
                          script is null && entry.IsComment,
                          script is null &&
                              (entry.IsComment || ScriptComments.EndsWithComment(text)),
                          script is null ? null : text,
                          script is { IsDialog: true },
                          script is { IsDialog: false, IsDivision: false, IsComment: false },
                          entry.Place, entry);
    }
}


// SECTION SPACING
// The blank lines before the heading of a section, such as Voices, and those before the first entry
// of its list, which come after the heading and any options of the section.
//
public record SectionSpacing(int? Before, int? First);


// SPACING
// Decides how many blank lines there are.
//
public static class Spacing {
    // How many of the gaps nearest to a new entry say what its own should be, and how many entries
    // away they can be. The file is written after every letter, so this can't look through it all.
    const int Nearest = 3, Farthest = 10;


    // FIND GAP
    // Returns the number of blank lines in front of the entry at "index", which isn't the first.
    // "headings" is those of the entries that are one.
    //
    public static int FindGap(IReadOnlyList<Spaced> entries, int index,
                              IReadOnlyList<Spaced> headings) {
        (Spaced above, Spaced below) = (entries[index - 1], entries[index]);
        int? gap = (above.IsHeading, below.IsHeading) switch {
            (false, true) => below.Before ?? GuessForHeading(headings, below, e => e.Before),
            (true, false) => above.After ?? GuessForHeading(headings, above, e => e.After),
            (true, true)  => Larger(above.After, below.Before) ??
                             GuessForHeading(headings, below, e => e.Before),
            // Where only the one above knows, the one below is new, or has come from elsewhere. It
            // was put after that, so it goes with what is there, and not with the gap under it.
            _ => below.Before is null ? Guess(entries, index) : Larger(above.After, below.Before),
        };
        if(above.Read is null || below.Read is null) {
            int least = FindLeast(above, below);
            return Math.Max(gap ?? least, least);
        }
        bool areCues = above.IsCue && below.IsCue;
        if(areCues && IsGrouped(entries, index)) gap = 0;
        if(gap > 0) return gap.Value;
        // The last takes longer to find out, so it is only asked where it matters.
        return gap is null ||
               !areCues && (IsLoose(above, above.After, below) ||
                            IsLoose(below, below.Before, above)) ||
               FindLeast(above, below) > 0 ? 1 : 0;
    }


    // FIND LEAST
    // Returns how many blank lines there have to be between the two for them to be read apart.
    //
    public static int FindLeast(Spaced above, Spaced below) {
        return above.NeedsAfter || below.NeedsBefore ||
               above.Read is not null && below.Read is not null &&
               !ScriptBlocks.CanTouch(above.Read, below.Read) ? 1 : 0;
    }

    // Whether the entry is a dialog or a cue that is new here. "side" is its blank lines where
    // "other" is. A heading has those that were there, so for an entry that was read, not knowing
    // them means nothing.
    static bool IsLoose(Spaced entry, int? side, Spaced other) {
        return entry.IsNew ||
               (entry.IsDialog || entry.IsCue) && side is null && !other.IsHeading;
    }


    // IS GROUPED
    // Returns whether the cue at "index" belongs with the one above it because either is new. New
    // ones go with the cue above them, and only without one with that below, so that they never
    // join two groups. One that starts with a comment starts a group.
    //
    static bool IsGrouped(IReadOnlyList<Spaced> entries, int index) {
        if(entries[index].IsNew) return !entries[index].Read.StartsWith('/');
        int i = index - 1;
        if(!entries[i].IsNew) return false;
        while(i >= 0 && entries[i].IsCue && entries[i].IsNew) i--;
        return i < 0 || !entries[i].IsCue;
    }

    static int? Larger(int? a, int? b) {
        return a is null || b is null ? a ?? b : Math.Max(a.Value, b.Value);
    }


    // GUESS FOR HEADING
    // Returns the smallest number that the other headings have on that side, those of the same
    // level if there are any, or null if none has one.
    //
    static int? GuessForHeading(IReadOnlyList<Spaced> headings, Spaced heading,
                                Func<Spaced, int?> side) {
        return headings.Where(other => other.Level == heading.Level).Min(side) ??
               headings.Min(side);
    }


    // GUESS
    // Returns the smallest of the gaps that are known just above the entry at "index", or if there
    // are none, just under it, or null. So one that is added to entries with blank lines between
    // them gets some too, and one that is added to the end of a group belongs to that.
    //
    static int? Guess(IReadOnlyList<Spaced> entries, int index) {
        int? smallest = null;
        int found = 0;
        void Look(int? gap) {
            if(gap is null || found == Nearest) return;
            smallest = Math.Min(smallest ?? gap.Value, gap.Value);
            found++;
        }
        for(int i = index - 1; i >= Math.Max(0, index - Farthest) && found < Nearest; i--) {
            Look(entries[i].After);
            Look(entries[i].Before);
        }
        if(found > 0) return smallest;
        int end = Math.Min(entries.Count, index + Farthest);
        for(int i = index; i < end && found < Nearest; i++) {
            Look(entries[i].Before);
            Look(entries[i].After);
        }
        return smallest;
    }


    // FORGET MOVED
    // Takes the blank lines off each side of an entry that has moved, unless what was there in the
    // file still is, as when several have moved together. Headings keep theirs.
    //
    static void ForgetMoved(List<Spaced> entries) {
        HashSet<int> stayed = FindStayed(entries);
        if(stayed is null) return;
        for(int i = 0; i < entries.Count; i++) {
            Spaced entry = entries[i];
            if(entry.Place is not int place || entry.IsHeading || stayed.Contains(i)) continue;
            bool keepsBefore = i > 0 && entries[i - 1].Place == place - 1;
            bool keepsAfter = i + 1 < entries.Count && entries[i + 1].Place == place + 1;
            entries[i] = entry with {
                Before = keepsBefore ? entry.Before : null,
                After  = keepsAfter  ? entry.After  : null,
            };
        }
    }


    // FIND STAYED
    // Returns the indexes of the entries that haven't moved, or null if none has. Those are the
    // most that are still in the order of the file, so the few that aren't are what has moved.
    //
    static HashSet<int> FindStayed(List<Spaced> entries) {
        // The last entry of the best row of each length so far, which is the one with the lowest
        // place, and the entry before each in its row.
        var ends = new List<int>();
        var previous = new int[entries.Count];
        int known = 0;
        for(int i = 0; i < entries.Count; i++) {
            if(entries[i].Place is not int place) continue;
            known++;
            (int low, int high) = (0, ends.Count);
            if(high > 0 && entries[ends[^1]].Place < place) low = high;
            while(low < high) {
                int middle = (low + high) / 2;
                if(entries[ends[middle]].Place < place) low = middle + 1;
                else high = middle;
            }
            previous[i] = low == 0 ? -1 : ends[low - 1];
            if(low == ends.Count) ends.Add(i);
            else ends[low] = i;
        }
        if(ends.Count == known) return null;
        var stayed = new HashSet<int>();
        for(int i = ends[^1]; i >= 0; i = previous[i]) stayed.Add(i);
        return stayed;
    }


    // JOIN
    // Returns the text of all of the entries, with the blank lines between them. Those without any
    // text are left out. "note" is given the blank lines of each place, or is null.
    //
    internal static string Join(IEnumerable<Spaced> entries, Action<WrittenGap> note = null) {
        List<Spaced> written = entries.Where(entry => entry.Text != "").ToList();
        ForgetMoved(written);
        List<Spaced> headings = written.Where(entry => entry.IsHeading).ToList();
        return string.Concat(written.Select((entry, i) => {
            if(i == 0) return entry.Text;
            int blanks = FindGap(written, i, headings);
            note?.Invoke(new WrittenGap(written[i - 1], entry, null, blanks));
            return NewLines(blanks) + entry.Text;
        }));
    }


    // NEW LINES
    // Returns what goes between two lines with this many blank ones between them.
    //
    public static string NewLines(int blanks) => new('\n', blanks + 1);
}
