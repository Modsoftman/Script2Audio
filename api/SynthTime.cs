// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Where the notes of synthesized sounds are in time. Places in the music are exact fractions, so
// that parts with different tuplets meet again, and only a clock makes seconds of them.

using System;
using System.Numerics;


// FRACTION
// An exact number of quarter notes. "Bottom" is above 0, and has no factor in common with "Top".
//
public readonly record struct Fraction {
    public BigInteger Top { get; }
    public BigInteger Bottom { get; }

    public static Fraction Zero { get; } = new(0, 1);


    // CONSTRUCTOR
    // Is for "top" divided by "bottom", which has to be above 0.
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


// SYNTH CLOCK
// Says when each place in the music is heard. At the place "Start" it is "Seconds", and the tempo
// is "Tempo" quarter notes a minute. That stays so or, if "RampBeats" is above 0, changes evenly to
// "EndTempo" over that many quarter notes, where another clock has to take over.
//
public record SynthClock(Fraction Start, double Seconds, double Tempo, double EndTempo = 0,
                         double RampBeats = 0) {

    // SECONDS AT
    // Returns when "place" is heard, in seconds. It is worked out from the start of the clock each
    // time, so that nothing adds up to an error.
    //
    public double SecondsAt(Fraction place) {
        double beats = (place - Start).ToDouble();
        if(RampBeats == 0 || Tempo == EndTempo) return Seconds + 60 * beats / Tempo;
        double change = (EndTempo - Tempo) / RampBeats;
        return Seconds + 60 / change * LogOnePlus(change * beats / Tempo);
    }

    // Returns the logarithm of 1 + "x", also if "x" is so small that adding it to 1 loses most of
    // it, as Kahan found.
    static double LogOnePlus(double x) {
        double sum = 1 + x;
        return sum == 1 ? x : Math.Log(sum) * x / (sum - 1);
    }
}
