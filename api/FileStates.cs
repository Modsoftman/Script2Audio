// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Remembers what is known about the files of sounds, so that checking a document after every
// letter that is typed doesn't have to look at the disk each time.

using System;
using System.Collections.Generic;
using System.IO;


// FILE STATES
// When each file that has been asked about was last written, or null if it isn't there. It is
// looked at the first time it is asked about, and remembered until Forget is called, or, if it
// watches for changes, until a change is seen in the folder of a file that was there. Changed is
// raised then, on another thread, so that whoever asked can ask again. It can be used from any
// thread.
//
public sealed class FileStates: IDisposable {
    readonly object locker = new();
    readonly Dictionary<string, DateTime?> states = new();
    readonly Dictionary<string, FileSystemWatcher> watchers = new();
    readonly bool isWatching;

    // Goes up whenever what is known is forgotten, so that a file that was looked at before then
    // isn't remembered as it was.
    int generation;
    bool isDisposed;

    // Raised, on another thread, when a file may have changed since it was looked at. It is never
    // raised once Dispose has returned, so a handler must be quick and mustn't wait for anything.
    public event Action Changed;


    // CONSTRUCTOR
    // Is for files that are remembered until Forget is called, and also, if "watch" is true, until
    // a change is seen. One that watches must be disposed of.
    //
    public FileStates(bool watch = false) {
        isWatching = watch;
    }


    // GET CHANGED
    // Returns when the file at "path" was last written, or null if there is no file there.
    //
    public DateTime? GetChanged(string path) {
        int seen;
        lock(locker) {
            if(states.TryGetValue(path, out DateTime? known)) return known;
            seen = generation;
        }
        DateTime? changed = Look(path);
        lock(locker) {
            if(seen == generation) states[path] = changed;
            if(changed is not null) Watch(Path.GetDirectoryName(path));
        }
        return changed;
    }


    // EXISTS
    // Returns whether there is a file at "path".
    //
    public bool Exists(string path) {
        return GetChanged(path) is not null;
    }


    // FORGET
    // Forgets everything that is known, as when files could have been changed by another app.
    //
    public void Forget() {
        lock(locker) {
            states.Clear();
            generation++;
        }
    }


    // DISPOSE
    // Stops looking for changes.
    //
    public void Dispose() {
        lock(locker) {
            isDisposed = true;
            foreach(FileSystemWatcher watcher in watchers.Values) watcher.Dispose();
            watchers.Clear();
        }
    }


    // LOOK
    // Returns when the file at "path" was last written, or null if there is no file there, or if
    // the path can't be one.
    //
    static DateTime? Look(string path) {
        try {
            var info = new FileInfo(path);
            return info.Exists ? info.LastWriteTimeUtc : null;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or
                                   ArgumentException or NotSupportedException) {
            return null;
        }
    }


    // WATCH
    // Starts looking for changes to the files in "folder", unless that has been done already. Only
    // the folders of files that are there are watched, so that typing a path doesn't watch every
    // folder on the way to it. A file that appears in another folder is noticed by Forget. This
    // must be called with the lock held.
    //
    void Watch(string folder) {
        if(!isWatching || isDisposed || string.IsNullOrEmpty(folder)) return;
        if(watchers.ContainsKey(folder)) return;
        try {
            var watcher = new FileSystemWatcher(folder) {
                NotifyFilter =
                    NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
            };
            watcher.Changed += (_, _) => OnChange();
            watcher.Created += (_, _) => OnChange();
            watcher.Deleted += (_, _) => OnChange();
            watcher.Renamed += (_, _) => OnChange();
            // Too many changes at once to list them.
            watcher.Error += (_, _) => OnChange();
            watcher.EnableRaisingEvents = true;
            watchers[folder] = watcher;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or
                                   ArgumentException or PlatformNotSupportedException) {
            // Then it is only noticed when Forget is called.
        }
    }


    // ON CHANGE
    // Forgets everything, and says so, when something has changed in a folder that is watched.
    // That is done with the lock held, because a watcher can still report a change after it has
    // been disposed of, and by then whoever handles Changed may be gone. In the GUI, that is the
    // thread that it would post to, and posting to it would crash the app.
    //
    void OnChange() {
        lock(locker) {
            if(isDisposed) return;
            states.Clear();
            generation++;
            Changed?.Invoke();
        }
    }
}
