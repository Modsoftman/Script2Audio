// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Colors everything on screen that Find has found, and puts a line around the match that it is at.
// It is one control over the whole page, so that the rows have nothing more to make, and it only
// looks at those on screen, so that a long script is as fast as a short one.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.VisualTree;

public class MatchMarks: Control {
    public static readonly StyledProperty<IBrush> FillProperty =
        AvaloniaProperty.Register<MatchMarks, IBrush>(nameof(Fill));
    public static readonly StyledProperty<IBrush> EdgeProperty =
        AvaloniaProperty.Register<MatchMarks, IBrush>(nameof(Edge));
    public static readonly StyledProperty<IBrush> CurrentProperty =
        AvaloniaProperty.Register<MatchMarks, IBrush>(nameof(Current));

    static MatchMarks() {
        AffectsRender<MatchMarks>(FillProperty, EdgeProperty, CurrentProperty);
    }

    // How much of the text the color covers where the cursor is, which has to be seen through it.
    const double CursorCover = 0.4;

    ILookup<TextEntry, SearchMatch> matches;
    SearchMatch current;

    public MatchMarks() {
        // The rows can move under it.
        LayoutUpdated += (_, _) => {
            if(matches is not null) InvalidateVisual();
        };
    }

    // The color of a match, and of the line around it, which shows on an entry that is playing.
    public IBrush Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }

    public IBrush Edge { get => GetValue(EdgeProperty); set => SetValue(EdgeProperty, value); }

    // The color of the line around the match that Find is at.
    public IBrush Current {
        get => GetValue(CurrentProperty);
        set => SetValue(CurrentProperty, value);
    }

    // Returns the rows on screen, and the entry of each, which is null for the title.
    public Func<IEnumerable<(TextEntry Entry, Control Row)>> FindRows { get; set; }

    // Returns the box that has the text of the entry at that position, or null, and where in the
    // text of the entry that box starts.
    public Func<TextEntry, int, (TextBox Box, int Start)> FindBox { get; set; }

    // Shows these matches, of which "current" is one or null. There are none if "matches" is null.
    public void Show(IReadOnlyList<SearchMatch> matches, SearchMatch current) {
        if(this.matches is null && matches is null) return;
        this.matches = matches?.ToLookup(match => match.Entry);
        this.current = current;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context) {
        if(matches is null) return;
        foreach((TextEntry entry, Control row) in FindRows()) {
            foreach(SearchMatch match in matches[entry]) Draw(context, row, match);
        }
    }

    void Draw(DrawingContext context, Control row, SearchMatch match) {
        (TextBox box, int first) = FindBox(match.Entry, match.Start);
        // The text can be changed a moment before the matches are.
        if(box is null || match.Entry is not null && first == 0 && box is not FoldedBox &&
                          box.Text != match.Entry.Text) {
            return;
        }
        string text = box.Text ?? "";
        int start = Math.Min(match.Start - first, text.Length),
            end = Math.Min(match.End - first, text.Length);
        // What is hidden with the rest of a recipe isn't anywhere.
        if(start < 0 || start >= end) return;
        TextPresenter shown = null;
        if(!box.IsFocused) {
            // A heading with its number is over the one in the box.
            shown = row.GetVisualDescendants().OfType<LineText>().FirstOrDefault(
                other => other.Classes.Contains("numbered") && other.IsEffectivelyVisible);
            if(shown is not null) (start, end) = Move(text, shown.Text ?? "", start, end);
        }
        shown ??= box.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault();
        if(shown?.TransformToVisual(this) is not Matrix matrix) return;
        IReadOnlyList<Rect> lines =
            TipMarks.FindLines(shown, shown.TextLayout, start, end - start, this);
        if(match == current) {
            // It has the color of the selection already. The line is thin enough not to cover the
            // letters beside it.
            var pen = new Pen(Current);
            foreach(Rect line in lines) context.DrawRectangle(null, pen, line, 2, 2);
            return;
        }
        int from = Math.Min(box.SelectionStart, box.SelectionEnd),
            to = Math.Max(box.SelectionStart, box.SelectionEnd);
        if(from < end && to > start && from < to) return;
        if(box.IsFocused && box.CaretIndex >= start && box.CaretIndex <= end) {
            using(context.PushOpacity(CursorCover)) {
                foreach(Rect line in lines) context.DrawRectangle(Edge, null, line, 2, 2);
            }
            return;
        }
        var edge = new Pen(Edge);
        foreach(Rect line in lines) {
            context.DrawRectangle(Fill, edge, line, 2, 2);
            // The same letters again, as the color covers them.
            using(context.PushClip(line))
            using(context.PushTransform(matrix)) {
                shown.TextLayout.Draw(context, default);
            }
        }
    }

    // Returns where in "shown" the part of "text" is. They only differ in one place, where "shown"
    // has a number. A part of that is all of it.
    static (int Start, int End) Move(string text, string shown, int start, int end) {
        int most = Math.Min(text.Length, shown.Length), same = 0, after = 0;
        while(same < most && text[same] == shown[same]) same++;
        while(after < most - same && text[^(after + 1)] == shown[^(after + 1)]) after++;
        int longer = shown.Length - text.Length, tail = text.Length - after;
        return (start < tail ? Math.Min(start, same) : start + longer,
                end <= same ? end : Math.Max(end, tail) + longer);
    }
}
