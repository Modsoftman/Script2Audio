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
    public int LeastAt(BlankGap gap) => gaps.GetValueOrDefault(gap)?.Least ?? 0;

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
    public void SetCount(BlankGap gap, int count) {
        Settle();
        if(!gaps.TryGetValue(gap, out WrittenGap found)) return;
        Assign(found, Math.Max(count, found.Least));
        Renew();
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
