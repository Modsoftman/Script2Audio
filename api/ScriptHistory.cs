// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Undo and redo for a document. It doesn't need to be told what each change is: it compares the
// document with what it last was, and ScriptChange describes the difference.

using System;
using System.Collections.Generic;
using System.Linq;


// HISTORY STEP
// One change that the user made, and what the document was after it.
//
public class HistoryStep: Editable {
    string description;
    bool isUndone;
    IReadOnlyList<string> checkpoints = [];

    public string Description { get => description; internal set => Set(ref description, value); }
    public bool IsUndone { get => isUndone; internal set => Set(ref isUndone, value); }

    // The names of the checkpoints that the user has put just after it.
    public IReadOnlyList<string> Checkpoints {
        get => checkpoints;
        internal set => Set(ref checkpoints, value);
    }

    internal DocumentState State { get; set; }
}


// CHECKPOINT
// A name that the user has given to the document as it was after one step, which is number "Index"
// in the history.
//
public record Checkpoint(string Name, int Index);


// HISTORY PLACE
// Where undo or redo changed something: an entry and a position in its text. Entry is null if it
// was the title.
//
public record HistoryPlace(TextEntry Entry, int Position);


// SCRIPT HISTORY
// Every step since the document was opened, including those that have been undone, until something
// else is done instead of them.
//
public class ScriptHistory {
    // Typing is one step until the user stops for longer than this.
    static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(2);

    readonly ScriptDocument document;
    readonly TimeProvider clock;
    readonly List<HistoryStep> steps = new();

    // The last change if more of the same can still become part of its step, or null, and when it
    // was made.
    ScriptChange typing;
    DateTimeOffset typedAt;

    // Whether the document is in the middle of a change, when it isn't worth looking at.
    bool isBusy;

    // Raised when the steps change, or which of them are undone.
    public event Action Changed;

    // The first one is the document as it was at the start.
    public IReadOnlyList<HistoryStep> Steps => steps;

    // The step that the document is at now. Those after it are undone.
    public int Index { get; private set; }

    // All the checkpoints, from the earliest in the history to the latest. They belong to the
    // steps, so when something else replaces what was undone, its checkpoints go too.
    public IReadOnlyList<Checkpoint> Checkpoints => steps.SelectMany(
        (step, i) => step.Checkpoints.Select(name => new Checkpoint(name, i))).ToList();

    public bool CanUndo => Index > 0;
    public bool CanRedo => Index < steps.Count - 1;


    // CONSTRUCTOR
    // Starts with "document" as it is now, which "description" describes. "clock" is what tells
    // the time, or null for the real time.
    //
    public ScriptHistory(ScriptDocument document, string description, TimeProvider clock = null) {
        this.document = document;
        this.clock = clock ?? TimeProvider.System;
        steps.Add(new HistoryStep {
            Description = description,
            State       = DocumentState.Read(document, null),
        });
    }


    // RECORD
    // Adds a step if the document has changed. This has to be called after every change. Letters
    // that are typed one after another become one step, and so does a new line with the new entry
    // that it makes.
    //
    public void Record() {
        Record(null, null);
    }


    // RECORD
    // Does the same. "moved" is the entry that the user has moved, or null. "description" is what
    // to call the step, or null to describe what is different.
    //
    void Record(TextEntry moved, string description) {
        if(isBusy) return;
        DocumentState last = steps[Index].State;
        DocumentState now = DocumentState.Read(document, last);
        if(now.IsSame(last)) {
            steps[Index].State = now;
            return;
        }

        var change = new ScriptChange(last, now, moved);
        DateTimeOffset time = clock.GetUtcNow();
        bool isMore = CanUndo && (!last.IsSettled ||
            typing is not null && change.Continues(typing, time - typedAt <= LongestPause));
        typing = change.IsTyping ? change : null;
        typedAt = time;

        // What was undone can't be redone after something else.
        steps.RemoveRange(Index + 1, steps.Count - Index - 1);
        if(isMore) {
            steps[Index].State = now;
            if(!RemoveIfNothing()) {
                steps[Index].Description = description ??
                    new ScriptChange(steps[Index - 1].State, now, moved).Description;
            }
        } else {
            steps.Add(new HistoryStep {
                Description = description ?? change.Description,
                State       = now,
            });
            Index++;
        }
        Changed?.Invoke();
    }


