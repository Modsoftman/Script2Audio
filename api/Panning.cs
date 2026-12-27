// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Puts audio to the left or the right. A pan is from -100, the left, to 100, the right, and 0 is
// the middle, where nothing changes.

using System;


// PANNING
// What to multiply each side of some audio by to put it at a pan. LeftToRight is how much of its
// left is heard on the right, and so on. Audio with one channel is all in the left, and is as
// strong on both sides together wherever it is. Of audio with two, the side that it moves away from
// is faded into the other, so that nothing is lost that is only there.
//
readonly record struct Panning(float LeftToLeft, float LeftToRight, float RightToLeft,
                               float RightToRight) {
    // At least the most that a sample can be multiplied by.
    public float Most => Math.Max(LeftToLeft + RightToLeft, LeftToRight + RightToRight);


    // FIND
    // Returns it for audio with "channels" channels, which is 1 or 2.
    //
    public static Panning Find(double pan, int channels) {
        double part = pan / 100;
        if(channels == 1) {
            // In the middle, one channel is heard on both sides as it is.
            if(pan == 0) return new Panning(1, 1, 0, 0);
            double angle = (part + 1) * Math.PI / 4;
            return new Panning((float)(Math.Sqrt(2) * Math.Cos(angle)),
                               (float)(Math.Sqrt(2) * Math.Sin(angle)), 0, 0);
        }
        double turn = Math.Abs(part) * Math.PI / 2;
        (float kept, float moved) = ((float)Math.Cos(turn), (float)Math.Sin(turn));
        return pan > 0 ? new Panning(kept, moved, 0, 1) : new Panning(1, 0, moved, kept);
    }


    // ADD
    // Adds the samples, multiplied by "gain", to "mix", which has two channels and is as long.
    //
    public void Add(Span<float> mix, ReadOnlySpan<short> samples, int channels, float gain) {
        for(int i = 0, to = 0; to < mix.Length; i += channels, to += 2) {
            float left = samples[i] * gain, right = channels == 1 ? 0 : samples[i + 1] * gain;
            mix[to] += left * LeftToLeft + right * RightToLeft;
            mix[to + 1] += left * LeftToRight + right * RightToRight;
        }
    }


    // APPLY
    // Returns the samples with two channels, at 1 / Most of how loud they should be, so that none
    // can be too loud.
    //
    public short[] Apply(ReadOnlySpan<short> samples, int channels) {
        var mix = new float[samples.Length / channels * 2];
        Add(mix, samples, channels, 1 / Most);
        return Array.ConvertAll(mix, sample => (short)MathF.Round(sample));
    }
}
