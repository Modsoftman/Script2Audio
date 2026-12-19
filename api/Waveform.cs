// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The shape of a sound, for drawing it. It only keeps how far the sound goes in each short part of
// it, as a drawing has far fewer points than a sound has samples.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;


// WAVEFORM
// The shape of one whole sound file, before any trimming.
//
public class Waveform {
    // How many parts a second of the sound has. This is the most detail that can be drawn.
    public const int PartsPerSecond = 800;

    // The lowest and highest sample in each part, of any channel.
    readonly List<(float Low, float High)> parts = new();

    // How long the sound is.
    public double Seconds { get; }

    // How many seconds at the start are only silence that an encoder added, which is never played.
    public double Padding { get; }


    // CONSTRUCTOR
    // Finds the shape of "sound".
    //
    internal Waveform(DecodedSound sound) {
        Seconds = sound.Seconds;
        Padding = sound.Padding.Start;
        (int channels, int rate) = (sound.Format.Channels, sound.Format.SampleRate);
        ReadOnlySpan<short> samples = MemoryMarshal.Cast<byte, short>(sound.Samples);
        long count = samples.Length / channels;
        for(long part = 0; ; part++) {
            // These are the first samples of this part and of the next, rounded up. A rate below
            // PartsPerSecond would leave some parts without samples, so each has at least one.
            long first = (part * rate + PartsPerSecond - 1) / PartsPerSecond;
            long next = ((part + 1) * rate + PartsPerSecond - 1) / PartsPerSecond;
            if(first >= count) break;
            next = Math.Min(Math.Max(next, first + 1), count);
            short low = short.MaxValue, high = short.MinValue;
            foreach(short sample in samples[(int)(first * channels)..(int)(next * channels)]) {
                low = Math.Min(low, sample);
                high = Math.Max(high, sample);
            }
            parts.Add((low / 32768f, high / 32768f));
        }
    }


    // FIND RANGE
    // Returns the lowest and highest that the sound goes from "start" to "end", in seconds. They
    // are from -1 to 1, which is as loud as a file can be. Where there is no sound, both are 0.
    // "limiting" is what a limiter does to the sound, or null for the sound without one.
    //
    public (double Low, double High) FindRange(double start, double end,
                                               LimiterCurve limiting = null) {
        int first = Math.Max(0, (int)(start * PartsPerSecond));
        int last = Math.Min(parts.Count, Math.Max(first + 1, (int)(end * PartsPerSecond)));
        if(first >= last) return (0, 0);
        float low = float.MaxValue, high = float.MinValue;
        for(int i = first; i < last; i++) {
            float gain = limiting?.FindGain((i + 0.5) / PartsPerSecond) ?? 1;
            low = Math.Min(low, parts[i].Low * gain);
            high = Math.Max(high, parts[i].High * gain);
        }
        return (low, high);
    }


    // FIND LIMITING
    // Returns what a limiter does to the sound when it is played from "start" to "end", in seconds,
    // and "level" is what its volume multiplies it by.
    //
    public LimiterCurve FindLimiting(double start, double end, double level) {
        const double step = 1.0 / Limiter.StepsPerSecond;
        var limiter = new Limiter();
        var gains = new float[Math.Max(0, (int)Math.Ceiling((end - start) / step)) + 1];
        for(int i = 0; i < gains.Length; i++) {
            double from = start + i * step, to = Math.Min(from + step, end);
            (double low, double high) = from < to ? FindRange(from, to) : (0, 0);
            gains[i] = limiter.Follow((float)(Math.Max(-low, high) * level)).To;
        }
        return new LimiterCurve(start, gains);
    }
}
