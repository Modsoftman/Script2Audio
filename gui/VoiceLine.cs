// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The line for a character's voice in the panel. It has three controls: the name of the voice, the
// button for its sample, and the one to change it. The sample is always right after the name, which
// is cut off if it is very long. The last is at the right end, or under the sample if it doesn't
// fit there.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.VisualTree;

public class VoiceLine: Panel {
    const double NameGap = 6, Gap = 4;

    // How high the line with the name is, for the label beside it.
    public double FirstLine { get; private set; }

    protected override Size MeasureOverride(Size available) {
        Children[1].Measure(Size.Infinity);
        Children[2].Measure(Size.Infinity);
        // Either of the other two has to fit after the name.
        double widest = Math.Max(Children[1].DesiredSize.Width, Children[2].DesiredSize.Width);
        Children[0].Measure(available.WithWidth(Math.Max(0, available.Width - widest - NameGap)));
        (double sample, double end, bool isOneLine) = Place(available.Width);
        Size change = Children[2].DesiredSize;
        FirstLine = Math.Max(Children[0].DesiredSize.Height, Children[1].DesiredSize.Height);
        if(isOneLine) FirstLine = Math.Max(FirstLine, change.Height);
        return isOneLine ? new Size(end + Gap + change.Width, FirstLine)
                         : new Size(Math.Max(end, sample + change.Width),
                                    FirstLine + Gap + change.Height);
    }

    protected override Size ArrangeOverride(Size final) {
        (double sample, _, bool isOneLine) = Place(final.Width);
        Size change = Children[2].DesiredSize;
        ArrangeInMiddle(Children[1], sample);
        if(isOneLine) ArrangeInMiddle(Children[2], final.Width - change.Width);
        else Children[2].Arrange(new Rect(new Point(sample, FirstLine + Gap), change));
        // Their texts have different sizes, and are level with each other by the middle of their
        // letters. The name follows where the sample really is, which is on a whole pixel.
        if(isOneLine) MoveTo(MiddleOf(Children[2]), Children[1]);
        ArrangeInMiddle(Children[0], 0);
        MoveTo(MiddleOf(Children[1]), Children[0]);
        return final;
    }

    void ArrangeInMiddle(Control child, double left) {
        double top = Math.Round((FirstLine - child.DesiredSize.Height) / 2);
        child.Arrange(new Rect(new Point(left, top), child.DesiredSize));
    }

    void MoveTo(double middle, Control child) {
        Point place = child.Bounds.Position;
        double top = place.Y + middle - MiddleOf(child);
        child.Arrange(new Rect(place.WithY(top), child.DesiredSize));
    }

    // Returns the middle between the line that the letters stand on and the top of the highest,
    // which is a capital in a name.
    double MiddleOf(Control child) {
        TextBlock text = child.GetSelfAndVisualDescendants().OfType<TextBlock>().First();
        using var letter = new TextLayout(
            child is TextBlock ? "H" : "l",
            new Typeface(text.FontFamily, text.FontStyle, text.FontWeight), text.FontSize, null);
        double height = letter.TextLines[0].Extent;
        double y = text.TextLayout.Baseline - height / 2;
        return text.TranslatePoint(new Point(0, y), this).Value.Y;
    }

    // Returns where the sample starts and ends, and whether the last control fits after it.
    (double Sample, double End, bool IsOneLine) Place(double width) {
        double sample = Children[0].DesiredSize.Width + NameGap;
        double end = sample + Children[1].DesiredSize.Width;
        return (sample, end, end + Gap + Children[2].DesiredSize.Width <= width);
    }
}
