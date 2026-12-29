// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Knows the size and place that a window has when it isn't maximized or minimized, also while it
// is, and puts the main window and the larger dialogs back as they were.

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

    // Gives a dialog the size that the user gave it last, if any, before it opens over "owner".
    // Another size is only remembered if the user chose it, so that a new version of the app can
    // still have a better one.
    public static void FollowSize(Window dialog, Window owner, WindowSettings settings) {
        if(settings is null) return;
        string name = dialog.GetType().Name;
        if(settings.ReadDialogSize(name) is (int width, int height)) {
            if(owner.Screens.ScreenFromWindow(owner) is Screen screen) {
                ScreenArea area = AreaOf(screen);
                width = Math.Min(width, (int)(area.Width / area.Scaling));
                height = Math.Min(height, (int)(area.Height / area.Scaling));
            }
            (dialog.Width, dialog.Height) = (width, height);
        }
        (int Width, int Height) opened = (RoundUp(dialog.Width), RoundUp(dialog.Height));
        var keeper = new PlaceKeeper(dialog) { size = new Size(dialog.Width, dialog.Height) };
        dialog.Closed += (_, _) => {
            (int Width, int Height) last = (RoundUp(keeper.size.Width),
                                            RoundUp(keeper.size.Height));
            if(last != opened) settings.WriteDialogSize(name, last.Width, last.Height);
        };
    }

    static ScreenArea AreaOf(Screen screen) {
        PixelRect area = screen.WorkingArea;
        return new ScreenArea(area.X, area.Y, area.Width, area.Height, screen.Scaling);
    }

    // A window gets a whole number of the screen's pixels, which can make it a little smaller than
    // it was told to be. Rounding up gives that number again, or it would shrink each time.
    static int RoundUp(double length) => (int)Math.Ceiling(length - 0.01);
}
