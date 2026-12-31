// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// A rhythm without its notes, which is tapped, drawn or typed before it goes in the recipe of a
// synthesized sound. All its places are in quarter notes from its start.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;


// RHYTHM GRID
// Where the notes of a rhythm can start and end: every "Step" quarter notes from the start of each
// bar, whose last step is shorter if they don't fit. A bar is "Bar" long, and the rhythm starts
// with one.
//
public record RhythmGrid(Fraction Step, Fraction Bar) {
    // For a rhythm without a time signature.
    public static RhythmGrid Plain(Fraction step) => new(step, new Fraction(4, 1));

    // Returns the place that is nearest.
    public Fraction Snap(double place) {
        if(place <= 0) return Fraction.Zero;
        Fraction before = Floor(place), after = Next(before);
        return place - before.ToDouble() < after.ToDouble() - place ? before : after;
    }

    // Returns the last place that isn't after this one.
    public Fraction Floor(double place) {
        Fraction start = Times(Bar, (BigInteger)Math.Floor(place / Bar.ToDouble()));
        double rest = place - start.ToDouble();
        var steps = (BigInteger)Math.Floor(rest / Step.ToDouble());
        Fraction found = start + new Fraction(Step.Top * steps, Step.Bottom);
        return found < Fraction.Zero ? Fraction.Zero : found;
    }

    // Returns the first place after this one.
    public Fraction Next(Fraction place) {
        Fraction start = Times(Bar, Divide(place, Bar));
        Fraction next = start + Times(Step, Divide(place - start, Step) + 1), end = start + Bar;
        return next < end ? next : end;
    }

    // Returns the last place before this one, which has to be above 0.
    public Fraction Previous(Fraction place) {
        Fraction start = Times(Bar, Divide(place, Bar));
        if(place == start) start -= Bar;
        Fraction last = start + Times(Step, Divide(place - start, Step));
        return last == place ? last - Step : last;
    }

    // Returns how many times "part" goes in "whole", rounded down. Neither is negative.
    static BigInteger Divide(Fraction whole, Fraction part) =>
        whole.Top * part.Bottom / (whole.Bottom * part.Top);

    static Fraction Times(Fraction part, BigInteger count) => new(part.Top * count, part.Bottom);
}


// A note or a rest, and how many quarter notes it is long.
public readonly record struct RhythmPart(Fraction Length, bool IsRest);


// RHYTHM
// Notes and rests, one after the other. It never changes, and what edits it returns another one.
// The changes that are for the mouse leave everything else where it is in time. Places that come
// from the mouse are rounded to a grid.
// If "AreDrums" is true, each note goes on until the next one, as only its start can be heard.
//
public class Rhythm {
    const string Rest = SynthTune.Rest, RestLength = Rest + ":";

    public IReadOnlyList<RhythmPart> Parts { get; }
    public bool AreDrums { get; }

    // Where each note starts and ends, without the rests.
    public IReadOnlyList<(Fraction Start, Fraction End)> Notes { get; }

    // How long all of it is, with the rests at its end.
    public Fraction Length { get; }

    public Rhythm(IEnumerable<RhythmPart> parts, bool areDrums = false) {
        (Parts, AreDrums) = (parts.ToList(), areDrums);
        var notes = new List<(Fraction, Fraction)>();
        Fraction place = Fraction.Zero;
        foreach(RhythmPart part in Parts) {
            Fraction end = place + part.Length;
            if(!part.IsRest) notes.Add((place, end));
            place = end;
        }
        (Notes, Length) = (notes, place);
    }


    // CONSTRUCTOR
    // Puts rests between the notes, which have to be in order, and up to "length".
    //
    public Rhythm(IEnumerable<(Fraction Start, Fraction End)> notes, Fraction length, bool areDrums)
        : this(Fill(notes, length), areDrums) {
    }

