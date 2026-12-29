// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Makes every dialog larger along with the text, but never larger than the screen, and
// gives those that the user has resized the size that they had last.

using System;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

// The size of one dialog, from when it opens until it closes.
sealed class DialogSizes {
    // The title bar and the borders, which aren't part of the size of a window.
    const double FrameWidth = 16, FrameHeight = 40;

    static readonly ConditionalWeakTable<Window, WindowSettings> kept = [];
    static bool isFollowing;

    readonly Window dialog;
    readonly PlaceKeeper keeper;
    readonly double leastWidth, leastHeight;

    // What TextSizes.Growth was when "given" was worked out, which is the size that the dialog has if
    // the user didn't resize it since.
    double growth = 1;
    Size given;
    bool isResized;

    DialogSizes(Window dialog) {
        this.dialog = dialog;
        (leastWidth, leastHeight) = (dialog.MinWidth, dialog.MinHeight);
        Fit(new Size(dialog.Width, dialog.Height));
        keeper = PlaceKeeper.Of(dialog, given);
    }

    // Has it happen to every dialog that opens from now on. This is before a window works out its
    // size and its place.
    public static void FollowAll() {
        // The tests start the app more than once.
        if(isFollowing) return;
        isFollowing = true;
        Window.WindowOpenedEvent.AddClassHandler<Window>((window, e) => {
            if(window is not MainWindow) new DialogSizes(window).Follow();
        });
    }

    void Follow() {
        TextSizes.Changed += OnTextChanged;
        dialog.Closed += (_, _) => {
            TextSizes.Changed -= OnTextChanged;
            NoteResized();
            if(!isResized || !kept.TryGetValue(dialog, out WindowSettings settings)) return;
            settings.WriteDialogSize(dialog.GetType().Name,
                                     (int)Math.Round(keeper.Size.Width / growth),
                                     (int)Math.Round(keeper.Size.Height / growth));
        };
    }

    // Gives a dialog that isn't open yet the size that the user gave it last, if any, and remembers
    // the one that it has when it closes. Both are for text of the default size. That is only
    // remembered if the user chose it, so that a new version of the app can still have a better one.
    public static void Remember(Window dialog, WindowSettings settings) {
        if(settings is null) return;
        kept.Add(dialog, settings);
        if(settings.ReadDialogSize(dialog.GetType().Name) is (int width, int height)) {
            (dialog.Width, dialog.Height) = (width, height);
        }
    }

    void OnTextChanged() {
        NoteResized();
        Fit(keeper.Size);
    }

    void NoteResized() {
        // One that is as high as what is in it can't be resized.
        isResized |= dialog.SizeToContent == SizeToContent.Manual &&
                     PlaceKeeper.RoundUp(keeper.Size) != given;
    }

    // Gives the dialog "size", which was for "growth", in proportion to the text as it is now. What
    // is as high as its contents only gets the most that it can be, and then scrolls.
    void Fit(Size size) {
        Size most = FindRoom();
        double change = TextSizes.Growth / growth;
        growth = TextSizes.Growth;
        dialog.MinWidth = Math.Min(Math.Round(leastWidth * growth), most.Width);
        dialog.MinHeight = Math.Min(Math.Round(leastHeight * growth), most.Height);
        double width = Math.Min(Math.Round(size.Width * change), most.Width);
        double height = Math.Min(Math.Round(size.Height * change), most.Height);
        given = new Size(width, height);
        if(!dialog.SizeToContent.HasFlag(SizeToContent.Width)) dialog.Width = width;
        if(dialog.SizeToContent.HasFlag(SizeToContent.Height)) {
            dialog.MaxHeight = most.Height;
        } else {
            dialog.Height = height;
        }
    }

    // Returns the largest that the dialog can be on the screen of the window that it is over.
    Size FindRoom() {
        Screen screen = dialog.Owner is Window owner ? owner.Screens.ScreenFromWindow(owner) : null;
        screen ??= dialog.Screens.Primary;
        if(screen is null) return Size.Infinity;
        PixelRect area = screen.WorkingArea;
        return new Size(Math.Floor(area.Width / screen.Scaling - FrameWidth),
                        Math.Floor(area.Height / screen.Scaling - FrameHeight));
    }
}
