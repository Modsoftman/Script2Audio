// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The instruments of Synthesizer that imitate real ones: a guitar, a marimba and timpani, which
// are struck, and a flute, an organ, a choir and strings, which are held. The brass and the other
// woodwinds are in SynthesizerWinds.cs.

using System;
using System.Collections.Generic;
using System.Linq;


static partial class Synthesizer {
    // How many samples there are from one place where the pitch, the level and the harmonics of a
    // held tone are worked out to the next.
    const int HeldStep = 128;

    // A sine wave, to look up, which is several times faster than working it out.
    const int SineBits = 13;
    static readonly double[] Sine = Enumerable.Range(0, (1 << SineBits) + 1)
        .Select(i => Math.Sin(2 * Math.PI * i / (1 << SineBits))).ToArray();

    // The places that the players of a group are spread over, in turn, and how far out of tune each
    // of them is. Those in the same place make up for each other, or one side would be flat.
    static readonly double[] GroupPlaces = [-0.8, -0.4, 0, 0.4, 0.8];
    static readonly double[] GroupTunings =
        [-0.5, 0.375, -0.25, 0.125, 0, 0.5, -0.375, 0.25, -0.125];


    // Returns the sine of "phase", where all the values of a uint are one turn.
    static double SineAt(uint phase) {
        const int rest = 32 - SineBits;
        uint place = phase >> rest;
        double part = (phase & ((1u << rest) - 1)) * (1.0 / (1u << rest));
        return Sine[place] + part * (Sine[place + 1] - Sine[place]);
    }

    // Does the same for a number of turns.
    static double SineOf(double turns) => SineAt(ToPhase(turns));

    static uint ToPhase(double turns) => (uint)(long)((turns - Math.Floor(turns)) * 4294967296.0);

    // Goes smoothly from 0 to 1 as "part" does.
    static double Ease(double part) => 0.5 - 0.5 * Math.Cos(Math.PI * Math.Clamp(part, 0, 1));

    // Returns how loud something still is after "time", if it falls by 60 decibels in "seconds".
    static double FallAt(double time, double seconds) => Math.Pow(10, -3 * time / seconds);

    // Returns how much something that rings at "middle" Hz lets through at "pitch", which is 1
    // there, and less on both sides, the sooner the higher "q" is.
    static double PeakAt(double pitch, double middle, double q) {
        double off = q * (pitch / middle - middle / pitch);
        return 1 / Math.Sqrt(1 + off * off);
    }


    // What is struck

    // STRIKE PARTIALS
    // Returns "seconds" of something whose note is "pitch" Hz, and which rings with the partials,
    // whose waves start anywhere if "random" isn't null. It takes "attack" seconds to get loud, and
    // starts out of tune by the part "bend", which goes away in about "bendSeconds". If "glide"
    // isn't null, that is how the pitch changes.
    //
    static double[] StrikePartials(double pitch, double seconds, IEnumerable<Partial> partials,
                                   double attack, double bend, double bendSeconds,
                                   SynthGlide glide, SynthRandom random = null) {
        var samples = new double[(int)(seconds * Rate)];
        double[] pitches = glide?.Follow(0, samples.Length);
        // How many waves the note has gone through.
        var turns = new double[samples.Length];
        double turn = 0;
        for(int i = 0; i < turns.Length; i++) {
            turns[i] = turn;
            double bent = 1 + bend * Math.Exp(-i / (bendSeconds * Rate));
            turn += (pitches?[i] ?? pitch) / Rate * bent;
        }
        foreach(Partial partial in partials) {
            double phase = random?.Next() ?? 0, level = partial.Level;
            if(pitches is null && pitch * partial.Ratio > 18000) continue;
            double fall = FallPerSample(partial.Seconds);
            int count = (int)Math.Min(samples.Length, 1.4 * partial.Seconds * Rate);
            for(int i = 0; i < count; i++) {
                double heard = pitches is null
                    ? 1 : Math.Clamp((18000 - pitches[i] * partial.Ratio) / 2000, 0, 1);
                samples[i] += heard * level * SineOf(turns[i] * partial.Ratio + phase);
                level *= fall;
            }
        }
        int rise = (int)(attack * Rate);
        for(int i = 0; i < rise; i++) samples[i] *= Ease((double)i / rise);
        Fade(samples, 0, 0.03);
        return samples;
    }


