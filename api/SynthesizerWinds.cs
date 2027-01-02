// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The brass of Synthesizer but for the trumpet, which is in SynthesizerTrumpet.cs, and its
// woodwinds that have a reed: one player for each note, whose tone gets brighter the harder it is
// blown. That is what brass is known by, more than by its harmonics.

using System;
using System.Collections.Generic;
using System.Linq;


static partial class Synthesizer {
    // WIND
    // What one of these instruments is like. "Body" is how loud it makes each harmonic. Above
    // "Cutoff" Hz they fall away, when the note "Middle" Hz is blown as hard as can be, and from
    // the part "Floor" of that when it is hardly blown at all. "Attack" and "Release" are how many
    // seconds a note takes to come and go, and "Blare" how much harder it is blown as it starts.
    // "Scoop" is how many cents flat it starts, "Vibrato" how many it goes up and down by when it
    // is sustained, and "Slide" how many seconds it takes to get to a note that it is tied to. "Breath"
    // is how loud the air is next to the tone, and "Chiff" the same as the note starts.
    //
    readonly record struct Wind(Harmonic Body, double Cutoff, double Middle, double Floor,
                                double Attack, double Release, double Blare, double Scoop,
                                double Vibrato, double Slide, double Breath, double Chiff);

    internal static bool IsWind(string instrument) => Winds.ContainsKey(instrument);

    static readonly Dictionary<string, Wind> Winds = new() {
        ["horn"]     = new(HornBody, Cutoff: 1000, Middle: 262, Floor: 0.25, Attack: 0.06,
                           Release: 0.1, Blare: 0.15, Scoop: 20, Vibrato: 5, Slide: 0.005,
                           Breath: 0.008, Chiff: 0.04),
        ["trombone"] = new(TromboneBody, Cutoff: 1500, Middle: 175, Floor: 0.25, Attack: 0.045,
                           Release: 0.08, Blare: 0.3, Scoop: 25, Vibrato: 7, Slide: 0.04,
                           Breath: 0.008, Chiff: 0.05),
        ["tuba"]     = new(TubaBody, Cutoff: 650, Middle: 87, Floor: 0.25, Attack: 0.07,
                           Release: 0.1, Blare: 0.15, Scoop: 20, Vibrato: 4, Slide: 0.005,
                           Breath: 0.01, Chiff: 0.05),
        ["clarinet"] = new(ClarinetBody, Cutoff: 2800, Middle: 262, Floor: 0.75, Attack: 0.05,
                           Release: 0.08, Blare: 0, Scoop: 8, Vibrato: 9, Slide: 0.003,
                           Breath: 0.02, Chiff: 0.06),
        ["oboe"]     = new(OboeBody, Cutoff: 4500, Middle: 440, Floor: 0.6, Attack: 0.03,
                           Release: 0.07, Blare: 0.1, Scoop: 8, Vibrato: 12, Slide: 0.003,
                           Breath: 0.012, Chiff: 0.06),
        ["bassoon"]  = new(BassoonBody, Cutoff: 2200, Middle: 131, Floor: 0.55, Attack: 0.045,
                           Release: 0.09, Blare: 0.1, Scoop: 8, Vibrato: 8, Slide: 0.003,
                           Breath: 0.02, Chiff: 0.06),
    };


    // How long before the end of a note the player stops blowing.
    const double TongueSeconds = 0.05;


    // How much quieter a long note is at its ends than in its middle. With much more, notes that
    // follow each other go "wow".
    const double BreathDepth = 0.2;


    // SUSTAINED
    // What a player does with a note that lasts, by itself or among others that it is tied to: it
    // swells, the vibrato grows with it, and both recede. The last one fades away, and by much more
    // if "isEnd" is true, because nothing comes after it. Quick notes have none of this.
    //
    class Sustained {
        readonly List<(double Start, double End)> parts = [];
        readonly bool isEnd;

