// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// What a score plays when some staves are hidden. The script must never find it in SoundCache.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.Wave;


// SCORE AUDIO
// Keeps the same parsed recipe as SoundCache, so a solo can use the levels of the whole.
//
public class ScoreAudio {
    public string Path { get; }
    readonly SynthRecipe recipe;


    // CONSTRUCTOR
    // Throws if "path" isn't a recipe for music.
    //
    public ScoreAudio(string path) {
        Path = path;
        recipe = SynthRecipe.Parse(SynthRecipe.JoinWords(path));
        if(recipe.Tune is null || SynthRecipe.HasTicks(recipe.Name)) {
            throw new InvalidDataException("Only music has a score.");
        }
    }


    // MAKE
    // Returns the notes at "indices" in the tune with all others silent, as long and as loud as
    // in the whole. A loop includes the overlap that SoundSampler.JoinEnds takes off. Throws for
    // an index outside the tune or if "cancel" is cancelled.
    //
    public DecodedSound Make(IReadOnlySet<int> indices, bool loop,
                             CancellationToken cancel = default) {
        const int rate = Synthesizer.Rate, channels = Synthesizer.Channels;
        short[] samples = Synthesizer.RenderSome(recipe, indices, loop,
            (int)(SoundSampler.LoopFadeSeconds * rate), cancel);
        cancel.ThrowIfCancellationRequested();
        return new DecodedSound(MemoryMarshal.AsBytes(samples.AsSpan()).ToArray(),
                                new WaveFormat(rate, 16, channels),
                                (double)samples.Length / channels / rate, default);
    }
}
