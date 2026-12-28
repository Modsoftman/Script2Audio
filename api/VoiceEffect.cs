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
    // Echoes are added to all of that, or null for none. If IsWarm, there is more of its lowest
    // sounds and less of its highest, and it is made as loud as it was too. Spread is how many
    // degrees each side is out of phase with the voice, in opposite directions, so that it seems to
    // come from nowhere. That is only for an effect with echoes. If IsFar, it is dulled, and swells
    // and fades as if the wind carried it. Quieter is by how many decibels it is then quieter than
    // it was without the effect.
    record Recipe(double[] LowCuts, double[] HighCuts, double Ring = 0, double? Drive = null,
                  Echoes Echoes = null, bool IsWarm = false, double Spread = 0,
                  bool IsFar = false, double Quieter = 0);

    // The echoes of a room, as SynthReverb makes them. Feedback is how much of an echo is left the
    // next time around, Damping is as there, and Level is what to multiply them by. Seconds is how
    // long they go on, which is a little longer than they take to be 60 decibels quieter.
    record Echoes(double Feedback, double Damping, double Level, double Seconds) {
        // SynthReverb is made for larger rooms, so this can be below 0 for it.
        public SynthReverb Make(bool isRight) => new(isRight, (Feedback - 0.7) / 0.28, Damping);
    }

    // These were chosen by ear. The door takes away the consonants, but leaves the words clear
    // enough to follow.
    static readonly Dictionary<string, Recipe> Recipes = new() {
        ["phone"]        = new([500, 500], [2800, 2800], Ring: 8, Drive: 6),
        ["radio"]        = new([700, 700], [2500, 2500], Drive: 22),
        ["through-door"] = new([], [700, 1800]),
        ["room"]         = new([], [], Echoes: new(0.4, 0.7, Level: 0.006, Seconds: 0.5)),
        ["hall"]         = new([], [], Echoes: new(0.917, 0.4, Level: 0.0029, Seconds: 3)),
        ["cathedral"]    = new([], [], Echoes: new(0.95, 0.4, Level: 0.0044, Seconds: 5)),
        ["thoughts"]     = new([], [7000], Echoes: new(0.84, 1, Level: 0.0093, Seconds: 1.5),
                               IsWarm: true, Spread: 30),
        ["distant"]      = new([200, 400], [2800], IsFar: true, Quieter: 9),
    };

    public static readonly string[] Names = [None, .. Recipes.Keys];

    // Where the small speaker of a telephone rings, and how narrowly.
    const double RingFrequency = 1800, RingSharpness = 1.5;

    // The most that quiet moments are made louder, in decibels, to make up for what an effect takes
    // away. Voices need less. Otherwise a deep rumble would turn into loud noise.
    const double MostGain = 24;

    // How a warm voice is made: by how many decibels the sounds below LowShelf Hz and above
    // HighShelf Hz change, and how gradually.
    const double LowShelf = 200, LowChange = 4, HighShelf = 4500, HighChange = -9,
                 ShelfSharpness = 0.5;

    // What is above this many Hz gets gradually less from far away.
    const double DullFrequency = 1800;

    // The gusts of the wind are two slow waves, each with how many there are in a second, how many
    // decibels they go up and down, and where in the first one a voice starts, in radians.
    static readonly (double Rate, double Decibels, double Start)[] Gusts =
        [(0.63, 2.5, 0.45), (1.37, 2, 3.07)];

    // Half as many samples as it takes to put audio out of phase, down to about 100 Hz.
    const int PhaseReach = 511;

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
    // "rate" is in samples of each channel a second. If they repeat, the end leads into the start,
    // and they get their echoes too. Otherwise FindEchoes has those.
    //
    public static void Apply(string effect, Span<short> samples, int channels, int rate,
                             bool isLoop = false) {
        if(effect is null || samples.IsEmpty) return;
        Recipe recipe = Recipes[effect];
        if(recipe.LowCuts.Length + recipe.HighCuts.Length > 0) {
            Filter(recipe, samples, channels, rate, isLoop);
        }
        if(recipe.Spread != 0 && (channels == 2 || !isLoop)) {
            // The rest of its power is in what makes the sides differ.
            double kept = Math.Cos(recipe.Spread * Math.PI / 180);
            foreach(ref short sample in samples) sample = ToSample(sample * kept);
        }
        if(recipe.Echoes is not null && isLoop) AddEchoes(recipe, samples, channels, rate);
    }


    // FILTER
    // Does the part of Apply that isn't about echoes.
    //
    static void Filter(Recipe recipe, Span<short> samples, int channels, int rate, bool isLoop) {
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
        if(recipe.IsFar) AddGusts(changed, channels, rate, isLoop);
        double gain = recipe.Drive is null && !recipe.IsWarm && !recipe.IsFar
            ? 1 : FindGain(samples, changed, channels, drive, ToGain(-recipe.Quieter));
        for(int i = 0; i < samples.Length; i++) {
            samples[i] = ToSample(changed[i] * gain);
        }
    }


    // ADD GUSTS
    // Has the samples swell and fade. If they repeat, a whole number of gusts fits in them, so that
    // the end leads into the start.
    //
    static void AddGusts(float[] samples, int channels, int rate, bool isLoop) {
        double seconds = (double)samples.Length / channels / rate;
        var speeds = Gusts.Select(gust => 2 * Math.PI / rate * (
            isLoop ? Math.Round(gust.Rate * seconds) / seconds : gust.Rate)).ToArray();
        for(int i = 0; i < samples.Length / channels; i++) {
            double decibels = 0;
            for(int j = 0; j < speeds.Length; j++) {
                decibels += Gusts[j].Decibels * Math.Sin(speeds[j] * i + Gusts[j].Start);
            }
            float gain = (float)ToGain(decibels);
            for(int channel = 0; channel < channels; channel++) {
                samples[i * channels + channel] *= gain;
            }
        }
    }


    // ADD ECHOES
    // Adds the echoes to samples that repeat, so that those of the end are heard at the start.
    //
    static void AddEchoes(Recipe recipe, Span<short> samples, int channels, int rate) {
        Echoes echoes = recipe.Echoes;
        // With one channel, there are no sides that could differ.
        float[] spread = channels == 2 ? FindSpread(recipe, samples, channels, isLoop: true) : null;
        int count = samples.Length / channels, leadIn = (int)(echoes.Seconds * rate);
        var changed = new short[samples.Length];
        for(int channel = 0; channel < channels; channel++) {
            SynthReverb reverb = echoes.Make(isRight: channel == 1);
            for(int i = -leadIn; i < count; i++) {
                int from = i >= 0 ? i : (i % count + count) % count;
                double echo = reverb.Add(MixChannels(samples, from, channels)) * echoes.Level;
                if(i < 0) continue;
                if(spread is not null) echo += channel == 0 ? spread[i] : -spread[i];
                changed[i * channels + channel] = ToSample(samples[i * channels + channel] + echo);
            }
        }
        changed.CopyTo(samples);
    }


    // FIND ECHOES
    // Returns only the echoes of the samples, which have been through Apply and don't repeat, along
    // with what makes the two sides differ if the effect has that. Returns null if it has no
    // echoes or is null. They are for two channels, start along with the samples and go on until
    // they can't be heard. The rate has to be that of the mix, as a room is made for it.
    //
    public static short[] FindEchoes(string effect, ReadOnlySpan<short> samples, int channels) {
        if(effect is null || samples.IsEmpty) return null;
        Recipe recipe = Recipes[effect];
        if(recipe.Echoes is not Echoes echoes) return null;
        float[] spread = FindSpread(recipe, samples, channels, isLoop: false);
        SynthReverb left = echoes.Make(isRight: false), right = echoes.Make(isRight: true);
        int count = samples.Length / channels;
        var result = new short[(count + (int)(echoes.Seconds * MixLayout.Rate)) * 2];
        for(int i = 0; i < result.Length / 2; i++) {
            double sample = i < count ? MixChannels(samples, i, channels) : 0;
            double side = spread is not null && i < count ? spread[i] : 0;
            result[2 * i] = ToSample(left.Add(sample) * echoes.Level + side);
            result[2 * i + 1] = ToSample(right.Add(sample) * echoes.Level - side);
        }
        // Those of a quiet voice are gone sooner, and a long script has thousands of dialogs.
        int end = result.Length;
        while(end > samples.Length / channels * 2 && result[end - 1] == 0) end--;
        return result[..(end + end % 2)];
    }

    // FIND SPREAD
    // Returns what to add to the left of the samples, and take from the right, for the sides to be
    // out of phase, or null if the effect has no such thing. In mono, it cancels out. This is the
    // samples a quarter of a cycle later, at every frequency, which is their Hilbert transform.
    //
    static float[] FindSpread(Recipe recipe, ReadOnlySpan<short> samples, int channels,
                              bool isLoop) {
        if(recipe.Spread == 0) return null;
        // Every other weight is 0, and those before a sample are the opposite of those after it.
        var weights = new float[(PhaseReach + 1) / 2];
        double level = Math.Tan(recipe.Spread * Math.PI / 180);
        for(int i = 0; i < weights.Length; i++) {
            int distance = 2 * i + 1;
            double fade = 0.5 + 0.5 * Math.Cos(Math.PI * distance / (PhaseReach + 1));
            weights[i] = (float)(level * fade * 2 / (Math.PI * distance));
        }

        int count = samples.Length / channels;
        var padded = new float[count + 2 * PhaseReach];
        for(int i = 0; i < padded.Length; i++) {
            int from = i - PhaseReach;
            if(isLoop) from = (from % count + count) % count;
            if(from >= 0 && from < count) padded[i] = (float)MixChannels(samples, from, channels);
        }
        var result = new float[count];
        for(int i = 0; i < count; i++) {
            int middle = i + PhaseReach;
            float sum = 0;
            for(int j = 0; j < weights.Length; j++) {
                sum += weights[j] * (padded[middle - 2 * j - 1] - padded[middle + 2 * j + 1]);
            }
            result[i] = sum;
        }
        return result;
    }

    public static bool HasEchoes(string effect) {
        return effect is not null && Recipes[effect].Echoes is not null;
    }

    // Returns the average of the channels at that place, as a room has one of each echo.
    static double MixChannels(ReadOnlySpan<short> samples, int place, int channels) {
        double sum = 0;
        for(int i = 0; i < channels; i++) sum += samples[place * channels + i];
        return sum / channels;
    }

    static short ToSample(double value) {
        return (short)Math.Clamp(Math.Round(value), short.MinValue, short.MaxValue);
    }


    // FIND GAIN
    // Returns what to multiply "changed" by for it to be "level" times as loud to listen to as
    // "samples", but without going over the loudest that a sample can be.
    //
    static double FindGain(ReadOnlySpan<short> samples, float[] changed, int channels,
                           double drive, double level) {
        var before = new LoudnessMeter(channels);
        var after = new LoudnessMeter(channels);
        before.Add(samples);
        after.Add(changed);
        double most = ToGain(MostGain) / (drive == 0 ? 1 : drive);
        foreach(float sample in changed) {
            if(sample != 0) most = Math.Min(most, short.MaxValue / Math.Abs((double)sample));
        }
        double power = after.Measure().Power;
        if(power == 0) return most;
        return Math.Min(most, level * Math.Sqrt(before.Measure().Power / power) * 32768);
    }

    static double ToGain(double decibels) => Math.Pow(10, decibels / 20);


    // CHAIN
    // Everything that one channel goes through, one sample at a time.
    //
    class Chain {
        readonly List<SynthFilter> lowCuts, highCuts, lastLowCuts = new(), lastHighCuts = new();
        readonly SynthFilter ring, lowShelf, highShelf;
        readonly double ringGain, drive;

        // How much of the way to each sample a far voice gets, and where it has got to.
        readonly double dulling;
        double dulled;

        // The square root of the gain of each shelf.
        readonly double low = ToGain(LowChange / 2), high = ToGain(HighChange / 2);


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
            if(recipe.IsFar) dulling = 1 - Math.Exp(-2 * Math.PI * DullFrequency / rate);
            if(recipe.IsWarm) {
                // A shelf is halfway there at its frequency, for which the filter has to be moved.
                double Move(double frequency, double by) =>
                    Math.Atan(Math.Tan(Math.PI * frequency / rate) * by) * rate / Math.PI;
                lowShelf = Make(Move(LowShelf, 1 / Math.Sqrt(low)), ShelfSharpness);
                highShelf = Make(Move(HighShelf, Math.Sqrt(high)), ShelfSharpness);
            }
            if(drive == 0) return;
            // Distorting it adds sounds outside what is kept, so they are taken away again.
            lastLowCuts.Add(Make(recipe.LowCuts[0], Smooth));
            lastHighCuts.Add(Make(recipe.HighCuts[0], Smooth));
        }

        public double Add(double sample) {
            sample = Cut(sample, lowCuts, highCuts);
            if(dulling > 0) sample = dulled += (sample - dulled) * dulling;
            if(lowShelf is not null) {
                lowShelf.Add(sample);
                sample += (low - 1) * lowShelf.Band + (low * low - 1) * lowShelf.Low;
                highShelf.Add(sample);
                sample = high * high * sample + (1 - high) * high * highShelf.Band +
                         (1 - high * high) * highShelf.Low;
            }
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
