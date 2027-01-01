// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Hiding a staff mustn't change the others or what the script plays afterwards.

using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using NAudio.Wave;
using Xunit;

public class ScoreAudioTests {
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SeparatePartsAddUpToTheWhole(bool loop) {
        // Split a chord and a pair of phrases. The quiet notes need the gains of both the harp
        // and the mix, and each instrument must still use its original random numbers.
        const string recipe = "[harp, seed=75 t=145 C3 { v=40 p=-10 (C3 E5) D4~ E4 | " +
                              "v=86 p=20 C3 D3 | i=flute v=63 C5 D5 | i=flute D6 C6 }]";
        var cache = new SoundCache();
        var source = new RecipeAudio(new SoundEntry(), new ScriptDocument(), cache);
        var score = new Score(SynthRecipe.Parse(recipe).Tune);
        short[] upper = await Play(0);
        short[] lower = await Play(1);
        if(!loop) {
            // Only the lower staff has the pickup. The other staves wait in silence.
            Assert.True(upper.Take(10000).All(sample => sample == 0));
            Assert.Contains(lower.Take(10000), sample => sample != 0);
        }
        var sound = new SoundSample(recipe, 100, loop, null);
        byte[] expected = new SoundCache().GetToPlay(sound);
        Assert.True(cache.GetToPlay(sound).AsSpan().SequenceEqual(expected));
        short[] whole = Samples(expected);
        Assert.Equal(whole.Length, upper.Length);
        Assert.Equal(whole.Length, lower.Length);
        int difference = 0;
        for(int i = 0; i < whole.Length; i++) {
            difference = Math.Max(difference, Math.Abs(whole[i] - upper[i] - lower[i]));
        }
        // Each side is rounded to a 16-bit sample, also where the ends of a loop join.
        Assert.InRange(difference, 0, 3);

        async Task<short[]> Play(int part) {
            var hidden = score.Staves.GroupBy(staff => staff.Instrument)
                              .Select(group => group.ElementAt(1 - part).Id).ToHashSet();
            (byte[] wav, string problem) = await source.LoadAsync(
                recipe, loop, notes: score.VisibleNotes(hidden));
            Assert.Null(problem);
            return Samples(wav);
        }
    }

    static short[] Samples(byte[] wav) {
        using var reader = new WaveFileReader(new MemoryStream(wav));
        var bytes = new byte[reader.Length];
        reader.ReadExactly(bytes);
        return MemoryMarshal.Cast<byte, short>(bytes).ToArray();
    }
}
