// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Plays the mix of a script from any place in it. It makes the audio just ahead of what is heard,
// so that the mix can be replaced at any time by one with the latest changes.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

// Everything in this is for the GUI's thread. Another thread makes the audio.
public sealed class MixPlayer: IMixPlayer {
    internal const int Channels = 2;

    // How much audio to have ready. With less, it could run out while the computer is busy, and
    // with more, changes would take longer to be heard.
    const int Ahead = MixLayout.Rate / 5;

    // How long one mix takes to fade into another, and into silence at the start.
    const int Fade = MixLayout.Rate / 100;

    // What follows the mix, because the last of it can still be on its way to the speakers when the
    // device has taken it.
    const int Silence = MixLayout.Rate / 10;

    readonly object locker = new();

    // Whatever the output was given from some place on: where that is in the output, and the time
    // in the mix that it is, going by each mix that has replaced it since.
    readonly List<Stretch> stretches = new();

    AudioOutput output;
    MixRenderer renderer;

    // What is heard less and less as a new mix starts, or null for silence, how many samples of
    // each channel the fade has had, and whether all of the mix has been given to the output.
    MixRenderer last;
    int faded = Fade;
    bool isFinished;

    // What is left of the last piece of the mix that is fading out.
    ReadOnlyMemory<float> ending;

    // How many samples of each channel the output has been given since the last Play.
    long added;

    bool isPlaying, isClosing;
    Thread thread;

    // What went wrong in the other thread, to throw in the GUI's.
    IOException problem;

    sealed class Stretch {
        public long Start;
        public double Time;
        public readonly List<Func<double, double>> Changes = new();
    }

    public double Position {
        get {
            lock(locker) {
                ThrowProblem();
                return output is null ? 0 : FindTime(output.Played);
            }
        }
    }

    public bool HasEnded {
        get {
            lock(locker) {
                ThrowProblem();
                return isFinished && output.Queued == 0;
            }
        }
    }

    public void Play(MixLayout mix, double position) {
        lock(locker) {
            problem = null;
            output ??= new AudioOutput(Channels, MixLayout.Rate);
            output.Pause();
            output.Clear();
            stretches.Clear();
            StartStretch(new MixRenderer(mix, (long)(position * MixLayout.Rate), Channels), 0);
            (last, ending) = (null, default);
            Fill();
            output.Resume();
            isPlaying = true;
            if(thread is null) {
                thread = new Thread(Run) { IsBackground = true, Name = "Mix player" };
                thread.Start();
            }
            Monitor.Pulse(locker);
        }
    }

    public void Replace(MixLayout mix, Func<double, double> findTime) {
        lock(locker) {
            ThrowProblem();
            if(output is null) return;
            // What has been given to the output already is still heard, and this follows it.
            double time = FindTime(added);
            foreach(Stretch stretch in stretches) stretch.Changes.Add(findTime);
            (last, ending) = (isFinished ? null : renderer, default);
            StartStretch(new MixRenderer(mix, (long)(findTime(time) * MixLayout.Rate), Channels),
                         added);
            Monitor.Pulse(locker);
        }
    }

    public void Pause() {
        lock(locker) {
            isPlaying = false;
            output?.Pause();
        }
    }

    public void Close() {
        lock(locker) {
            isPlaying = false;
            isClosing = true;
            Monitor.Pulse(locker);
        }
        thread?.Join();
        thread = null;
        isClosing = isFinished = false;
        output?.Dispose();
        (output, renderer, last, problem) = (null, null, null, null);
    }

    void StartStretch(MixRenderer next, long start) {
        renderer = next;
        added = start;
        stretches.Add(new Stretch {
            Start = start, Time = (double)next.Position / MixLayout.Rate,
        });
        faded = 0;
        isFinished = false;
    }

    // Returns the time in the latest mix of what is at a place in the output.
    double FindTime(long place) {
        Stretch stretch = stretches.FindLast(s => s.Start <= place) ?? stretches[0];
        double time = stretch.Time + (double)(place - stretch.Start) / MixLayout.Rate;
        foreach(Func<double, double> change in stretch.Changes) time = change(time);
        return time;
    }

    void ThrowProblem() {
        if(problem is not null) throw new IOException(problem.Message, problem);
    }

    // Keeps the output supplied, until Close.
    void Run() {
        lock(locker) {
            while(!isClosing) {
                try {
                    if(isPlaying && problem is null) Fill();
                } catch(IOException ex) {
                    problem = ex;
                }
                // Others can use the lock during this.
                if(isPlaying) {
                    Monitor.Wait(locker, TimeSpan.FromMilliseconds(20));
                } else {
                    Monitor.Wait(locker);
                }
            }
        }
    }

    // Makes audio until there is enough. This must be called with the lock held.
    void Fill() {
        // What has been heard needn't be found again.
        long played = output.Played;
        while(stretches.Count > 1 && stretches[1].Start <= played) stretches.RemoveAt(0);

        long queued = output.Queued;
        while(!isFinished && queued < Ahead) {
            ReadOnlySpan<float> samples = renderer.Read();
            if(samples.IsEmpty) {
                samples = new float[Silence * Channels];
                isFinished = true;
            } else if(faded < Fade) {
                samples = FadeIn(samples);
            }
            output.Add(samples);
            if(isFinished) output.Finish();
            added += samples.Length / Channels;
            queued += samples.Length / Channels;
        }
    }

    // Returns the samples mixed with the last of what they replace.
    ReadOnlySpan<float> FadeIn(ReadOnlySpan<float> samples) {
        var mixed = samples.ToArray();
        int done = 0;
        while(done < mixed.Length && faded < Fade) {
            // The two needn't come in pieces of the same length.
            if(ending.Length == 0 && last is not null) {
                ending = last.Read().ToArray();
                if(ending.Length == 0) last = null;
            }
            int count = Math.Min(mixed.Length - done, (Fade - faded) * Channels);
            if(ending.Length > 0) count = Math.Min(count, ending.Length);
            for(int i = 0; i < count; i++) {
                float part = (float)(faded + i / Channels) / Fade;
                float old = ending.Length > 0 ? ending.Span[i] : 0;
                mixed[done + i] = mixed[done + i] * part + old * (1 - part);
            }
            if(ending.Length > 0) ending = ending[count..];
            done += count;
            faded += count / Channels;
        }
        if(faded >= Fade) (last, ending) = (null, default);
        return mixed;
    }
}
