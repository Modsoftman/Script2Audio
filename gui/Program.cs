// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The entry point of the GUI. A script file named on the command line is opened at the start,
// which is also how Windows opens one that is dropped on the program.

using System;
using Avalonia;

static class GuiProgram {
    // Windows needs a single-threaded apartment for the clipboard, the file dialogs and the player
    // of samples.
    [STAThread]
    static int Main(string[] args) {
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    static AppBuilder BuildAvaloniaApp() {
        return AppBuilder.Configure<GuiApp>().UsePlatformDetect();
    }
}
