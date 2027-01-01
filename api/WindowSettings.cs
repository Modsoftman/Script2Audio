// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// What the main window looked like when it was last used, with where it was, whether it showed the
// blank lines, how large its text was and whether it was light or dark, the sizes of the larger dialogs and of the boxes for long
// text, which settings were used last to synthesize a sound, which sections of each script are
// folded, and whether the splash screen comes first.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;


// NAVIGATION PANE
// Whether the navigation pane is open, and how wide it is when it is.
//
public record NavigationPane(bool IsOpen = false, int Width = 220) {
    public const int MinWidth = 120, MaxWidth = 600;
}


// SCREEN AREA
// The part of a screen that windows can use, without the taskbar, in the screen's own pixels. There
// are "Scaling" of those to each pixel of a window's size.
//
public record ScreenArea(int X, int Y, int Width, int Height, double Scaling);


// WINDOW PLACE
// Where the main window is and how large, or was before it was maximized. X and Y are in the
// screen's own pixels, and Width and Height are scaled, as Avalonia has them.
//
public record WindowPlace(int Width, int Height, int X, int Y, bool IsMaximized = false) {
    const int MaxFirstWidth = 1400, MaxFirstHeight = 1000;

    // How much of the top of a window has to be on a screen for the user to be able to drag it.
    const int LeastWidth = 100, TitleHeight = 30;


    // FIRST ON
    // Returns where the window goes the first time: over most of the screen, in the middle.
    //
    public static WindowPlace FirstOn(ScreenArea screen) {
        int width = (int)Math.Min(MaxFirstWidth, 0.9 * screen.Width / screen.Scaling);
        int height = (int)Math.Min(MaxFirstHeight, 0.9 * screen.Height / screen.Scaling);
        return new WindowPlace(width, height,
                               screen.X + (int)(screen.Width - width * screen.Scaling) / 2,
                               screen.Y + (int)(screen.Height - height * screen.Scaling) / 2);
    }


    // IS ON
    // Returns whether the title bar can be reached on that screen, which it can't if the window was
    // on one that has been unplugged since.
    //
    public bool IsOn(ScreenArea screen) {
        double right = Math.Min(X + Width * screen.Scaling, screen.X + screen.Width);
        // A window at the very top can be a few pixels above it, with its invisible border.
        return right - Math.Max(X, screen.X) >= LeastWidth * screen.Scaling &&
               Y >= screen.Y - TitleHeight / 2 * screen.Scaling &&
               Y <= screen.Y + screen.Height - TitleHeight * screen.Scaling;
    }
}


// TEXT SIZE
// The sizes that the user can choose for the text of the script, in pixels. Everything else is in
// proportion to it.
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


// APP THEME
// Whether the app is light or dark. System is whichever Windows is, also when that changes.
//
public enum AppTheme { System, Light, Dark }


// COMMENT WRAP MODE
// What the lines of a comment are made to fit when it is wrapped.
//
public enum CommentWrapMode { ScriptWidth, PanelWidth, Characters }


// WINDOW SETTINGS
// Remembers those, each in a file next to the saved TaskAGI key.
//
public class WindowSettings {
    const string ShowsWelcome = "ShowsWelcome", ShowsBlankLines = "ShowsBlankLines",
                 Size = "TextSize", PanelWidth = "PanelWidth", Theme = "Theme",
                 ShowsTooltips = "ShowsTooltips";

    // The narrowest that the panel on the right can be, and how wide it is at first. These, what is
    // remembered of it and the sizes of the dialogs and the boxes are for text of the default size.
    public const int MinPanelWidth = 200, DefaultPanelWidth = 330;

    // How many scripts to remember the folded sections of.
    const int FoldedLimit = 200;

    readonly string path, placePath, panelPath, dialogsPath, boxesPath, synthPath, sectionsPath,
                    viewPath, textPath, themePath, welcomePath, tooltipsPath, commentWrapPath,
                    scorePath;

