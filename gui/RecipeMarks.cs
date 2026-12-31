// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Marks words in the text box of a recipe: the notes that are being played, those that still have
// to be filled in, and what is wrong. It is a control of its own over the box, so that nothing has
// to be laid out again for it.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.VisualTree;

public class RecipeMarks: Control {
    public static readonly StyledProperty<TextBox> BoxProperty =
        AvaloniaProperty.Register<RecipeMarks, TextBox>(nameof(Box));
    public static readonly StyledProperty<IBrush> LitBrushProperty =
        AvaloniaProperty.Register<RecipeMarks, IBrush>(nameof(LitBrush));
    public static readonly StyledProperty<IBrush> MistakeBrushProperty =
        AvaloniaProperty.Register<RecipeMarks, IBrush>(nameof(MistakeBrush));

    static RecipeMarks() {
        AffectsRender<RecipeMarks>(LitBrushProperty, MistakeBrushProperty);
    }

    // How much of what is there the colors cover. With more of either, some of the text could no
    // longer be read well in one of the themes.
    const double LitCover = 0.35, MistakeCover = 0.16;

    IReadOnlyList<SynthToken> lit = [];
    IReadOnlyList<(int Start, int End)> frames = [];
    (int Start, int End)? current;
    (int Start, int End)? mistake;

    // The box whose text it marks, which has to be in the same place as this. It is only set once.
    public TextBox Box {
        get => GetValue(BoxProperty);
        set => SetValue(BoxProperty, value);
    }

    // The words that are lit.
    public IReadOnlyList<SynthToken> Lit => lit;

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

    // Puts a frame around each of these parts of the text, and a thick one around "current", which
    // can be one of them. If that is null, there is none.
    public void Frame(IReadOnlyList<(int Start, int End)> parts, (int Start, int End)? current) {
        if(parts.SequenceEqual(frames) && current == this.current) return;
        (frames, this.current) = (parts, current);
        InvalidateVisual();
    }

    // The box can get the recipe of another entry.
    protected override void OnDataContextChanged(EventArgs e) {
        base.OnDataContextChanged(e);
        Light([]);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
        base.OnPropertyChanged(change);
        if(change.Property != BoxProperty || Box is not TextBox box) return;
        box.AddHandler(ScrollViewer.ScrollChangedEvent, (_, _) => InvalidateVisual(),
                       handledEventsToo: true);
        box.LayoutUpdated += (_, _) => {
            if(mistake is not null || lit.Count > 0 || current is not null) InvalidateVisual();
        };
    }

    // Lights up the words, and scrolls to the first of them if it can't be seen, unless "scrolls"
    // is false. It only does so when they change, so that the user can look around while the sound
    // is paused.
    public void Light(IReadOnlyList<SynthToken> words, bool scrolls = true) {
        if(words.SequenceEqual(lit)) return;
        lit = words;
        InvalidateVisual();
        if(!scrolls || lit.Count == 0 || FindScroller() is not ScrollViewer scroller) return;
        IReadOnlyList<Rect> lines = FindLines(Box, lit[0].Start, lit[0].End, scroller);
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
            foreach(SynthToken word in lit) Light(context, LitBrush, Box, word, this);
            foreach((int Start, int End) part in frames) {
                if(part != current) DrawFrame(context, part, 1);
            }
            if(current is (int, int) own) DrawFrame(context, own, 2.5);
            if(mistake is not (int start, int end)) return;
            var pen = new Pen(MistakeBrush, 2);
            foreach(Rect line in Mark(context, MistakeBrush, MistakeCover, Box, start, end,
                                     this)) {
                context.DrawLine(pen, line.BottomLeft, line.BottomRight);
            }
        }
    }

    void DrawFrame(DrawingContext context, (int Start, int End) part, double thickness) {
        var pen = new Pen(LitBrush, thickness);
        foreach(Rect line in FindLines(Box, part.Start, part.End, this)) {
            context.DrawRectangle(null, pen, line.Inflate(new Thickness(1, 0)), 3, 3);
        }
    }

    // Lights up a word in the text of "box", for the control "on" to draw. "edge" goes around
    // it, and can be null.
    public static void Light(DrawingContext context, IBrush brush, TextBox box, SynthToken word,
                             Visual on, IPen edge = null) {
        IReadOnlyList<Rect> lines = Mark(context, brush, LitCover, box, word.Start, word.End, on);
        // The same letters again, as the color covers them.
        if(FindText(box) is TextPresenter text && text.TransformToVisual(on) is Matrix matrix) {
            foreach(Rect line in lines) {
                using(context.PushClip(line))
                using(context.PushTransform(matrix)) {
                    text.TextLayout.Draw(context, default);
                }
            }
        }
        if(edge is null) return;
        foreach(Rect line in lines) context.DrawRectangle(null, edge, Widen(line), 3, 3);
    }

    // Colors the text from "start" up to "end", and returns where that is.
    static IReadOnlyList<Rect> Mark(DrawingContext context, IBrush brush, double cover, TextBox box,
                                    int start, int end, Visual on) {
        IReadOnlyList<Rect> lines = FindLines(box, start, end, on);
        using(context.PushOpacity(cover)) {
            foreach(Rect line in lines) {
                context.DrawRectangle(brush, null, Widen(line), 3, 3);
            }
        }
        return lines;
    }

    static Rect Widen(Rect line) => line.Inflate(new Thickness(2, 0));

    ScrollViewer FindScroller() {
        return Box?.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
    }

    static TextPresenter FindText(TextBox box) =>
        box.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault();

    // Returns where on "on" the text from "start" up to "end" is, with a rectangle for each line.
    static IReadOnlyList<Rect> FindLines(TextBox box, int start, int end, Visual on) {
        TextPresenter text = FindText(box);
        // The text can be changed a moment before the box shows it.
        if(text is null || text.Text != box.Text || end > (box.Text ?? "").Length) return [];
        return TipMarks.FindLines(text, text.TextLayout, start, end - start, on);
    }
}