    // REMOVE IF NOTHING
    // Removes the current step if the document is the same after it as before it. Returns whether
    // it was. Its checkpoints go to the step before.
    //
    bool RemoveIfNothing() {
        if(!CanUndo || !steps[Index].State.IsSame(steps[Index - 1].State)) return false;
        if(steps[Index].Checkpoints.Count > 0) {
            steps[Index - 1].Checkpoints =
                [.. steps[Index - 1].Checkpoints, .. steps[Index].Checkpoints];
        }
        steps.RemoveAt(Index);
        Index--;
        typing = null;
        return true;
    }


    // BREAK
    // Has what is typed next be a step of its own, as it should be after the user has gone
    // somewhere else.
    //
    public void Break() {
        Record();
        if(!isBusy) typing = null;
    }


    // DO
    // Calls "change", which can change several things in the document, and makes it all one step.
    // "moved" is the entry that it moves, so that the step can say so, or null. "description" is
    // what to call the step, or null to describe what is different.
    //
    public void Do(Action change, TextEntry moved = null, string description = null) {
        Break();
        RunBusy(change);
        Record(moved, description);
        if(!isBusy) typing = null;
    }


    // AMEND
    // Calls "change", which tidies up after the user, and makes that part of the step that the
    // document is at, rather than something to undo. The steps that are undone are kept, as the
    // user hasn't done anything instead of them.
    //
    public void Amend(Action change) {
        Break();
        RunBusy(change);
        if(isBusy) return;
        DocumentState last = steps[Index].State;
        steps[Index].State = DocumentState.Read(document, last);
        if(!steps[Index].State.IsSame(last) && RemoveIfNothing()) Changed?.Invoke();
    }


    // FIND CHECKPOINT
    // Returns the checkpoint called "name", in upper or lower case, or null.
    //
    public Checkpoint FindCheckpoint(string name) {
        return Checkpoints.FirstOrDefault(
            checkpoint => checkpoint.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
    }


    // ADD CHECKPOINT
    // Gives the document as it is now the name "name". This isn't a change to it, so what is undone
    // can still be redone. Throws if the name is blank or taken.
    //
    public void AddCheckpoint(string name) {
        // What is typed next can't become part of the step, or the checkpoint would move on.
        Break();
        if(name.Trim() == "" || FindCheckpoint(name) is not null) {
            throw new ArgumentException("A checkpoint needs a name of its own.", nameof(name));
        }
        steps[Index].Checkpoints = [.. steps[Index].Checkpoints, name.Trim()];
        Changed?.Invoke();
    }


    // DELETE CHECKPOINTS
    // Takes away the checkpoints called "names". The steps that they were on stay.
    //
    public void DeleteCheckpoints(IReadOnlyCollection<string> names) {
        foreach(HistoryStep step in steps.Where(step => step.Checkpoints.Any(names.Contains))) {
            step.Checkpoints = step.Checkpoints.Where(name => !names.Contains(name)).ToList();
        }
        Changed?.Invoke();
    }


    // RUN BUSY
    // Calls "change" without recording what happens meanwhile. It can be part of another change.
    //
    void RunBusy(Action change) {
        bool wasBusy = isBusy;
        isBusy = true;
        try {
            change();
        } finally {
            isBusy = wasBusy;
        }
    }


    // GO TO
    // Undoes or redoes as many steps as it takes to make the document what it was after step
    // "index". Returns where that changed it, or null if there is nothing to do.
    //
    public HistoryPlace GoTo(int index) {
        Break();
        if(isBusy || index < 0 || index >= steps.Count || index == Index) return null;
        DocumentState from = steps[Index].State, to = steps[index].State;
        RunBusy(() => to.Restore(document));
        Index = index;
        for(int i = 0; i < steps.Count; i++) steps[i].IsUndone = i > Index;
        Changed?.Invoke();
        return new ScriptChange(from, to).Place;
    }
}
