// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for turning volumes into what to multiply audio by: that half as loud is 10 decibels less.

using System;
using Xunit;


public class LoudnessTests {
    [Theory]
    [InlineData(100, 0)]
    [InlineData(50, -10)]
    [InlineData(25, -20)]
    [InlineData(200, 10)]
    [InlineData(400, 20)]
    public void EachDoublingIsTenDecibels(double volume, double decibels) {
        double gain = Loudness.ToGain(volume);
        Assert.Equal(decibels, 20 * Math.Log10(gain), 1e-9);
        Assert.Equal(volume, Loudness.ToVolume(gain), 1e-9);
    }

    [Fact]
    public void ZeroIsSilence() {
        Assert.Equal(0, Loudness.ToGain(0));
        Assert.Equal(0, Loudness.ToVolume(0));
    }

    // A dialog's volume multiplies its character's.
    [Fact]
    public void VolumesCanBeMultipliedBeforeOrAfter() {
        Assert.Equal(Loudness.ToGain(40), Loudness.ToGain(80) * Loudness.ToGain(50), 1e-9);
    }
}
