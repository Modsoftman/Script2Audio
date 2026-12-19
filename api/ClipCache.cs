// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Decodes the speech and the sounds of a script in the background, and keeps them, so that the
// script can be laid out again after every change without decoding them again.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;


// CLIP SOURCE
// Something to decode. Key is what it is known by: two with equal keys have the same audio. Load
// decodes it, on another thread, and throws if it can't be used.
//
public record ClipSource(object Key, Func<ClipAudio> Load);


// CLIP CACHE
// The audio of everything that was last asked for, as far as it has been decoded. It can be used
// from any thread.
//
public sealed class ClipCache: IDisposable {
    // Decoding keeps a processor busy, and the rest of the app needs some too.
    static readonly int DefaultWorkers = Math.Clamp(Environment.ProcessorCount / 2, 1, 4);

    readonly int mostWorkers;
    readonly object locker = new();

    // What has been decoded, by its key, or null if it couldn't be.
    readonly Dictionary<object, ClipAudio> clips = new();

    // What is still to be decoded, in order, and the keys of what is being decoded now.
    List<ClipSource> waiting = new();
    readonly HashSet<object> working = new();
    HashSet<object> wanted = new();
    bool isDisposed;

    // Raised, on another thread, each time that something has been decoded. It is never raised once
    // Dispose has returned, so a handler must be quick and mustn't wait for anything.
    public event Action Decoded;


    // CONSTRUCTOR
    // Decodes "mostWorkers" things at a time, or as many as suits the computer if that is null.
    //
    public ClipCache(int? mostWorkers = null) {
        this.mostWorkers = mostWorkers ?? DefaultWorkers;
    }


    // WANT
    // Has all of "sources" decoded, starting with the first. Anything else is forgotten, so this
    // has to be everything that the script uses. Calling it again changes the order of those that
    // haven't been started.
    //
    public void Want(IReadOnlyList<ClipSource> sources) {
        lock(locker) {
            if(isDisposed) return;
            wanted = sources.Select(source => source.Key).ToHashSet();
            foreach(object key in clips.Keys.Where(key => !wanted.Contains(key)).ToList()) {
                clips.Remove(key);
            }
            waiting = sources.Where(source => !clips.ContainsKey(source.Key) &&
                                              !working.Contains(source.Key))
                             .DistinctBy(source => source.Key).ToList();
            StartWorkers();
        }
    }


    // TRY GET
    // Returns whether what has "key" has been decoded, and sets "audio" to it, or to null if it
    // can't be used.
    //
    public bool TryGet(object key, out ClipAudio audio) {
        lock(locker) return clips.TryGetValue(key, out audio);
    }


    // DISPOSE
    // Stops decoding, and forgets everything.
    //
    public void Dispose() {
        lock(locker) {
            isDisposed = true;
            waiting.Clear();
            clips.Clear();
        }
    }


    // START WORKERS
    // Starts on what is waiting, as far as there is room. This must be called with the lock held.
    //
    void StartWorkers() {
        while(waiting.Count > 0 && working.Count < mostWorkers) {
            ClipSource source = waiting[0];
            waiting.RemoveAt(0);
            working.Add(source.Key);
            Task.Run(() => Decode(source));
        }
    }


    // DECODE
    // Decodes "source" and keeps it, unless it isn't wanted any more.
    //
    void Decode(ClipSource source) {
        ClipAudio audio = null;
        try {
            audio = source.Load();
        } catch(Exception) {
            // A broken file can fail in any way. Whatever it is, the file can't be played, and what
            // uses it is shown to have a mistake.
        }
        lock(locker) {
            working.Remove(source.Key);
            if(isDisposed) return;
            if(wanted.Contains(source.Key)) clips[source.Key] = audio;
            StartWorkers();
            Decoded?.Invoke();
        }
    }
}
