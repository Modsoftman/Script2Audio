// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The piano of Synthesizer. It adds up the tones of the strings, with what makes them those of a
// piano: they are stiff, a felt hammer hits them, there are up to three for each key, dampers stop
// them, and the high ones are heard through the soundboard.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;


static partial class Synthesizer {
    // From here up, the strings have no dampers, as they stop soon enough by themselves.
    const double UndampedPitch = 1390;


    // STRIKE PIANO
    // Returns what makes the strings of "pitch" Hz, held down for "held" seconds, on each of two
    // sides that differ a little. "touch" is how hard the key is pressed, from 0 to 1, which only
    // changes how bright it is here. "random" makes no two notes alike, and "glide" is as for
    // StrikePartials.
    //
    static Func<Strike[]>[] StrikePiano(double pitch, double held, double touch,
                                        SynthRandom random, SynthGlide glide) {
        // How much too high the harmonics are, as the strings are stiff. Those of the bass are
        // wound with copper, and those of the treble short, so it is the least in between.
        double key = 69 + 12 * Math.Log2(pitch / 440);
        double stiffness = Math.Exp(0.0926 * key - 13.64) + Math.Exp(-0.0847 * key - 5.82);

        // From B4 up, the notes gradually go through the soundboard. Few harmonics of the high ones
        // can be heard, so without it they sound like plain waves. The low ones don't need it, and
        // it would take long for all their harmonics.
        double treble = Ease((key - 71) / 9);

        // The harder the hammer hits, the harder its felt is, and the brighter the tone.
        double bright = (1250 + 0.55 * pitch) * (0.4 + 0.6 * touch) * (0.95 + 0.1 * random.Next());
        double longest = Math.Clamp(8.5 * Math.Pow(262 / pitch, 0.45), 1.6, 18);
        double place = 0.122 + 0.006 * random.Next();

        var sides = new List<Partial>[] { [], [] };
        // In the middle of the keyboard, the harmonics are about as loud as was measured on a real
        // piano: the lowest is much louder than the next few, or they would sound like the stops of
        // an organ, and there are faint ones far above. "slope" is how many decibels each octave of
        // them loses. That is only for firm notes, as soft ones would sound plucked with it.
        double real = Ease((key - 46) / 12) * (1 - Ease((key - 69) / 8)) *
                      Ease((touch - 0.4) / 0.3);
        double slope = 5.5 + 14.5 * Math.Pow(Math.Max(0, key - 52) / 32, 1.6);
        slope *= 1 + 0.1 * (0.85 - touch);
        double power = 0, realPower = 0;
        for(int h = 1; h <= 90; h++) {
            double ratio = h * Math.Sqrt((1 + stiffness * h * h) / (1 + stiffness));
            double tone = pitch * ratio;
            if(tone > 12000) break;
            // The hammer hits an eighth of the way along, and hardly moves the harmonics that stay
            // still there. It is as wide as it is, so they aren't gone altogether.
            double comb = Math.Sin(Math.PI * h * place);
            comb = Math.CopySign(Math.Sqrt(comb * comb + 0.02), comb);
            double level = comb * Math.Exp(-tone / bright) / h * PianoBody(tone);
            power += level * level;
            if(real > 0) {
                double measured = 0.4 * Math.Pow(h, -slope / 6.02) * PianoBody(tone) /
                                  (1 + Math.Pow(tone / 8000, 4));
                level = Math.Sign(level) * Math.Pow(Math.Abs(level), 1 - real) *
                        Math.Pow(measured, real);
            }
            realPower += level * level;
            if(Math.Abs(level) < 3e-5) continue; // too quiet to hear, and most of the work
            double seconds = longest / (1 + 0.06 * (h - 1) +
                                        Math.Pow(tone / (3200 + 1600 * treble), 1.5));
            foreach(List<Partial> side in sides) {
                // The strings of a key first move together, which the soundboard soon takes away,
                // the most of it at once. What is left is how they differ, which is quieter, goes
                // on for much longer, and beats slowly.
                double own = level * (0.8 + 0.4 * random.Next());
                // The highest ones are only there for a moment, as the hammer hits.
                double spark = 1.6 * real * Math.Min(1, Math.Pow(tone / 2500, 1.5));
                if(spark > 0.02) side.Add(new Partial(ratio, spark * own, 0.22));
                side.Add(new Partial(ratio, 0.6 * own, 0.22 * seconds));
                side.Add(new Partial(ratio, 0.5 * own, seconds));
                foreach(int way in new[] { 1, -1 }) {
                    double cents = way * (1 + treble) * (0.25 + 0.45 * random.Next());
                    side.Add(new Partial(ratio * ToRatio(cents),
                                         (0.06 + 0.12 * random.Next()) * own, 3.2 * seconds));
                }
            }
        }

        bool isDamped = pitch < UndampedPitch;
        double release = Math.Clamp(0.28 * Math.Sqrt(262 / pitch), 0.15, 0.6);
        double all = Math.Min(isDamped ? held + 1.2 * release : 5, 3 * longest);
        double attack = Math.Clamp(0.0022 * Math.Pow(262 / pitch, 0.4), 0.0008, 0.004);
        double loud = Math.Sqrt(power / realPower) * PianoLevel(pitch) * (1 - 0.2 * treble);
        double pan = PanOf(pitch, 330, 0.12);
        double wood = Math.Clamp(0.3 * Math.Pow(pitch / 700, 0.8), 0.15, 1) * (0.4 + 0.6 * touch);
        const double thump = 0.2, knocking = 0.12, tick = 0.03;
        return sides.Select<List<Partial>, Func<Strike[]>>((side, index) => {
            SynthRandom noise = SplitOffNoise(random, (int)(all * Rate), thump, knocking, tick);
            return () => [MakeSide(side, isRight: index == 1, noise)];
        }).ToArray();

        Strike MakeSide(List<Partial> side, bool isRight, SynthRandom noise) {
            double[] samples = glide is not null
                ? StrikePartials(pitch, all, side, attack, 0, 1, glide)
                : treble > 0 ? RingBoard(pitch, all, side, treble, wood, isRight)
                             : RingStrings(pitch, all, side);
            int rise = glide is not null ? 0 : Math.Min(samples.Length, (int)(attack * Rate));
            for(int i = 0; i < rise; i++) samples[i] *= Ease((double)i / rise);
            // The key and the hammer knock on the wood, which is heard the most in the treble.
            double knock = 0.1 + 0.25 * touch;
            AddNoise(samples, thump, noise, 120, 1.5, time => 0.9 * knock * FallAt(time, 0.13));
            AddNoise(samples, knocking, noise, 420, 1, time => 0.35 * knock * FallAt(time, 0.07));
            AddNoise(samples, tick, noise, 2300, 0.8, time => 0.12 * knock * FallAt(time, 0.02));
            for(int i = (int)(held * Rate); isDamped && i < samples.Length; i++) {
                samples[i] *= FallAt((double)i / Rate - held, release);
            }
            Fade(samples, 0.0004, Math.Min(0.03, all / 4));
            return new Strike(0, samples, loud, pan + (isRight ? 0.5 : -0.5));
        }
    }



