// SPDX-License-Identifier: MIT
//
// Plays the audio of a script while keeping track of where in the script it is. The script can be
// edited at the same time: what hasn't changed still plays, and this pauses at anything that has.

using System;
using System.Collections.Generic;


// MIX PLAYER
// What makes the sound. The GUI has one, as that takes more than this library can use, and the
// tests have another.
//
public interface IMixPlayer {
    // How far it has got, in seconds from the start of the file, and whether that is the end.
    double Position { get; }
    bool HasEnded { get; }


    // PLAY
    // Plays the MP3 file at "path" from "position", in seconds, in place of anything that is
    // playing. Throws if it can't be played.
    //
    void Play(string path, double position);


    // PAUSE
    // Falls silent, if it is playing. Throws if it can't.
    //
    void Pause();


    // CLOSE
    // Stops, and lets go of the file, so that it can be deleted.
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
    readonly IMixPlayer player;

    // Where Pause was called, which is in Entry, or null if Entry is to be played from its start.
    double? pausedAt;

    public PlaybackState State { get; private set; }

    // The mix to play, or null if there is none.
    public GeneratedMix Mix { get; private set; }

    // The entry that is playing, or that it is paused at, or null.
    public ScriptEntry Entry { get; private set; }

    // Whether Entry is played again and again, rather than what follows it.
    public bool IsLooping { get; private set; }

    // The cues whose sounds can be heard.
    public IReadOnlyList<ScriptEntry> Sounds { get; private set; } = [];


    // CONSTRUCTOR
    // Plays with "player".
    //
    public MixPlayback(IMixPlayer player) {
        this.player = player;
    }


    // LOAD
    // Uses "mix" from now on. If it was playing or paused, it is then paused at the start of the
    // same entry, so that a writer who generates the audio again can go on from there. If "mix" is
    // null, there is nothing to play.
    //
    public void Load(GeneratedMix mix) {
        player.Close();
        Mix = mix;
        pausedAt = null;
        Sounds = [];
        if(mix is null) Entry = null;
        State = Entry is null ? PlaybackState.Stopped : PlaybackState.Paused;
    }


    // PLAY
    // Plays from "chosen", the entry that the writer has gone to. If it was paused in that entry,
    // it goes on from the same place. If "chosen" is null, it goes on from wherever it was paused,
    // or starts from the beginning. Entries that have changed are skipped. Returns false if nothing
    // after that can be played. Throws if the file can't be.
    //
    public bool Play(ScriptEntry chosen) {
        if(Mix is null) return false;
        ScriptEntry next = Mix.FindNext(chosen ?? Entry);
        if(next is null) return false;
        PlayFrom(next, next == Entry && pausedAt is double time ? time : Mix.StartOf(next));
        return true;
    }


    // PLAY FROM
    // Plays from "position", in seconds, which is in "entry". Throws if the file can't be played.
    //
    void PlayFrom(ScriptEntry entry, double position) {
        player.Play(Mix.AudioPath, position);
        pausedAt = null;
        (State, Entry, Sounds) = (PlaybackState.Playing, entry, Mix.SoundsAt(position));
    }


    // GO TO
    // If it is playing, goes to the start of "entry" and plays from there, or pauses where it is if
    // "entry" isn't in the mix as it is now. If it is paused in "entry", it will go on from the
    // start of that. Throws if it can't.
    //
    public void GoTo(ScriptEntry entry) {
        if(State != PlaybackState.Playing) {
            if(entry == Entry) pausedAt = null;
            return;
        }
        if(Mix.IsUpToDate(entry)) {
            PlayFrom(entry, Mix.StartOf(entry));
        } else {
            Pause();
        }
    }


    // SET LOOPING
    // Sets IsLooping, which can be at any time. Throws if it is playing and can't go on.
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
        pausedAt = player.Position;
        State = PlaybackState.Paused;
    }


    // STOP
    // Stops it, and forgets where it had got to.
    //
    public void Stop() {
        player.Close();
        pausedAt = null;
        (State, Entry, Sounds) = (PlaybackState.Stopped, null, []);
    }


    // UPDATE
    // Finds out where it has got to, and goes to another place, pauses or stops if it has to.
    // Throws if the file can't be played any more.
    //
    public void Update() {
        if(State != PlaybackState.Playing) return;
        // The file can end a moment before the last entry should. Something may have been added
        // after that, so it still has to be followed.
        bool hasEnded = player.HasEnded;
        double time = hasEnded ? double.PositiveInfinity : player.Position;

        // An entry that takes no time can't be repeated, so that goes on to one that can.
        if(IsLooping && Mix.IsUpToDate(Entry) && Mix.EndOf(Entry) > Mix.StartOf(Entry)) {
            if(time >= Mix.EndOf(Entry)) {
                PlayFrom(Entry, Mix.StartOf(Entry));
            } else {
                Sounds = Mix.SoundsAt(time);
            }
            return;
        }

        MixStep step = Mix.Follow(Entry, time);
        switch(step.Action) {
        case MixAction.GoOn when hasEnded:
            Stop();
            break;
        case MixAction.GoOn:
            (Entry, Sounds) = (step.Entry, Mix.SoundsAt(time));
            break;
        case MixAction.Jump:
            PlayFrom(step.Entry, Mix.StartOf(step.Entry));
            break;
        case MixAction.Pause:
            player.Pause();
            (State, Entry, Sounds) = (PlaybackState.Paused, step.Entry, []);
            break;
        case MixAction.Finish:
            Stop();
            break;
        }
    }
}