    // ADD NOISE
    // Adds noise to the start of the samples, for "seconds" or as long as they are. It is what a
    // filter at "pitch" Hz with "q" lets through, below that if "isLow" is true and otherwise
    // around it, and "level" is how loud it is at each time.
    //
    static void AddNoise(double[] samples, double seconds, SynthRandom random, double pitch,
                         double q, Func<double, double> level, bool isLow = false) {
        SynthFilter filter = new SynthFilter().Tune(pitch, q);
        int count = CountNoise(samples.Length, seconds);
        for(int i = 0; i < count; i++) {
            filter.Add(random.Noise());
            samples[i] += level((double)i / Rate) * (isLow ? filter.Low : filter.Band);
        }
    }


    // Returns how many random numbers AddNoise takes for "seconds" of noise in "length" samples.
    static int CountNoise(int length, double seconds) => (int)Math.Min(length, seconds * Rate);


    // SPLIT OFF NOISE
    // Returns the numbers of "random" that AddNoise will take for noises of each of "seconds", one
    // after another, in "length" samples. So the samples can be made later, on another thread.
    //
    static SynthRandom SplitOffNoise(SynthRandom random, int length,
                                     params ReadOnlySpan<double> seconds) {
        int count = 0;
        foreach(double part in seconds) count += CountNoise(length, part);
        return random.SplitOff(count);
    }


    // PLUCK GUITAR
    // Returns what makes a nylon string of "pitch" Hz, which is plucked anywhere. If it is one of a
    // chord of "size" notes, that is strummed, "order" is which of them it is from the lowest up,
    // and it is stopped after "held" seconds. By itself, it rings on. "glide" is as for
    // StrikePartials.
    //
    static Func<Strike[]> PluckGuitar(double pitch, double held, int order, int size,
                                      SynthRandom random, SynthGlide glide) {
        double place = 0.16 + 0.05 * random.Next();
        double longest = Math.Clamp(4.5 * Math.Pow(110 / pitch, 0.45), 1.2, 5.5);
        var partials = new List<Partial>();
        for(int h = 1; h <= 60 && pitch * h < 9000; h++) {
            // A string is a little stiff, so its harmonics are too high.
            double ratio = h * Math.Sqrt(1 + 0.00004 * h * h), tone = pitch * ratio;
            double level = Math.Sin(Math.PI * h * place) / Math.Pow(h, 1.05) * GuitarBody(tone);
            double seconds = longest / (1 + 0.1 * h + Math.Pow(tone / 3600, 2));
            // It swings up and down, which dies away soon, and also sideways, which goes on.
            partials.Add(new Partial(ratio, 0.75 * level, 0.55 * seconds));
            partials.Add(new Partial(ratio * 1.0004, 0.4 * level, 1.4 * seconds));
        }
        bool isStopped = size > 1;
        double all = Math.Min(isStopped ? held + 0.35 : 5, Math.Min(5, 1.2 * longest));
        const double nail = 0.05, thump = 0.2;
        SynthRandom noise = SplitOffNoise(random, (int)(all * Rate), nail, thump);
        double start = isStopped ? order * 0.013 + 0.003 * random.Next() : 0;
        return () => {
            double[] samples = StrikePartials(pitch, all, partials, 0.0012, 0.0025, 0.03, glide);
            for(int i = (int)(held * Rate); isStopped && i < samples.Length; i++) {
                samples[i] *= FallAt((double)i / Rate - held, 0.3);
            }
            // The nail on the string, and the thump of the wood.
            AddNoise(samples, nail, noise, 2600, 0.7, time => 0.22 * FallAt(time, 0.03));
            AddNoise(samples, thump, noise, 190, 2, time => 0.35 * FallAt(time, 0.12));
            return [new Strike(start, samples, 0.55 / Math.Pow(pitch / 220, 0.1),
                               PanOf(pitch, 220, 0.12))];
        };
    }

