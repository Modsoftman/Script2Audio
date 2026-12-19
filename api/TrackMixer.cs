// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Makes a file for each character and each sound of a script, to mix them in another app. All of
// them start with the script and are as long as it, so that they play together as the script does.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;


// TRACK OPTIONS
// What the user can choose about the tracks. If AvoidLimiting, they are made as if the script had a
// volume that is low enough for the limiter to have nothing to do. Otherwise they are turned down
// where the limiter does that in the mix.
//
public record TrackOptions(AudioFormat Format = AudioFormat.Flac, bool AvoidLimiting = true) {
    // Only those that lose nothing, as the tracks will be changed and encoded again.
    public static IReadOnlyList<AudioFormat> Formats { get; } = [AudioFormat.Flac, AudioFormat.Wav];
}


// MIX TRACK
// All that one character says, or all that is heard of one sound, in a MixLayout.
//
public class MixTrack {
    public string Name { get; }
    public bool IsVoice { get; }

    // In the order that they start.
    internal IReadOnlyList<MixClip> Clips { get; }


    // CONSTRUCTOR
    // Is for "clips", those of the character or sound called "name", as "isVoice" says.
    //
    internal MixTrack(string name, bool isVoice, IEnumerable<MixClip> clips) {
        Name = name;
        IsVoice = isVoice;
        Clips = clips.OrderBy(clip => clip.Start).ToList();
    }
}


// TRACK MIXER
// Goes through every track of a mix at once, a part of it at a time.
//
public class TrackMixer {
    // A part is a second, so that it is worth making the tracks side by side.
    const int StepsPerPart = Limiter.StepsPerSecond;

    // The longest name of a character or a sound to have in the name of a file.
    const int LongestName = 100;

    readonly MixLayout layout;

    // Some apps play one channel quieter than the same on both sides, so the tracks would only add
    // up to the mix if all of them have as many as it has.
    readonly int channels;

    // The samples of each track in the part that Render made last.
    readonly float[][] parts;

    // The clips of each track that are playing, and the index of the first that hasn't started.
    readonly List<MixClip>[] playing;
    readonly int[] next;

    // Where the next part starts, in samples of each channel.
    long place;


    // CONSTRUCTOR
    // Is for going through "layout" once, from its start.
    //
    TrackMixer(MixLayout layout) {
        this.layout = layout;
        channels = layout.Channels;
        int count = layout.Tracks.Count;
        parts = new float[count][];
        playing = new List<MixClip>[count];
        next = new int[count];
        for(int i = 0; i < count; i++) {
            parts[i] = new float[StepsPerPart * MixLayout.Step * channels];
            playing[i] = new List<MixClip>();
        }
    }


    // RENDER
    // Makes the next part, as it is before any limiting, and calls "use" with the index of each
    // track and its samples, on several threads at once. Returns false if there was none left.
    // Throws if "use" does.
    //
    bool Render(Action<int, Memory<float>> use) {
        int length = (int)Math.Min(StepsPerPart * MixLayout.Step, layout.Length - place);
        if(length <= 0) return false;
        try {
            Parallel.For(0, parts.Length, track => {
                Memory<float> samples = parts[track].AsMemory(0, length * channels);
                RenderTrack(track, samples.Span);
                use(track, samples);
            });
        } catch(AggregateException ex) {
            // Which track it was doesn't matter.
            ExceptionDispatchInfo.Throw(ex.InnerExceptions[0]);
        }
        place += length;
        return true;
    }


    // RENDER TRACK
    // Puts what is heard of the track with the index "track" in this part into "samples".
    //
    void RenderTrack(int track, Span<float> samples) {
        samples.Clear();
        IReadOnlyList<MixClip> clips = layout.Tracks[track].Clips;
        long end = place + samples.Length / channels;
        while(next[track] < clips.Count && clips[next[track]].Start < end) {
            playing[track].Add(clips[next[track]++]);
        }
        playing[track].RemoveAll(clip => clip.End <= place);
        foreach(MixClip clip in playing[track]) clip.AddTo(samples, channels, place);
    }


