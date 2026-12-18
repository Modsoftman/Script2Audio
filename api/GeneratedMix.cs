// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The audio that was last generated for a document that is still being edited. It knows where each
// entry is in the audio, and which entries are still as they were, so that those can be played
// while others are changed, moved, added and deleted.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;


// MIX ACTION
// What the player has to do next: nothing, go to the start of an entry, pause before an entry that
// has changed, or stop, as nothing is left.
//
public enum MixAction { GoOn, Jump, Pause, Finish }


// MIX STEP
// What Follow found: the entry that the script has got to, and what to do about it.
//
public record MixStep(ScriptEntry Entry, MixAction Action);


// GENERATED MIX
// One mix, and the document it was made from. Update must be called after every change to the
// document, as the rest goes by what that found.
//
public class GeneratedMix {
    // A sound that overlaps an entry by less than this many seconds isn't under it. An MP3 can be
    // measured as about this much longer than it plays for.
    const double ShortestOverlap = 0.06;

    readonly ScriptDocument document;
    readonly IReadOnlyList<MixPart> parts;

    // The entries that are in the mix, in its order, and the place of each in it.
    readonly List<ScriptEntry> mixedEntries;
    readonly Dictionary<ScriptEntry, int> places = new();

    // What each entry of any section was when it was mixed, as ReadContents describes it.
    readonly Dictionary<TextEntry, object> mixedContents = new();

    // The sounds that were under each entry of the script when it was mixed.
    readonly Dictionary<ScriptEntry, HashSet<ScriptEntry>> mixedSounds;

    // How many seconds long each sound file is, before trimming, for when it was last changed.
    readonly Dictionary<(string Path, DateTime Changed), double> fileLengths = new();

    // The entries that are still as they were, and those of the script that aren't blank.
    HashSet<TextEntry> upToDate = new();
    List<ScriptEntry> entries = new();

    // The MP3 file of the mix.
    public string AudioPath { get; }

    // Whether the mix is of exactly what the document has now.
    public bool IsWholeScript =>
        entries.SequenceEqual(mixedEntries) && entries.TrueForAll(upToDate.Contains);


    // CONSTRUCTOR
    // Is for the mix of "document" in the file at "audioPath". "parts" is where its entries are, as
    // Mixer gave them, and "folder" is what the paths of its sounds are relative to, which can be
    // null. "files" is what is known about those files, or null to look at them. The document must
    // not have changed since it was mixed. Throws if "parts" can't be of that document.
    //
    public GeneratedMix(ScriptDocument         document,
                        string                 folder,
                        string                 audioPath,
                        IReadOnlyList<MixPart> parts,
                        FileStates             files = null) {
        files ??= new FileStates();
        this.document = document;
        this.parts = parts;
        AudioPath = audioPath;
        mixedEntries = FindEntries(document);
        if(mixedEntries.Count != parts.Count) {
            throw new ArgumentException("The mix isn't of this document.", nameof(parts));
        }
        for(int i = 0; i < mixedEntries.Count; i++) places[mixedEntries[i]] = i;
        foreach(TextEntry entry in ListAll()) {
            mixedContents[entry] = ReadContents(entry, folder, files);
        }
        mixedSounds = FindSounds(mixedEntries, folder, files);
        Update(ScriptDocumentChecker.Check(document, folder, files), folder, files);
    }


    // UPDATE
    // Finds out what has changed since the mix was made. "problems" are the mistakes that are in
    // the document now, and "folder" is where its script is now, or null. "files" is what is
    // known about the files of sounds, or null to look at them.
    //
    public void Update(IReadOnlyList<DocumentProblem> problems, string folder,
                       FileStates files = null) {
        files ??= new FileStates();
        entries = FindEntries(document);
        upToDate = ListAll().Where(entry =>
            mixedContents.TryGetValue(entry, out object mixed) && mixed is not null &&
            mixed.Equals(ReadContents(entry, folder, files)) &&
            ScriptDocumentChecker.GetReadiness(entry, document, problems, folder, files) !=
                Readiness.Mistake).ToHashSet();

        // A cue that stops a sound or waits for it goes with the one that started it, as it does in
        // GetReadiness.
        upToDate.RemoveWhere(entry =>
            entry is ScriptEntry { Cue: { IsPause: false, PlaysSound: false } } end &&
            ScriptDocumentChecker.FindStart(end, document) is ScriptEntry start &&
            !upToDate.Contains(start));

        // This is worked out for them all before any is removed, as a sound is still the same if
        // it is only what was under it that has changed.
        Dictionary<ScriptEntry, HashSet<ScriptEntry>> sounds = FindSounds(entries, folder, files);
        List<ScriptEntry> changed = entries.Where(entry => upToDate.Contains(entry) &&
            !(sounds[entry].SetEquals(mixedSounds[entry]) &&
              sounds[entry].All(upToDate.Contains))).ToList();
        upToDate.ExceptWith(changed);
    }