    static List<RhythmPart> Fill(IEnumerable<(Fraction Start, Fraction End)> notes,
                                 Fraction length) {
        var parts = new List<RhythmPart>();
        Fraction place = Fraction.Zero;
        foreach((Fraction start, Fraction end) in notes) {
            if(place < start) parts.Add(new RhythmPart(start - place, true));
            parts.Add(new RhythmPart(end - start, false));
            place = end;
        }
        if(place < length) parts.Add(new RhythmPart(length - place, true));
        return parts;
    }


    // As text

    // The lengths as they are typed, such as 4 8 8 R:4 2.
    public string Text => string.Join(' ', Parts.Select(
        part => (part.IsRest ? RestLength : "") + WriteLength(part.Length)));


    // TRY PARSE
    // Reads lengths as Text has them, with any blanks between them. Returns null if there is a
    // mistake, which "blamed" says the place of. Without any words, it is a rhythm without notes.
    //
    public static Rhythm TryParse(string text, bool areDrums, out string mistake,
                                  out (int Start, int End) blamed) {
        (mistake, blamed) = (null, default);
        var parts = new List<RhythmPart>();
        for(int i = 0; i < text.Length; i++) {
            if(char.IsWhiteSpace(text[i])) continue;
            int end = i;
            while(end < text.Length && !char.IsWhiteSpace(text[end])) end++;
            string word = text[i..end];
            bool isRest = word == Rest || word.StartsWith(RestLength);
            string length = word == Rest ? SynthTune.DefaultLength
                          : isRest       ? word[RestLength.Length..] : word;
            mistake = SynthTuneReader.ReadNoteLength(length, word, out Fraction beats);
            if(mistake is not null) {
                blamed = (i, end);
                return null;
            }
            parts.Add(new RhythmPart(beats, isRest));
            i = end;
        }
        return new Rhythm(parts, areDrums);
    }


    // WRITE LENGTH
    // Returns the simplest word for this many quarter notes in the notation, such as 4. or 8*5.
    //
    public static string WriteLength(Fraction length) {
        if(FindNote(length) is string plain) return plain;
        if(FindNote(new Fraction(length.Top * 2, length.Bottom * 3)) is string dotted) {
            return dotted + ".";
        }
        if(FindNote(new Fraction(length.Top * 3, length.Bottom * 2)) is string third) {
            return third + "t";
        }
        if(!length.Bottom.IsPowerOfTwo) return $"4*{length.Top}/{length.Bottom}";
        (BigInteger count, BigInteger note) = (length.Top, length.Bottom * 4);
        while(count.IsEven && !note.IsOne) (count, note) = (count / 2, note / 2);
        return $"{note}*{count}";

        // Returns the number of the note that is this long, if there is one.
        static string FindNote(Fraction length) {
            var part = new Fraction(4 * length.Bottom, length.Top);
            return part.Bottom.IsOne && part.Top.IsPowerOfTwo ? part.Top.ToString() : null;
        }
    }


    // Changing it with the mouse

    // MOVE END
    // Has the note end at the place, but at least a step after its start, and not after the next
    // note starts. Drums end where the next one starts, so for those only the last can change.
    //
    public Rhythm MoveEnd(int note, double place, RhythmGrid grid) {
        (Fraction start, Fraction old) = Notes[note];
        bool isLast = note == Notes.Count - 1;
        if(AreDrums && !isLast) return this;
        Fraction end = Max(grid.Snap(place), grid.Next(start));
        if(!isLast) end = Min(end, Notes[note + 1].Start);
        return end == old ? this : Replace(note, start, end);
    }