    // FIND VOLUME
    // Returns the highest volume for the whole script of "layout", in whole percent, at which the
    // limiter would have nothing to do, and no track would be too loud by itself. If that is so
    // already, it is the one that the script has. Throws if "cancellation" is cancelled.
    //
    public static double FindVolume(MixLayout layout, CancellationToken cancellation = default) {
        var mixer = new TrackMixer(layout);
        var sum = new float[StepsPerPart * MixLayout.Step * mixer.channels];
        var loudestOfTracks = new float[mixer.parts.Length];
        float loudest = 0;
        while(mixer.Render((track, samples) => {
            foreach(float sample in samples.Span) {
                loudestOfTracks[track] = Math.Max(loudestOfTracks[track], Math.Abs(sample));
            }
        })) {
            cancellation.ThrowIfCancellationRequested();
            Array.Clear(sum);
            foreach(float[] part in mixer.parts) {
                for(int i = 0; i < sum.Length; i++) sum[i] += part[i];
            }
            foreach(float sample in sum) loudest = Math.Max(loudest, Math.Abs(sample));
            // The last part can be shorter, and must not have the end of the one before it.
            foreach(float[] part in mixer.parts) Array.Clear(part);
        }

        // A track can be louder than the mix, if another happens to cancel it out.
        double gain = 1 / Math.Max(loudest / Limiter.Ceiling,
                                   loudestOfTracks.DefaultIfEmpty(0).Max());
        if(gain >= MixLimits.Unchanged) return layout.Volume;
        double volume = layout.Volume * Loudness.ToVolume(gain) / 100;
        return volume >= 1 ? Math.Floor(volume) : volume;
    }


    // ENCODE
    // Writes each track of "layout" to the one of "outputs" with the same index, as "options" says.
    // "onProgress" is called often, with how much is done, from 0 to 1; it may be null. Throws if
    // "cancellation" is cancelled, a file would be too long for its format, or it can't be written.
    //
    public static void Encode(MixLayout             layout,
                              TrackOptions          options,
                              IReadOnlyList<Stream> outputs,
                              Action<double>        onProgress = null,
                              CancellationToken     cancellation = default) {
        var mixer = new TrackMixer(layout);
        // Either the script is made quieter, or what the limiters do to each step of the mix is
        // done to the tracks.
        float gain = 1;
        MixRenderer mix = null;
        if(!options.AvoidLimiting) {
            mix = new MixRenderer(layout, 0, mixer.channels);
        } else if(FindVolume(layout, cancellation) is double volume && volume != layout.Volume) {
            gain = (float)Loudness.ToGain(100 * volume / layout.Volume);
        }
        var limits = new (GainChange Sounds, GainChange All)[StepsPerPart];

        var encoders = new List<AudioEncoder>();
        try {
            foreach(Stream output in outputs) {
                encoders.Add(AudioEncoder.Create(output, new ExportOptions(options.Format),
                                                 mixer.channels, layout.Length, cancellation));
            }
            do {
                cancellation.ThrowIfCancellationRequested();
                onProgress?.Invoke(layout.Length == 0 ? 1 : (double)mixer.place / layout.Length);
                for(int i = 0; i < StepsPerPart && mix is not null; i++) {
                    mix.Read();
                    limits[i] = (mix.SoundGain, mix.Gain);
                }
            } while(mixer.Render((track, samples) => {
                if(mix is not null) {
                    mixer.Limit(samples.Span, layout.Tracks[track].IsVoice, limits);
                }
                // Two tracks can cancel each other out in the mix, but not here.
                foreach(ref float sample in samples.Span) {
                    sample = Math.Clamp(sample * gain, -1, 1);
                }
                encoders[track].Write(samples.Span);
            }));
            foreach(AudioEncoder encoder in encoders) encoder.Finish();
        } finally {
            foreach(AudioEncoder encoder in encoders) encoder.Dispose();
        }
    }


    // LIMIT
    // Does to "samples", a part of a character if "isVoice" and otherwise of a sound, what the
    // limiters did to it in the mix. "limits" has that for each step.
    //
    void Limit(Span<float> samples, bool isVoice, (GainChange Sounds, GainChange All)[] limits) {
        int size = MixLayout.Step * channels;
        for(int step = 0; step * size < samples.Length; step++) {
            Span<float> part = samples[(step * size)..];
            part = part[..Math.Min(size, part.Length)];
            (GainChange sounds, GainChange all) = limits[step];
            if(!isVoice) sounds.Apply(part, channels);
            all.Apply(part, channels);
        }
    }


