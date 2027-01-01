// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The blank lines of a script, for the user to see and change. They are those that Spacing would
// write, wherever they come from. The first change to them settles all of them: every entry then
// has the ones that are there now, as if the script had been saved and opened again, so that
// nothing but what the user changes is any different.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;


// BLANK GAP
// A place where there can be blank lines: above an entry, or if "Below" is null, at the end of the
// section with this name, which is "" for what is under the title.
//
public record BlankGap(TextEntry Below, string Section = null);


// COMMENT GAP
// The blank lines on one side of a comment. "HasNeighbor" is false if there is nothing on that
// side, "Least" is how few there can be, and "CanOpen" is whether there can be more.
//
public readonly record struct CommentGap(bool HasNeighbor, int Count, int Least, bool CanOpen) {
    public const int MaxEnteredCount = 10000;
}


// ENTRY BLANKS
// The blank lines around something, and its place, as TextEntry has them.
//
public readonly record struct EntryBlanks(int? Before, int? After, int? Place);


// WRITTEN GAP
// The blank lines in one place of a file that is written. "Above" and "Below" are what is on each
// side. "Section" is the name of a section if they are above its heading, or if "Below" isn't null,
// between that and the first entry of its list. With none of them, it is the end of the script.
//
internal record WrittenGap(Spaced? Above, Spaced? Below, string Section, int Count) {
    public int Least => Above is Spaced above && Below is Spaced below
        ? Spacing.FindLeast(above, below) : 0;
}


// BLANK LINES
// Those of one document, as they were when Renew was last called.
//
public class BlankLines {
    static readonly string[] Sections =
        ["", "Metadata", "Voices", "Sounds", "Pronunciations", "Script"];

    readonly ScriptDocument document;

    // All that have been written, in order, and where each is.
    List<WrittenGap> written = [];
    Dictionary<BlankGap, WrittenGap> gaps = [];

    // The entries whose text has gone since they were last written, with how many blank lines were
    // above and below them.
    Dictionary<TextEntry, (int Above, int Below)> emptied = [];


    // CONSTRUCTOR
    //
    public BlankLines(ScriptDocument document) {
        this.document = document;
        Renew();
    }


    // RENEW
    // Finds the blank lines again. This has to be called after the document has changed.
    //
    public void Renew() {
        var lost = new Dictionary<TextEntry, (int, int)>();
        var found = new List<WrittenGap>();
        ScriptDocumentFile.WriteFiles(document, null, found.Add);
        var now = new Dictionary<BlankGap, WrittenGap>();
        string last = "";
        foreach(WrittenGap gap in found) {
            bool isHeading = gap.Below is null && gap.Section is not null;
            now[gap.Below is Spaced below ? new(below.Entry) : new(null, last)] = gap;
            if(isHeading) last = gap.Section;
        }
        foreach(TextEntry entry in document.Page.Where(entry => !now.ContainsKey(new(entry)))) {
            if(IsWritten(entry)) {
                lost[entry] = (CountAt(new(entry)), CountAt(After(entry)));
            } else if(emptied.TryGetValue(entry, out (int, int) around)) {
                lost[entry] = around;
            }
        }
        (written, gaps, emptied) = (found, now, lost);
    }


    // COUNT AT
    // Returns 0 for a place that isn't in the file, such as above an entry with no text.
    //
    public int CountAt(BlankGap gap) => gaps.GetValueOrDefault(gap)?.Count ?? 0;


    // LEAST AT
    // Returns how many blank lines there have to be, or what is on the two sides would be read as
    // one.
    //
    public int LeastAt(BlankGap gap) {
        WrittenGap found = gaps.GetValueOrDefault(gap);
        return CanJoin(found) || MovedBoundary(found) is not null ? 0 : found?.Least ?? 0;
    }

