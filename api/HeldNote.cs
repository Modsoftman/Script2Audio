// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// A note that sounds for as long as its key is held, of the piano in the Synthesize dialog. How
// long that will be isn't known when it starts, and a long note takes a while to make. So it
// starts with the note as it is in the recipe, and goes on with longer ones once they are ready.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using NAudio.Wave;

// One thread can add to it and release it while another takes its samples.
public class HeldNote {
    // A press that is shorter than this is a click, which plays the note for its own duration.
    public const double ClickSeconds = 0.3;

    // How long it takes to fade in, to fade out, and to change to a longer note.
    const double FadeIn = 0.003, FadeOut = 0.08, Change = 0.05;

    // Each note is as loud as its own highest peak lets it be, so a longer one starts as loud as
    // the one before it was, which "Match" is for, and comes to its own level in this many seconds.
    const double Settling = 0.5;
    const double MostMatch = 2;

    // "End" is the last place where the note is still held, before it dies away. All places are in
    // samples of each channel.
    record Take(short[] Samples, long Length, long End, double Match);

    readonly object locker = new();
    readonly double seconds;
    readonly Queue<Take> longer = new();
    Take now, before;

    // Where "now" took over from "before", how far it has got, and where it stops.
    long changed, place;
    long? end;
    long fade;

    // How long it was held, if it was released before there was anything to play.
    double? released;

    public int Channels { get; private set; }
    public int Rate { get; private set; }


    // CONSTRUCTOR
    // "seconds" is how long a click plays it for, or infinity for until it has died away.
    //
    public HeldNote(double seconds) {
        this.seconds = seconds;
    }


    // ADD
    // Adds the note itself, and later the same one held for longer, each longer than the last. The
    // WAV has 16-bit samples, and the note in it is held for "held" seconds.
    //
    public void Add(byte[] wav, double held) {
        using var reader = new WaveFileReader(new MemoryStream(wav));
        var bytes = new byte[reader.Length];
        reader.ReadExactly(bytes);
        short[] samples = MemoryMarshal.Cast<byte, short>(bytes).ToArray();
        (int channels, int rate) = (reader.WaveFormat.Channels, reader.WaveFormat.SampleRate);
        lock(locker) {
            if(now is null) (Channels, Rate) = (channels, rate);
            if(channels != Channels || rate != Rate) return;
            long length = samples.Length / channels;
            var take = new Take(samples, length, Math.Min(length, (long)(held * rate)), 1);
            if(now is null) {
                now = take;
                if(released is double time) Finish(time);
            } else {
                Take last = longer.Count > 0 ? longer.Peek() : now;
                longer.Clear();
                longer.Enqueue(take with { Match = FindMatch(last, take) });
            }
        }
    }

    // Returns how much louder "last" is than "next", just before it is no longer held.
    double FindMatch(Take last, Take next) {
        long to = last.End - (long)(Change * Rate), from = Math.Max(0, to - Rate / 5);
        double old = Measure(last), level = Measure(next);
        return old == 0 || level == 0 ? 1 : Math.Clamp(Math.Sqrt(old / level), 1 / MostMatch,
                                                       MostMatch);

        double Measure(Take take) {
            double sum = 0;
            for(long i = from * Channels; i < Math.Min(to, take.Length) * Channels; i++) {
                sum += (double)take.Samples[i] * take.Samples[i];
            }
            return sum;
        }
    }


    // RELEASE
    // Is for when the key is let go, "time" seconds after it was pressed. It then stops at once, or
    // goes on to the end of its duration if that was a click.
    //
    public void Release(double time) {
        lock(locker) {
            if(released is not null) return;
            released = time;
            if(now is not null) Finish(time);
        }
    }


    // HOLD
    // Is for when the pedal catches the note while it still sounds after a click. It then goes on
    // as if its key were held, until the next Release. Returns false if it has ended, or is about
    // to.
    //
    public bool Hold() {
        lock(locker) {
            if(released is not null && end is long last && place >= last - fade) return false;
            (released, end) = (null, null);
            return true;
        }
    }

    void Finish(double time) {
        bool isClick = time < ClickSeconds;
        fade = (long)(Math.Min(FadeOut, isClick ? seconds / 2 : time / 2) * Rate);
        double wanted = isClick ? seconds : place == 0 ? time : 0;
        end = wanted == double.PositiveInfinity
            ? long.MaxValue : Math.Max((long)(wanted * Rate), place + fade);
    }


    // FILL
    // Puts the next samples in "samples", from -1 to 1. Returns false if there are none left, which
    // can only be after Release.
    //
    public bool Fill(Span<float> samples) {
        lock(locker) {
            samples.Clear();
            if(now is null) return true;
            if(end is long last && (place >= last || place >= now.Length)) return false;
            for(int i = 0; i < samples.Length; i += Channels, place++) {
                if(place >= end) break;
                if(end is null && longer.Count > 0 && place >= now.End - (long)(Change * Rate)) {
                    (before, now, changed) = (now, longer.Dequeue(), place);
                }
                double part = before is null ? 1
                    : Math.Min(1, (place - changed) / (Change * Rate));
                double level = Math.Min(1, place / (FadeIn * Rate));
                if(end is long stop && stop - place < fade) level *= (double)(stop - place) / fade;
                double match = now.Match + (1 - now.Match) *
                               Math.Min(1, (place - changed) / (Settling * Rate));
                for(int j = 0; j < Channels; j++) {
                    double sample = part * match * SampleAt(now, j);
                    if(part < 1) sample += (1 - part) * SampleAt(before, j);
                    samples[i + j] = (float)Math.Clamp(level * sample, -1, 1);
                }
            }
            return true;
        }
    }

    double SampleAt(Take take, int channel) =>
        place < take.Length ? take.Samples[place * Channels + channel] / 32768.0 : 0;
}
