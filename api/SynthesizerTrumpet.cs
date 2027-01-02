// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The trumpet of Synthesizer, which plays recordings of a real one, softly and loudly blown. A
// trumpet is known by how much brighter it gets the harder it is blown, so that has to follow the
// volume all through a note.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;


static partial class Synthesizer {
    // Up to this touch, a note that doesn't change is one that was blown softly, and up to the
    // other, it is still treated like one.
    const double SoftTouch = 0.45, QuietTouch = 0.5;

    // The tones that are made from a loud recording: the touch that each is for, and how loud it is
    // at each of the pitches in ToneBands, in decibels next to the recording. The first two are how
    // the soft and the medium notes of the same player differ from the loud ones.
    static readonly double[] ToneTouches = [0.2, 0.55, 0.82, 1];
    static readonly double[] ToneBands = [600, 850, 1200, 1700, 2400, 3400, 4800, 6800, 10000];
    const int ToneReach = 256;
    static readonly double[][] ToneFilters = [
        MakeToneFilter([1, 0, -4, -6, -12, -14, -17, -17.5, -18]),
        MakeToneFilter([0, 0, 0, -0.5, -2, -5, -8, -12, -15]),
        MakeToneFilter([0, 0, 0, 0, 0, 0, 0, 0, 0]),
        MakeToneFilter([-1, -1, -0.5, 1, 2.5, 4.5, 5, 5, 4]),
    ];


    // BLOW TRUMPET
    // Returns a note on a trumpet. "tune" has how hard it is blown at each time. "isOther" and
    // "isEnd" are as for Bow.
    //
    static IEnumerable<Strike> BlowTrumpet(SynthNote note, SynthTune tune, bool isOther, bool isEnd,
                                           SynthRandom random) {
        // The tongue stops the air a moment before the next note, as in BlowWind, but for less
        // time in quick ones.
        double quick = 1 - Math.Clamp((note.Seconds - 0.1) / 0.15, 0, 1);
        double held = note.Seconds - Math.Min(TongueSeconds * (1 - 0.4 * quick),
                                              note.Seconds * 0.25);
        double release = Math.Min(0.06, note.Seconds * 0.3);
        int mode = Tongue(note);
        if(mode > 0) {
            held = note.Played;
            release *= mode == 1 ? 0.72 : 0.48;
            if(mode == 3) release *= 0.63;
        }
        double speed = 5 + 0.6 * random.Next(), turns = random.Next();
        double off = 10 * (random.Next() - 0.5);
        Func<double, double> slow = Drift(0.7, random), push = Drift(1.2, random);
        Func<double, double> lips = Drift(1.1, random);

        // How a long note breathes, as in BlowWind.
        var sustained = new Sustained(note, held, isEnd);
        double length = Ease((held - 0.3) / 0.7), tongue = 1 - 0.7 * length;
        (double rise, double fall) = (Math.Min(0.8, 0.45 * held), Math.Min(1.1, 0.55 * held));

        double Touch(double time) => TouchAt(tune, note, note.Start + Math.Min(time, held));
        const int looks = 40;
        double[] touches = [..Enumerable.Range(0, looks + 1).Select(
            k => TouchAt(tune, note, note.Start + held * k / looks * 0.999))];
        double touch = Touch(Math.Min(held / 2, 0.5));
        // The user liked these best as they were recorded, with the air and the room in them. But
        // one that swells needs a loud recording, as the tone of the soft ones doesn't hold still.
        bool isQuiet = touches.Max() <= QuietTouch && touches.Max() - touches.Min() < 0.15;
        // An accent doesn't count, or the beats of a tune would go back and forth between the two.
        bool isSoft = isQuiet && touch <= SoftTouch * note.Strength;

        var pitch = new HeldPitch(note, 0.004);
        const int step = 64;
        var pitches = new double[(int)((held + release) * Rate)];
        var aims = new double[pitches.Length]; // without the vibrato
        var vibrato = new double[pitches.Length];
        var states = new (double Swell, double Vibrato, double Fade)[pitches.Length / step + 1];
        for(int k = 0; k < states.Length; k++) {
            states[k] = sustained.At(Math.Min(held, (double)k * step / Rate));
        }
        for(int i = 0; i < pitches.Length; i++) {
            double time = (double)i / Rate;
            turns += (speed + 0.3 * lips(time)) / Rate;
            vibrato[i] = states[i / step].Vibrato * SineOf(turns);
            aims[i] = pitch.At(Math.Min(time, held));
            pitches[i] = aims[i] * ToRatio(11 * vibrato[i] + 3 * slow(time) +
                                           off * Math.Exp(-time / 0.05));
        }
        double[] samples = ReadAlong(pitches, aims, SynthRecipe.TrumpetName, isSoft ? 1 : 2,
                                     isOther, random);
        if(isQuiet) {
            Dull();
        } else {
            Shape();
        }

        // Soft notes come in more gently.
        double gentle = isQuiet ? 0 : Math.Clamp((0.5 - Touch(0)) / 0.3, 0, 1) * (1 - quick);
        for(int i = 0; i < samples.Length; i++) {
            double time = (double)i / Rate;
            (double swell, _, double fade) = states[i / step];
            double breath = 1 - BreathDepth * length *
                                (2 - Ease(time / rise) - Ease((held - time) / fall));
            samples[i] *= Swell(time, held, 0.003 + 0.022 * gentle, release) *
                          breath * (1 + 0.35 * swell) * fade *
                          (1 + 0.2 * Start(time) + 0.04 * push(time) + 0.05 * vibrato[i]);
        }
        if(mode == 3) {
            double low = 0;
            for(int i = 0; i < samples.Length; i++) {
                double time = (double)i / Rate;
                low += 0.23 * (samples[i] - low);
                double edge = 0.7 * Math.Exp(-time / 0.013) - 0.55 * Ease(time / held);
                samples[i] += edge * (samples[i] - low);
            }
        }
        Fade(samples, 0, 0.004);
        return [new Strike(0, samples)];

        double Start(double time) {
            double normal = tongue * Math.Exp(-time / 0.08);
            if(mode == 0) return normal;
            if(mode == 3) return normal + 3.6 * Math.Exp(-time / 0.014);
            return normal + (mode == 1 ? 0.22 : 1.3) * Math.Exp(-time / 0.032);
        }

        // Turns the high tones of a quiet note down a little, by how soft it is.
        void Dull() {
            double once = 0, twice = 0, part = 1 - Math.Exp(-2 * Math.PI * 1700 / Rate), gain = 1;
            for(int i = 0; i < samples.Length; i++) {
                double time = (double)i / Rate;
                if(i % step == 0) {
                    (double swell, _, double fade) = states[i / step];
                    double tilt = isSoft ? 16 * (Touch(time) - 0.3) - 5
                                         : 16 * (Touch(time) - 0.65) - 2.5;
                    tilt += 1.5 * swell + 2 * vibrato[i] + 2 * Start(time) - 3 * (1 - fade);
                    gain = Math.Pow(10, Math.Clamp(tilt, -18, 9) / 20);
                }
                once += part * (samples[i] - once);
                twice += part * (once - twice);
                samples[i] = twice + gain * (samples[i] - twice);
            }
        }

        // Gives each moment of a note the tone for how hard it is blown then, between two of those
        // in ToneFilters.
        void Shape() {
            var places = new double[samples.Length];
            double blown = 0;
            for(int i = 0; i < places.Length; i++) {
                double time = (double)i / Rate;
                (double swell, _, double fade) = states[i / step];
                if(i % step == 0) blown = Touch(time);
                double now = Math.Clamp(blown + 0.08 * swell + 0.06 * vibrato[i] +
                                        0.1 * Start(time) - 0.15 * (1 - fade), 0, 1);
                int k = 0;
                while(k < ToneTouches.Length - 2 && now > ToneTouches[k + 1]) k++;
                double place = k + Math.Clamp((now - ToneTouches[k]) /
                                              (ToneTouches[k + 1] - ToneTouches[k]), 0, 1);
                places[i] = i == 0 ? place : places[i - 1] + 0.003 * (place - places[i - 1]);
            }
            int first = (int)places.Min(), last = (int)Math.Ceiling(places.Max());
            var tones = new double[ToneTouches.Length][];
            for(int k = first; k <= last; k++) tones[k] = FilterTone(samples, ToneFilters[k]);
            for(int i = 0; i < samples.Length; i++) {
                int k = Math.Min((int)places[i], ToneTouches.Length - 2);
                double part = places[i] - k;
                samples[i] = (part < 1 ? (1 - part) * tones[k][i] : 0) +
                             (part > 0 ? part * tones[k + 1][i] : 0);
            }
        }
    }


