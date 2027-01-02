// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The example scripts that come with the GUI, with their sounds, their covers and their speech, for
// users to learn from.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;


// EXAMPLE SCRIPT
// One of them, where it is installed. "Title" is that of the script. Nothing there is ever changed,
// as an update replaces it, so the user works on a copy.
//
public record ExampleScript(string Title, string FilePath) {
    // The one that the tutorial explains.
    const string TutorialName = "example_script.s2a";

    // Where a copy has its files, as the examples have them.
    static readonly AssetFolders Folders = new("sounds", "art");

    // The GUI and command line app share the examples installed beside them.
    public static string InstalledFolder =>
        Path.Combine(AppContext.BaseDirectory, "docs", "example");

    public static string TutorialIn(string folder) => Path.Combine(folder, TutorialName);

    // The speech and the synthesized sounds of all the examples in the folder, under the names that
    // SpeechCache and SynthStore give them.
    public static string SpeechIn(string folder) => Path.Combine(folder, "speech");


    // FIND ALL
    // Returns every example in the folder, by title. One that can't be read is left out, and there
    // are none if the folder can't be.
    //
    public static IReadOnlyList<ExampleScript> FindAll(string folder) {
        var found = new List<ExampleScript>();
        try {
            foreach(string path in Directory.GetFiles(folder, "*" + ScriptParser.FileExtension)) {
                try {
                    ScriptDocument document = ScriptDocumentFile.Read(File.ReadAllBytes(path));
                    found.Add(new ExampleScript(document.CleanTitle, path));
                } catch(Exception ex) when(IsFileError(ex)) {
                    // The others can still be used.
                }
            }
        } catch(Exception ex) when(IsFileError(ex)) {
            // It is only that there is nothing to offer.
        }
        return found.OrderBy(example => example.Title, StringComparer.CurrentCulture).ToList();
    }


    // SAVE COPY
    // Saves the example at "path" as the script "newPath", with its sounds and its cover beside it,
    // under other names if there are different files with theirs. Throws if that can't be done, or
    // if it would be among the examples, and then leaves nothing behind.
    //
    public static void SaveCopy(string path, string newPath) {
        string from = Path.GetDirectoryName(Path.GetFullPath(path));
        string to = Path.GetDirectoryName(Path.GetFullPath(newPath));
        if(ChapterLinks.IsSameFile(from, to)) {
            throw new InvalidDataException(
                "The examples are kept in this folder, so choose another one for your copy.");
        }
        (ScriptDocument document, ScriptFiles files) = ScriptFiles.Open(path);
        var assets = new ScriptAssets(document, from, to, Folders, []);
        assets.Copy();
        try {
            assets.Apply();
            files.SaveAs(document, newPath, Folders.Chapters);
        } catch {
            assets.Undo();
            throw;
        }
    }

    static bool IsFileError(Exception ex) {
        return ex is IOException or UnauthorizedAccessException or InvalidDataException;
    }
}
