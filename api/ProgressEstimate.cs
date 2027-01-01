// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Works out how long something that takes a while still needs, and says so in words.

using System;


// PROGRESS ESTIMATE
// Follows work that goes on at a steady speed, from its first report. It can be used on any thread,
// but only on one at a time.
//
public class ProgressEstimate {
    // The time left isn't known until this long after the start, as it is only a wild guess before.
    static readonly TimeSpan Settling = TimeSpan.FromSeconds(2);

    // Neither text changes more often than this.
    static readonly TimeSpan Pause = TimeSpan.FromSeconds(0.25);

    readonly TimeProvider clock;
    long? start;
    TimeSpan described;

    // How much is done, such as "42%", and how long the rest takes, such as "About 3 minutes left",
    // which is empty while that isn't known.
    public string Percent { get; private set; } = "0%";
    public string TimeLeft { get; private set; } = "";


    // CONSTRUCTOR
    // "clock" is the system's if it is null.
    //
    public ProgressEstimate(TimeProvider clock = null) {
        this.clock = clock ?? TimeProvider.System;
    }


    // REPORT
    // "done" is how much of the work is done, from 0 to 1. The first report starts the clock.
    // Returns whether either text has changed.
    //
    public bool Report(double done) {
        start ??= clock.GetTimestamp();
        TimeSpan elapsed = clock.GetElapsedTime(start.Value);
        if(done < 1 && elapsed - described < Pause) return false;
        described = elapsed;
        string percent = $"{(int)(done * 100)}%", left = "";
        if(elapsed >= Settling && done is > 0 and < 1) {
            left = $"About {DescribeTime(elapsed.TotalSeconds * (1 - done) / done)} left";
        }
        if(percent == Percent && left == TimeLeft) return false;
        (Percent, TimeLeft) = (percent, left);
        return true;
    }


    // DESCRIBE TIME
    // The longer the time is the rounder it is, so that it counts down without jumping back and
    // forth.
    //
    static string DescribeTime(double seconds) {
        int rounded = (int)Math.Ceiling(seconds);
        if(rounded > 10) rounded = (rounded + 4) / 5 * 5;
        if(rounded < 60) return Count(rounded, "second");
        double all = Math.Round(seconds / 60);
        if(all < 60) return Count(Math.Max(all, 1), "minute");
        double hours = Math.Floor(all / 60), minutes = all % 60;
        return Count(hours, "hour") + (minutes > 0 ? " " + Count(minutes, "minute") : "");
    }


    // COUNT
    // Returns the number and its unit, as a plural if there isn't just one.
    //
    static string Count(double number, string unit) {
        return $"{number:0} {unit}{(number == 1 ? "" : "s")}";
    }
}


// STAGED PROGRESS
// Makes one progress, from 0 to 1, out of the stages of some work, when it isn't known beforehand
// how many there will be. It never goes back or jumps.
//
public class StagedProgress {
    readonly Action<double> onProgress;
    double done;


    // CONSTRUCTOR
    // "onProgress" is called with how much of everything is done; it may be null.
    //
    public StagedProgress(Action<double> onProgress) {
        this.onProgress = onProgress;
    }


    // STAGE
    // Returns what to call with how much of the next stage is done, from 0 to 1. The stage takes
    // about as long as "cost" says, and all that comes after it as "after" does, in the same unit.
    //
    public Action<double> Stage(double cost, double after) {
        double start = done, size = (1 - done) * cost / (cost + after);
        return part => {
            // Rounding must not keep it from getting to the end.
            done = after == 0 && part >= 1 ? 1 : start + part * size;
            onProgress?.Invoke(done);
        };
    }
}
