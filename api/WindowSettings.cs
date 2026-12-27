// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// What the main window looked like when it was last used, with whether it showed the blank lines,
// and whether the splash screen comes first.

using System;
using System.IO;


// NAVIGATION PANE
// Whether the navigation pane is open, and how wide it is when it is.
//
public record NavigationPane(bool IsOpen = false, int Width = 220) {
    public const int MinWidth = 120, MaxWidth = 600;
}


// WINDOW SETTINGS
// Remembers those, each in a file next to the saved TaskAGI key.
//
public class WindowSettings {
    const string ShowsWelcome = "ShowsWelcome", ShowsBlankLines = "ShowsBlankLines";

    readonly string path, viewPath, welcomePath;

    public WindowSettings(string settingsFolder) {
        path = Path.Combine(settingsFolder, "window.txt");
        viewPath = Path.Combine(settingsFolder, "view.txt");
        welcomePath = Path.Combine(settingsFolder, "welcome.txt");
    }

    public static WindowSettings Default => new WindowSettings(SettingsFile.DefaultFolder);


    // READ
    // Returns what the pane was last, with the default for anything that isn't known.
    //
    public NavigationPane Read() {
        var pane = new NavigationPane();
        foreach((string name, string value) in SettingsFile.Read(path)) {
            if(name == nameof(pane.IsOpen) && bool.TryParse(value, out bool isOpen)) {
                pane = pane with { IsOpen = isOpen };
            } else if(name == nameof(pane.Width) && int.TryParse(value, out int width)) {
                pane = pane with {
                    Width = Math.Clamp(width, NavigationPane.MinWidth, NavigationPane.MaxWidth),
                };
            }
        }
        return pane;
    }


    // WRITE
    // Does nothing if the file can't be written.
    //
    public void Write(NavigationPane pane) {
        SettingsFile.Write(path, (nameof(pane.IsOpen), pane.IsOpen),
                           (nameof(pane.Width), pane.Width));
    }


    // READ SHOWS BLANK LINES
    // Returns whether the user has asked to see the blank lines.
    //
    public bool ReadShowsBlankLines() {
        return SettingsFile.Read(viewPath).Contains((ShowsBlankLines, bool.TrueString));
    }


    // WRITE SHOWS BLANK LINES
    // Does nothing if the file can't be written.
    //
    public void WriteShowsBlankLines(bool shows) {
        SettingsFile.Write(viewPath, (ShowsBlankLines, shows));
    }


    // READ SHOWS WELCOME
    // Returns whether to show the splash screen, which is until the user doesn't want it any more.
    //
    public bool ReadShowsWelcome() {
        return !SettingsFile.Read(welcomePath).Contains((ShowsWelcome, bool.FalseString));
    }


    // HIDE WELCOME
    // Remembers that the user doesn't want the splash screen, or does nothing if the file can't be
    // written.
    //
    public void HideWelcome() => SettingsFile.Write(welcomePath, (ShowsWelcome, false));
}
