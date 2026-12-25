// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// What Synthesizer makes sounds from: random numbers, curves, a filter, a reverb and stereo tracks.
// Changing any of these changes how the sounds of people's scripts are.

using System;
using System.Collections.Generic;
using System.Linq;


// SYNTH RANDOM
// Random numbers that are the same every time, for the same seed. .NET doesn't promise that for its
// own in every version.
//
class SynthRandom(ulong seed) {
    ulong state = seed * 0x9E3779B97F4A7C15UL;


    // NEXT
    // Returns a number from 0 to 1, but never 1.
    //
    public double Next() {
        state ^= state >> 12;
        state ^= state << 25;
        state ^= state >> 27;
        return ((state * 2685821657736338717UL) >> 11) / 9007199254740992.0;
    }


    // NOISE
    // Returns a number from -1 to 1, which is a sample of white noise.
    //
    public double Noise() => Next() * 2 - 1;


    // SPLIT OFF
    // Returns what gives the next "count" of these numbers, on any thread, and has this one go on
    // after them.
    //
    public SynthRandom SplitOff(int count) {
        var own = new SynthRandom(0) { state = state };
        for(int i = 0; i < count; i++) Next();
        return own;
    }
}


// SYNTH CURVE
// Something that changes slowly in a loop, and is worked out only now and then, as that is quicker.
//
class SynthCurve {
    // How many samples there are from one point to the next.
    public const int Step = 32;

    readonly double[] points;


    // CONSTRUCTOR
    // Is for a loop of "seconds", a whole number of them. "valueAt" gives the value at each time,
    // in seconds, and has to be the same at the end as at the start.
    //
    public SynthCurve(double seconds, Func<double, double> valueAt) {
        points = Enumerable.Range(0, (int)(seconds * Synthesizer.Rate) / Step)
                           .Select(i => valueAt((double)i * Step / Synthesizer.Rate)).ToArray();
    }


    // DRIFT
    // Returns a curve that wanders between 0 and 1 in a loop of "seconds". It is made of waves that
    // go through from "fewest" to "most" cycles in that time.
    //
    public static SynthCurve Drift(double seconds, int fewest, int most, SynthRandom random) {
        var waves = Enumerable.Range(fewest, most - fewest + 1)
            .Select(k => (Speed: 2 * Math.PI * k / seconds, Phase: random.Next() * 2 * Math.PI,
                          Level: 1 / Math.Sqrt(k))).ToArray();
        double all = Math.Sqrt(waves.Sum(wave => wave.Level * wave.Level));
        return new SynthCurve(seconds, time => Math.Clamp(0.5 + 0.45 / all * waves.Sum(
            wave => wave.Level * Math.Sin(wave.Speed * time + wave.Phase)), 0, 1));
    }


    // AT
    // Returns the value at a sample that can be past the end of the loop.
    //
    public double At(int i) {
        int point = i / Step % points.Length;
        double part = (double)(i % Step) / Step;
        return points[point] * (1 - part) + points[(point + 1) % points.Length] * part;
    }


    // TO SAMPLES
    // Returns the value at every sample of the loop, which is quicker than asking for each.
    //
    public double[] ToSamples() {
        var samples = new double[points.Length * Step];
        for(int point = 0; point < points.Length; point++) {
            double value = points[point];
            double change = (points[(point + 1) % points.Length] - value) / Step;
            for(int i = 0; i < Step; i++) samples[point * Step + i] = value + change * i;
        }
        return samples;
    }
}


// SYNTH FILTER
// A state-variable filter, which stays stable while its frequency changes. After each Add, Low,
// Band and High are what is below, around and above that.
//
class SynthFilter {
    double g, k, a, first, second;

    public double Low { get; private set; }
    public double Band { get; private set; }
    public double High { get; private set; }