    // How much of a tone of "pitch" Hz the body of a guitar gives.
    static double GuitarBody(double pitch) {
        return (0.35 + 0.9 * PeakAt(pitch, 105, 6) + 1.1 * PeakAt(pitch, 205, 7) +
                0.6 * PeakAt(pitch, 390, 6) + 0.35 * PeakAt(pitch, 560, 5) +
                0.6 * PeakAt(pitch, 2000, 1)) / (1 + Math.Pow(pitch / 5500, 2));
    }


    // STRIKE MARIMBA
    // Returns what makes a wooden bar of "pitch" Hz, hit with a mallet. "glide" is as for
    // StrikePartials.
    //
    static Func<Strike[]> StrikeMarimba(double pitch, SynthRandom random, SynthGlide glide) {
        double longer = Math.Pow(262 / pitch, 0.75), seconds = 1.9 * longer;
        double hard = 0.8 + 0.4 * random.Next();
        double all = Math.Min(4, 1.1 * seconds);
        const double knock = 0.06;
        SynthRandom noise = SplitOffNoise(random, (int)(all * Rate), knock);
        return () => {
            double[] samples = StrikePartials(pitch, all, [
                new(1, 1, seconds), new(1.0008, 0.15, 0.8 * seconds),
                new(3.98, 0.2 * hard, 0.3 * longer), new(9.6, 0.07 * hard, 0.09 * longer),
                new(16.5, 0.025 * hard, 0.04),
            ], 0.0015, 0, 1, glide);
            AddNoise(samples, knock, noise, Math.Min(1800, 500 + pitch), 0.8,
                     time => 0.22 * hard * FallAt(time, 0.035));
            return [new Strike(0, samples, 0.6, PanOf(pitch, 330, 0.25))];
        };
    }


    // STRIKE TIMPANI
    // Returns what makes a kettledrum of "pitch" Hz, hit with a felt mallet. "glide" is as for
    // StrikePartials.
    //
    static Func<Strike[]> StrikeTimpani(double pitch, SynthRandom random, SynthGlide glide) {
        double longer = Math.Sqrt(110 / pitch);
        (double some, double others) = (0.85 + 0.3 * random.Next(), 0.85 + 0.3 * random.Next());
        Partial[] partials = new Partial[] {
            new(0.86, 0.35, 0.35 * longer), new(1, 1, 3.6 * longer), new(1.003, 0.12, 3 * longer),
            new(1.504, 0.85 * some, 2.6 * longer), new(1.99, 0.65 * others, 1.9 * longer),
            new(2.44, 0.42 * some, 1.3 * longer), new(2.89, 0.28 * others, 0.9 * longer),
            new(1.73, 0.18, 0.25), new(2.35, 0.14, 0.2), new(3.4, 0.18, 0.5),
            new(4.1, 0.12, 0.35),
        }.Select(partial => partial with {
            // The lowest tones are hard to hear, and would only keep the rest from being loud.
            Level = partial.Level * 1.5 / (1 + Math.Pow(150 / (pitch * partial.Ratio), 2)),
        }).ToArray();
        const double thump = 0.25, slap = 0.05;
        double all = 4 * longer;
        SynthRandom phases = random.SplitOff(partials.Length);
        SynthRandom noise = SplitOffNoise(random, (int)(all * Rate), thump, slap);
        return () => {
            double[] samples = StrikePartials(pitch, all, partials, 0.003, 0.012, 0.08, glide,
                                              phases);
            AddNoise(samples, thump, noise, 550, 0.6,
                     time => 1.3 * Ease(time / 0.002) * FallAt(time, 0.11), isLow: true);
            AddNoise(samples, slap, noise, 1400, 0.7, time => 0.35 * FallAt(time, 0.035));
            // The skin gives way to a hard hit, which gives it more overtones.
            for(int i = 0; i < samples.Length; i++) {
                samples[i] = Math.Tanh(1.5 * samples[i] + 0.15) - Math.Tanh(0.15);
            }
            Fade(samples, 0, 0.03);
            return [new Strike(0, samples, 0.6, PanOf(pitch, 100, 0.3))];
        };
    }


    // What is held

    // HELD PITCH
    // The pitch of "note", in Hz, at each HeldStep. When it is tied to a different one, it takes
    // about "slide" seconds to get there.
    //
    class HeldPitch {
        readonly double[] pitches;

