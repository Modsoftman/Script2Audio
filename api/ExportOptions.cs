// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// How to export the audio of a script: the kind of file, and how big and how good it is.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;


// AUDIO FORMAT
// The kinds of file that the audio can be exported as. An M4B is one for a whole audiobook.
//
public enum AudioFormat { Mp3, M4b, Ogg, Flac, Wav }


// AUDIO QUALITY
// How good an MP3, an M4B or an Ogg Vorbis file sounds. The better it is, the bigger the file. A
// FLAC or a WAV loses nothing, so it is always the same.
//
public enum AudioQuality { Smaller, Standard, High }


// EXPORT OPTIONS
// What the user can choose about a file. If Mono is false, it is stereo only if a sound is. If
// ChapterMarks, it has a mark for each chapter, if there are any and its format can have them.
// Loudness is what to bring it to. CustomLevel is the last level that the user typed, in LUFS, which
// is only used if Loudness is Custom.
//
public record ExportOptions(AudioFormat    Format,
                            bool           Mono         = false,
                            AudioQuality   Quality      = AudioQuality.Standard,
                            bool           ChapterMarks = true,
                            LoudnessChoice Loudness     = LoudnessChoice.Off,
                            double         CustomLevel  = LoudnessTarget.FirstCustom) {
    // Whether to put subtitles beside the audio, and whether they say who speaks whenever that
    // changes.
    public bool Subtitles { get; init; }
    public bool SpeakerNames { get; init; }

    // The name of the one character that they leave out all the same, such as the narrator. It is
    // empty until something is chosen, and Nobody, which can't be a name, if that was none.
    public string Unnamed { get; init; } = "";
    public const string Nobody = ":";

    // What an MP3 uses for each quality, in kilobits a second.
    static readonly int[] Mp3Mono = [96, 128, 160], Mp3Stereo = [128, 192, 256];

    // The same for the AAC in an M4B, which sounds as good with less. The encoder only has some.
    static readonly int[] AacMono = [64, 96, 128], AacStereo = [96, 128, 192];

    // About what the index of an M4B adds to that.
    const double IndexKilobits = 1.5;

    // About what Ogg Vorbis uses, going by some speech. It depends on what there is to hear.
    static readonly int[] OggMono = [70, 80, 95], OggStereo = [90, 110, 145];

    // About how much smaller a FLAC is than a WAV, going by a script with some sounds.
    internal const double FlacPart = 0.5;

    // The formats that can be made on this system, with the one to suggest first.
    public static IReadOnlyList<AudioFormat> Formats { get; } =
        FormatsFor(OperatingSystem.IsWindows());

    // Those that a file for each chapter can have. An M4B is for having all of them in one.
    public static IReadOnlyList<AudioFormat> ChapterFormats { get; } =
        Formats.Where(format => format != AudioFormat.M4b).ToArray();

    public static ExportOptions Default { get; } = new ExportOptions(Formats[0]);

    // What the name of the file ends in.
    public string Extension => ExtensionOf(Format);

    // Whether a file of this format can have chapter marks.
    public bool CanHaveMarks => Format != AudioFormat.Wav;

    // The loudness to bring it to, or null to leave it as it is.
    public LoudnessTarget Target => LoudnessTarget.Find(Loudness, CustomLevel);

    // How many decibels further down to keep the peaks when there is a loudness to reach, because a
    // decoded file can go higher than what was encoded. That was up to 2.1 for the smallest files of
    // the example, and up to 1.6 for the others in the tests, whose noise is harder to encode. In
    // an M4B, it was only up to 1.2. Half a decibel is for the peaks between the samples, which a
    // player can make of any file.
    public double PeakMargin => Format switch {
        AudioFormat.Flac or AudioFormat.Wav => 0.5,
        AudioFormat.M4b => Quality == AudioQuality.Smaller ? 2 : 1.5,
        _ => Quality == AudioQuality.Smaller ? 2.5 : 2,
    };

    // About how many times as long encoding takes as going through the mix to measure it, which is
    // done on several processors at once.
    internal double EncodingCost => LoudnessAnalysis.Workers * Format switch {
        AudioFormat.Mp3  => 3,
        AudioFormat.M4b  => 2,
        AudioFormat.Ogg  => 5,
        AudioFormat.Flac => 1,
        _                => 0.5,
    };


    // FORMATS FOR
    // Returns the formats that can be made on Windows, if "isWindows" is true, or on any other
    // system. The MP3 encoder only comes for Windows, and the one for an M4B is part of it. The
    // others run wherever .NET does.
    //
    public static IReadOnlyList<AudioFormat> FormatsFor(bool isWindows) {
        return isWindows ? [AudioFormat.Mp3, AudioFormat.M4b, AudioFormat.Ogg, AudioFormat.Flac,
                            AudioFormat.Wav]
                         : [AudioFormat.Ogg, AudioFormat.Flac, AudioFormat.Wav];
    }


    // EXTENSION OF
    // Returns what the name of a file of "format" ends in.
    //
    public static string ExtensionOf(AudioFormat format) {
        return format switch {
            AudioFormat.Mp3  => ".mp3",
            AudioFormat.M4b  => ".m4b",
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


    // AAC KILOBITS
    // Returns the same for the audio of an M4B.
    //
    public int AacKilobits(int channels) {
        return (channels == 1 ? AacMono : AacStereo)[(int)Quality];
    }


    // ESTIMATE SIZE
    // Returns about how many bytes a file of the mix in "layout" has.
    //
    public long EstimateSize(MixLayout layout) {
        int channels = ChannelsFor(layout);
        long samples = layout.Length * channels * sizeof(short);
        if(Format == AudioFormat.Wav) return samples;
        if(Format == AudioFormat.Flac) return (long)(samples * FlacPart);
        double kilobits = Format switch {
            AudioFormat.Mp3 => Mp3Kilobits(channels),
            AudioFormat.M4b => AacKilobits(channels) + IndexKilobits,
            _               => (channels == 1 ? OggMono : OggStereo)[(int)Quality],
        };
        return (long)(layout.Seconds * kilobits * 1000 / 8);
    }
}


// EXPORT SETTINGS
// Remembers what the user last chose, for the mix and for the tracks, in files next to the saved
// TaskAGI key.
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

    public static ExportSettings Default => new ExportSettings(SettingsFile.DefaultFolder);


    // READ
    // Returns what was last chosen, with the default for anything that isn't known or that can't
    // be made on this system.
    //
    public ExportOptions Read() {
        ExportOptions options = ExportOptions.Default;
        foreach((string name, string value) in SettingsFile.Read(path)) {
            if(name == nameof(options.Format) && Parse(value, out AudioFormat format) &&
               ExportOptions.Formats.Contains(format)) {
                options = options with { Format = format };
            } else if(name == nameof(options.Mono) && bool.TryParse(value, out bool mono)) {
                options = options with { Mono = mono };
            } else if(name == nameof(options.Quality) && Parse(value, out AudioQuality quality)) {
                options = options with { Quality = quality };
            } else if(name == nameof(options.ChapterMarks) &&
                      bool.TryParse(value, out bool marks)) {
                options = options with { ChapterMarks = marks };
            } else if(name == nameof(options.Loudness) &&
                      Parse(value, out LoudnessChoice loudness)) {
                options = options with { Loudness = loudness };
            } else if(name == nameof(options.CustomLevel) &&
                      LoudnessTarget.ReadCustom(value) is double level) {
                options = options with { CustomLevel = level };
            } else if(name == nameof(options.Subtitles) &&
                      bool.TryParse(value, out bool subtitles)) {
                options = options with { Subtitles = subtitles };
            } else if(name == nameof(options.SpeakerNames) &&
                      bool.TryParse(value, out bool names)) {
                options = options with { SpeakerNames = names };
            } else if(name == nameof(options.Unnamed)) {
                options = options with { Unnamed = value };
            }
        }
        return options;
    }


    // READ TRACKS
    // Does the same for what was last chosen for the tracks.
    //
    public TrackOptions ReadTracks() {
        var options = new TrackOptions();
        foreach((string name, string value) in SettingsFile.Read(tracksPath)) {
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
        SettingsFile.Write(path, (nameof(options.Format), options.Format),
                           (nameof(options.Mono), options.Mono),
                           (nameof(options.Quality), options.Quality),
                           (nameof(options.ChapterMarks), options.ChapterMarks),
                           (nameof(options.Loudness), options.Loudness),
                           (nameof(options.CustomLevel),
                            LoudnessTarget.WriteCustom(options.CustomLevel)),
                           (nameof(options.Subtitles), options.Subtitles),
                           (nameof(options.SpeakerNames), options.SpeakerNames),
                           (nameof(options.Unnamed), options.Unnamed));
    }


    // WRITE
    // Does the same for those of the tracks.
    //
    public void Write(TrackOptions options) {
        SettingsFile.Write(tracksPath, (nameof(options.Format), options.Format),
                           (nameof(options.AvoidLimiting), options.AvoidLimiting));
    }


    // PARSE
    // Returns whether "text" is the name of one of T's values, and sets "value" to that.
    //
    static bool Parse<T>(string text, out T value) where T: struct, Enum {
        return Enum.TryParse(text, out value) && Enum.IsDefined(value);
    }
}
