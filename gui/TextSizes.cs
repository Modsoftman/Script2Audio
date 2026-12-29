// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Shows the text that the user types, in every window, in the size that they chose, with the
// headings of the script, what is beside the text, the navigation pane and what is known about a
// voice in proportion. Also the keys that change it.

using System;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media.Transformation;

public static class TextSizes {
    // The size that the sizes and places in the XAML were designed for, and how much further down
    // the middle of a line is when its text is a pixel larger.
    const double DesignSize = 15, MiddleShift = 0.68;

    // Changes the resources that the styles use.
    public static void Show(int size) {
        double Scale(double designed) => Math.Round(designed * size / DesignSize);

        var resources = Application.Current.Resources;
        resources["TextSize"] = (double)size;
        resources["TitleTextSize"] = Scale(24);
        resources["ChapterTextSize"] = Scale(20);
        resources["PageHeadingTextSize"] = Scale(18);
        resources["SectionTextSize"] = Scale(17);
        resources["OutlineTitleTextSize"] = Scale(17);
        resources["OutlineTextSize"] = Scale(14);
        resources["OutlineBookmarkTextSize"] = Scale(13);
        resources["NoteTextSize"] = Scale(12);
        resources["BlankRowHeight"] = Scale(22);
        // The marks beside an entry are level with the first line of its text.
        TransformOperations.Builder shift = TransformOperations.CreateBuilder(1);
        shift.AppendTranslate(0, Math.Round((size - DesignSize) * MiddleShift));
        resources["MarkShift"] = shift.Build();
    }

    // Returns the size that the key changes "size" to, or null if it isn't one of the shortcuts for
    // that. On many keyboards + needs Shift, and on others = does.
    public static int? SizeAfter(KeyEventArgs e, int size) {
        if((e.KeyModifiers & ~KeyModifiers.Shift) != KeyModifiers.Control) return null;
        if(e.Key is Key.OemPlus or Key.Add) return TextSize.Step(size, 1);
        if(e.KeyModifiers != KeyModifiers.Control) return null;
        return e.Key switch {
            Key.OemMinus or Key.Subtract => TextSize.Step(size, -1),
            Key.D0 or Key.NumPad0        => TextSize.Default,
            _                            => null,
        };
    }
}
