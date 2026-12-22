// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The files of the script that is being edited: its own, and those that chapters of it are in. It
// remembers what was in each, to know what has to be saved and what another app has changed.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;


// CHANGED FILE
// A file that another app has changed. "Name" is its path from the script's folder, and "Path" the
// full one. "IsEdited" is whether the user has changes to it that haven't been saved. "Contents" is
// what is in it now.
//
public sealed record ChangedFile(string Name, string Path, bool IsEdited, byte[] Contents);


// SCRIPT FILES
// Opens and saves one document. It must only be used from one thread at a time.
//
public sealed class ScriptFiles {
    // What a file had in it when it was last read or saved. Written is that as ScriptDocumentFile
    // writes it, so that one that is only laid out differently doesn't count as modified, or null
    // if it has to be saved whatever is in it. Disk is the bytes that were there, or null if there
    // were none.
    record State(byte[] Written, byte[] Disk);

    // By full path. The script itself is under an empty one until it is saved.
    readonly Dictionary<string, State> states = new(StringComparer.OrdinalIgnoreCase);

    // The full paths of the chapters' files that the user wants deleted, once the script is saved
    // without them. Until then, the script on disk still needs them.
    readonly HashSet<string> unwanted = new(StringComparer.OrdinalIgnoreCase);

    // The full path of the script, or null if it has never been saved.
    public string ScriptPath { get; private set; }


    // CONSTRUCTOR
    // Is for a new script, "document", which counts as saved as it is now.
    //
    public ScriptFiles(ScriptDocument document) {
        states[""] = new State(ScriptDocumentFile.Write(document), null);
    }

    ScriptFiles(string scriptPath) {
        ScriptPath = scriptPath;
    }


    // OPEN
    // Reads the script at "path" and the files of its chapters. Returns the document, and its
    // files. Throws if the script itself can't be read.
    //
    public static (ScriptDocument Document, ScriptFiles Files) Open(string path) {
        return new ScriptFiles(Path.GetFullPath(path)).Read(File.ReadAllBytes);
    }


    // READ
    // Reads the document, with "read", which returns the bytes of a file, and remembers what was in
    // each file. Returns the document and this. Throws if the script itself can't be read.
    //
    (ScriptDocument, ScriptFiles) Read(Func<string, byte[]> read) {
        var disk = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        (ScriptDocument document, IReadOnlySet<ChapterFile> unsettled) =
            ScriptDocumentFile.ReadFiles(ScriptPath, path => disk[path] = read(path));
        foreach((ChapterFile file, byte[] contents) in Write(document)) {
            string path = PathOf(file);
            states[path] = new State(unsettled.Contains(file) ? null : contents, disk[path]);
        }
        return (document, this);
    }

    IReadOnlyList<(ChapterFile File, byte[] Contents)> Write(ScriptDocument document) {
        return ScriptPath is null ? [(null, ScriptDocumentFile.Write(document))]
                                  : ScriptDocumentFile.WriteFiles(document, ScriptPath);
    }

    // The key of "file" in states, where null is the script's own.
    string PathOf(ChapterFile file) {
        if(file is null) return ScriptPath ?? "";
        return ChapterLinks.Resolve(Path.GetDirectoryName(ScriptPath), file.Path);
    }

    static bool AreSame(byte[] a, byte[] b) {
        return a is null || b is null ? a == b : a.AsSpan().SequenceEqual(b);
    }


    // IS MODIFIED
    // Returns whether "document" has anything that isn't saved.
    //
    public bool IsModified(ScriptDocument document) {
        return Write(document).Any(file => IsModified(PathOf(file.File), file.Contents));
    }

    bool IsModified(string path, byte[] contents) {
        return !states.TryGetValue(path, out State state) || !AreSame(state.Written, contents);
    }


