// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Marks words in the text box of a recipe: the notes that are being played, and what is wrong. It
// is a control of its own over the box, as that has only one color for all of its text.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.VisualTree;

public class RecipeMarks: Control {
    public static readonly StyledProperty<IBrush> LitBrushProperty =
        AvaloniaProperty.Register<RecipeMarks, IBrush>(nameof(LitBrush));
    public static readonly StyledProperty<IBrush> MistakeBrushProperty =
        AvaloniaProperty.Register<RecipeMarks, IBrush>(nameof(MistakeBrush));

    static RecipeMarks() {
        AffectsRender<RecipeMarks>(LitBrushProperty, MistakeBrushProperty);
    }

    // How much of the text the color over it covers.
    const double LitCover = 0.45, MistakeCover = 0.3;

    TextBox box;
    IReadOnlyList<SynthToken> lit = [];
    (int Start, int End)? mistake;

    public IBrush LitBrush {
        get => GetValue(LitBrushProperty);
        set => SetValue(LitBrushProperty, value);
    }

    public IBrush MistakeBrush {
        get => GetValue(MistakeBrushProperty);
        set => SetValue(MistakeBrushProperty, value);
    }

    // Where in the text the mistake is, or null if there is none to show.
    public (int Start, int End)? Mistake {
        get => mistake;
        set {
            mistake = value;
            InvalidateVisual();
        }
    }

    // Marks the text of the box, which has to be in the same place as this.
    public void Attach(TextBox box) {
        this.box = box;
        box.AddHandler(ScrollViewer.ScrollChangedEvent, (_, _) => InvalidateVisual(),
                       handledEventsToo: true);
        box.LayoutUpdated += (_, _) => {
            if(mistake is not null || lit.Count > 0) InvalidateVisual();
        };
    }

    // Lights up the words, and scrolls to the first of them if it can't be seen. It only does so
    // when they change, so that the user can look around while the sound is paused.
    public void Light(IReadOnlyList<SynthToken> words) {
        if(words.SequenceEqual(lit)) return;
        lit = words;
        InvalidateVisual();
        if(lit.Count == 0 || FindScroller() is not ScrollViewer scroller) return;
        IReadOnlyList<Rect> lines = FindLines(lit[0].Start, lit[0].End, scroller);
        if(lines.Count == 0) return;
        double top = lines[0].Top, bottom = lines[^1].Bottom, height = scroller.Viewport.Height;
        if(top >= 0 && bottom <= height) return;
        // This leaves most of the box for what comes next.
        double offset = scroller.Offset.Y + top - Math.Min(lines[0].Height, height / 4);
        scroller.Offset = scroller.Offset.WithY(Math.Max(0, offset));
    }

    public override void Render(DrawingContext context) {
        if(FindScroller() is not ScrollViewer scroller ||
           scroller.TransformToVisual(this) is not Matrix matrix) {
            return;
        }
        // What is scrolled out of the box is above or below it.
        using(context.PushClip(new Rect(scroller.Bounds.Size).TransformToAABB(matrix))) {
            foreach(SynthToken word in lit) Mark(context, LitBrush, LitCover, word.Start, word.End);
            if(mistake is not (int start, int end)) return;
            var pen = new Pen(MistakeBrush, 2);
            foreach(Rect line in Mark(context, MistakeBrush, MistakeCover, start, end)) {
                context.DrawLine(pen, line.BottomLeft, line.BottomRight);
            }
        }
    }

    // Colors the text from "start" up to "end", and returns where that is.
    IReadOnlyList<Rect> Mark(DrawingContext context, IBrush brush, double cover, int start,
                             int end) {
        IReadOnlyList<Rect> lines = FindLines(start, end, this);
        using(context.PushOpacity(cover)) {
            foreach(Rect line in lines) {
                context.DrawRectangle(brush, null, line.Inflate(new Thickness(2, 0)), 3, 3);
            }
        }
        return lines;
    }

    ScrollViewer FindScroller() {
        return box?.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
    }

    // Returns where on "on" the text from "start" up to "end" is, with a rectangle for each line.
    IReadOnlyList<Rect> FindLines(int start, int end, Visual on) {
        TextPresenter text = box.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault();
        // The text can be changed a moment before the box shows it.
        if(text is null || text.Text != box.Text || end > (box.Text ?? "").Length) return [];
        return TipMarks.FindLines(text, text.TextLayout, start, end - start, on);
    }
}