        public HeldPitch(SynthNote note, double slide) {
            pitches = new double[(int)((note.Seconds + 1) * Rate / HeldStep) + 2];
            double part = 1 - Math.Exp(-HeldStep / (slide * Rate));
            double now = Math.Log(note.Pitches[0].Frequency);
            int k = 0;
            for(int i = 0; i < pitches.Length; i++) {
                double time = note.Start + (double)i * HeldStep / Rate;
                while(k + 1 < note.Pitches.Count && time >= note.Pitches[k + 1].Start) k++;
                now += part * (Math.Log(note.Pitches[k].At(time)) - now);
                pitches[i] = Math.Exp(now);
            }
        }

        public double At(double time) {
            return pitches[Math.Min((int)Math.Round(time * Rate / HeldStep), pitches.Length - 1)];
        }
    }

    // How loud a harmonic is, if it is at "pitch" Hz and is the one with the number "harmonic".
    delegate double Harmonic(double pitch, int harmonic);


    // The same, for one that also changes with the time since the note started, in seconds.
    delegate double TimedHarmonic(double pitch, int harmonic, double time);


    // HOLD
    // Returns "seconds" of a tone that has the harmonics up to "highest" Hz that "harmonic" says.
    // They change with the pitch, as those of real instruments do, which vibrato is heard by.
    // "pitch" and "level" give those at each time.
    //
    static double[] Hold(double seconds, Func<double, double> pitch, Func<double, double> level,
                         Harmonic harmonic, double highest, SynthRandom random) {
        return Hold(seconds, pitch, level, (tone, h, _) => harmonic(tone, h), highest, random);
    }

    static double[] Hold(double seconds, Func<double, double> pitch, Func<double, double> level,
                         TimedHarmonic harmonic, double highest, SynthRandom random) {
        var samples = new double[(int)(seconds * Rate)];
        int steps = samples.Length / HeldStep + 2;
        var pitches = new double[steps];
        var levels = new double[steps];
        for(int k = 0; k < steps; k++) {
            double time = (double)k * HeldStep / Rate;
            (pitches[k], levels[k]) = (pitch(time), level(time));
        }
        var phases = new uint[samples.Length];
        double turns = 0;
        for(int i = 0; i < phases.Length; i++) {
            (int k, double part) = (i / HeldStep, (double)(i % HeldStep) / HeldStep);
            phases[i] = ToPhase(turns);
            turns += (pitches[k] + part * (pitches[k + 1] - pitches[k])) / Rate;
        }
        double lowest = pitches.Min();
        for(int h = 1; lowest * h < highest; h++) {
            uint start = ToPhase(random.Next());
            double now = LoudnessAt(0, h);
            for(int k = 0; k * HeldStep < samples.Length; k++) {
                double next = LoudnessAt(k + 1, h), change = (next - now) / HeldStep;
                int end = now == 0 && next == 0 ? 0 : Math.Min(samples.Length, (k + 1) * HeldStep);
                for(int i = k * HeldStep; i < end; i++) {
                    samples[i] += now * SineAt((uint)h * phases[i] + start);
                    now += change;
                }
                now = next;
            }
        }
        for(int i = 0; i < samples.Length; i++) {
            (int k, double part) = (i / HeldStep, (double)(i % HeldStep) / HeldStep);
            samples[i] *= levels[k] + part * (levels[k + 1] - levels[k]);
        }
        return samples;

        double LoudnessAt(int k, int h) {
            double tone = pitches[k] * h;
            if(tone >= highest) return 0;
            return harmonic(tone, h, (double)k * HeldStep / Rate) *
                   Math.Min(1, (highest - tone) / 800);
        }
    }


    // DRIFT
    // Returns something that wanders between about -1 and 1, "speed" times a second.
    //
    static Func<double, double> Drift(double speed, SynthRandom random) {
        (double first, double second, double third) =
            (random.Next(), random.Next(), random.Next());
        double own = speed * (0.8 + 0.4 * random.Next());
        return time => 0.5 * SineOf(own * time + first) + 0.3 * SineOf(1.73 * own * time + second) +
                       0.2 * SineOf(3.11 * own * time + third);
    }

