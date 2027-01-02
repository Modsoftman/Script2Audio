// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The instruments of Synthesizer that play recordings of real ones, which are in the folder
// "samples". A note is the nearest recording, moved to its pitch.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Linq;
using NVorbis;


static partial class Synthesizer {
    // Every third key was recorded, from the lowest one on, and each with four touches.
    const int SampledStep = 3;

    // From here up, a piano has no dampers, as its strings stop soon enough by themselves.
    const double UndampedPitch = 1390;

    // How many samples on each side of a place count for what is there, and how many places there
    // are between two samples for which that is worked out beforehand.
    const int SincReach = 16, SincPlaces = 512;

    // Where the part of a recording of a held note starts that can go on for longer, as a part of
    // its length, and how many seconds it takes to get from one place in it to another.
    const double SteadyPart = 0.45, SpliceSeconds = 0.08;

    // They are let go when memory is short, as a whole piano takes hundreds of megabytes.
    static readonly ConcurrentDictionary<string, WeakReference<double[][]>> Samples = new();

    static readonly double[] Sinc = MakeSinc();


    // PLAN PIANO RUN
    // Let each damper fall as the hand passes, unless the pedal holds it up. Keep a little
    // more hammer in the passing notes so their attacks come through the ringing strings.
    //
    static void PlanPianoRun(List<Func<Strike[]>> makers, SynthTune tune, SynthNote note,
                             SynthPath path, double level, bool hidden) {
        var keys = note.PianoRun().ToList();
        for(int i = 0; i < keys.Count; i++) {
            (double start, int key) = keys[i];
            bool last = i == keys.Count - 1;
            double pressed = (last ? note.Start + note.Played : keys[i + 1].Start) - start;
            double held = note.WrittenSeconds is null ? pressed : note.Start + note.Seconds - start;
            double pitch = 440 * Math.Pow(2, (key - 57) / 12.0);
            double touch = TouchAt(tune, note, start);
            var make = StrikePiano(pitch, touch, pressed, held, last ? note.Articulation : 0,
                                   brushing: !last);
            double gain = level * (last ? 1 : 0.82 + 0.08 * Math.Sin(key * 2.4));
            makers.Add(() => Array.ConvertAll(make(), side => side with {
                Start  = start,
                Level  = gain,
                Echo   = EchoOf(note),
                Volume = note.Volume,
                Path   = path,
                Hidden = hidden,
            }));
        }
    }


