// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The audio of an export, as it goes to the encoder: the mix, in mono if the user wants that, and
// brought to a loudness if there is one to reach. Measuring it and encoding it both use this, so
// what is measured is what is in the file.

using System;


// FINISHED MIX
// Goes through a part of a mix once. Places are counted in samples of each channel.
//
public class FinishedMix {
    // The limiter takes 50 steps to bring all of the volume back, so with at least as many before
    // the first one that is wanted, the samples are the same wherever it starts.
    const int StepsBefore = 60;

    readonly MixLayout layout;
    readonly int channels;
    readonly long end;
    readonly MixRenderer renderer;

    // What to multiply the mix by before "limiter", which is null if the mix stays as it is.
    readonly float gain;
    readonly Limiter limiter;

    // The step that is next, which is only limited once the one after it is known.
    float[] following;

    // Where what Read returns next starts.
    public long Position { get; private set; }


    // CONSTRUCTOR
    // Is for "layout" from "start" to "end", with "channels" channels, which can be fewer than it
    // has. It is multiplied by "gain", and then turned down wherever it would go further than
    // "ceiling" from silence. If "ceiling" is null, it stays just as it is.
    //
    public FinishedMix(MixLayout layout,
                       int       channels,
                       double    gain,
                       double?   ceiling,
                       long      start,
                       long      end) {
        this.layout = layout;
        this.channels = channels;
        this.gain = (float)gain;
        this.end = end;
        Position = start;
        if(ceiling is null) {
            renderer = new MixRenderer(layout, start, layout.Channels);
            return;
        }

        // The steps have to be the same ones wherever it starts.
        limiter = new Limiter((float)ceiling.Value);
        long first = start / MixLayout.Step, from = Math.Max(0, first - StepsBefore);
        renderer = new MixRenderer(layout, from * MixLayout.Step, layout.Channels);
        following = ReadStep();
        limiter.Limit([], following, channels);
        for(long i = from; i < first; i++) LimitStep();
    }


    // READ
    // Returns the next samples, up to a hundredth of a second of them, or none at the end. They are
    // only good until the next call.
    //
    public ReadOnlySpan<float> Read() {
        if(Position >= end) return [];
        ReadOnlySpan<float> samples = limiter is null
            ? MakeChannels(renderer.Read())
            : LimitStep().AsSpan((int)(Position % MixLayout.Step) * channels);
        // The last step goes on past the end.
        samples = samples[..(int)Math.Min(samples.Length, (end - Position) * channels)];
        Position += samples.Length / channels;
        return samples;
    }


    // LIMIT STEP
    // Goes on by a step, and returns it as it should be.
    //
    float[] LimitStep() {
        float[] step = following;
        following = ReadStep();
        limiter.Limit(step, following, channels);
        return step;
    }


    // READ STEP
    // Returns the next step of the mix, multiplied by the gain, or none after its end.
    //
    float[] ReadStep() {
        float[] step = MakeChannels(renderer.Read()).ToArray();
        for(int i = 0; i < step.Length; i++) step[i] *= gain;
        return step;
    }


    // MAKE CHANNELS
    // Returns "samples", which are of the mix, with as many channels as are wanted. One channel is
    // the average of the two, which can't be louder than the louder of them.
    //
    ReadOnlySpan<float> MakeChannels(ReadOnlySpan<float> samples) {
        if(channels >= layout.Channels) return samples;
        var mono = new float[samples.Length / 2];
        for(int i = 0; i < mono.Length; i++) mono[i] = (samples[2 * i] + samples[2 * i + 1]) / 2;
        return mono;
    }
}
