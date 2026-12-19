// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// How the volume of a sound changes over time, as the ramp-start and ramp-end options of a cue ask
// for, or by itself where one loop carries on from another.

using System;


// RAMP
// A change from one gain to another, which is what audio is multiplied by. It starts at the place
// Start and takes Length, both in samples of each channel. Before is the change before it, if there
// is one, which this one can interrupt. It is even in volume, as a percentage, or in decibels if
// IsInDecibels, and then it is even in the gain if either end is silence, which has no decibels.
//
public record Ramp(Ramp Before, long Start, long Length, float From, float To,
                   bool IsInDecibels = false) {
    // What both ends are when they are volumes, so that they are only worked out once.
    readonly double fromVolume = Loudness.ToVolume(From), toVolume = Loudness.ToVolume(To);

    // At least the highest gain of this and everything before it.
    public float Most => Math.Max(Math.Max(From, To), Before?.Most ?? 0);


    // AT
    // Returns the gain at "place", or null if nothing has started to change by then.
    //
    public float? At(long place) {
        if(place < Start) return Before?.At(place);
        if(place >= Start + Length) return To;
        float part = (float)(place - Start) / Length;
        if(!IsInDecibels) {
            return (float)Loudness.ToGain(fromVolume + (toVolume - fromVolume) * part);
        }
        if(From <= 0 || To <= 0) return From + (To - From) * part;
        return From * MathF.Pow(To / From, part);
    }


    // STEADY UNTIL
    // Returns the place up to which the gain stays as it is at "place". This is "place" itself if
    // the gain is changing there.
    //
    public long SteadyUntil(long place) {
        if(place >= Start) return place < Start + Length ? place : long.MaxValue;
        return Math.Min(Start, Before?.SteadyUntil(place) ?? Start);
    }


    // SHORTEN
    // Returns the lengths "start" and "end" of the ramps at each end of a sound, in samples, both
    // made shorter by as much if they don't fit in "room".
    //
    public static (long Start, long End) Shorten(double start, double end, long room) {
        double total = start + end;
        if(total <= room) return ((long)Math.Round(start), (long)Math.Round(end));
        long first = (long)Math.Round(room * (start / total));
        return (first, room - first);
    }
}
