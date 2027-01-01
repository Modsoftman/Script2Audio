// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The files that a script uses, which are those of its sounds, its cover and its speech, and
// copying them for File > Save As Directory. The files of its chapters are up to ScriptFiles.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;


// ASSET FOLDERS
// Where each kind of file goes, from the folder of the script. An empty one is that folder itself,
// but for "Speech", where it means that the generated speech isn't copied. That has to be a folder
// right next to the script, as opening one only looks for speech in those.
//
public sealed record AssetFolders(string Sounds = "sounds", string Cover = "",
                                  string Chapters = "chapters", string Speech = "") {
    // DESCRIBE MISTAKE
    // Returns what is wrong with a name that the user has typed, or null if a folder can have it.
    // Some characters that Windows allows would end a path in a script, or a link to a chapter.
    //
    public static string DescribeMistake(string name) {
        if(name == "") return null;
        if(Path.IsPathRooted(name) || name.Contains(':')) {
            return $"'{name}' has to be a folder in the one that you chose, and not a full path.";
        }
        foreach(string part in name.Split('/', '\\')) {
            if(part.Trim() == "" || part != part.Trim() || part.EndsWith('.') ||
               part.IndexOfAny([.. Path.GetInvalidFileNameChars(), ';', '[', ']']) >= 0) {
                return $"'{name}' can't be the name of a folder.";
            }
        }
        return null;
    }


    // DESCRIBE SPEECH MISTAKE
    // Does the same for the name of the one for the speech.
    //
    public static string DescribeSpeechMistake(string name) {
        return DescribeMistake(name) ?? (name.AsSpan().ContainsAny('/', '\\')
            ? $"The speech has to be in a folder right next to the script, and not in '{name}'."
            : null);
    }
}


// SCRIPT ASSETS
// Copies the assets of one script to the folder of a copy of it, and changes their paths in the
// document to match, if they have to. The original files are only read.
//
public sealed class ScriptAssets {
    // One that "Entry" names. "Path" is how it is written there, and "Source" the full path, or
    // null if it can't be one. "Target" is where the copy is, once there is one.
    sealed record Asset(TextEntry Entry, string Path, string Source) {
        public string Target { get; set; }
    }

    readonly string from, to;
    readonly AssetFolders folders;
    readonly IReadOnlyList<string> speech;
    readonly List<Asset> assets = new();

    // What Copy made, in that order, so that it can be deleted again.
    readonly List<string> madeFolders = new(), madeFiles = new();

    // The entries that Apply changed, with their text from before.
    readonly List<(TextEntry Entry, string Text)> changed = new();

    // The paths of those that couldn't be found, as they are in the script. Copy fills it.
    public IReadOnlyList<string> Missing { get; private set; } = [];


    // CONSTRUCTOR
    // Finds the assets of the document, whose paths are relative to the folder "from", to copy to
    // the folder "to", which may not be there yet. "speech" is the full paths of the files of its
    // speech, which are only used if "folders" says so.
    //
    public ScriptAssets(ScriptDocument document, string from, string to, AssetFolders folders,
                        IReadOnlyList<string> speech) {
        this.from = Path.GetFullPath(from);
        this.to = Path.GetFullPath(to);
        this.folders = folders;
        this.speech = folders.Speech != "" ? speech : [];
        foreach(SoundEntry sound in document.Sounds) {
            if(SoundSampler.IsFile(sound.Path)) Add(sound, sound.Path.Trim());
        }
        foreach(MetadataEntry entry in document.Metadata.Where(ChapterExporter.IsCover)) {
            Add(entry, entry.Value.Trim());
        }
    }

    void Add(TextEntry entry, string path) {
        if(path != "") assets.Add(new Asset(entry, path, Resolve(from, path)));
    }

    static string Resolve(string folder, string path) {
        try {
            return Path.GetFullPath(Path.Combine(folder, path));
        } catch(Exception ex) when(ex is ArgumentException or NotSupportedException or
                                   IOException) {
            return null;
        }
    }


    // COPY
    // Copies the files. It doesn't touch the document, so it can run in the background. No sound or
    // picture is ever replaced: one that is the same is used, and otherwise the copy gets a number.
    // If this throws, because one can't be read or written, nothing is left of the copies.
    //
    public void Copy() {
        var targets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try {
            foreach(Asset asset in assets) {
                if(!File.Exists(asset.Source)) continue;
                if(!targets.TryGetValue(asset.Source, out string target)) {
                    target = targets[asset.Source] = CopyFile(asset);
                }
                asset.Target = target;
            }
            foreach(string file in speech) CopySpeech(file);
        } catch {
            Undo();
            throw;
        }
        Missing = assets.Where(asset => asset.Target is null).Select(asset => asset.Path)
                        .Distinct().ToList();
    }


