// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Keeps the sounds that were played or trimmed last, decoded, as decoding a long one takes seconds.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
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
    public Waveform Waveform => waveform.Value;

    // Whether it took so long to synthesize that it is worth a file.
    public bool IsSlow { get; init; }

    // The mix has no use for it.
    readonly Lazy<Waveform> waveform;


    // CONSTRUCTOR
    // There must be the same number of samples for each channel.
    //
    internal DecodedSound(byte[] samples, WaveFormat format, double seconds,
                          (double Start, double End) padding) {
        Samples = samples;
        Format = format;
        Seconds = seconds;
        Padding = padding;
        waveform = new Lazy<Waveform>(() => new Waveform(this));
    }
}


// SOUND CACHE
// Decodes each sound file once, until the file changes or too many others have been used since, and
// makes each recipe once, unless there is a file of it in its SynthStore. It can be used from any
// thread.
//
public class SoundCache {
    // The samples of a stereo sound of 20 minutes are about 200 MB.
    const long DefaultBytes = 400_000_000;

    // The same for what GetToPlay returns.
    const long MostPreparedBytes = 200_000_000;

    // How long a recipe has to take before it is worth a file. Music takes seconds, and reading it
    // about a tenth of one. Nearly all of the short sounds take less than this.
    static readonly TimeSpan Slow = TimeSpan.FromSeconds(0.25);

    // A file as it was when it was decoded, and the sound in it, which is decoded when it is first
    // needed. A recipe has no time or size, but is other audio if it loops.
    record Entry(string Path, bool Loop, DateTime Changed, long Size, Lazy<DecodedSound> Sound);

    // What GetToPlay made of a sound. This goes by the very object that Get returned, which is
    // another one once a file has changed or a recipe was forgotten, so it is never out of date.
    record Prepared(DecodedSound Sound, SoundSample Sample, byte[] Audio);

    readonly object locker = new();
    readonly long mostBytes;
    readonly SynthStore store;

    // The one that was used last is at the end.
    readonly List<Entry> entries = new();
    readonly List<Prepared> prepared = new();

    // When Forget was last called for each recipe.
    readonly Dictionary<string, DateTime> forgotten = new();


    // CONSTRUCTOR
    // Keeps up to "mostBytes" of samples, and always the sound that was used last, however long it
    // is. "store" has the recipes that were kept before, and can be null.
    //
    public SoundCache(long mostBytes = DefaultBytes, SynthStore store = null) {
        this.mostBytes = mostBytes;
        this.store = store;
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
            // The two ways of reading a script keep different blanks in it.
            path = SynthRecipe.JoinWords(path);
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
                              new Lazy<DecodedSound>(() => Load(path, loop, cancel)));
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


    // GET TO PLAY
    // Returns what SoundSampler.LoadToPlay makes of the sound that the sample plays, which nobody
    // may change. Another tempo takes a long sound up to a second, and several in a debug build, so
    // the last ones are kept too, for going back and forth between sounds. Throws as Get and
    // LoadToPlay do.
    //
    public byte[] GetToPlay(SoundSample sample) {
        DecodedSound sound = Get(sample.Path, sample.Loop);
        // These are up to the player.
        SoundSample heard = sample with { Seconds = null, RampStart = 0, RampEnd = 0 };
        lock(locker) {
            if(Find() is Prepared kept) {
                prepared.Remove(kept);
                prepared.Add(kept);
                return kept.Audio;
            }
        }
        byte[] audio = SoundSampler.LoadToPlay(sound, sample);
        lock(locker) {
            // Another thread can have made it in the meantime.
            if(Find() is Prepared other) return other.Audio;
            prepared.Add(new Prepared(sound, heard, audio));
            while(prepared.Count > 1 && prepared.Sum(p => (long)p.Audio.Length) >
                                        MostPreparedBytes) {
                prepared.RemoveAt(0);
            }
        }
        return audio;

        Prepared Find() => prepared.Find(p => p.Sound == sound && p.Sample == heard);
    }


    // LOAD
    // Reads a file, or makes a recipe if the store hasn't got it.
    //
    DecodedSound Load(string path, bool loop, CancellationToken cancel) {
        if(!SynthRecipe.IsRecipe(path)) return SoundSampler.Decode(path, loop, cancel);
        // It was slow, or somebody wanted it kept anyway.
        if(store?.TryRead(path, loop) is byte[] kept) {
            return SoundSampler.DecodeWav(kept, isSlow: true);
        }
        var watch = Stopwatch.StartNew();
        byte[] made = SoundSampler.ReadSound(path, loop, cancel);
        return SoundSampler.DecodeWav(made, isSlow: watch.Elapsed >= Slow);
    }


    // KEEP
    // Puts the sounds of the recipes in the store, as far as they have been made and were slow, or
    // the quick ones too if "all" is true.
    //
    public void Keep(IEnumerable<string> recipes, bool all = false) {
        if(store is null) return;
        HashSet<string> wanted = recipes.Select(SynthRecipe.JoinWords).ToHashSet();
        List<Entry> ready;
        lock(locker) {
            ready = entries.Where(e => wanted.Contains(e.Path) && e.Sound.IsValueCreated &&
                                       (all || e.Sound.Value.IsSlow)).ToList();
        }
        Parallel.ForEach(ready, entry => store.Write(
            entry.Path, entry.Loop,
            MemoryMarshal.Cast<byte, short>(entry.Sound.Value.Samples.AsSpan())));
    }


    // FORGET
    // Has the recipe made again the next time, from nothing that was kept in memory or in the
    // store, so that it is right even if that wasn't.
    //
    public void Forget(string recipe) {
        recipe = SynthRecipe.JoinWords(recipe);
        store?.Renew(recipe);
        lock(locker) {
            entries.RemoveAll(entry => entry.Path == recipe);
            forgotten[recipe] = DateTime.UtcNow;
        }
    }


    // FIND FORGOTTEN
    // Returns when Forget was last called for the recipe, or the default if it never was. Whatever
    // keeps audio that came from here has to make it again once this is different.
    //
    public DateTime FindForgotten(string recipe) {
        lock(locker) return forgotten.GetValueOrDefault(SynthRecipe.JoinWords(recipe));
    }


    // REMOVE OLDEST
    // Forgets the sounds that were used longest ago, as far as there isn't room for them, and what
    // was made of any that are gone, which would keep them in memory.
    //
    void RemoveOldest() {
        lock(locker) {
            while(entries.Count > 1 && entries.Sum(Measure) > mostBytes) entries.RemoveAt(0);
            prepared.RemoveAll(p => !entries.Exists(
                e => e.Sound.IsValueCreated && e.Sound.Value == p.Sound));
        }

        static long Measure(Entry entry) {
            return entry.Sound.IsValueCreated ? entry.Sound.Value.Samples.Length : 0;
        }
    }
}