    // TUNE
    // The frequency is in Hz. The higher "q" is, the more the filter rings there. Returns the same
    // filter.
    //
    public SynthFilter Tune(double frequency, double q) {
        g = Math.Tan(Math.PI * frequency / Synthesizer.Rate);
        k = 1 / q;
        a = 1 / (1 + g * (g + k));
        return this;
    }

    public void Add(double sample) {
        double rest = sample - second;
        double band = a * first + g * a * rest;
        Low = second + g * band;
        first = 2 * band - first;
        second = 2 * Low - second;
        Band = k * band;
        High = sample - Band - Low;
    }
}


// SYNTH REVERB
// The echoes of a room, for one side of it. This is Freeverb, by Jezar at Dreampoint, which is in
// the public domain: eight echoes side by side, and then four that blur them.
//
class SynthReverb {
    // The lengths of the echoes, in samples at 44,100 a second.
    static readonly int[] Echoes = [1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617];
    static readonly int[] Blurs = [556, 441, 341, 225];

    // How much longer they are on the right, so that the two sides differ.
    const int Spread = 23;

    readonly double[][] echoes, blurs;
    readonly int[] echoAt = new int[Echoes.Length], blurAt = new int[Blurs.Length];
    readonly double[] dulled = new double[Echoes.Length];
    readonly double feedback, damping;


    // CONSTRUCTOR
    // Makes one side. "room" is how big the room is, and "damping" how much it dulls the sound,
    // both from 0 to 1.
    //
    public SynthReverb(bool isRight, double room, double damping) {
        double[] MakeLine(int length) {
            return new double[(length + (isRight ? Spread : 0)) * Synthesizer.Rate / 44100];
        }
        echoes = Echoes.Select(MakeLine).ToArray();
        blurs = Blurs.Select(MakeLine).ToArray();
        feedback = 0.7 + 0.28 * room;
        this.damping = 0.4 * damping;
    }


    // ADD
    // Returns the next sample of the echoes, once this one has been added to the room.
    //
    public double Add(double sample) {
        double sum = 0;
        for(int i = 0; i < echoes.Length; i++) {
            double[] line = echoes[i];
            double old = line[echoAt[i]];
            dulled[i] = old * (1 - damping) + dulled[i] * damping;
            line[echoAt[i]] = sample + dulled[i] * feedback;
            if(++echoAt[i] == line.Length) echoAt[i] = 0;
            sum += old;
        }
        for(int i = 0; i < blurs.Length; i++) {
            double[] line = blurs[i];
            double old = line[blurAt[i]];
            line[blurAt[i]] = sum + old * 0.5;
            if(++blurAt[i] == line.Length) blurAt[i] = 0;
            sum = old - sum;
        }
        return sum;
    }
}


// SYNTH GLIDE
// How the pitch of a note changes, without a jump: "pitches", of which each starts at the pitch
// where the last one ends. "start" is when the note starts, in seconds of the tune.
//
class SynthGlide(IReadOnlyList<SynthPitch> pitches, double start) {
    // The lowest pitch that it gets to, in Hz.
    public double Lowest { get; } = pitches.Min(part => Math.Min(part.Frequency,
                                                                 part.EndFrequency));


    // FOLLOW
    // Returns the pitch at each of "count" samples, in Hz, from "from" seconds after the start of
    // the note.
    //
    public double[] Follow(double from, int count) {
        var result = new double[count];
        int k = 0;
        for(int i = 0; i < count; i++) {
            double time = start + from + (double)i / Synthesizer.Rate;
            while(k + 1 < pitches.Count && time >= pitches[k + 1].Start) k++;
            result[i] = pitches[k].At(time);
        }
        return result;
    }
}


// SYNTH PATH
// Where a note is heard while the tune pans it: at each of "times", in seconds, it is at the one of
// "places" with the same index, from -1, the left, to 1, the right, and it moves evenly in between.
//
class SynthPath {
    // How long it takes to jump, so that it doesn't click.
    const double JumpSeconds = 0.005;

    readonly List<double> times = [], places = [];


