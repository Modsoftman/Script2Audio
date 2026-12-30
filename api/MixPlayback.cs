// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Plays the mix of a script while keeping track of where in the script it is. The script can be
// edited at the same time: a change is heard as soon as it is in the mix, and this pauses at
// anything that can't be played.

using System;
using System.Collections.Generic;


// MIX PLAYER
// What makes the sound. The GUI has one, as that takes more than this library can use, and the
// tests have another.
//
public interface IMixPlayer {
    // How far it has got, in seconds from the start of the mix, and whether that is the end.
    double Position { get; }
    bool HasEnded { get; }


    // PLAY
    // Plays from "position", in seconds, in place of anything that is playing. Throws if it can't
    // be played.
    //
    void Play(MixLayout mix, double position);


    // REPLACE
    // Goes on with this mix instead of the one that is playing, without a gap. "findTime" returns
    // where a time in the last mix is in the new one, both in seconds. It can be called on any
    // thread. Throws if it can't be played.
    //
    void Replace(MixLayout mix, Func<double, double> findTime);


    // PAUSE
    // Falls silent, if it is playing. Throws if it can't.
    //
    void Pause();


    // CLOSE
    // Stops, and lets go of whatever it plays with.
    //
    void Close();
}


// PLAYBACK STATE
// Whether it is making sound. Paused means that it remembers where it had got to, and Stopped that
// it doesn't.
//
public enum PlaybackState { Stopped, Playing, Paused }


// MIX PLAYBACK
// What the transport buttons control. Something has to call Update often while it is playing.
//
public class MixPlayback {
    // How far into an entry it has to be for FindBack to go to the start of that, and not to the
    // one before, in seconds. This is also how long after going back another press goes further
    // back, whatever has started since, so that there is as much time for that in a short entry.
    public const double BackSeconds = 1;

    readonly IMixPlayer player;

    // Where FindBack last went, until it plays from somewhere else.
    ScriptEntry wentBackTo;

    // Where Pause was called, which is in Entry, or null if Entry is to be played from its start.
    double? pausedAt;

    public PlaybackState State { get; private set; }

    // The mix to play, or null if there is none.
    public ScriptMix Mix { get; private set; }

    // Whether it is silent until Entry has been prepared. It counts as playing.
    public bool IsWaiting { get; private set; }

    // The entry that is playing, or that it is paused at, or null.
    public ScriptEntry Entry { get; private set; }

    // Whether Entry is played again and again, rather than what follows it.
    public bool IsLooping { get; private set; }

    // The cues whose sounds can be heard.
    public IReadOnlyList<ScriptEntry> Sounds { get; private set; } = [];

    // Where in Mix, in seconds, Sounds was last found, whether it is playing or paused.
    public double Time { get; private set; }

    public MixPlayback(IMixPlayer player) {
        this.player = player;
    }


    // LOAD
    // Uses a mix of the same script from now on, after a change, or after more of it has been
    // prepared. If it is playing, it goes on from the same place in the entry that it had got to,
    // or pauses if that can't be played any more. If "mix" is null, there is nothing to play.
    // Throws if it can't be played.
    //
    public void Load(ScriptMix mix) {
        ScriptMix last = Mix;
        if(mix == last) return;
        if(mix is null || State == PlaybackState.Stopped) {
            if(mix is null) Stop();
            Mix = mix;
            return;
        }
        if(State == PlaybackState.Paused) {
            Mix = mix;
            if(pausedAt is double paused) {
                pausedAt = mix.IsReady(Entry) ? last.FindTime(paused, mix) : null;
            }
            FindSounds(pausedAt);
            return;
        }
        if(IsWaiting) {
            Mix = mix;
            Reach(Entry);
            return;
        }

        // It can have gone into another entry since the last time.
        double time = player.Position;
        if(!IsLooping) Entry = last.Follow(Entry, time).Entry;
        Mix = mix;
        if(!mix.IsReady(Entry)) {
            Reach(Entry);
            return;
        }
        if(!mix.Layout.SoundsLike(last.Layout)) {
            player.Replace(mix.Layout, t => last.FindTime(t, mix));
        }
        FindSounds(last.FindTime(time, mix));
    }


