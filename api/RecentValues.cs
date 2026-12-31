// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Remembers what was worked out lately, for what the GUI asks about the whole script after every
// letter that is typed, although hardly any of it has changed.

using System.Collections.Generic;


// RECENT VALUES
// Values by what they were made from, which has to be all that they depend on. "most" is how much
// room there is in each half, in whatever unit Add is given. The older half goes once the newer
// one is full, except for what has been asked for again since. This can be used from any thread.
//
class RecentValues<TKey, TValue>(long most) {
    readonly object locker = new();
    Dictionary<TKey, (TValue Value, int Size)> newer = new(), older = new();
    long size;

    public bool TryGet(TKey key, out TValue value) {
        lock(locker) {
            bool isKnown = newer.TryGetValue(key, out (TValue Value, int Size) found);
            if(!isKnown && older.TryGetValue(key, out found)) {
                isKnown = true;
                Put(key, found.Value, found.Size);
            }
            value = found.Value;
            return isKnown;
        }
    }

    public void Add(TKey key, TValue value, int size) {
        lock(locker) Put(key, value, size);
    }

    // This must be called with the lock held.
    void Put(TKey key, TValue value, int size) {
        if(this.size > most) (older, newer, this.size) = (newer, new(), 0);
        if(newer.TryAdd(key, (value, size))) this.size += size;
    }
}
