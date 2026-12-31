// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Buttons that share the width of the panel, on as many lines as they need. A WrapPanel would give
// them parts of a pixel, and cut off the border of the last.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;

public class ButtonRow: Panel {
    const double Gap = 4;

    protected override Size MeasureOverride(Size available) {
        foreach(Control child in Children) child.Measure(Size.Infinity);
        List<List<Control>> lines = Divide(available.Width);
        return new Size(lines.Max(WidthOf), lines.Sum(HeightOf) + (lines.Count - 1) * Gap);
    }

    protected override Size ArrangeOverride(Size final) {
        double top = 0;
        foreach(List<Control> line in Divide(final.Width)) {
            double left = 0, room = Math.Max(0, final.Width - WidthOf(line));
            for(int i = 0; i < line.Count; i++) {
                // The last gets what is left of the room.
                double more = i == line.Count - 1 ? room : Math.Floor(room / (line.Count - i));
                double width = line[i].DesiredSize.Width + more;
                line[i].Arrange(new Rect(left, top, width, HeightOf(line)));
                left += width + Gap;
                room -= more;
            }
            top += HeightOf(line) + Gap;
        }
        return final;
    }

    List<List<Control>> Divide(double width) {
        List<List<Control>> lines = [[]];
        foreach(Control child in Children) {
            // The rest of a pixel can go either way.
            if(lines[^1].Count > 0 && WidthOf([.. lines[^1], child]) > width + 0.5) lines.Add([]);
            lines[^1].Add(child);
        }
        return lines;
    }

    static double WidthOf(List<Control> line) {
        return line.Sum(child => child.DesiredSize.Width) + Math.Max(0, line.Count - 1) * Gap;
    }

    static double HeightOf(List<Control> line) => line.Max(child => child.DesiredSize.Height);
}
