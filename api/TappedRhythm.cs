// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Makes a rhythm of when keys were pressed and let go, and keeps what was done to it since.

using System;
using System.Collections.Generic;
using System.Linq;

// A key that was tapped, in seconds after the start. The first can be a little before that.
public readonly record struct Tap(double Start, double End);


// How many seconds late keys are pressed and let go.
public readonly record struct TapDelay(double Down, double Up);


// TAPPED RHYTHM
// Everything that was tapped, in order, at "Tempo" quarter notes a minute. "Length" is how long the
// rhythm has to be, in quarter notes, or null for up to the last note. Without a metronome,
// "HasTicks" is false, and the first tap is the start. "Late" is how late all the taps are,
// because the ticks are heard later than the system says.
//
public record TappedRhythm(IReadOnlyList<Tap> Taps, double Tempo, RhythmGrid Grid, Fraction? Length,
                           bool HasTicks, bool AreDrums, TapDelay Late = default) {
    // Keys that are pressed within this many seconds of each other are one note.
    const double Together = 0.03;

    // A gap that is shorter is no rest, as a finger has to come up before it can tap again.
    const double LeastRest = 0.1;

    // How far the grid follows somebody who has no ticks to keep to, as a part of how far off they
    // are. With all of it, one uneven tap would move everything after it.
    const double Following = 0.5;


    // ROUND
    // Returns the notes and rests. "lost" is how many taps had no room before the end, and "places"
    // where on the grid the others were really pressed and let go, in quarter notes.
    //
    public Rhythm Round(out int lost, out IReadOnlyList<(double Start, double End)> places) {
        lost = 0;
        var marks = new List<(double, double)>();
        places = marks;
        double beats = Tempo / 60, shift = 0;
        List<Tap> taps = Join();
        if(!HasTicks && taps.Count > 0) {
            double first = taps[0].Start;
            taps = taps.Select(tap => new Tap(tap.Start - first, tap.End - first)).ToList();
        }
        var notes = new List<(Fraction Start, Fraction End)>();
        var played = new List<Tap>();
        foreach(Tap tap in taps) {
            double place = tap.Start * beats - shift;
            Fraction nearest = Grid.Snap(place), start = nearest;
            if(notes.Count > 0 && !(notes[^1].Start < start)) start = Grid.Next(notes[^1].Start);
            if(Length is Fraction most && !(start < most)) {
                lost++;
                continue;
            }
            double letGo = tap.End * beats - shift;
            Fraction end = Grid.Snap(letGo);
            if(!(start < end)) end = Grid.Next(start);
            notes.Add((start, end));
            played.Add(tap);
            marks.Add((place, letGo));
            if(!HasTicks) shift += Following * (place - nearest.ToDouble());
        }
        for(int i = 0; i < notes.Count; i++) {
            (Fraction start, Fraction end) = notes[i];
            bool isLast = i == notes.Count - 1;
            if(!isLast) {
                Fraction next = notes[i + 1].Start;
                bool hasRest = !AreDrums && end < next &&
                               played[i + 1].Start - played[i].End >= LeastRest;
                if(!hasRest) end = next;
            } else if(AreDrums) {
                end = Length ?? start + new Fraction(1, 1);
            }
            if(Length is Fraction most && most < end) end = most;
            notes[i] = (start, end);
        }
        return new Rhythm(notes, notes.Count == 0 ? Fraction.Zero : Length ?? notes[^1].End,
                          AreDrums);
    }

    public Rhythm Round(out int lost) => Round(out lost, out _);

    // Returns the taps with those that belong together as one, which lasts until the last key of
    // it is let go.
    List<Tap> Join() {
        var taps = new List<Tap>();
        foreach(Tap late in Taps) {
            double start = late.Start - Late.Down;
            var tap = new Tap(start, Math.Max(start, late.End - Late.Up));
            if(taps.Count > 0 && tap.Start - taps[^1].Start < Together) {
                taps[^1] = taps[^1] with { End = Math.Max(taps[^1].End, tap.End) };
            } else {
                taps.Add(tap);
            }
        }
        return taps;
    }
}


// RHYTHM DRAFT
// The rhythm that is being made, with undo. What was tapped can be rounded in another way until the
// rhythm is changed by hand, as that would take back the changes.
//
public class RhythmDraft {
    // "Source" is what was tapped, or null, and "IsChanged" whether the rhythm was changed by hand
    // since then. "IsTyped" is whether that was by typing.
    record State(Rhythm Rhythm, TappedRhythm Source, bool IsChanged, int Lost, bool IsTyped);

    readonly Stack<State> before = new(), after = new();
    State now;

    public Rhythm Rhythm => now.Rhythm;

    // How many taps had no room.
    public int Lost => now.Lost;

    // What the rhythm was rounded from, with the grid of that, or null if there is nothing or it
    // was changed by hand since.
    public TappedRhythm Tapped => now.IsChanged ? null : now.Source;

    // What was tapped last, also if the rhythm was changed since, or null.
    public TappedRhythm LastTapped => now.Source;

    public bool CanUndo => before.Count > 0;
    public bool CanRedo => after.Count > 0;

    public RhythmDraft(bool areDrums) {
        now = new State(new Rhythm([], areDrums), null, false, 0, false);
    }

    // Takes over what was tapped, in place of the rhythm that there was.
    public void Tap(TappedRhythm tapped) => Go(Round(tapped));

    // Rounds what was tapped to another step. Does nothing if the rhythm was changed since.
    public void Round(Fraction step) {
        if(Tapped is null || Tapped.Grid.Step == step) return;
        Go(Round(Tapped with { Grid = Tapped.Grid with { Step = step } }));
    }

    static State Round(TappedRhythm tapped) =>
        new(tapped.Round(out int lost), tapped, false, lost, false);


    // SET DELAY
    // Takes the taps to be that late, and rounds them again unless the rhythm was
    // changed by hand. This is no step for undo. What an undo brings back has the delay of then.
    //
    public void SetDelay(TapDelay delay) {
        if(now.Source is not TappedRhythm source || source.Late == delay) return;
        source = source with { Late = delay };
        now = now.IsChanged ? now with { Source = source } : Round(source);
    }


    // CHANGE
    // Takes over a rhythm that was changed by hand. All that is typed in a row, for which
    // "isTyped" is true, is one step for undo.
    //
    public void Change(Rhythm rhythm, bool isTyped = false) {
        if(rhythm == Rhythm) return;
        var next = new State(rhythm, now.Source, true, 0, isTyped);
        if(isTyped && now.IsTyped) {
            now = next;
            after.Clear();
        } else {
            Go(next);
        }
    }

    // Has what is typed next be another step.
    public void EndTyping() => now = now with { IsTyped = false };

    public void Undo() => Move(before, after);

    public void Redo() => Move(after, before);

    void Go(State next) {
        before.Push(now);
        after.Clear();
        now = next;
    }

    void Move(Stack<State> from, Stack<State> to) {
        if(from.Count == 0) return;
        to.Push(now);
        now = from.Pop() with { IsTyped = false };
    }
}
