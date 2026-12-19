// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Works out how long something that takes a while still needs, and says so in words.

using System;


// PROGRESS ESTIMATE
// Follows work that goes on at a steady speed, from its first report. It can be used on any thread,
// but only on one at a time.
//
public class ProgressEstimate {
    // The time left isn't shown until this long after the start, as it is only a wild guess before.
    static readonly TimeSpan Settling = TimeSpan.FromSeconds(2);

    // The text doesn't change more often than this.
    static readonly TimeSpan Pause = TimeSpan.FromSeconds(0.25);

    readonly TimeProvider clock;
    long? start;
    TimeSpan described;

    // How much is done, such as "42% done. About 3 minutes left."
    public string Text { get; private set; } = "0% done";


    // CONSTRUCTOR
    // "clock" tells the time, and is the system's if it is null.
    //
    public ProgressEstimate(TimeProvider clock = null) {
        this.clock = clock ?? TimeProvider.System;
    }


    // REPORT
    // Takes note that "done" of the work is done, from 0 to 1. The first report starts the clock.
    // Returns whether Text has changed.
    //
    public bool Report(double done) {
        start ??= clock.GetTimestamp();
        TimeSpan elapsed = clock.GetElapsedTime(start.Value);
        if(done < 1 && elapsed - described < Pause) return false;
        described = elapsed;
        string text = $"{(int)(done * 100)}% done";
        if(elapsed >= Settling && done is > 0 and < 1) {
            text += $". About {DescribeTime(elapsed.TotalSeconds * (1 - done) / done)} left.";
        }
        if(text == Text) return false;
        Text = text;
        return true;
    }


    // DESCRIBE TIME
    // Returns "seconds" in words. The longer it is the rounder it is, so that it counts down
    // without jumping back and forth.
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
    // Returns "number" and what it counts, "unit", as a plural if there isn't just one.
    //
    static string Count(double number, string unit) {
        return $"{number:0} {unit}{(number == 1 ? "" : "s")}";
    }
}