    // STRIKE PIANO
    // Returns what makes the note of "pitch" Hz of a piano, including any sustain. "touch"
    // is how hard the key is pressed, from 0 to 1, which only picks which recording it is, as all
    // those of a key are about as loud. "pressed" and "held" are the seconds the key is down
    // and the damper is up, respectively.
    //
    // Hardly more than the strike is heard of a quick note, so the hammer would stand out. As a
    // pianist does, this plays those with a lighter touch, and has them overlap a little.
    //
    static Func<Strike[]> StrikePiano(double pitch, double touch, double pressed, double held,
                                      int mode, bool brushing = false) {
        double key = 12 * Math.Log2(pitch / 440) + 57;
        (int lowest, int highest) = SynthRecipe.FindRange(SynthRecipe.PianoName);
        int near = lowest + SampledStep * (int)Math.Round((key - lowest) / SampledStep);
        near = Math.Clamp(near, lowest, highest);
        // The pedal delays the damper but doesn't change the pianist's touch.
        double quick = 1 - Math.Clamp((pressed - 0.1) / 0.35, 0, 1);
        touch *= mode == 2 ? 1.14 : 1 - (brushing ? 0.16 : 0.4) * quick;
        int layer = touch <= 0.5 ? 1 : touch <= 0.72 ? 2 : touch <= 0.93 ? 3 : 4;
        double recorded = 440 * Math.Pow(2, (near - 57) / 12.0);

        bool isDamped = pitch < UndampedPitch;
        double release = Math.Clamp(0.28 * Math.Sqrt(262 / pitch), 0.15, 0.6) *
                         (brushing ? 1 : 1 + 1.2 * quick);
        if(mode > 0) {
            release = (mode == 1 ? 0.21 : 0.13) * Math.Clamp(Math.Sqrt(262 / pitch), 0.75, 1.6);
        }
        return () => {
            double[][] sides = FindSamples($"piano-{near:00}-{layer}");
            int longest = isDamped ? (int)((held + 1.2 * release) * Rate) : int.MaxValue;
            double[] places = FindPlaces(sides[0].Length, longest, recorded, pitch, null);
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


    // The keys of the timpani that were recorded, each with three strengths, and two of each.
    static readonly int[] TimpaniKeys = [30, 35, 37, 40, 43];

    // How a drum is hit: which strength and which of its recordings it is, how far it is part of a
    // roll, from 0 to 1, how many seconds early or late it is, how many seconds later that drum is
    // hit again, how much higher it is, and how loud.
    record TimpaniHit(int Layer, int Take, double Rolled, double Late, double Next, double Higher,
                      double Level);


    // PLAN TIMPANI
    // Returns how each note is hit, which depends on the others of its pitch. No two that follow
    // each other are the same recording, and each is a little different, or a roll would sound like
    // a machine.
    //
    static Dictionary<SynthNote, TimpaniHit> PlanTimpani(SynthTune tune, SynthRandom random) {
        var hits = new Dictionary<SynthNote, TimpaniHit>(ReferenceEqualityComparer.Instance);
        foreach(var drum in tune.Notes.GroupBy(note => note.Pitches[0].Frequency)) {
            List<SynthNote> notes = drum.OrderBy(note => note.Start).ToList();
            TimpaniHit last = null;
            for(int i = 0; i < notes.Count; i++) {
                double start = notes[i].Start;
                double since = i > 0 ? start - notes[i - 1].Start : double.PositiveInfinity;
                double next = i + 1 < notes.Count ? notes[i + 1].Start - start
                                                  : double.PositiveInfinity;
                double gap = Math.Min(since, next);
                // The first and the last hit of a roll are struck like any other.
                double rolled = i == 0 || next > 0.3 ? 0 : 1 - Math.Clamp((gap - 0.1) / 0.12, 0, 1);

                double touch = TouchAt(tune, notes[i], start);
                double strength = touch <= 0.3  ? 1 + touch
                                : touch <= 0.65 ? 1.3 + (touch - 0.3) / 0.35 * 0.9
                                                : 2.2 + (touch - 0.65) / 0.35 * 0.8;
                // Where they are close together, chance decides between two strengths, so that a
                // swell doesn't step from one to the next. The strokes of a roll are lighter.
                double chance = random.Next() - 0.5;
                strength += (gap < 0.3 ? 0.7 * chance : 0) - 0.5 * rolled;
                int layer = Math.Clamp((int)Math.Round(strength), 1, 3);
                int take = random.Next() < 0.5 ? 1 : 2;
                if(last is not null && (last.Layer, last.Take) == (layer, take)) take = 3 - take;
                last = new TimpaniHit(layer, take, rolled, 0.008 * rolled * (random.Next() - 0.5),
                                      next, Math.Pow(2, 8 * (random.Next() - 0.5) / 1200),
                                      1 - 0.12 * random.Next());
                hits[notes[i]] = last;
            }
        }
        return hits;
    }


    // STRIKE TIMPANI
    // Returns what makes a kettledrum of "pitch" Hz. "glide" is as for StrikePartials.
    //
    static Func<Strike[]> StrikeTimpani(double pitch, TimpaniHit hit, SynthGlide glide) {
        double key = 12 * Math.Log2(pitch / 440) + 57;
        int near = TimpaniKeys.MinBy(recorded => Math.Abs(recorded - key));
        // A little higher than it should be is the same as if the drum was recorded lower.
        double drum = 440 * Math.Pow(2, (near - 57) / 12.0) / hit.Higher;
        return () => {
            double[][] sides = FindSamples($"timpani-{near}-{hit.Layer}-{hit.Take}");
            double[] places = FindPlaces(sides[0].Length, int.MaxValue, drum, pitch, glide);
            return [MakeSide(sides[0], places, -1), MakeSide(sides[1], places, 1)];
        };

        Strike MakeSide(double[] side, double[] places, double pan) {
            double[] samples = Array.ConvertAll(places, place => ReadBetween(side, place));
            // The mallet damps what the last hit left.
            for(int i = (int)Math.Min(samples.Length, hit.Next * Rate); i < samples.Length; i++) {
                samples[i] *= FallAt((double)i / Rate - hit.Next, 1.1);
            }
            if(hit.Rolled > 0) Soften(samples, hit.Rolled);
            Fade(samples, 0, 0.02);
            return new Strike(hit.Late, samples, hit.Level, pan);
        }
    }

    // On a head that rings already, a light stroke hardly clicks. Without this, the mallets of a
    // roll clatter.
    static void Soften(double[] samples, double rolled) {
        double part = 1 - Math.Exp(-2 * Math.PI * 415 / Rate), dull = 0.85 * rolled;
        double once = 0, twice = 0, rise = 0.006 * rolled * Rate;
        for(int i = 0; i < samples.Length; i++) {
            once += part * (samples[i] - once);
            twice += part * (once - twice);
            samples[i] = (samples[i] * (1 - dull) + 1.15 * twice * dull) * Math.Min(1, i / rise);
        }
    }


    // What differs between the bowed strings that have recordings. "Least" is how much the lowest
    // notes get of what high ones need, from 0 to 1. "Speed" is how many waves of vibrato there are
    // in a second. "Width" is how wide they are, "Wait" how long they take to come in a long note,
    // "Noise" how loud the bow is, and "Size" how high the body rings, all next to the cello's.
    // "Shot" is how much wider the vibrato is as a note starts. If "IsEven" is true, neither
    // vibrato nor the resonances of the body make the notes much louder or softer. "Apart" is how
    // many half steps there are from each string to the next, and "Uneven" how much softer some
    // notes are than others, by chance. "Harsh" is the key of a note that the body makes too loud
    // to the ear, if there is one. "Wood" is made for the size.
    record BowedString(string Name, double Least, double Speed, double Width, double Wait,
                       double Shot, double Noise, double Size, bool IsEven, int Apart = 7,
                       double Uneven = 0.2, double Harsh = 0) {
        public (int Late, double Level)[] Wood { get; } = MakeWood(Size);
    }

    static readonly Dictionary<string, BowedString> Bowed = new BowedString[] {
        new(SynthRecipe.ViolinName, Least: 0.4, Speed: 5.6, Width: 0.8, Wait: 0.1, Shot: 0.5,
            Noise: 0, Size: 2, IsEven: true, Harsh: 5 * 12 + 4),
        new(SynthRecipe.ViolaName, Least: 0.3, Speed: 5.4, Width: 0.85, Wait: 0.1, Shot: 0.4,
            Noise: 0, Size: 1.5, IsEven: true),
        new(SynthRecipe.CelloName, Least: 0, Speed: 5.2, Width: 1, Wait: 1, Shot: 0,
            Noise: 1, Size: 1, IsEven: false),
        new(SynthRecipe.BassName, Least: 0, Speed: 4.6, Width: 0.6, Wait: 0.5, Shot: 0.2,
            Noise: 0, Size: 0.7, IsEven: true, Apart: 5, Uneven: 0.08),
    }.ToDictionary(bowed => bowed.Name);


    // BOW
    // Returns a note on a bowed string. "touch" is how hard it is bowed, from 0 to 1, which only
    // picks which recording it is. If "isOther" is true, that is the one of the key beside it, so
    // that a note that is repeated isn't the same each time. If "isEnd" is false, another note
    // follows at once. "random" makes the notes differ.
    //
    static IEnumerable<Strike> Bow(SynthNote note, BowedString bowed, double touch, bool isOther,
                                   bool isEnd, SynthRandom random) {
        int mode = note.Articulation;
        double held = note.Played;
        int layer = touch <= 0.45 ? 1 : touch <= 0.85 ? 2 : 3;

        // The bow bites as it catches the string, and a short stroke is loudest there. The finger
        // or the bow stops a note as the next one starts, or quick ones would run together like
        // those of an organ. Only the body and the other strings still ring a little.
        double attack = Math.Min(0.07 - 0.045 * Math.Clamp(touch, 0, 1), held * 0.3);
        double shortness = 1 - Math.Clamp((held - 0.15) / 0.5, 0, 1);
        double bite = 0.15 + 0.35 * shortness, drop = 0.3 * shortness;
        // In notes that are quicker than four a second, the bow hardly leaves the string, and so
        // much of that would put gaps between them.
        double quick = 1 - Math.Clamp((held - 0.125) / 0.125, 0, 1);
        attack *= 1 - 0.4 * quick;
        bite *= 1 - 0.85 * quick;
        drop *= 1 - quick;
        double release = isEnd ? 0.14 + 0.06 * random.Next() : 0.035 + 0.035 * quick;
        double loud = 1 - bowed.Uneven * random.Next(), late = 0.008 * random.Next() * shortness;
        const double ring = 0.07, ringSeconds = 0.9;
        if(mode > 0) {
            attack = Math.Min(held * 0.25, mode == 1 ? 0.019 : 0.008);
            bite = mode == 1 ? 0.36 : 0.95;
            drop = mode == 1 ? 0.18 : 0.44;
            release = mode == 1 ? 0.045 : 0.032;
        }

        // Round off the slow strokes in the higher strings. For a bouncing bow, leave
        // enough of the string after contact to hear its pitch, especially on the bass.
        bool bounce = mode == 2 && note.Last < 0.4 && note.Lead == 0;
        double round = mode != 2 || bounce || note.Fast ? 0 : bowed.Name switch {
            "violin" => 0.65,
            "viola" => 0.65 * 0.78,
            _ => 0,
        };
        attack += 0.018 * round;
        bite *= 1 - 0.96 * round;
        drop *= 1 - 0.9 * round;
        if(bounce) {
            int stroke = (int)Math.Round(note.Start / note.Last) % 4;
            loud *= 1 - 0.045 * stroke;
            bite = 0;
            drop = 0;
        }

        // The players who were recorded play without vibrato. In a long note it comes late and
        // grows, and in a shorter one it is there almost at once, as a quarter of a second with a
        // pitch that doesn't move sounds like a synthesizer. The quickest have no time for it. No
        // two waves of it are the same. It stops while the finger slides. On the high notes it is
        // wider, and comes sooner.
        double length = Math.Clamp((held - 0.2) / 0.4, 0, 1);
        double soon = bowed.Wait * (1 - 0.5 * HeightOf(note.Pitches[0].Frequency, bowed));
        double vibratoStart = 0.03 + 0.12 * length * soon;
        double vibratoGrowth = 0.12 + 0.38 * length * soon;
        double speed = bowed.Speed + 0.5 * random.Next();
        double depth = bowed.Width * (13 + 5 * random.Next());
        double turns = random.Next(), still = 1;
        Func<double, double> bow = Drift(1.3, random), hand = Drift(1.1, random);
        Func<double, double> width = Drift(0.8, random);
        double vibrato = Math.Clamp((held - 0.13) / 0.08, 0, 1);
        vibrato *= mode == 0 ? 1 : mode == 1 ? 0.4 : round;
        var pitch = new HeldPitch(note, 0.006);

        // The finger never lands exactly on the pitch, and settles there.
        double off = (random.Next() - 0.5) * 16;
        double[] landings = [..FindPieces(note).Skip(1).Select(
            piece => piece[0].Start - note.Start)];

        var pitches = new double[(int)((held + 0.5 * ringSeconds) * Rate)];
        var aims = new double[pitches.Length]; // without the vibrato
        for(int i = 0; i < pitches.Length; i++) {
            double time = (double)i / Rate;
            turns += (speed + 0.35 * hand(time)) / Rate;
            double now = pitch.At(Math.Min(time, held));
            double earlier = pitch.At(Math.Clamp(time - 0.02, 0, held));
            double moved = 12 * Math.Abs(Math.Log2(now / earlier));
            still += ((moved > 0.02 ? 0 : 1) - still) / ((0.03 + 0.05 * bowed.Wait) * Rate);
            double cents = vibrato * still * depth * (1 + 1.5 * HeightOf(now, bowed)) *
                           (1 + 0.25 * width(time)) * (1 + bowed.Shot * Math.Exp(-time / 0.3)) *
                           Ease((time - vibratoStart) / vibratoGrowth) * SineOf(turns) +
                           off * Math.Exp(-time / 0.05);
            pitches[i] = now * ToRatio(cents);
            aims[i] = now;
        }
        double[] samples = ReadAlong(pitches, bowed.IsEven ? aims : pitches, bowed.Name, layer,
                                     isOther, random);
        samples = AddWood(AddBowNoise(samples, pitches, bowed, random), pitches, bowed);

        // The tone of a short stroke is brightest as the bow bites, and gets mellow as it leaves.
        double low = 0, lowPart = 1 - Math.Exp(-2 * Math.PI * 1500 / Rate);
        for(int i = 0; i < samples.Length; i++) {
            double time = (double)i / Rate, after = time - held;
            low += lowPart * (samples[i] - low);
            double bright = shortness * (0.5 * Math.Exp(-time / 0.05) -
                                         0.4 * Math.Clamp(time / held, 0, 1));

            if(mode == 2) bright += 0.65 * Math.Exp(-time / 0.026);
            bright += round * (0.07 - 0.16 * Math.Min(time / held, 1) - bright);
            if(bounce) bright = -0.12 - 0.78 * Ease((time - 0.012) / 0.067);
            // The body gives the E5 of the violin a lot around 2600 Hz, where the ear is keenest.
            double apart = Math.Abs(12 * Math.Log2(aims[i] / 440) + 57 - bowed.Harsh);
            double harsh = 1 - Math.Clamp(apart / 0.7, 0, 1);
            samples[i] += (bright - 0.5 * harsh) * (samples[i] - low);
            samples[i] *= 1 - 0.25 * harsh;

            // In a slur, the string is stopped for a moment as the next finger comes down.
            foreach(double landing in landings) {
                double near = (time - landing) / 0.012;
                if(Math.Abs(near) < 4) samples[i] *= 1 - 0.25 * Math.Exp(-near * near);
            }
            double level = Swell(time, held, attack, release);
            if(after > 0) level = Math.Max(level, ring * FallAt(after, ringSeconds));
            if(bounce) {
                // Let the string ring as the bow lifts. The low strings take longer to settle.
                const double contact = 0.022;
                double decay = 0.043 + 0.65 / aims[i];
                double elapsed = Math.Max(0, time - contact);
                level = Ease(time / 0.015) *
                        Math.Exp(-(elapsed - 0.009 * (1 - Math.Exp(-elapsed / 0.009))) / decay);
            }
            samples[i] *= level * loud * (1 + 0.08 * bow(time)) *
                          (1 + bite * Math.Exp(-time / 0.05)) *
                          (1 - drop * Math.Clamp(time / held, 0, 1));
        }
        Fade(samples, 0, 0.05);
        var strikes = new List<Strike> { new(late, samples) };
        foreach(double landing in landings) {
            double much = loud * (1 + bite * Math.Exp(-landing / 0.05)) *
                          (1 - drop * landing / held);
            double[] rung = RingOn(pitches, aims, (int)(landing * Rate), bowed, layer, isOther);
            if(rung is null) continue;
            for(int i = 0; i < rung.Length; i++) rung[i] *= much;
            strikes.Add(new Strike(late + landing, rung));
        }
        return strikes;
    }


    // RING ON
    // Returns how a string rings on by itself after the bow has left it, or null if it doesn't. In
    // a slur, that is so for an open string, as no finger stops it, when the next note is so much
    // higher that it is on another string. The lower the string, the louder and longer it
    // rings. "next" is the sample where the next note starts, and the other parameters are as for
    // ReadAlong. It stops when the bow gets back to the string.
    //
    static double[] RingOn(double[] pitches, double[] aims, int next, BowedString bowed, int layer,
                           bool isOther) {
        const double lasts = 1.8, comes = 0.02, stops = 0.06;
        double leap = bowed.Apart == 5 ? 4.5 : 5.5;
        int left = Math.Max(0, next - (int)(0.01 * Rate)); // the pitch moves a little before "next"
        double own = aims[left];

        // The lowest string has the lowest note.
        double above = 12 * Math.Log2(own / 440) + 57 - SynthRecipe.FindRange(bowed.Name).Lowest;
        int which = (int)Math.Round(above / bowed.Apart);
        if(which > 3 || Math.Abs(above - bowed.Apart * which) > 0.3) return null;
        double much = 0.45 - 0.1 * which, seconds = 3 - 0.5 * which;

        int settled = Math.Min(next + (int)(0.03 * Rate), aims.Length - 1);
        if(12 * Math.Log2(aims[settled] / own) < leap) return null;

        int back = settled;
        while(back < aims.Length && 12 * Math.Log2(aims[back] / own) >= leap) back++;
        int count = (int)(lasts * Rate);
        if(back < aims.Length) count = Math.Min(count, back - next + (int)(stops * Rate));

        // It is the same sound as before, so that the one goes on from the other, but it is held.
        var held = new double[next + count];
        for(int i = 0; i < held.Length; i++) held[i] = i < left ? pitches[i] : own;
        var heldAims = new double[held.Length];
        for(int i = 0; i < held.Length; i++) heldAims[i] = i < left ? aims[i] : own;
        double[] sound = ReadAlong(held, heldAims, bowed.Name, layer, isOther,
                                   new SynthRandom(7));
        sound = AddWood(sound, held, bowed);

        // The high overtones die away first.
        var rung = new double[count];
        double low = 0, lowPart = 1 - Math.Exp(-2 * Math.PI * 1500 / Rate);
        for(int i = 0; i < count; i++) {
            double time = (double)i / Rate;
            low += lowPart * (sound[next + i] - low);
            rung[i] = (low + Math.Exp(-time / 0.3) * (sound[next + i] - low)) *
                      much * Ease(time / comes) * FallAt(time, seconds);
        }
        Fade(rung, 0, stops);
        return rung;
    }


    // HEIGHT OF
    // Returns how much is done to a note of "pitch" Hz of what high ones need, which goes up to 1
    // from D4 to D5.
    //
    static double HeightOf(double pitch, BowedString bowed) =>
        Math.Clamp(Math.Log2(pitch / 440) + 7 / 12.0, bowed.Least, 1);


    // ADD BOW NOISE
    // Adds what is heard of the bow besides the note, mostly on the high ones: its hiss, and the
    // low noise of the body, which is loudest as the bow starts. The recordings lost that one when
    // the rumble below the notes was taken away, and sounded like a flute or a clarinet without
    // it. Returns the same samples.
    //
    static double[] AddBowNoise(double[] samples, double[] pitches, BowedString bowed,
                                SynthRandom random) {
        const double hiss = 0.035, body = 0.06;
        double high = 0.051 * bowed.Size, low = 0.017 * bowed.Size;
        double hissHigh = 0, hissLow = 0, bodyHigh = 0, bodySmooth = 0, bodyLow = 0;
        for(int i = 0; i < samples.Length; i++) {
            double noise = 2 * random.Next() - 1, height = HeightOf(pitches[i], bowed);
            // What is left of it is around 3000 Hz, and from 130 to 400 Hz on a cello.
            hissHigh += 0.45 * (noise - hissHigh);
            hissLow += 0.2 * (hissHigh - hissLow);
            bodyHigh += high * (noise - bodyHigh);
            bodySmooth += high * (bodyHigh - bodySmooth);
            bodyLow += low * (bodySmooth - bodyLow);
            double start = 1 + 2 * Math.Exp(-i / (0.05 * Rate));
            samples[i] += bowed.Noise * height *
                          (hiss * (hissHigh - hissLow) +
                           body * start * (bodySmooth - bodyLow));
        }
        return samples;
    }


    // ADD WOOD
    // Returns the samples with the resonances of a wooden body, which stay where they are when the
    // pitch moves. With them, each harmonic gets louder and softer in its own way as vibrato moves
    // it, as on a real one. Without them, vibrato sounds like a tape that runs unevenly, because
    // the resonances in a recording move along with its pitch. High notes get more of it.
    //
    static double[] AddWood(double[] samples, double[] pitches, BowedString bowed) {
        var wood = new double[samples.Length];
        for(int i = 0; i < samples.Length; i++) {
            double sum = 0;
            foreach((int late, double level) in bowed.Wood) {
                if(late > i) break;
                sum += level * samples[i - late];
            }
            wood[i] = samples[i] + (1 + 0.9 * HeightOf(pitches[i], bowed)) * sum;
        }
        if(!bowed.IsEven) return wood;

        // Only the tone shimmers with vibrato, and not the loudness, which sounds like a wow. It is
        // measured as far ahead as back, or it would be put right too late, and over at least three
        // waves, or it would follow each of them.
        double lowest = 440 * Math.Pow(2, (SynthRecipe.FindRange(bowed.Name).Lowest - 57) / 12.0);
        int reach = (int)(Math.Max(0.012, 1.5 / lowest) * Rate);
        double plain = 0, rung = 0;
        var even = new double[wood.Length];
        for(int i = -reach; i < wood.Length; i++) {
            if(i + reach < wood.Length) {
                plain += samples[i + reach] * samples[i + reach];
                rung += wood[i + reach] * wood[i + reach];
            }
            if(i > reach) {
                plain -= samples[i - reach - 1] * samples[i - reach - 1];
                rung -= wood[i - reach - 1] * wood[i - reach - 1];
            }
            if(i >= 0 && rung > 1e-12) even[i] = wood[i] * Math.Sqrt(Math.Max(0, plain) / rung);
        }
        return even;
    }


    // MAKE WOOD
    // Returns the echoes in the body, from the earliest on: how many samples late each is, and how
    // loud. They are always the same ones, as it is always the same instrument. "size" is as for
    // BowedString.
    //
    static (int, double)[] MakeWood(double size) {
        const int count = 48;
        const double first = 0.0015, last = 0.03, loud = 0.45;
        var random = new Random(7);
        var echoes = new (int Late, double Level)[count];
        for(int k = 0; k < count; k++) {
            double time = first + (last - first) * (k + random.NextDouble()) / count;
            double level = Math.Exp(-time / 0.013) * (0.5 + random.NextDouble());
            echoes[k] = ((int)(time / size * Rate), random.Next(2) == 0 ? level : -level);
        }
        double all = Math.Sqrt(echoes.Sum(echo => echo.Level * echo.Level));
        return [..echoes.Select(echo => (echo.Late, loud * echo.Level / all))];
    }


    // READ ALONG
    // Returns the sound of the instrument with those pitches, in Hz, one for each sample. Between
    // two keys it is a blend of the recordings of both, which goes from one to the other as the
    // pitch does, because a recording that is moved further no longer sounds like the instrument,
    // and a slide that went from each to the next at once would sound like steps. "layer" and
    // "isOther" say which recordings, as for Bow. "aims" are the pitches that decide which two keys
    // those are. If they have vibrato in them, a wide one goes back and forth between two
    // recordings, which partly cancel each other each time.
    //
    static double[] ReadAlong(double[] pitches, double[] aims, string name, int layer,
                              bool isOther, SynthRandom random) {
        // How far from a key, in half steps, only its own recording is heard, how long it takes at
        // least to go to another, and how much is compared to put their waves together.
        const double alone = 0.25, quickest = 0.02, compared = 0.02;
        const int block = 32;
        (int lowest, int highest) = SynthRecipe.FindRange(name);
        int other = !isOther ? 0 : KeyAt(0) > highest - 1 ? -1 : 1;

        // How much of each recording there is at the start of each block.
        int blocks = pitches.Length / block + 2;
        var parts = new SortedDictionary<int, double[]>();
        double step = block / (quickest * Rate);
        for(int k = 0; k < blocks; k++) {
            double key = Math.Clamp(KeyAt(k * block) + other, lowest, highest);
            int low = Math.Min((int)key, highest - 1);
            double high = Ease((key - low - alone) / (1 - 2 * alone));
            if(high < 1) FindParts(low);
            if(high > 0) FindParts(low + 1);
            foreach((int number, double[] part) in parts) {
                double goal = number == low ? 1 - high : number == low + 1 ? high : 0;
                part[k] = k == 0 ? goal : part[k - 1] + Math.Clamp(goal - part[k - 1], -step, step);
            }
        }

        // Each time that one of them is heard, from the first on.
        var spans = new List<(int Start, int End, int Key)>();
        foreach((int key, double[] part) in parts) {
            for(int k = 0; k < blocks; k++) {
                if(part[k] == 0) continue;
                int start = Math.Max(0, k - 1);
                while(k < blocks && part[k] > 0) k++;
                spans.Add((start * block, Math.Min(k * block, pitches.Length), key));
            }
        }
        spans.Sort();

        var samples = new double[pitches.Length];
        var all = new double[pitches.Length];
        var before = new List<(int Start, double[] Sound)>();
        foreach((int start, int end, int key) in spans) {
            if(end <= start) continue;
            double recorded = 440 * Math.Pow(2, (key - 57) / 12.0);
            var places = new double[end - start];
            for(int i = 1; i < places.Length; i++) {
                places[i] = places[i - 1] + pitches[start + i] / recorded;
            }
            double[] recording = FindSamples($"{name.Replace(' ', '-')}-{key:00}-{layer}")[0];
            double first = before.Count == 0 ? 0 : FindAlike(recording, places, start, recorded);
            double[] source = Continue(
                recording, (int)(first + places[^1]) + SincReach + 1, recorded, random);
            var sound = new double[places.Length];
            double[] part = parts[key];
            for(int i = 0; i < sound.Length; i++) {
                sound[i] = ReadBetween(source, first + places[i]);
                int k = (start + i) / block;
                double much = part[k] + (part[k + 1] - part[k]) * ((start + i) % block) / block;
                samples[start + i] += much * sound[i];
                all[start + i] += much;
            }
            before.Add((start, sound));
        }
        for(int i = 0; i < samples.Length; i++) samples[i] /= Math.Max(all[i], 1e-6);
        return samples;

        double KeyAt(int i) => 12 * Math.Log2(aims[Math.Min(i, aims.Length - 1)] / 440) + 57;

        void FindParts(int key) {
            if(!parts.ContainsKey(key)) parts[key] = new double[blocks];
        }

        // Returns where in the steady part of the recording its waves are most like those of the
        // recording that is heard at "start" already, so that the two don't cancel each other.
        // They stay together from there on, as both have the same pitch.
        double FindAlike(double[] recording, double[] places, int start, double recorded) {
            int from = (int)(SteadyPart * recording.Length), best = from;
            (int heardFrom, double[] heard) = before.MaxBy(
                one => Math.Min(one.Start + one.Sound.Length, start + (int)(compared * Rate)));
            int count = Math.Min(Math.Min((int)(compared * Rate), places.Length),
                                 heardFrom + heard.Length - start);
            double most = double.NegativeInfinity;
            for(int place = from; place < from + Rate / recorded; place++) {
                double like = 0;
                for(int i = 0; i < count; i += 2) {
                    like += heard[start - heardFrom + i] * recording[(int)(place + places[i])];
                }
                if(like > most) (best, most) = (place, like);
            }
            return best;
        }
    }


    // CONTINUE
    // Returns the recording of a held note of "pitch" Hz, going on for at least "count" samples. At
    // its end, it goes back to anywhere in the steady part, where the waves are most like those
    // that it leaves, so that neither the splice nor a pattern is heard.
    //
    static double[] Continue(double[] recording, int count, double pitch, SynthRandom random) {
        if(count <= recording.Length) return recording;
        int splice = (int)(SpliceSeconds * Rate), wave = (int)Math.Ceiling(Rate / pitch);
        int first = (int)(SteadyPart * recording.Length);
        // At least half of the steady part is heard before the next splice.
        int last = Math.Max(first, (first + recording.Length) / 2 - splice - wave);
        var samples = new List<double>(recording);
        while(samples.Count < count) {
            int from = first + (int)(random.Next() * (last - first)), end = samples.Count - splice;
            int best = from;
            double most = double.NegativeInfinity;
            for(int start = from; start < from + wave; start++) {
                double like = 0;
                for(int i = 0; i < splice; i++) like += samples[end + i] * recording[start + i];
                if(like > most) (best, most) = (start, like);
            }
            for(int i = 0; i < splice; i++) {
                double part = Ease((double)i / splice);
                samples[end + i] += part * (recording[best + i] - samples[end + i]);
            }
            samples.AddRange(recording.AsSpan(best + splice));
        }
        return [..samples];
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
    // Returns the left and the right side of the recording with that name, or its only one, which
    // is an Ogg Vorbis file in the library, at the rate of the mix.
    //
    static double[][] FindSamples(string name) {
        if(Samples.TryGetValue(name, out WeakReference<double[][]> kept) &&
           kept.TryGetTarget(out double[][] sides)) {
            return sides;
        }
        Assembly assembly = typeof(Synthesizer).Assembly;
        using Stream stream = assembly.GetManifestResourceStream($"samples/{name}.ogg");
        using var reader = new VorbisReader(stream);
        int channels = reader.Channels;
        var all = new float[channels * reader.TotalSamples];
        int count = 0;
        while(reader.ReadSamples(all, count, all.Length - count) is int read and > 0) {
            count += read;
        }
        sides = new double[channels][];
        for(int k = 0; k < channels; k++) sides[k] = new double[count / channels];
        for(int i = 0; i < count; i++) sides[i % channels][i / channels] = all[i];
        Samples[name] = new WeakReference<double[][]>(sides);
        return sides;
    }
}