    // Returns how loud a tone is at "time" that takes "attack" seconds to come, is held until
    // "held", and then takes "release" to go.
    static double Swell(double time, double held, double attack, double release) {
        return time < held ? Ease(time / attack)
                           : Ease(held / attack) * (1 - Ease((time - held) / release));
    }

    static double ToRatio(double cents) => Math.Pow(2, cents / 1200);

    static IEnumerable<Strike> BlowFlute(SynthNote note, SynthRandom random) {
        const double release = 0.09;
        double held = note.Seconds, attack = Math.Min(0.07, held * 0.35);
        double speed = 4.9 + 0.5 * random.Next(), phase = random.Next();
        (Func<double, double> slow, Func<double, double> push) =
            (Drift(0.7, random), Drift(1.1, random));
        var pitch = new HeldPitch(note, 0.012);
        double Vibrato(double time) => Ease((time - 0.25) / 0.5) * SineOf(speed * time + phase);
        double Level(double time) => Swell(time, held, attack, release);
        double[] samples = Hold(
            held + release,
            time => pitch.At(time) * ToRatio(9 * Vibrato(time) + 4 * slow(time) -
                                             35 * Math.Exp(-time / 0.018)),
            time => Level(time) * (1 + 0.1 * Vibrato(time) + 0.05 * push(time)),
            FluteHarmonic, 12000, random);

        // The breath is mostly around the note.
        var filter = new SynthFilter();
        for(int i = 0; i < samples.Length; i++) {
            double time = (double)i / Rate;
            if(i % HeldStep == 0) filter.Tune(pitch.At(time) * 1.02, 3);
            filter.Add(random.Noise());
            samples[i] += Level(time) * filter.Band *
                          (0.16 + 0.04 * Vibrato(time) + 0.35 * Math.Exp(-time / 0.035));
        }
        AddNoise(samples, held + release, random, 3500, 0.6,
                 time => Level(time) * (0.018 + 0.06 * Math.Exp(-time / 0.03)));
        return [new Strike(0, samples, 0.32)];
    }

    // The higher the note, the purer it is.
    static double FluteHarmonic(double pitch, int harmonic) {
        double pure = Math.Clamp(Math.Log2(pitch / harmonic / 262) / 2, 0, 1);
        return harmonic switch {
            1 => 1,
            2 => 0.55 - 0.3 * pure,
            3 => 0.32 - 0.24 * pure,
            4 => 0.12 - 0.09 * pure,
            5 => 0.07 - 0.055 * pure,
            6 => 0.03 - 0.025 * pure,
            7 => 0.015,
            8 => 0.008,
            _ => 0,
        };
    }


    // BLOW ORGAN
    // Returns a note on a church organ. Each key opens several pipes, some of which are an octave
    // or more away.
    //
    static IEnumerable<Strike> BlowOrgan(SynthNote note, SynthRandom random) {
        const double release = 0.12;
        double held = note.Seconds;
        var pitch = new HeldPitch(note, 0.004);
        var places = new SortedDictionary<double, double[]>();
        // How many times higher than the note each pipe is, how loud and how dull, how many seconds
        // it takes to speak, and where it is.
        foreach((double ratio, double loud, double dull, double speak, double pan) in new[] {
            (0.5, 0.45, 2.6, 0.09, 0.0), (1, 1, 1.5, 0.05, -0.35), (1, 0.5, 2.6, 0.07, 0.35),
            (2, 0.55, 1.5, 0.035, 0.35), (3, 0.18, 1.8, 0.03, -0.35), (4, 0.28, 1.6, 0.025, 0),
            (6, 0.08, 2, 0.02, -0.35), (8, 0.08, 2, 0.02, 0.35),
        }) {
            double first = note.Pitches[0].Frequency * ratio;
            double tuned = ratio * ToRatio(5 * (random.Next() - 0.5));
            Func<double, double> wind = Drift(0.9, random);
            // The highest pipes of the highest notes are left out, as on a real one.
            double[] samples = Hold(
                held + release, time => pitch.At(time) * tuned * (1 + 0.0004 * wind(time)),
                time => Swell(time, held, speak, release) * (1 + 0.02 * wind(time)),
                (tone, harmonic) => Math.Pow(harmonic, -dull) / (1 + tone * tone / 25e6) *
                                    Math.Clamp((7500 - tone / harmonic) / 1000, 0, 1),
                10000, random);
            if(first < 7000) {
                AddNoise(samples, 0.12, random, Math.Min(8000, first * 2.5), 3,
                         time => 0.1 * Ease(time / 0.01) * FallAt(time, 0.08));
            }
            AddTo(places, pan, samples, 0, loud);
        }
        return places.Select(place => new Strike(0, place.Value, 0.16, place.Key));
    }

