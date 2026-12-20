// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Makes a file for each chapter of a script. One after another, they are exactly the whole mix, so
// a sound that goes on from one chapter to the next carries on in the next file.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
    // same.
    //
    public static IReadOnlyList<string> FindFileNames(MixLayout layout, ExportOptions options) {
        int digits = Math.Max(2, layout.Chapters.Count.ToString().Length);
        return layout.Chapters.Select(
            chapter => chapter.Number.ToString("D" + digits) + "-" +
                       ExportFolder.Shorten(ExportFolder.CleanName(chapter.Title)) +
                       options.Extension).ToList();
    }


    // WRITE FILES
    // Makes a file in "folder" for each chapter of "layout", as "options" says, with the names that
    // FindFileNames gives them. They have no chapter marks. "onProgress" is called often, with how
    // much is done, from 0 to 1; it may be null. Throws if no chapter has any audio, if
    // "cancellation" is cancelled, or if a file would be too long for its format or can't be
    // written. What happens to the folder is as for ExportFolder.WriteFiles.
    //
    public static void WriteFiles(MixLayout         layout,
                                  ExportOptions     options,
                                  string            folder,
                                  Action<double>    onProgress = null,
                                  CancellationToken cancellation = default) {
        if(layout.Chapters.Count == 0) {
            throw new InvalidDataException("None of the chapters has any audio.");
        }
        ExportFolder.WriteFiles(folder, FindFileNames(layout, options), paths => {
            // Only one Ogg Vorbis file can be made at a time, so none of them are made at once.
            foreach((MixChapter chapter, string path) in layout.Chapters.Zip(paths)) {
                using FileStream output = File.Create(path);
                Mixer.Encode(layout, options, output, part => onProgress?.Invoke(
                    (chapter.Start + part * (chapter.End - chapter.Start)) / layout.Length),
                    cancellation, chapter);
            }
        }, cancellation);
    }
}
