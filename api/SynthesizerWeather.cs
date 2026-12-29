// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The weather of Synthesizer, from a breath of it to a storm. Rain and wind are made from noise.
// Real ones are never steady, but vary in the same way over moments as over minutes, and so do
// these. Thunder is made from recordings, which are in the folder "foley".

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;


static partial class Synthesizer {
    // How loud the peak is that the weather is measured from. As for slaps, a sound is as loud as
    // its force says, so that a drizzle by itself is as quiet as it is before a storm.
    const double StrongestWeather = 1;

    // How long rain and wind take to come and go. Those that follow each other, or themselves in a
    // loop, change places in that time without getting any quieter, as their noises differ.
    const double WeatherFade = 0.4;

    // How long their filters get to settle before they are heard.
    const double WeatherSettle = 0.25;

    // How many decibels weaker the weakest is than the strongest.
    const double RainRange = 12, WindRange = 15, ThunderRange = 13;

    // How loud the closest thunder is. Two that overlap mustn't turn the whole sound down.
    const double LoudestThunder = 0.75;

    // CHANGES
    // What wanders through the whole of a sound, from about -1 to 1: the gusts, which rain follows
    // too, how fast they flutter, how the rain swells, and the pitch at which the wind whistles.
    //
    record Changes(SynthCurve Gusts, SynthCurve Flutter, SynthCurve Swells, SynthCurve Whistle);


    // MAKE WEATHER
    // Returns the sounds of the notes, each with its note. They take long to make, so several are
    // made at a time. Throws if "cancel" is cancelled.
    //
    static IEnumerable<(SynthNote Note, Strike Tone)> MakeWeather(
            SynthRecipe recipe, SynthRandom random, CancellationToken cancel) {
        SynthTune tune = recipe.Tune;
        // These go on from note to note, or each would start in the same way.
        SynthCurve WanderUpTo(double fastest) => Wander(tune.Seconds, fastest, random);
        var changes = new Changes(WanderUpTo(1.5), WanderUpTo(9), WanderUpTo(3), WanderUpTo(1));
        double[] last = null;
        var parts = tune.Notes.Select(note => {
            string name = SynthRecipe.Weather[SynthTuneReader.ToKey(note.Pitches[0].Frequency)];
            var own = new SynthRandom(1 + (ulong)(random.Next() * 1e9));
            double force = LevelAt(tune.Forces[note.Force], note.Start) / 100;
            if(name == "thunder") last = PickRecording(name, force, last, own);
            return (Note: note, Name: name, Force: force, Recording: last, Own: own);
        }).ToList();
        return MakeSeveral(parts, part => {
            (SynthNote note, string name, double force, double[] recording, SynthRandom own) = part;
            double[][] sides = name switch {
                "rain" => MakeRain(note, tune.Forces[note.Force], changes, own),
                "wind" => MakeGale(note, tune.Forces[note.Force], changes, own),
                _      => MakeThunder(recording, force, own),
            };
            // One side of each strike is silent, which leaves the other this much too loud.
            return sides.Select((samples, side) => (note, new Strike(
                note.Start, samples, Math.Sqrt(0.5), side == 0 ? -1 : 1))).ToArray();
        }, cancel).SelectMany(tones => tones);
    }


    // WANDER
    // Returns a curve from about -1 to 1 for a loop of "seconds". Slow changes in it are larger
    // than fast ones, up to "fastest" a second, and it has as much of each octave of them, so that
    // it looks alike from close by and from afar, as the weather does.
    //
    static SynthCurve Wander(double seconds, double fastest, SynthRandom random) {
        const int perOctave = 3;
        var waves = new List<(double Speed, double Phase)>();
        double most = Math.Max(1, fastest * seconds);
        for(double cycles = 1; cycles <= most; cycles *= Math.Pow(2, 1.0 / perOctave)) {
            // Whole cycles, so that the end leads into the start.
            double whole = Math.Round(cycles * (1 + 0.1 * random.Noise()));
            waves.Add((2 * Math.PI * Math.Max(1, whole) / seconds, random.Next() * 2 * Math.PI));
        }
        double level = 0.7 / Math.Sqrt(waves.Count / 2.0);
        return new SynthCurve(Math.Max(seconds, 2.0 * SynthCurve.Step / Rate), time => Math.Tanh(
            level * waves.Sum(wave => Math.Sin(wave.Speed * time + wave.Phase))));
    }


