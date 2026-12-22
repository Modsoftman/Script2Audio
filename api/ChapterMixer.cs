// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Makes a file for each chapter of a script. One after another, they are exactly the whole mix, so
// a sound that goes on from one chapter to the next carries on in the next file. With tags, the
// folder is an audiobook: the files are numbered tracks of one album, with the cover in each and
// beside them, and a playlist, which players that take a folder to be a book read.

using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;


// CHAPTER MIXER
// Makes those files.
//
public static class ChapterMixer {
    // FIND FOLDER NAME
    // Returns the name of the folder for the chapters of a script that is called "scriptName".
    //
    public static string FindFolderName(string scriptName) {
        return ExportFolder.CleanName(scriptName) + "-Chapters";
    }


    // FIND FILE NAMES
    // Returns the name of the file for each chapter of "layout", in order, when they are made as
    // "options" says. They start with a number, so that they sort in order, and no two are the
    // same. If "options" ask for subtitles, the names of their files are next, in the same order.
    // If there are "tags", which may be null, the names of the cover, if there is one, and of the
    // playlist come last.
    //
    public static IReadOnlyList<string> FindFileNames(MixLayout     layout,
                                                      ExportOptions options,
                                                      FileTags      tags = null) {
        int digits = Math.Max(2, layout.Chapters.Count.ToString().Length);
        List<string> names = layout.Chapters.Select(
            chapter => chapter.Number.ToString("D" + digits) + "-" +
                       ExportFolder.Shorten(ExportFolder.CleanName(chapter.Title)) +
                       options.Extension).ToList();
        if(options.Subtitles) names.AddRange(names.Select(Subtitles.PathFor).ToList());
        if(tags is null) return names;
        if(tags.Cover is not null) names.Add("cover" + tags.CoverExtension);
        names.Add(ExportFolder.Shorten(ExportFolder.CleanName(tags.Album)) + ".m3u8");
        return names;
    }


    // CHECK FORMAT
    // Throws if a file for each chapter can't be of "format".
    //
    public static void CheckFormat(AudioFormat format) {
        if(ExportOptions.ChapterFormats.Contains(format)) return;
        throw new InvalidDataException(
            $"A file for each chapter can't be an {ExportOptions.ExtensionOf(format)}, which is " +
            "for having all the chapters in one file. Choose another format, or make one file.");
    }


    // MAKE PLAYLIST
    // Returns a playlist of the chapters of "layout", whose files are called "names", in UTF-8, as
    // the extended M3U format has it.
    //
    static byte[] MakePlaylist(MixLayout layout, IReadOnlyList<string> names) {
        var text = new StringBuilder("#EXTM3U\n");
        foreach((MixChapter chapter, string name) in layout.Chapters.Zip(names)) {
            long seconds = (long)Math.Round(MixLayout.ToSeconds(chapter.End - chapter.Start),
                                            MidpointRounding.AwayFromZero);
            text.Append(CultureInfo.InvariantCulture,
                        $"#EXTINF:{seconds},{chapter.Title.ReplaceLineEndings(" ")}\n{name}\n");
        }
        return Encoding.UTF8.GetBytes(text.ToString());
    }


    // WRITE FILES
    // Makes a file in "folder" for each chapter of "layout", as "options" says, with the names that
    // FindFileNames gives them. They have no chapter marks. If there are subtitles, those of each
    // chapter are timed from its start. If there are "tags", which may be null, each file is tagged
    // with them as a track with the chapter's title, and the cover and the playlist are written
    // too. "onProgress" is called often, with how much is done, from 0 to 1; it may be null. Returns
    // how loud they are. Throws if CheckFormat does, if no chapter has any audio, if "cancellation"
    // is cancelled, or if a file would be too long for its format or can't be written. What happens
    // to the folder is as for ExportFolder.WriteFiles.
    //
    public static LoudnessPlan WriteFiles(MixLayout         layout,
                                          ExportOptions     options,
                                          string            folder,
                                          Action<double>    onProgress = null,
                                          CancellationToken cancellation = default,
                                          FileTags          tags = null) {
        CheckFormat(options.Format);
        if(layout.Chapters.Count == 0) {
            throw new InvalidDataException("None of the chapters has any audio.");
        }
        var progress = new StagedProgress(onProgress);
        LoudnessPlan plan = null;
        IReadOnlyList<string> names = FindFileNames(layout, options, tags);
        ExportFolder.WriteFiles(folder, names, paths => {
            // All of them get the same gain, or a sound that goes on would change where they join.
            plan = LoudnessAnalysis.FindPlan(layout, options.ChannelsFor(layout), options.Target,
                                             options.PeakMargin, progress, options.EncodingCost,
                                             cancellation);
            Action<double> encoding = progress.Stage(options.EncodingCost, 0);
            // Only one Ogg Vorbis file can be made at a time, so none of them are made at once.
            int count = layout.Chapters.Count;
            for(int i = 0; i < count; i++) {
                MixChapter chapter = layout.Chapters[i];
                using FileStream output = File.Create(paths[i]);
                Mixer.Encode(layout, options, output, part => encoding(
                    (chapter.Start + part * (chapter.End - chapter.Start)) / layout.Length),
                    cancellation, chapter, plan, tags?.ForTrack(chapter.Title, i + 1, count));
            }
            for(int i = 0; options.Subtitles && i < count; i++) {
                using FileStream output = File.Create(paths[count + i]);
                Subtitles.Write(Subtitles.Make(layout, options, layout.Chapters[i], cancellation),
                                output);
            }
            if(tags is null) return;
            if(tags.Cover is not null) File.WriteAllBytes(paths[^2], tags.Cover);
            File.WriteAllBytes(paths[^1], MakePlaylist(layout, names));
        }, cancellation);
        return plan;
    }
}
