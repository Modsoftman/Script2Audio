// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// What the main window looked like when it was last used, with whether it showed the blank lines
// and how large its text was, and whether the splash screen comes first.

using System;
using System.IO;
using System.Linq;


// NAVIGATION PANE
// Whether the navigation pane is open, and how wide it is when it is.
//
public record NavigationPane(bool IsOpen = false, int Width = 220) {
    public const int MinWidth = 120, MaxWidth = 600;
}


// TEXT SIZE
// The sizes that the user can choose for the text that they type, in pixels.
//
public static class TextSize {
    public const int Default = 16;

    static readonly int[] Sizes = [13, 14, 15, Default, 18, 20, 22, 24];


    // STEP
    // Returns the next larger size if "direction" is positive, or else the next smaller one. At
    // either end it stays the same.
    //
    public static int Step(int size, int direction) {
        return direction > 0 ? Sizes.FirstOrDefault(other => other > size, Sizes[^1])
                             : Sizes.LastOrDefault(other => other < size, Sizes[0]);
    }

    public static int Clamp(int size) => Math.Clamp(size, Sizes[0], Sizes[^1]);
}


// WINDOW SETTINGS
// Remembers those, each in a file next to the saved TaskAGI key.
//
public class WindowSettings {
    const string ShowsWelcome = "ShowsWelcome", ShowsBlankLines = "ShowsBlankLines",
                 Size = "TextSize";

    readonly string path, viewPath, textPath, welcomePath;

    public WindowSettings(string settingsFolder) {
        path = Path.Combine(settingsFolder, "window.txt");
        viewPath = Path.Combine(settingsFolder, "view.txt");
        textPath = Path.Combine(settingsFolder, "text.txt");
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


    // READ TEXT SIZE
    // Returns the size that the user chose, or the default if there is none that makes sense.
    //
    public int ReadTextSize() {
        foreach((string name, string value) in SettingsFile.Read(textPath)) {
            if(name == Size && int.TryParse(value, out int size)) return TextSize.Clamp(size);
        }
        return TextSize.Default;
    }


    // WRITE TEXT SIZE
    // Does nothing if the file can't be written.
    //
    public void WriteTextSize(int size) => SettingsFile.Write(textPath, (Size, size));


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
