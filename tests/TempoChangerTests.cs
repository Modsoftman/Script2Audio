// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for making speech faster or slower, and higher or lower: that it takes as long as it
// should, and that its pitch and its loudness stay the same, unless it is the pitch that is
// changed, with no clicks where the pieces join.

using System;
using System.Linq;
using Xunit;

public class TempoChangerTests {
    const int Rate = MixLayout.Rate;

    // Returns "seconds" of something like a voice: waves of "pitch" Hz that aren't simple ones, in
    // each of "channels" channels, the second at half the level of the first.
    static short[] Voice(double pitch, double seconds, int channels = 1) {
        return Enumerable.Range(0, (int)(seconds * Rate)).SelectMany(i => {
            double angle = 2 * Math.PI * pitch * i / Rate;
            double sample = 6000 * (Math.Sin(angle) + 0.6 * Math.Sin(2 * angle + 1) +
                                    0.3 * Math.Sin(5 * angle + 2));
            return Enumerable.Range(1, channels).Select(c => (short)(sample / c));
        }).ToArray();
    }

    static double Power(ReadOnlySpan<short> samples) {
        double sum = 0;
        foreach(short sample in samples) sum += (double)sample * sample;
        return sum / samples.Length;
    }

    static int LargestStep(short[] samples) {
        return samples.Zip(samples.Skip(1), (a, b) => Math.Abs(a - b)).Max();
    }

    // Returns the pitch of "samples", which is how far apart the waves have to be to match best.
    static double FindPitch(short[] samples) {
        int start = samples.Length / 4, count = Rate / 10;
        int best = Enumerable.Range(Rate / 400, Rate / 60 - Rate / 400).MaxBy(lag => {
            double product = 0, power = 0;
            for(int i = start; i < start + count; i++) {
                product += (double)samples[i] * samples[i + lag];
                power += (double)samples[i + lag] * samples[i + lag];
            }
            // Several waves match as well as one does, so this prefers the shortest.
            return product / Math.Sqrt(power) * (1 - 0.1 * lag / Rate * 60);
        });
        return (double)Rate / best;
    }

    // From the lowest voices to high ones.
    [Theory]
    [InlineData(75, 0.5)]
    [InlineData(75, 1.3)]
    [InlineData(75, 2)]
    [InlineData(121.3, 0.8)]
    [InlineData(121.3, 1.5)]
    [InlineData(240, 1.1)]
    [InlineData(240, 2)]
    public void ChangesOnlyHowLongItTakes(double pitch, double tempo) {
        short[] voice = Voice(pitch, 2);
        short[] changed = TempoChanger.Change(voice, 1, Rate, tempo);
        Assert.Equal(voice.Length / tempo, changed.Length, 1.0);
        Assert.Equal(pitch, FindPitch(changed), pitch * 0.02);

        // The very end can run out of speech.
        short[] middle = changed[..^(Rate / 20)];
        Assert.Equal(1, Power(middle) / Power(voice), 0.1);
        Assert.InRange(LargestStep(middle), 0, LargestStep(voice) * 1.3);
    }

    [Fact]
    public void LeavesItAloneAtOne() {
        short[] voice = Voice(150, 0.5);
        Assert.Equal(voice, TempoChanger.Change(voice, 1, Rate, 1));
        // Even when it does the work, everything stays in its place.
        short[] changed = TempoChanger.Change(voice, 1, Rate, 1 + 1e-9);
        Assert.Equal(voice[..^(Rate / 20)], changed[..(voice.Length - Rate / 20)]);
    }

    // What is said halfway through has to be halfway through still, for any length of speech.
    [Theory]
    [InlineData(0.6)]
    [InlineData(1.7)]
    public void KeepsEverythingInProportion(double tempo) {
        short[] voice = [.. new short[4 * Rate], .. Voice(150, 1), .. new short[4 * Rate]];
        short[] changed = TempoChanger.Change(voice, 1, Rate, tempo);
        int first = Array.FindIndex(changed, sample => Math.Abs((int)sample) > 1000);
        int last = Array.FindLastIndex(changed, sample => Math.Abs((int)sample) > 1000);
        Assert.Equal(4 / tempo, (double)first / Rate, 0.03);
        Assert.Equal(5 / tempo, (double)last / Rate, 0.03);
    }

