// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Dims the comments that are part of an entry, in its text box, which has only one color for all
// of its text, by covering them with the color of the page. A comment that stands alone has a
// style of its own instead. It only looks at the rows that are on screen, so that a long script is
// as fast as a short one.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.VisualTree;

public class CommentShades: Control {
    public static readonly StyledProperty<IBrush> BrushProperty =
        AvaloniaProperty.Register<CommentShades, IBrush>(nameof(Brush));

    static CommentShades() {
        AffectsRender<CommentShades>(BrushProperty);
    }

    // How much of the color of the page covers a comment.
    const double Cover = 0.45;

    ScrollViewer scroller;
    IReadOnlyList<ItemsControl> lists;

    public IBrush Brush {
        get => GetValue(BrushProperty);
        set => SetValue(BrushProperty, value);
    }

    // Shades the comments in the rows of the lists, of which the last is the long one of the
    // script.
    public void Attach(ScrollViewer scroller, IReadOnlyList<ItemsControl> lists) {
        this.scroller = scroller;
        this.lists = lists;
        scroller.ScrollChanged += (_, _) => InvalidateVisual();
        scroller.LayoutUpdated += (_, _) => InvalidateVisual();
    }

    public override void Render(DrawingContext context) {
        if(lists is null || Brush is null) return;
        using(context.PushOpacity(Cover)) {
            foreach(Rect line in FindLines()) context.DrawRectangle(Brush, null, line);
        }
    }

    // Returns where the comments that are part of an entry are on this control, on screen, with a
    // rectangle for each line.
    public IEnumerable<Rect> FindLines() {
        foreach(Control row in FindRows(scroller, lists)) {
            if(row.DataContext is not TextEntry { IsComment: false } entry ||
               entry.AttachedComments.Count == 0) {
                continue;
            }
            // The text can be changed a moment before the box shows it. While a recipe is hidden,
            // so is this box, and that of the comment is dim already.
            TextBox box = row.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();
            if(box?.Text != entry.Text || !box.IsVisible) continue;
            TextPresenter text =
                box.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault();
            if(text is null) continue;
            foreach((int start, int length) in ScriptComments.FindRanges(entry.Text)) {
                if(length == 0) continue;
                foreach(Rect line in TipMarks.FindLines(text, text.TextLayout, start, length,
                                                        this)) {
                    yield return line;
                }
            }
        }
    }

    // Returns the rows of the lists that are on screen.
    public static IEnumerable<Control> FindRows(ScrollViewer scroller,
                                                IReadOnlyList<ItemsControl> lists) {
        foreach(ItemsControl list in lists) {
            int count = list.ItemCount;
            for(int i = FindFirstRow(scroller, list, count); i < count; i++) {
                Control row = list.ContainerFromIndex(i);
                if(row is null) continue;
                if(TopOf(scroller, row) > scroller.Viewport.Height) break;
                yield return row;
            }
        }
    }

    // Returns the index of the first of the "count" rows that can be seen, or "count" if there is
    // none. They are in order from the top of the page down.
    static int FindFirstRow(ScrollViewer scroller, ItemsControl list, int count) {
        int first = 0, end = count;
        while(first < end) {
            int middle = (first + end) / 2;
            Control row = list.ContainerFromIndex(middle);
            if(row is not null && TopOf(scroller, row) + row.Bounds.Height < 0) {
                first = middle + 1;
            } else {
                end = middle;
            }
        }
        return first;
    }

    // Returns how far the top of the row is below the top of what can be seen of the page.
    static double TopOf(ScrollViewer scroller, Control row) =>
        row.TranslatePoint(default, scroller)?.Y ?? 0;
}


// COMMENT PANEL
// What the panel shows for "Entry", which is only a comment, in place of its settings.
public record CommentPanel(TextEntry Entry);
