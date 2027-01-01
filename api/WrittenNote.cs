// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// How a rhythm is written in sheet music: which signs its notes and rests have, and which of them
// are tied, as no single note is as long as they are together.

using System;
using System.Collections.Generic;
using System.Numerics;


// NOTE SIGN
// How a note or a rest of some length is written: whether its head is hollow, whether it has a
// stem, how many flags are on that and how many dots follow it. "Tuplet" is the number over the
// beam, or 0 for an ordinary note.
//
public readonly record struct NoteSign(bool IsHollow, bool HasStem, int Flags, int Dots,
                                       int Tuplet) {
    const int MostFlags = 8;

    // Returns the sign for that many quarter notes. For a length that has none, such as five
    // eighths, it is the longest that isn't longer.
    public static NoteSign For(Fraction length) => Find(length, out _);

    // "isExact" is false for a length that has no sign.
    public static NoteSign Find(Fraction length, out bool isExact, bool tapped = false) {
        // In lowest terms a dotted note has a string of ones above a power of two. A tuplet
        // such as five in the time of four leaves its odd number in the denominator.
        int flags = tapped ? 4 : MostFlags;
        if(length.Top > 0) {
            int twos = (int)BigInteger.TrailingZeroCount(length.Bottom);
            BigInteger odd = length.Bottom >> twos;
            if(odd == 1 || (length.Top.IsPowerOfTwo && odd <= (tapped ? 3 : 99))) {
                int zeros = (int)BigInteger.TrailingZeroCount(length.Top);
                BigInteger ones = length.Top >> zeros;
                int dots = (int)ones.GetBitLength() - 1;
                int cuts = 2 + twos - zeros - dots + (int)odd.GetBitLength() - 1;
                if((ones + 1).IsPowerOfTwo && (!tapped || dots <= 1) &&
                   cuts >= 0 && cuts <= 2 + flags) {
                    isExact = true;
                    return Make(cuts, dots, odd.IsOne ? 0 : (int)odd);
                }
            }
        }
        isExact = false;
        int halved = 0;
        while(halved < 2 + flags && length < new Fraction(4, 1 << halved)) halved++;
        return Make(halved, 0, 0);

        static NoteSign Make(int cuts, int dots, int tuplet) =>
            new(cuts < 2, cuts > 0, Math.Max(0, cuts - 2), dots, tuplet);
    }
}


// WRITTEN NOTE
// One sign, and where it is. "Note" is the number of the note that it belongs to, or -1 for a
// rest, and "IsTied" is whether that goes on with the next sign.
//
public record WrittenNote(Fraction Start, Fraction End, NoteSign Sign, int Note, bool IsTied) {
    public bool IsRest => Note < 0;

    // WRITE
    // Returns the signs of the whole rhythm. As in sheet music, what goes on into the next bar, or
    // is as long as no single sign, gets several. Drums have only one each, as they can't be tied.
    //
    public static List<WrittenNote> Write(Rhythm rhythm, Fraction bar) {
        var written = new List<WrittenNote>();
        Fraction place = Fraction.Zero;
        int notes = 0;
        foreach(RhythmPart part in rhythm.Parts) {
            Fraction end = place + part.Length;
            int note = part.IsRest ? -1 : notes++;
            if(rhythm.AreDrums && !part.IsRest) {
                NoteSign drum = NoteSign.Find(part.Length, out _, tapped: true);
                written.Add(new WrittenNote(place, end, drum, note, false));
                place = end;
            }
            while(place < end) {
                Fraction next = FindCut(place, end, bar);
                NoteSign sign = NoteSign.Find(next - place, out _, tapped: true);
                written.Add(new WrittenNote(place, next, sign, note, note >= 0 && next < end));
                place = next;
            }
        }
        return written;
    }

    // Returns where the first sign ends of what is between these places.
    static Fraction FindCut(Fraction start, Fraction end, Fraction bar) {
        Fraction barStart = new(Floor(start, bar) * bar.Top, bar.Bottom);
        if(barStart + bar < end) end = barStart + bar;
        NoteSign.Find(end - start, out bool isExact, tapped: true);
        if(isExact) return end;
        // At a beat if possible, as that is the easiest to read, and takes triplets apart from
        // other notes.
        var quarter = new Fraction(1, 1);
        Fraction inBar = start - barStart;
        var beat = new Fraction(Floor(inBar, quarter), 1);
        Fraction next = barStart + beat + quarter;
        if(beat < inBar && next < end) return next;
        var whole = new Fraction(Floor(end - start, quarter), 1);
        if(Fraction.Zero < whole && start + whole < end) return start + whole;
        // Otherwise the longest that fits, from a whole note down. What is shorter than any gets
        // the shortest.
        for(int bottom = 1; bottom <= 64; bottom *= 2) {
            Fraction cut = start + new Fraction(4, bottom);
            if(cut < end) return cut;
        }
        return end;
    }

    // Returns how many times "part" goes in "whole", rounded down. Neither is negative.
    static BigInteger Floor(Fraction whole, Fraction part) =>
        whole.Top * part.Bottom / (whole.Bottom * part.Top);
}
