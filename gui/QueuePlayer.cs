// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Plays the pieces of a sound one after another, without gaps or clicks, from its start.

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

// Everything in this is for the GUI's thread. Another thread gives the output its samples, and gets
// the sound ready first, which can take a while for a long one.
public sealed class QueuePlayer: IDisposable {
    readonly object locker = new();
    readonly Lazy<SoundQueue> queue;
    readonly AudioOutput output;
    readonly int channels, rate;
    bool isPaused, isFinished, isClosing;

    // How many samples of each channel the output has been given.
    long place;

    // Whether the device has been closed.
    bool isClosed;

    // What went wrong in the other thread, to throw in the GUI's.
    Exception problem;

    // Starts playing "queue", on a device with "channels" channels and "rate" samples a second of
    // each. That has to be its own rate, and at least as many channels as it has. Throws an
    // IOException if there is no device to play it.
    public QueuePlayer(Lazy<SoundQueue> queue, int channels, int rate) {
        this.queue = queue;
        this.channels = channels;
        this.rate = rate;
        output = new AudioOutput(channels, rate);
        new Thread(Run) { IsBackground = true, Name = "Sample player" }.Start();
    }

    // Whether everything has been played. A sound that repeats until it is stopped never has.
    // Throws an IOException if it can't be played after all.
    public bool HasEnded {
        get {
            lock(locker) {
                if(problem is not null) throw new IOException(problem.Message, problem);
                return isFinished && output.Queued == 0;
            }
        }
    }

    // How many seconds have been played, with every repeat.
    public double Position {
        get {
            lock(locker) return (double)output.Played / rate;
        }
    }

    public void Pause() {
        lock(locker) {
            isPaused = true;
            output.Pause();
        }
    }

    public void Resume() {
        lock(locker) {
            isPaused = false;
            output.Resume();
            Monitor.Pulse(locker);
        }
    }

    // Stops it at once. The other thread may still be getting the sound ready, so this doesn't wait
    // for that, and it is what closes the device.
    public void Dispose() {
        lock(locker) {
            if(isClosing) return;
            isClosing = true;
            if(!isClosed) output.Pause();
            Monitor.Pulse(locker);
        }
    }

    void Run() {
        Exception failure = null;
        SoundQueue sound = null;
        try {
            sound = queue.Value;
        } catch(Exception ex) {
            // Whatever is wrong with the file, the GUI has to say so.
            failure = ex;
        }
        lock(locker) {
            try {
                if(failure is not null) throw new IOException(failure.Message, failure);
                if(!isPaused && !isClosing) output.Resume();
                foreach(SoundPiece piece in sound.Pieces) Add(piece, sound);
                if(!isClosing) output.Finish();
                isFinished = true;
            } catch(IOException ex) {
                problem = ex;
            }
            while(!isClosing) Monitor.Wait(locker);
            output.Dispose();
            isClosed = true;
        }
    }

    // Gives the output all the samples of "piece", which is the next of "sound", as it needs them.
    // This must be called with the lock held, and lets others use it while it waits.
    void Add(SoundPiece piece, SoundQueue sound) {
        int count = sound.Format.Channels;
        // A fifth of a second, in pieces of a twentieth.
        int ahead = rate / 5, size = rate / 20;
        var samples = new float[size * channels];
        for(int time = 0; piece.Times is null || time < piece.Times; time++) {
            int length = piece.Samples.Length / sizeof(short) / count;
            for(int start = 0; start < length; start += size) {
                while(!isClosing && (isPaused || output.Queued >= ahead)) {
                    Monitor.Wait(locker, TimeSpan.FromMilliseconds(20));
                }
                if(isClosing) return;
                ReadOnlySpan<short> source = MemoryMarshal.Cast<byte, short>(piece.Samples);
                int frames = Math.Min(size, length - start);
                for(int i = 0; i < frames * channels; i++) {
                    // One channel is heard on both sides.
                    int channel = Math.Min(i % channels, count - 1);
                    samples[i] = source[(start + i / channels) * count + channel] / 32768f;
                }
                if(sound.Ramp is Ramp ramp) {
                    for(int i = 0; i < frames * channels; i++) {
                        samples[i] *= ramp.At(place + i / channels) ?? 1;
                    }
                }
                output.Add(samples.AsSpan(0, frames * channels));
                place += frames;
            }
        }
    }
}
