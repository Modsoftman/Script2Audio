// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Plays a note while its key is held. Unlike QueuePlayer, it gives the output its samples only just
// before they are heard, so that the note stops as soon as the key is let go.

using System;
using System.IO;
using System.Threading;

// Everything in this is for the GUI's thread. Another thread gives the output its samples.
public sealed class NotePlayer: IDisposable {
    // How far ahead the samples are made, and how many at a time.
    const double Ahead = 0.08, Step = 0.01;

    readonly object locker = new();
    readonly HeldNote note;
    readonly AudioOutput output;
    bool isClosing, isClosed;

    // The note has to have something to play already. Throws an IOException if there is no device
    // to play it.
    public NotePlayer(HeldNote note) {
        this.note = note;
        output = new AudioOutput(note.Channels, note.Rate);
        new Thread(Run) { IsBackground = true, Name = "Note player" }.Start();
    }

    // Stops it at once.
    public void Dispose() {
        lock(locker) {
            if(isClosing) return;
            isClosing = true;
            if(!isClosed) output.Pause();
            Monitor.Pulse(locker);
        }
    }

    void Run() {
        var samples = new float[(int)(Step * note.Rate) * note.Channels];
        lock(locker) {
            try {
                bool isOver = false, isStarted = false;
                while(!isClosing && !(isOver && output.Queued == 0)) {
                    while(!isOver && output.Queued < Ahead * note.Rate) {
                        if(note.Fill(samples)) {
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
                // The device is gone, so this is the end of the note.
            }
            output.Dispose();
            isClosed = true;
        }
    }
}