    // HOLD WEATHER
    // Returns both sides of something that goes on for as long as "note", and then fades. "start"
    // is called with the side, 0 or 1, and returns what gives each sample, by its place in the
    // tune and the force there, from 0 to 1.
    //
    static double[][] HoldWeather(SynthNote note, IReadOnlyList<SynthSpan> forces,
                                  Func<int, Func<int, double, double>> start) {
        double fade = Math.Min(WeatherFade, note.Seconds);
        int first = (int)Math.Round(note.Start * Rate), settle = (int)(WeatherSettle * Rate);
        int held = (int)(note.Seconds * Rate), fading = Math.Max(1, (int)(fade * Rate));
        var sides = new double[2][];
        for(int side = 0; side < 2; side++) {
            Func<int, double, double> next = start(side);
            double[] samples = sides[side] = new double[held + fading];
            double force = 0;
            for(int i = -settle; i < samples.Length; i++) {
                if((i + settle) % SynthCurve.Step == 0) {
                    // It goes on as it was once the note is over.
                    double time = note.Start + (double)Math.Clamp(i, 0, held - 1) / Rate;
                    force = LevelAt(forces, time) / 100;
                }
                double sample = next(Math.Max(0, first + i), force);
                if(i < 0) continue;
                if(i < fading) sample *= Math.Sin(Math.PI / 2 * i / fading);
                if(i >= held) sample *= Math.Cos(Math.PI / 2 * (i - held) / fading);
                samples[i] = sample;
            }
        }
        return sides;
    }


    // MAKE RAIN
    // Returns both sides of rain: drops that land close by, one by one, over the patter of all
    // those that are too far away to tell apart, and a low wash of air. The more force it has, the
    // more of the drops run together. The patter is made from thousands of tiny impacts too, as
    // steady noise sounds like the static of a radio, and so does rain without the wash.
    //
    static double[][] MakeRain(SynthNote note, IReadOnlyList<SynthSpan> forces, Changes changes,
                               SynthRandom random) {
        double[][] sides = HoldWeather(note, forces, side => {
            SynthFilter top = new(), again = new(), bottom = new(), air = new();
            double patter = 0, wash = 0, chance = 0, slow = 0;
            return (i, force) => {
                if(i % SynthCurve.Step == 0) {
                    double now = StrengthAt(i + side * Rate / 5, force);
                    // Heavy rain is far more drops, and larger ones, which sound lower.
                    top.Tune(3400 - 900 * now, 0.5);
                    again.Tune(6000, 0.6);
                    bottom.Tune(500 - 300 * now, 0.6);
                    air.Tune(260 + 160 * now, 0.5);
                    chance = 1400 * Math.Pow(9, now) / Rate;
                    double level = 0.2 * ToGain(-RainRange * (1 - now));
                    // Fewer impacts have to be stronger for the same loudness.
                    patter = level * (0.3 + 0.7 * now) / Math.Sqrt(chance);
                    wash = level * (0.7 + 0.9 * now);
                }
                double impact = 0;
                if(random.Next() < chance) {
                    impact = random.Noise() * Math.Min(3, 1 / Math.Sqrt(1 - random.Next()));
                }
                // Part of each is duller, as those that are further away are.
                slow += 0.09 * (impact - slow);
                top.Add(0.55 * impact + 1.3 * slow);
                again.Add(top.Low);
                bottom.Add(again.Low);
                air.Add(random.Noise());
                return patter * bottom.High + wash * air.Low;
            };
        });

        int start = (int)Math.Round(note.Start * Rate), count = sides[0].Length;
        int held = (int)(note.Seconds * Rate), fading = Math.Max(1, count - held);
        double place = 0;
        while(true) {
            double at = Math.Min(place, held - 1);
            double now = StrengthAt(start + (int)at,
                                    LevelAt(forces, note.Start + at / Rate) / 100);
            // From about 12 drops a second to more than a thousand. Chance alone says when.
            double perSecond = 12 * Math.Pow(110, now);
            place += -Math.Log(1 - random.Next()) / perSecond * Rate;
            if(place >= count) break;
            // There are more drops the further away they are, and those are quieter.
            double near = Math.Min(3, 1 / Math.Sqrt(1 - random.Next()));
            double level = 0.024 * ToGain(4 * now - 0.5 * RainRange * (1 - now)) * near;
            if(place < fading) level *= Math.Sin(Math.PI / 2 * place / fading);
            if(place > held) level *= Math.Cos(Math.PI / 2 * (place - held) / fading);
            AddDrop(sides, (int)place, level, now, random);
        }
        return sides;

        // Returns how strong the rain is at a sample of the tune. It swells by itself, and with the
        // gusts of the wind.
        double StrengthAt(int i, double force) => Math.Clamp(
            force + (0.05 + 0.1 * force) * (0.7 * changes.Swells.At(i) + 0.5 * changes.Gusts.At(i)),
            0, 1.1);
    }


