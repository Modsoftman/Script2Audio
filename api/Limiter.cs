// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Turns audio down for a moment where it would be too loud, as clipping it would distort it. The
// mix of a script goes through this, and so does a sound that is played by itself, so that it is
// heard as the script will have it. In a mix, the sounds give way to the speech first.

using System;


// GAIN CHANGE
// What to multiply a step of audio by at its start and at its end, changing steadily between them.
//
public readonly record struct GainChange(float From, float To) {
    public static readonly GainChange None = new GainChange(1, 1);

    public float Least => Math.Min(From, To);


    // APPLY
    // Does that to a step. The last step of some audio can be shorter than the others.
    //
    public void Apply(Span<float> step, int channels) {
        if(this == None) return;
        for(int i = 0; i < step.Length; i++) {
            step[i] *= From + (To - From) * (i / channels) / MixLayout.Step;
        }
    }
}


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

    // However loud the speech is, the sounds keep this much of the volume that they would have
    // without it. Otherwise one could almost vanish at each loud syllable, which is easily heard.
    const float LeastOfSounds = 0.5f;

    readonly float ceiling, recovery;

    // What the last step ended up multiplied by, and what the one after it must be, at most.
    float gain = 1, limit = 1;


    // CONSTRUCTOR
    // Lets nothing go further than "ceiling" from silence. Only an export with a loudness to reach
    // has another one than the usual. "recovery" is how much of the volume comes back in each step.
    //
    public Limiter(float ceiling = Ceiling, float recovery = Recovery) {
        this.ceiling = ceiling;
        this.recovery = recovery;
    }


    // FOLLOW
    // Goes on by a step, when "loudest" is how far from silence the step after it goes. Returns
    // what to multiply the step by at its start and at its end, changing steadily between them.
    //
    public (float From, float To) Follow(float loudest) {
        return FollowGain(ceiling / Math.Max(ceiling, loudest));
    }


    // FOLLOW GAIN
    // Does the same when "following" is the most that the step after it can be multiplied by.
    //
    public (float From, float To) FollowGain(float following) {
        float from = gain;
        gain = Math.Min(Math.Min(limit, following), gain + recovery);
        limit = following;
        return (from, gain);
    }


    // LIMIT
    // Turns down the step as far as it needs. "following" is the step after it, which is empty
    // after the last. The first call should be for an empty step, so that the audio can start
    // quieter. Returns what it did to the step.
    //
    public GainChange Limit(Span<float> step, ReadOnlySpan<float> following, int channels) {
        float loudest = 0;
        foreach(float sample in following) loudest = Math.Max(loudest, Math.Abs(sample));
        (float from, float to) = Follow(loudest);
        var change = new GainChange(from, to);
        change.Apply(step, channels);
        return change;
    }


    // FIND SOUND GAIN
    // Returns the most, up to 1, that the sounds can be multiplied by so that they aren't too loud
    // when they are added to the speech, which is as long. It is never less than the sounds keep,
    // even if that is still too loud, so the two together have to be limited as well.
    //
    public static float FindSoundGain(ReadOnlySpan<float> speech, ReadOnlySpan<float> sounds) {
        float most = 1, loudest = 0;
        for(int i = 0; i < sounds.Length; i++) {
            float sound = sounds[i], sum = speech[i] + sound;
            loudest = Math.Max(loudest, Math.Abs(sound));
            if(Math.Abs(sum) <= Ceiling) continue;
            // If the speech is too loud by itself, this can be below 0, which is none at all.
            float room = sum > 0 ? Ceiling - speech[i] : -Ceiling - speech[i];
            if(sound != 0) most = Math.Min(most, room / sound);
        }
        return Math.Max(most, FindLeastSoundGain(loudest));
    }


    // FIND LEAST SOUND GAIN
    // Returns the least that sounds which go "loudest" from silence are ever multiplied by to make
    // room for speech.
    //
    public static float FindLeastSoundGain(float loudest) {
        return LeastOfSounds * Ceiling / Math.Max(Ceiling, loudest);
    }


    // LIMIT ALL
    // Multiplies the whole of some audio by "level", and turns it down wherever that is too loud.
    // "rate" is in samples of each channel a second.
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
    // Returns how far from silence the first "size" samples go, or all of them if there are fewer,
    // when they are multiplied by "level".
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
    // "start" is how many seconds into its file the sound plays from. "gains" is what it is
    // multiplied by at the start of each step of the limiter, and at the end of the last.
    //
    public LimiterCurve(double start, float[] gains) {
        this.start = start;
        this.gains = gains;
        foreach(float gain in gains) Lowest = Math.Min(Lowest, gain);
    }


    // FIND GAIN
    // "seconds" is a place in the sound's file. Returns 1 for the parts that aren't played.
    //
    public float FindGain(double seconds) {
        double place = (seconds - start) * Limiter.StepsPerSecond;
        if(place < 0 || place >= gains.Length - 1) return 1;
        int step = (int)place;
        return gains[step] + (gains[step + 1] - gains[step]) * (float)(place - step);
    }
}
