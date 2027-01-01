// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Marks phrases in the script with a dotted line under each: what the tutorial explains, with a
// frame around the one that the balloon is about, and the words that have a pronunciation. It is
// one control over the whole page, so that the rows have nothing more to make.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.VisualTree;

public class TipMarks: Control {
    public static readonly StyledProperty<IBrush> BrushProperty =
        AvaloniaProperty.Register<TipMarks, IBrush>(nameof(Brush));

    static TipMarks() {
        AffectsRender<TipMarks>(BrushProperty);
    }

    public IBrush Brush {
        get => GetValue(BrushProperty);
        set => SetValue(BrushProperty, value);
    }

    // Returns where each phrase is on this control, with a rectangle for each line of it, and
    // whether the balloon is about it. If this is null, there is nothing to mark.
    public Func<IEnumerable<(IReadOnlyList<Rect> Lines, bool IsCurrent)>> FindPhrases { get; set; }

    // Returns where on "on" the "length" characters from "start" on in "layout", which is that of
    // "text", are, with a rectangle for each line. There are none if the text is hidden.
    public static IReadOnlyList<Rect> FindLines(Visual text, TextLayout layout, int start,
                                                int length, Visual on) {
        if(!text.IsEffectivelyVisible) return [];
        if(text.TransformToVisual(on) is not Matrix matrix) return [];
        return layout.HitTestTextRange(start, length).Where(line => line.Width > 0)
                     .Select(line => line.TransformToAABB(matrix)).ToList();
    }

    public override void Render(DrawingContext context) {
        if(FindPhrases is null) return;
        var pen = new Pen(Brush, 1.5, new DashStyle([1, 2], 0));
        // A tint would lie over the letters, and make them hard to read.
        var frame = new Pen(Brush, 2);
        foreach((IReadOnlyList<Rect> lines, bool isCurrent) in FindPhrases()) {
            foreach(Rect line in lines) {
                if(isCurrent) {
                    context.DrawRectangle(null, frame, line.Inflate(new Thickness(2, 0)), 3, 3);
                } else {
                    context.DrawLine(pen, line.BottomLeft, line.BottomRight);
                }
            }
        }
    }
}