    // ADD DROP
    // Adds a drop that lands at the sample "place". It is only a soft tick of noise, as anything
    // with a pitch stands out as a plink.
    //
    static void AddDrop(double[][] sides, int place, double level, double force,
                        SynthRandom random) {
        double seconds = 0.0012 + 0.003 * random.Next();
        double angle = (0.85 * random.Noise() + 1) * Math.PI / 4;
        double left = level * Math.Sqrt(2) * Math.Cos(angle);
        double right = level * Math.Sqrt(2) * Math.Sin(angle);
        // Large drops sound duller.
        SynthFilter filter = new SynthFilter().Tune(
            (1300 - 400 * force) * Math.Pow(4, random.Next()), 0.6);
        int count = Math.Min((int)(6 * seconds * Rate), sides[0].Length - place);
        for(int i = 0; i < count; i++) {
            double time = (double)i / Rate;
            filter.Add(random.Noise());
            double sample = Math.Min(1, time / 0.0006) * Math.Exp(-time / seconds) * filter.Band;
            sides[0][place + i] += left * sample;
            sides[1][place + i] += right * sample;
        }
    }


    // MAKE GALE
    // Returns both sides of wind, whose gusts are stronger, higher and faster the more force it
    // has. A strong one howls, at two pitches that wander.
    //
    static double[][] MakeGale(SynthNote note, IReadOnlyList<SynthSpan> forces, Changes changes,
                               SynthRandom random) {
        return HoldWeather(note, forces, side => {
            SynthFilter body = new(), howl = new(), second = new(), leaves = new();
            SynthFilter rumble = new SynthFilter().Tune(120, 0.7);
            double level = 0, howling = 0, hissing = 0;
            return (i, force) => {
                if(i % SynthCurve.Step == 0) {
                    // A gust reaches one side a little before the other.
                    int at = i + side * Rate / 4;
                    double gust = changes.Gusts.At(at), pitch = changes.Whistle.At(i);
                    double now = Math.Clamp(force + (0.1 + 0.2 * force) * gust +
                                            0.12 * force * changes.Flutter.At(at), 0, 1.25);
                    body.Tune(170 + 520 * now, 1.1);
                    howl.Tune((430 + 420 * now) * Math.Pow(2, 0.35 * pitch), 16);
                    second.Tune((690 + 560 * now) * Math.Pow(2, -0.3 * pitch), 20);
                    leaves.Tune(3200, 0.6);
                    level = 0.34 * ToGain(-WindRange * (1 - now));
                    howling = 1.7 * now * now * Math.Clamp(0.6 + 0.6 * pitch, 0, 1);
                    hissing = 0.05 + 0.1 * now;
                }
                double noise = random.Noise();
                body.Add(noise);
                rumble.Add(noise);
                howl.Add(noise);
                second.Add(noise);
                leaves.Add(noise);
                return level * (1.5 * body.Band + 1.3 * rumble.Low + howling * howl.Band +
                                0.6 * howling * second.Band + hissing * leaves.High);
            };
        });
    }


    // MAKE THUNDER
    // Returns both sides of one thunder, which is a recording, as shock waves made from numbers
    // never sounded like the real thing. The more force it has, the closer and louder it is.
    //
    static double[][] MakeThunder(double[] recording, double force, SynthRandom random) {
        double[] middle = VaryHit(recording, force, HitVariation.Pick(random),
                                  ThunderRange);

        // The recordings have one channel, but a real one is all around. What is added to one side
        // is taken from the other, so that nothing is lost where both are played as one.
        const double width = 0.45, feedback = 0.6;
        double[] around = middle;
        foreach(double seconds in new[] { 0.0229, 0.0371, 0.0533 }) {
            // An echo that leaves all tones as strong as they were, and only moves them in time.
            int delay = (int)(seconds * Rate);
            var next = new double[around.Length];
            for(int i = 0; i < next.Length; i++) {
                next[i] = -feedback * around[i];
                if(i >= delay) next[i] += around[i - delay] + feedback * next[i - delay];
            }
            around = next;
        }
        Fade(around, 0, 0.05);
        return [
            middle.Zip(around, (own, other) => LoudestThunder * (own + width * other)).ToArray(),
            middle.Zip(around, (own, other) => LoudestThunder * (own - width * other)).ToArray(),
        ];
    }
}
