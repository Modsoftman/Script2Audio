// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// When the metronome ticks, for tapping a rhythm.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

// How many beats a bar is felt in: only the main ones, those of the time signature, or twice those.
public enum BeatFeel { Half, Normal, Double }


// METRONOME BEAT
// A beat that the metronome gives, which is on "Beat" of the time signature, from 1 up, or halfway
// from there to the next one. "Place" is in quarter notes from the start of the bar.
//
public readonly record struct MetronomeBeat(Fraction Place, int Beat, bool IsOff) {
    // As it is in an a= of the notation, such as 2&.
    public string Word => $"{Beat}{(IsOff ? "&" : "")}";
}


// METRONOME
// The beats of a bar. Without a time signature, "meter" is null, and all of them are the same.
//
public class Metronome {
    readonly Meter? meter;

    public BeatFeel Feel { get; }

    // Those of one bar, or of four quarter notes without a time signature.
    public IReadOnlyList<MetronomeBeat> Beats { get; }

    // How many quarter notes a bar is long.
    public Fraction Bar { get; }

    public Metronome(Meter? meter, BeatFeel feel) {
        (this.meter, Feel) = (meter, feel);
        Meter own = meter ?? Meter.Common;
        Bar = new Fraction(4 * own.Beats, own.Unit);
        IEnumerable<int> beats = Enumerable.Range(1, own.Beats);
        if(feel == BeatFeel.Half) {
            beats = beats.Where(beat => SynthAccent.FindUsual((beat, false), own) > 0);
        }
        Beats = beats.SelectMany(beat => feel == BeatFeel.Double
                                     ? [MakeBeat(beat, false), MakeBeat(beat, true)]
                                     : new[] { MakeBeat(beat, false) }).ToList();

        MetronomeBeat MakeBeat(int beat, bool isOff) =>
            new(new Fraction(4 * (2 * beat - (isOff ? 1 : 2)), 2 * own.Unit), beat, isOff);
    }

    // How many quarter notes the notes last that a beam joins: those of a beat, or of three in 6/8
    // and the like.
    public double BeamLength => meter switch {
        { IsInThrees: true } own => 12.0 / own.Unit,
        Meter own                => Math.Max(1, 4.0 / own.Unit),
        null                     => 1,
    };

    // How a bar is usually felt. 6/8 and the like go in threes.
    public static BeatFeel FindUsualFeel(Meter? meter) =>
        meter is { IsInThrees: true } ? BeatFeel.Half : BeatFeel.Normal;


    // FIND STRONG
    // Returns the beats that are strong at first: those that the accents of the recipe stress, or
    // else the first one. There are none without a time signature.
    //
    public IReadOnlyList<MetronomeBeat> FindStrong(SynthAccent accent) {
        if(meter is not Meter own) return [];
        if(accent is null || accent.Amount == 0) return [Beats[0]];
        return Beats.Where(beat => accent.StressOf((beat.Beat, beat.IsOff), own) > 0).ToList();
    }


    // How many taps it takes to find how late they are.
    public const int FewestTaps = 6;


    // FIND DELAY
    // Returns how late the taps are, if the user pressed a key on every beat, and let it go halfway
    // to the next one. Returns null if they are too few or too uneven for that. The delay that
    // "tapped" has already doesn't count. This has to be in double time.
    //
    public TapDelay? FindDelay(TappedRhythm tapped) {
        if(tapped.Taps.Count < FewestTaps) return null;
        double beat = 60 / tapped.Tempo;
        double? down = FindLateness(tapped.Taps.Select(tap => tap.Start / beat), false, beat);
        double? up = FindLateness(tapped.Taps.Select(tap => tap.End / beat), true, beat);
        return down is null || up is null ? null
                                          : new TapDelay(down.Value * beat, up.Value * beat);
    }

    // Returns how many quarter notes after the beats, or after what is between them, most of the
    // places are, or null if they are too uneven. "beat" is how many seconds a quarter note is.
    double? FindLateness(IEnumerable<double> places, bool isOff, double beat) {
        // Late is much more likely than early, so more than half of the way to the next one can
        // still be that.
        const double MostLate = 0.75, Even = 0.1, EvenPart = 0.75;
        // Nobody gets more even than this by tapping faster, in seconds.
        const double LeastEven = 0.06;
        double even = Math.Max(Even, LeastEven / beat);
        double bar = Bar.ToDouble();
        List<double> late = places.Select(place => {
            List<double> beats = FindTicks(place - 2 * bar, place + 2 * bar)
                .Where(tick => tick.Beat.IsOff == isOff).Select(tick => tick.Place).ToList();
            double last = beats.Last(own => own <= place), next = beats.First(own => own > place);
            return place - last < MostLate * (next - last) ? place - last : place - next;
        }).Order().ToList();
        double middle = late[late.Count / 2];
        return late.Count(own => Math.Abs(own - middle) <= even) >= EvenPart * late.Count
            ? middle : null;
    }


    // DESCRIBE LENGTH
    // Returns how long that is, such as "2 bars and 1 beat", or in quarter notes if there is no
    // time signature.
    //
    public string DescribeLength(Fraction length) {
        double quarters = length.ToDouble();
        if(meter is not Meter own) return Count(quarters, "quarter note");
        double bar = Bar.ToDouble(), bars = Math.Floor(quarters / bar + 1e-9);
        double beats = (quarters - bars * bar) * own.Unit / 4;
        if(beats < 1e-6) return Count(bars, "bar");
        return (bars > 0 ? Count(bars, "bar") + " and " : "") + Count(beats, "beat");

        static string Count(double number, string what) => string.Create(
            CultureInfo.InvariantCulture, $"{number:0.##} {what}{(number == 1 ? "" : "s")}");
    }


    // FIND FIRST BAR
    // Returns where the bar starts that the first tap is in, if that is at "place", in quarter
    // notes after the count-in. Up to half a step early, a tap is for the bar that is coming.
    // Returns null if it is still during the count-in.
    //
    public double? FindFirstBar(double place, Fraction step) {
        double bar = Bar.ToDouble(), first = Math.Floor((place + step.ToDouble() / 2) / bar);
        return first < 0 ? null : first * bar;
    }


    // FIND TICKS
    // Returns the beats from "from" up to but not at "to", with their places, all in quarter notes
    // from the start of the rhythm, before which they are negative. That is the start of a bar.
    //
    public IEnumerable<(double Place, MetronomeBeat Beat)> FindTicks(double from, double to) {
        double bar = Bar.ToDouble();
        // Places that come from a fraction can be a little off.
        const double Close = 1e-9;
        for(double i = Math.Floor(from / bar); i * bar < to; i++) {
            foreach(MetronomeBeat beat in Beats) {
                double place = i * bar + beat.Place.ToDouble();
                if(place >= from - Close && place < to - Close) yield return (place, beat);
            }
        }
    }
}