    // FIND CONFLICTS
    // Returns the names of the files that saving "document" would write over, although another app
    // has changed or made them since they were last read or saved.
    //
    public IReadOnlyList<string> FindConflicts(ScriptDocument document) {
        return Write(document).Select(file => (Path: PathOf(file.File), file.Contents))
            .Where(file => file.Path != "" && IsModified(file.Path, file.Contents) &&
                           TryRead(file.Path, out byte[] disk) && disk is not null &&
                           !AreSame(disk, states.GetValueOrDefault(file.Path)?.Disk) &&
                           !AreSame(disk, file.Contents))
            .Select(file => NameOf(file.Path)).ToList();
    }

    string NameOf(string path) => ChapterLinks.Relate(Path.GetDirectoryName(ScriptPath), path);


    // SET UNWANTED
    // Sets whether the next save deletes "file", if its chapter still isn't in the script then.
    //
    public void SetUnwanted(ChapterFile file, bool isUnwanted) {
        if(isUnwanted) {
            unwanted.Add(PathOf(file));
        } else {
            unwanted.Remove(PathOf(file));
        }
    }


    // SAVE
    // Writes the files that "document" has changes for, or that have gone, and then deletes those
    // that aren't wanted. If this throws, because one can't be written, no file is damaged or
    // deleted, and what couldn't be saved still counts as modified. Returns the names of the files
    // that should have been deleted, but couldn't be, or that another app has changed.
    //
    public IReadOnlyList<string> Save(ScriptDocument document) {
        var all = Write(document).Select(file => (Path: PathOf(file.File), file.Contents)).ToList();
        Replace(all.Where(
            file => IsModified(file.Path, file.Contents) || !File.Exists(file.Path)));

        // Undo can have brought a chapter back.
        unwanted.ExceptWith(all.Select(file => file.Path));
        var left = new List<string>();
        foreach(string path in unwanted) {
            if(TryRead(path, out byte[] disk) &&
               (disk is null || AreSame(disk, states.GetValueOrDefault(path)?.Disk)) &&
               TryDelete(path)) {
                states.Remove(path);
            } else {
                left.Add(NameOf(path));
            }
        }
        unwanted.Clear();
        return left;
    }


    // SAVE CHAPTER
    // Writes only "file", which a chapter of "document" is in. The script isn't saved, so it may
    // have no link to that yet. Throws if it can't be written, which damages nothing.
    //
    public void SaveChapter(ScriptDocument document, ChapterFile file) {
        Replace(Write(document).Where(other => other.File == file)
                               .Select(other => (PathOf(file), other.Contents)));
    }


    // REPLACE
    // Writes "contents", the full paths of files and what goes in them, in that order, and
    // remembers what is in them. If this throws, no file is damaged.
    //
    void Replace(IEnumerable<(string Path, byte[] Contents)> contents) {
        WriteSafely(contents, (path, bytes) => states[path] = new State(bytes, bytes));
    }