    bool CanJoin(WrittenGap gap) =>
        gap is { Above.Entry: TextEntry first, Below.Entry: TextEntry second } &&
        gap.Above.Value.File is null && gap.Below.Value.File is null &&
        document.CanJoinComment(first, second);

    // A run at a closed boundary can end up attached to the other row when the file is read.
    int? MovedBoundary(WrittenGap gap) {
        if(gap is not { Section: null, Above.Entry: TextEntry first,
                       Below.Entry: TextEntry second } ||
           gap.Above.Value.File is not null || gap.Below.Value.File is not null ||
           first.IsComment || second.IsComment || first is OptionsEntry || second is OptionsEntry ||
           first is ScriptEntry { IsLinked: true } || second is ScriptEntry { IsLinked: true } ||
           !ScriptComments.EndsWithComment(first.Text) && CommentText.At(second.Text, 0) is null) {
            return null;
        }
        string combined = first.Text + "\n" + second.Text;
        int boundary = first.Text.Length;
        if(first is ScriptEntry) {
            string[] lines = combined.Split('\n');
            var spans = ScriptComments.Find(lines, 0, isEntry: true);
            bool[] marks = ScriptComments.Mark(lines, spans);
            List<int> starts = ScriptBlocks.FindStarts(lines.Select(line => line.Trim()).ToList(),
                                                       marks);
            if(starts.Count != 2) return null;
            boundary = lines.Take(starts[1]).Sum(line => line.Length + 1) - 1;
        } else {
            foreach(CommentText comment in CommentText.Find(first.Text).AsEnumerable().Reverse()) {
                if(comment.End != boundary) break;
                boundary = comment.Start - 1;
            }
        }
        if(boundary == first.Text.Length || boundary < 0 ||
           ScriptComments.Separate(combined[..boundary]).Content != first.Content ||
           ScriptComments.Separate(combined[(boundary + 1)..]).Content != second.Content) {
            return null;
        }
        return boundary;
    }

    // Whether the entry is in the file, which one with no text isn't.
    bool IsWritten(TextEntry entry) => gaps.ContainsKey(new(entry));


    // SECTION OF
    // Returns the name of the section that the entry, or the place, is in.
    //
    public static string SectionOf(TextEntry entry) => entry switch {
        VoiceOptionsEntry or VoiceEntry => "Voices",
        SoundOptionsEntry or SoundEntry => "Sounds",
        OptionsEntry                    => "",
        MetadataEntry                   => "Metadata",
        PronunciationEntry              => "Pronunciations",
        _                               => "Script",
    };

    public static string SectionOf(BlankGap gap) {
        return gap.Below is null ? gap.Section : SectionOf(gap.Below);
    }

    // The lines of the options of a section, and its entries.
    (IList Options, IList Entries) ListsOf(string section) => section switch {
        ""               => (document.OptionsList, Array.Empty<TextEntry>()),
        "Metadata"       => (Array.Empty<TextEntry>(), document.Metadata),
        "Voices"         => (document.VoiceOptionsList, document.Voices),
        "Sounds"         => (document.SoundOptionsList, document.Sounds),
        "Pronunciations" => (Array.Empty<TextEntry>(), document.Pronunciations),
        _                => (Array.Empty<TextEntry>(), document.Entries),
    };

    List<TextEntry> EntriesIn(string section) {
        (IList options, IList entries) = ListsOf(section);
        return [.. options.Cast<TextEntry>(), .. entries.Cast<TextEntry>()];
    }


    // AFTER
    // Returns the place under the entry.
    //
    public BlankGap After(TextEntry entry) {
        string section = SectionOf(entry);
        List<TextEntry> entries = EntriesIn(section);
        TextEntry below = entries.Skip(entries.IndexOf(entry) + 1).FirstOrDefault(IsWritten);
        return below is null ? new(null, section) : new(below);
    }