    // Adds "samples", multiplied by "level", to those that "places" has at "pan", from "start" on.
    static void AddTo(SortedDictionary<double, double[]> places, double pan, double[] samples,
                      int start, double level) {
        double[] all = places.GetValueOrDefault(pan) ?? [];
        if(all.Length < start + samples.Length) Array.Resize(ref all, start + samples.Length);
        for(int i = 0; i < samples.Length; i++) all[start + i] += level * samples[i];
        places[pan] = all;
    }


    // PLAY GROUP
    // Returns what a group plays or sings, in several places. "play" returns the samples of one of
    // them, for random numbers of their own and for how far out of tune they are, from -0.5 to 0.5.
    // Each is made as loud as the others while the note is held, for "held" seconds, and starts up
    // to "latest" seconds late.
    //
    static IEnumerable<Strike> PlayGroup(double held, double latest, SynthRandom random,
                                         Func<SynthRandom, double, double[]> play) {
        const double strength = 0.1;
        var places = new SortedDictionary<double, double[]>();
        for(int i = 0; i < GroupTunings.Length; i++) {
            var own = new SynthRandom(1 + (ulong)(random.Next() * 1e9));
            int late = (int)(latest * own.Next() * Rate);
            double[] samples = play(own, GroupTunings[i]);
            double power = samples.Take(Math.Max(1, (int)(held * Rate)))
                                  .Average(sample => sample * sample);
            double level = strength / Math.Sqrt(Math.Max(1e-12, power));
            AddTo(places, GroupPlaces[i % GroupPlaces.Length], samples, late, level);
        }
        return places.Select(place => new Strike(0, place.Value, 1, place.Key));
    }


    // SING CHOIR
    // Returns a note sung by a choir, as "ooh" or as "aah". "random" makes the singers differ.
    //
    static IEnumerable<Strike> SingChoir(SynthNote note, bool isOoh, SynthRandom random) {
        double held = note.Seconds;
        double[] voice = FindLevels(isOoh ? 1.2 : 0.95);
        return PlayGroup(held, 0.06, random, (own, off) => {
            double attack = Math.Min(0.16 + 0.12 * own.Next(), held * 0.45);
            double release = 0.22 + 0.15 * own.Next(), cents = 22 * off;
            double speed = 4.8 + 1.4 * own.Next(), depth = 14 + 18 * own.Next();
            double phase = own.Next(), size = 0.94 + 0.12 * own.Next();
            var pitch = new HeldPitch(note, 0.03 + 0.03 * own.Next());
            (Func<double, double> slow, Func<double, double> fast, Func<double, double> push) =
                (Drift(1.3, own), Drift(9, own), Drift(0.8, own));
            double[] samples = Hold(
                held + release,
                time => pitch.At(time) * ToRatio(
                    cents + depth * Ease(time / 0.5) * SineOf(speed * time + phase) +
                    9 * slow(time) + 3 * fast(time) - 30 * Math.Exp(-time / 0.05)),
                time => Swell(time, held, attack, release) * (1 + 0.12 * push(time)),
                (tone, harmonic) => voice[harmonic] *
                                    VowelAt(tone * size, tone / harmonic, isOoh),
                8000, own);
            // Its level depends on the vowel, and the breath goes with it.
            double breath = 0.12 * Math.Sqrt(samples.Average(sample => sample * sample));
            AddNoise(samples, held + release, own, isOoh ? 900 : 1800, 0.7,
                     time => breath * Swell(time, held, attack, release));
            return samples;
        });
    }

