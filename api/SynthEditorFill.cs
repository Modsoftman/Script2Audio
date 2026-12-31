// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Filling in the notes of a rhythm in the Synthesize dialog: each key that is clicked goes in the
// next note, which keeps its duration.

using System;
using System.Collections.Generic;
using System.Linq;


// NOTES TO FILL
// The notes of a rhythm, by where each starts in the text: all of them, in order, those that still
// have to be filled in, and the one that the next key is for, which is one of them.
//
public record NotesToFill(IReadOnlyList<int> All, IReadOnlyList<int> Left, int Current) {
    // Which one the current one is, from 1 up.
    public int Number => All.TakeWhile(start => start != Current).Count() + 1;


    // MOVE
    // Returns the same notes after the text has changed. "find" says where one starts then, or null
    // if it is gone. If the current one is, the next one that is left takes its place. Returns null
    // if all of them are gone.
    //
    public NotesToFill Move(Func<int, int?> find) {
        List<int> all = MoveAll(All), left = MoveAll(Left);
        if(all.Count == 0) return null;
        int current = find(Current) ?? MoveAll(Left.Where(start => start > Current))
            .Concat(left).Append(all[^1]).First();
        return new NotesToFill(all, left, current);

        List<int> MoveAll(IEnumerable<int> starts) =>
            starts.Select(find).OfType<int>().Distinct().ToList();
    }
}


public partial class SynthEditor {
    // The notes that are being filled in, or null. "fills" has them for each text that there was
    // since that started, so that undo brings back what was left, also once all of them are done.
    NotesToFill fill;
    readonly Dictionary<string, NotesToFill> fills = [];

    // The notes that are being filled in, or null if none are.
    public NotesToFill Fill {
        get => fill;
        private set {
            fill = value;
            fills[Text] = value;
        }
    }

    // Where the note is that the next key is for, or null.
    public (int Start, int End)? CurrentPlace =>
        CurrentNote is Note note ? (note.Start, note.End) : null;

    // Where the notes are that still have to be filled in.
    public IReadOnlyList<(int Start, int End)> NotesLeft => fill is null ? []
        : Notes.Where(note => fill.Left.Contains(note.Start))
               .Select(note => (note.Start, note.End)).ToList();

    // Whether the key that is clicked next replaces what the current note has.
    public bool IsCurrentLeft => fill is not null && fill.Left.Contains(fill.Current);

    // Whether notes are selected that can be filled in, which rests can't.
    public bool CanFill => fill is null && Kind is { IsMusic: true } &&
        NextInstrument is not null && SelectionStart < SelectionEnd &&
        Selected.Exists(note => !note.IsRest);

    public bool CanGoBack => fill is not null && fill.Current != fill.All[0];
    public bool CanSkip => FindNext() is not null;


    // START FILL
    // Has the next keys go in the notes that are selected, one after the other. CanFill has to be
    // true.
    //
    public void StartFill() {
        StartFill(Selected.Where(note => !note.IsRest).Select(note => note.Start).ToList());
    }

    void StartFill(IReadOnlyList<int> starts) {
        fills.Clear();
        EndChord();
        Fill = new NotesToFill(starts, starts, starts[0]);
        SelectCurrent();
    }

    // Leaves the rest of the notes as they are.
    public void StopFill() {
        fills.Clear();
        fill = null;
        EndChord();
        Set(Text, SelectionEnd, SelectionEnd);
    }

    // Selects the note that the next key is for, if there is one.
    public void SelectCurrent() {
        if(CurrentNote is Note note) Set(Text, note.Start, note.End);
    }

    // Makes the note that the cursor touches the current one, if it is one of those to fill in.
    public void FollowCursor() {
        if(fill is null || Selected is not [Note note, ..] || note.Start == fill.Current ||
           !fill.All.Contains(note.Start)) {
            return;
        }
        Fill = fill with { Current = note.Start };
    }

    // These go to another note, whether it still has to be filled in or not.
    public void GoBack() {
        if(CanGoBack) GoTo(fill.All.Last(start => start < fill.Current));
    }

    public void Skip() {
        if(FindNext() is int start) GoTo(start);
    }

    // After the last one come those that were skipped.
    int? FindNext() => fill?.All.Where(start => start > fill.Current)
        .Concat(fill.Left.Where(start => start < fill.Current)).Cast<int?>().FirstOrDefault();

    void GoTo(int start) {
        EndChord();
        Fill = fill with { Current = start };
        SelectCurrent();
    }


    // GO ON
    // Goes to the next note that still has to be filled in or, after the last, the first one that
    // was skipped. If there is none, filling in is over, and the cursor goes after the notes.
    //
    public void GoOn() {
        if(fill is null) return;
        if(fill.Left.Count > 0) {
            GoTo(fill.Left.Where(start => start > fill.Current).Append(fill.Left[0]).First());
            return;
        }
        int end = Notes.Find(note => note.Start == fill.All[^1])?.End ?? SelectionEnd;
        EndChord();
        // At the end of the text, the next note goes after a blank, as Insert leaves it.
        if(Text[end..] == " ") end++;
        Fill = null;
        Set(Text, end, end);
    }