    // ENTRY ABOVE
    // Returns the entry that the place is under, or null if that is a heading or the title.
    //
    public TextEntry EntryAbove(BlankGap gap) {
        List<TextEntry> entries = EntriesIn(SectionOf(gap));
        int end = gap.Below is null ? entries.Count : entries.IndexOf(gap.Below);
        return entries.Take(Math.Max(end, 0)).LastOrDefault(IsWritten);
    }


    // UNDER HEADING
    // Returns the place straight under the heading of the section, or the title if its name is "",
    // or null if the section isn't in the file.
    //
    public BlankGap UnderHeading(string section) {
        if(section != "" && AboveHeading(section) is null) return null;
        TextEntry first = EntriesIn(section).Find(IsWritten);
        return first is null ? new(null, section) : new(first);
    }


    // ABOVE HEADING
    // Returns the place above the heading of the section, or null if it isn't in the file.
    //
    public BlankGap AboveHeading(string section) => gaps.FirstOrDefault(
        pair => pair.Value.Below is null && pair.Value.Section == section).Key;


    // LIST STOPS
    // Returns everywhere that the cursor can go under the title, in order: the places that have
    // blank lines, the entries, and the headings of the sections, by name. Only one of the three
    // isn't null.
    //
    public List<(BlankGap Gap, TextEntry Entry, string Heading)> ListStops() {
        var stops = new List<(BlankGap, TextEntry, string)>();
        void Add(BlankGap gap) {
            if(CountAt(gap) > 0) stops.Add((gap, null, null));
        }
        foreach(string section in Sections) {
            if(section != "") stops.Add((null, null, section));
            foreach(TextEntry entry in EntriesIn(section)) {
                Add(new(entry));
                stops.Add((null, entry, null));
            }
            Add(new(null, section));
        }
        return stops;
    }


    // SETTLE
    // Gives everything the blank lines that it has now, as reading the file would.
    //
    public void Settle() {
        Renew();
        var numbered = new HashSet<object>();
        void Number(Spaced spaced) {
            if(numbered.Add(spaced.Owner)) {
                spaced.Blanks = new EntryBlanks(null, null, document.NextPlace++);
            }
        }
        foreach(WrittenGap gap in written) {
            if(gap.Below is Spaced below) {
                bool isStart = gap.Section is not null || gap.Above is null ||
                               !numbered.Contains(gap.Above.Value.Owner);
                // Nothing in one list is next to anything in another.
                if(isStart) document.NextPlace++;
                if(gap.Above is Spaced above && gap.Section is null) Number(above);
                Number(below);
            }
            Assign(gap, gap.Count);
        }
        Renew();
    }

    // Writes down how many blank lines there are in one place. Those beside a heading are its own.
    void Assign(WrittenGap gap, int count) {
        if(gap.Section is string section) {
            SectionSpacing known = document.SectionBlanks.GetValueOrDefault(section);
            document.SectionBlanks[section] = gap.Below is null
                ? new SectionSpacing(count, known?.First)
                : new SectionSpacing(known?.Before, count);
        } else if(gap.Below is Spaced below) {
            if(gap.Above is Spaced above && (above.IsHeading || !below.IsHeading)) {
                above.Blanks = above.Blanks with { After = count };
            }
            if(below.IsHeading || gap.Above?.IsHeading != true) {
                below.Blanks = below.Blanks with { Before = count };
            }
        } else {
            document.BlanksAtEnd = count;
        }
    }


    // SET COUNT
    // Changes how many blank lines there are in that place, but leaves as many as have to be there.
    // Does nothing for a place that isn't in the file.
    //
    public void SetCount(BlankGap gap, int count) => ChangeCount(gap, count, joins: false);


