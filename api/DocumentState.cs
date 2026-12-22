// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// What a whole document was at one moment, so that it can be put back. It refers to the entries
// themselves instead of copying them, so that an entry that comes back is still the one that the
// generated audio, and everything else, knows.

using System;
using System.Collections.Generic;
using System.Linq;


// ENTRY STATE
// What one entry was: its text, which its settings are read from, and the character and sound that
// it uses, which are null if it has none. The text alone doesn't say which of those it is when two
// have the same name. File is the one that the chapter it starts is in, or null.
//
public record EntryState(TextEntry Entry, string Text, VoiceEntry Speaker, SoundEntry Sound,
                         ChapterFile File);


// DOCUMENT STATE
// The title and all the entries.
//
public class DocumentState {
    public string Title { get; private init; }

    // The lines of the options of the script, of all the voices and of all the sounds. Each has the
    // one that is always there, and any comments that stand alone in its place.
    IReadOnlyList<EntryState> ScriptOptions { get; init; }
    IReadOnlyList<EntryState> VoiceOptions { get; init; }
    IReadOnlyList<EntryState> SoundOptions { get; init; }

    // All of those.
    public IReadOnlyList<EntryState> Options => [
        .. ScriptOptions, .. VoiceOptions, .. SoundOptions,
    ];

    public IReadOnlyList<EntryState> Metadata { get; private init; }
    public IReadOnlyList<EntryState> Voices { get; private init; }
    public IReadOnlyList<EntryState> Sounds { get; private init; }
    public IReadOnlyList<EntryState> Pronunciations { get; private init; }
    public IReadOnlyList<EntryState> Entries { get; private init; }

    // Characters and sounds that the script names, but that aren't listed yet.
    IReadOnlyList<EntryState> Unlisted { get; init; }

    // False if there is an entry that ScriptDocument.Split would divide, as there is for a moment
    // after a new line is typed.
    public bool IsSettled { get; private init; }

    // The entries of every section, in order.
    public IEnumerable<EntryState> All =>
        Options.Concat(Metadata).Concat(Voices).Concat(Sounds).Concat(Pronunciations)
               .Concat(Entries);


    // READ
    // Returns what "document" is now. "last" is an earlier state or null. What is still the same as
    // it was there is shared with it, so that a long history doesn't take much memory.
    //
    public static DocumentState Read(ScriptDocument document, DocumentState last) {
        var known = new Dictionary<TextEntry, EntryState>();
        foreach(EntryState state in last?.All.Concat(last.Unlisted) ?? []) {
            known[state.Entry] = state;
        }

        List<EntryState> entries = document.Entries.Select(ReadEntry).ToList();
        IEnumerable<TextEntry> used =
            entries.SelectMany(state => new TextEntry[] { state.Speaker, state.Sound });
        HashSet<TextEntry> listed = [.. document.Voices, .. document.Sounds];
        return new DocumentState {
            Title     = document.Title,
            ScriptOptions = document.OptionsList.Select(ReadEntry).ToList(),
            VoiceOptions  = document.VoiceOptionsList.Select(ReadEntry).ToList(),
            SoundOptions  = document.SoundOptionsList.Select(ReadEntry).ToList(),
            Metadata      = document.Metadata.Select(ReadEntry).ToList(),
            Voices    = document.Voices.Select(ReadEntry).ToList(),
            Sounds    = document.Sounds.Select(ReadEntry).ToList(),
            Entries   = entries,
            Pronunciations = document.Pronunciations.Select(ReadEntry).ToList(),
            Unlisted  = used.Where(entry => entry is not null && !listed.Contains(entry))
                            .Distinct().Select(ReadEntry).ToList(),
            IsSettled = !document.Metadata.Concat<TextEntry>(document.Voices)
                                 .Concat(document.Sounds)
                                 .Concat(document.Pronunciations)
                                 .Concat(document.Entries).Any(ScriptDocument.CanSplit),
        };

        EntryState ReadEntry(TextEntry entry) {
            var script = entry as ScriptEntry;
            var state = new EntryState(entry, entry.Text, script?.Speaker, script?.Cue?.Sound,
                                       script?.File);
            return known.TryGetValue(entry, out EntryState same) && same == state ? same : state;
        }
    }


    // RESTORE
    // Makes "document", which this was read from, what it was then.
    //
    public void Restore(ScriptDocument document) {
        document.Title = Title;

        // The script's entries follow the names of these, and look them up, so they come first.
        foreach(EntryState state in Options.Concat(Metadata).Concat(Unlisted).Concat(Voices)
                                           .Concat(Sounds).Concat(Pronunciations)) {
            state.Entry.Text = state.Text;
        }
        RestoreList(document.OptionsList, ScriptOptions);
        RestoreList(document.VoiceOptionsList, VoiceOptions);
        RestoreList(document.SoundOptionsList, SoundOptions);
        RestoreList(document.Metadata, Metadata);
        RestoreList(document.Voices, Voices);
        RestoreList(document.Sounds, Sounds);
        RestoreList(document.Pronunciations, Pronunciations);
        foreach(EntryState state in Entries) {
            // Reading the text keeps an unlisted character who is there already, but looks up the
            // others by name, which can find another with the same one.
            RestoreUses(state);
            state.Entry.Text = state.Text;
            RestoreUses(state);
        }
        RestoreList(document.Entries, Entries);
    }


    // RESTORE USES
    // Gives the entry of "state", which is one of the script's, its character, sound and file.
    //
    static void RestoreUses(EntryState state) {
        var entry = (ScriptEntry)state.Entry;
        entry.SetSpeaker(state.Speaker);
        if(entry.Cue is not null) entry.Cue.Sound = state.Sound;
        entry.File = state.File;
    }


    // RESTORE LIST
    // Puts the entries of "states" in "list", in their order, and takes the others out. Those that
    // are in their places already aren't touched, as the GUI would make their controls again.
    //
    static void RestoreList<T>(EditableList<T>           list,
                               IReadOnlyList<EntryState> states) where T: TextEntry {
        HashSet<TextEntry> kept = states.Select(state => state.Entry).ToHashSet();
        for(int i = list.Count - 1; i >= 0; i--) {
            if(!kept.Contains(list[i])) list.RemoveAt(i);
        }
        for(int i = 0; i < states.Count; i++) {
            var entry = (T)states[i].Entry;
            if(i < list.Count && list[i] == entry) continue;
            list.Remove(entry);
            list.Insert(i, entry);
        }
    }


    // IS SAME
    // Returns whether the user would see the same document in "other" as in this.
    //
    public bool IsSame(DocumentState other) {
        return Title == other.Title && AreSame(Options, other.Options) &&
               AreSame(Metadata, other.Metadata) &&
               AreSame(Voices, other.Voices) && AreSame(Sounds, other.Sounds) &&
               AreSame(Pronunciations, other.Pronunciations) &&
               AreSame(Entries, other.Entries);

        static bool AreSame(IReadOnlyList<EntryState> a, IReadOnlyList<EntryState> b) {
            return a.Select(state => (state.Entry, state.Text, state.File))
                    .SequenceEqual(b.Select(state => (state.Entry, state.Text, state.File)));
        }
    }
}