    // FINISH CHORD
    // Has the next key start another chord. If the last one was for a note that is filled in, goes
    // on to the next of those, and returns true.
    //
    public bool FinishChord() {
        bool isFilled = fill is not null && chordStart == fill.Current && !IsCurrentLeft;
        EndChord();
        if(isFilled) GoOn();
        return isFilled;
    }

    Note CurrentNote => fill is null ? null : Notes.Find(note => note.Start == fill.Current);


    // PRESS IN FILL
    // Puts the key in the current note, or for a chord, adds it to there or takes it out. The note
    // keeps its duration, and its tie if it can. It stays the current one, for the user to hear it
    // before GoOn.
    //
    bool PressInFill(int key, bool isChord) {
        if(CurrentNote is not Note note) return false;
        bool isJoining = isChord && !IsCurrentLeft &&
                         (IsInChord && Target?.Start == note.Start ||
                          IsMakingChord && chordStart == note.Start);
        if(!isJoining && !IsGliding) {
            EndChord();
            SelectCurrent();
        }
        if(NextInstrument is null) return false;
        if(isJoining && note.Tones.Count == 1 &&
           SynthRecipe.ReadKey(note.Tones[0], Hits) == key) {
            // Without the note, all that comes after it would be too early.
            Fill = fill with { Left = [..fill.Left.Append(note.Start).Order()] };
            EndChord();
            SelectCurrent();
            return false;
        }
        bool isHeard = PressHere(key, isChord);
        // Something else can have taken the place of the note, as when it was in a wrong recipe.
        if(!isHeard || CurrentNote is not Note filled) return isHeard;
        if(note.IsTied && !filled.IsTied) KeepTie(filled);
        MarkFilled();
        return true;
    }

    // Ties the note as it was before, unless that would now be a mistake.
    void KeepTie(Note note) {
        if(Mistake is not null) return;
        (string text, int start, int end) = (Text, SelectionStart, SelectionEnd);
        Replace(note.End, note.End, SynthTune.Tie);
        if(Mistake is not null) Set(text, start, end);
        if(chordStart is not null) chordState = State;
    }

    // Takes out the current note, with its time.
    void DeleteInFill() {
        if(CurrentNote is not Note note) return;
        DeleteWord(note.Start, note.End);
        if(fill?.Left.Count == 0) {
            GoOn();
        } else {
            SelectCurrent();
        }
    }

    void MarkFilled() {
        Fill = fill with { Left = [..fill.Left.Where(start => start != fill.Current)] };
    }

    // Makes a rest of the current note, which is as long.
    void RestInFill() {
        if(CurrentNote is not Note note) return;
        CutTie(note.Start);
        note = CurrentNote;
        Replace(note.Start, note.End,
                WriteNote([SynthTune.Rest], note.IsWait ? "" : note.Length, isTied: false));
        MarkFilled();
        GoOn();
    }


    // FOLLOW TEXT
    // Is for when the text has become "text" in another way than through Replace, as when the user
    // types. A note whose tones were changed counts as filled in.
    //
    NotesToFill FollowText(string text) {
        if(fills.TryGetValue(text, out NotesToFill known)) return known;
        if(fill is null) return null;
        string old = Text;
        int shorter = Math.Min(old.Length, text.Length), start = 0, end = 0;
        while(start < shorter && old[start] == text[start]) start++;
        while(end < shorter - start && old[^(end + 1)] == text[^(end + 1)]) end++;
        Dictionary<int, Note> before = Notes.ToDictionary(note => note.Start);
        Text = text;
        Dictionary<int, Note> after = Notes.ToDictionary(note => note.Start);
        Text = old;
        NotesToFill moved = fill.Move(Find);
        List<int> left = fill.Left.Where(place => Find(place) is int found &&
                before[place].Tones.SequenceEqual(after[found].Tones))
            .Select(place => Find(place).Value).ToList();
        return left.Count == 0 ? null : moved with { Left = left };

        int? Find(int place) {
            int? found = place >= old.Length - end ? place + text.Length - old.Length
                       : place <= start            ? place : null;
            return found is int own && after.ContainsKey(own) ? own : null;
        }
    }

    // Returns what "before" is after "text" was put in place of "old", which started at "start".
    // That can have a note of "old" in it, as when braces go around it.
    NotesToFill FollowReplace(NotesToFill before, int start, string old, string text) {
        HashSet<int> starts = Notes.Select(note => note.Start).ToHashSet();
        int inner = old == "" ? -1 : text.IndexOf(old);
        return before.Move(place => {
            int end = start + old.Length;
            int? found = place >= end                       ? place + text.Length - old.Length
                       : place < start                      ? place
                       : text == ""                         ? null
                       : place == start && starts.Contains(place) ? place
                       : inner >= 0                         ? place + inner : null;
            return found is int own && starts.Contains(own) ? own : null;
        });
    }
}
