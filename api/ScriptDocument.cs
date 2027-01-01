// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// A script file as something to edit. Unlike Script, which is only for scripts that are ready
// to turn into audio, this holds the whole format that docs/SCRIPT_FORMAT.md describes, and
// anything written wrongly is kept for the user to put right. Values are text, exactly as in
// the file, and are empty rather than null when the file leaves them out. Every change raises
// an event, so that a GUI can show these objects directly.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;


// EDITABLE
// Something in a document that tells the GUI when one of its properties changes.
//
public abstract class Editable: INotifyPropertyChanged {
    public event PropertyChangedEventHandler PropertyChanged;


    // SET
    // Sets the field, and tells any listeners if that changed it. The compiler fills in the
    // property's name.
    //
    protected void Set<T>(ref T field, T value, [CallerMemberName] string name = null) {
        if(EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Raise(name);
    }


    // SET TEXT
    // Does the same as Set for text, where a null value, which an empty text box can give, counts
    // as empty.
    //
    protected void SetText(ref string field, string value, [CallerMemberName] string name = null) {
        Set(ref field, value ?? "", name);
    }


    // RAISE
    // Tells any listeners that the property has changed.
    //
    protected void Raise(string name) {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}


// EDITABLE LIST
// A list that also reports changes to the things in it.
//
public class EditableList<T>: ObservableCollection<T> where T: Editable {
    // Raised when the list changes, or anything in it does.
    public event Action Changed;


    // CLEAR ITEMS
    // Empties the list. The event for this doesn't say what was removed, so it is done here.
    //
    protected override void ClearItems() {
        foreach(T item in this) item.PropertyChanged -= OnItemChanged;
        base.ClearItems();
    }


    // ON COLLECTION CHANGED
    // Starts or stops listening to the items that were added or removed.
    //
    protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e) {
        foreach(T item in e.OldItems ?? Array.Empty<T>()) item.PropertyChanged -= OnItemChanged;
        foreach(T item in e.NewItems ?? Array.Empty<T>()) item.PropertyChanged += OnItemChanged;
        base.OnCollectionChanged(e);
        Changed?.Invoke();
    }

    void OnItemChanged(object sender, PropertyChangedEventArgs e) {
        Changed?.Invoke();
    }
}


// OUTLINE ITEM
// Something to find the way around the script by: the heading of a chapter or a section, or an
// entry that has a bookmark. "Name" is what to call it in a list, and "Depth" how far to indent it
// there, from 0. The navigation pane has one for the title too, and for each section of the file,
// whose "Entry" is null.
//
public record OutlineItem(ScriptEntry Entry, string Name, int Depth) {
    // What the heading starts, or None for a bookmark or the title.
    public DivisionLevel Level { get; } = Entry?.Level ?? DivisionLevel.None;

    // The name of the section that this is the heading of, or null if it is something else.
    public string Section { get; init; }

    public bool IsTitle => Entry is null && Section is null;
    public bool IsChapter => Level == DivisionLevel.Chapter;
    public bool IsBookmark => Entry is not null && Level == DivisionLevel.None;
}


// CHAPTER FILE
// The file that a chapter is in, instead of the script's own. It stays the same one if it is given
// another path, as when the script is saved as another, so that undo can never bring back a link to
// a file of the script that this was a copy of.
//
public class ChapterFile: Editable {
    string path;

    // The blank lines around the link in the script and its place, as TextEntry has those of an
    // entry, and how many blank lines there are at the end of the chapter's own file.
    internal int? BlanksBefore { get; set; }
    internal int? BlanksAfter { get; set; }
    internal int? Place { get; set; }
    internal int BlanksAtEnd { get; init; }

    internal EntryBlanks Blanks {
        get => new(BlanksBefore, BlanksAfter, Place);
        set => (BlanksBefore, BlanksAfter, Place) = value;
    }

    // As the link in the script has it, relative to the script's folder.
    public string Path { get => path; internal set => Set(ref path, value); }

    // How the file was written, as for ScriptDocument.
    public string NewLine { get; init; } = "\n";
    public bool HasByteOrderMark { get; init; }

    // The lines of the comments that touch the link in the script, above it and below it.
    public IReadOnlyList<string> CommentsBefore { get; init; } = [];
    public IReadOnlyList<string> CommentsAfter { get; init; } = [];
}


// SCRIPT DOCUMENT
// A whole script, with the chapters that are in files of their own.
//
public class ScriptDocument: Editable {
    internal static readonly Regex BlankLines = new Regex(@"\n([ \t]*\n)+");
    static readonly Regex LineBreaks = new Regex(@"[ \t]*\n\s*");

    string title = "";
    Pronouncer pronouncer;

    // Raised when anything in the document changes.
    public event Action Changed;

    // As the first line of the file has it, so it can start with a number sign, which isn't part of
    // the title itself. CleanTitle is without that.
    public string Title { get => title; set => SetText(ref title, value); }
    public string CleanTitle => ScriptParser.CleanTitle(Title);

    // The line under the title, which is always here, although a file leaves it out if it is empty.
    // OptionsList has only this in it, so that it can be shown as the other sections are. The
    // others are the same for the lines under the headings of the Voices and Sounds sections.
    public OptionsEntry Options { get; } = new();
    public EditableList<OptionsEntry> OptionsList { get; } = new();
    public VoiceOptionsEntry VoiceOptions { get; } = new();
    public EditableList<OptionsEntry> VoiceOptionsList { get; } = new();
    public SoundOptionsEntry SoundOptions { get; } = new();
    public EditableList<OptionsEntry> SoundOptionsList { get; } = new();

    public EditableList<MetadataEntry> Metadata { get; } = new();
    public EditableList<VoiceEntry> Voices { get; } = new();
    public EditableList<SoundEntry> Sounds { get; } = new();
    public EditableList<PronunciationEntry> Pronunciations { get; } = new();
    public EditableList<ScriptEntry> Entries { get; } = new();

    // All the entries, in the order that they are shown.
    public List<TextEntry> Page => [
        .. OptionsList, .. Metadata, .. VoiceOptionsList, .. Voices, .. SoundOptionsList, .. Sounds,
        .. Pronunciations, .. Entries,
    ];

    // What finds the words that Pronunciations has, and replaces them. It is only made again when
    // those change.
    public Pronouncer Pronouncer => pronouncer ??= new Pronouncer(
        Pronunciations.Where(entry => entry.Unrecognized.Trim() == "")
                      .Select(entry => entry.Pronunciation));

    // The headings and the entries with a bookmark, in order. A section is in the chapter before
    // it, if there is one, and a bookmark in whatever was last started. The headings have their
    // numbers in their names.
    public IReadOnlyList<OutlineItem> Outline {
        get {
            var items = new List<OutlineItem>();
            var divisions = new DivisionCounter(Title);
            int section = 0, bookmark = 0;
            foreach(ScriptEntry entry in Entries) {
                string name = entry.IsDivision ? divisions.Add(entry.Level, entry.Title)
                                               : entry.BookmarkName.Trim();
                if(name == "") name = entry.Summary;
                if(entry.Level == DivisionLevel.Chapter) {
                    section = bookmark = 1;
                    items.Add(new OutlineItem(entry, name, 0));
                } else if(entry.Level == DivisionLevel.Section) {
                    bookmark = section + 1;
                    items.Add(new OutlineItem(entry, name, section));
                } else if(entry.IsMarked) {
                    items.Add(new OutlineItem(entry, name, bookmark));
                }
            }
            return items;
        }
    }

    public bool HasChapters => Entries.Any(entry => entry.Level == DivisionLevel.Chapter);

    // Every file that a chapter of this has been in since it was opened, including those that only
    // undo or redo can bring back.
    public List<ChapterFile> ChapterFiles { get; } = new();

    // How the file was written, so that saving it doesn't change every line.
    public string NewLine { get; init; } = "\n";
    public bool HasByteOrderMark { get; init; }

    // The blank lines around the headings of the sections, by name, and at the end of the file.
    internal Dictionary<string, SectionSpacing> SectionBlanks { get; } =
        new(StringComparer.OrdinalIgnoreCase);
    internal int BlanksAtEnd { get; set; }