    // Returns how loud each harmonic is, by its number, if they fall with the power "fall" of it.
    static double[] FindLevels(double fall) {
        return Enumerable.Range(0, 400).Select(h => Math.Pow(Math.Max(1, h), -fall)).ToArray();
    }


    // VOWEL AT
    // Returns how much of a tone of "pitch" Hz a mouth lets through that sings the note "sung", in
    // Hz, as "ooh" or as "aah". High notes are sung by women, whose mouths are smaller.
    //
    static double VowelAt(double pitch, double sung, bool isOoh) {
        double high = Math.Clamp(Math.Log2(sung / 200), 0, 1);
        double gain = isOoh
            ? Formant(320, 380, 70) * Formant(720, 850, 90) * Formant(2400, 2750, 140) *
              Formant(3200, 3700, 200)
            : Formant(640, 800, 90) * Formant(1070, 1200, 100) * Formant(2500, 2850, 130) *
              Formant(3100, 3800, 200) * Formant(4600, 4600, 300);
        // What the formants above these would add back.
        double lift = pitch / (isOoh ? 3000 : 1900);
        return gain * (1 + lift * lift);

        double Formant(double low, double top, double width) {
            double middle = low + high * (top - low), off = middle * middle - pitch * pitch;
            double wide = pitch * width;
            return middle * middle / Math.Sqrt(off * off + wide * wide);
        }
    }


    // BOW STRINGS
    // Returns a note on the strings of an orchestra. "random" makes the players differ.
    //
    static IEnumerable<Strike> BowStrings(SynthNote note, SynthRandom random) {
        double held = note.Seconds;
        return PlayGroup(held, 0.035, random, (own, off) => {
            double attack = Math.Min(0.1 + 0.1 * own.Next(), held * 0.4);
            double release = 0.16 + 0.14 * own.Next(), cents = 15 * off;
            double speed = 5 + 1.5 * own.Next(), depth = 7 + 9 * own.Next(), phase = own.Next();
            double size = 0.92 + 0.16 * own.Next();
            var pitch = new HeldPitch(note, 0.015 + 0.02 * own.Next());
            (Func<double, double> slow, Func<double, double> fast, Func<double, double> bow) =
                (Drift(1.1, own), Drift(13, own), Drift(1.6, own));
            double[] samples = Hold(
                held + release,
                time => pitch.At(time) * ToRatio(
                    cents + depth * Ease((time - 0.1) / 0.4) * SineOf(speed * time + phase) +
                    4 * slow(time) + 2 * fast(time)),
                time => Swell(time, held, attack, release) *
                        (1 + 0.12 * bow(time) + 0.05 * fast(1.3 * time)),
                (tone, harmonic) => StringBody(tone * size / SizeOf(tone / harmonic)) / harmonic,
                9000, own);
            double loud = Math.Sqrt(samples.Average(sample => sample * sample));
            double scrape = 2600 * Math.Sqrt(SizeOf(note.Pitches[0].Frequency) / size);
            AddNoise(samples, held + release, own, scrape, 0.8,
                     time => loud * Swell(time, held, attack, release) *
                             (0.2 + 0.5 * Math.Exp(-time / 0.06)));
            return samples;
        });

        // How high the body of the instrument that plays "sung" Hz rings, next to a violin's. The
        // low notes are for cellos and basses.
        static double SizeOf(double sung) => Math.Clamp(Math.Pow(sung / 300, 0.55), 0.35, 1);
    }

    // How much of a tone of "pitch" Hz the body of a violin gives.
    static double StringBody(double pitch) {
        double dull = pitch / 3600;
        return (0.45 + 0.9 * PeakAt(pitch, 275, 9) + PeakAt(pitch, 450, 9) +
                0.8 * PeakAt(pitch, 540, 10) + 0.5 * PeakAt(pitch, 820, 7) +
                0.6 * PeakAt(pitch, 1150, 6) + 0.5 * PeakAt(pitch, 1700, 5) +
                0.9 * PeakAt(pitch, 2500, 2)) / (1 + dull * dull * dull) *
               Math.Min(1, Math.Pow(pitch / 170, 1.5));
    }
}
