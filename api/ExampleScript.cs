// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The example script that comes with the GUI, with its sounds and its speech, for users to learn
// from and change.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;


// EXAMPLE SCRIPT
// Copies it to a folder of the user's, because the one that it is installed in may be read-only,
// and is replaced by an update.
//
public class ExampleScript {
    // The name of the new folder that it is copied to, in the one that the user chooses.
    public const string FolderName = "script2audio-Example";

    const string ScriptName = "example_script.s2a";
    const string SoundsName = "sounds";

    readonly string source;

    // The speech of all its dialogs, under the names that SpeechCache gives them.
    public string SpeechFolder => Path.Combine(source, "speech");


    // CONSTRUCTOR
    // "source" is the folder of documents that comes with the GUI, which the example is in.
    //
    public ExampleScript(string source) {
        this.source = source;
    }


    // PATH IN
    // Returns the path of the script in "folder", where it is copied to.
    //
    public static string PathIn(string folder) => Path.Combine(folder, ScriptName);


    // FIND CHANGED
    // Returns the names of the files in "folder" that CopyTo would replace with something else.
    // Those that are the same already don't count, as nothing in them would be lost. Throws if a
    // file can't be read.
    //
    public IReadOnlyList<string> FindChanged(string folder) {
        return FindNames().Where(name => File.Exists(Path.Combine(folder, name)) &&
                                         !IsSame(name, folder)).ToList();
    }


    // COPY TO
    // Copies the script to "folder", and its sounds to a folder in that, both of which are made if
    // they aren't there. Files with the same names are replaced. Throws if a file can't be read or
    // written.
    //
    public void CopyTo(string folder) {
        Directory.CreateDirectory(Path.Combine(folder, SoundsName));
        foreach(string name in FindNames()) {
            // This also makes it safe to choose the folder that the example comes from.
            if(IsSame(name, folder)) continue;
            // Unlike File.Copy, this doesn't make the copy read-only if the original is.
            File.WriteAllBytes(Path.Combine(folder, name),
                               File.ReadAllBytes(Path.Combine(source, name)));
        }
    }


    // FIND NAMES
    // Returns the names of the files to copy, from the folder of documents. The script is last, so
    // that it is only there once its sounds are. Throws if the sounds can't be found.
    //
    IEnumerable<string> FindNames() {
        return Directory.GetFiles(Path.Combine(source, SoundsName))
            .Select(file => Path.Combine(SoundsName, Path.GetFileName(file)))
            .Append(ScriptName);
    }


    // IS SAME
    // Returns true if the file "name" is in "folder" and is the same as the example's. Throws if
    // either can't be read.
    //
    bool IsSame(string name, string folder) {
        string copy = Path.Combine(folder, name);
        return File.Exists(copy) && File.ReadAllBytes(copy).AsSpan().SequenceEqual(
            File.ReadAllBytes(Path.Combine(source, name)));
    }
}