    // The headings of the sections as the file has them, which can be in any capitals, by name.
    internal Dictionary<string, string> SectionHeadings { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    // The TextEntry.Place of the next thing to be read.
    internal int NextPlace { get; set; }

    public ScriptDocument() {
        PropertyChanged += (_, _) => Changed?.Invoke();
        OptionsList.Add(Options);
        OptionsList.Changed += () => Changed?.Invoke();
        VoiceOptionsList.Add(VoiceOptions);
        VoiceOptionsList.Changed += () => Changed?.Invoke();
        SoundOptionsList.Add(SoundOptions);
        SoundOptionsList.Changed += () => Changed?.Invoke();
        Metadata.Changed += () => Changed?.Invoke();
        Voices.Changed += OnListChanged;
        Sounds.Changed += OnListChanged;
        Pronunciations.Changed += () => {
            pronouncer = null;
            Changed?.Invoke();
        };
        Entries.Changed += () => Changed?.Invoke();
    }


    // ON LIST CHANGED
    // Puts any new name of a character or sound into the text of the entries that use it.
    //
    void OnListChanged() {
        foreach(ScriptEntry entry in Entries) entry.UpdateText();
        Changed?.Invoke();
    }


    // HEADING OF
    // Returns the heading of the section with this name, in the capitals that the file has.
    //
    public string HeadingOf(string section) => SectionHeadings.GetValueOrDefault(section, section);


    // SET HEADING
    // Changes the capitals of the heading of a section. Returns false, and changes nothing, if the
    // text has any other letters, as it wouldn't be the heading any more.
    //
    public bool SetHeading(string section, string text) {
        text = (text ?? "").Trim();
        if(!text.Equals(section, StringComparison.OrdinalIgnoreCase)) return false;
        if(text == HeadingOf(section)) return true;
        SectionHeadings[section] = text;
        Raise(nameof(SectionHeadings));
        return true;
    }


    // ADD MISSING
    // Lists the characters and sounds that the entries name but the document doesn't list. This
    // isn't done as an entry is typed, or it would list every half-typed name. A sound that is in a
    // cue is never listed, even if that cue has gone, as it could come back.
    //
    public void AddMissing() {
        foreach(ScriptEntry entry in Entries.Where(entry => !entry.IsUnfinished).ToList()) {
            if(entry.Speaker is not null && !Voices.Contains(entry.Speaker)) {
                VoiceEntry listed = FindVoice(entry.Speaker.Name);
                if(listed is null) Voices.Add(entry.Speaker);
                entry.Speaker = listed ?? entry.Speaker;
            }
            if(entry.Cue is SoundCue { IsPause: false, IsInline: false } cue &&
               cue.Sound.Name != "" && !Sounds.Contains(cue.Sound) &&
               FindInline(cue.Sound) is null) {
                SoundEntry listed = FindSound(cue.Sound.Name);
                if(listed is null && !cue.Sound.IsRecipe) Sounds.Add(cue.Sound);
                cue.Sound = listed ?? cue.Sound;
            }
        }
    }


    // FIND VOICE
    // The name can be in upper or lower case. Returns the first character that has it, or null.
    //
    public VoiceEntry FindVoice(string name) {
        return Voices.FirstOrDefault(
            voice => voice.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }


    // FIND SOUND
    // The name can be in upper or lower case. Returns the first sound that has it, or null. It can
    // be in a cue instead of the list.
    //
    public SoundEntry FindSound(string name) {
        return Sounds.Concat(InlineSounds.Where(sound => sound.Name != "")).FirstOrDefault(
            sound => sound.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    // The sounds that are in the cues that start them, and not in the list.
    public IEnumerable<SoundEntry> InlineSounds =>
        Entries.Where(entry => entry.Cue is { IsInline: true }).Select(entry => entry.Cue.Sound);


    // FIND INLINE
    // Returns the entry whose cue has the sound in it, or null if none has.
    //
    public ScriptEntry FindInline(SoundEntry sound) {
        return Entries.FirstOrDefault(
            entry => entry.Cue is { IsInline: true } cue && cue.Sound == sound);
    }


    // ON INLINE CHANGED
    // Puts any new name of a sound that is in the cue of an entry into the text of the others that
    // use it.
    //
    internal void OnInlineChanged(SoundEntry sound) {
        foreach(ScriptEntry entry in Entries) {
            if(entry.Cue is { IsInline: false } cue && cue.Sound == sound) entry.UpdateText();
        }
    }


    // SUGGEST SOUND NAME
    // Returns a name for a sound that has none, that isn't taken: what it synthesizes, such as
    // harp, with a number after it if that is needed.
    //
    public string SuggestSoundName(SoundEntry sound) {
        string name = SynthRecipe.IsRecipe(sound.Path) && !SoundSampler.IsTbd(sound.Path)
            ? SynthRecipe.TryParse(sound.Path, out _)?.Name ?? "sound" : "sound";
        if(FindSound(name) is null) return name;
        int number = 2;
        while(FindSound($"{name} {number}") is not null) number++;
        return $"{name} {number}";
    }


    // NAME SOUND
    // Moves the sound that is in the entry's cue to the end of the list, with this name, so that it
    // can be used anywhere. The cue keeps its options, and refers to it by name, so nothing that is
    // heard changes. The comments among the lines of its recipe go with it.
    //
    public SoundEntry NameSound(ScriptEntry entry, string name) {
        SoundCue cue = entry.Cue;
        SoundEntry sound = cue.Sound;
        int last = entry.Content.Split('\n').Length;
        List<CommentLine> among =
            entry.AttachedComments.Where(line => line.Before > 0 && line.Before < last).ToList();
        List<CommentLine> around = entry.AttachedComments.Except(among).ToList();
        sound.Name = name.Trim();
        sound.Text = ScriptComments.Weave(sound.Text, among);
        Sounds.Add(sound);
        cue.IsInline = false;
        if(among.Count > 0) entry.Text = ScriptComments.Weave(entry.Content, around);
        return sound;
    }


    // LIST OF
    // Returns the list that the entry belongs in, whether or not it is there.
    //
    public IList ListOf(TextEntry entry) {
        return entry switch {
            VoiceOptionsEntry  => VoiceOptionsList,
            SoundOptionsEntry  => SoundOptionsList,
            OptionsEntry       => OptionsList,
            MetadataEntry      => Metadata,
            VoiceEntry         => Voices,
            SoundEntry         => Sounds,
            PronunciationEntry => Pronunciations,
            _                  => Entries,
        };
    }


    // NEW COMMENT LIKE
    // Returns a new entry with the text, of the kind that the list with "entry" has.
    //
    internal TextEntry NewCommentLike(TextEntry entry, string text) {
        TextEntry comment = entry switch {
            VoiceOptionsEntry   => new VoiceOptionsEntry(),
            SoundOptionsEntry   => new SoundOptionsEntry(),
            OptionsEntry        => new OptionsEntry(),
            MetadataEntry       => new MetadataEntry(),
            VoiceEntry          => new VoiceEntry(),
            SoundEntry          => new SoundEntry(),
            PronunciationEntry  => new PronunciationEntry(),
            _                   => new ScriptEntry(this, ""),
        };
        comment.Text = text;
        return comment;
    }

    // Adds an entry with no text yet, under the other and in the same list.
    public TextEntry AddEmptyAfter(TextEntry entry) {
        IList list = ListOf(entry);
        TextEntry empty = NewCommentLike(entry, "");
        list.Insert(list.IndexOf(entry) + 1, empty);
        return empty;
    }

    internal bool IsFixedOptions(TextEntry entry) =>
        entry == Options || entry == VoiceOptions || entry == SoundOptions;


    // DELETE COMMENT
    // Takes one comment out of the entry, and the entry too if nothing else was in it.
    //
    public void DeleteComment(TextEntry entry, CommentText comment) {
        string kept = comment.Without(entry);
        if(kept == "" && !IsFixedOptions(entry)) ListOf(entry).Remove(entry);
        else entry.Text = kept;
    }


    // WRAP COMMENTS
    // Moves the line breaks of every // comment to where "fits" says that a whole line is full,
    // except in recipes. Returns how many comments changed, and how many were left alone because
    // they look like script that is turned off, or depend on their layout.
    //
    public (int Changed, int Skipped) WrapComments(Func<TextEntry, string, bool> fits) {
        int changed = 0, skipped = 0;
        foreach(TextEntry entry in Page) {
            if(entry.AttachedComments.Count == 0) continue;
            string text = entry.Text;
            string content = ScriptComments.Mask(text);
            var recipe = RecipeSource.Find(entry);
            bool isSoundNote = entry is SoundEntry && !entry.IsComment;
            foreach(CommentText comment in CommentText.Find(text).AsEnumerable().Reverse()) {
                if(comment.IsBlock || recipe is (int start, int end) &&
                   comment.Start > start && comment.End <= end) continue;
                string original = text[comment.Start..comment.End];
                // Disabled script inside an entry can be indistinguishable from prose.
                bool isInside = !content.AsSpan(0, comment.Start).Trim().IsEmpty &&
                                !content.AsSpan(comment.End).Trim().IsEmpty;
                if(isInside || !CommentText.CanWrapAutomatically(original, this, isSoundNote)) {
                    skipped++;
                    continue;
                }
                string wrapped = CommentText.Rewrap(original, line => fits(entry, line));
                if(wrapped == original) continue;
                text = text[..comment.Start] + wrapped + text[comment.End..];
                changed++;
            }
            entry.Text = text;
        }
        return (changed, skipped);
    }


    // ENDS OF
    // Returns what finds the places in the entry's text where the file format would end it. A
    // comment in the script can have several lines, as a dialog can.
    //
    static Regex EndsOf(TextEntry entry) {
        return entry is ScriptEntry { IsDialog: true } or ScriptEntry { IsComment: true }
            ? BlankLines : LineBreaks;
    }


    // FIND BLOCK ENDS
    // Returns the new lines in the text of a dialog that a cue or a heading comes straight after,
    // or that come straight after one, as when several blocks are pasted.
    //
    static IEnumerable<(int Index, int Length)> FindBlockEnds(string text) {
        string[] lines = text.Split('\n');
        bool[] isComment =
            ScriptComments.Mark(lines, ScriptComments.Find(lines, 0, isEntry: true));
        HashSet<int> starts = ScriptBlocks.FindStarts(
            lines.Select(line => line.Trim()).ToList(), isComment).ToHashSet();
        int end = -1;
        for(int i = 1; i < lines.Length; i++) {
            end += lines[i - 1].Length + 1;
            if(starts.Contains(i) && lines[i - 1].Trim() != "") yield return (end, 1);
        }
    }


    // CAN SPLIT
    // Returns whether Split would divide the entry. A line of options is only ever one.
    //
    public static bool CanSplit(TextEntry entry) {
        return entry is not OptionsEntry && entry.Text.Contains('\n') &&
               FindPieces(entry).Count > 1;
    }


    // FIND PIECES
    // Returns the pieces that Split divides the entry into, with where each starts in its text. A
    // /* */ is never divided, nor is a sound that is synthesized, before its ]. Where every new
    // line ends an entry, comments that touch one are kept with it: with the one below, if there is
    // one, or else with the one above.
    //
    static List<(string Text, int Start)> FindPieces(TextEntry entry) {
        string text = entry.Text;
        var blocks = new List<(int Start, int End)>();
        bool isInline = entry is ScriptEntry { Cue.IsInline: true };
        if(entry is SoundEntry || isInline || ScriptComments.HasAny(text)) {
            string[] lines = text.Split('\n');
            int[] starts = new int[lines.Length];
            for(int i = 1; i < lines.Length; i++) {
                starts[i] = starts[i - 1] + lines[i - 1].Length + 1;
            }
            void AddBlock(int first, int last) {
                blocks.Add((starts[first], starts[last] + lines[last].Length));
            }
            List<CommentSpan> spans = ScriptComments.Find(lines, 0, isEntry: true);
            foreach(CommentSpan span in spans.Where(span => span.IsBlock)) {
                AddBlock(span.First, span.Last);
            }
            bool[] isComment = ScriptComments.Mark(lines, spans);
            for(int i = 0; (entry is SoundEntry || isInline) && i < lines.Length; i++) {
                if(isComment[i]) continue;
                int last = isInline ? InlineSound.FindLast(lines, isComment, i, true)
                                    : SynthRecipe.FindLast(lines, isComment, i, isEntry: true);
                if(last > i) AddBlock(i, last);
                i = last;
            }
        }
        var pieces = new List<(string Text, int Start)>();
        int start = 0;
        IEnumerable<(int Index, int Length)> ends =
            EndsOf(entry).Matches(text).Select(match => (match.Index, match.Length));
        if(entry is ScriptEntry { IsDialog: true }) {
            ends = ends.Concat(FindBlockEnds(text)).OrderBy(end => end.Index);
        }
        foreach((int index, int length) in ends) {
            int newLine = text.IndexOf('\n', index);
            if(blocks.Exists(block => newLine >= block.Start && newLine < block.End)) continue;
            // The line under a comment is for what that is about, until another is started.
            if(entry.IsComment && text.LastIndexOf('\n') == newLine &&
               CommentTyping.IsUnderComment(entry, text.Length) && text[newLine..].Trim() == "") {
                continue;
            }
            pieces.Add((text[start..index], start));
            start = index + length;
        }
        pieces.Add((text[start..], start));
        if(pieces.Count == 1 || EndsOf(entry) == BlankLines) return pieces;

        // The lists, cues and headings. A comment that is joined to another piece takes the text
        // between them with it, so that every piece is still a part of the text.
        int EndOf(int i) => pieces[i].Start + pieces[i].Text.Length;
        bool Touch(int first, int second) {
            return text[EndOf(first)..pieces[second].Start].Count(c => c == '\n') == 1;
        }
        bool IsContent(int i) {
            return pieces[i].Text.Trim() != "" && !ScriptComments.IsComment(pieces[i].Text);
        }
        var joined = new List<(string Text, int Start)>();
        for(int i = 0; i < pieces.Count; i++) {
            if(!ScriptComments.IsComment(pieces[i].Text)) {
                joined.Add(pieces[i]);
                continue;
            }
            int last = i;
            while(last + 1 < pieces.Count && ScriptComments.IsComment(pieces[last + 1].Text) &&
                  Touch(last, last + 1)) {
                last++;
            }
            int first = i, end = last;
            if(last + 1 < pieces.Count && IsContent(last + 1) && Touch(last, last + 1)) {
                end = last + 1;
            } else if(i > 0 && IsContent(i - 1) && Touch(i - 1, i) &&
                      joined[^1].Start + joined[^1].Text.Length == EndOf(i - 1)) {
                first = i - 1;
            }
            int from = pieces[first].Start, to = EndOf(end);
            if(first < i) {
                // What is above may have taken comments from above it already.
                from = joined[^1].Start;
                joined.RemoveAt(joined.Count - 1);
            }
            joined.Add((text[from..to], from));
            i = end;
        }
        return joined;
    }


    // SPLIT
    // Divides "entry" where the file format would, if its text has got that far: at a blank line, a
    // cue or a heading after a dialog, at a blank line after a comment, or at any new line after a
    // cue or a heading, or in the lists, but never in a /* */ or a [ ] with a sound, nor between a
    // comment and what it touches there. "entry" itself becomes the piece that FindKept returns, so
    // that whatever uses a character or sound still does. A dialog that is split off with words but
    // no character's name is given the name of the dialog before it, in front of its first line
    // that isn't a comment, and its settings, unless "addsNames" is false. Returns the entries it
    // became, in order, where each one started in its text, and how much was added in front of it.
    //
    public IReadOnlyList<(TextEntry Entry, int Start, int Added)> Split(TextEntry entry,
                                                                        bool addsNames = true) {
        List<(string Text, int Start)> pieces = FindPieces(entry);
        if(pieces.Count == 1) return [(entry, 0, 0)];

        IList list = ListOf(entry);
        int index = list.IndexOf(entry);
        int kept = FindKept(entry, pieces);
        var entries = new List<(TextEntry Entry, int Start, int Added)>();
        ScriptEntry before = null;
        bool isNext = false; // whether there is nothing between that dialog and this piece
        for(int i = 0; i < pieces.Count; i++) {
            TextEntry piece = i == kept ? entry : entry switch {
                MetadataEntry      => new MetadataEntry(),
                VoiceEntry         => new VoiceEntry(),
                SoundEntry         => new SoundEntry(),
                PronunciationEntry => new PronunciationEntry(),
                _                  => new ScriptEntry(this, ""),
            };
            piece.Text = pieces[i].Text;
            int added = 0;
            if(piece is ScriptEntry { IsDialog: true } dialog && dialog.Content.Trim() != "") {
                if(dialog.Speaker is null && before?.Speaker is VoiceEntry speaker && addsNames) {
                    string name = speaker.Name + ": ";
                    string masked = ScriptComments.Mask(dialog.Text);
                    int at = masked.Length - masked.TrimStart().Length;
                    dialog.Text = dialog.Text.Insert(at, name);
                    added = name.Length + CopySettings(before, dialog, isNext);
                }
                before = dialog;
                isNext = true;
            } else if(piece is ScriptEntry { IsComment: false } && piece.Text.Trim() != "") {
                isNext = false;
            }
            if(i != kept) list.Insert(index + i, piece);
            entries.Add((piece, pieces[i].Start, added));
        }
        return entries;
    }


    // FIND KEPT
    // Returns the index of the piece that goes on being the entry that is split, which is what the
    // cues of a sound, the dialogs of a character and the file of a chapter belong to. So it is
    // never a comment if there is anything else, nor, for a character or a sound, a line without a
    // colon, or that starts with what is left of the mark of a comment, if there is another.
    //
    static int FindKept(TextEntry entry, List<(string Text, int Start)> pieces) {
        bool IsContent((string Text, int) piece) {
            return piece.Text.Trim() != "" && !ScriptComments.IsComment(piece.Text);
        }
        int kept = entry is VoiceEntry or SoundEntry
            ? pieces.FindIndex(piece => IsContent(piece) &&
                                        ScriptComments.Mask(piece.Text).Contains(':') &&
                                        ScriptComments.Mask(piece.Text).Trim()[0] != '/')
            : -1;
        if(kept < 0) kept = pieces.FindIndex(IsContent);
        if(kept < 0) kept = pieces.FindIndex(piece => piece.Text.Trim() != "");
        return Math.Max(0, kept);
    }


    // COPY SETTINGS
    // Has "second", a dialog that was the end of "first", sound as it did there. It gets the
    // settings of "first" that it doesn't have, and the mood that its words were in. If "isNext" is
    // true, it also takes over the pause, which is about what comes after both. The delay, the take
    // and the bookmark stay where they are. Returns how much longer its text is in front of its
    // words.
    //
    static int CopySettings(ScriptEntry first, ScriptEntry second, bool isNext) {
        string text = second.Text;
        string mood = MoodAfter(first);
        if(second.Mood.Trim() == "") {
            second.Mood = mood;
        } else if(IsSoundTag(second.Mood) && second.TakesMoods) {
            // A vocal sound at the very start would take the mood's place.
            if(mood == "") mood = second.Speaker.Mood.Trim();
            if(mood != "") {
                string words = $"[{second.Mood.Trim()}] {second.Words}";
                second.Mood = mood;
                second.Words = words;
            }
        }
        if(second.Speed.Trim() == "") second.Speed = first.Speed;
        if(second.Tempo.Trim() == "") second.Tempo = first.Tempo;
        if(second.Pitch.Trim() == "") second.Pitch = first.Pitch;
        if(second.Pan.Trim() == "") second.Pan = first.Pan;
        if(second.Effect.Trim() == "") second.Effect = first.Effect;
        if(second.Volume.Trim() == "") second.Volume = first.Volume;
        if(second.Language.Trim() == "") second.Language = first.Language;
        if(isNext && second.Pause.Trim() == "" && first.Pause.Trim() != "") {
            second.Pause = first.Pause;
            first.Pause = "";
        }
        // Writing the settings also takes away any blanks at the end.
        return second.Text == text ? 0
            : Math.Max(0, second.Text.Length - text.TrimEnd().Length);
    }


    // MOOD AFTER
    // Returns the mood that a dialog has got to at its end: the last among its words, or else the
    // one it starts with. A vocal sound isn't one, as it is over by then. It is empty if there is
    // none, or only the character's own.
    //
    static string MoodAfter(ScriptEntry entry) {
        return ScriptParser.Direction.Matches(ScriptComments.Mask(entry.Words))
            .Select(match => match.Groups["text"].Value).Prepend(entry.Mood)
            .Select(mood => string.Join(' ', mood.Split(
                (char[])null, StringSplitOptions.RemoveEmptyEntries)))
            .LastOrDefault(mood => ScriptParser.IsOnlyMood(mood) && !IsSoundTag(mood), "");
    }

    static bool IsSoundTag(string mood) =>
        ScriptParser.SoundTags.Contains(mood.Trim(), StringComparer.OrdinalIgnoreCase);


    // DROP SHARED SETTINGS
    // Does the opposite of what Split does with the settings, just before "second" is joined to the
    // end of "first". If both are the same character's dialogs with the same settings, "second"
    // loses its own, along with its take, and the mood if "first" has got to that already. Its
    // pause becomes that of "first". If a setting is different, nothing changes, as only the user
    // can say which is right.
    //
    public static void DropSharedSettings(TextEntry first, TextEntry second) {
        if(!HaveSameSpeaker(first, second)) return;
        (ScriptEntry a, ScriptEntry b) = ((ScriptEntry)first, (ScriptEntry)second);
        static string[] Read(ScriptEntry entry) => new[] {
            entry.Speed, entry.Tempo, entry.Pitch, entry.Pan, entry.Effect, entry.Volume,
            entry.Language,
        }.Select(setting => setting.Trim()).ToArray();
        if(!Read(a).SequenceEqual(Read(b), StringComparer.OrdinalIgnoreCase)) return;

        string mood = MoodAfter(a);
        if(mood == "") mood = a.Speaker.Mood.Trim();
        if(mood.Equals(b.Mood.Trim(), StringComparison.OrdinalIgnoreCase) ||
           mood == "" && ScriptParser.IsNoMood(b.Mood)) {
            b.Mood = "";
        }
        b.Speed = b.Tempo = b.Pitch = b.Pan = b.Effect = b.Volume = b.Language = b.Take = "";
        if(b.Pause.Trim() != "") {
            a.Pause = b.Pause;
            b.Pause = "";
        }
    }

    static bool HaveSameSpeaker(TextEntry first, TextEntry second) {
        return first is ScriptEntry { IsDialog: true, Speaker: not null } a &&
               second is ScriptEntry { IsDialog: true, Speaker: not null } b &&
               b.Speaker.Name.Equals(a.Speaker.Name, StringComparison.OrdinalIgnoreCase);
    }


    // TEXT TO JOIN
    // Returns the text of "second" to add to the end of "first": without the character's name if
    // both are the same character's dialogs, as Split gives them. Its comments stay as they are.
    //
    public static string TextToJoin(TextEntry first, TextEntry second) {
        string text = second.Text;
        if(!HaveSameSpeaker(first, second)) return text;
        int colon = ScriptComments.Mask(text).IndexOf(':');
        int line = text.LastIndexOf('\n', colon) + 1;
        return text[..line] + text[(colon + 1)..].TrimStart();
    }


    // TOGGLE COMMENT
    // Makes the entry a comment, with // in front of each of its lines, or, if it is only a comment
    // already, takes one level of comments off it. A /* */ that had blank lines in it becomes
    // entries of its own, as the format divides it, without names that it didn't have. Returns the
    // entries that it became, in order, which start with the same one.
    //
    public IReadOnlyList<TextEntry> ToggleComment(TextEntry entry) {
        if(!entry.IsComment) {
            entry.Text = ScriptComments.CommentOut(entry.Text);
            return [entry];
        }
        entry.Text = ScriptComments.Uncomment(entry.Text);
        if(!CanSplit(entry)) return [entry];
        return Split(entry, addsNames: false).Select(piece => piece.Entry).ToList();
    }


    // UNCOMMENT
    // Does the same for one comment of an entry that is only comments, and leaves the others in
    // entries of their own. Does nothing to one that is part of something else.
    //
    public IReadOnlyList<TextEntry> Uncomment(TextEntry entry, CommentText comment) {
        if(!entry.IsComment) return [entry];
        var gaps = new BlankLines(this);
        if(comment.Start > 0) {
            (entry, _) = gaps.SetAround(entry, comment, above: true, 1);
            comment = CommentText.Find(entry.Text)[0];
        }
        if(comment.End + 1 < entry.Text.Length) {
            (entry, _) = gaps.SetAround(entry, comment, above: false, 1);
        }
        return ToggleComment(entry);
    }


    // JOIN COMMENT
    // Attaches a comment that stands alone to what is next to it, or two such comments to each
    // other, on lines of their own. "first" comes just before "second". The one that isn't a
    // comment stays, so that whatever uses it still does. Returns the one that stays, with the
    // position in its text where "second" starts, or null if neither is a comment, or they have to
    // stay apart: a /* that isn't closed would take in the other, a line of options is never typed
    // around, and what touches a chapter in a file could be in either file.
    //
    public (TextEntry Entry, int Position)? JoinComment(TextEntry first, TextEntry second) {
        if(!CanJoinComment(first, second)) return null;
        string start = first.Text.TrimEnd('\n') + "\n", joined = start + second.Text;
        (TextEntry kept, TextEntry gone) = first.IsComment && !second.IsComment
            ? (second, first) : (first, second);
        ListOf(gone).Remove(gone);
        kept.Text = joined;
        return (kept, start.Length);
    }

    // Whether JoinComment would.
    internal bool CanJoinComment(TextEntry first, TextEntry second) {
        if(first is null || second is null || !first.IsComment && !second.IsComment ||
           global::BlankLines.SectionOf(first) != global::BlankLines.SectionOf(second)) {
            return false;
        }
        bool StaysApart(TextEntry entry) {
            return IsFixedOptions(entry) || entry is ScriptEntry { IsLinked: true } ||
                   entry.Text.Trim() == "" ||
                   CommentText.Find(entry.Text).Exists(comment => !comment.IsClosed);
        }
        return !StaysApart(first) && !StaysApart(second) &&
               (first is not OptionsEntry && second is not OptionsEntry ||
                first.IsComment && second.IsComment || first is OptionsEntry && first.IsComment);
    }


    // START CUE
    // Adds a sound cue, with only an opening brace in it, before or after the entry, depending on
    // whether "position" is at the start or the end of its text. Returns the cue, or null if there
    // are words on both sides, because a cue can't go inside a dialog. It is also null for a
    // heading, as a title can have braces in it, and inside a recipe, which can have them too, and
    // where the entry itself becomes the cue, under its comment.
    //
    public ScriptEntry StartCue(ScriptEntry entry, int position) {
        if(entry.IsDivision || ScriptComments.IsInComment(entry.Text, position) ||
           CommentTyping.IsUnderComment(entry, position)) {
            return null;
        }
        bool isBefore = entry.Text[..position].Trim() == "";
        if(!isBefore && entry is { Cue.IsInline: true, IsUnfinished: true }) return null;
        if(!isBefore && entry.Text[position..].Trim() != "") return null;

        var cue = new ScriptEntry(this, "{");
        Entries.Insert(Entries.IndexOf(entry) + (isBefore ? 0 : 1), cue);
        // This leaves out the new line that the brace was typed on.
        if(!isBefore) entry.Text = entry.Text.TrimEnd();
        return cue;
    }


    // STARTS DIVISION
    // Returns whether a space that is typed at "position" in the entry's text makes a heading of
    // the signs in front of it, for StartDivision to do. They have to be all that is on the line so
    // far, or all that a character says. An entry that is already a heading needs nothing done.
    //
    public static bool StartsDivision(ScriptEntry entry, int position) {
        if(entry.IsDivision || ScriptComments.IsInComment(entry.Text, position) ||
           CommentTyping.IsUnderComment(entry, position)) {
            return false;
        }
        string before = entry.Text[..position];
        return ScriptParser.IsSigns(before[(before.LastIndexOf('\n') + 1)..]) ||
               HasOnlySigns(entry, position);
    }

    static bool HasOnlySigns(ScriptEntry entry, int position) {
        return entry.Speaker is not null && ScriptParser.IsSigns(entry.Words) &&
               entry.Text[position..].Trim() == "" && entry.Text[..position].Contains(':');
    }


    // START DIVISION
    // Makes that heading, without a title yet. What is before and after the signs stays in entries
    // of its own, with the same speaker. A dialog with only the signs as its words becomes the
    // heading, as nobody says them. Returns the heading.
    //
    public ScriptEntry StartDivision(ScriptEntry entry, int position) {
        if(HasOnlySigns(entry, position)) {
            entry.Text = entry.Words.Trim() + " ";
            return entry;
        }
        string text = entry.Text;
        int start = text[..position].LastIndexOf('\n') + 1;
        string line = text[start..position].Trim(), after = text[position..].Trim();
        var division = new ScriptEntry(this, line + " ");
        string before = text[..start].TrimEnd();
        int index = Entries.IndexOf(entry);
        if(before.Trim() == "") {
            Entries.Insert(index, division);
            entry.Text = after;
            return division;
        }
        VoiceEntry speaker = entry.Speaker;
        entry.Text = before;
        Entries.Insert(index + 1, division);
        if(after != "") {
            var rest = new ScriptEntry(this, after);
            if(rest.IsDialog && rest.Speaker is null && speaker is not null) {
                rest.Text = $"{speaker.Name}: {after}";
            }
            Entries.Insert(index + 2, rest);
        }
        return division;
    }


    // MAKE TITLE
    // Returns a title for a new heading, with a sign for its number, to be typed over.
    //
    public static string MakeTitle(DivisionLevel level) => $"{level} #";


    // CHAPTER OF
    // Returns the heading of the chapter that the entry is in, which can be itself, or null if it
    // is before the first.
    //
    public ScriptEntry ChapterOf(ScriptEntry entry) {
        int index = Entries.IndexOf(entry);
        while(index >= 0 && !Entries[index].StartsChapter) index--;
        return index < 0 ? null : Entries[index];
    }


    // FIND CHAPTER
    // Returns the entries of the chapter that is in a file of its own, from its heading on, which
    // has this index. The comments after it that are in the script's own file aren't in it.
    //
    public IReadOnlyList<ScriptEntry> FindChapter(int index) {
        int end = index + 1;
        while(end < Entries.Count && !Entries[end].StartsChapter) end++;
        while(end > index + 1 && Entries[end - 1] is { IsInScript: true, IsComment: true }) end--;
        return Entries.Skip(index).Take(end - index).ToList();
    }


    // FIND PLAYING
    // Returns the last cue of each sound that can still be playing under the script where it gets
    // to "place", in the order of the script. Those that are endless certainly are. Whether any
    // others are depends on how long everything takes. A sound that a ramp is stopping doesn't
    // count.
    //
    public IReadOnlyList<ScriptEntry> FindPlaying(ScriptEntry place) {
        var playing = new List<ScriptEntry>();
        foreach(ScriptEntry entry in Entries.TakeWhile(entry => entry != place)) {
            if(entry.Cue is not { IsPause: false } cue) continue;
            int last = playing.FindIndex(other => other.Cue.Sound == cue.Sound);
            // To wait for an endless one is a mistake, and doesn't stop it.
            if(cue.Wait && last >= 0 && playing[last].Cue.IsEndless) continue;
            if(last >= 0) playing.RemoveAt(last);
            // A loop of no length only sets the volume, and ends there if nothing carries it on.
            bool isMoment = cue.Loop && SoundSampler.ReadNumber(cue.LoopSeconds) == 0;
            if(cue.PlaysSound && cue.Under && !isMoment) playing.Add(entry);
        }
        return playing;
    }


    // CAN LINK TO FILE
    // Returns whether the chapter can be replaced by one in a file, because there is nothing in it
    // yet. Blank entries don't count, but comments do.
    //
    public bool CanLinkToFile(ScriptEntry heading) {
        int index = Entries.IndexOf(heading);
        return index >= 0 && heading.CanMoveToFile && heading.AttachedComments.Count == 0 &&
               Entries.Skip(index + 1).TakeWhile(entry => !entry.StartsChapter)
                      .All(entry => entry.Text.Trim() == "");
    }


    // LINK TO FILE
    // Replaces the chapter that "heading" starts, which CanLinkToFile, with "chapter", which has no
    // mistakes. "link" is the path of its file from the script's folder. Returns its heading.
    //
    public ScriptEntry LinkToFile(ScriptEntry heading, string link, ChapterText chapter) {
        int next = Entries.IndexOf(heading) + 1;
        while(next < Entries.Count && !Entries[next].StartsChapter) Entries.RemoveAt(next);
        heading.Text = $"## [{link}]";
        return ScriptDocumentFile.LoadChapter(this, heading, chapter);
    }


    // MOVE TO FILE
    // Puts the chapter that "heading" starts in a file of its own, once the script is saved. "path"
    // is relative to the script's folder. It goes on to the next chapter.
    //
    public void MoveToFile(ScriptEntry heading, string path) {
        var file = new ChapterFile {
            Path = path,
            NewLine = NewLine,
            HasByteOrderMark = HasByteOrderMark,
        };
        ChapterFiles.Add(file);
        heading.File = file;
    }


    // COUNT DIVISIONS
    // Returns a counter that has got to the entry, for what that refers to.
    //
    public DivisionCounter CountDivisions(ScriptEntry entry) {
        var divisions = new DivisionCounter(Title);
        foreach(ScriptEntry before in Entries) {
            if(before == entry) break;
            if(before.IsDivision) divisions.Add(before.Level, before.Title);
        }
        return divisions;
    }


    // IS USED
    // Returns whether the entry is a character who speaks in the script, or a sound that it cues.
    //
    public bool IsUsed(TextEntry entry) {
        return Entries.Any(e => e.Speaker == entry || e.Cue?.Sound == entry);
    }


    // FIND CUES
    // Returns the cues of the sound, those that stop it or wait for it too.
    //
    public IReadOnlyList<ScriptEntry> FindCues(SoundEntry sound) {
        return Entries.Where(entry => entry.Cue?.Sound == sound).ToList();
    }


    // DELETE SOUND
    // Deletes the sound and all of its cues, wherever they are. The dialogs stay exactly as they
    // are, even two that a cue was between, because joining them would need new speech. Returns
    // what RestoreSound needs.
    //
    public DeletedSound DeleteSound(SoundEntry sound) {
        var deleted = new DeletedSound(sound, Sounds.IndexOf(sound), FindCues(sound),
                                       Entries.ToList());
        foreach(ScriptEntry cue in deleted.Cues) Entries.Remove(cue);
        Sounds.Remove(sound);
        return deleted;
    }


    // RESTORE SOUND
    // Brings back the sound and its cues, whatever has changed since. Each cue goes after the entry
    // that it was after, or the nearest one before that which is still there, or else to the start.
    //
    public void RestoreSound(DeletedSound deleted) {
        if(!Sounds.Contains(deleted.Sound)) {
            Sounds.Insert(Math.Clamp(deleted.Index, 0, Sounds.Count), deleted.Sound);
        }
        // The first cues are back by the time that others look for them.
        foreach(ScriptEntry cue in deleted.Cues.Where(cue => !Entries.Contains(cue))) {
            ScriptEntry before = deleted.Order.TakeWhile(entry => entry != cue)
                                              .LastOrDefault(Entries.Contains);
            cue.UpdateText();
            Entries.Insert(before is null ? 0 : Entries.IndexOf(before) + 1, cue);
        }
    }


    // ADD VOICE
    // Adds a character with a name that isn't taken and a default voice.
    //
    public VoiceEntry AddVoice() {
        var voice = new VoiceEntry { Name = SuggestVoiceName() };
        Voices.Add(voice);
        VoiceDefaults.Apply(this);
        return voice;
    }


    // SUGGEST VOICE NAME
    // Returns a name for a new character, that isn't taken.
    //
    public string SuggestVoiceName() {
        return Voices.Count == 0 ? "Narrator"
                                 : UnusedName("Character", Voices.Select(v => v.Name));
    }


    // ADD SOUND
    // Adds a sound with a name that isn't taken, and no file yet.
    //
    public SoundEntry AddSound() {
        var sound = new SoundEntry { Name = UnusedName("sound", Sounds.Select(s => s.Name)) };
        Sounds.Add(sound);
        return sound;
    }


    // ADD METADATA
    // Adds an empty line of metadata, for the field to be chosen from the list of them.
    //
    public MetadataEntry AddMetadata() {
        var entry = new MetadataEntry();
        Metadata.Add(entry);
        return entry;
    }


    // FIND BOOK METADATA
    // Leaves out the fields that have a mistake. The path of the cover is relative to "folder", as
    // for BookMetadata.DescribeMistake.
    //
    public BookMetadata FindBookMetadata(string folder) {
        return BookMetadata.From(Metadata.Select(entry => (entry.Field, entry.Value)), folder);
    }


    // ADD PRONUNCIATION
    // Adds a pronunciation of the word, or if that is null, of a word that is only there to be
    // typed over. It doesn't say how it is pronounced yet.
    //
    public PronunciationEntry AddPronunciation(string word = null) {
        var entry = new PronunciationEntry {
            Word = word ?? UnusedName("word", Pronunciations.Select(p => p.Word)),
        };
        Pronunciations.Add(entry);
        return entry;
    }


    // UNUSED NAME
    // Returns "start" followed by the lowest number that makes a name that isn't taken.
    //
    internal static string UnusedName(string start, IEnumerable<string> taken) {
        var names = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
        int number = 1;
        while(names.Contains($"{start} {number}")) number++;
        return $"{start} {number}";
    }
}


// TEXT ENTRY
// One entry of any section. It can be changed as text, exactly as it is in the file, or through
// the settings that are in that text. Changing either one changes the other. Unrecognized holds
// any options that aren't in the format, so that they aren't lost.
//
public abstract class TextEntry: Editable {
    string text = "", unrecognized = "";

    // What the settings were last written as. Text can be laid out differently from this, so it
    // is only replaced when this changes.
    string written = "";
    bool isReading;

    // The comments in Text, which the settings know nothing about, and where they are among the
    // other lines, so that writing the settings again puts them back where they were.
    List<CommentLine> comments = new();
    string content = "";
    bool isComment;
    LineLook look;

    protected TextEntry() {
        PropertyChanged += (_, e) => {
            if(e.PropertyName is nameof(Text) or nameof(ScriptEntry.Speaker)) {
                look = null;
            }
            if(e.PropertyName != nameof(Text)) UpdateText();
        };
    }

    // The whole entry, with lines that end in "\n". Its comments are part of it, but the settings
    // are only read from the rest.
    public string Text {
        get => text;
        set {
            value = (value ?? "").ReplaceLineEndings("\n");
            if(value == text) return;
            bool wasComment = isComment;
            text = value;
            (content, comments) = ScriptComments.Separate(text);
            isComment = comments.Count > 0 && content.Trim() == "";
            isReading = true;
            ReadSettings(content);
            isReading = false;
            written = WriteSettings();
            Raise(nameof(Text));
            if(this is SoundEntry or ScriptEntry { Cue.IsInline: true }) Raise(nameof(SourceText));
            if(isComment != wasComment) Raise(nameof(IsComment));
        }
    }

    // The lines of Text that are comments, with where each is among the others.
    public IReadOnlyList<CommentLine> AttachedComments => comments;

    // Text without its comments, which is all that the settings are read from.
    public string Content => content;

    // Which parts of Text are what, which is only worked out again once it has changed.
    public LineLook Look => look ??= LineLook.Read(this, Text);

    // How many blank lines were before and after it in the file that it was read from, or null if it
    // is new, or if that is up to the heading that is there. Spacing says what they are for. Only
    // BlankLines changes them after that, and DocumentState puts them back for undo.
    internal int? BlanksBefore { get; set; }
    internal int? BlanksAfter { get; set; }

    // Where it was among everything that was read, or null if it is new. Two with numbers in a row
    // were next to each other.
    internal int? Place { get; set; }

    internal EntryBlanks Blanks {
        get => new(BlanksBefore, BlanksAfter, Place);
        set => (BlanksBefore, BlanksAfter, Place) = value;
    }

    // Has the entry, which was made just now, keep the blank lines of the one in another document
    // that it is a copy of. "start" is what its place there is counted from here.
    internal void CopySpacing(TextEntry from, int start = 0) {
        (BlanksBefore, BlanksAfter, Place) =
            (from.BlanksBefore, from.BlanksAfter, start + from.Place);
    }

    // Whether the entry is only a comment, which stands alone: it has no settings, and nothing in
    // it is ever heard.
    public bool IsComment => isComment;

    // WRITE WITH COMMENTS
    // Returns the entry as it is written in a file, with its comments where they are in Text.
    //
    internal string WriteWithComments() => ScriptComments.Weave(WriteSettings(), comments);


    // SET CONTENT
    // Replaces the part of Text that isn't comments, and leaves the comments where they are.
    //
    protected void SetContent(string value) => Text = ScriptComments.Weave(value, comments);

    // The recipe or the path of a sound, or of a cue with its sound in it, as it is written. Unlike
    // Path, it has the comments that are inside the recipe.
    public string SourceText {
        get => RecipeSource.Read(this);
        set => RecipeSource.Change(this, value);
    }

    public bool IsRecipeComment(CommentText comment) =>
        RecipeSource.Find(this) is (int start, int end) &&
        comment.Start > start && comment.End <= end;

    public string Unrecognized { get => unrecognized; set => SetText(ref unrecognized, value); }

    protected abstract void ReadSettings(string text);

    protected abstract string WriteSettings();

    // Whether the settings say something else once they are written, and have to be read again.
    protected virtual bool ReadsDifferently => false;


    // UPDATE TEXT
    // Writes the text again if the settings, or the names they use, have changed.
    //
    public void UpdateText() {
        if(isReading) return;
        string now = WriteSettings();
        if(now == written) return;
        written = now;

        // If there is nothing after the name and directions yet, leave a space to type after.
        bool needsSpace = now.EndsWith(':') || now.EndsWith(']') && this is ScriptEntry ||
                          this is ScriptEntry { IsDivision: true, Title: "" };
        content = needsSpace ? now + " " : now;
        text = ScriptComments.Weave(content, comments);
        if(ReadsDifferently) {
            isReading = true;
            ReadSettings(content);
            isReading = false;
            written = WriteSettings();
        }
        Raise(nameof(Text));
        if(this is SoundEntry or ScriptEntry { Cue.IsInline: true }) Raise(nameof(SourceText));
    }
}


// OPTIONS ENTRY
// The line under the title, such as [tempo=1.2], with the options for the whole script.
//
public class OptionsEntry: TextEntry {
    string tempo = "", volume = "";

    // What every tempo and every volume under this are multiplied by. The volume is a percentage.
    public string Tempo { get => tempo; set => SetText(ref tempo, value); }
    public string Volume { get => volume; set => SetText(ref volume, value); }

    protected override void ReadSettings(string text) => ScriptDocumentFile.ReadOptions(text, this);

    protected override string WriteSettings() => ScriptDocumentFile.WriteOptionsLine(this);


    // FINISH
    // Puts in any brackets that were left out, and makes it one line.
    //
    public void Finish() {
        if(IsComment) return;
        string now = Content.Trim();
        bool isWhole = now.StartsWith('[') && now.EndsWith(']') && !now.Contains('\n');
        if(!isWhole || WriteSettings() == "") SetContent(WriteSettings());
    }
}


// SECTION OPTIONS ENTRY
// The same for a section. Unlike the options of the whole script, they can have a pitch.
//
public abstract class SectionOptionsEntry: OptionsEntry {
    string pitch = "";

    // How many semitones are added to every pitch under this.
    public string Pitch { get => pitch; set => SetText(ref pitch, value); }
}


// VOICE OPTIONS ENTRY
// The options of all the characters. It is the line under the heading of the Voices section.
//
public class VoiceOptionsEntry: SectionOptionsEntry;


// SOUND OPTIONS ENTRY
// The same for all the sounds. It is the line under the heading of the Sounds section.
//
public class SoundOptionsEntry: SectionOptionsEntry;


// SPEECH ENTRY
// An entry that says how words are spoken: for a character, or for one dialog.
//
public abstract class SpeechEntry: TextEntry {
    string mood = "", speed = "", tempo = "", pitch = "", pan = "", effect = "", volume = "";
    string language = "";

    public string Mood { get => mood; set => SetText(ref mood, value); }
    public string Speed { get => speed; set => SetText(ref speed, value); }
    public string Tempo { get => tempo; set => SetText(ref tempo, value); }
    public string Pitch { get => pitch; set => SetText(ref pitch, value); }
    public string Pan { get => pan; set => SetText(ref pan, value); }
    public string Effect { get => effect; set => SetText(ref effect, value); }
    public string Volume { get => volume; set => SetText(ref volume, value); }
    public string Language { get => language; set => SetText(ref language, value); }

    // False if its voice is a clone, which reads moods out instead of following them.
    public abstract bool TakesMoods { get; }
}


// VOICE ENTRY
// One line of the Voices section: a character, and how they sound.
//
public class VoiceEntry: SpeechEntry {
    string name = "", voice = "";

    public VoiceEntry() {
        PropertyChanged += (_, e) => {
            if(e.PropertyName == nameof(Voice)) Raise(nameof(TakesMoods));
        };
    }

    public string Name { get => name; set => SetText(ref name, value); }
    public string Voice { get => voice; set => SetText(ref voice, value); }

    public override bool TakesMoods => !ScriptParser.IsClone(Voice);

    protected override void ReadSettings(string text) => ScriptDocumentFile.ReadVoice(text, this);

    protected override string WriteSettings() => ScriptDocumentFile.WriteVoice(this);
}


// DELETED SOUND
// A sound that was deleted with its Cues. Index is where it was in the list of sounds, and Order all
// the entries of the script from before.
//
public record DeletedSound(SoundEntry Sound, int Index, IReadOnlyList<ScriptEntry> Cues,
                           IReadOnlyList<ScriptEntry> Order);


// SOUND ENTRY
// A sound in the Sounds section, or in the cue that starts it, as SoundCue.IsInline says. Path is
// relative to the script's folder, or is a recipe in square brackets, which can go over several
// lines.
//
public class SoundEntry: TextEntry {
    string name = "", path = "", tempo = "", pitch = "", pan = "", effect = "", volume = "";
    string trimStart = "", trimEnd = "";

    public SoundEntry() {
        PropertyChanged += (_, e) => {
            if(e.PropertyName == nameof(Text)) Raise(nameof(Folded));
        };
    }

    public string Name { get => name; set => SetText(ref name, value); }
    public string Path { get => path; set => SetText(ref path, value); }
    public string Tempo { get => tempo; set => SetText(ref tempo, value); }
    public string Pitch { get => pitch; set => SetText(ref pitch, value); }
    public string Pan { get => pan; set => SetText(ref pan, value); }
    public string Effect { get => effect; set => SetText(ref effect, value); }
    public string Volume { get => volume; set => SetText(ref volume, value); }

    // How many seconds of the file to leave out at each end, whatever the tempo.
    public string TrimStart { get => trimStart; set => SetText(ref trimStart, value); }
    public string TrimEnd { get => trimEnd; set => SetText(ref trimEnd, value); }

    // Whether it is synthesized, or still to be found, and has no file.
    public bool IsRecipe => SynthRecipe.IsRecipe(Path);

    // What to show of it while the lines of its recipe are hidden, or null if the recipe is only
    // one line, or there is none.
    public FoldedSound Folded => FoldedSound.Read(this);

    protected override void ReadSettings(string text) => ScriptDocumentFile.ReadSound(text, this);

    protected override string WriteSettings() => ScriptDocumentFile.WriteSound(this);
}


// METADATA ENTRY
// One line of the Metadata section: one of BookMetadata.Fields, such as the author, and its value.
//
public class MetadataEntry: TextEntry {
    string name = "", value = "";

    public string Field { get => name; set => SetText(ref name, value); }
    public string Value { get => this.value; set => SetText(ref this.value, value); }

    protected override void ReadSettings(string text) {
        ScriptDocumentFile.ReadMetadata(text, this);
    }

    protected override string WriteSettings() => ScriptDocumentFile.WriteMetadata(this);
}


// PRONUNCIATION ENTRY
// One line of the Pronunciations section: a word or a phrase, and how to say it.
//
public class PronunciationEntry: TextEntry {
    string word = "", replacement = "", language = "";
    bool matchCase;

    public string Word { get => word; set => SetText(ref word, value); }
    public string Replacement { get => replacement; set => SetText(ref replacement, value); }
    public bool MatchCase { get => matchCase; set => Set(ref matchCase, value); }

    // The language of the dialogs that it is for, or empty for all of them.
    public string Language { get => language; set => SetText(ref language, value); }

    // The same, for Pronouncer.
    public Pronunciation Pronunciation => new(Word, Replacement) {
        MatchCase = MatchCase, Language = Language, Entry = this,
    };

    protected override void ReadSettings(string text) {
        ScriptDocumentFile.ReadPronunciation(text, this);
    }

    protected override string WriteSettings() => ScriptDocumentFile.WritePronunciation(this);
}


// SCRIPT ENTRY
// One block of the Script section: a dialog, with its directions, a sound cue or pause, or the
// heading of a chapter or a section.
//
public class ScriptEntry: SpeechEntry {
    readonly ScriptDocument document;
    VoiceEntry speaker;
    string delay = "", pause = "", take = "", words = "", bookmarkName = "", title = "";
    bool isMarked;
    DivisionLevel level;
    SoundCue cue;
    ChapterFile file;


    // CONSTRUCTOR
    // Makes an entry with the text that it would have in a file. The names in it are looked up in
    // "document", but the entry isn't added to that.
    //
    public ScriptEntry(ScriptDocument document, string text) {
        this.document = document;
        PropertyChanged += (_, e) => {
            if(e.PropertyName != nameof(Text)) return;
            Raise(nameof(IsDialog));
            Raise(nameof(IsDivision));
            Raise(nameof(StartsChapter));
            Raise(nameof(IsLinked));
            Raise(nameof(UnfollowedLink));
            Raise(nameof(CanMoveToFile));
            Raise(nameof(IsWholeChapter));
            Raise(nameof(CanMark));
        };
        Text = text;
    }

    // The document that the names are looked up in.
    internal ScriptDocument Document => document;

    // This isn't raised when the speaker's voice changes, so bind to Speaker.TakesMoods instead.
    public override bool TakesMoods => speaker is null || speaker.TakesMoods;

    // True for a cue that is still being typed, and hasn't got its closing brace.
    // A recipe can have braces of its own.
    public bool IsUnfinished => Cue is not null && !(InlineSound.Find(Content)?.IsClosed ??
                                                     Content.TrimEnd().EndsWith('}'));

    // False if the entry is a sound cue, a pause, a heading or a comment.
    public bool IsDialog => Cue is null && !IsDivision && !IsComment;

    // Whether it is the heading of a chapter or a section, which Level says, and its title. Level
    // is None and the title empty for anything else.
    public bool IsDivision => Level != DivisionLevel.None;
    public DivisionLevel Level { get => level; set => Set(ref level, value); }
    public string Title { get => title; set => SetText(ref title, value); }

    // Whether it starts a chapter, and the file that it is in, or null if it is the script's own.
    // The file isn't in Text, which has the title. It only counts while this starts a chapter, but
    // is kept, so that typing the signs again, or a comment that is taken away, doesn't lose it.
    // Until then, the script can't be saved, as what is in the chapter would go to another file.
    public bool StartsChapter => Level == DivisionLevel.Chapter && !IsComment;
    public ChapterFile File {
        get => file;
        set {
            Set(ref file, value);
            Raise(nameof(HasFile));
            Raise(nameof(IsLinked));
            Raise(nameof(UnfollowedLink));
            Raise(nameof(CanMoveToFile));
            Raise(nameof(IsWholeChapter));
        }
    }
    public bool HasFile => File is not null;
    public bool IsLinked => HasFile && StartsChapter;

    // The path of the file that this heading links to, if that hasn't taken its place, or null.
    public string UnfollowedLink =>
        StartsChapter && !IsLinked ? ChapterLinks.Split(Title) : null;

    // Whether it starts a chapter that is in the script's own file.
    public bool CanMoveToFile => StartsChapter && !IsLinked && UnfollowedLink is null;

    // Whether it starts a chapter that is all here, wherever it is kept.
    public bool IsWholeChapter => IsLinked || CanMoveToFile;

    // The link that couldn't be followed when the script was read, and why, or null. What is wrong
    // with a file that isn't there isn't kept, as it can turn up.
    internal (string Link, string Mistake)? LinkMistake { get; set; }

    // Whether a comment that comes after a link is in the script's own file, and not at the end of
    // the chapter's.
    internal bool IsInScript { get; set; }

    // Who speaks. This is null in a sound cue, and in text that isn't given to anyone. Setting it
    // to null does nothing, because a list box does that when it is taken off screen, or when the
    // character isn't listed yet.
    public VoiceEntry Speaker {
        get => speaker;
        set {
            if(value is not null) Set(ref speaker, value);
        }
    }

    public string Delay { get => delay; set => SetText(ref delay, value); }

    // The language that it is spoken in, or empty if neither it nor its character says.
    public string SpokenLanguage => Language.Trim() != "" ? Language : Speaker?.Language ?? "";

    // The places in Text of the words that have a pronunciation. Only a dialog has any.
    public IReadOnlyList<PronouncedWord> PronouncedWords {
        get {
            if(!IsDialog || Speaker is null) return [];
            // What is found in this is where it is in Text, and never in a comment.
            string said = ScriptComments.Mask(Text);
            return Document.Pronouncer.Find(said, SpokenLanguage, said.IndexOf(':') + 1);
        }
    }
    public string Pause { get => pause; set => SetText(ref pause, value); }

    // Returns whether one of ScriptParser.SoundTags can go at "position" in Text: among the words
    // of a dialog, but not inside one, nor in brackets or a comment. The first brackets are the
    // only ones that can have settings, so it can't go in front of those, nor of a mood that the
    // dialog starts with. A clone would read it out.
    public bool CanInsertSound(int position) {
        if(!IsDialog || Speaker is null || !TakesMoods || position > Text.Length) return false;
        if(ScriptComments.FindRanges(Text).Any(
               range => position >= range.Start && position <= range.Start + range.Length)) {
            return false;
        }
        string said = ScriptComments.Mask(Text);
        int words = said.IndexOf(':') + 1;
        if(words == 0 || position < words) return false;
        if(said.LastIndexOf('[', Math.Max(position - 1, 0)) >
           said.LastIndexOf(']', Math.Max(position - 1, 0))) {
            return false;
        }
        Match first = ScriptParser.Direction.Match(said, words);
        if(first.Success && position <= first.Index &&
           (said[words..first.Index].Trim() == "" ||
            !ScriptParser.IsOnlyMood(first.Groups["text"].Value))) {
            return false;
        }
        return position == words || position == said.Length ||
               char.IsWhiteSpace(said[position - 1]) || char.IsWhiteSpace(said[position]) ||
               said[position - 1] is ']' or '—' or '…' || said[position] == '[';
    }

    // Puts "tag", one of ScriptParser.SoundTags, at "position" in Text, where CanInsertSound has to
    // be true, with a blank on each side. Returns the position after it.
    public int InsertSound(string tag, int position) {
        string before = Text[..position], after = Text[position..];
        string added = (char.IsWhiteSpace(before[^1]) ? "" : " ") + $"[{tag}]" +
                       (after != "" && char.IsWhiteSpace(after[0]) ? "" : " ");
        Text = before + added + after;
        return position + added.Length;
    }

    // The number of the performance to use, or empty for the first.
    public string Take { get => take; set => SetText(ref take, value); }

    // Whether it has a bookmark. This makes no difference to the audio.
    public bool IsMarked {
        get => isMarked;
        set {
            Set(ref isMarked, value);
            if(!value) BookmarkName = "";
        }
    }

    // What the user calls the bookmark, or empty to have Summary as its name.
    public string BookmarkName {
        get => bookmarkName;
        set => SetText(ref bookmarkName, value);
    }

    // False if the text has nowhere to say that it has a bookmark. A heading doesn't need one.
    public bool CanMark => IsDialog ? Speaker is not null
                                    : !IsDivision && !IsUnfinished && !IsComment;

    // Whether its words start on the line under its name, where they are written again.
    internal bool WordsOnNewLine { get; set; }

    // True once the entry has had speech, even if it has changed since. It isn't part of the
    // script: DialogSampler uses it to tell speech that is out of date from speech that never was.
    public bool WasGenerated { get; set; }

    // What is said, which can be on several lines, with any moods after the one it starts with.
    public string Words { get => words; set => SetText(ref words, value); }

    // The sound cue or pause, or null if this is a dialog or a heading.
    public SoundCue Cue {
        get => cue;
        internal set {
            if(cue is not null) cue.PropertyChanged -= OnCueChanged;
            if(value is not null) value.PropertyChanged += OnCueChanged;
            Set(ref cue, value);
        }
    }

    void OnCueChanged(object sender, PropertyChangedEventArgs e) {
        // This only follows the others.
        if(e.PropertyName == nameof(SoundCue.Usable)) return;
        Raise(nameof(Cue));
        if(Cue is { IsInline: true }) document.OnInlineChanged(Cue.Sound);
    }


    // SUMMARY
    // What to call the entry in a list: who speaks and what they say, without their moods, or what
    // the cue does. A heading's is its title, as it is written. It is on one line, but can be long.
    //
    public string Summary {
        get {
            if(IsDivision) return Title.Trim() == "" ? $"{Level}" : Title.Trim();
            if(IsComment) return AttachedComments[0].Text.Trim();
            if(Cue is not null) {
                string sound = Cue.Label;
                return Cue.IsPause ? Cue.Seconds == "" ? "Pause"
                        : $"Pause {Cue.Seconds} second{(Cue.Seconds == "1" ? "" : "s")}"
                    : Cue.Stop ? $"Stop {sound}"
                    : Cue.Wait ? $"Wait for {sound}"
                    : sound;
            }
            string said = string.Join(' ', ScriptParser.Direction.Replace(Words, " ")
                .Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            return Speaker is null ? said : $"{Speaker.Name}: {said}".TrimEnd();
        }
    }


    // SET SPEAKER
    // Sets Speaker, which can be null, as the text is read.
    //
    internal void SetSpeaker(VoiceEntry value) {
        Set(ref speaker, value, nameof(Speaker));
    }

    protected override void ReadSettings(string text) {
        ScriptDocumentFile.ReadEntry(text, this, document);
    }

    protected override string WriteSettings() => ScriptDocumentFile.WriteEntry(this);

    // Without a mood, one that the words start with takes its place. Words that nobody says can
    // look like a heading.
    protected override bool ReadsDifferently => IsDialog &&
        (Mood.Trim() == "" && Words.TrimStart().StartsWith('[') ||
         Speaker is null && ScriptParser.SplitDivision(Words.TrimStart().Split('\n')[0]) is
                                (not DivisionLevel.None, _));


    // FINISH
    // Closes a cue that was left without its closing brace, and the bracket of a recipe in it.
    //
    public void Finish() {
        if(!IsUnfinished) return;
        if(Cue is { IsInline: true, Sound: { IsRecipe: true } sound } &&
           !sound.Path.TrimEnd().EndsWith(']')) {
            sound.Path = sound.Path.TrimEnd() + "]";
        }
        SetContent(WriteSettings());
    }
}


// SOUND CUE
// What a cue such as {storm; under; loop=20} says. LoopSeconds is empty if it loops until stopped.
// A pause, such as {pause 2}, is one too, as it is written the same way. Its sound is only the word
// pause, which is never listed, and all it has is Seconds, which follows that. Nothing else has it.
// If IsInline is true, the cue has the recipe of its sound in it, as in {gale: [wind]}. Its sound
// is then only in here, and not in the list. Other cues can use its name, if it has one.
//
public class SoundCue: Editable {
    // The settings that depend on the action: their names, how to read them, which gives an empty
    // text without one, and how to write them.
    static readonly (string Name, Func<SoundCue, string> Get, Action<SoundCue, string> Set)[]
        Settings = [
            (Script,     cue => cue.Under ? "on" : "",   (cue, value) => cue.Under = value != ""),
            ("loop",     cue => cue.Loop ? "on" : "",    (cue, value) => cue.Loop = value != ""),
            (LoopLength, cue => cue.LoopSeconds,         (cue, value) => cue.LoopSeconds = value),
            ("volume",   cue => cue.Volume,              (cue, value) => cue.Volume = value),
            ("tempo",    cue => cue.Tempo,               (cue, value) => cue.Tempo = value),
            ("pitch",    cue => cue.Pitch,               (cue, value) => cue.Pitch = value),
            ("pan",      cue => cue.Pan,                 (cue, value) => cue.Pan = value),
            ("effect",   cue => cue.Effect,              (cue, value) => cue.Effect = value),
            ("delay",    cue => cue.Delay,               (cue, value) => cue.Delay = value),
            ("pause",    cue => cue.Pause,               (cue, value) => cue.Pause = value),
            (StartRamp,  cue => cue.RampStart,           (cue, value) => cue.RampStart = value),
            ("end ramp", cue => cue.RampEnd,             (cue, value) => cue.RampEnd = value),
        ];

    const string Script = "under the script", LoopLength = "how long it loops",
                 StartRamp = "start ramp";

    // What ChangeAction has taken out, by name, to bring it back if the user changes their mind.
    // It isn't in the document.
    readonly Dictionary<string, string> aside = [];

    SoundEntry sound;
    bool stop, wait, under, loop, isInline;
    string loopSeconds = "", seconds = "", volume = "", unrecognized = "";
    string tempo = "", pitch = "", pan = "", effect = "", rampStart = "", rampEnd = "";
    string delay = "", pause = "";

    public SoundCue() {
        PropertyChanged += (_, e) => {
            if(e.PropertyName != nameof(Usable)) Raise(nameof(Usable));
        };
    }

    // Setting this to null does nothing, for the same reason as ScriptEntry.Speaker.
    public SoundEntry Sound {
        get => sound;
        set {
            if(value is null) return;
            if(sound is not null) sound.PropertyChanged -= OnSoundChanged;
            if(IsInline) value.PropertyChanged += OnSoundChanged;
            Set(ref sound, value);
            Raise(nameof(IsPause));
            Raise(nameof(PlaysSound));
        }
    }

    public bool IsInline {
        get => isInline;
        internal set {
            if(value == isInline) return;
            // The list says when one that is in it changes.
            if(value) {
                Sound.PropertyChanged += OnSoundChanged;
            } else if(Sound is not null) {
                Sound.PropertyChanged -= OnSoundChanged;
            }
            Set(ref isInline, value);
            Raise(nameof(IsPause));
            Raise(nameof(PlaysSound));
        }
    }

    void OnSoundChanged(object sender, PropertyChangedEventArgs e) => Raise(nameof(Sound));

    // What to call its sound: the name, or without one, its recipe on one line.
    public string Label => Sound.Name.Trim() != "" || !IsInline ? Sound.Name
        : string.Join(' ', Sound.Path.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));

    public bool IsPause => !IsInline && ScriptParser.IsPause(Sound.Name);

    // Whether it starts its sound, rather than stopping it, waiting for it, or being a pause.
    public bool PlaysSound => !Stop && !Wait && !IsPause;

    // Whether it plays its sound under the script until something stops it.
    public bool IsEndless => PlaysSound && Under && Loop && LoopSeconds.Trim() == "";

    public bool Stop {
        get => stop;
        set {
            Set(ref stop, value);
            Raise(nameof(PlaysSound));
            Raise(nameof(Action));
        }
    }

    public bool Wait {
        get => wait;
        set {
            Set(ref wait, value);
            Raise(nameof(PlaysSound));
            Raise(nameof(Action));
        }
    }

    // What it does with its sound, or null if the text says both to stop it and to wait for it,
    // which is a mistake.
    public CueAction? Action => Stop && Wait ? null
                              : Stop ? CueAction.Stop
                              : Wait ? CueAction.Wait : CueAction.Play;

    // Which of the settings the user can change.
    public UsableSettings Usable => new(this);


    // CHANGE ACTION
    // Has the cue do something else with its sound. Takes out the settings that it can't have then,
    // and keeps them, to bring them back once it can. Returns the names of both.
    //
    public (IReadOnlyList<string> Out, IReadOnlyList<string> Back) ChangeAction(CueAction action) {
        // What is kept is from the last time that it played its sound.
        if(PlaysSound) aside.Clear();
        List<string> gone = [], back = [];
        Stop = action == CueAction.Stop;
        Wait = action == CueAction.Wait;
        foreach(var setting in Settings) {
            string value = setting.Get(this);
            bool isAllowed = action == CueAction.Play ||
                             action == CueAction.Stop && setting.Name is Script or StartRamp;
            if(!isAllowed && value.Trim() != "") {
                aside[setting.Name] = value;
                setting.Set(this, "");
                gone.Add(setting.Name);
            } else if(isAllowed && aside.Remove(setting.Name, out string old) &&
                      value.Trim() == "") {
                setting.Set(this, old);
                back.Add(setting.Name);
            }
        }
        // It is only there with the loop.
        gone.Remove(LoopLength);
        back.Remove(LoopLength);
        return (gone, back);
    }

    public bool Under { get => under; set => Set(ref under, value); }
    public bool Loop { get => loop; set => Set(ref loop, value); }
    public string Seconds { get => seconds; set => SetText(ref seconds, value); }
    public string LoopSeconds { get => loopSeconds; set => SetText(ref loopSeconds, value); }
    public string Volume { get => volume; set => SetText(ref volume, value); }
    public string Tempo { get => tempo; set => SetText(ref tempo, value); }
    public string Pitch { get => pitch; set => SetText(ref pitch, value); }
    public string Pan { get => pan; set => SetText(ref pan, value); }
    public string Effect { get => effect; set => SetText(ref effect, value); }
    public string RampStart { get => rampStart; set => SetText(ref rampStart, value); }
    public string RampEnd { get => rampEnd; set => SetText(ref rampEnd, value); }
    public string Delay { get => delay; set => SetText(ref delay, value); }

    // The silence after the sound. A cue that is only a pause has its length in Seconds instead.
    public string Pause { get => pause; set => SetText(ref pause, value); }

    public string Unrecognized { get => unrecognized; set => SetText(ref unrecognized, value); }
}


// CUE ACTION
// What a sound cue does with its sound: starts it, stops it, or waits for its end.
//
public enum CueAction { Play, Stop, Wait }


// USABLE SETTINGS
// Which settings the user can change in a cue: those that its action can have, as
// docs/SCRIPT_FORMAT.md says, and any others that it has anyway, to take them out.
//
public class UsableSettings {
    public bool Stop { get; }
    public bool Wait { get; }
    public bool Under { get; }
    public bool Loop { get; }
    public bool Volume { get; }
    public bool Tempo { get; }
    public bool Pitch { get; }
    public bool Pan { get; }
    public bool Effect { get; }
    public bool Delay { get; }
    public bool Pause { get; }
    public bool RampStart { get; }
    public bool RampEnd { get; }

    public UsableSettings(SoundCue cue) {
        // A loop of 0 seconds only sets the volume.
        bool canPlay = cue.PlaysSound &&
                       !(cue.Loop && SoundSampler.ReadNumber(cue.LoopSeconds) == 0);
        // A cue with its own sound is what starts that.
        Stop      = !cue.IsInline || cue.Stop;
        Wait      = !cue.IsInline || cue.Wait;
        Under     = !cue.Wait || cue.Under;
        Loop      = cue.PlaysSound || cue.Loop;
        Volume    = cue.PlaysSound || cue.Volume != "";
        Tempo     = canPlay || cue.Tempo != "";
        Pitch     = canPlay || cue.Pitch != "";
        Pan       = canPlay || cue.Pan != "";
        Effect    = canPlay || cue.Effect != "";
        Delay     = canPlay || cue.Delay != "";
        Pause     = canPlay && !cue.Under || cue.Pause != "";
        RampStart = canPlay || cue.Action == CueAction.Stop || cue.RampStart != "";
        RampEnd   = canPlay || cue.RampEnd != "";
    }
}
