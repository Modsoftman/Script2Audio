// SPDX-License-Identifier: MIT
//
// Lets a writer hear a sound before the whole script is turned into audio: as it is listed, or as
// one of the script's cues plays it.

using System;
using System.Globalization;
using System.IO;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;


// SOUND SAMPLE
// What to play: the file at "Path", at "Volume", a percentage that can be up to 400. If "Loop" is
// true it repeats, for "Seconds" in total, or until it is stopped if that is null.
//
public record SoundSample(string Path, double Volume, bool Loop, double? Seconds);


// SOUND SAMPLER
// Works out what a sound or a cue plays, and gets its audio ready. Nothing here uses TaskAGI.
//
public static class SoundSampler {
    // READ
    // Returns what "sound" plays, at its default volume. Its path is relative to "folder", the
    // script's, which is null if the script has never been saved. Throws if no file is chosen, or
    // if the volume isn't valid.
    //
    public static SoundSample Read(SoundEntry sound, string folder) {
        return new SoundSample(FindFile(sound, folder), ReadVolume(sound.Volume) ?? 100,
                               Loop: false, Seconds: null);
    }


    // READ
    // Returns what "cue" plays, with "folder" as for a sound. Its volume multiplies the sound's. A
    // loop without a length is allowed even if the script would wait for it forever, because here
    // it can be stopped by hand. Throws if the cue stops its sound instead of playing it, or has a
    // mistake in what it would play.
    //
    public static SoundSample Read(SoundCue cue, string folder) {
        if(cue.Stop) throw new InvalidDataException("The cue stops the sound.");
        string path = FindFile(cue.Sound, folder);
        double volume = (ReadVolume(cue.Sound.Volume) ?? 100) *
                        (ReadVolume(cue.Volume) ?? 100) / 100;
        double? seconds = cue.Loop ? ReadNumber(cue.LoopSeconds) : null;
        if(seconds is not null && !(seconds > 0 && seconds <= double.MaxValue)) {
            throw new InvalidDataException("The loop must be a number of seconds above 0.");
        }
        return new SoundSample(path, volume, cue.Loop, seconds);
    }


    // LOAD
    // Returns the audio of "sample" at its volume, as an MP3 or WAV file to play once or repeat.
    // Throws if its file can't be read, or isn't an MP3 or WAV that can be used.
    //
    public static byte[] Load(SoundSample sample) {
        if(!File.Exists(sample.Path)) {
            throw new InvalidDataException($"There is no file '{sample.Path}'.");
        }
        byte[] file = File.ReadAllBytes(sample.Path);
        if(IsWav(file)) return ChangeWav(file, sample.Volume);
        var audio = new Mp3Joiner();
        audio.Add(file, sample.Volume);
        return audio.ToArray();
    }


    // IS WAV
    // Returns whether "file", the contents of a file, is a WAV. What a file is called can be wrong.
    //
    public static bool IsWav(byte[] file) {
        return file.AsSpan().StartsWith("RIFF"u8);
    }


    // CHANGE WAV
    // Returns "file", a WAV, with 16-bit samples at "volume", a percentage of how loud it is now.
    // Anything too loud for a WAV is clipped. Throws if it can't be read.
    //
    static byte[] ChangeWav(byte[] file, double volume) {
        try {
            using var reader = new WaveFileReader(new MemoryStream(file));
            var louder = new VolumeSampleProvider(reader.ToSampleProvider()) {
                Volume = (float)(volume / 100),
            };
            using var output = new MemoryStream();
            WaveFileWriter.WriteWavFileToStream(output, new SampleToWaveProvider16(louder));
            return output.ToArray();
        } catch(Exception ex) when(ex is FormatException or ArgumentException or
                                   InvalidOperationException or NotSupportedException or
                                   EndOfStreamException) {
            throw new InvalidDataException($"The WAV file can't be used. {ex.Message}", ex);
        }
    }


    // FIND FILE
    // Returns the full path of the file of "sound", which is relative to "folder". Throws if there
    // is no telling what it is.
    //
    static string FindFile(SoundEntry sound, string folder) {
        string path = sound.Path.Trim();
        if(path == "") {
            throw new InvalidDataException(sound.Name.Trim() == ""
                ? "No sound is chosen." : $"No file is chosen for '{sound.Name.Trim()}'.");
        }
        if(folder is null && !Path.IsPathRooted(path)) {
            throw new InvalidDataException(
                $"Save the script first, because '{path}' is relative to its folder.");
        }
        return Path.Combine(folder ?? "", path);
    }


    // READ VOLUME
    // Returns the percentage in "text", or null if it is empty. Throws if it isn't valid.
    //
    static double? ReadVolume(string text) {
        double? volume = ReadNumber(text);
        if(volume is null or (>= 0 and <= 200)) return volume;
        throw new InvalidDataException("The volume must be a number from 0 to 200.");
    }


    // READ NUMBER
    // Returns the number in "text", or null if it is empty. Anything else gives NaN, which is
    // outside every range.
    //
    static double? ReadNumber(string text) {
        text = text.Trim();
        if(text == "") return null;
        const NumberStyles style = NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign;
        return double.TryParse(text, style, CultureInfo.InvariantCulture, out double number)
            ? number : double.NaN;
    }
}
