// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for what the app says about how long an export still needs.

using System;
using Xunit;

public class ProgressEstimateTests {
    sealed class Clock: TimeProvider {
        public TimeSpan Now { get; set; } = TimeSpan.FromHours(5);

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Now.Ticks;
    }

    readonly Clock clock = new();

    // Returns what is said when "done" of the work has taken "seconds".
    string Describe(double seconds, double done) {
        var estimate = new ProgressEstimate(clock);
        estimate.Report(0);
        clock.Now += TimeSpan.FromSeconds(seconds);
        estimate.Report(done);
        return estimate.Text;
    }

    [Theory]
    [InlineData(1, 0.25, "25% done")]
    [InlineData(5, 0, "0% done")]
    [InlineData(9, 0.9, "90% done. About 1 second left.")]
    [InlineData(21, 0.75, "75% done. About 7 seconds left.")]
    [InlineData(10, 0.25, "25% done. About 30 seconds left.")]
    [InlineData(11, 0.25, "25% done. About 35 seconds left.")]
    [InlineData(57, 0.5, "50% done. About 1 minute left.")]
    [InlineData(60, 0.25, "25% done. About 3 minutes left.")]
    [InlineData(1200, 0.25, "25% done. About 1 hour left.")]
    [InlineData(2500, 0.25, "25% done. About 2 hours 5 minutes left.")]
    [InlineData(60, 0.999, "99% done. About 1 second left.")]
    [InlineData(60, 1, "100% done")]
    public void SaysHowMuchIsDoneAndLeft(double seconds, double done, string expected) {
        Assert.Equal(expected, Describe(seconds, done));
    }

    // The sounds may have to be got ready before the work starts.
    [Fact]
    public void CountsFromTheFirstReport() {
        var estimate = new ProgressEstimate(clock);
        Assert.Equal("0% done", estimate.Text);
        clock.Now += TimeSpan.FromMinutes(10);
        Assert.False(estimate.Report(0));
        clock.Now += TimeSpan.FromSeconds(10);
        Assert.True(estimate.Report(0.5));
        Assert.Equal("50% done. About 10 seconds left.", estimate.Text);
    }

    // There are many reports a second, but only some change the text. The last one always does.
    [Fact]
    public void DoesntChangeTooOften() {
        var estimate = new ProgressEstimate(clock);
        estimate.Report(0);
        int changes = 0;
        for(int i = 1; i < 1000; i++) {
            clock.Now += TimeSpan.FromSeconds(0.01);
            if(estimate.Report(i / 1000.0)) changes++;
        }
        Assert.InRange(changes, 20, 40);
        Assert.True(estimate.Report(1));
        Assert.Equal("100% done", estimate.Text);
    }
}
