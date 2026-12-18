// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The shape of a sound, for drawing it. It only keeps how far the sound goes in each short part of
// it, as a drawing has far fewer points than a sound has samples.

using System;
using System.Collections.Generic;
using NAudio.Wave;


// WAVEFORM
// The shape of one whole sound file, before any trimming. SoundSampler.ReadWaveform makes it.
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
    // Reads all of "audio", which is "seconds" long, and starts with "padding" seconds that are
    // never played. Throws if it can't be read.
    //
    public Waveform(ISampleProvider audio, double seconds, double padding = 0) {
        Seconds = seconds;
        Padding = padding;
        int channels = audio.WaveFormat.Channels, rate = audio.WaveFormat.SampleRate;
        var buffer = new float[4096 * channels];
        long position = 0;
        while(audio.Read(buffer) is int count and > 0) {
            for(int i = 0; i < count; i++, position++) {
                int part = (int)(position / channels * PartsPerSecond / rate);
                // A rate below PartsPerSecond would leave some parts without samples.
                while(parts.Count <= part) parts.Add((buffer[i], buffer[i]));
                (float low, float high) = parts[part];
                parts[part] = (Math.Min(low, buffer[i]), Math.Max(high, buffer[i]));
            }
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
