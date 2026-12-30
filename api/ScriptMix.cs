// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The mix of a script that is being edited, as it was after one change. It knows where each entry
// is in the mix, and which entries aren't in it yet. LiveMix makes another after the next change.

using System;
using System.Collections.Generic;
using System.Linq;


// MIX STATE
// Whether an entry is in the mix. One that is Preparing will be in a moment, when its speech or its
// sound has been decoded. NoSpeech means that its speech has to be generated first, and Mistake
// that it can't be played as it is.
//
public enum MixState { Ready, Preparing, NoSpeech, Mistake }


// MIX ACTION
// What the player has to do next: nothing, wait for an entry that is being prepared, or pause
// before one that can't be played.
//
public enum MixAction { GoOn, Wait, Pause }


// MIX STEP
// What Follow found: the entry that the script has got to, and what to do about it.
//
public record MixStep(ScriptEntry Entry, MixAction Action);


// SCRIPT MIX
// Where the entries of a script are in "Layout". It never changes.
//
public class ScriptMix {
    // The entries of the script that aren't blank, with the place of each, and what is known about
    // them.
    readonly IReadOnlyList<ScriptEntry> entries;
    readonly IReadOnlyList<MixPart> parts;
    readonly IReadOnlyDictionary<ScriptEntry, MixState> states;
    readonly Dictionary<ScriptEntry, int> places = new();

    public MixLayout Layout { get; }


    // CONSTRUCTOR
    // "entries" are those of the script that aren't blank. "parts" is where each of them is in the
    // layout, which for one that isn't in it is no time at all, and "states" is what is known about
    // each.
    //
    public ScriptMix(MixLayout                                  layout,
                     IReadOnlyList<ScriptEntry>                 entries,
                     IReadOnlyList<MixPart>                     parts,
                     IReadOnlyDictionary<ScriptEntry, MixState> states) {
        Layout = layout;
        this.entries = entries;
        this.parts = parts;
        this.states = states;
        for(int i = 0; i < entries.Count; i++) places[entries[i]] = i;
    }


    // STATE OF
    // Returns null if the entry is blank or not in the script.
    //
    public MixState? StateOf(ScriptEntry entry) {
        return entry is not null && states.TryGetValue(entry, out MixState state) ? state : null;
    }

    public bool IsReady(ScriptEntry entry) => StateOf(entry) == MixState.Ready;


    // FIND NEXT
    // Returns the first entry that can be played from "entry" on, or that will be when it has been
    // prepared, which can be "entry" itself. Returns null if there is none. If "entry" is null or
    // isn't in the script, this starts from the beginning.
    //
    public ScriptEntry FindNext(ScriptEntry entry) {
        int first = entry is not null && places.TryGetValue(entry, out int place) ? place : 0;
        return entries.Skip(first).FirstOrDefault(
            next => states[next] is MixState.Ready or MixState.Preparing);
    }


    // FIND GAP
    // Returns the first entry from this one on, which must be in the script, that isn't in the mix,
    // or null if all of them are.
    //
    public ScriptEntry FindGap(ScriptEntry entry) {
        return entries.Skip(places[entry]).FirstOrDefault(next => !IsReady(next));
    }


    // START OF
    // Returns where the entry, which must be in the script, starts in the mix, in seconds.
    //
    public double StartOf(ScriptEntry entry) {
        return parts[places[entry]].Start;
    }


    // END OF
    // Returns where the script goes on after the entry, which must be in the script, in seconds.
    // This is where it starts too if it takes no time, such as a cue for a sound under what
    // follows. That is after its start if a negative delay makes the sound start early.
    //
    public double EndOf(ScriptEntry entry) {
        return parts[places[entry]].Next;
    }


    // TAKES NO TIME
    // Returns whether the entry is in the mix but the script goes on from it at once, so that it
    // can't be stayed at while the mix plays. It does from a sound under it that starts early too.
    //
    public bool TakesNoTime(ScriptEntry entry) {
        return IsReady(entry) && (EndOf(entry) <= StartOf(entry) || entry.Cue is { Under: true });
    }


    // ENTRY AT
    // Returns the entry that the script has got to at "time", in seconds: the last that has started
    // by then. This passes over entries that aren't in the mix. Returns null if there is none.
    //
    public ScriptEntry EntryAt(double time) {
        for(int i = entries.Count - 1; i >= 0; i--) {
            if(parts[i].Start <= time && IsReady(entries[i])) return entries[i];
        }
        return null;
    }


    // SOUNDS AT
    // Returns the cues whose sounds can be heard at "time", in seconds from the start of the mix,
    // or up to "length" seconds after it.
    //
    public IReadOnlyList<ScriptEntry> SoundsAt(double time, double length = 0) {
        return entries.Where((_, i) => parts[i].SoundStart <= time + length &&
                                       time < parts[i].SoundEnd).ToList();
    }


    // RUN OF
    // Returns how the sound that the cue, which must be in the script, starts goes on, or null if
    // it doesn't start one. It starts at SoundStartOf the cue.
    //
    public SoundRun RunOf(ScriptEntry cue) => parts[places[cue]].Run;


    // SOUND START OF
    // Returns where the sound that the cue starts is first heard, in seconds, which is after
    // StartOf the cue if it has a delay.
    //
    public double SoundStartOf(ScriptEntry cue) => parts[places[cue]].SoundStart;


    // FOLLOW
    // Works out where the script has got to now that the mix has been played to "time", in seconds,
    // when "entry" was the last that it was known to have got to.
    //
    public MixStep Follow(ScriptEntry entry, double time) {
        if(!IsReady(entry)) return new MixStep(entry, ActionFor(entry));
        int first = places[entry], last = first;
        while(last + 1 < entries.Count && IsReady(entries[last + 1])) {
            last++;
            if(parts[last].Start <= time) entry = entries[last];
        }

        // Sounds can go on after the script, and the player finds the end of those.
        if(last == entries.Count - 1) return new MixStep(entry, MixAction.GoOn);

        // Something later that interrupts would be heard before the last entry has finished. If it
        // starts along with what is playing, though, one can't be heard without the other.
        double stop = parts.Skip(last + 1).Select(part => part.Start)
                           .Where(start => start > parts[first].Start)
                           .Append(parts[last].Next).Min();
        if(time < stop) return new MixStep(entry, MixAction.GoOn);
        return new MixStep(entries[last + 1], ActionFor(entries[last + 1]));
    }

    MixAction ActionFor(ScriptEntry entry) {
        return StateOf(entry) == MixState.Preparing ? MixAction.Wait : MixAction.Pause;
    }


    // FIND TIME
    // Returns where a time in this mix is in another of the same script after a change, both in
    // seconds. It is as far into the same entry, as long as that is still there, and otherwise at
    // the end of the last one before it that is.
    //
    public double FindTime(double time, ScriptMix other) {
        for(int i = entries.Count - 1; i >= 0; i--) {
            if(parts[i].Start > time || !other.IsReady(entries[i])) continue;
            double start = other.StartOf(entries[i]);

            // Sounds can go on after the last entry.
            if(i == entries.Count - 1 && other.entries[^1] == entries[i]) {
                return start + time - parts[i].Start;
            }
            return Math.Min(start + time - parts[i].Start, other.EndOf(entries[i]));
        }
        return 0;
    }
}
