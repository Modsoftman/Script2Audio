// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The sound and the clock of the dialog for tapping a rhythm. The clock says what is being heard,
// as the user taps along with that.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

// This one makes no sound, for when there is no device, and for the tests. Everything in both is
// for the GUI's thread.
public class TapClock: IDisposable {
    readonly Stopwatch time = Stopwatch.StartNew();
    double started;

    // How many seconds of what was started last have been heard.
    public virtual double Now => time.Elapsed.TotalSeconds - started;

    // As TapSound.Play.
    public virtual void Play(IEnumerable<(double Time, TickKind Kind)> ticks,
                             IEnumerable<(double Start, double End)> tones) {
        started = time.Elapsed.TotalSeconds;
    }

    // Ends what plays. The clock goes on.
    public virtual void Stop() { }

    // Has a tone sound until Unpress.
    public virtual void Press() { }

    public virtual void Unpress() { }

    public virtual void Dispose() { }
}

public sealed class TapPlayer: TapClock {
    // How much sound waits for the device, and how often this looks whether it needs more. A tap is
    // heard later by as much. The device takes 10 ms at once, so with that there were gaps.
    const double Ahead = 0.02, Step = 0.003;

    // The device takes several milliseconds at once, so how far it has got is only exact right
    // after that, when it is the furthest ahead of a clock that goes on evenly. That is looked for
    // in the last measurements, which is about a second of them.
    const int MostMeasured = 300;

    readonly object locker = new();
    readonly AudioOutput output;
    readonly TapSound sound = new(MixLayout.Rate);
    readonly Stopwatch time = Stopwatch.StartNew();
    readonly Queue<double> measured = new();
    bool isClosing, isLost;

    // Throws an IOException if there is no device to play it.
    public TapPlayer() {
        output = new AudioOutput(1, MixLayout.Rate);
        new Thread(Run) {
            IsBackground = true, Name = "Tap player", Priority = ThreadPriority.AboveNormal,
        }.Start();
    }

    public override double Now {
        get {
            lock(locker) {
                double ahead = double.NegativeInfinity;
                foreach(double difference in measured) ahead = Math.Max(ahead, difference);
                if(double.IsNegativeInfinity(ahead)) ahead = -Ahead;
                return time.Elapsed.TotalSeconds + ahead -
                       sound.Started / (double)MixLayout.Rate;
            }
        }
    }

    public override void Play(IEnumerable<(double Time, TickKind Kind)> ticks,
                              IEnumerable<(double Start, double End)> tones) {
        sound.Play(ticks, tones);
    }

    public override void Stop() => sound.Stop();

    public override void Press() => sound.Press();

    public override void Unpress() => sound.Unpress();

    public override void Dispose() {
        lock(locker) {
            isClosing = true;
            Monitor.Pulse(locker);
        }
    }

    void Run() {
        var samples = new float[(int)(0.002 * MixLayout.Rate)];
        bool isStarted = false;
        lock(locker) {
            while(!isClosing) {
                try {
                    while(!isLost && output.Queued < Ahead * MixLayout.Rate) {
                        sound.Fill(samples);
                        output.Add(samples);
                    }
                    if(!isStarted) output.Resume();
                    isStarted = true;
                    // Without a device, the clock goes on as it was.
                    if(!isLost) {
                        measured.Enqueue((double)output.Played / MixLayout.Rate -
                                         time.Elapsed.TotalSeconds);
                        if(measured.Count > MostMeasured) measured.Dequeue();
                    }
                } catch(IOException) {
                    isLost = true;
                }
                Monitor.Wait(locker, TimeSpan.FromSeconds(Step));
            }
            output.Dispose();
        }
    }
}
