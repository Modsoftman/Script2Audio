// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Undo and redo for a document. It doesn't need to be told what each change is: it compares the
// document with what it last was, and ScriptChange describes the difference.

using System;
using System.Collections.Generic;
using System.IO;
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

    // What it did besides changing the document, or null.
    internal HistoryEffect Effect { get; set; }
}


// HISTORY EFFECT
// Something that a step did besides changing the document, such as deleting a file. Redo does it
// again, and Undo undoes it. Both throw if they can't, and then change nothing. Entry is what it
// was about.
//
public record HistoryEffect(TextEntry Entry, Action Redo, Action Undo);


// CHECKPOINT
// A name that the user has given to the document as it was after one step, which is number "Index"
// in the history.
//
public record Checkpoint(string Name, int Index);


// HISTORY PLACE
// Where undo or redo changed something, or where the user has been, for PlaceTrail: an entry and a
// position in its text. Entry is null for the title. Top is how far down the window the entry was,
// or null if that isn't known.
//
public record HistoryPlace(TextEntry Entry, int Position, double? Top = null);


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

    // Called before a change is recorded, to change whatever else has to change with it, so that
    // all of it is one step. It can be null.
    public Action Settling { private get; set; }

    // Called after undo or redo, to change what can't be as it was. That is part of the step that
    // it went to. It can be null.
    public Action Restored { private get; set; }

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
    // Starts with the document as it is now, which "description" describes. "clock" is null for the
    // real time.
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
        Record(null, null, null);
    }


    // RECORD
    // Does the same. "moved" is the entry that the user has moved, or null. "description" is what
    // to call the step, or null to describe what is different. "effect" is what else was done,
    // which makes it a step even if the document is the same, or null.
    //
    void Record(TextEntry moved, string description, HistoryEffect effect) {
        if(isBusy) return;
        if(Settling is not null) RunBusy(Settling);
        DocumentState last = steps[Index].State;
        DocumentState now = DocumentState.Read(document, last);
        if(now.IsSame(last) && effect is null) {
            steps[Index].State = now;
            return;
        }

        var change = new ScriptChange(last, now, moved);
        DateTimeOffset time = clock.GetUtcNow();
        bool isMore = CanUndo && effect is null && (!last.IsSettled ||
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
                Effect      = effect,
            });
            Index++;
        }
        Changed?.Invoke();
    }


    // REMOVE IF NOTHING
    // Removes the current step if the document is the same after it as before it, and it did
    // nothing else. Returns whether it was. Its checkpoints go to the step before.
    //
    bool RemoveIfNothing() {
        if(!CanUndo || steps[Index].Effect is not null ||
           !steps[Index].State.IsSame(steps[Index - 1].State)) {
            return false;
        }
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
    // Makes everything that "change" does one step. "moved" is the entry that it moves, so that the
    // step can say so, or null. "description" is what to call the step, or null to describe what is
    // different.
    //
    public void Do(Action change, TextEntry moved = null, string description = null) {
        Break();
        RunBusy(change);
        Record(moved, description, null);
        if(!isBusy) typing = null;
    }


    // DO TYPING
    // Does the same for a letter that starts a new entry, so that those that are typed in it next
    // are part of the step.
    //
    public void DoTyping(Action change) {
        Break();
        RunBusy(change);
        DocumentState last = steps[Index].State;
        Record();
        if(!isBusy) typing = new ScriptChange(last, steps[Index].State);
    }


    // DO WITH EFFECT
    // Does the same for a change that also does something else, and returns that. It can't be part
    // of another change.
    //
    public void DoWithEffect(Func<HistoryEffect> change, string description) {
        Break();
        HistoryEffect effect = null;
        RunBusy(() => effect = change());
        Record(null, description, effect);
        typing = null;
    }


    // AMEND
    // Makes a change that tidies up after the user part of the step that the document is at, rather
    // than something to undo. The steps that are undone are kept, as the user hasn't done anything
    // instead of them.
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
    // The name can be in upper or lower case. Returns null if there is none.
    //
    public Checkpoint FindCheckpoint(string name) {
        return Checkpoints.FirstOrDefault(
            checkpoint => checkpoint.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
    }


    // ADD CHECKPOINT
    // Names the document as it is now. This isn't a change to it, so what is undone can still be
    // redone. Throws if the name is blank or taken.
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
    // Leaves the steps that the checkpoints were on.
    //
    public void DeleteCheckpoints(IReadOnlyCollection<string> names) {
        foreach(HistoryStep step in steps.Where(step => step.Checkpoints.Any(names.Contains))) {
            step.Checkpoints = step.Checkpoints.Where(name => !names.Contains(name)).ToList();
        }
        Changed?.Invoke();
    }


    // RUN BUSY
    // Makes a change without recording what happens meanwhile. It can be part of another change.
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
    // Undoes or redoes as many steps as it takes to make the document what it was after the step
    // with this index. Returns where that changed it, or null if there is nothing to do. Throws if
    // one of the steps did something else that can't be undone or redone now. The document is then
    // at that step, with the others done.
    //
    public HistoryPlace GoTo(int index) {
        Break();
        if(isBusy || index < 0 || index >= steps.Count || index == Index) return null;
        int first = Index;
        Exception problem = RunEffects(index, out int reached, out TextEntry entry);
        if(reached == first) throw problem;
        DocumentState from = steps[first].State, to = steps[reached].State;
        RunBusy(() => {
            to.Restore(document);
            Restored?.Invoke();
        });
        steps[reached].State = DocumentState.Read(document, to);
        Index = reached;
        for(int i = 0; i < steps.Count; i++) steps[i].IsUndone = i > Index;
        Changed?.Invoke();
        if(problem is not null) throw problem;
        return to.IsSame(from) && document.Entries.Contains(entry)
            ? new HistoryPlace(entry, 0) : new ScriptChange(from, to).Place;
    }


    // RUN EFFECTS
    // Undoes or redoes what the steps from here to the one with this index did besides changing the
    // document. "reached" is the step that this got to, and "entry" is what the last effect was
    // about, or null. Returns what kept it from going further, or null.
    //
    Exception RunEffects(int index, out int reached, out TextEntry entry) {
        reached = Index;
        entry = null;
        try {
            while(reached != index) {
                bool isUndo = index < reached;
                HistoryEffect effect = steps[isUndo ? reached : reached + 1].Effect;
                (isUndo ? effect?.Undo : effect?.Redo)?.Invoke();
                entry = effect?.Entry ?? entry;
                reached += isUndo ? -1 : 1;
            }
            return null;
        } catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException) {
            return ex;
        }
    }


    // FORGET EFFECTS
    // Has undo and redo only change the document from now on, because what the steps so far did
    // besides that can't be done or undone any more.
    //
    public void ForgetEffects() {
        foreach(HistoryStep step in steps) step.Effect = null;
    }


    // DISCARD EFFECTS
    // Undoes or redoes what was done besides changing the document since "saved", the step at which
    // it was saved, because the user is leaving it without saving the rest. The history can't be
    // used after this. What can't be undone stays as it is.
    //
    public void DiscardEffects(HistoryStep saved) {
        int index = steps.IndexOf(saved);
        if(index >= 0) RunEffects(index, out _, out _);
    }
}