    // RING STRINGS
    // Does what StrikePartials does for a steady "pitch", in a fraction of the time, as a piano has
    // so many tones: "seconds" of "partials", which start at once.
    //
    static double[] RingStrings(double pitch, double seconds, List<Partial> partials) {
        var samples = new double[(int)(seconds * Rate)];
        foreach(Partial partial in partials) {
            AddTone(samples, partial.Level, pitch * partial.Ratio, partial.Seconds, 0);
        }
        return samples;
    }

    // Adds a tone of "pitch" Hz to "samples", which starts at "phase" and falls by 60 decibels in
    // "seconds".
    static void AddTone(double[] samples, double level, double pitch, double seconds,
                        double phase) {
        var wave = new Wave(pitch, phase, FallPerSample(seconds));
        int count = (int)Math.Min(samples.Length, 1.4 * seconds * Rate);
        for(int i = 0; i < count; i++) samples[i] += level * wave.Next();
    }


    // BOARD MODE
    // One of the ways in which the soundboard swings. "Speed" is how fast it dies away and turns,
    // as the real and the imaginary part, in radians a second. "Left" and "Right" are how strongly
    // each side hears it, and where in its wave.
    //
    readonly record struct BoardMode(Complex Speed, Complex Left, Complex Right);

    static readonly BoardMode[] Board = MakeBoard();

    static BoardMode[] MakeBoard() {
        var random = new SynthRandom(61);
        var modes = new List<BoardMode>();
        for(double pitch = 90; pitch < 12000; pitch += 25) {
            double turn = 2 * Math.PI * (pitch + 20 * random.Next()), fall = 0.011 * turn;
            // The sides mostly agree, or they would cancel each other out where they are mixed.
            Complex both = Any();
            modes.Add(new BoardMode(new Complex(-fall, turn), both + 0.35 * Any(),
                                    both + 0.35 * Any()));

            // The sooner it dies away, the stronger it has to be to count as much.
            Complex Any() => Complex.FromPolarCoordinates(
                Math.Sqrt(fall) * (0.4 + 1.2 * random.Next()), 2 * Math.PI * random.Next());
        }
        return modes.ToArray();
    }


