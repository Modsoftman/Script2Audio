// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Knows the size and place that a window has when it isn't maximized or minimized, also while it
// is, and puts the main window back as it was. DialogSizes sees to the dialogs.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;

sealed class PlaceKeeper {
    readonly Window window;
    Size size;
    PixelPoint position;
    bool isMaximized;

    PlaceKeeper(Window window) {
        this.window = window;
        window.Resized += (_, _) => NoteSoon();
        window.PositionChanged += (_, _) => NoteSoon();
        window.PropertyChanged += (_, change) => {
            if(change.Property == Window.WindowStateProperty) NoteSoon();
        };
    }

    // The window says that it has another size before it says that it was maximized or minimized.
    void NoteSoon() => Dispatcher.UIThread.Post(Note);

    void Note() {
        if(!window.IsVisible) return;
        if(window.WindowState != WindowState.Minimized) {
            isMaximized = window.WindowState != WindowState.Normal;
        }
        if(window.WindowState != WindowState.Normal) return;
        size = window.ClientSize;
        position = window.Position;
    }

    // Puts the main window where it was, or where it goes the first time, before it opens. When it
    // closes, "keep" is given where it was then. Returns whether it is where it was.
    public static bool Follow(Window window, WindowPlace place, Action<WindowPlace> keep) {
        ScreenArea[] screens = window.Screens.All.Select(AreaOf).ToArray();
        bool isBack = place is not null && screens.Any(place.IsOn);
        if(!isBack) {
            if(screens.Length == 0) return false;
            place = WindowPlace.FirstOn(AreaOf(window.Screens.Primary ?? window.Screens.All[0]));
        }
        var keeper = new PlaceKeeper(window) {
            size        = new Size(place.Width, place.Height),
            position    = new PixelPoint(place.X, place.Y),
            isMaximized = place.IsMaximized,
        };
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Position = keeper.position;
        (window.Width, window.Height) = (place.Width, place.Height);
        if(place.IsMaximized) window.WindowState = WindowState.Maximized;
        window.Closed += (_, _) => keep(new WindowPlace(
            RoundUp(keeper.size.Width), RoundUp(keeper.size.Height), keeper.position.X,
            keeper.position.Y, keeper.isMaximized));
        return isBack;
    }

    // Follows a dialog, which has "size" until it says another.
    public static PlaceKeeper Of(Window dialog, Size size) => new(dialog) { size = size };

    // What the window has when it isn't maximized or minimized.
    public Size Size => size;

    static ScreenArea AreaOf(Screen screen) {
        PixelRect area = screen.WorkingArea;
        return new ScreenArea(area.X, area.Y, area.Width, area.Height, screen.Scaling);
    }

    // A window gets a whole number of the screen's pixels, which can make it a little smaller than
    // it was told to be. Rounding up gives that number again, or it would shrink each time.
    public static Size RoundUp(Size size) => new(RoundUp(size.Width), RoundUp(size.Height));

    static int RoundUp(double length) => (int)Math.Ceiling(length - 0.01);
}
