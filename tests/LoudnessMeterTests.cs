// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for measuring how loud audio is, with tones that the standard says the answer for.

using System;
using System.Linq;
using Xunit;


public class LoudnessMeterTests {
    // Returns "seconds" of a tone of "pitch" Hz, the same in each of "channels" channels.
    static short[] Tone(double seconds, double level, int channels = 2, int pitch = 997) {
        return Enumerable.Range(0, (int)(seconds * MixLayout.Rate)).SelectMany(i =>
            Enumerable.Repeat((short)(level * short.MaxValue * Math.Sin(
                2 * Math.PI * pitch * i / MixLayout.Rate)), channels)).ToArray();
    }

    static ClipLoudness Measure(int channels, params short[][] parts) {
        var meter = new LoudnessMeter(channels);
        foreach(short[] part in parts) meter.Add(part);
        return meter.Measure();
    }

    static double Lufs(ClipLoudness loudness) => 10 * Math.Log10(loudness.Power);

    // The standard gives a tone this loud in one of two channels -3.01, so both make 0. One
    // channel by itself is heard on both sides.
    [Theory]
    [InlineData(1, 1, 0)]
    [InlineData(2, 1, 0)]
    [InlineData(2, 0.1, -20)]
    public void MeasuresATone(int channels, double level, double expected) {
        ClipLoudness loudness = Measure(channels, Tone(3, level, channels));
        Assert.Equal(expected, Lufs(loudness), 0.1);
        Assert.Equal(3, loudness.Seconds, 0.001);
    }

    [Fact]
    public void LowSoundsAreHeardLess() {
        Assert.InRange(Lufs(Measure(2, Tone(3, 1, pitch: 40))), -12, -4);
    }

    [Fact]
    public void LeavesOutSilenceAndWhatIsMuchQuieter() {
        ClipLoudness loudness = Measure(2, Tone(4, 0.5), Tone(4, 0.01), Tone(4, 0));
        Assert.Equal(Lufs(Measure(2, Tone(4, 0.5))), Lufs(loudness), 0.3);
        Assert.InRange(loudness.Seconds, 3.5, 4.5);
    }

    [Fact]
    public void MeasuresWhatIsShorterThanABlock() {
        ClipLoudness loudness = Measure(2, Tone(0.15, 0.1));
        Assert.Equal(-20, Lufs(loudness), 0.5);
        Assert.Equal(0.15, loudness.Seconds, 0.001);
    }

    [Fact]
    public void SilenceHasNoLoudness() {
        Assert.Equal(new ClipLoudness(0, 0), Measure(1, Tone(1, 0, 1)));
        Assert.Equal(new ClipLoudness(0, 0), Measure(1));
    }
}
