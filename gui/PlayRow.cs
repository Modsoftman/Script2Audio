// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The buttons that play something, in a line. If the panel is too narrow for all of them, those
// that GoesBelow is set on go on a second line. That depends only on widths that never change while
// something is played, so nothing moves under the pointer.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;

public class PlayRow: Panel {
    const double Gap = 3, LineGap = 4;

    public static readonly AttachedProperty<bool> GoesBelowProperty =
        AvaloniaProperty.RegisterAttached<PlayRow, Control, bool>("GoesBelow");

    // For text that varies: how much room it needs with text of the default size, whatever it says.
    // It gets the rest of its line, so it has to be the last.
    public static readonly AttachedProperty<double> RoomProperty =
        AvaloniaProperty.RegisterAttached<PlayRow, Control, double>("Room", double.NaN);

    public static bool GetGoesBelow(Control control) => control.GetValue(GoesBelowProperty);
    public static void SetGoesBelow(Control control, bool value) =>
        control.SetValue(GoesBelowProperty, value);

    public static double GetRoom(Control control) => control.GetValue(RoomProperty);
    public static void SetRoom(Control control, double value) =>
        control.SetValue(RoomProperty, value);

    protected override Size MeasureOverride(Size available) {
        // The buttons of a single entry are in a row of their own, which has to know its room too.
        Size room = available.WithHeight(double.PositiveInfinity);
        foreach(Control child in Children) child.Measure(room);
        List<Control>[] lines = Divide(available.Width);
        return new Size(lines.Max(WidthOf),
                        lines.Sum(HeightOf) + (lines.Length - 1) * LineGap);
    }

    protected override Size ArrangeOverride(Size final) {
        double top = 0;
        foreach(List<Control> line in Divide(final.Width)) {
            double left = 0, height = HeightOf(line);
            foreach(Control child in line) {
                double width = double.IsNaN(GetRoom(child)) ? child.DesiredSize.Width
                                                            : Math.Max(0, final.Width - left);
                child.Arrange(new Rect(left, top, width, height));
                left += width + Gap;
            }
            top += height + LineGap;
        }
        return final;
    }

    List<Control>[] Divide(double width) {
        List<Control> all = Children.Where(child => child.IsVisible).ToList();
        // The rest of a pixel can go either way.
        if(WidthOf(all) <= width + 0.5) return [all];
        return [all.Where(child => !GetGoesBelow(child)).ToList(),
                all.Where(GetGoesBelow).ToList()];
    }

    static double WidthOf(List<Control> line) {
        return line.Sum(child => double.IsNaN(GetRoom(child))
                                     ? child.DesiredSize.Width
                                     : GetRoom(child) * TextSizes.Growth) +
               Math.Max(0, line.Count - 1) * Gap;
    }

    static double HeightOf(List<Control> line) {
        return line.Select(child => child.DesiredSize.Height).DefaultIfEmpty().Max();
    }
}