    // CHANGE COUNT
    // Does the same, but if "joins" is true, taking away the last blank line beside a comment
    // attaches that to what it then touches. Returns the entry that two became, with the position
    // in it where the second starts, or null if they are still two.
    //
    public (TextEntry Entry, int Position)? ChangeCount(BlankGap gap, int count,
                                                       bool joins = true) {
        Settle();
        if(!gaps.TryGetValue(gap, out WrittenGap found)) return null;
        if(joins && count == 0 && CanJoin(found)) {
            TextEntry first = found.Above.Value.Entry, second = found.Below.Value.Entry;
            int before = CountAt(new(first)), after = CountAt(After(second));
            var joined = document.JoinComment(first, second);
            TextEntry kept = joined.Value.Entry;
            Renew();
            if(gaps.TryGetValue(new(kept), out WrittenGap above)) Assign(above, before);
            if(gaps.TryGetValue(After(kept), out WrittenGap below)) Assign(below, after);
            Renew();
            return joined;
        }
        if(joins && count == 0 && MovedBoundary(found) is int boundary) {
            TextEntry first = found.Above.Value.Entry, second = found.Below.Value.Entry;
            string combined = first.Text + "\n" + second.Text;
            first.Text = combined[..boundary];
            second.Text = combined[(boundary + 1)..];
            Assign(found, 0);
            Renew();
            return null;
        }
        Assign(found, Math.Max(count, found.Least));
        Renew();
        return null;
    }

    // Returns the newline between the comment and another line of its host, or -1 at a row edge.
    static int InnerEdge(TextEntry entry, CommentText comment, bool above) {
        if(above) return comment.Start - 1;
        return comment.End + 1 < entry.Text.Length ? comment.End : -1;
    }

    // A dialog or a recipe stays whole, so one side has to be only comments.
    static bool CanSplitAt(TextEntry entry, int edge) {
        string first = entry.Text[..edge], second = entry.Text[(edge + 1)..];
        return first.Trim() != "" && second.Trim() != "" &&
               (ScriptComments.IsComment(first) || ScriptComments.IsComment(second));
    }


    // AROUND
    // Returns the blank lines above or below one comment. Inside an entry, there are none, but it
    // can be possible to add some, which divides the entry there.
    //
    public CommentGap Around(TextEntry entry, CommentText comment, bool above) {
        int edge = InnerEdge(entry, comment, above);
        if(edge >= 0) return new(true, 0, 0, CanSplitAt(entry, edge));
        BlankGap gap = above ? new(entry) : After(entry);
        WrittenGap written = gaps.GetValueOrDefault(gap);
        bool hasNeighbor = written is not null && (above || written.Below is not null ||
                                                   written.Section is not null);
        return new(hasNeighbor, CountAt(gap), LeastAt(gap), hasNeighbor);
    }


    // SET AROUND
    // Changes how many there are, which can attach the comment to an entry or take it out of one.
    // Does nothing if there can't be as many as "count". Returns where the comment then starts.
    //
    public (TextEntry Entry, int Position) SetAround(TextEntry entry, CommentText comment,
                                                    bool above, int count) {
        CommentGap current = Around(entry, comment, above);
        if(!current.HasNeighbor || count == current.Count || count < current.Least ||
           count > current.Count && !current.CanOpen) return (entry, comment.Start);
        int edge = InnerEdge(entry, comment, above);
        if(edge < 0) {
            BlankGap gap = above ? new(entry) : After(entry);
            WrittenGap written = gaps.GetValueOrDefault(gap);
            int? moved = count == 0 ? MovedBoundary(written) : null;
            int offset = comment.Start + (above ? written?.Above?.Entry.Text.Length + 1 ?? 0 : 0);
            var joined = ChangeCount(gap, count);
            if(joined is (TextEntry kept, int start)) {
                return (kept, comment.Start + (above ? start : 0));
            }
            if(moved is int boundary) {
                return offset < boundary ? (written.Above.Value.Entry, offset) :
                    (written.Below.Value.Entry, offset - boundary - 1);
            }
            return (entry, comment.Start);
        }
        Settle();
        int before = CountAt(new(entry)), after = CountAt(After(entry));
        (TextEntry first, TextEntry second) = SplitAt(entry, edge);
        SetCount(new(second), count);
        SetCount(new(first), before);
        SetCount(After(second), after);
        return above ? (second, 0) : (first, comment.Start);
    }