    public WindowSettings(string settingsFolder) {
        path = Path.Combine(settingsFolder, "window.txt");
        placePath = Path.Combine(settingsFolder, "place.txt");
        panelPath = Path.Combine(settingsFolder, "panel.txt");
        dialogsPath = Path.Combine(settingsFolder, "dialogs.txt");
        boxesPath = Path.Combine(settingsFolder, "boxes.txt");
        synthPath = Path.Combine(settingsFolder, "synthesize.txt");
        sectionsPath = Path.Combine(settingsFolder, "sections.txt");
        viewPath = Path.Combine(settingsFolder, "view.txt");
        textPath = Path.Combine(settingsFolder, "text.txt");
        themePath = Path.Combine(settingsFolder, "theme.txt");
        welcomePath = Path.Combine(settingsFolder, "welcome.txt");
        tooltipsPath = Path.Combine(settingsFolder, "tooltips.txt");
        commentWrapPath = Path.Combine(settingsFolder, "comment-wrap.txt");
        scorePath = Path.Combine(settingsFolder, "score.txt");
    }

    public static WindowSettings Default => new WindowSettings(SettingsFile.DefaultFolder);

    // Space between staff lines in pixels, or 0 to fit the window.
    public int ReadScoreSize() {
        string value = SettingsFile.Read(scorePath).Find(pair => pair.Name == "Spacing").Value;
        return int.TryParse(value, out int spacing) ? spacing : 0;
    }

    public void WriteScoreSize(int spacing) => SettingsFile.Write(scorePath, ("Spacing", spacing));


    // READ COMMENT WRAP
    // Returns what comments were last wrapped to, and the width that was last typed, which is kept
    // while another mode is chosen.
    //
    public (CommentWrapMode Mode, int Characters) ReadCommentWrap() {
        var settings = SettingsFile.Read(commentWrapPath);
        string mode = settings.Find(pair => pair.Name == "CommentWrapMode").Value;
        string width = settings.Find(pair => pair.Name == "CommentWrapCharacters").Value;
        return (Enum.TryParse(mode, out CommentWrapMode chosen) && Enum.IsDefined(chosen)
                    ? chosen : CommentWrapMode.ScriptWidth,
                int.TryParse(width, out int count) && count > 0 ? count : 72);
    }

    public void WriteCommentWrap(CommentWrapMode mode, int characters) {
        SettingsFile.Write(commentWrapPath,
                           ("CommentWrapMode", mode), ("CommentWrapCharacters", characters));
    }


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


    // READ PLACE
    // Returns where the main window was, or null if that isn't known.
    //
    public WindowPlace ReadPlace() {
        Dictionary<string, string> values =
            SettingsFile.Read(placePath).DistinctBy(setting => setting.Name)
                        .ToDictionary(setting => setting.Name, setting => setting.Value);
        int? Number(string name) {
            return int.TryParse(values.GetValueOrDefault(name), out int number) ? number : null;
        }
        if(Number(nameof(WindowPlace.Width)) is int width and > 0 &&
           Number(nameof(WindowPlace.Height)) is int height and > 0 &&
           Number(nameof(WindowPlace.X)) is int x && Number(nameof(WindowPlace.Y)) is int y) {
            return new WindowPlace(
                width, height, x, y,
                values.GetValueOrDefault(nameof(WindowPlace.IsMaximized)) == bool.TrueString);
        }
        return null;
    }


    // WRITE PLACE
    // Does nothing if the file can't be written.
    //
    public void WritePlace(WindowPlace place) {
        SettingsFile.Write(placePath, (nameof(place.Width), place.Width),
                           (nameof(place.Height), place.Height), (nameof(place.X), place.X),
                           (nameof(place.Y), place.Y),
                           (nameof(place.IsMaximized), place.IsMaximized));
    }


    // READ PANEL WIDTH
    // Returns how wide the panel on the right was, or the default if that isn't known.
    //
    public int ReadPanelWidth() {
        foreach((string name, string value) in SettingsFile.Read(panelPath)) {
            if(name == PanelWidth && int.TryParse(value, out int width)) {
                return Math.Max(width, MinPanelWidth);
            }
        }
        return DefaultPanelWidth;
    }


    // WRITE PANEL WIDTH
    // Does nothing if the file can't be written.
    //
    public void WritePanelWidth(int width) => SettingsFile.Write(panelPath, (PanelWidth, width));


    // READ DIALOG SIZE
    // Returns the size that the user gave the dialog with that name, or null if there is none.
    //
    public (int Width, int Height)? ReadDialogSize(string dialog) {
        foreach((string name, string value) in SettingsFile.Read(dialogsPath)) {
            if(name == dialog && value.Split('x') is [string width, string height] &&
               int.TryParse(width, out int x) && int.TryParse(height, out int y) &&
               x > 0 && y > 0) {
                return (x, y);
            }
        }
        return null;
    }


