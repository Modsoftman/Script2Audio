// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Two settings of the panel that belong together, side by side, with half of the row each. In a
// narrow panel, the second goes under the first. That only depends on the width of the panel, so
// nothing moves when one of them is changed.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;

public class PairRow: Panel {
    // For text of the default size. The least is what a panel of 300 has inside its margins.
    const double Gap = 12, LeastWidth = 268;

    protected override Size MeasureOverride(Size available) {
        bool isLine = FitsIn(available.Width);
        double width = isLine ? HalfOf(available.Width) : available.Width;
        foreach(Control child in Children) child.Measure(available.WithWidth(width));
        return new Size(double.IsInfinity(available.Width) ? 0 : available.Width,
                        isLine ? Children.Max(child => child.DesiredSize.Height)
                               : Children.Sum(child => child.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size final) {
        bool isLine = FitsIn(final.Width);
        double left = 0, top = 0, width = isLine ? HalfOf(final.Width) : final.Width;
        foreach(Control child in Children) {
            child.Arrange(new Rect(left, top, width, child.DesiredSize.Height));
            if(isLine) left += width + RealGap;
            else top += child.DesiredSize.Height;
        }
        return final;
    }

    static double RealGap => Math.Round(Gap * TextSizes.Growth);

    static double HalfOf(double width) => Math.Floor((width - RealGap) / 2);

    // The rest of a pixel can go either way.
    static bool FitsIn(double width) => width + 0.5 >= LeastWidth * TextSizes.Growth;
}
