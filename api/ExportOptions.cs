// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// How to export the audio of a script: the kind of file, and how big and how good it is.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;


// AUDIO FORMAT
// The kinds of file that the audio can be exported as.
//
public enum AudioFormat { Mp3, Ogg, Flac, Wav }


// AUDIO QUALITY
// How good an MP3 or an Ogg Vorbis file sounds. The better it is, the bigger the file. A FLAC
// or a WAV loses nothing, so it is always the same.
//
public enum AudioQuality { Smaller, Standard, High }


// EXPORT OPTIONS
// What the user can choose about a file. If Mono is false, it is stereo only if a sound is.
//
public record ExportOptions(AudioFormat  Format,
                            bool         Mono    = false,
                            AudioQuality Quality = AudioQuality.Standard) {
    // What an MP3 uses for each quality, in kilobits a second.
    static readonly int[] Mp3Mono = [96, 128, 160], Mp3Stereo = [128, 192, 256];

    // About what Ogg Vorbis uses, going by some speech. It depends on what there is to hear.
    static readonly int[] OggMono = [70, 80, 95], OggStereo = [90, 110, 145];

    // About how much smaller a FLAC is than a WAV, going by a script with some sounds.
    internal const double FlacPart = 0.5;

    // The formats that can be made on this system, with the one to suggest first.
    public static IReadOnlyList<AudioFormat> Formats { get; } =
        FormatsFor(OperatingSystem.IsWindows());

    public static ExportOptions Default { get; } = new ExportOptions(Formats[0]);

    // What the name of the file ends in.
    public string Extension => ExtensionOf(Format);


    // FORMATS FOR
    // Returns the formats that can be made on Windows, if "isWindows" is true, or on any other
    // system. The MP3 encoder only comes for Windows. The others run wherever .NET does.
    //
    public static IReadOnlyList<AudioFormat> FormatsFor(bool isWindows) {
        return isWindows ? [AudioFormat.Mp3, AudioFormat.Ogg, AudioFormat.Flac, AudioFormat.Wav]
                         : [AudioFormat.Ogg, AudioFormat.Flac, AudioFormat.Wav];
    }


    // EXTENSION OF
    // Returns what the name of a file of "format" ends in.
    //
    public static string ExtensionOf(AudioFormat format) {
        return format switch {
            AudioFormat.Mp3  => ".mp3",
            AudioFormat.Ogg  => ".ogg",
            AudioFormat.Flac => ".flac",
            _                => ".wav",
        };
    }


    // FIND FORMAT
    // Returns the format that the name of the file at "path" says it has. Throws if that isn't one
    // that can be made on this system.
    //
    public static AudioFormat FindFormat(string path) {
        string extension = Path.GetExtension(path);
        foreach(AudioFormat format in Formats) {
            if(extension.Equals(ExtensionOf(format), StringComparison.OrdinalIgnoreCase)) {
                return format;
            }
        }
        List<string> all = Formats.Select(ExtensionOf).ToList();
        throw new IOException($"The audio's name must end in {string.Join(", ", all.SkipLast(1))}" +
                              $" or {all[^1]}.");
    }


    // CHANNELS FOR
    // Returns how many channels the mix in "layout" is exported with.
    //
    public int ChannelsFor(MixLayout layout) {
        return Mono ? 1 : layout.Channels;
    }


    // MP3 KILOBITS
    // Returns how many kilobits a second an MP3 with "channels" channels has.
    //
    public int Mp3Kilobits(int channels) {
        return (channels == 1 ? Mp3Mono : Mp3Stereo)[(int)Quality];
    }


    // ESTIMATE SIZE
    // Returns about how many bytes a file of the mix in "layout" has.
    //
    public long EstimateSize(MixLayout layout) {
        int channels = ChannelsFor(layout);
        long samples = layout.Length * channels * sizeof(short);
        if(Format == AudioFormat.Wav) return samples;
        if(Format == AudioFormat.Flac) return (long)(samples * FlacPart);
        int kilobits = Format == AudioFormat.Mp3
            ? Mp3Kilobits(channels) : (channels == 1 ? OggMono : OggStereo)[(int)Quality];
        return (long)(layout.Seconds * kilobits * 1000 / 8);
    }
}


