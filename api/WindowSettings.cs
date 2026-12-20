// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// What the main window looked like when it was last used.

using System;
using System.IO;


// NAVIGATION PANE
// Whether the navigation pane is open, and how wide it is when it is.
//
public record NavigationPane(bool IsOpen = false, int Width = 220) {
    public const int MinWidth = 120, MaxWidth = 600;
}


// WINDOW SETTINGS
// Remembers that in a file next to the saved TaskAGI key.
//
public class WindowSettings {
    readonly string path;


    // CONSTRUCTOR
    // Keeps the file in "settingsFolder".
    //
    public WindowSettings(string settingsFolder) {
        path = Path.Combine(settingsFolder, "window.txt");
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
    // Remembers "pane", or does nothing if the file can't be written.
    //
    public void Write(NavigationPane pane) {
        SettingsFile.Write(path, (nameof(pane.IsOpen), pane.IsOpen),
                           (nameof(pane.Width), pane.Width));
    }
}