    // CONSTRUCTOR
    // Is for a note from "start" to "end". While it is held, it follows all of the pans. After
    // that, what still rings goes on moving with a ramp, but stays where it is when the pan jumps,
    // or each note would drag the ones before it along.
    //
    public SynthPath(IReadOnlyList<SynthSpan> spans, double start, double end) {
        int k = 0;
        while(k + 1 < spans.Count && spans[k + 1].Start <= start) k++;
        SynthSpan span = spans[k];
        double done = span.From == span.To ? 0 : (start - span.Start) / (span.End - span.Start);
        Add(start, span.From + done * (span.To - span.From));
        for(; k + 1 < spans.Count; k++) {
            (SynthSpan now, SynthSpan next) = (spans[k], spans[k + 1]);
            if(next.From != now.To) {
                if(next.Start >= end) {
                    Add(now.End, now.To);
                    return;
                }
                double before = Math.Max(times[^1], next.Start - JumpSeconds);
                Add(before, now.From == now.To ? now.To
                    : now.From + (before - now.Start) / (now.End - now.Start) *
                                 (now.To - now.From));
            }
            Add(next.Start, next.From);
        }

        void Add(double time, double pan) {
            times.Add(time);
            places.Add(pan / 100);
        }
    }


    // AT
    // "from" is the index of a time before this one, and is moved up.
    //
    public double At(double time, ref int from) {
        while(from + 1 < times.Count && time >= times[from + 1]) from++;
        if(from + 1 == times.Count) return places[^1];
        double part = Math.Max(0, time - times[from]) / (times[from + 1] - times[from]);
        return places[from] + part * (places[from + 1] - places[from]);
    }
}


// SYNTH TRACK
// Some sound in stereo, at the rate of Synthesizer.
//
class SynthTrack(int length) {
    public float[] Left { get; } = new float[length];
    public float[] Right { get; } = new float[length];
    public int Length => Left.Length;

    // What each side of the room gets to echo, if that isn't the same for both.
    double[] toLeft, toRight;


    // ADD
    // Adds the samples, multiplied by "level", from the sample "start". "pan" is where they are
    // heard, from -1, the left, to 1, the right. What doesn't fit is left out. If "path" isn't
    // null, it moves them on from there, and they start at "time" on it. Then it has to be given
    // each time, as it also says where the echoes are.
    //
    public void Add(double[] samples, int start, double level = 1, double pan = 0,
                    SynthPath path = null, double time = 0) {
        if(path is not null) {
            AddMoving(samples, start, level, pan, path, time);
            return;
        }
        double angle = (pan + 1) * Math.PI / 4, side = level * Math.Sqrt(2);
        (double left, double right) = (side * Math.Cos(angle), side * Math.Sin(angle));
        int count = Math.Min(samples.Length, Length - start);
        for(int i = 0; i < count; i++) {
            Left[start + i] += (float)(samples[i] * left);
            Right[start + i] += (float)(samples[i] * right);
        }
    }


    // Does what Add does if there is a "path". The strength of both sides together stays the same,
    // wherever it is.
    void AddMoving(double[] samples, int start, double level, double pan, SynthPath path,
                   double time) {
        toLeft ??= new double[Length];
        toRight ??= new double[Length];
        (double ownLeft, double ownRight) = FindSides(pan);
        double echo = level * (ownLeft + ownRight);
        int count = Math.Min(samples.Length, Length - start), index = 0;
        double last = double.NaN;
        (double Left, double Right) heard = default, echoed = default;
        for(int i = 0; i < count; i++) {
            double place = path.At(time + (double)i / Synthesizer.Rate, ref index);
            if(place != last) {
                // The parts of a sound that are beside its middle come together at the edge.
                heard = FindSides(pan * (1 - Math.Abs(place)) + place);
                echoed = FindSides(place);
                last = place;
            }
            Left[start + i] += (float)(samples[i] * level * heard.Left);
            Right[start + i] += (float)(samples[i] * level * heard.Right);
            toLeft[start + i] += samples[i] * echo * echoed.Left;
            toRight[start + i] += samples[i] * echo * echoed.Right;
        }
    }

