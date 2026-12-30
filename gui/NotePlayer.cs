// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Plays notes while their keys or the pedal are held. Unlike QueuePlayer, it gives the output its
// samples only just before they are heard, so that a note stops as soon as its key is let go.

using System;
using System.IO;
using System.Threading;

// Everything in this is for the GUI's thread. Another thread gives the output its samples.
public sealed class NotePlayer: IDisposable {
    // How far ahead the samples are made, and how often it looks whether more are needed.
    const double Ahead = 0.08, Step = 0.01;

    readonly object locker = new();
    readonly HeldNotes notes;
    readonly AudioOutput output;
    bool isClosing, isClosed;

    // Throws an IOException if there is no device to play them.
    public NotePlayer(HeldNotes notes) {
        this.notes = notes;
        output = new AudioOutput(notes.Channels, notes.Rate);
        new Thread(Run) { IsBackground = true, Name = "Note player" }.Start();
    }

    // Stops them at once.
    public void Dispose() {
        lock(locker) {
            if(isClosing) return;
            isClosing = true;
            if(!isClosed) output.Pause();
            Monitor.Pulse(locker);
        }
    }

    void Run() {
        var samples = new float[notes.StepLength];
        lock(locker) {
            try {
                bool isOver = false, isStarted = false;
                while(!isClosing && !(isOver && output.Queued == 0)) {
                    while(!isOver && output.Queued < Ahead * notes.Rate) {
                        if(notes.Fill(samples)) {
                            output.Add(samples);
                        } else {
                            isOver = true;
                            output.Finish();
                        }
                    }
                    if(!isStarted) output.Resume();
                    isStarted = true;
                    Monitor.Wait(locker, TimeSpan.FromSeconds(Step));
                }
                // The device can still have the last of it, which closing it would cut off.
                if(!isClosing) Monitor.Wait(locker, TimeSpan.FromSeconds(0.1));
            } catch(IOException) {
                // The device is gone, so this is the end of the notes.
            }
            notes.End();
            output.Dispose();
            isClosed = true;
        }
    }
}
