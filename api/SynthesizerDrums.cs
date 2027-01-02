// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The drums of Synthesizer, in the way that drum machines make them.

using System;
using System.Collections.Generic;
using System.Linq;


static partial class Synthesizer {
    // How many times each drum is made, so that hits in a row aren't exactly the same.
    const int DrumTakes = 3;

    // The tones of a cymbal, in Hz, which have nothing to do with each other.
    static readonly double[] MetalPitches =
        [390.1, 578.4, 702.2, 993.1, 1206.7, 1520, 1951.3, 2603];

    static IEnumerable<Strike> MakeDrums(IEnumerable<SynthNote> notes, SynthRandom random) {
        var takes = new Dictionary<(int Drum, int Take), Strike>();
        var counts = new int[SynthRecipe.Drums.Count];
        foreach(SynthNote note in notes) {
            int drum = SynthTuneReader.ToKey(note.Pitches[0].Frequency);
            (int Drum, int Take) take = (drum, counts[drum]++ % DrumTakes);
            if(!takes.TryGetValue(take, out Strike hit)) {
                takes[take] = hit = HitDrum(SynthRecipe.Drums[drum], random);
            }
            yield return hit with {
                Start = note.Start,
                Samples = StopDrum(hit.Samples, SynthRecipe.Drums[drum], note)
            };
        }
    }


    // STOP DRUM
    // The three takes are shared with all later hits, so damp a copy.
    //
    static double[] StopDrum(double[] source, string drum, SynthNote note) {
        if(note.Articulation == 0) return source;
        // Milliseconds before contact and for the subsequent decay, for each stroke.
        (double start, double tail, double quick, double dry, double cutoff) = drum switch {
            "kick"  => (49, 152, 24, 92, 390),
            "snare" => (18, 83, 8, 39, 1800),
            "hat"   => (7, 37, 3, 18, 4800),
            "open"  => (68, 93, 22, 48, 4200),
            "clap"  => (32, 57, 14, 38, 2100),
            "high"  => (39, 127, 17, 68, 760),
            "mid"   => (48, 145, 22, 83, 620),
            "low"   => (62, 175, 29, 96, 490),
            "ride"  => (129, 225, 42, 85, 3100),
            "crash" => (171, 246, 52, 111, 2450),
            _ => throw new InvalidOperationException()
        };
        double speed = Ease((0.5 - note.Seconds) / 0.3);
        bool sharp = note.Articulation == 2;
        double held = (sharp ? quick : start) * (1 - 0.21 * speed) / 1000;
        double release = (sharp ? dry : tail) * (1 - 0.12 * speed) / 1000;
        var samples = new double[source.Length];
        double low = 0, blend = 1 - Math.Exp(-2 * Math.PI * cutoff / Rate);
        for(int i = 0; i < samples.Length; i++) {
            double t = (double)i / Rate;
            double after = Math.Max(0, t - held);
            low += blend * (source[i] - low);
            double bite = sharp ? 0.47 * Math.Exp(-t / 0.008) : 0;
            double damp = 0.76 * Ease(after / (0.17 * release));
            double tone = source[i] + (bite - damp) * (source[i] - low);
            samples[i] = tone * FallAt(after, release);
        }
        return samples;
    }