    // FIND SOUNDS
    // Returns, for each of "entries", the cues before it whose sounds can be heard during it. They
    // don't have to be in the mix, so this works out when everything would happen, as Mixer does.
    // Entries that were mixed take as long as they did then, and speech that wasn't takes no time,
    // as nobody knows yet how long it is. "folder" is what the paths of sounds are relative to,
    // and "files" is what is known about those files.
    //
    Dictionary<ScriptEntry, HashSet<ScriptEntry>> FindSounds(List<ScriptEntry> entries,
                                                             string            folder,
                                                             FileStates        files) {
        var heard = new Dictionary<ScriptEntry, HashSet<ScriptEntry>>();
        var ends = new Dictionary<ScriptEntry, double>();

        // The last cue that each sound started, and the same even once it has been stopped.
        var playing = new Dictionary<SoundEntry, ScriptEntry>();
        var started = new Dictionary<SoundEntry, ScriptEntry>();
        double now = 0;
        foreach(ScriptEntry entry in entries) {
            SoundCue cue = entry.Cue is { IsPause: false } sound ? sound : null;
            double length = cue?.PlaysSound == true ? FindLength(cue, folder, files) : 0;

            // A dialog that interrupts starts before the script has got to it.
            double start = now, next = now;
            if(places.TryGetValue(entry, out int place)) {
                double before = place == 0 ? 0 : parts[place - 1].Next;
                start += parts[place].Start - before;
                next += parts[place].Next - before;
            } else if(cue is { PlaysSound: true, Under: false }) {
                next += length;
            } else if(entry.Cue is { IsPause: true } pause) {
                next += Math.Max(0, SoundSampler.ReadNumber(pause.Seconds) ?? 0);
            }
            heard[entry] = ends.Where(end => end.Value > start + ShortestOverlap)
                               .Select(end => end.Key).ToHashSet();

            if(cue is { Wait: false }) {
                // A loop that carries on from the last, as Mixer does it, sounds as that did.
                if(cue is { PlaysSound: true, Loop: true } &&
                   started.TryGetValue(cue.Sound, out ScriptEntry last) &&
                   last.Cue.Loop && ends[last] > now - ShortestOverlap) {
                    heard[entry].Add(last);
                }

                // Starting a sound again stops it too.
                if(playing.Remove(cue.Sound, out ScriptEntry earlier)) {
                    ends[earlier] = Math.Min(ends[earlier], now);
                }
                if(cue.PlaysSound) {
                    playing[cue.Sound] = entry;
                    started[cue.Sound] = entry;
                    ends[entry] = now + length;
                }
            }
            now = next;
        }
        return heard;
    }


    // FIND LENGTH
    // Returns how many seconds "cue" plays its sound for if nothing stops it, which can be
    // infinite, or 0 if it can't be played. "folder" is what the path of the sound is relative to,
    // and "files" is what is known about the file.
    //
    double FindLength(SoundCue cue, string folder, FileStates files) {
        SoundSample sample = SoundSampler.TryRead(cue, folder, out _);
        if(sample is null) return 0;
        if(cue.Loop) return sample.Seconds ?? double.PositiveInfinity;
        if(files.GetChanged(sample.Path) is not DateTime changed) return 0;

        // This is called after every letter that is typed, so each file is only read once, even
        // one that can't be measured.
        var file = (sample.Path, changed);
        if(!fileLengths.TryGetValue(file, out double length)) {
            try {
                length = SoundSampler.Measure(sample.Path);
            } catch(Exception ex) when(ex is IOException or InvalidDataException or
                                       UnauthorizedAccessException) {
                length = 0;
            }
            fileLengths[file] = length;
        }
        return Math.Max(0, length - sample.TrimStart - sample.TrimEnd);
    }


    // IS UP TO DATE
    // Returns whether "entry", from any section, is in the mix as it is now, with the same sounds
    // under it.
    //
    public bool IsUpToDate(TextEntry entry) {
        return upToDate.Contains(entry);
    }


    // FIND NEXT
    // Returns the first entry of the script that can be played from "entry" on, which can be
    // "entry" itself, or null if there is none. If "entry" is null or isn't in the script, this
    // starts from the beginning.
    //
    public ScriptEntry FindNext(ScriptEntry entry) {
        return entries.Skip(Math.Max(0, entries.IndexOf(entry))).FirstOrDefault(IsUpToDate);
    }