    // The entry itself stays with what isn't a comment, as the script can use it.
    (TextEntry First, TextEntry Second) SplitAt(TextEntry entry, int edge) {
        string first = entry.Text[..edge], second = entry.Text[(edge + 1)..];
        bool keepFirst = !ScriptComments.IsComment(first) ||
                         !document.IsFixedOptions(entry) && ScriptComments.IsComment(second);
        TextEntry added = document.NewCommentLike(entry, keepFirst ? second : first);
        entry.Text = keepFirst ? first : second;
        IList list = document.ListOf(entry);
        list.Insert(list.IndexOf(entry) + (keepFirst ? 1 : 0), added);
        return keepFirst ? (entry, added) : (added, entry);
    }

    // Finds the row to put the comment on the other side of, or the comment to swap it with.
    static (TextEntry Row, CommentText? Neighbor) MoveTarget(ScriptDocument document,
        TextEntry entry, CommentText comment, int direction) {
        if(!comment.IsClosed) return default;
        List<CommentText> comments = CommentText.Find(entry.Text);
        int index = comments.IndexOf(comment) + direction;
        if(index >= 0 && index < comments.Count) {
            CommentText next = comments[index];
            if(next.Start == comment.End + 1 || next.End + 1 == comment.Start) {
                return (entry, next);
            }
        }
        if(direction > 0 && comment.End + 1 < entry.Text.Length ||
           direction < 0 && comment.Start > 0) return (entry, null);
        string section = SectionOf(entry);
        List<TextEntry> rows = document.Page.Where(row => SectionOf(row) == section &&
                                                         row.Text.Trim() != "").ToList();
        int target = rows.IndexOf(entry) + direction;
        if(target < 0 || target >= rows.Count) return default;
        TextEntry row = rows[target];
        return row is ScriptEntry { IsLinked: true } ? default : (row, null);
    }

    public static bool CanMoveComment(ScriptDocument document, TextEntry entry, CommentText comment,
                                      int direction) {
        return MoveTarget(document, entry, comment, direction).Row is not null;
    }


    // MOVE COMMENT
    // Moves one comment past what is above it, if "direction" is -1, or below it, if that is 1. One
    // that is part of an entry becomes part of what it then is beside. One that stands alone still
    // does. Returns where it then starts.
    //
    public (TextEntry Entry, int Position) MoveComment(TextEntry entry, CommentText comment,
                                                       int direction) {
        (TextEntry row, CommentText? neighbor) = MoveTarget(document, entry, comment, direction);
        if(row is null) return (entry, comment.Start);
        string text = comment.Read(entry);
        bool stoodAlone = entry.IsComment;
        if(neighbor is CommentText other) {
            CommentText first = direction > 0 ? comment : other;
            CommentText last = direction > 0 ? other : comment;
            entry.Text = entry.Text[..first.Start] + last.Read(entry) + "\n" +
                         first.Read(entry) + entry.Text[last.End..];
            return (entry, direction > 0 ? first.Start + other.Length + 1 : first.Start);
        }
        Settle();
        IList list = document.ListOf(row);
        TextEntry moved = document.NewCommentLike(row, text);
        document.DeleteComment(entry, comment);
        list.Insert(list.IndexOf(row) + (direction > 0 ? 1 : 0), moved);
        BlankGap edge = direction > 0 ? new(moved) : new(row);
        string adjoining = direction > 0 ? row.Text.Split('\n')[^1] : row.Text.Split('\n')[0];
        bool sameRun = !comment.IsBlock && ScriptComments.IsLineComment(adjoining);
        if(!stoodAlone && !sameRun && document.CanJoinComment(direction > 0 ? row : moved,
                                                direction > 0 ? moved : row)) {
            if(ChangeCount(edge, 0) is (TextEntry kept, int start)) {
                return (kept, direction > 0 ? start : 0);
            }
        }
        SetCount(edge, 1);
        BlankGap otherEdge = direction > 0 ? After(moved) : new(moved);
        SetCount(otherEdge, Math.Max(1, CountAt(otherEdge)));
        return (moved, 0);
    }


