// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Marks what the tutorial explains in the script: a dotted line under each phrase, and a highlight
// over the one that the balloon is about. It is one control over the whole page, so that the rows
// of other scripts have nothing more to make.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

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

    public override void Render(DrawingContext context) {
        if(FindPhrases is null) return;
        var pen = new Pen(Brush, 1.5, new DashStyle([1, 2], 0));
        foreach((IReadOnlyList<Rect> lines, bool isCurrent) in FindPhrases()) {
            foreach(Rect line in lines) {
                if(isCurrent) {
                    using(context.PushOpacity(0.3)) {
                        context.DrawRectangle(Brush, null, line.Inflate(new Thickness(2, 0)), 3, 3);
                    }
                }
                context.DrawLine(pen, line.BottomLeft, line.BottomRight);
            }
        }
    }
}
