// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Puts the speech and the sounds of a script together as one MP3. MixLayout works out when each of
// them starts and ends, and MixRenderer adds them together.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.Lame;
using NAudio.Wave;


// MIXED SCRIPT
// A whole script as audio: the contents of an MP3 file, and where each of its blocks is, in order.
//
public record MixedScript(byte[] Audio, IReadOnlyList<MixPart> Parts);


// MIXER
// Makes MP3s of scripts.
//
public static class Mixer {
    const int MonoKilobits = 128, StereoKilobits = 192;

    // LAME makes everything this much quieter unless it is told to make it louder by as much.
    const float EncoderVolume = 0.95f;

    // Decoding the clips takes about this much of the time, going by a script of ten minutes, and
    // encoding the mix the rest.
    const double DecodingPart = 0.35;


    // MIX
    // Returns "script" as audio, and where everything is in it. "speech" is the MP3 for
    // each of its dialogs, in order, and "folder" is what the paths of its sounds are relative to.
    // "onProgress" is called often, with how much is done, from 0 to 1; it may be null.
    // "cancellation" stops the work. Throws if the speech or a sound can't be used, and the message
    // starts with its line number, or if there is no MP3 encoder for this system.
    //
    public static MixedScript Mix(Script                script,
                                  IReadOnlyList<byte[]> speech,
                                  string                folder,
                                  Action<double>        onProgress = null,
                                  CancellationToken     cancellation = default) {
        // The sounds that are ready to play, so that a file that is used often is only read once.
        var loaded = new Dictionary<SoundSample, ClipAudio>();
        int dialogs = 0;
        ClipAudio Load(Block block) {
            if(block is Dialog) return ClipAudio.LoadSpeech(speech[dialogs++]);
            SoundSample sample = ReadSample((Cue)block, folder);
            if(!loaded.TryGetValue(sample, out ClipAudio sound)) {
                loaded[sample] = sound = ClipAudio.LoadSound(sample);
            }
            return sound;
        }
        var layout = new MixLayout(script, block => {
            try {
                return Load(block);
            } catch(Exception ex) when(ex is IOException or InvalidDataException or
                                       UnauthorizedAccessException) {
                // If the file is no good, it is the sound's line that needs changing.
                throw new ScriptException(block is Cue cue ? cue.Sound.Line : block.Line, ex);
            }
        }, i => {
            cancellation.ThrowIfCancellationRequested();
            onProgress?.Invoke(DecodingPart * i / script.Blocks.Count);
        });
        byte[] audio = Encode(
            layout, part => onProgress?.Invoke(DecodingPart + (1 - DecodingPart) * part),
            cancellation);
        return new MixedScript(audio, layout.Parts);
    }


    // READ SAMPLE
    // Returns what has to be decoded for "cue", which plays its sound. The path of that is relative
    // to "folder". The volume and how long a loop lasts are left to MixLayout.
    //
    public static SoundSample ReadSample(Cue cue, string folder) {
        return new SoundSample(Path.Combine(folder ?? "", cue.Sound.Path), 100, cue.Loop,
                               Seconds: null) {
            TrimStart = cue.Sound.TrimStart,
            TrimEnd   = cue.Sound.TrimEnd,
        };
    }


    // ENCODE
    // Returns the contents of an MP3 file of "layout". "onProgress" and "cancellation" are as for
    // Mix. Throws if there is no encoder for this system.
    //
    public static byte[] Encode(MixLayout         layout,
                                Action<double>    onProgress = null,
                                CancellationToken cancellation = default) {
        using var output = new MemoryStream();
        using(LameMP3FileWriter encoder = CreateEncoder(output, layout.Channels)) {
            var renderer = new MixRenderer(layout, 0, layout.Channels);
            while(true) {
                cancellation.ThrowIfCancellationRequested();
                onProgress?.Invoke(layout.Length == 0 ? 1 :
                                   Math.Min(1, (double)renderer.Position / layout.Length));
                ReadOnlySpan<float> samples = renderer.Read();
                if(samples.IsEmpty) break;
                encoder.Write(MemoryMarshal.AsBytes(samples).ToArray(), 0,
                              samples.Length * sizeof(float));
            }
        }
        return output.ToArray();
    }


    // CREATE ENCODER
    // Returns an encoder that writes an MP3 with "channels" channels to "output". Throws if there
    // is none for this system.
    //
    static LameMP3FileWriter CreateEncoder(Stream output, int channels) {
        var format = WaveFormat.CreateIeeeFloatWaveFormat(MixLayout.Rate, channels);
        try {
            return new LameMP3FileWriter(output, format, new LameConfig {
                BitRate = channels == 1 ? MonoKilobits : StereoKilobits,
                Scale   = 1 / EncoderVolume,
            });
        } catch(Exception ex) when(ex is DllNotFoundException or TypeInitializationException or
                                   BadImageFormatException) {
            throw new InvalidDataException(
                "The MP3 encoder that script2audio uses only works on Windows.", ex);
        }
    }
}
