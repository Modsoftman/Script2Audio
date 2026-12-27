// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Puts the speech and the sounds of a script together as one audio file. MixLayout works out when
// each of them starts and ends, MixRenderer adds them together, and AudioEncoder writes the file.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

public static class Mixer {
    // Decoding the clips takes about this much of the time, going by a script of ten minutes, and
    // encoding the mix the rest.
    const double DecodingPart = 0.35;

    public const string NothingToExport = "There is nothing in the script to hear yet.";


    // MIX
    // Writes the script to "output" as an audio file, and returns the mix and how loud the file is.
    // "speech" is the MP3 for each of its dialogs, in order, and "folder" is what the paths of its
    // sounds are relative to. "onProgress" is called often, with how much is done, from 0 to 1; it
    // may be null. "sounds" is as for LayOut. The file is tagged with the script's title and
    // metadata. Throws if the speech or a sound can't be used, and the message starts with its line
    // number, or if Encode does.
    //
    public static (MixLayout Layout, LoudnessPlan Loudness) Mix(
        Script                script,
        IReadOnlyList<byte[]> speech,
        string                folder,
        ExportOptions         options,
        Stream                output,
        Action<double>        onProgress = null,
        CancellationToken     cancellation = default,
        SoundCache            sounds = null) {
        MixLayout layout = LayOut(script, speech, folder, i => {
            cancellation.ThrowIfCancellationRequested();
            onProgress?.Invoke(DecodingPart * i / script.Blocks.Count);
        }, sounds);
        LoudnessPlan plan = Export(
            layout, options, output,
            part => onProgress?.Invoke(DecodingPart + (1 - DecodingPart) * part), cancellation,
            FileTags.Create(script.Title, script.Metadata, folder));
        return (layout, plan);
    }


    // LAY OUT
    // Decodes everything in the script. "beforeBlock" is called with the index of each block before
    // that is decoded; it may be null. "sounds" has the recipes that are ready, or is null. The
    // other parameters, and when it throws, are as for Mix.
    //
    public static MixLayout LayOut(Script                script,
                                   IReadOnlyList<byte[]> speech,
                                   string                folder,
                                   Action<int>           beforeBlock = null,
                                   SoundCache            sounds = null) {
        // The sounds that are ready to play, so that a file that is used often is only read once.
        var loaded = new Dictionary<SoundSample, ClipAudio>();
        int dialogs = 0;
        ClipAudio Load(Block block) {
            if(block is Dialog dialog) {
                return ClipAudio.LoadSpeech(speech[dialogs++], dialog.Tempo, dialog.Pitch,
                                            dialog.Effect);
            }
            SoundSample sample = ReadSample((Cue)block, folder);
            if(!loaded.TryGetValue(sample, out ClipAudio sound)) {
                loaded[sample] = sound = ClipAudio.LoadSound(sample, sounds);
            }
            return sound;
        }
        return new MixLayout(script, block => {
            try {
                return Load(block);
            } catch(Exception ex) when(ex is IOException or InvalidDataException or
                                       UnauthorizedAccessException) {
                // If the file is no good, it is the sound's line that needs changing.
                throw new ScriptException(block is Cue cue ? cue.Sound.Line : block.Line, ex);
            }
        }, beforeBlock);
    }


    // READ SAMPLE
    // Returns what has to be decoded for a cue that plays its sound. The path of that is relative
    // to "folder". The volume, the pan and how long a loop lasts are left to MixLayout.
    //
    public static SoundSample ReadSample(Cue cue, string folder) {
        return new SoundSample(SoundSampler.Resolve(folder, cue.Sound.Path), 100, cue.Loop,
                               Seconds: null) {
            Tempo     = cue.Tempo,
            Pitch     = cue.Pitch,
            Effect    = cue.Effect,
            TrimStart = cue.Sound.TrimStart,
            TrimEnd   = cue.Sound.TrimEnd,
        };
    }


    // CHECK LENGTH
    // Throws if there is nothing in the layout, as in that of a script with only a title. Some
    // players can't open a file without any audio.
    //
    public static void CheckLength(MixLayout layout) {
        if(layout.Length == 0) throw new InvalidDataException(NothingToExport);
    }


    // EXPORT
    // Writes the mix to "output" as an audio file, at the loudness that the options ask for.
    // "onProgress" is as for Mix, and "tags" may be null. Returns how loud the file is. Throws if
    // there is nothing to hear, or if Encode does.
    //
    public static LoudnessPlan Export(MixLayout         layout,
                                      ExportOptions     options,
                                      Stream            output,
                                      Action<double>    onProgress = null,
                                      CancellationToken cancellation = default,
                                      FileTags          tags = null) {
        CheckLength(layout);
        var progress = new StagedProgress(onProgress);
        LoudnessPlan plan = LoudnessAnalysis.FindPlan(
            layout, options.ChannelsFor(layout), options.Target, options.PeakMargin, progress,
            options.EncodingCost, cancellation);
        Encode(layout, options, output, progress.Stage(options.EncodingCost, 0), cancellation,
               plan: plan, tags: tags);
        return plan;
    }


    // ENCODE
    // Writes the mix to "output" as an audio file. "onProgress" is as for Mix, and "tags" may be
    // null. If "chapter" isn't null, only that chapter is written, without any chapter marks.
    // "plan" is how to reach the loudness that the options ask for, and may only be null if they
    // don't. Throws if there is no encoder for this system, the file would be too long or have too
    // many marks for its format, it can't be written, or "plan" is for another loudness.
    //
    public static void Encode(MixLayout         layout,
                              ExportOptions     options,
                              Stream            output,
                              Action<double>    onProgress = null,
                              CancellationToken cancellation = default,
                              MixChapter        chapter = null,
                              LoudnessPlan      plan = null,
                              FileTags          tags = null) {
        if(options.Target != plan?.Target) {
            throw new ArgumentException("The plan is for another loudness.", nameof(plan));
        }
        int channels = options.ChannelsFor(layout);
        long start = chapter?.Start ?? 0, end = chapter?.End ?? layout.Length;
        using AudioEncoder encoder = AudioEncoder.Create(
            output, options, channels, end - start, cancellation,
            options.ChapterMarks && chapter is null ? layout.Chapters : null, tags);
        var mix = new FinishedMix(layout, channels, plan?.Gain ?? 1, plan?.Ceiling, start, end);
        while(true) {
            cancellation.ThrowIfCancellationRequested();
            long left = end - mix.Position;
            onProgress?.Invoke(left <= 0 ? 1 : 1 - (double)left / (end - start));
            if(left <= 0) break;
            encoder.Write(mix.Read());
        }
        encoder.Finish();
    }


    // WRITE FILE
    // Makes the file with "write", which is given the stream to write it to. A file that is there
    // already stays as it was until the new one is finished, and if "write" throws. Throws if
    // "write" does, or the file can't be written.
    //
    public static void WriteFile(string path, Action<Stream> write) {
        string temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try {
            using(FileStream output = File.Create(temporary)) write(output);
            File.Move(temporary, path, overwrite: true);
        } catch {
            try {
                File.Delete(temporary);
            } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
                // What went wrong first is what the user has to know.
            }
            throw;
        }
    }
}