    // PLAY
    // Plays from "chosen", the entry that the writer has gone to. If it was paused in that entry,
    // it goes on from the same place. If "chosen" is null, it goes on from wherever it was paused,
    // or starts from the beginning. Entries that can't be played are skipped. Returns false if
    // nothing after that can be played. Throws if the player can't play.
    //
    public bool Play(ScriptEntry chosen) {
        if(Mix is null) return false;
        ScriptEntry next = Mix.FindNext(chosen ?? Entry);
        if(next is null) return false;
        // After skipping to the very end, there is nothing to go on with.
        if(next == Entry && pausedAt is double time && Mix.IsReady(next) &&
           time < Mix.Layout.Seconds) {
            PlayFrom(next, time);
        } else {
            Reach(next);
        }
        return true;
    }


    // FIND PAUSE
    // Returns where in Mix, in seconds, Play would go on from, or null if that would be the start
    // of an entry.
    //
    public double? FindPause(ScriptEntry chosen) {
        return Mix?.FindNext(chosen ?? Entry) == Entry ? pausedAt : null;
    }


    // PLAY FROM
    // "position" is a place in the mix, in seconds, which is in the entry. Throws if the player
    // can't play.
    //
    void PlayFrom(ScriptEntry entry, double position) {
        player.Play(Mix.Layout, position);
        if(entry != wentBackTo) wentBackTo = null;
        pausedAt = null;
        IsWaiting = false;
        (State, Entry) = (PlaybackState.Playing, entry);
        FindSounds(position);
    }


    // REACH
    // Plays the entry from its start, or waits for it if it is being prepared, or pauses there if
    // it can't be played. Throws if the player can't.
    //
    void Reach(ScriptEntry entry) {
        MixState? state = Mix.StateOf(entry);
        if(state == MixState.Ready) {
            PlayFrom(entry, Mix.StartOf(entry));
            return;
        }
        player.Pause();
        pausedAt = null;
        IsWaiting = state == MixState.Preparing;
        State = IsWaiting ? PlaybackState.Playing : PlaybackState.Paused;
        (Entry, Sounds) = (entry, []);
    }


    // GO TO
    // If it is playing, goes to the start of the entry and plays from there, or pauses where it is
    // if the entry can't be played. If it is paused in the entry, it will go on from the start of
    // that. Throws if it can't.
    //
    public void GoTo(ScriptEntry entry) {
        if(State != PlaybackState.Playing) {
            if(entry == Entry) pausedAt = null;
            return;
        }
        if(Mix.StateOf(entry) is MixState.Ready or MixState.Preparing) {
            Reach(entry);
        } else {
            Pause();
        }
    }


    // FIND BACK
    // Returns the entry to go back to from where it is, for GoTo: the start of the one that it is
    // in, or the one before if it has only just started, so that each press goes further back.
    // "parts" are the entries to go through, and "chosen" is the one that the writer is in, which
    // counts unless it is playing. While it plays, this passes over anything that it would go
    // straight on from, such as a sound under what follows, or it would never get past that.
    // Throws if it is playing and can't go on.
    //
    public ScriptEntry FindBack(IReadOnlyList<ScriptEntry> parts, ScriptEntry chosen) {
        List<ScriptEntry> before = [..parts];
        ScriptEntry entry = chosen;
        if(State != PlaybackState.Playing) {
            bool isInside = entry == Entry && pausedAt is double paused &&
                            IsWellInto(entry, paused);
            int place = before.IndexOf(entry);
            return isInside ? entry : before[Math.Max(0, place - 1)];
        }

        entry = Entry;
        if(!IsWaiting) {
            double time = player.Position;
            // It can have gone into another entry since the last time.
            if(!IsLooping) entry = Mix.Follow(Entry, time).Entry;
            double since = Mix.IsReady(wentBackTo) ? time - Mix.StartOf(wentBackTo) : -1;
            if(since is >= 0 and <= BackSeconds) {
                entry = wentBackTo;
            } else if(IsWellInto(entry, time)) {
                return wentBackTo = entry;
            }
        }
        int last = before.IndexOf(entry) - 1;
        while(last >= 0 && !CanStayAt(before[last])) last--;
        return wentBackTo = last >= 0 ? before[last] : entry;
    }