    // START
    // Makes an entry of what is typed or pasted in one of the blank lines of that place, the one
    // with this index. The others stay above and below it. It belongs to the section that the line
    // is in, or is the options of that if they are empty and the line is where they go. Returns
    // null if nothing can go there, as beside the options under the title.
    //
    public TextEntry Start(BlankGap gap, int index, string text) {
        Settle();
        string section = SectionOf(gap);
        int below = CountAt(gap) - 1 - index;
        TextEntry entry = StartOptions(gap, section, text);
        if(entry is null) {
            if(section == "" || gap.Below is OptionsEntry) return null;
            IList list = ListsOf(section).Entries;
            entry = section switch {
                "Metadata"       => new MetadataEntry(),
                "Voices"         => new VoiceEntry(),
                "Sounds"         => new SoundEntry(),
                "Pronunciations" => new PronunciationEntry(),
                _                => new ScriptEntry(document, ""),
            };
            entry.Text = text;
            list.Insert(gap.Below is null ? list.Count : list.IndexOf(gap.Below), entry);
        }
        SetCount(new(entry), index);
        SetCount(After(entry), below);
        return entry;
    }

    // The empty options that a blank line of that place can become, or null if it can't.
    OptionsEntry FreeOptions(BlankGap gap) {
        var options = ListsOf(SectionOf(gap)).Options.Cast<OptionsEntry>().LastOrDefault();
        bool isFree = options is not null && options.Text.Trim() == "" &&
                      gap.Below is not OptionsEntry && EntryAbove(gap) is null or OptionsEntry;
        return isFree ? options : null;
    }

    OptionsEntry StartOptions(BlankGap gap, string section, string text) {
        OptionsEntry options = FreeOptions(gap);
        if(options is null || section != "" && !text.StartsWith('[')) return null;
        options.Text = text;
        return options;
    }


    // FIND CHOICES
    // Returns what a blank line of that place can start with, whatever section it is in. There is
    // nothing where nothing can go, or once every field of the metadata is there.
    //
    public IReadOnlyList<ScriptCompletion> FindChoices(BlankGap gap) {
        if(gap.Below is OptionsEntry) return [];
        return ScriptCompletion.FindLine(document, SectionOf(gap), FreeOptions(gap) is not null);
    }


    // CLEAR
    // Makes a blank line of an entry whose text has all been deleted. Returns where it is, with its
    // index there, or null if the entry has to stay: the script uses it, a chapter's file needs it,
    // it never had any text, or there is nothing else in its section.
    //
    public (BlankGap Gap, int Index)? Clear(TextEntry entry) {
        Renew();
        string section = SectionOf(entry);
        if(!emptied.TryGetValue(entry, out (int Above, int Below) around) ||
           entry is ScriptEntry { HasFile: true } || document.IsUsed(entry) ||
           section != "" && !EntriesIn(section).Exists(IsWritten)) {
            return null;
        }
        BlankGap gap = After(entry);
        if(entry is not OptionsEntry) document.ListOf(entry).Remove(entry);
        SetCount(gap, around.Above + 1 + around.Below);
        return (gap, around.Above);
    }


    // REPLACE
    // Puts blank lines in place of an entry with no text that was made by typing as many new lines.
    // Returns where they are.
    //
    public BlankGap Replace(TextEntry entry, int count) {
        Renew();
        BlankGap gap = After(entry);
        document.ListOf(entry).Remove(entry);
        Renew();
        SetCount(gap, CountAt(gap) + count);
        return gap;
    }
}