// EXPORT SETTINGS
// Remembers what the user last chose, for the mix and for the tracks, in files next to the saved
// TaskAGI key. Losing those only means choosing again, so it is never an error that one can't be
// read or written.
//
public class ExportSettings {
    const string FileName = "export.txt", TracksFileName = "export-tracks.txt";

    readonly string path, tracksPath;


    // CONSTRUCTOR
    // Keeps the files in "settingsFolder".
    //
    public ExportSettings(string settingsFolder) {
        path = Path.Combine(settingsFolder, FileName);
        tracksPath = Path.Combine(settingsFolder, TracksFileName);
    }

    // The real one, in the folder that ApiKey.Default saves the key in.
    public static ExportSettings Default => new ExportSettings(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                                               Environment.SpecialFolderOption.Create),
                     "script2audio"));


    // READ
    // Returns what was last chosen, with the default for anything that isn't known or that can't
    // be made on this system.
    //
    public ExportOptions Read() {
        ExportOptions options = ExportOptions.Default;
        foreach((string name, string value) in ReadFile(path)) {
            if(name == nameof(options.Format) && Parse(value, out AudioFormat format) &&
               ExportOptions.Formats.Contains(format)) {
                options = options with { Format = format };
            } else if(name == nameof(options.Mono) && bool.TryParse(value, out bool mono)) {
                options = options with { Mono = mono };
            } else if(name == nameof(options.Quality) && Parse(value, out AudioQuality quality)) {
                options = options with { Quality = quality };
            }
        }
        return options;
    }


    // READ TRACKS
    // Does the same for what was last chosen for the tracks.
    //
    public TrackOptions ReadTracks() {
        var options = new TrackOptions();
        foreach((string name, string value) in ReadFile(tracksPath)) {
            if(name == nameof(options.Format) && Parse(value, out AudioFormat format) &&
               TrackOptions.Formats.Contains(format)) {
                options = options with { Format = format };
            } else if(name == nameof(options.AvoidLimiting) &&
                      bool.TryParse(value, out bool avoid)) {
                options = options with { AvoidLimiting = avoid };
            }
        }
        return options;
    }


    // WRITE
    // Remembers "options", or does nothing if the file can't be written.
    //
    public void Write(ExportOptions options) {
        WriteFile(path, (nameof(options.Format), options.Format),
                  (nameof(options.Mono), options.Mono),
                  (nameof(options.Quality), options.Quality));
    }


    // WRITE
    // Does the same for those of the tracks.
    //
    public void Write(TrackOptions options) {
        WriteFile(tracksPath, (nameof(options.Format), options.Format),
                  (nameof(options.AvoidLimiting), options.AvoidLimiting));
    }


    // READ FILE
    // Returns the names and values in the file at "path", which are none if it can't be read.
    //
    static List<(string Name, string Value)> ReadFile(string path) {
        var settings = new List<(string, string)>();
        try {
            if(!File.Exists(path)) return settings;
            foreach(string line in File.ReadLines(path)) {
                if(line.Split('=', 2) is [string name, string value]) settings.Add((name, value));
            }
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            // The user can choose again.
        }
        return settings;
    }


    // WRITE FILE
    // Writes "settings" to the file at "path", or does nothing if that can't be done.
    //
    static void WriteFile(string path, params (string Name, object Value)[] settings) {
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, string.Concat(
                settings.Select(setting => $"{setting.Name}={setting.Value}\n")));
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            // The user can choose again.
        }
    }


    // PARSE
    // Returns whether "text" is the name of one of T's values, and sets "value" to that.
    //
    static bool Parse<T>(string text, out T value) where T: struct, Enum {
        return Enum.TryParse(text, out value) && Enum.IsDefined(value);
    }
}