    // MOVE
    // Has the note start at the place, as far as there is room between the ones beside it, and
    // keeps its length. For drums, the one before it gets longer or shorter instead, and this one
    // ends where it did, unless it is the last and goes past that.
    //
    public Rhythm Move(int note, double place, RhythmGrid grid) {
        (Fraction old, Fraction end) = Notes[note];
        Fraction start = grid.Snap(place), length = end - old;
        if(AreDrums) {
            Fraction least = note == 0 ? Fraction.Zero : grid.Next(Notes[note - 1].Start);
            // It can be shorter than a step already.
            Fraction most = Max(grid.Previous(end), old);
            if(note < Notes.Count - 1) start = Min(start, most);
            start = Max(start, Min(least, old));
            if(!(start < end)) end = grid.Next(start);
            if(start == old) return this;
            var hits = Notes.ToList();
            hits[note] = (start, end);
            // A rest that was typed between them stays one, as far as there is room.
            if(note > 0 && (hits[note - 1].End == old || start < hits[note - 1].End)) {
                hits[note - 1] = (hits[note - 1].Start, start);
            }
            return new Rhythm(hits, Max(Length, end), true);
        }
        if(note < Notes.Count - 1) start = Min(start, Notes[note + 1].Start - length);
        start = Max(start, note == 0 ? Fraction.Zero : Notes[note - 1].End);
        return start == old ? this : Replace(note, start, start + length);
    }


    // ADD
    // Puts a note of one step in the rest that is at the place, or after the end. Returns the same
    // rhythm, and -1 for "note", if there is a note already. For drums, only another hit at
    // the same place counts, as the time that they last can't be heard.
    //
    public Rhythm Add(double place, RhythmGrid grid, out int note) {
        if(AreDrums) return AddHit(grid.Snap(place), grid, out note);
        note = -1;
        double at = Math.Max(0, place);
        if(Notes.Any(own => own.Start.ToDouble() <= at && at < own.End.ToDouble())) return this;
        int before = Notes.Count(own => own.End.ToDouble() <= at);
        Fraction start = grid.Floor(at);
        if(before > 0) start = Max(start, Notes[before - 1].End);
        Fraction end = grid.Next(start);
        if(before < Notes.Count) end = Min(end, Notes[before].Start);
        note = before;
        var notes = Notes.ToList();
        notes.Insert(before, (start, end));
        return new Rhythm(notes, Max(Length, end), AreDrums);
    }

    // Each lasts until the next one, and the last keeps the end that there was.
    Rhythm AddHit(Fraction start, RhythmGrid grid, out int note) {
        note = -1;
        if(Notes.Any(hit => hit.Start == start)) return this;
        note = Notes.Count(hit => hit.Start < start);
        Fraction end = note < Notes.Count ? Notes[note].Start : grid.Next(start);
        if(note > 0) end = Max(end, Notes[note - 1].End);
        var hits = Notes.ToList();
        if(note > 0) hits[note - 1] = (hits[note - 1].Start, start);
        hits.Insert(note, (start, end));
        return new Rhythm(hits, Max(Length, end), true);
    }

    // Makes two notes of one. Returns the same rhythm if no step is inside it near the place.
    public Rhythm Divide(int note, double place, RhythmGrid grid) {
        (Fraction start, Fraction end) = Notes[note];
        Fraction middle = Max(grid.Snap(place), grid.Next(start));
        if(!(middle < end)) middle = grid.Previous(end);
        if(!(start < middle && middle < end)) return this;
        var notes = Notes.ToList();
        notes[note] = (start, middle);
        notes.Insert(note + 1, (middle, end));
        return new Rhythm(notes, Length, AreDrums);
    }

    // Makes a rest of the note. The time of a drum goes to the one before it.
    public Rhythm Delete(int note) {
        var notes = Notes.ToList();
        if(AreDrums && note > 0) notes[note - 1] = (notes[note - 1].Start, notes[note].End);
        notes.RemoveAt(note);
        return new Rhythm(notes, Length, AreDrums);
    }

    Rhythm Replace(int note, Fraction start, Fraction end) {
        var notes = Notes.ToList();
        notes[note] = (start, end);
        return new Rhythm(notes, Max(Length, end), AreDrums);
    }

    static Fraction Min(Fraction a, Fraction b) => b < a ? b : a;
    static Fraction Max(Fraction a, Fraction b) => a < b ? b : a;
}
