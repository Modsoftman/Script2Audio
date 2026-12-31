// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for laying out a sound to be played: that it lasts as long as it should, and that nothing
// in it starts, stops or jumps suddenly enough to click.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using NAudio.Wave;
using Xunit;

public class SoundQueueTests {
    const int Rate = 1000, Level = 10000;

    // Returns a WAV of "length" stereo samples that are as far from silence at the ends as in the
    // middle, so that they would click.
    static byte[] Wav(int length) {
        using var output = new MemoryStream();
        using(var writer = new WaveFileWriter(output, new WaveFormat(Rate, 16, 2))) {
            for(int i = 0; i < length * 2; i++) writer.WriteSample((Level + 0.5f) / 32768);
        }
        return output.ToArray();
    }

    // Returns the samples of the left channel as they are played, without the silence at the end.
    static short[] Play(SoundQueue queue) {
        short[] all = queue.Pieces
            .SelectMany(piece => Enumerable.Repeat(piece.Samples, piece.Times.Value))
            .SelectMany(samples => MemoryMarshal.Cast<byte, short>(samples.Span).ToArray())
            .ToArray();
        short[] left = all.Where((_, i) => i % 2 == 0).ToArray();
        Assert.Equal(left, all.Where((_, i) => i % 2 == 1));
        Assert.All(left[^100..], sample => Assert.Equal(0, sample));
        return left[..^100];
    }

    // The fades are 3 and 10 samples long here.
    static void AssertOnlyTheEndsFade(short[] samples) {
        Assert.Equal((0, 0), (samples[0], samples[^1]));
        Assert.All(samples.Zip(samples.Skip(1)).Take(3),
                   pair => Assert.True(pair.First < pair.Second));
        Assert.All(samples.Zip(samples.Skip(1)).TakeLast(9),
                   pair => Assert.InRange(pair.First - pair.Second, 1, Level / 10 + 1));
        Assert.All(samples[3..^10], sample => Assert.InRange(sample, Level - 1, Level + 1));
    }

    [Fact]
    public void FadesTheEndsOfASound() {
        short[] samples = Play(new SoundQueue(Wav(200), loop: false, seconds: null));
        Assert.Equal(200, samples.Length);
        AssertOnlyTheEndsFade(samples);
    }

    // An MP3 often has silence after the sound, and a fade there would come after the click.
    [Fact]
    public void FadesWhereTheSoundStopsIfSilenceFollows() {
        byte[] wav = Wav(200);
        wav.AsSpan(^(50 * 4)).Clear();
        wav[^4] = 5; // not quite silent
        short[] samples = Play(new SoundQueue(wav, loop: false, seconds: null));
        Assert.Equal(200, samples.Length);
        AssertOnlyTheEndsFade(samples[..150]);
        Assert.All(samples[150..], sample => Assert.Equal(0, sample));
    }

    // These end in the first, second, third and later repeats, and just after one has started.
    [Theory]
    [InlineData(0.05)]
    [InlineData(0.15)]
    [InlineData(0.2)]
    [InlineData(0.299)]
    [InlineData(0.301)]
    [InlineData(1)]
    [InlineData(1.234)]
    public void ALoopLastsAsLongAsItSays(double seconds) {
        short[] samples = Play(new SoundQueue(Wav(100), loop: true, seconds));
        Assert.Equal(seconds * Rate, samples.Length, 0.001);
        AssertOnlyTheEndsFade(samples);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(1e300)]
    public void ALoopCanBeEndless(double? seconds) {
        var queue = new SoundQueue(Wav(100), loop: true, seconds);
        Assert.Equal([1, 1, null], queue.Pieces.Select(piece => piece.Times));
        Assert.Equal(0, queue.Pieces[0].Samples.Span[1]);
        Assert.NotEqual(0, queue.Pieces[^1].Samples.Span[1]);
    }

    [Fact]
    public void AVeryShortSoundStillPlays() {
        Assert.Single(Play(new SoundQueue(Wav(1), loop: false, seconds: null)));
        Assert.Empty(new SoundQueue(Wav(0), loop: true, seconds: 1).Pieces);
    }

    // Going to a place in a sound, in any of its repeats, has to give what would have been heard
    // there, or skipping would jump to other audio, or play a loop for too long.
    [Theory]
    [InlineData(false, null)]
    [InlineData(true, 0.15)]
    [InlineData(true, 1.234)]
    [InlineData(true, null)]
    public void GoesOnFromAnyPlaceAsIfPlayedToThere(bool loop, double? seconds) {
        byte[] wav = Tones.Wav(37, 0.1, channels: 2);
        var queue = new SoundQueue(wav, loop, seconds);
        const int few = 7; // repeats of an endless loop
        byte[] all = Join(queue.Pieces);
        for(int place = 0; place <= all.Length / 4; place += 97) {
            byte[] rest = Join(queue.PiecesFrom(place));
            int length = Math.Min(rest.Length, all.Length - place * 4);
            Assert.True(all.AsSpan(place * 4, length).SequenceEqual(rest.AsSpan(0, length)));
            if(queue.Length is not null) Assert.Equal(all.Length - place * 4, rest.Length);
        }
        Assert.Equal(queue.Length is null, queue.PiecesFrom(all.Length / 4 + 1).Any());

        static byte[] Join(IEnumerable<SoundPiece> pieces) => pieces.SelectMany(
            piece => Enumerable.Repeat(piece.Samples, piece.Times ?? few))
            .SelectMany(samples => samples.ToArray()).ToArray();
    }

    // An endless loop has no end to fall to silence at.
    [Fact]
    public void HasRampsOverAllOfItsRepeats() {
        var queue = new SoundQueue(Wav(100), loop: true, seconds: 10);
        int rate = queue.Format.SampleRate;
        queue.AddRamps(4, 2);
        Assert.Equal(Loudness.ToGain(50), queue.Ramp.At(2 * rate).Value, 1e-6);
        Assert.Equal(1, queue.Ramp.At(6 * rate));
        Assert.Equal(Loudness.ToGain(50), queue.Ramp.At(9 * rate).Value, 1e-6);
        Assert.Equal(3 * rate, queue.Ramp.SteadyUntil(3 * rate));
        Assert.Equal(8 * rate, queue.Ramp.SteadyUntil(4 * rate));

        var endless = new SoundQueue(Wav(100), loop: true, seconds: null);
        endless.AddRamps(0, 2);
        Assert.Null(endless.Ramp);
        endless.AddRamps(2, 2);
        Assert.Equal(1, endless.Ramp.At(100 * rate));
    }
}
