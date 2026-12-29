// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for where the window opens. One that opened out of sight would make the app useless.

using Xunit;

public class WindowSettingsTests {
    // A large screen at 125%, and a smaller one to the left of it.
    static readonly ScreenArea Main = new(0, 0, 2560, 1540, 1.25);
    static readonly ScreenArea Left = new(-1280, 305, 1280, 1024, 1);

    [Theory]
    [InlineData(120, 90, true, false)]
    [InlineData(-1200, 400, false, true)]
    [InlineData(-1290, 305, false, true)] // snapped to the left, with its border outside
    [InlineData(-50, 400, true, false)]  // too little of it is on the left one
    [InlineData(2500, 90, false, false)]  // only a corner is left
    [InlineData(200, 1530, false, false)] // the title bar is behind the taskbar
    [InlineData(200, -600, false, false)] // the title bar is above the screen
    public void KnowsWhereTheWindowCanBeReached(int x, int y, bool isOnMain, bool isOnLeft) {
        var place = new WindowPlace(900, 700, x, y);
        Assert.Equal((isOnMain, isOnLeft), (place.IsOn(Main), place.IsOn(Left)));
    }

    [Fact]
    public void FitsOnASmallScreenTheFirstTime() {
        var laptop = new ScreenArea(1920, 0, 1920, 1032, 1.5);
        WindowPlace place = WindowPlace.FirstOn(laptop);
        Assert.Equal(new WindowPlace(1152, 619, 2016, 51), place);
        Assert.True(place.IsOn(laptop));
    }
}