    [Theory]
    [InlineData(150, 3, 1)]
    [InlineData(150, -3, 1)]
    [InlineData(100, 12, 1)]
    [InlineData(240, -12, 1)]
    [InlineData(150, 0.5, 1)]
    [InlineData(150, 4, 1.5)]
    [InlineData(150, -4, 0.8)]
    [InlineData(150, 12, 0.5)]
    [InlineData(240, -12, 2)]
    public void ChangesThePitchOfSpeech(double pitch, double semitones, double tempo) {
        short[] voice = Voice(pitch, 2);
        short[] changed = TempoChanger.ChangeSpeech(voice, 1, Rate, tempo, semitones);
        Assert.Equal(voice.Length / tempo, changed.Length, 1.0);
        double wanted = pitch * Math.Pow(2, semitones / 12);
        Assert.Equal(wanted, FindPitch(changed), wanted * 0.015);

        // Higher waves have larger steps. This voice starts suddenly, unlike speech, so its first
        // few samples do too.
        short[] middle = changed[20..^(Rate / 10)];
        Assert.Equal(1, Power(middle) / Power(voice), 0.15);
        Assert.InRange(LargestStep(middle), 0,
                       LargestStep(voice) * Math.Max(1, wanted / pitch) * 1.3);
    }

    [Fact]
    public void OnlyChangesThePitchIfAsked() {
        short[] voice = Voice(150, 0.5);
        Assert.Equal(voice, TempoChanger.ChangeSpeech(voice, 1, Rate, 1, 0));
        Assert.Equal(TempoChanger.Change(voice, 1, Rate, 1.3),
                     TempoChanger.ChangeSpeech(voice, 1, Rate, 1.3, 0));
    }

    // The same place in the speech has to be at the same time, whatever the pitch.
    [Theory]
    [InlineData(-12)]
    [InlineData(5)]
    [InlineData(12)]
    public void ThePitchMovesNothing(double semitones) {
        short[] voice = [.. new short[4 * Rate], .. Voice(150, 1), .. new short[4 * Rate]];
        short[] changed = TempoChanger.ChangeSpeech(voice, 1, Rate, 1, semitones);
        int first = Array.FindIndex(changed, sample => Math.Abs((int)sample) > 1000);
        int last = Array.FindLastIndex(changed, sample => Math.Abs((int)sample) > 1000);
        Assert.Equal(4, (double)first / Rate, 0.03);
        Assert.Equal(5, (double)last / Rate, 0.03);
    }

    // The loudest speech must not wrap around to the other side.
    [Theory]
    [InlineData(-5)]
    [InlineData(5)]
    public void LoudSpeechStaysWhole(double semitones) {
        short[] voice = Enumerable.Range(0, Rate).Select(
            i => (short)(32767 * Math.Sin(2 * Math.PI * 200 * i / Rate))).ToArray();
        short[] changed = TempoChanger.ChangeSpeech(voice, 1, Rate, 1, semitones);
        Assert.InRange(LargestStep(changed[..^(Rate / 10)]), 0, LargestStep(voice) * 1.6);
    }

    [Fact]
    public void ThePitchKeepsTheChannelsTogether() {
        short[] changed = TempoChanger.ChangeSpeech(Voice(150, 1, channels: 2), 2, Rate, 1, -4);
        Assert.Equal(Rate, changed.Length / 2);
        for(int i = 0; i < changed.Length; i += 2) {
            Assert.InRange(changed[i + 1] - changed[i] / 2, -2, 2);
        }
    }

    [Fact]
    public void KeepsTheChannelsTogether() {
        short[] changed = TempoChanger.Change(Voice(150, 1, channels: 2), 2, Rate, 1.4);
        Assert.Equal(Rate / 1.4, changed.Length / 2, 1.0);
        for(int i = 0; i < changed.Length; i += 2) {
            Assert.InRange(changed[i + 1] - changed[i] / 2, -2, 2);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(100)]
    [InlineData(5000)]
    public void TakesAnyLength(int count) {
        foreach(double tempo in new[] { 0.5, 1.2, 2 }) {
            short[] samples = Enumerable.Repeat((short)1000, count).ToArray();
            Assert.Equal(Math.Max(Math.Min(count, 1), (int)Math.Round(count / tempo)),
                         TempoChanger.Change(samples, 1, Rate, tempo).Length);
            foreach(double pitch in new[] { -12, 0.5, 12 }) {
                Assert.Equal(
                    Math.Max(Math.Min(count, 1), (int)Math.Round(count / tempo)),
                    TempoChanger.ChangeSpeech(samples, 1, Rate, tempo, pitch).Length);
            }
        }
    }
}
