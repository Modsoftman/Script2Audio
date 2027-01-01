// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Plays the recipe as it is in Synthesize or Score, with the settings of the sound in the script.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

public class RecipeAudio(SoundEntry sound, ScriptDocument document, SoundCache sounds) {
    ScoreAudio score;

    // Returns a sound like the one in the script, but with this recipe and no trims.
    SoundEntry MakeSound(string recipe) => new() {
        Name   = sound.Name,
        Path   = recipe,
        Volume = sound.Volume,
        Tempo  = sound.Tempo,
        Pitch  = sound.Pitch,
        Pan    = sound.Pan,
        Effect = sound.Effect,
    };

    // Returns how many times faster the recipe is played, because of the sound and the script.
    public double FindTempo(string recipe) {
        return SoundSampler.TryRead(MakeSound(recipe), null, out _, document)?.Tempo ?? 1;
    }

    // Makes the audio in the background. Returns it or what is wrong, or neither if cancelled.
    // Only the whole recipe may go through the cache, as the script plays what it finds there.
    public async Task<(byte[] Audio, string Problem)> LoadAsync(
            string recipe, bool isLooping, CancellationToken cancel = default,
            IReadOnlySet<int> notes = null) {
        SoundSample sample = SoundSampler.TryRead(MakeSound(recipe), null, out string mistake,
                                                  document);
        if(sample is null) return (null, mistake);
        sample = sample with { Loop = isLooping };
        if(notes is not null && score?.Path != sample.Path) score = new ScoreAudio(sample.Path);
        ScoreAudio selection = score;
        return await Task.Run<(byte[], string)>(() => {
            try {
                cancel.ThrowIfCancellationRequested();
                DecodedSound decoded = notes is null
                    ? sounds.Get(sample.Path, isLooping, cancel)
                    : selection.Make(notes, isLooping, cancel);
                cancel.ThrowIfCancellationRequested();
                return (SoundSampler.LoadToPlay(decoded, sample), null);
            } catch(OperationCanceledException) {
                return (null, null);
            } catch(Exception ex) when(IsSoundError(ex)) {
                return (null, ex.Message);
            }
        });
    }

    public static bool IsSoundError(Exception ex) {
        return ex is IOException or InvalidDataException or UnauthorizedAccessException;
    }
}
