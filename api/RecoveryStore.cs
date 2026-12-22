// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Keeps a copy of a script that has unsaved changes, apart from the script's own file, so that
// the changes aren't lost if the app or the computer stops unexpectedly.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;


// RECOVERY COPY
// A copy that was left behind by an app that didn't close as it should. "File" is the copy,
// "ScriptPath" is the script that it is a copy of, or null if that was never saved, and "KeptAt" is
// when the copy was made. No other app is given the same one until this is disposed of.
//
public sealed record RecoveryCopy(string   File,
                                  string   ScriptPath,
                                  DateTime KeptAt): IDisposable {
    // Keeps the copy from being given to another app.
    internal FileStream Lock { get; init; }

    public void Dispose() => Lock.Dispose();
}


// RECOVERY STORE
// Keeps one copy, for one window, and finds those that others left behind. A copy is what
// ScriptFiles.Pack makes, a script or a zip file of one and its chapters, with a name of its own,
// beside a file with the path of the script it is a copy of. While its app runs, that also holds a
// lock file open, which Windows lets go of however the app ends. It must only be used from one
// thread at a time.
//
public sealed class RecoveryStore: IDisposable {
    const string PathExtension = ".path";
    const string LockExtension = ".lock";

    readonly string folder;
    readonly string file;

    // The lock and what is in the copy, or null when there is no copy.
    FileStream ownLock;
    string keptPath;
    byte[] kept;

    // Where the GUI keeps copies.
    public static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                                  Environment.SpecialFolderOption.Create),
        "script2audio", "recovery");


    // CONSTRUCTOR
    // Keeps the copy in "folder", which is made when there is something to put in it.
    //
    public RecoveryStore(string folder) {
        this.folder = folder;
        file = Path.Combine(folder, Guid.NewGuid().ToString("N") + ScriptParser.FileExtension);
    }


    // KEEP
    // Makes "contents" the copy of the script at "scriptPath", which is null if it was never
    // saved, in place of any before it. Returns false if it can't, and then a copy of the same
    // script that was made before is still there.
    //
    public bool Keep(string scriptPath, byte[] contents) {
        if(kept is not null) {
            if(scriptPath != keptPath) {
                Remove();
            } else if(contents.AsSpan().SequenceEqual(kept)) {
                return true;
            }
        }
        string temporary = file + ".tmp";
        try {
            Directory.CreateDirectory(folder);
            // The lock comes first, so that no other app can think that the copy was left behind.
            ownLock ??= OpenLock(file);
            if(kept is null) File.WriteAllText(PathFile(file), scriptPath ?? "");
            // Moving it into place means that stopping halfway doesn't spoil the last one.
            using(var stream = new FileStream(temporary, FileMode.Create)) {
                stream.Write(contents);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, file, overwrite: true);
            (keptPath, kept) = (scriptPath, contents);
            return true;
        } catch(Exception ex) when(IsFileError(ex)) {
            return false;
        }
    }


    // REMOVE
    // Deletes the copy, if there is one, because there is nothing left to recover.
    //
    public void Remove() {
        if(ownLock is null) return;
        Delete(file);
        kept = null;
        ownLock.Dispose();
        ownLock = null;
    }


    // FIND LEFT BEHIND
    // Returns the copies that were left behind, from the newest to the oldest. Any that are the
    // same as the script they are a copy of have nothing to recover, so they are deleted instead.
    // Each copy that is returned has to be disposed of.
    //
    public IReadOnlyList<RecoveryCopy> FindLeftBehind() {
        var copies = new List<RecoveryCopy>();
        try {
            if(!Directory.Exists(folder)) return copies;
            foreach(string found in Directory.GetFiles(folder, "*" + ScriptParser.FileExtension)) {
                if(found != file && Claim(found) is RecoveryCopy copy) copies.Add(copy);
            }
        } catch(Exception ex) when(IsFileError(ex)) {
            // Those that were found can still be recovered.
        }
        return copies.OrderByDescending(copy => copy.KeptAt).ToList();
    }


    // DISCARD
    // Deletes "copy", which was left behind, and disposes of it.
    //
    public static void Discard(RecoveryCopy copy) {
        Delete(copy.File);
        copy.Dispose();
    }


    // DISPOSE
    // Lets go of the copy without deleting it, so that it can be recovered.
    //
    public void Dispose() {
        ownLock?.Dispose();
        ownLock = null;
        kept = null;
    }


    // CLAIM
    // Returns the copy in the file at "found", or null if its app is still running, another app has
    // claimed it, it can't be read, or it has nothing to recover.
    //
    static RecoveryCopy Claim(string found) {
        FileStream claim = null;
        try {
            claim = OpenLock(found);
            // Another app may have dealt with it since it was found.
            if(!File.Exists(found)) {
                claim.Dispose();
                return null;
            }
            string scriptPath = File.Exists(PathFile(found))
                ? File.ReadAllText(PathFile(found)) : "";
            var copy = new RecoveryCopy(found, scriptPath == "" ? null : scriptPath,
                                        File.GetLastWriteTime(found)) { Lock = claim };
            if(!IsSaved(copy)) return copy;
            Discard(copy);
        } catch(Exception ex) when(IsFileError(ex)) {
            claim?.Dispose();
        }
        return null;
    }


    // IS SAVED
    // Returns whether the script that "copy" is of has the same in it, as when the app stopped just
    // after saving it. Throws if the copy can't be read.
    //
    static bool IsSaved(RecoveryCopy copy) {
        byte[] contents = File.ReadAllBytes(copy.File);
        try {
            return copy.ScriptPath is not null &&
                   ScriptFiles.Unpack(copy.ScriptPath, contents).All(
                       file => File.ReadAllBytes(file.Key).AsSpan().SequenceEqual(file.Value));
        } catch(Exception ex) when(IsFileError(ex) || ex is InvalidDataException) {
            return false;
        }
    }


    // OPEN LOCK
    // Returns the open lock file of the copy at "copy". Closing it deletes it. Throws if another
    // app has it open.
    //
    static FileStream OpenLock(string copy) {
        return new FileStream(Path.ChangeExtension(copy, LockExtension), FileMode.OpenOrCreate,
                              FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
    }

    static string PathFile(string copy) => Path.ChangeExtension(copy, PathExtension);


    // DELETE
    // Deletes the copy at "copy", and the path that goes with it. Failing to isn't an error,
    // because the worst that it does is to offer the copy again.
    //
    static void Delete(string copy) {
        try {
            // In this order, a copy is never left without its path.
            File.Delete(copy);
            File.Delete(PathFile(copy));
        } catch(Exception ex) when(IsFileError(ex)) {
            // There is nothing more to do.
        }
    }


    // IS FILE ERROR
    // Returns whether "ex" is one of the ways that using a file can fail. A path that was read from
    // a damaged file may not even be one.
    //
    static bool IsFileError(Exception ex) {
        return ex is IOException or UnauthorizedAccessException or ArgumentException
                  or NotSupportedException;
    }
}