    // START OF
    // Returns where "entry", which must be in the mix, starts in it, in seconds.
    //
    public double StartOf(ScriptEntry entry) {
        return parts[places[entry]].Start;
    }


    // END OF
    // Returns where the script goes on after "entry", which must be in the mix, in seconds. This is
    // where it starts too if it takes no time, such as a cue for a sound under what follows.
    //
    public double EndOf(ScriptEntry entry) {
        return parts[places[entry]].Next;
    }


    // SOUNDS AT
    // Returns the cues whose sounds can be heard at "time", in seconds from the start of the mix.
    //
    public IReadOnlyList<ScriptEntry> SoundsAt(double time) {
        return mixedEntries.Where((_, i) => parts[i].Start <= time && time < parts[i].SoundEnd)
                           .ToList();
    }


    // FOLLOW
    // Works out where the script has got to now that the mix has been played to "time", in seconds,
    // when "entry" was the last that it was known to have got to. Returns that, and what to do.
    //
    // The mix can be left to play for as long as the document goes on in the same order and nothing
    // in it has changed. What comes after that is either somewhere else in the mix or not in it.
    //
    public MixStep Follow(ScriptEntry entry, double time) {
        int index = entries.IndexOf(entry);
        if(index < 0 || !IsUpToDate(entry)) return new MixStep(entry, MixAction.Pause);

        int first = places[entry], last = first;
        for(index++; index < entries.Count; index++) {
            ScriptEntry following = entries[index];
            if(!IsUpToDate(following) || places[following] != last + 1) break;
            last++;
            if(parts[last].Start <= time) entry = following;
        }
        bool isEnd = index == entries.Count;

        // Sounds can go on after the script, and the player finds the end of those.
        if(isEnd && last == parts.Count - 1) return new MixStep(entry, MixAction.GoOn);

        // Something later that interrupts would be heard before the last entry has finished. If it
        // starts along with what is playing, though, one can't be heard without the other.
        double stop = parts.Skip(last + 1).Select(part => part.Start)
                           .Where(start => start > parts[first].Start)
                           .Append(parts[last].Next).Min();
        if(time < stop) return new MixStep(entry, MixAction.GoOn);
        if(isEnd) return new MixStep(null, MixAction.Finish);
        return new MixStep(entries[index],
                           IsUpToDate(entries[index]) ? MixAction.Jump : MixAction.Pause);
    }


    // LIST ALL
    // Returns the entries of every section, except for blank ones in the script.
    //
    IEnumerable<TextEntry> ListAll() {
        return document.Voices.Concat<TextEntry>(document.Sounds).Concat(FindEntries(document));
    }


    // FIND ENTRIES
    // Returns the entries of the Script section of "document" that are written to its file, which
    // blank ones aren't. Those are the blocks of the Script.
    //
    static List<ScriptEntry> FindEntries(ScriptDocument document) {
        return document.Entries.Where(entry => ScriptDocumentFile.WriteEntry(entry) != "").ToList();
    }


    // READ CONTENTS
    // Returns everything about "entry" that can be heard, as something to compare, or null if there
    // is a mistake in it or nothing in it. A name can't be heard, and neither can a setting of a
    // character that the dialog replaces. "folder" is what the paths of sounds are relative to,
    // and "files" is what is known about those files.
    //
    static object ReadContents(TextEntry entry, string folder, FileStates files) {
        try {
            switch(entry) {
            case VoiceEntry voice:
                if(voice.Text.Trim() == "") return null;
                return (voice.Voice, voice.Speed, voice.Volume, voice.Language, voice.Mood);
            case SoundEntry sound:
                SoundSample listed = SoundSampler.TryRead(sound, folder, out _);
                if(listed is null) return null;
                return (listed, files.GetChanged(listed.Path));
            case ScriptEntry { Cue: SoundCue cue }:
                if(cue.IsPause) return SoundSampler.ReadNumber(cue.Seconds);
                if(!cue.PlaysSound) return (cue.Stop, cue.Wait, cue.Sound);
                SoundSample sample = SoundSampler.TryRead(cue, folder, out _);
                if(sample is null) return null;
                return (cue.Under, sample, files.GetChanged(sample.Path));
            case ScriptEntry dialogEntry:
                Dialog dialog = DialogSampler.ReadDialog(dialogEntry);
                if(dialog is null) return null;
                return (DialogSampler.ReadContents(dialog),
                        SoundSampler.ReadNumber(dialogEntry.Delay) ?? 0,
                        SoundSampler.ReadNumber(dialogEntry.Pause));
            default:
                return null;
            }
        } catch(Exception ex) when(ex is IOException or InvalidDataException or
                                   UnauthorizedAccessException) {
            return null;
        }
    }
}