        public Sustained(SynthNote note, double held, bool isEnd) {
            this.isEnd = isEnd;
            double start = 0;
            for(int k = 1; k < note.Pitches.Count; k++) {
                double next = note.Pitches[k].Start - note.Start;
                if(note.Pitches[k].Frequency == note.Pitches[k - 1].EndFrequency) continue;
                if(next >= held) break;
                parts.Add((start, next));
                start = next;
            }
            parts.Add((start, held));
        }

        // Returns how far it has swelled, how strong the vibrato is and how much is left of it as it
        // fades, each from 0 to 1.
        public (double Swell, double Vibrato, double Fade) At(double time) {
            int k = 0;
            while(k + 1 < parts.Count && time >= parts[k + 1].Start) k++;
            (double start, double end) = parts[k];
            double length = end - start, since = time - start, left = end - time;
            double amount = Ease((length - 0.6) / 0.8);
            double swell = amount * Ease(since / Math.Min(1.2, 0.5 * length)) *
                           Ease(left / Math.Min(1.4, 0.5 * length));
            double vibrato = amount * Ease((since - 0.25) / 0.6) * Ease(left / 0.4);
            double depth = k + 1 < parts.Count ? 0 : amount * (isEnd ? 0.65 : 0.2);
            double fade = 1 - depth * (1 - Ease(left / Math.Min(1.3, 0.5 * length)));
            return (swell, vibrato, fade);
        }
    }


    // BLOW WIND
    // Returns a note on one of the instruments above. Each note is as strong as the others,
    // however many harmonics it has. "isEnd" is whether no other one comes right after it.
    //
    static IEnumerable<Strike> BlowWind(SynthNote note, Wind wind, bool isEnd,
                                        SynthRandom random) {
        // The tongue stops the air a moment before the next note, or the end of this one would
        // hide its start, and notes that repeat would be a single long one.
        double held = note.Seconds - Math.Min(TongueSeconds, note.Seconds * 0.3);
        double attack = Math.Min(wind.Attack, held * 0.4);
        double release = Math.Min(wind.Release, note.Seconds * 0.3);
        bool brass = note.Instrument is "horn" or "trombone" or "tuba";
        int mode = brass ? Tongue(note) : note.Articulation;
        if(mode > 0) {
            held = note.Played;
            if(brass) {
                attack = Math.Min(held * 0.27, wind.Attack * (mode == 1 ? 0.65 : 0.34));
                release *= mode == 1 ? 0.72 : 0.53;
                if(mode == 3) {
                    attack *= 0.65;
                    release *= 0.67;
                }
            } else {
                double fast = Ease((0.45 - note.Last) / 0.24);
                attack = Math.Min(held * 0.23, wind.Attack * (mode == 1 ? 0.48 : 0.22));
                release *= mode == 1 ? 0.65 - 0.09 * fast : 0.4 - 0.06 * fast;
            }
        }
        double speed = 5 + 0.7 * random.Next(), phase = random.Next();
        (Func<double, double> slow, Func<double, double> push) =
            (Drift(0.7, random), Drift(1.2, random));
        var pitch = new HeldPitch(note, wind.Slide);
        double first = note.Pitches[0].Frequency;
        // High notes are brighter, but not by as much as they are higher.
        double top = wind.Cutoff * Math.Pow(first / wind.Middle, 0.35);
        double highest = Math.Min(12000, 6 * top);

        var sustained = new Sustained(note, held, isEnd);
        double Vibrato(double time) => sustained.At(time).Vibrato * SineOf(speed * time + phase);
        // A long note comes in gently, swells to its middle and recedes, in loudness but not in
        // tone. All that is tied is one breath, so that nothing dips between its notes.
        double length = Ease((held - 0.3) / 0.7), tongue = 1 - 0.7 * length;
        (double rise, double fall) = (Math.Min(0.8, 0.45 * held), Math.Min(1.1, 0.55 * held));
        double Breath(double time) => (1 - BreathDepth * length *
            (2 - Ease(time / rise) - Ease((held - time) / fall))) *
            (1 + 0.4 * sustained.At(time).Swell) * sustained.At(time).Fade;
        double Level(double time) => Swell(time, held, attack, release);
        double Start(double time) {
            double normal = tongue * wind.Blare * Math.Exp(-time / 0.1);
            if(mode == 0) return normal;
            if(brass) {
                if(mode == 3) return normal + 1.22 * Math.Exp(-time / 0.023);
                return normal + (mode == 1 ? 0.08 : 0.43) * Math.Exp(-time / 0.044);
            }
            double bite = note.Instrument switch {
                "bassoon" => 0.94,
                "oboe" => 0.58,
                _ => 0.72,
            };
            return normal + (mode == 1 ? 0.16 : bite) * Math.Exp(-time / 0.03);
        }

        // How loud a harmonic is when the instrument is blown this hard, where 1 is a held note.
        double ToneOf(double tone, int harmonic, double blown) {
            double over = tone / (top * (wind.Floor + (1 - wind.Floor) * blown));
            return wind.Body(tone, harmonic) / (1 + over * over * over);
        }

        double power = 0;
        for(int h = 1; first * h < highest; h++) power += Math.Pow(ToneOf(first * h, h, 1), 2) / 2;
        double loud = Math.Sqrt(power);

        double[] samples = Hold(
            held + release,
            time => pitch.At(time) * ToRatio(wind.Vibrato * Vibrato(time) + 3 * slow(time) -
                                             wind.Scoop * Math.Exp(-time / 0.02)),
            time => Level(time) * Breath(time) * (1 + 0.6 * Start(time) + 0.05 * push(time) +
                                   0.009 * wind.Vibrato * Vibrato(time)),
            (tone, harmonic, time) => ToneOf(
                tone, harmonic, Level(time) * (1 + Start(time) + 0.05 * push(time) +
                                               0.12 * sustained.At(time).Swell)),
            highest, random);
        double chiff = (brass ? 1 : 1 + 0.48 * mode) * tongue * wind.Chiff;
        AddNoise(samples, held + release, random, Math.Min(5000, 1.6 * wind.Cutoff), 0.6,
                 time => loud * Level(time) * Breath(time) *
                         (wind.Breath + chiff * Math.Exp(-time / 0.025)));
        return [new Strike(0, samples, 0.2 / loud)];
    }


