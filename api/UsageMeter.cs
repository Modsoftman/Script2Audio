// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Keeps track of how much of the TaskAGI plan is used, and puts it in words for the GUI.

using System;
using System.Globalization;


// ACCOUNT USAGE
// What TaskAGI says about the account: the minutes of speech used and remaining this month.
//
public record AccountUsage(double MinutesUsed, double MinutesRemaining);


// USAGE METER
// Works out the minutes used in a session from what TaskAGI reports during it. TaskAGI only
// counts for the whole account, so anything else that uses the account meanwhile is included.
//
public class UsageMeter {
    // This was measured: docs/TASKAGI_API.md says how.
    const double CharactersPerMinute = 750;

    // TaskAGI's MP3s are always 128 kbps, and have about this many characters of text in a second.
    const double BytesPerSecond = 16000, CharactersPerSecond = 15;

    AccountUsage latest;
    double sessionMinutes;

    // The minutes left this month, or null if there has been no report yet.
    public double? MinutesRemaining => latest?.MinutesRemaining;

    // Raised after each report.
    public event Action Changed;


    // ESTIMATE MINUTES
    // Returns about how many minutes of the plan it takes to generate speech from that many
    // characters of text.
    //
    public static double EstimateMinutes(int characters) {
        return characters / CharactersPerMinute;
    }


    // ESTIMATE MINUTES OF
    // Returns roughly how many minutes it took to generate MP3s of that size in total, when nobody
    // knows what is said in them. How fast people speak makes a big difference.
    //
    public static double EstimateMinutesOf(long bytes) {
        return bytes / BytesPerSecond * CharactersPerSecond / CharactersPerMinute;
    }


    // ADD
    // Takes in the newest report. The session starts at the first one. They must be added in the
    // order they were asked for.
    //
    public void Add(AccountUsage usage) {
        if(latest is not null) {
            // The count only goes down when a new month starts it again from 0.
            bool isNewMonth = usage.MinutesUsed < latest.MinutesUsed;
            sessionMinutes += usage.MinutesUsed - (isNewMonth ? 0 : latest.MinutesUsed);
        }
        latest = usage;
        Changed?.Invoke();
    }


    // DESCRIBE
    // Returns the minutes used and left, and when they reset, as text. "rolloverDay" is the day of
    // the month that they do. Returns null if there has been no report yet.
    //
    public string Describe(DateTime today, int rolloverDay) {
        if(latest is null) return null;
        DateTime reset = NextReset(today, rolloverDay);
        int days = (reset - today.Date).Days;
        return $"{Minutes(sessionMinutes)} min used this session, " +
               $"{Minutes(latest.MinutesUsed)} this month, " +
               $"{Minutes(latest.MinutesRemaining)} left, " +
               $"resets in {(days == 1 ? "1 day" : $"{days} days")} on " +
               reset.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
    }


    // NEXT RESET
    // Returns the first day after "today" that the minutes reset. "rolloverDay" is the day of the
    // month that they do. In a month that is too short to have it, that is the last day. TaskAGI
    // doesn't report this, so the user sets it.
    //
    public static DateTime NextReset(DateTime today, int rolloverDay) {
        var month = new DateTime(today.Year, today.Month, 1);
        DateTime reset = InMonth(month);
        return reset > today.Date ? reset : InMonth(month.AddMonths(1));

        DateTime InMonth(DateTime first) {
            int length = DateTime.DaysInMonth(first.Year, first.Month);
            return first.AddDays(Math.Min(rolloverDay, length) - 1);
        }
    }


    // MINUTES
    // Returns the minutes with the two decimals that TaskAGI rounds to.
    //
    static string Minutes(double minutes) {
        return minutes.ToString("0.00", CultureInfo.InvariantCulture);
    }
}
