// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Decodes the speech and the sounds of a script in the background, and keeps them, so that the
// script can be laid out again after every change without decoding them again.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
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

    // How many of the first things that are wanted are urgent, as the user would soon hear them if
    // they pressed Play. These don't wait for what is being decoded already, which can take
    // seconds. But even they are only done two at a time, and with little else, as many slow each
    // other down, above all just after the app has started.
    const int MostUrgent = 3, UrgentWorkers = 2, MostBesideUrgent = 1;

    static readonly TimeSpan DefaultGap = TimeSpan.FromMilliseconds(250);

    readonly int mostWorkers;
    readonly object locker = new();

    // What has been decoded, by its key, or null if it couldn't be.
    readonly Dictionary<object, ClipAudio> clips = new();

    // What is still to be decoded, in order, and the keys of what is being decoded now.
    List<ClipSource> waiting = new();
    readonly HashSet<object> working = new();
    HashSet<object> wanted = new();

    // The keys of what is urgent and hasn't been decoded yet.
    HashSet<object> urgent = new();
    bool isDisposed;

    // Raises Decoded for what was decoded too soon after the last time.
    readonly TimeSpan gap;
    readonly Timer timer;
    readonly Stopwatch sinceRaised = new();
    bool isRaiseDue;

    // Raised, on another thread, when something has been decoded. A long script has hundreds of
    // things to decode, and laying it out again after each of them would keep the window from doing
    // anything else. So while there is more to do, this is only raised now and then, for all that
    // has been decoded since. It is never raised once Dispose has returned, so a handler must be
    // quick and mustn't wait for anything.
    public event Action Decoded;


    // CONSTRUCTOR
    // "mostWorkers" is how many things to decode at a time, or null for as many as suits the
    // computer. "gap" is the least time between raising Decoded twice while there is more to do, or
    // null for the usual one.
    //
    public ClipCache(int? mostWorkers = null, TimeSpan? gap = null) {
        this.mostWorkers = mostWorkers ?? DefaultWorkers;
        this.gap = gap ?? DefaultGap;
        timer = new Timer(_ => {
            lock(locker) {
                if(isRaiseDue) Raise();
            }
        });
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
            List<ClipSource> missing = sources.Where(source => !clips.ContainsKey(source.Key))
                                              .DistinctBy(source => source.Key).ToList();
            urgent = missing.Take(MostUrgent).Select(source => source.Key).ToHashSet();
            waiting = missing.Where(source => !working.Contains(source.Key)).ToList();
            StartWorkers();
        }
    }


    // TRY GET
    // "audio" is null if it has been decoded but can't be used.
    //
    public bool TryGet(object key, out ClipAudio audio) {
        lock(locker) return clips.TryGetValue(key, out audio);
    }

    public void Dispose() {
        lock(locker) {
            isDisposed = true;
            isRaiseDue = false;
            timer.Dispose();
            waiting.Clear();
            clips.Clear();
        }
    }


    // START WORKERS
    // This must be called with the lock held.
    //
    void StartWorkers() {
        while(waiting.Count > 0) {
            // What is urgent is always at the start of those that are waiting.
            ClipSource source = waiting[0];
            int others = working.Count(key => !urgent.Contains(key));
            bool canStart = urgent.Contains(source.Key)
                ? working.Count - others < Math.Min(UrgentWorkers, mostWorkers)
                : working.Count < mostWorkers && (urgent.Count == 0 || others < MostBesideUrgent);
            if(!canStart) break;
            waiting.RemoveAt(0);
            working.Add(source.Key);
            BackgroundWork.Run(() => Decode(source));
        }
    }


    // DECODE
    // Keeps the audio, unless it isn't wanted any more.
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
            bool wasUrgent = urgent.Remove(source.Key);
            StartWorkers();
            TimeSpan left = gap - sinceRaised.Elapsed;
            if(working.Count == 0 || !sinceRaised.IsRunning || left <= TimeSpan.Zero ||
               wasUrgent) {
                Raise();
            } else if(!isRaiseDue) {
                isRaiseDue = true;
                timer.Change(left, Timeout.InfiniteTimeSpan);
            }
        }
    }


    // RAISE
    // This must be called with the lock held.
    //
    void Raise() {
        isRaiseDue = false;
        sinceRaised.Restart();
        Decoded?.Invoke();
    }
}
