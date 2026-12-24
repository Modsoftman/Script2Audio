// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Keeps the sounds that were played or trimmed last, decoded, as decoding a long one takes seconds.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NAudio.Wave;


// DECODED SOUND
// The whole of a sound file, before any trimming. Samples are its 16-bit samples, in Format.
// Seconds is how long it is, and Padding how many of those at each end are only silence that an
// encoder added, which is never played. It never changes, so any thread can use it.
//
public class DecodedSound {
    internal byte[] Samples { get; }
    public WaveFormat Format { get; }
    public double Seconds { get; }
    public (double Start, double End) Padding { get; }
    public Waveform Waveform { get; }


    // CONSTRUCTOR
    // The parameters are the properties with the same names. "samples" must have the same number of
    // samples for each channel.
    //
    internal DecodedSound(byte[] samples, WaveFormat format, double seconds,
                          (double Start, double End) padding) {
        Samples = samples;
        Format = format;
        Seconds = seconds;
        Padding = padding;
        Waveform = new Waveform(this);
    }
}


// SOUND CACHE
// Decodes each sound file once, until the file changes or too many others have been used since. It
// can be used from any thread.
//
public class SoundCache {
    // The samples of a stereo sound of 20 minutes are about 200 MB.
    const long DefaultBytes = 400_000_000;

    // A file as it was when it was decoded, and the sound in it, which is decoded when it is first
    // needed. A recipe has no time or size, but is other audio if it loops.
    record Entry(string Path, bool Loop, DateTime Changed, long Size, Lazy<DecodedSound> Sound);

    readonly object locker = new();
    readonly long mostBytes;

    // The one that was used last is at the end.
    readonly List<Entry> entries = new();


    // CONSTRUCTOR
    // Keeps up to "mostBytes" of samples, and always the sound that was used last, however long it
    // is.
    //
    public SoundCache(long mostBytes = DefaultBytes) {
        this.mostBytes = mostBytes;
    }


    // GET
    // Returns the sound in the file at "path", or what the recipe there makes, to be repeated if
    // "loop" is true. If another thread is already decoding it, this waits for that. Throws if
    // there is no such file, it can't be read, or it isn't one that can be used, or if the recipe
    // has a mistake. Also throws if "cancel" is cancelled, which stops what is made from a recipe.
    //
    public DecodedSound Get(string path, bool loop = false, CancellationToken cancel = default) {
        (DateTime changed, long size) = (default, 0);
        if(SynthRecipe.IsRecipe(path)) {
            _ = SynthRecipe.Parse(path);
        } else {
            var file = new FileInfo(path);
            if(!file.Exists) throw new InvalidDataException($"There is no file '{path}'.");
            (changed, size) = (file.LastWriteTimeUtc, file.Length);
            loop = false;
        }
        Entry entry;
        lock(locker) {
            entry = entries.Find(e => e.Path == path && e.Loop == loop && e.Changed == changed &&
                                      e.Size == size) ??
                    new Entry(path, loop, changed, size,
                              new Lazy<DecodedSound>(
                                  () => SoundSampler.Decode(path, loop, cancel)));
            entries.RemoveAll(e => e.Path == path && e.Loop == loop);
            entries.Add(entry);
        }
        try {
            return entry.Sound.Value;
        } catch(OperationCanceledException) when(!cancel.IsCancellationRequested) {
            // Another thread was making it, and only that one doesn't want it any more.
            lock(locker) entries.Remove(entry);
            return Get(path, loop, cancel);
        } catch {
            // The file may only be in use by another app for a moment.
            lock(locker) entries.Remove(entry);
            throw;
        } finally {
            RemoveOldest();
        }
    }


    // REMOVE OLDEST
    // Forgets the sounds that were used longest ago, as far as there isn't room for them.
    //
    void RemoveOldest() {
        lock(locker) {
            while(entries.Count > 1 && entries.Sum(Measure) > mostBytes) entries.RemoveAt(0);
        }

        static long Measure(Entry entry) {
            return entry.Sound.IsValueCreated ? entry.Sound.Value.Samples.Length : 0;
        }
    }
}
