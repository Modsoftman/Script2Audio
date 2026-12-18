// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for counting the minutes of a session and working out when they reset.

using System;
using Xunit;

public class UsageMeterTests {
    static readonly DateTime Today = new DateTime(2026, 12, 17, 13, 0, 0);

    readonly UsageMeter meter = new();

    void Add(double used) => meter.Add(new AccountUsage(used, 300 - used));

    [Fact]
    public void CountsTheSessionFromTheFirstReport() {
        Assert.Null(meter.Describe(Today, 1));
        Add(17.25);
        Assert.Equal("0.00 min used this session, 17.25 this month, 282.75 left, " +
                     "resets in 15 days on Jan 1, 2027", meter.Describe(Today, 1));
        Add(17.62);
        Add(18);
        Assert.StartsWith("0.75 min used this session, 18.00 this month", meter.Describe(Today, 1));
    }

    [Fact]
    public void KeepsCountingTheSessionWhenAMonthStarts() {
        Add(290);
        Add(292);
        Add(0.5);
        Assert.StartsWith("2.50 min used this session, 0.50 this month", meter.Describe(Today, 1));
    }

    [Theory]
    [InlineData("2026-12-17 01:00", 16, "in 30 days on Jan 16, 2027")]
    [InlineData("2027-01-15 23:00", 16, "in 1 day on Jan 16, 2027")]
    [InlineData("2027-01-16 00:00", 16, "in 31 days on Feb 16, 2027")]
    [InlineData("2027-01-16 13:00", 17, "in 1 day on Jan 17, 2027")]
    public void SaysWhenTheMinutesReset(string now, int rolloverDay, string reset) {
        Add(1);
        Assert.EndsWith(" left, resets " + reset,
                        meter.Describe(DateTime.Parse(now), rolloverDay));
    }

    [Theory]
    [InlineData("2027-01-31", "2027-02-28")]
    [InlineData("2027-02-28", "2027-03-31")]
    [InlineData("2028-02-01", "2028-02-29")]
    public void ResetsOnTheLastDayOfShorterMonths(string today, string reset) {
        Assert.Equal(DateTime.Parse(reset), UsageMeter.NextReset(DateTime.Parse(today), 31));
    }
}
