// SPDX-License-Identifier: MIT
//
// Keeps track of how much of the TaskAGI plan is used, and puts it in words for the GUI.

using System;
using System.Globalization;


// ACCOUNT USAGE
// What TaskAGI says about the account: the minutes of speech used and remaining this month, and
// when the account was created, which is null if the reply leaves it out.
//
public record AccountUsage(double MinutesUsed, double MinutesRemaining, DateTimeOffset? Created);


// USAGE METER
// Works out the minutes used in a session from what TaskAGI reports during it. TaskAGI only
// counts for the whole account, so anything else that uses the account meanwhile is included.
//
public class UsageMeter {
    // This was measured: docs/TASKAGI_API.md says how.
    const double CharactersPerMinute = 750;

    AccountUsage latest;
    double sessionMinutes;

    // The minutes left this month, or null if there has been no report yet.
    public double? MinutesRemaining => latest?.MinutesRemaining;


    // ESTIMATE MINUTES
    // Returns about how many minutes of the plan it takes to generate speech from "characters"
    // characters of text.
    //
    public static double EstimateMinutes(int characters) {
        return characters / CharactersPerMinute;
    }


    // ADD
    // Takes in "usage", the newest report. The session starts at the first one. They must be
    // added in the order they were asked for.
    //
    public void Add(AccountUsage usage) {
        if(latest is not null) {
            // The count only goes down when a new month starts it again from 0.
            bool isNewMonth = usage.MinutesUsed < latest.MinutesUsed;
            sessionMinutes += usage.MinutesUsed - (isNewMonth ? 0 : latest.MinutesUsed);
        }
        latest = usage;
    }


    // DESCRIBE
    // Returns the minutes used and left, and when they reset, as text. "now" is the time to
    // count the days from, and the dates are in its time zone. Returns null if there has been
    // no report yet.
    //
    public string Describe(DateTimeOffset now) {
        if(latest is null) return null;
        string text = $"{Minutes(sessionMinutes)} min used this session, " +
                      $"{Minutes(latest.MinutesUsed)} this month, " +
                      $"{Minutes(latest.MinutesRemaining)} left";
        if(latest.Created is not DateTimeOffset created) return text;

        DateTime reset = NextReset(created, now).ToOffset(now.Offset).Date;
        int days = (reset - now.Date).Days;
        string when = days switch {
            0 => "today",
            1 => "in 1 day",
            _ => $"in {days} days",
        };
        return $"{text}, resets {when} on " +
               reset.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
    }


    // NEXT RESET
    // Returns the first time after "now" that is a whole number of months after "created", when
    // the account was created. TaskAGI doesn't report when the minutes reset, so this is an
    // assumption: docs/TASKAGI_API.md says more.
    //
    public static DateTimeOffset NextReset(DateTimeOffset created, DateTimeOffset now) {
        // Each is counted from the start, so that the 31st comes back after a shorter month.
        int months = 1;
        while(created.AddMonths(months) <= now) months++;
        return created.AddMonths(months);
    }


    // MINUTES
    // Returns "minutes" as text, with the two decimals that TaskAGI rounds to.
    //
    static string Minutes(double minutes) {
        return minutes.ToString("0.00", CultureInfo.InvariantCulture);
    }
}