    // WRITE DIALOG SIZE
    // Keeps those of the other dialogs. Does nothing if the file can't be written.
    //
    public void WriteDialogSize(string dialog, int width, int height) {
        SettingsFile.Write(dialogsPath, SettingsFile.Read(dialogsPath)
            .Where(size => size.Name != dialog)
            .Append((dialog, $"{width}x{height}"))
            .Select(size => (size.Item1, (object)size.Item2)).ToArray());
    }


    // READ BOX HEIGHTS
    // Returns the heights that the user gave the boxes for long text, by the kind of box.
    //
    public Dictionary<string, int> ReadBoxHeights() {
        var heights = new Dictionary<string, int>();
        foreach((string kind, string value) in SettingsFile.Read(boxesPath)) {
            if(int.TryParse(value, out int height) && height > 0) heights[kind] = height;
        }
        return heights;
    }


    // WRITE BOX HEIGHT
    // Keeps those of the other kinds. Does nothing if the file can't be written.
    //
    public void WriteBoxHeight(string kind, int height) {
        Dictionary<string, int> heights = ReadBoxHeights();
        heights[kind] = height;
        SettingsFile.Write(boxesPath,
                           heights.Select(box => (box.Key, (object)box.Value)).ToArray());
    }


    // READ LAST SETTINGS
    // Returns the names of the settings that were used last in the dialog that synthesizes a sound,
    // by the group of sounds that they were for. They can be ones that it doesn't have any more. The
    // dialog for tapping a rhythm has groups of its own there.
    //
    public Dictionary<string, string> ReadLastSettings() {
        var settings = new Dictionary<string, string>();
        foreach((string group, string setting) in SettingsFile.Read(synthPath)) {
            settings[group] = setting;
        }
        return settings;
    }


    // WRITE LAST SETTING
    // Keeps those of the other groups. Does nothing if the file can't be written.
    //
    public void WriteLastSetting(string group, string setting) {
        Dictionary<string, string> settings = ReadLastSettings();
        settings[group] = setting;
        SettingsFile.Write(synthPath,
                           settings.Select(last => (last.Key, (object)last.Value)).ToArray());
    }


    // READ FOLDED SECTIONS
    // Returns the names of the sections that were folded in the script with that full path. They
    // can be ones that there aren't.
    //
    public IReadOnlyList<string> ReadFoldedSections(string script) {
        string names = SettingsFile.Read(sectionsPath)
            .FirstOrDefault(folded => ChapterLinks.IsSameFile(folded.Value, script)).Name;
        return names?.Split(',') ?? [];
    }


    // WRITE FOLDED SECTIONS
    // Keeps those of the other scripts, except for the ones that were folded longest ago if there
    // are very many. Does nothing if the file can't be written.
    //
    public void WriteFoldedSections(string script, IReadOnlyCollection<string> sections) {
        // The names come first, as a path can have an equals sign in it.
        IEnumerable<(string Name, string Value)> all = SettingsFile.Read(sectionsPath)
            .Where(folded => !ChapterLinks.IsSameFile(folded.Value, script));
        if(sections.Count > 0) all = all.Prepend((string.Join(',', sections), script));
        SettingsFile.Write(sectionsPath, all.Take(FoldedLimit)
            .Select(folded => (folded.Name, (object)folded.Value)).ToArray());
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


    // READ THEME
    // Returns the theme that the user chose, or System if there is none.
    //
    public AppTheme ReadTheme() {
        List<(string, string)> settings = SettingsFile.Read(themePath);
        return Enum.GetValues<AppTheme>()
                   .FirstOrDefault(theme => settings.Contains((Theme, theme.ToString())));
    }


    // WRITE THEME
    // Does nothing if the file can't be written.
    //
    public void WriteTheme(AppTheme theme) => SettingsFile.Write(themePath, (Theme, theme));


    // READ SHOWS TOOLTIPS
    // Returns whether to show those that only explain something, which is until the user doesn't
    // want them any more.
    //
    public bool ReadShowsTooltips() {
        return !SettingsFile.Read(tooltipsPath).Contains((ShowsTooltips, bool.FalseString));
    }


    // WRITE SHOWS TOOLTIPS
    // Does nothing if the file can't be written.
    //
    public void WriteShowsTooltips(bool shows) {
        SettingsFile.Write(tooltipsPath, (ShowsTooltips, shows));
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
