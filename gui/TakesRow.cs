// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The takes of a dialog in the play strip: what chooses one, then New take, then Delete take at the
// far end. In a narrow panel, the two buttons go on a line above instead. Under the choice, its
// open list would cover them, and a double-click on a take could then delete one or pay for another.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;

public class TakesRow: Panel {
    const double Gap = 6;

    protected override Size MeasureOverride(Size available) {
        foreach(Control child in Children) child.Measure(Size.Infinity);
        double width = FitsIn(available.Width) ? LineWidth
            : Math.Max(Children[0].DesiredSize.Width,
                       Children[1].DesiredSize.Width + Gap + Children[2].DesiredSize.Width);
        double height = FitsIn(available.Width)
            ? Children.Max(child => child.DesiredSize.Height)
            : ButtonHeight + Gap + Children[0].DesiredSize.Height;
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size final) {
        (Control choice, Control add, Control delete) = (Children[0], Children[1], Children[2]);
        bool isLine = FitsIn(final.Width);
        double left = isLine ? choice.DesiredSize.Width + Gap : 0;
        double top = isLine ? 0 : ButtonHeight + Gap;
        double height = isLine ? final.Height : ButtonHeight;
        choice.Arrange(new Rect(0, top, choice.DesiredSize.Width, final.Height - top));
        add.Arrange(new Rect(left, 0, add.DesiredSize.Width, height));
        delete.Arrange(new Rect(final.Width - delete.DesiredSize.Width, 0,
                                delete.DesiredSize.Width, height));
        return final;
    }

    double LineWidth => Children.Sum(child => child.DesiredSize.Width) + 2 * Gap;

    double ButtonHeight => Children.Skip(1).Max(child => child.DesiredSize.Height);

    // The rest of a pixel can go either way.
    bool FitsIn(double width) => LineWidth <= width + 0.5;
}
