// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The notes that sound together while the pedal is held, in the Synthesize dialog.

using System;
using System.Collections.Generic;

// One thread can add notes to it while another takes its samples.
public class HeldNotes {
    readonly object locker = new();
    readonly List<HeldNote> notes = [];

    // Several notes together can be too loud, and the limiter needs to know the next step. All of
    // the volume takes ten seconds to come back, as held notes would waver if it were quicker.
    readonly Limiter limiter = new(recovery: 0.001f);
    readonly float[] next, one;
    bool isStarted, isOver;

    public int Channels { get; }
    public int Rate { get; }

    // How many samples Fill takes at a time, those of all the channels together.
    public int StepLength => next.Length;


    // CONSTRUCTOR
    // Starts with a note that has something to play already.
    //
    public HeldNotes(HeldNote first) {
        (Channels, Rate) = (first.Channels, first.Rate);
        next = new float[MixLayout.Step * Channels];
        one = new float[next.Length];
        notes.Add(first);
    }


    // ADD
    // Has another note sound along with the others, which has to have something to play already.
    // Returns false if all of the others have ended, or if its audio is of another kind, and it
    // needs new HeldNotes.
    //
    public bool Add(HeldNote note) {
        lock(locker) {
            if(isOver || note.Channels != Channels || note.Rate != Rate) return false;
            notes.Add(note);
            return true;
        }
    }


    // END
    // Has it take no more notes, as nothing plays them any longer.
    //
    public void End() {
        lock(locker) isOver = true;
    }


    // FILL
    // Puts the next step in "samples", from -1 to 1. Returns false if all the notes have ended.
    //
    public bool Fill(Span<float> samples) {
        lock(locker) {
            if(isOver) return false;
            if(!isStarted) {
                MixNext();
                limiter.Limit([], next, Channels);
                isStarted = true;
            }
            next.CopyTo(samples);
            MixNext();
            limiter.Limit(samples, next, Channels);
            isOver = notes.Count == 0;
            return true;
        }
    }

    void MixNext() {
        Array.Clear(next);
        notes.RemoveAll(note => {
            if(!note.Fill(one)) return true;
            for(int i = 0; i < next.Length; i++) next[i] += one[i];
            return false;
        });
    }
}
