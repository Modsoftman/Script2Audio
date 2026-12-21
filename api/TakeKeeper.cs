// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Keeps the take numbers of dialogs sensible while a script is edited. A take is a performance of
// certain words in a certain way, so its number means nothing once those have changed.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;


// TAKE KEEPER
// Sees to it that no dialog uses a take when there is an earlier one without speech. One that has
// changed to something new starts again at its first take, and if it changes back, it gets back the
// take that it had.
//
public class TakeKeeper {
    readonly DialogSampler sampler;
    readonly ConditionalWeakTable<ScriptEntry, State> states = new();

    // What a dialog last was: Said is what its takes are of, and Take is the one that it used. Used
    // is the last take that it used of whatever else it has been. IsRestored is whether it has been
    // put back to that since, and has to be looked at again.
    class State {
        public string Said;
        public int Take;
        public bool IsRestored;
        public readonly Dictionary<string, int> Used = new();
    }


    // CONSTRUCTOR
    // Uses "sampler" to read the dialogs and to look for their speech.
    //
    public TakeKeeper(DialogSampler sampler) {
        this.sampler = sampler;
    }


    // SETTLE
    // Changes the takes of the dialogs in "document" that need it. This only looks for the speech
    // of those that have changed since the last time, as it is called after each letter that is
    // typed. Returns how many it changed.
    //
    public int Settle(ScriptDocument document) => document.Entries.Count(Settle);


    // SETTLE RESTORED
    // Does the same after the dialogs have been put back to what they were, takes and all, as by
    // undo. Those takes are what the user had, so they only change if the speech has gone.
    //
    public void SettleRestored(ScriptDocument document) {
        foreach(ScriptEntry entry in document.Entries) {
            if(states.TryGetValue(entry, out State state)) state.IsRestored = true;
        }
        Settle(document);
    }


    // SETTLE
    // Changes the take of "entry" if it needs it, and returns whether it did. Nothing is done while
    // there is a mistake in it, which can be because the user is still typing.
    //
    bool Settle(ScriptEntry entry) {
        bool isKnown = states.TryGetValue(entry, out State state);
        // Most dialogs only ever have one take, and there is nothing to look for then.
        if(ReadTake(entry) is not int before || !isKnown && before == 1) return false;
        if(sampler.ReadSaid(entry) is not string said) return false;
        if(isKnown && !state.IsRestored && (said, before) == (state.Said, state.Take)) return false;

        // The user can have chosen another take along with the change.
        bool isNew = isKnown && !state.IsRestored && said != state.Said && before == state.Take;
        IReadOnlyList<int> kept = sampler.CloseGaps(entry);
        int take = ReadTake(entry).Value;
        if(isNew) take = state.Used.GetValueOrDefault(said, take);
        if(!kept.Contains(take)) {
            if(isNew) {
                take = 1;
            } else if(take > kept.Count + 1) {
                take = Math.Max(1, kept.Count);
            }
        }
        if(take != ReadTake(entry)) entry.Take = take == 1 ? "" : $"{take}";

        if(!isKnown) states.Add(entry, state = new State());
        (state.Said, state.Take, state.IsRestored) = (said, take, false);
        state.Used[said] = take;
        return take != before;
    }


    // READ TAKE
    // Returns the number of the take that "entry" uses, or null if it isn't one.
    //
    static int? ReadTake(ScriptEntry entry) {
        return entry.Take.Trim() == "" ? 1 : ScriptParser.ReadTake(entry.Take);
    }
}
