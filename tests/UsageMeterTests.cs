// SPDX-License-Identifier: MIT
//
// Tests for counting the minutes of a session and working out when they reset.

using System;
using Xunit;

public class UsageMeterTests {
    static readonly DateTimeOffset Created = Utc("2026-12-16 12:53");

    readonly UsageMeter meter = new();

    static DateTimeOffset Utc(string time) => DateTimeOffset.Parse(time + "Z");

    void Add(double used, DateTimeOffset? created = null) {
        meter.Add(new AccountUsage(used, 300 - used, created));
    }

    [Fact]
    public void CountsTheSessionFromTheFirstReport() {
        Assert.Null(meter.Describe(Created));
        Add(17.25);
        Assert.Equal("0.00 min used this session, 17.25 this month, 282.75 left",
                     meter.Describe(Created));
        Add(17.62);
        Add(18);
        Assert.StartsWith("0.75 min used this session, 18.00 this month", meter.Describe(Created));
    }

    [Fact]
    public void KeepsCountingTheSessionWhenAMonthStarts() {
        Add(290);
        Add(292);
        Add(0.5);
        Assert.StartsWith("2.50 min used this session, 0.50 this month", meter.Describe(Created));
    }

    [Theory]
    [InlineData("2026-12-17 01:00", "in 30 days on Jan 16, 2027")]
    [InlineData("2027-01-15 23:00", "in 1 day on Jan 16, 2027")]
    [InlineData("2027-01-16 12:00", "today on Jan 16, 2027")]
    [InlineData("2027-01-16 13:00", "in 31 days on Feb 16, 2027")]
    public void SaysWhenTheMinutesReset(string now, string reset) {
        Add(1, Created);
        Assert.EndsWith(" left, resets " + reset, meter.Describe(Utc(now)));
    }

    [Fact]
    public void CountsDaysInTheUsersTimeZone() {
        Add(1, Created);
        DateTimeOffset evening = Utc("2026-12-17 01:00").ToOffset(TimeSpan.FromHours(-5));
        Assert.EndsWith("in 31 days on Jan 16, 2027", meter.Describe(evening));
    }

    [Theory]
    [InlineData("2027-02-01", "2027-02-28")]
    [InlineData("2027-03-01", "2027-03-31")]
    public void ResetsOnTheLastDayOfShorterMonths(string now, string reset) {
        Assert.Equal(Utc(reset), UsageMeter.NextReset(Utc("2027-01-31"), Utc(now)));
    }
}