    // CLEAN NAME
    // Returns "name" with an underscore for each blank and each character that can't be in the name
    // of a file on Windows, or that has to be quoted in a Unix shell. It is the same on every
    // system, as the files may be taken to another one. Letters of any language stay.
    //
    static string CleanName(string name) {
        return string.Concat(name.Trim().Select(c => {
            bool isGood = char.IsAscii(c) ? char.IsAsciiLetterOrDigit(c) || "-_.".Contains(c)
                                          : !char.IsControl(c) && !char.IsWhiteSpace(c);
            return isGood ? c : '_';
        }));
    }


    // FIND FOLDER NAME
    // Returns the name of the folder for the tracks of a script that is called "scriptName".
    //
    public static string FindFolderName(string scriptName) => CleanName(scriptName) + "-Tracks";


    // FIND FILE NAMES
    // Returns the name of the file for each track of "layout", in order, when they are made as
    // "options" says. No two are the same, in upper or lower case.
    //
    public static IReadOnlyList<string> FindFileNames(MixLayout layout, TrackOptions options) {
        var names = new List<string>();
        foreach(MixTrack track in layout.Tracks) {
            string name = CleanName(track.Name);
            if(name.Length > LongestName) {
                // Some characters take two chars, which have to stay together.
                bool isPair = char.IsHighSurrogate(name[LongestName - 1]);
                name = name[..(isPair ? LongestName - 1 : LongestName)];
            }
            string start = (track.IsVoice ? "Voice-" : "Sound-") + name;
            string extension = ExportOptions.ExtensionOf(options.Format), file = start + extension;
            for(int i = 2; names.Contains(file, StringComparer.OrdinalIgnoreCase); i++) {
                file = $"{start}-{i}{extension}";
            }
            names.Add(file);
        }
        return names;
    }


    // ESTIMATE SIZE
    // Returns about how many bytes the files of all the tracks of "layout" have together, when they
    // are made as "options" says.
    //
    public static long EstimateSize(MixLayout layout, TrackOptions options) {
        if(options.Format == AudioFormat.Wav) {
            return layout.Length * layout.Channels * sizeof(short) * layout.Tracks.Count;
        }
        // In a FLAC, silence takes almost no room, and nor does a channel that is the same.
        return (long)(layout.Tracks.SelectMany(track => track.Clips).Sum(
            clip => (clip.End - clip.Start) * clip.Channels) * sizeof(short) *
            ExportOptions.FlacPart);
    }


    // WRITE FILES
    // Makes a file in "folder" for each track of "layout", with the names that FindFileNames gives
    // them. The folder is made if it isn't there. Files that are there already stay as they were
    // until all of the new ones are finished, and if this throws. The other parameters, and when it
    // throws, are as for Encode.
    //
    public static void WriteFiles(MixLayout         layout,
                                  TrackOptions      options,
                                  string            folder,
                                  Action<double>    onProgress = null,
                                  CancellationToken cancellation = default) {
        bool isNew = !Directory.Exists(folder);
        List<string> paths = FindFileNames(layout, options)
            .Select(name => Path.Combine(folder, name)).ToList();
        List<string> temporary = paths.Select(path => $"{path}.{Guid.NewGuid():N}.tmp").ToList();
        try {
            Directory.CreateDirectory(folder);
            var outputs = new List<Stream>();
            try {
                foreach(string path in temporary) outputs.Add(File.Create(path));
                Encode(layout, options, outputs, onProgress, cancellation);
            } finally {
                foreach(Stream output in outputs) output.Dispose();
            }
            cancellation.ThrowIfCancellationRequested();
            foreach((string from, string to) in temporary.Zip(paths)) {
                File.Move(from, to, overwrite: true);
            }
        } catch {
            try {
                foreach(string path in temporary) File.Delete(path);
                if(isNew) Directory.Delete(folder);
            } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
                // What went wrong first is what the user has to know.
            }
            throw;
        }
    }
}
