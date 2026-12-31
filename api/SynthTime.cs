// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Where the notes of synthesized sounds are in time. Places in the music are exact fractions, so
// that parts with different tuplets meet again, and only a clock makes seconds of them.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;


// FRACTION
// An exact number of quarter notes. "Bottom" is above 0, and has no factor in common with "Top".
//
public readonly record struct Fraction {
    public BigInteger Top { get; }
    public BigInteger Bottom { get; }

    public static Fraction Zero { get; } = new(0, 1);


    // CONSTRUCTOR
    // "bottom" has to be above 0.
    //
    public Fraction(BigInteger top, BigInteger bottom) {
        BigInteger common = BigInteger.GreatestCommonDivisor(top, bottom);
        (Top, Bottom) = (top / common, bottom / common);
    }

    public static Fraction operator +(Fraction a, Fraction b) {
        return new Fraction(a.Top * b.Bottom + b.Top * a.Bottom, a.Bottom * b.Bottom);
    }

    public static Fraction operator -(Fraction a, Fraction b) {
        return new Fraction(a.Top * b.Bottom - b.Top * a.Bottom, a.Bottom * b.Bottom);
    }

    public static bool operator >(Fraction a, Fraction b) {
        return a.Top * b.Bottom > b.Top * a.Bottom;
    }

    public static bool operator <(Fraction a, Fraction b) => b > a;


    // TO DOUBLE
    // Returns the number, rounded. Both parts can be too big for a double by themselves.
    //
    public double ToDouble() {
        BigInteger whole = BigInteger.DivRem(Top, Bottom, out BigInteger rest);
        return (double)whole + (double)((rest << 64) / Bottom) / Math.Pow(2, 64);
    }
}


// RUBATO
// How the beat gives way in phrases of "Beats" quarter notes, the first of which is at "Start".
// Each starts a little slowly, moves on in its middle and broadens at its end, where a beat is
// "Amount" times as long again. At 0, which is the default, every beat is the same.
//
public readonly record struct Rubato(Fraction Start, double Amount, double Beats) {
    // How much of the slowness at the end of a phrase there is at its start.
    const double Opening = 0.4;

    // STRETCH
    // Returns how many even quarter notes it takes to get from "Start" to the place. A whole phrase
    // takes as many as it has, so that rubato never makes the music drift.
    //
    public double Stretch(Fraction place) {
        double beats = (place - Start).ToDouble();
        if(Amount == 0) return beats;
        double phrase = Math.Floor(beats / Beats), x = beats / Beats - phrase;
        // This adds up x^4 + Opening * (1 - x)^4, less its average, which is what a beat is longer
        // by. It is divided by what that is at the end of a phrase.
        const double average = (1 + Opening) / 5;
        double longer = (Math.Pow(x, 5) + Opening * (1 - Math.Pow(1 - x, 5))) / 5 - average * x;
        return beats + Beats * Amount * longer / (1 - average);
    }
}


// METER
// A time signature: each bar has "Beats" beats, of which "Unit" make a whole note. The first bar is
// at "Start".
//
public readonly record struct Meter(Fraction Start, int Beats, int Unit) {
    public static Meter Common { get; } = new(Fraction.Zero, 4, 4);

    public double QuartersPerBar => 4.0 * Beats / Unit;

    // Whether its beats go in threes, as in 6/8.
    public bool IsInThrees => Unit >= 8 && Beats > 3 && Beats % 3 == 0;

    // Returns how many bars there are up to the place.
    public Fraction BarsTo(Fraction place) {
        Fraction quarters = place - Start;
        return new Fraction(quarters.Top * Unit, quarters.Bottom * 4 * Beats);
    }

    // FIND BEAT
    // Returns which beat of its bar the place is on, from 1 up, and whether it is halfway from
    // there to the next one. Returns null if it is anywhere else, such as on a note of a triplet.
    //
    public (int Beat, bool IsOff)? FindBeat(Fraction place) {
        Fraction quarters = place - Start;
        var halves = new Fraction(quarters.Top * Unit, quarters.Bottom * 2);
        if(!halves.Bottom.IsOne) return null;
        int half = (int)(halves.Top % (2 * Beats));
        return (half / 2 + 1, half % 2 == 1);
    }
}


// SYNTH ACCENT
// Which notes are stressed, and by how much, as the others are softer. "Amount" is from 0 to 1.
// "Beats" are the ones that are stressed, each on the beat or halfway to the next one, where beat 0
// is all of them. If it is null, they are those that the time signature suggests.
//
public record SynthAccent(double Amount, IReadOnlyList<(int Beat, bool IsOff)> Beats) {
    // How loud a note sounds that isn't stressed, with the most that the amount can be.
    const double Softest = 0.5;

    // The last beat that it needs a bar to have.
    public int LastBeat => Beats is null ? 0 : Beats.Max(beat => beat.Beat);


    // STRENGTH AT
    // Returns how loud a note that starts at the place sounds, where 1 is one that is stressed.
    //
    public double StrengthAt(Fraction place, Meter meter) {
        if(Amount == 0) return 1;
        return 1 - Amount * (1 - Softest) * (1 - StressOf(meter.FindBeat(place), meter));
    }

    // Returns how much a place on a beat, or halfway to the next, is stressed, from 0 to 1. For any
    // other, "found" is null.
    public double StressOf((int Beat, bool IsOff)? found, Meter meter) {
        if(found is not (int beat, bool isOff)) return 0;
        if(Beats is null) return FindUsual((beat, isOff), meter);
        return Beats.Contains((beat, isOff)) || Beats.Contains((0, isOff)) ? 1 : 0;
    }

    // Returns the same for the beats that the time signature suggests.
    public static double FindUsual((int Beat, bool IsOff) found, Meter meter) {
        (int beat, bool isOff) = found;
        if(isOff) return 0;
        if(beat == 1) return 1;
        return meter.IsInThrees && beat % 3 == 1 || meter.Beats == 4 && beat == 3 ? 0.5 : 0;
    }
}


// SYNTH CLOCK
// Says when each place in the music is heard. At the place "Start" it is "Seconds", and the tempo
// is "Tempo" quarter notes a minute. That stays so or, if "RampBeats" is above 0, changes evenly to
// "EndTempo" over that many quarter notes, where another clock has to take over. "Rubato" stretches
// all of these quarter notes, also those of the ramp.
//
public record SynthClock(Fraction Start, double Seconds, double Tempo, double EndTempo = 0,
                         double RampBeats = 0, Rubato Rubato = default) {

    // SECONDS AT
    // Returns when the place is heard, in seconds. It is worked out from the start of the clock
    // each time, so that nothing adds up to an error.
    //
    public double SecondsAt(Fraction place) {
        double beats = BeatsTo(place);
        if(RampBeats == 0 || Tempo == EndTempo) return Seconds + 60 * beats / Tempo;
        double change = (EndTempo - Tempo) / RampBeats;
        return Seconds + 60 / change * LogOnePlus(change * beats / Tempo);
    }

    // Returns how many quarter notes there are from the start of the clock, after the rubato.
    public double BeatsTo(Fraction place) {
        return Rubato.Amount == 0 ? (place - Start).ToDouble()
                                  : Rubato.Stretch(place) - Rubato.Stretch(Start);
    }

    // Returns the logarithm of 1 + "x", also if "x" is so small that adding it to 1 loses most of
    // it, as Kahan found.
    static double LogOnePlus(double x) {
        double sum = 1 + x;
        return sum == 1 ? x : Math.Log(sum) * x / (sum - 1);
    }
}