    // The hand in the bell of a horn keeps it dark.
    static double HornBody(double tone, int harmonic) => 0.25 + PeakAt(tone, 380, 0.9);

    static double TromboneBody(double tone, int harmonic) {
        return 0.3 + PeakAt(tone, 520, 1) + 0.3 * PeakAt(tone, 1500, 2);
    }

    static double TubaBody(double tone, int harmonic) => 0.3 + PeakAt(tone, 240, 0.9);

    // A clarinet is a pipe that is closed at one end, which has hardly any of the even harmonics,
    // until they are too high for its holes to matter. That makes it hollow.
    static double ClarinetBody(double tone, int harmonic) {
        double even = harmonic % 2 == 1 ? 1 : 0.05 + 0.75 * Ease(Math.Log2(tone / 1000) / 1.6);
        return even * (0.6 + 0.5 * PeakAt(tone, 1600, 2)) / Math.Pow(harmonic, 0.8);
    }

    // An oboe and a bassoon each ring at two places, whatever the note is, as a mouth does. That
    // makes them nasal.
    static double OboeBody(double tone, int harmonic) {
        return (0.15 + PeakAt(tone, 1150, 1.8) + 0.3 * PeakAt(tone, 2900, 3.5)) /
               Math.Pow(harmonic, 0.25);
    }

    static double BassoonBody(double tone, int harmonic) {
        return (0.15 + PeakAt(tone, 480, 1.6) + 0.4 * PeakAt(tone, 1200, 3)) /
               Math.Pow(harmonic, 0.25);
    }
}