    // MAKE TONE FILTER
    // Returns what FilterTone needs to make each of ToneBands louder by "levels", in decibels. All
    // of these filters have their middle at the same place, so that what comes out of two of them
    // can be blended.
    //
    static double[] MakeToneFilter(double[] levels) {
        const int count = 1024;
        var gains = new double[count + 1];
        for(int k = 0; k <= count; k++) {
            double tone = k * (Rate / 2.0) / count;
            int band = Array.FindLastIndex(ToneBands, low => low <= tone);
            double level = band < 0 ? levels[0] : levels[^1];
            if(band >= 0 && band < ToneBands.Length - 1) {
                level = levels[band] + (levels[band + 1] - levels[band]) *
                        Math.Log(tone / ToneBands[band]) /
                        Math.Log(ToneBands[band + 1] / ToneBands[band]);
            }
            gains[k] = Math.Pow(10, level / 20) * (k is 0 or count ? 0.5 : 1);
        }
        var filter = new double[2 * ToneReach + 1];
        for(int i = -ToneReach; i <= ToneReach; i++) {
            double sum = 0;
            for(int k = 0; k <= count; k++) sum += gains[k] * Math.Cos(Math.PI * k * i / count);
            filter[i + ToneReach] = sum / count *
                                    (0.5 + 0.5 * Math.Cos(Math.PI * i / (ToneReach + 1)));
        }
        return filter;
    }


    // FILTER TONE
    // Returns the samples with one of ToneFilters, as loud as they were as a whole.
    //
    static double[] FilterTone(double[] samples, double[] filter) {
        var padded = new double[samples.Length + 2 * ToneReach];
        samples.CopyTo(padded, ToneReach);
        var filtered = new double[samples.Length];
        double before = 1e-12, after = 1e-12;
        for(int i = 0; i < filtered.Length; i++) {
            // The filter is the same in both directions.
            double sum = 0;
            int k = 0;
            for(; k <= filter.Length - Vector<double>.Count; k += Vector<double>.Count) {
                sum += Vector.Dot(new Vector<double>(padded, i + k), new Vector<double>(filter, k));
            }
            for(; k < filter.Length; k++) sum += padded[i + k] * filter[k];
            filtered[i] = sum;
            before += samples[i] * samples[i];
            after += sum * sum;
        }
        double gain = Math.Sqrt(before / after);
        for(int i = 0; i < filtered.Length; i++) filtered[i] *= gain;
        return filtered;
    }
}