    // COPY FILE
    // Copies the asset's file, unless it is there already. Returns the full path of the copy.
    // Throws if it can't be made.
    //
    string CopyFile(Asset asset) {
        string source = asset.Source;
        string extension = Path.GetExtension(source);
        string start = Path.GetFullPath(Path.Combine(
            to, asset.Entry is SoundEntry ? folders.Sounds : folders.Cover,
            Path.GetFileNameWithoutExtension(source)));
        string target = start + extension;
        for(int i = 2; Path.Exists(target); i++) {
            if(File.Exists(target) && AreSame(source, target)) return target;
            target = $"{start}_{i}{extension}";
        }
        Write(source, target);
        return target;
    }


    // COPY SPEECH
    // Copies the speech of one take. Its name says what it is of, so it can't get a number. If
    // another performance has the name, it is replaced, as the user has since chosen this one.
    // Throws if it can't be copied.
    //
    void CopySpeech(string source) {
        if(!File.Exists(source)) return;
        string target = Path.Combine(to, folders.Speech, Path.GetFileName(source));
        if(!File.Exists(target) || !AreSame(source, target)) Write(source, target);
    }


    // WRITE
    // Copies a file, and makes the folder for it. Both paths are full ones. Throws if it can't be
    // copied, and then there is never half a file.
    //
    void Write(string source, string target) {
        MakeFolder(Path.GetDirectoryName(target));
        bool isNew = !File.Exists(target);
        string temporary = target + ".tmp";
        try {
            // Unlike File.Copy, this doesn't make the copy read-only if the original is.
            using(FileStream input = File.OpenRead(source))
            using(var output = new FileStream(temporary, FileMode.Create)) {
                input.CopyTo(output);
            }
            File.Move(temporary, target, overwrite: !isNew);
            if(isNew) madeFiles.Add(target);
        } finally {
            TryDelete(() => File.Delete(temporary));
        }
    }

    void MakeFolder(string folder) {
        if(Directory.Exists(folder)) return;
        if(Path.GetDirectoryName(folder) is string parent) MakeFolder(parent);
        Directory.CreateDirectory(folder);
        madeFolders.Add(folder);
    }


    // ARE SAME
    // Sounds can be long, so neither file is ever in memory as a whole. Throws if one can't be
    // read.
    //
    static bool AreSame(string a, string b) {
        using FileStream first = File.OpenRead(a), second = File.OpenRead(b);
        if(first.Length != second.Length) return false;
        byte[] left = new byte[1 << 16], right = new byte[1 << 16];
        while(true) {
            int count = first.ReadAtLeast(left, left.Length, throwOnEndOfStream: false);
            int other = second.ReadAtLeast(right, right.Length, throwOnEndOfStream: false);
            if(!left.AsSpan(0, count).SequenceEqual(right.AsSpan(0, other))) return false;
            if(count == 0) return true;
        }
    }


    // APPLY
    // Changes the paths in the document that don't lead to the copies from the new folder. The text
    // of the other entries stays exactly as it is, and so do those whose file is missing.
    //
    public void Apply() {
        foreach(Asset asset in assets.Where(asset => asset.Target is not null)) {
            if(ChapterLinks.IsSameFile(Resolve(to, asset.Path), asset.Target)) continue;
            changed.Add((asset.Entry, asset.Entry.Text));
            string path = ChapterLinks.Relate(to, asset.Target);
            if(asset.Entry is SoundEntry sound) {
                sound.Path = path;
            } else {
                ((MetadataEntry)asset.Entry).Value = path;
            }
        }
    }


    // UNDO
    // Puts the document back as it was before Apply, and deletes the copies, if the script itself
    // can't be saved. What can't be deleted is left.
    //
    public void Undo() {
        foreach((TextEntry entry, string text) in changed) entry.Text = text;
        changed.Clear();
        foreach(string file in madeFiles) TryDelete(() => File.Delete(file));
        madeFiles.Clear();
        // The innermost comes first. One that has something else in it by now isn't deleted.
        foreach(string folder in Enumerable.Reverse(madeFolders)) {
            TryDelete(() => Directory.Delete(folder));
        }
        madeFolders.Clear();
    }

    static void TryDelete(Action delete) {
        try {
            delete();
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            // It is only left over.
        }
    }
}
