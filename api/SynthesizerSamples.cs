// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The instruments of Synthesizer that play recordings of real ones, which are in the folder
// "samples". A note is the nearest recording, moved to its pitch.

using System;
using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using NVorbis;


static partial class Synthesizer {
    // Every third key was recorded, from the lowest one on, and each with four touches.
    const int SampledStep = 3;

    // From here up, a piano has no dampers, as its strings stop soon enough by themselves.
    const double UndampedPitch = 1390;

    // How many samples on each side of a place count for what is there, and how many places there
    // are between two samples for which that is worked out beforehand.
    const int SincReach = 16, SincPlaces = 512;

    // They are let go when memory is short, as a whole piano takes hundreds of megabytes.
    static readonly ConcurrentDictionary<string, WeakReference<double[][]>> Samples = new();

    static readonly double[] Sinc = MakeSinc();


    // STRIKE PIANO
    // Returns what makes the note of "pitch" Hz of a piano, held down for "held" seconds. "touch"
    // is how hard the key is pressed, from 0 to 1, which only picks which recording it is, as all
    // those of a key are about as loud. "glide" is as for StrikePartials.
    //
    // Hardly more than the strike is heard of a quick note, so the hammer would stand out. As a
    // pianist does, this plays those with a lighter touch, and has them overlap a little.
    //
    static Func<Strike[]> StrikePiano(double pitch, double held, double touch, SynthGlide glide) {
        double key = 12 * Math.Log2(pitch / 440) + 57;
        (int lowest, int highest) = SynthRecipe.FindRange(SynthRecipe.PianoName);
        int near = lowest + SampledStep * (int)Math.Round((key - lowest) / SampledStep);
        near = Math.Clamp(near, lowest, highest);
        // From 0, for notes of 0.45 seconds or more, to 1, for those of 0.1 or less.
        double quick = 1 - Math.Clamp((held - 0.1) / 0.35, 0, 1);
        touch *= 1 - 0.4 * quick;
        int layer = touch <= 0.5 ? 1 : touch <= 0.72 ? 2 : touch <= 0.93 ? 3 : 4;
        double recorded = 440 * Math.Pow(2, (near - 57) / 12.0);

        bool isDamped = pitch < UndampedPitch;
        double release = Math.Clamp(0.28 * Math.Sqrt(262 / pitch), 0.15, 0.6) *
                         (1 + 1.2 * quick);
        return () => {
            double[][] sides = FindSamples($"piano-{near:00}-{layer}");
            int longest = isDamped ? (int)((held + 1.2 * release) * Rate) : int.MaxValue;
            double[] places = FindPlaces(sides[0].Length, longest, recorded, pitch, glide);
            return [MakeSide(sides[0], places, -1), MakeSide(sides[1], places, 1)];
        };

        Strike MakeSide(double[] side, double[] places, double pan) {
            double[] samples = Array.ConvertAll(places, place => ReadBetween(side, place));
            for(int i = (int)(held * Rate); isDamped && i < samples.Length; i++) {
                samples[i] *= FallAt((double)i / Rate - held, release);
            }
            Fade(samples, 0, Math.Min(0.03, (double)samples.Length / Rate / 4));
            return new Strike(0, samples, Pan: pan);
        }
    }


    // FIND PLACES
    // Returns where in a recording of "count" samples, whose pitch is "recorded" Hz, each sample of
    // the note is, up to "longest" of them or the end of the recording. "glide" is as for
    // StrikePartials.
    //
    static double[] FindPlaces(int count, int longest, double recorded, double pitch,
                               SynthGlide glide) {
        double lowest = glide?.Lowest ?? pitch;
        var places = new double[(int)Math.Min(longest, count * recorded / lowest)];
        double[] pitches = glide?.Follow(0, places.Length);
        double place = 0;
        for(int i = 0; i < places.Length; i++) {
            if(place > count - 1) return places[..i];
            places[i] = place;
            place = pitches is null ? (i + 1) * (pitch / recorded) : place + pitches[i] / recorded;
        }
        return places;
    }


    // READ BETWEEN
    // Returns the sample at "place", which can be between two of them.
    //
    static double ReadBetween(double[] samples, double place) {
        int first = (int)place;
        double between = (place - first) * SincPlaces;
        int row = (int)between;
        double part = between - row, sum = 0;
        if(between == 0) return samples[first];
        int low = Math.Max(0, first - SincReach + 1);
        int high = Math.Min(samples.Length - 1, first + SincReach);
        for(int i = low; i <= high; i++) {
            int k = row * 2 * SincReach + i - first + SincReach - 1;
            sum += samples[i] * (Sinc[k] + part * (Sinc[k + 2 * SincReach] - Sinc[k]));
        }
        return sum;
    }

    // Returns how much each of the samples around a place counts, in a row for each of SincPlaces,
    // and one more for the next sample.
    static double[] MakeSinc() {
        const int width = 2 * SincReach;
        var sinc = new double[(SincPlaces + 1) * width];
        for(int i = 0; i < sinc.Length; i++) {
            double off = i % width - SincReach + 1 - (double)(i / width) / SincPlaces;
            double turn = Math.PI * off, window = Math.Cos(turn / (width + 2));
            sinc[i] = (off == 0 ? 1 : Math.Sin(turn) / turn) * window * window;
        }
        return sinc;
    }


    // FIND SAMPLES
    // Returns the left and the right side of the recording with that name, which is an Ogg Vorbis
    // file in the library, in stereo and at the rate of the mix.
    //
    static double[][] FindSamples(string name) {
        if(Samples.TryGetValue(name, out WeakReference<double[][]> kept) &&
           kept.TryGetTarget(out double[][] sides)) {
            return sides;
        }
        Assembly assembly = typeof(Synthesizer).Assembly;
        using Stream stream = assembly.GetManifestResourceStream($"samples/{name}.ogg");
        using var reader = new VorbisReader(stream);
        var both = new float[2 * reader.TotalSamples];
        int count = 0;
        while(reader.ReadSamples(both, count, both.Length - count) is int read and > 0) {
            count += read;
        }
        sides = [new double[count / 2], new double[count / 2]];
        for(int i = 0; i < count; i++) sides[i % 2][i / 2] = both[i];
        Samples[name] = new WeakReference<double[][]>(sides);
        return sides;
    }
}