    // WRITE SAFELY
    // Writes "contents", as for Replace. "written" is called for each file once it is there, if it
    // isn't null. If this throws, no file is damaged.
    //
    public static void WriteSafely(IEnumerable<(string Path, byte[] Contents)> contents,
                                   Action<string, byte[]> written = null) {
        var files = contents
            .Select(file => (file.Path, file.Contents, Temporary: file.Path + ".tmp")).ToList();
        try {
            foreach((string path, byte[] bytes, string temporary) in files) {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using var stream = new FileStream(temporary, FileMode.Create);
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            // The script comes last. If it stops halfway, a chapter that was moved to a file can be
            // in both, but never in neither.
            foreach((string path, byte[] bytes, string temporary) in files) {
                File.Move(temporary, path, overwrite: true);
                written?.Invoke(path, bytes);
            }
        } finally {
            foreach((_, _, string temporary) in files) TryDelete(temporary);
        }
    }

    static bool TryDelete(string path) {
        try {
            File.Delete(path);
            return true;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return false;
        }
    }


    // SAVE AS
    // Saves "document" as the script at "path", in place of any that is there, with chapters' files
    // of its own, so that those of the script that it was stay as they are. They keep their places
    // next to the script, unless that is taken or outside its folder, or go in "chapters", a folder
    // relative to the script's, if that isn't null. If this throws, the document is still the
    // script that it was.
    //
    public void SaveAs(ScriptDocument document, string path, string chapters = null) {
        path = Path.GetFullPath(path);
        if(ScriptPath is not null && ChapterLinks.IsSameFile(path, ScriptPath)) {
            Save(document);
            return;
        }
        string folder = Path.GetDirectoryName(path);
        // This includes the files that only undo would bring back, or that would be the other
        // script's.
        List<(ChapterFile File, string Path)> old =
            document.ChapterFiles.Select(file => (file, file.Path)).ToList();
        var copy = new ScriptFiles(path);
        try {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach((ChapterFile file, string link) in old) {
                string start =
                    chapters is not null
                        ? Path.Combine(chapters, Path.GetFileName(link)).Replace('\\', '/')
                    : link.Split('/').Contains("..") ? Path.GetFileName(link)
                    : link;
                start = start[..^ChapterLinks.FileExtension.Length];
                string name = ChapterLinks.FindFreeName(start, name =>
                    File.Exists(Path.Combine(folder, name + ChapterLinks.FileExtension)) ||
                    !taken.Add(name));
                file.Path = name + ChapterLinks.FileExtension;
            }
            copy.Save(document);
        } catch {
            foreach((ChapterFile file, string link) in old) file.Path = link;
            throw;
        }
        ScriptPath = path;
        // The other script still has those.
        unwanted.Clear();
        states.Clear();
        foreach((string key, State state) in copy.states) states[key] = state;
    }


    // ACCEPT
    // Has saving write over what is in the file at "path" now, if there is one, because the user
    // has agreed to that.
    //
    public void Accept(string path) {
        path = Path.GetFullPath(path);
        if(TryRead(path, out byte[] disk)) states[path] = new State(null, disk);
    }


    // FIND CHANGED
    // Returns the files of "document" that another app has changed since they were last read or
    // saved. One that has gone isn't changed, but has to be saved again.
    //
    public IReadOnlyList<ChangedFile> FindChanged(ScriptDocument document) {
        var changed = new List<ChangedFile>();
        if(ScriptPath is null) return changed;
        foreach((ChapterFile file, byte[] contents) in Write(document)) {
            string path = PathOf(file);
            if(!states.TryGetValue(path, out State state) || state.Disk is null) continue;
            if(!TryRead(path, out byte[] disk) || AreSame(disk, state.Disk)) continue;
            if(disk is null) {
                states[path] = new State(null, null);
            } else {
                changed.Add(new ChangedFile(NameOf(path), path, IsModified(path, contents),
                                            disk));
            }
        }
        return changed;
    }


    // RELOAD
    // Reads "changed", which FindChanged returned, again, and keeps whatever isn't saved in the
    // other files of "document". Returns the new document, and its files. Throws if the script
    // itself can't be read.
    //
    public (ScriptDocument Document, ScriptFiles Files) Reload(ScriptDocument document,
                                                              IReadOnlyList<ChangedFile> changed) {
        Dictionary<string, byte[]> kept = Write(document)
            .ToDictionary(file => PathOf(file.File), file => file.Contents,
                          StringComparer.OrdinalIgnoreCase);
        foreach(ChangedFile file in changed) kept.Remove(file.Path);
        (ScriptDocument read, ScriptFiles files) = new ScriptFiles(ScriptPath).Read(
            path => kept.TryGetValue(path, out byte[] contents) ? contents
                                                                : File.ReadAllBytes(path));
        foreach(string path in kept.Keys.Where(files.states.ContainsKey)) {
            // What was kept may never have been saved, or now has something moved to it.
            State last = states.GetValueOrDefault(path) ?? new State(null, null);
            files.states[path] =
                files.states[path].Written is null ? last with { Written = null } : last;
        }
        foreach(string path in unwanted) {
            files.unwanted.Add(path);
            if(states.TryGetValue(path, out State state)) files.states.TryAdd(path, state);
        }
        return (read, files);
    }


    // FIND DROPPED
    // Returns the names of the chapters' files that have changes in "document" that aren't saved,
    // but aren't in "next", which Reload returned, because the script has no link to them now.
    //
    public IReadOnlyList<string> FindDropped(ScriptDocument document, ScriptFiles next) {
        return Write(document).Select(file => (Path: PathOf(file.File), file.Contents))
            .Where(file => IsModified(file.Path, file.Contents) &&
                           !next.states.ContainsKey(file.Path))
            .Select(file => NameOf(file.Path)).ToList();
    }


    // PACK
    // Returns everything in "document" as one file, to recover it from. It is the script itself if
    // no chapter has a file of its own, or else a zip file with all of them.
    //
    public byte[] Pack(ScriptDocument document) {
        IReadOnlyList<(ChapterFile File, byte[] Contents)> files = Write(document);
        if(files.Count == 1) return files[0].Contents;
        using var stream = new MemoryStream();
        using(var zip = new ZipArchive(stream, ZipArchiveMode.Create)) {
            foreach((ChapterFile file, byte[] contents) in files) {
                ZipArchiveEntry entry = zip.CreateEntry(file?.Path ?? Path.GetFileName(ScriptPath));
                // The same document always gives the same bytes.
                entry.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
                using Stream content = entry.Open();
                content.Write(contents);
            }
        }
        return stream.ToArray();
    }


    // UNPACK
    // Returns the files in "packed", which Pack made for the script at "scriptPath", or null for
    // one that was never saved, by their full paths. Throws if it is damaged.
    //
    internal static Dictionary<string, byte[]> Unpack(string scriptPath, byte[] packed) {
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        if(scriptPath is null || !packed.AsSpan().StartsWith("PK\u0003\u0004"u8)) {
            files[scriptPath ?? ""] = packed;
            return files;
        }
        using var zip = new ZipArchive(new MemoryStream(packed), ZipArchiveMode.Read);
        foreach(ZipArchiveEntry entry in zip.Entries) {
            using var contents = new MemoryStream();
            using(Stream stream = entry.Open()) stream.CopyTo(contents);
            // Nothing is written there, so it doesn't matter where the names lead.
            string path = ChapterLinks.Resolve(Path.GetDirectoryName(scriptPath), entry.FullName) ??
                          throw new InvalidDataException("The copy is damaged.");
            files[path] = contents.ToArray();
        }
        return files;
    }


    // RECOVER
    // Returns the document in "packed", which Pack made for the script at "scriptPath", or null for
    // one that was never saved, and its files. What differs from the files as they are now counts
    // as modified. Throws if it is damaged.
    //
    public static (ScriptDocument Document, ScriptFiles Files) Recover(string scriptPath,
                                                                       byte[] packed) {
        if(scriptPath is null) {
            ScriptDocument document = ScriptDocumentFile.Read(packed);
            var unsaved = new ScriptFiles(document);
            unsaved.states[""] = new State(null, null);
            return (document, unsaved);
        }
        scriptPath = Path.GetFullPath(scriptPath);
        Dictionary<string, byte[]> kept = Unpack(scriptPath, packed);
        (ScriptDocument read, ScriptFiles files) = new ScriptFiles(scriptPath).Read(
            path => kept.TryGetValue(path, out byte[] contents) ? contents
                                                                : File.ReadAllBytes(path));
        Dictionary<string, State> now = new();
        try {
            (_, ScriptFiles saved) = Open(scriptPath);
            now = saved.states;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or
                                   InvalidDataException) {
            // Then all of it has to be saved.
        }
        foreach(string path in files.states.Keys.ToList()) {
            TryRead(path, out byte[] disk);
            files.states[path] = now.GetValueOrDefault(path) ?? new State(null, disk);
        }
        return (read, files);
    }


    // TRY READ
    // Sets "contents" to what is in the file at "path", or null if there is none. Returns false if
    // that can't be found out now, as while another app writes it.
    //
    static bool TryRead(string path, out byte[] contents) {
        contents = null;
        try {
            if(File.Exists(path)) contents = File.ReadAllBytes(path);
            return true;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return false;
        }
    }
}
