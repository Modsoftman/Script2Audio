// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Measures how loud speech or a sound is to listen to, as broadcasters do, with the standard ITU-R
// BS.1770. It turns down what the ear hardly hears, and leaves out the silences and what is much
// quieter than the rest, so that a pause doesn't make a voice count as quieter.

using System;
using System.Collections.Generic;
using System.Linq;


// CLIP LOUDNESS
// How loud some audio is. Power is its average power, as it is heard, of which the standard's LUFS
// are the decibels. It is 0 if there is only silence. Seconds is how much of the audio that is the
// average of.
//
public record ClipLoudness(double Power, double Seconds);


// LOUDNESS METER
// Measures one piece of audio, which can be given to it in parts.
//
public class LoudnessMeter {
    // The standard measures 400 milliseconds at a time, starting every 100.
    const int StepsPerSecond = 10, StepsPerBlock = 4;
    const int Step = MixLayout.Rate / StepsPerSecond;

    // What the standard takes away, for a tone of 1000 Hz to measure as loud as it is.
    static readonly double Offset = Math.Pow(10, -0.0691);

    // Anything below -70 LUFS is silence, and then anything 10 decibels below the average of the
    // rest is left out.
    const double Silence = 1e-7, LeastOfAverage = 0.1;

    // The two filters of the standard, one after the other, for 48000 samples a second. The first
    // is for what the head does to high sounds, and the second turns down low ones.
    const double HighB0 = 1.53512485958697, HighB1 = -2.69169618940638, HighB2 = 1.19839281085285,
                 HighA1 = -1.69065929318241, HighA2 = 0.73248077421585,
                 LowB1 = -2, LowA1 = -1.99004745483398, LowA2 = 0.99007225036621;

    readonly int channels;

    // What the filters remember of each channel, which is two values for each of them.
    readonly (double, double, double, double)[] memory;

    // The power of each step that is complete, and the sum of the one that isn't.
    readonly List<double> steps = new();
    double sum;
    int count;


    // CONSTRUCTOR
    // Is for audio with "channels" channels, at the rate of the mix.
    //
    public LoudnessMeter(int channels) {
        this.channels = channels;
        memory = new (double, double, double, double)[channels];
    }


    // ADD
    // Goes on with "samples", which must have as many for each channel.
    //
    public void Add(ReadOnlySpan<short> samples) {
        while(samples.Length > 0) {
            int taken = Math.Min(Step - count, samples.Length / channels);
            for(int c = 0; c < channels; c++) AddChannel(samples[..(taken * channels)], c);
            samples = samples[(taken * channels)..];
            count += taken;
            if(count < Step) continue;
            steps.Add(sum / Step);
            (sum, count) = (0, 0);
        }
    }


    // ADD CHANNEL
    // Adds the power of channel number "channel" of "samples" to the sum. A long sound has hundreds
    // of millions of them, so this keeps everything that it needs in local variables.
    //
    void AddChannel(ReadOnlySpan<short> samples, int channel) {
        (double high1, double high2, double low1, double low2) = memory[channel];
        double total = 0;
        for(int i = channel; i < samples.Length; i += channels) {
            double value = samples[i] * (1 / 32768.0);
            double high = HighB0 * value + high1;
            high1 = HighB1 * value - HighA1 * high + high2;
            high2 = HighB2 * value - HighA2 * high;
            double low = high + low1;
            low1 = LowB1 * high - LowA1 * low + low2;
            low2 = high - LowA2 * low;
            total += low * low;
        }
        memory[channel] = (high1, high2, low1, low2);
        sum += total;
    }


    // MEASURE
    // Returns how loud everything that was added is.
    //
    public ClipLoudness Measure() {
        // One channel is heard on both sides, so it counts twice.
        double scale = Offset * (channels == 1 ? 2 : 1);
        var blocks = new List<double>();
        for(int i = StepsPerBlock; i <= steps.Count; i++) {
            blocks.Add(steps.GetRange(i - StepsPerBlock, StepsPerBlock).Average() * scale);
        }
        double seconds = (double)(steps.Count * Step + count) / MixLayout.Rate;
        if(blocks.Count == 0 && seconds > 0) {
            // It is too short for the standard, so all of it is one block.
            blocks.Add((steps.Sum() * Step + sum) / (seconds * MixLayout.Rate) * scale);
        }

        List<double> heard = blocks.Where(power => power > Silence).ToList();
        if(heard.Count == 0) return new ClipLoudness(0, 0);
        double least = heard.Average() * LeastOfAverage;
        heard.RemoveAll(power => power <= least);
        return new ClipLoudness(heard.Average(), seconds * heard.Count / blocks.Count);
    }
}
