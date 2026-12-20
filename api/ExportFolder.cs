// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Writes several audio files into a folder, such as one for each track or chapter, and makes names
// for them.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;


// EXPORT FOLDER
// Does that for TrackMixer and ChapterMixer.
//
static class ExportFolder {
    // The longest name of a character, a sound or a chapter to have in the name of a file.
    const int LongestName = 100;


    // CLEAN NAME
    // Returns "name" with an underscore for each blank and each character that can't be in the name
    // of a file on Windows, or that has to be quoted in a Unix shell. It is the same on every
    // system, as the files may be taken to another one. Letters of any language stay.
    //
    public static string CleanName(string name) {
        return string.Concat(name.Trim().Select(c => {
            bool isGood = char.IsAscii(c) ? char.IsAsciiLetterOrDigit(c) || "-_.".Contains(c)
                                          : !char.IsControl(c) && !char.IsWhiteSpace(c);
            return isGood ? c : '_';
        }));
    }


    // SHORTEN
    // Returns "name", or its start if it is too long for the name of a file.
    //
    public static string Shorten(string name) {
        if(name.Length <= LongestName) return name;
        // Some characters take two chars, which have to stay together.
        bool isPair = char.IsHighSurrogate(name[LongestName - 1]);
        return name[..(isPair ? LongestName - 1 : LongestName)];
    }


    // WRITE FILES
    // Makes files called "names" in "folder" with "write", which is given the path to write each of
    // them to for now, in the same order. The folder is made if it isn't there. Files that are
    // there already stay as they were until all of the new ones are finished, and if this throws,
    // which it does if "write" does, "cancellation" is cancelled or a file can't be written.
    //
    public static void WriteFiles(string                        folder,
                                  IReadOnlyList<string>         names,
                                  Action<IReadOnlyList<string>> write,
                                  CancellationToken             cancellation) {
        bool isNew = !Directory.Exists(folder);
        List<string> paths = names.Select(name => Path.Combine(folder, name)).ToList();
        List<string> temporary = paths.Select(path => $"{path}.{Guid.NewGuid():N}.tmp").ToList();
        try {
            Directory.CreateDirectory(folder);
            write(temporary);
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