    bool IsWellInto(ScriptEntry entry, double time) {
        if(!Mix.IsReady(entry)) return false;
        return time - Mix.StartOf(entry) > BackSeconds;
    }

    // Whether it would be in the entry, and not in a later one, after going there.
    bool CanStayAt(ScriptEntry entry) {
        return Mix.StateOf(entry) is not null && !Mix.TakesNoTime(entry) &&
               Mix.Follow(entry, Mix.StartOf(entry)).Entry == entry;
    }


    // SKIP
    // Goes that many seconds on in the mix, or back if it is negative, into whichever entry is
    // there. If it isn't playing, it goes on from wherever Play would have, and stays paused. That
    // is what "chosen" is for, as in Play. It goes no further than the start and the end of the
    // mix, and never waits for anything that isn't in that. Throws if the player can't play.
    //
    public void Skip(double seconds, ScriptEntry chosen) {
        bool isPlaying = State == PlaybackState.Playing;
        ScriptEntry from = isPlaying ? Entry : Mix?.FindNext(chosen ?? Entry);
        if(from is null) return;
        double time = !isPlaying ? FindPause(chosen) ?? Mix.StartOf(from)
                    : IsWaiting ? Mix.StartOf(from) : player.Position;
        time = Math.Clamp(time + seconds, 0, Mix.Layout.Seconds);
        if(Mix.EntryAt(time) is not ScriptEntry entry) return;
        if(isPlaying) {
            PlayFrom(entry, time);
            return;
        }
        (State, Entry, pausedAt) = (PlaybackState.Paused, entry, time);
        FindSounds(time);
    }


    // SET LOOPING
    // This can be set at any time. Throws if it is playing and can't go on.
    //
    public void SetLooping(bool isLooping) {
        // It can have gone into another entry since the last time, and that is the one to repeat.
        Update();
        IsLooping = isLooping;
    }


    // PAUSE
    // Holds it where it is. Throws if it can't.
    //
    public void Pause() {
        // It can have gone into another entry since the last time.
        Update();
        if(State != PlaybackState.Playing) return;
        player.Pause();
        pausedAt = IsWaiting ? null : player.Position;
        IsWaiting = false;
        State = PlaybackState.Paused;
    }


    // STOP
    // Stops it, and forgets where it had got to.
    //
    public void Stop() {
        player.Close();
        pausedAt = null;
        IsWaiting = false;
        wentBackTo = null;
        (State, Entry, Sounds) = (PlaybackState.Stopped, null, []);
    }


    // UPDATE
    // Finds out where it has got to, and waits, pauses or stops if it has to. Throws if it can't be
    // played any more.
    //
    public void Update() {
        // Load is what ends a wait.
        if(State != PlaybackState.Playing || IsWaiting) return;
        // The mix can end a moment before the last entry should. Something that can't be played may
        // come after that, so it still has to be followed.
        bool hasEnded = player.HasEnded;
        double time = hasEnded ? double.PositiveInfinity : player.Position;

        // An entry that takes no time can't be repeated, so that goes on to one that can.
        if(IsLooping && Mix.IsReady(Entry) && !Mix.TakesNoTime(Entry)) {
            if(time >= Mix.EndOf(Entry)) {
                PlayFrom(Entry, Mix.StartOf(Entry));
            } else {
                FindSounds(time);
            }
            return;
        }

        MixStep step = Mix.Follow(Entry, time);
        if(step.Action != MixAction.GoOn) {
            Reach(step.Entry);
        } else if(hasEnded) {
            Stop();
        } else {
            Entry = step.Entry;
            FindSounds(time);
        }
    }


    // FIND SOUNDS
    // Sets Sounds, and Time with it. There are none if "time" is null.
    //
    void FindSounds(double? time) {
        Time = time ?? 0;
        Sounds = time is double at ? Mix.SoundsAt(at) : [];
    }
}
