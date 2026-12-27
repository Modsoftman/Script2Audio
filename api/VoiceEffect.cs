// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// What a voice or a sound is heard through, such as a closed door. An effect is part of the audio
// that is decoded, as a tempo is, and TaskAGI is never sent it.

using System;
using System.Collections.Generic;
using System.Linq;


// VOICE EFFECT
// The effects that a script can have, by name. Null stands for no effect.
//
public static class VoiceEffect {
    // This turns off the effect of the character or the sound.
    public const string None = "none";

    // How an effect is made. It keeps what is above each of LowCuts and below each of HighCuts, in
    // Hz. Ring is by how many decibels it is louder around RingFrequency. Drive is null if it isn't
    // distorted, and otherwise by how many decibels the loudest moment is over what a small speaker
    // can take. Then it is also made as loud as it was without the effect.
    record Recipe(double[] LowCuts, double[] HighCuts, double Ring = 0, double? Drive = null);

    // These were chosen by ear. The door takes away the consonants, but leaves the words clear
    // enough to follow.
    static readonly Dictionary<string, Recipe> Recipes = new() {
        ["phone"]        = new([500, 500], [2800, 2800], Ring: 8, Drive: 6),
        ["radio"]        = new([700, 700], [2500, 2500], Drive: 22),
        ["through-door"] = new([], [700, 1800]),
    };

    public static readonly string[] Names = [None, .. Recipes.Keys];

    // Where the small speaker of a telephone rings, and how narrowly.
    const double RingFrequency = 1800, RingSharpness = 1.5;

    // The most that quiet moments are made louder, in decibels, to make up for what an effect takes
    // away. Voices need less. Otherwise a deep rumble would turn into loud noise.
    const double MostGain = 24;

    // How sharply a filter starts to take away, without making what is just below it louder.
    static readonly double Smooth = Math.Sqrt(0.5);

    // More than enough for a filter to forget what came before.
    const double LeadInSeconds = 0.1;


    // TRY READ
    // Returns false if the text isn't the name of an effect. "effect" is null for no effect, which
    // is also what an empty text means.
    //
    public static bool TryRead(string text, out string effect) {
        effect = text.Trim().ToLowerInvariant();
        if(effect is "" or None) effect = null;
        return effect is null || Recipes.ContainsKey(effect);
    }


    // APPLY
    // Changes the samples to how they sound with the effect, which may be null. They stay as long.
    // "rate" is in samples of each channel a second. If they repeat, the end leads into the start.
    //
    public static void Apply(string effect, Span<short> samples, int channels, int rate,
                             bool isLoop = false) {
        if(effect is null || samples.IsEmpty) return;
        Recipe recipe = Recipes[effect];
        double peak = 0;
        foreach(short sample in samples) peak = Math.Max(peak, Math.Abs((double)sample));
        if(peak == 0) return;
        double drive = recipe.Drive is double decibels ? ToGain(decibels) / peak : 0;

        int count = samples.Length / channels;
        int leadIn = isLoop ? (int)(LeadInSeconds * rate) : 0;
        var changed = new float[samples.Length];
        for(int channel = 0; channel < channels; channel++) {
            var chain = new Chain(recipe, drive, rate);
            for(int i = -leadIn; i < count; i++) {
                int from = i >= 0 ? i : (i % count + count) % count;
                double sample = chain.Add(samples[from * channels + channel]);
                if(i >= 0) changed[i * channels + channel] = (float)sample;
            }
        }
        double gain = recipe.Drive is null ? 1 : FindGain(samples, changed, channels, drive);
        for(int i = 0; i < samples.Length; i++) {
            samples[i] = (short)Math.Clamp(Math.Round(changed[i] * gain), short.MinValue,
                                           short.MaxValue);
        }
    }


    // FIND GAIN
    // Returns what to multiply "changed" by for it to be as loud to listen to as "samples", but
    // without going over the loudest that a sample can be.
    //
    static double FindGain(ReadOnlySpan<short> samples, float[] changed, int channels,
                           double drive) {
        var before = new LoudnessMeter(channels);
        var after = new LoudnessMeter(channels);
        before.Add(samples);
        after.Add(changed);
        double most = ToGain(MostGain) / drive;
        foreach(float sample in changed) {
            if(sample != 0) most = Math.Min(most, short.MaxValue / Math.Abs((double)sample));
        }
        double power = after.Measure().Power;
        if(power == 0) return most;
        return Math.Min(most, Math.Sqrt(before.Measure().Power / power) * 32768);
    }

    static double ToGain(double decibels) => Math.Pow(10, decibels / 20);


    // CHAIN
    // Everything that one channel goes through, one sample at a time.
    //
    class Chain {
        readonly List<SynthFilter> lowCuts, highCuts, lastLowCuts = new(), lastHighCuts = new();
        readonly SynthFilter ring;
        readonly double ringGain, drive;


        // CONSTRUCTOR
        // "drive" is what to multiply by before distorting it, or 0 not to.
        //
        public Chain(Recipe recipe, double drive, int rate) {
            // A filter is tuned for the rate of the synthesizer.
            SynthFilter Make(double frequency, double sharpness) =>
                new SynthFilter().Tune(frequency * Synthesizer.Rate / rate, sharpness);
            this.drive = drive;
            lowCuts = recipe.LowCuts.Select(cut => Make(cut, Smooth)).ToList();
            highCuts = recipe.HighCuts.Select(cut => Make(cut, Smooth)).ToList();
            if(recipe.Ring != 0) {
                double gain = ToGain(recipe.Ring);
                ringGain = gain - 1;
                ring = Make(RingFrequency, RingSharpness * Math.Sqrt(gain));
            }
            if(drive == 0) return;
            // Distorting it adds sounds outside what is kept, so they are taken away again.
            lastLowCuts.Add(Make(recipe.LowCuts[0], Smooth));
            lastHighCuts.Add(Make(recipe.HighCuts[0], Smooth));
        }

        public double Add(double sample) {
            sample = Cut(sample, lowCuts, highCuts);
            if(ring is not null) {
                ring.Add(sample);
                sample += ring.Band * ringGain;
            }
            return drive == 0 ? sample
                              : Cut(Math.Tanh(sample * drive), lastLowCuts, lastHighCuts);
        }

        static double Cut(double sample, List<SynthFilter> lowCuts, List<SynthFilter> highCuts) {
            foreach(SynthFilter filter in lowCuts) {
                filter.Add(sample);
                sample = filter.High;
            }
            foreach(SynthFilter filter in highCuts) {
                filter.Add(sample);
                sample = filter.Low;
            }
            return sample;
        }
    }
}