    // RING BOARD
    // Does what RingStrings does, but as the strings are heard through the soundboard, on the right
    // if "isRight" is true. The board gives each tone its place in its wave, and swings in its own
    // ways until it has settled, which is what makes a hit sound like wood. "treble" is how much
    // of the sound goes through it, from 0 to 1, and "wood" how hard the hammer hits it directly.
    //
    static double[] RingBoard(double pitch, double seconds, List<Partial> partials, double treble,
                              double wood, bool isRight) {
        var samples = new double[(int)(seconds * Rate)];
        double fallOf60 = 3 * Math.Log(10);
        Complex[] speeds = partials.Select(partial => new Complex(
            -fallOf60 / partial.Seconds, 2 * Math.PI * pitch * partial.Ratio)).ToArray();
        double[] levels = partials.Select(partial => partial.Level).ToArray();

        // What the board makes of each tone once it has settled.
        Complex[] answers = speeds.Select(speed => Board.Aggregate(Complex.Zero, (sum, mode) =>
            sum + 0.5 * (SideOf(mode) / (speed - mode.Speed) +
                         Complex.Conjugate(SideOf(mode)) /
                         (speed - Complex.Conjugate(mode.Speed))))).ToArray();
        double gain = 1 / Math.Exp(answers.Average(answer => Math.Log(answer.Magnitude)));
        Complex[] heard = answers.Select(answer => 1 - treble + treble * gain * answer).ToArray();

        // It favors some tones, but a piano is voiced so that its keys are even, so little of that
        // is left, and the note as a whole is as strong as it was.
        double strength = Math.Sqrt(levels.Sum(level => level * level));
        for(int k = 0; k < levels.Length; k++) {
            levels[k] *= Math.Pow(Math.Max(heard[k].Magnitude, 0.05), -0.85);
        }
        double all = strength / Math.Sqrt(levels.Zip(heard).Sum(
            tone => Math.Pow(tone.First * tone.Second.Magnitude, 2)));

        for(int k = 0; k < levels.Length; k++) {
            AddTone(samples, all * levels[k] * heard[k].Magnitude, pitch * partials[k].Ratio,
                    partials[k].Seconds, heard[k].Phase);
        }

        // How it swings until then is exactly what it takes for it to start from rest. The hammer
        // adds to that, the less the higher.
        double hit = wood * strength / gain / Math.Sqrt(Board.Sum(
            mode => Math.Pow(SideOf(mode).Magnitude * Soften(mode), 2)));
        foreach(BoardMode mode in Board) {
            Complex sum = hit * Soften(mode);
            for(int k = 0; k < levels.Length; k++) {
                (Complex off, double turn) = (mode.Speed - speeds[k].Real, speeds[k].Imaginary);
                sum += levels[k] * turn / (off * off + turn * turn);
            }
            sum *= all * treble * gain * SideOf(mode);
            // A cosine is a sine that is a quarter of a wave further on.
            AddTone(samples, sum.Magnitude, mode.Speed.Imaginary / (2 * Math.PI),
                    -fallOf60 / mode.Speed.Real, sum.Phase + Math.PI / 2);
        }
        return samples;

        Complex SideOf(BoardMode mode) => isRight ? mode.Right : mode.Left;

        double Soften(BoardMode mode) {
            return 1 / (1 + Math.Pow(mode.Speed.Imaginary / (2 * Math.PI * 1800), 2));
        }
    }


    // How much of a tone of "pitch" Hz the soundboard of a piano gives. It has many places where it
    // rings, so neighboring notes and harmonics aren't quite as loud as each other.
    static double PianoBody(double pitch) {
        double ripple = 0.08 * Math.Sin(pitch / 31) + 0.08 * Math.Sin(pitch / 73 + 1) +
                        0.06 * Math.Sin(pitch / 190 + 2);
        return (1 + ripple) / (1 + Math.Pow(75 / pitch, 2));
    }

    // Makes all the keys about as loud as each other to listen to.
    static double PianoLevel(double pitch) => 0.5 * (1 + Math.Pow(pitch / 1000, 1.1));
}
