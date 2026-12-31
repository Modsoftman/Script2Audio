// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Makes what is heard in the dialog for tapping a rhythm: the ticks of the metronome, a tone for as
// long as a key is held, and the rhythm when it is played back. It is apart from Synthesizer, so
// that it never counts as a change to the sounds of scripts.

using System;
using System.Collections.Generic;

// The tock is for calibrating, where a key is let go on it.
public enum TickKind { Strong, Beat, Between, Tock }

// One thread can press keys and start something while another takes its samples. There is one
// channel. All times are in seconds.
public class TapSound {
    // How a tone starts and ends. Between two that follow each other, there is a short gap, or they
    // would sound as one.
    const double Attack = 0.004, Release = 0.03, Gap = 0.025;

    const double ToneLevel = 0.22, ToneHertz = 440;
    const double TickSeconds = 0.05;

    // A tone that sounds: when it started and ends, in samples, or long.MaxValue while its key is
    // held.
    class Voice {
        public long Start, End;
    }

    readonly object locker = new();
    readonly int rate;
    readonly List<Voice> voices = [];
    readonly List<(long Start, TickKind Kind)> sounding = [];
    IEnumerator<(double Time, TickKind Kind)> ticks;
    IEnumerator<(double Start, double End)> tones;
    (double Time, TickKind Kind)? nextTick;
    (double Start, double End)? nextTone;
    Voice held;

    // How many samples have been made, and at which of them what plays now started.
    long made, started;

    public TapSound(int rate) {
        this.rate = rate;
    }

    // Where what plays now started, in samples since the first one that was made.
    public long Started {
        get {
            lock(locker) return started;
        }
    }


    // PLAY
    // Has these be heard from now on, in place of what there was. Both have to be in order, and the
    // ticks can go on forever. They aren't read before they are needed.
    //
    public void Play(IEnumerable<(double Time, TickKind Kind)> ticks,
                     IEnumerable<(double Start, double End)> tones) {
        lock(locker) {
            (this.ticks, this.tones) = (ticks.GetEnumerator(), tones.GetEnumerator());
            nextTick = this.ticks.MoveNext() ? this.ticks.Current : null;
            nextTone = this.tones.MoveNext() ? this.tones.Current : null;
            started = made;
            LetGo();
        }
    }

    // Ends all of it. What sounds fades away.
    public void Stop() {
        lock(locker) {
            (nextTick, nextTone) = (null, null);
            LetGo();
        }
    }

    // Starts a tone that goes on until Unpress, in place of the one of the last key.
    public void Press() {
        lock(locker) {
            LetGo();
            voices.Add(held = new Voice { Start = made, End = long.MaxValue });
        }
    }

    public void Unpress() {
        lock(locker) {
            if(held is not null) held.End = Math.Max(made, held.Start + At(2 * Attack));
            held = null;
        }
    }

    void LetGo() {
        foreach(Voice voice in voices) voice.End = Math.Min(voice.End, made);
        held = null;
    }

    long At(double seconds) => (long)Math.Round(seconds * rate);


    // FILL
    // Puts the next samples in "samples", from -1 to 1.
    //
    public void Fill(Span<float> samples) {
        lock(locker) {
            samples.Clear();
            long end = made + samples.Length;
            while(nextTick is (double time, TickKind kind) && started + At(time) < end) {
                sounding.Add((started + At(time), kind));
                nextTick = ticks.MoveNext() ? ticks.Current : null;
            }
            while(nextTone is (double from, double to) && started + At(from) < end) {
                voices.Add(new Voice {
                    Start = started + At(from), End = started + At(Math.Max(from + Gap, to - Gap)),
                });
                nextTone = tones.MoveNext() ? tones.Current : null;
            }
            foreach(Voice voice in voices) AddTone(samples, voice);
            foreach((long start, TickKind kind) in sounding) AddTick(samples, start, kind);
            made = end;
            voices.RemoveAll(voice => voice.End < made - At(Release));
            sounding.RemoveAll(tick => tick.Start < made - At(TickSeconds));
            for(int i = 0; i < samples.Length; i++) samples[i] = Math.Clamp(samples[i], -1, 1);
        }
    }

    // A few overtones make it easier to hear on small speakers.
    void AddTone(Span<float> samples, Voice voice) {
        for(int i = (int)Math.Max(0, voice.Start - made); i < samples.Length; i++) {
            long place = made + i;
            double age = (place - voice.Start) / (double)rate, level = Math.Min(1, age / Attack);
            if(place > voice.End) {
                double left = 1 - (place - voice.End) / (Release * rate);
                if(left <= 0) return;
                level *= left * left;
            }
            double turn = 2 * Math.PI * ToneHertz * age;
            samples[i] += (float)(ToneLevel * level *
                (Math.Sin(turn) + 0.35 * Math.Sin(2 * turn) + 0.15 * Math.Sin(3 * turn)));
        }
    }

    void AddTick(Span<float> samples, long start, TickKind kind) {
        (double hertz, double loudness) = kind switch {
            TickKind.Strong => (1900, 0.75),
            TickKind.Beat   => (1250, 0.4),
            TickKind.Tock   => (620, 0.6),
            _               => (1250, 0.18),
        };
        for(int i = (int)Math.Max(0, start - made); i < samples.Length; i++) {
            double age = (made + i - start) / (double)rate;
            if(age >= TickSeconds) return;
            double level = Math.Min(1, age / 0.0008) * Math.Exp(-age / 0.008);
            samples[i] += (float)(loudness * level * Math.Sin(2 * Math.PI * hertz * age));
        }
    }
}