    // Returns how loud something at "pan" is on each side, which is 1 for both in the middle.
    static (double Left, double Right) FindSides(double pan) {
        (double right, double left) = Math.SinCos((pan + 1) * Math.PI / 4);
        // The cosine isn't quite 0 at the edge.
        return (pan >= 1 ? 0 : Math.Sqrt(2) * left, Math.Sqrt(2) * right);
    }


    // ADD
    // Adds the other from the sample "start", multiplied by "gain". What doesn't fit is left out.
    //
    public void Add(SynthTrack other, int start, double gain = 1) {
        int count = Math.Min(other.Length, Length - start);
        for(int i = 0; i < count; i++) {
            Left[start + i] += (float)(other.Left[i] * gain);
            Right[start + i] += (float)(other.Right[i] * gain);
        }
    }


    // ADD REVERB
    // Adds echoes, "level" times as loud as they usually are, with "room" and "damping" as for
    // SynthReverb. If "isLoop" is true, those from the end carry on at the start.
    //
    public void AddReverb(double level, double room, double damping, bool isLoop = false) {
        var left = new SynthReverb(isRight: false, room, damping);
        var right = new SynthReverb(isRight: true, room, damping);

        // The first time through a loop only fills the room.
        for(int round = isLoop ? 0 : 1; round < 2; round++) {
            for(int i = 0; i < Length; i++) {
                double sample = (Left[i] + Right[i]) * 0.045;
                double onLeft = left.Add(toLeft is null ? sample : toLeft[i] * 0.045);
                double onRight = right.Add(toRight is null ? sample : toRight[i] * 0.045);
                if(round == 0) continue;
                Left[i] += (float)(level * onLeft);
                Right[i] += (float)(level * onRight);
            }
        }
    }


    // FOLD
    // Returns a loop of "length" samples, in which whatever comes after that carries on at the
    // start, as many times as it has to.
    //
    public SynthTrack Fold(int length) {
        var loop = new SynthTrack(length);
        for(int i = 0; i < Length; i++) {
            loop.Left[i % length] += Left[i];
            loop.Right[i % length] += Right[i];
        }
        return loop;
    }


    // SQUEEZE
    // Pushes what gets close to "peak" down, the more the higher "drive" is, and makes everything
    // louder so that "peak" stays where it is.
    //
    public void Squeeze(double drive, double peak) {
        double most = peak / Math.Tanh(drive);
        foreach(float[] side in new[] { Left, Right }) {
            for(int i = 0; i < side.Length; i++) {
                side[i] = (float)(most * Math.Tanh(drive * side[i] / peak));
            }
        }
    }


    // FIND PEAK
    // Returns how far from silence the loudest sample is.
    //
    public float FindPeak() {
        float peak = 0;
        for(int i = 0; i < Length; i++) {
            peak = Math.Max(peak, Math.Max(Math.Abs(Left[i]), Math.Abs(Right[i])));
        }
        return peak;
    }


    // FIND CENTERED PEAK
    // Returns what the peak would be if what is there were in the middle. Panning keeps the strength
    // of both sides together, so that doesn't change this.
    //
    public double FindCenteredPeak() {
        double peak = 0;
        for(int i = 0; i < Length; i++) {
            peak = Math.Max(peak, (double)Left[i] * Left[i] + (double)Right[i] * Right[i]);
        }
        return Math.Sqrt(peak / 2);
    }


    // FIND LEVEL
    // Returns the average level, as RMS.
    //
    public double FindLevel() {
        double sum = 0;
        for(int i = 0; i < Length; i++) {
            sum += (double)Left[i] * Left[i] + (double)Right[i] * Right[i];
        }
        return Math.Sqrt(sum / Length / 2);
    }
}
