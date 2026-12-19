// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Turns audio down for a moment where it would be too loud, as clipping it would distort it. The
// mix of a script goes through this, and so does a sound that is played by itself, so that it is
// heard as the script will have it.

using System;


// LIMITER
// Works through one piece of audio in steps. Each step is changed only once the one after it is
// known, because that can be what it has to get quieter for.
//
public class Limiter {
    // The loudest that anything can be. This leaves a little room, as an MP3 isn't an exact copy.
    public const float Ceiling = 0.95f;

    public const int StepsPerSecond = 100;

    // After something too loud, this is how much of the volume comes back in each step. All of it
    // takes half a second, because a faster change can be heard.
    const float Recovery = 0.02f;

    // What the last step ended up multiplied by, and what the one after it must be, at most.
    float gain = 1, limit = 1;


    // FOLLOW
    // Goes on by a step, when "loudest" is how far from silence the step after it goes. Returns
    // what to multiply the step by at its start and at its end, changing steadily between them.
    //
    public (float From, float To) Follow(float loudest) {
        float from = gain, following = Ceiling / Math.Max(Ceiling, loudest);
        gain = Math.Min(Math.Min(limit, following), gain + Recovery);
        limit = following;
        return (from, gain);
    }


    // LIMIT
    // Turns down "step", which has "channels" channels, as far as it needs. "following" is the
    // step after it, which is empty after the last. The first call should be for an empty step, so
    // that the audio can start quieter.
    //
    public void Limit(Span<float> step, ReadOnlySpan<float> following, int channels) {
        float loudest = 0;
        foreach(float sample in following) loudest = Math.Max(loudest, Math.Abs(sample));
        (float from, float to) = Follow(loudest);
        if(from == 1 && to == 1) return;
        for(int i = 0; i < step.Length; i++) {
            step[i] *= from + (to - from) * (i / channels) / (step.Length / channels);
        }
    }


    // LIMIT ALL
    // Multiplies "samples", the whole of some audio with "channels" channels and "rate" samples a
    // second of each, by "level", and turns them down wherever that is too loud.
    //
    public static void LimitAll(Span<short> samples, double level, int channels, int rate) {
        var limiter = new Limiter();
        int size = Math.Max(1, rate / StepsPerSecond) * channels;
        limiter.Follow(FindLoudest(samples, size, level));
        for(int start = 0; start < samples.Length; start += size) {
            Span<short> rest = samples[start..];
            Span<short> step = rest[..Math.Min(size, rest.Length)];
            (float from, float to) = limiter.Follow(FindLoudest(rest[step.Length..], size, level));
            // Most of a sound is usually played as it is.
            if(level == 1 && from == 1 && to == 1) continue;
            float gain = from * (float)level;
            float change = (to - from) * (float)level / (step.Length / channels);
            for(int i = 0; i < step.Length; i += channels) {
                foreach(ref short sample in step.Slice(i, channels)) {
                    sample = (short)MathF.Round(sample * gain);
                }
                gain += change;
            }
        }
    }


    // FIND LOUDEST
    // Returns how far from silence the first "size" of "samples" go, or all of them if there are
    // fewer, when they are multiplied by "level".
    //
    static float FindLoudest(ReadOnlySpan<short> samples, int size, double level) {
        int loudest = 0;
        foreach(short sample in samples[..Math.Min(size, samples.Length)]) {
            int distance = sample < 0 ? -sample : sample;
            if(distance > loudest) loudest = distance;
        }
        return (float)(loudest * level / short.MaxValue);
    }
}


// LIMITER CURVE
// What a limiter multiplies a sound by at each moment, for drawing it. Waveform.FindLimiting makes
// it.
//
public class LimiterCurve {
    readonly double start;

    // What it is at the start of each step, and at the end of the last.
    readonly float[] gains;

    // The least that it is anywhere, which is 1 if the limiter has nothing to do.
    public float Lowest { get; } = 1;


    // CONSTRUCTOR
    // Is for a sound that plays from "start" seconds into its file. "gains" is what it is
    // multiplied by at the start of each step of the limiter, and at the end of the last.
    //
    public LimiterCurve(double start, float[] gains) {
        this.start = start;
        this.gains = gains;
        foreach(float gain in gains) Lowest = Math.Min(Lowest, gain);
    }


    // FIND GAIN
    // Returns what the sound is multiplied by at "seconds" into its file, which is 1 in the parts
    // that aren't played.
    //
    public float FindGain(double seconds) {
        double place = (seconds - start) * Limiter.StepsPerSecond;
        if(place < 0 || place >= gains.Length - 1) return 1;
        int step = (int)place;
        return gains[step] + (gains[step + 1] - gains[step]) * (float)(place - step);
    }
}
