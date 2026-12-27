// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// What a voice or a sound is heard through, such as a closed door. An effect is part of the audio
// that is decoded, as a tempo is, and TaskAGI is never sent it.

using System;
using System.Collections.Generic;


// VOICE EFFECT
// The effects that a script can have, by name. Null stands for no effect.
//
public static class VoiceEffect {
    // This turns off the effect of the character or the sound.
    public const string None = "none";

    // Each effect is only filters so far, one after another, that keep what is below a frequency.
    // The door's take away the consonants, but leave the words clear enough to follow.
    static readonly Dictionary<string, double[]> Filters = new() {
        ["through-door"] = [700, 1800],
    };

    public static readonly string[] Names = [None, .. Filters.Keys];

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
        return effect is null || Filters.ContainsKey(effect);
    }


    // APPLY
    // Changes the samples to how they sound with the effect, which may be null. They stay as long.
    // "rate" is in samples of each channel a second. If they repeat, the end leads into the start.
    //
    public static void Apply(string effect, Span<short> samples, int channels, int rate,
                             bool isLoop = false) {
        if(effect is null || samples.IsEmpty) return;
        int count = samples.Length / channels;
        int leadIn = isLoop ? (int)(LeadInSeconds * rate) : 0;
        for(int channel = 0; channel < channels; channel++) {
            var filters = Array.ConvertAll(
                // A filter is tuned for the rate of the synthesizer.
                Filters[effect], frequency => new SynthFilter().Tune(
                    frequency * Synthesizer.Rate / rate, Smooth));
            for(int i = -leadIn; i < count; i++) {
                int from = i >= 0 ? i : (i % count + count) % count;
                double sample = samples[from * channels + channel];
                foreach(SynthFilter filter in filters) {
                    filter.Add(sample);
                    sample = filter.Low;
                }
                if(i < 0) continue;
                samples[i * channels + channel] = (short)Math.Clamp(
                    Math.Round(sample), short.MinValue, short.MaxValue);
            }
        }
    }
}
