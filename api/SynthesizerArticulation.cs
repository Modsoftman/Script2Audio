// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// How soon the player lets go and how much of the strike still rings.

using System;

static partial class Synthesizer {
    // Quick brass notes need the next stronger tongue to stand apart.
    static int Tongue(SynthNote note) => note.Articulation == 0 ? 0
        : note.Articulation + (note.Fast ? 1 : 0);


    // PLAYED TIME
    // Seconds until the last word of an articulated note is released. The clock, the pedal
    // and the sound that dies away after release are independent of this. A glide needs the
    // same time as the player, so it reaches its destination before the note ends.
    //
    internal static double PlayedTime(SynthNote note) {
        double seconds = note.Last;
        bool sharp = note.Articulation == 2;
        double fast = Ease((0.45 - seconds) / 0.24);
        double Hold(double first, double second, double cap = 0.35) =>
            sharp ? Math.Min(0.15, seconds * second) : Math.Min(cap, seconds * first);
        switch(note.Instrument) {
        case "violin" or "viola" or "cello" or "double bass":
            return Hold(0.5, 0.25 + 0.14 * Math.Clamp((0.4 - seconds) / 0.19, 0, 1));
        case "flute":
            return Hold(0.5 - 0.12 * fast, 0.25 - 0.05 * fast);
        case "oboe" or "clarinet" or "bassoon":
            double extra = note.Instrument == "bassoon" ? 0.055 * fast : 0;
            return Hold(0.5 - 0.17 * fast + extra, 0.25 - 0.065 * fast + extra);
        case "trumpet":
            return Tongue(note) switch {
                1 => Math.Min(0.35, seconds * 0.5),
                2 => Math.Min(0.15, seconds * 0.27),
                _ => Math.Min(0.085, seconds * 0.16),
            };
        case "horn" or "trombone" or "tuba":
            int tongue = Tongue(note);
            if(tongue == 1) return Math.Min(0.35, seconds * 0.5);
            double more = note.Instrument == "tuba" ? 0.1
                        : note.Instrument == "horn" ? 0.035 : 0.06;
            double held = Math.Min(0.15 + more * 0.3, seconds * (0.25 + more));
            return tongue == 2 ? held : held * (note.Instrument == "tuba" ? 0.71 : 0.61);
        case "choir" or "choir ooh": return Hold(0.5, 0.28, 0.34);
        case "strings": return Hold(0.46, 0.24, 0.34);
        case "organ": return Hold(0.44, 0.21, 0.34);
        case "pad": return Hold(0.5, 0.25, 0.34);
        case "piano": return Hold(0.5, 0.25);
        case "timpani":
            double bass = DrumSize(note);
            return sharp ? 0.06 * bass : note.Fast ? 0.109 * bass : 0.095;
        case "drums":
            return Hold(0.47, 0.2);
        default:
            return Damping(note).Held;
        }
    }

    static double DrumSize(SynthNote note) =>
        Math.Clamp(Math.Sqrt(147 / note.Pitches[^1].EndFrequency), 0.86, 1.42);

    // Echo of the shortened strikes only. The long echo of the drum or bell can hide
    // the damping altogether. Keep the room of unmarked notes even in a mixed chord.
    static double? EchoOf(SynthNote note) {
        if(note.Articulation == 0) return null;
        bool sharp = note.Articulation == 2;
        return note.Instrument switch {
            "timpani" => sharp ? 0.062 : note.Fast ? 0.17 : 0.09,
            "bell" when sharp => 0.38,
            "marimba" when !sharp && !note.Fast => 0.13,
            "organ" => sharp ? 0.42 : 0.65,
            "choir" or "choir ooh" => 0.45,
            _ => null,
        };
    }


    static bool IsDry(SynthNote note) =>
        note.Instrument is "marimba" or "music box" or "bell" ||
        note.Instrument == "guitar" && !note.Fast;


    // DAMPING
    // Seconds before contact and for the subsequent decay, the extra bite of the strike
    // and the frequency in Hz above which the hand muffles the ringing most.
    //
    static (double Held, double Decay, double Edge, double Cutoff) Damping(SynthNote note) {
        (double contact, double decay, double edge, double cutoff) = note.Instrument switch {
            "harp"      => (0.29, 0.22, 0.32, 1800),
            "guitar"    => (0.23, 0.15, 0.62, 1100),
            "music box" => (0.24, 0.14, 0.56, 2700),
            "bell"      => (0.32, 0.39, 0.42, 1200),
            "chime"     => (0.27, 0.22, 0.48, 2100),
            "marimba"   => (0.19, 0.16, 0.95, 900),
            _           => throw new ArgumentException(note.Instrument),
        };
        bool sharp = note.Articulation == 2;
        bool dry = IsDry(note);
        double held = Math.Min(contact, note.Last * 0.47);
        if(!sharp && !dry) return (held, decay, 0, cutoff);
        if(!sharp && note.Instrument == "marimba" && !note.Fast) {
            return (0.044, 0.073, edge, cutoff);
        }
        held *= 0.38;
        decay *= 0.52;
        if(dry && sharp) {
            held *= note.Instrument switch {
                "guitar" => 0.38,
                "bell" => 0.27,
                "music box" => 0.3,
                _ => 0.34,
            };
            decay *= note.Instrument == "bell" ? 0.3 : 0.42;
            edge *= 1.8;
        }
        return (held, decay, edge, cutoff);
    }


    // DAMP
    // Damp the final piece of a strike before adding the room. On a fast or very short
    // timpani hit, let the drumhead vibrate before the hand settles, without an extra click.
    //
    static double[] Damp(double[] samples, SynthNote note, double pitch, double from) {
        if(note.Articulation == 0 || note.Instrument is "pad" or "piano") return samples;
        bool drum = note.Instrument == "timpani";
        bool gentle = drum && (note.Articulation == 2 || note.Fast);
        double decay, edge, cutoff;
        if(drum) {
            decay = gentle ? (note.Articulation == 2 ? 0.145 : 0.24) : 0.17;
            decay *= gentle ? DrumSize(note) : Math.Clamp(Math.Sqrt(147 / pitch), 0.8, 1.45);
            edge = gentle ? 0 : 0.35;
            cutoff = 420;
        } else {
            (_, decay, edge, cutoff) = Damping(note);
            decay *= note.Instrument == "marimba" && !note.Fast && note.Articulation == 1
                ? Math.Clamp(Math.Sqrt(294 / pitch), 0.8, 1.45)
                : Math.Clamp(Math.Pow(330 / pitch, 0.2), 0.78, 1.35);
        }
        double held = note.Played - from;
        double low = 0, blend = gentle ? 0.06 : 1 - Math.Exp(-2 * Math.PI * cutoff / Rate);
        double attack = note.Articulation == 2 && IsDry(note) ? 0.008 : 0.017;
        for(int i = 0; i < samples.Length; i++) {
            double t = (double)i / Rate;
            low += blend * (samples[i] - low);
            double after = Math.Max(0, t - held);
            double bite = edge * Math.Exp(-t / attack);
            double mute = gentle ? 0.72 * Ease(after / 0.055) : 0.8 * Ease(after / (0.13 * decay));
            samples[i] += (bite - mute) * (samples[i] - low);
            if(gentle) after -= 0.016 * (1 - Math.Exp(-after / 0.016));
            samples[i] *= FallAt(after, decay);
        }
        return samples;
    }
}