    // HIT DRUM
    // The name is one of SynthRecipe.Drums.
    //
    static Strike HitDrum(string name, SynthRandom random) {
        double level = 0.94 + 0.06 * random.Next();
        return name switch {
            "kick"  => new(0, HitSkin(0.6, 0.015, 0.9, 2800, (48, 190, 0.028, 0.55, 1.05)), level),
            "snare" => new(0, HitSnare(), level, 0.05),
            "hat"   => new(0, HitMetal(0.14, 0.09, 4200, 0.5, 0.75), level, 0.3),
            "open"  => new(0, HitMetal(0.7, 0.6, 4000, 0.5, 0.55), level, 0.3),
            "clap"  => new(0, Clap(), level, -0.1),
            "high"  => new(0, HitSkin(0.6, 0.03, 0.25, 1500, (165, 235, 0.05, 0.45, 0.75)), level,
                           0.3),
            "mid"   => new(0, HitSkin(0.7, 0.03, 0.25, 1200, (118, 175, 0.05, 0.55, 0.8)), level),
            "low"   => new(0, HitSkin(0.9, 0.03, 0.25, 1000, (82, 128, 0.05, 0.7, 0.9)), level,
                           -0.3),
            "ride"  => new(0, HitRide(), level, 0.35),
            "crash" => new(0, HitCrash(), level, -0.35),
            _       => throw new ArgumentException($"There is no drum called {name}."),
        };

        // Returns "seconds" of tones that each drop from a high pitch to a low one within about
        // "Drop" seconds, and fall by 60 decibels in "Fall". The stick makes a noise around "stick"
        // Hz, which is "click" loud and falls in "clickFall".
        double[] HitSkin(double seconds, double clickFall, double click, double stick,
                         params (double Low, double High, double Drop, double Fall,
                                 double Level)[] tones) {
            var samples = new double[(int)(seconds * Rate)];
            foreach((double low, double high, double drop, double fall, double loud) in tones) {
                double turns = 0;
                for(int i = 0; i < samples.Length; i++) {
                    double time = (double)i / Rate;
                    samples[i] += loud * SineOf(turns) * FallAt(time, fall);
                    turns += (low + (high - low) * Math.Exp(-time / drop)) / Rate;
                }
            }
            AddNoise(samples, 0.05, random, stick, 0.8, time => click * FallAt(time, clickFall));
            Fade(samples, 0.0008, 0.03);
            return samples;
        }

        double[] HitSnare() {
            double[] samples = HitSkin(0.4, 0.17, 0, 1500, (182, 260, 0.02, 0.16, 0.62),
                                       (331, 420, 0.02, 0.1, 0.22));
            // The wires under it.
            AddNoise(samples, 0.25, random, 1500, 0.6, time => 1.6 * FallAt(time, 0.17));
            AddHiss(samples, 1500, 0.7, time => 0.38 * FallAt(time, 0.26));
            Fade(samples, 0, 0.03);
            return samples;
        }

        // Several hands, one just after the other.
        double[] Clap() {
            const double last = 0.03, gap = 0.01;
            var samples = new double[(int)(0.4 * Rate)];
            AddNoise(samples, 0.4, random, 1250, 1.3, time => 2.2 *
                (time < last ? Math.Exp(-(time % gap) / 0.0035) : FallAt(time - last, 0.2)));
            AddHiss(samples, 3000, 0.7, time => 0.12 * FallAt(time, 0.12));
            Fade(samples, 0, 0.03);
            return samples;
        }

        double[] HitRide() {
            double[] samples = HitMetal(1.6, 1.7, 3600, 0.25, 0.26);
            double[] bell = Ring(1, 1.6, [
                new(3150, 0.05, 1.2), new(4480, 0.05, 0.9), new(5930, 0.025, 0.7),
                new(2110, 0.015, 1),
            ]);
            for(int i = 0; i < samples.Length; i++) samples[i] += bell[i];
            return samples;
        }

        double[] HitCrash() {
            double[] samples = HitMetal(2.6, 2.2, 1900, 0.8, 0.42);
            AddHiss(samples, 3000, 0.5, time => 0.25 * Ease(time / 0.004) * FallAt(time, 1.4));
            Fade(samples, 0, 0.03);
            return samples;
        }

        // Returns "seconds" of a cymbal, with as much "hiss", which falls by 60 decibels in "fall".
        // Only what is above "lowest" Hz is heard.
        double[] HitMetal(double seconds, double fall, double lowest, double hiss, double loud) {
            SynthFilter first = new SynthFilter().Tune(lowest, 0.8);
            SynthFilter second = new SynthFilter().Tune(0.8 * lowest, 0.7);
            double[] starts = MetalPitches.Select(_ => random.Next()).ToArray();
            var samples = new double[(int)(seconds * Rate)];
            for(int i = 0; i < samples.Length; i++) {
                double time = (double)i / Rate, sum = 0;
                for(int k = 0; k < starts.Length; k++) {
                    sum += Math.Tanh(4 * SineOf(starts[k] + MetalPitches[k] * time));
                }
                first.Add(sum / 5 + hiss * random.Noise());
                second.Add(first.High);
                samples[i] = loud * second.High * FallAt(time, fall);
            }
            Fade(samples, 0.0004, 0.03);
            return samples;
        }

        // Adds noise that is above "lowest" Hz to "samples". "loud" is how loud it is at each time.
        void AddHiss(double[] samples, double lowest, double q, Func<double, double> loud) {
            SynthFilter filter = new SynthFilter().Tune(lowest, q);
            for(int i = 0; i < samples.Length; i++) {
                filter.Add(random.Noise());
                samples[i] += loud((double)i / Rate) * filter.High;
            }
        }
    }
}
