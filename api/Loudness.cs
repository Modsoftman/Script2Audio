// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Turns the volumes in a script into what to multiply the audio by. Multiplying it by a half
// doesn't make it sound half as loud, so a volume says how loud something should sound instead.

using System;


// LOUDNESS
// Uses the usual rule that 10 decibels more sounds twice as loud, and 10 less half as loud. How
// loud something sounds depends on its pitch too, but hardly changes by how much a change of its
// volume is heard. Two volumes can be multiplied before or after this, with the same result.
//
public static class Loudness {
    // The power that makes a doubling of the volume 10 decibels, which is about 1.66.
    static readonly double Power = Math.Log2(10) / 2;


    // TO GAIN
    // Returns what to multiply audio by for it to sound as loud as "volume", a percentage of how
    // loud it is now. 0 is silence, and 100 leaves it as it was.
    //
    public static double ToGain(double volume) {
        return Math.Pow(volume / 100, Power);
    }


    // TO VOLUME
    // Returns the percentage for which ToGain returns the gain.
    //
    public static double ToVolume(double gain) {
        return 100 * Math.Pow(gain, 1 / Power);
    }
}
