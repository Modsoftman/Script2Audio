// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The text of an entry in its box. In the script, the character's name, the directions, the words,
// the cues and the headings each have their own font and color, also while they are typed. They are
// all in the one layout that the box has anyway, so that a row needs no more controls for them.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Styling;
using Avalonia.Utilities;


// LINE TEXT
// Does everything as a TextPresenter does, but for the layout of an entry of the script. That needs
// the space there is for the text and the cache of its shapes, which a TextPresenter keeps to
// itself, so this keeps its own of both, in the same way.
//
public class LineText: TextPresenter {
    readonly TextRunCache shapes = new();
    Size constraint;

    // What the shapes were made for.
    LineLook shapedLook;
    LineStyles shapedStyles;

    protected override TextLayout CreateTextLayout() {
        if(DataContext is not ScriptEntry entry) return base.CreateTextLayout();
        string text = Text ?? "";
        LineLook look = text == entry.Text ? entry.Look : LineLook.Read(entry, text);
        LineStyles styles = LineStyles.Of(this);
        if(look != shapedLook || styles != shapedStyles) shapes.Invalidate();
        (shapedLook, shapedStyles) = (look, styles);
        // A heading is invisible under the same one with its number, and all text is dimmed while
        // the window can't be used.
        bool isPlain = !IsEffectivelyEnabled || Foreground is ISolidColorBrush { Color.A: 0 };
        IBrush brush = isPlain ? Foreground : null;

        // What is selected, or what an input method is composing, which isn't in Text yet.
        string composed = PreeditText ?? "";
        int first = Math.Min(SelectionStart, SelectionEnd),
            last = Math.Max(SelectionStart, SelectionEnd);
        if(composed != "") {
            first = Math.Min(CaretIndex, text.Length);
            last = first + composed.Length;
            text = text.Insert(first, composed);
        }
        TextRunProperties PropertiesOf(LineStyle style, bool isMarked) {
            if(isMarked && composed != "") {
                return styles.Make(style, brush ?? styles.Get(style, false).ForegroundBrush,
                                   TextDecorations.Underline);
            }
            return isPlain ? styles.Make(style, brush) : styles.Get(style, isMarked);
        }
        // Where the text at that position is once the composed text is there.
        int Shift(int position) =>
            composed != "" && position > first ? position + composed.Length : position;

        var spans = new List<ValueSpan<TextRunProperties>>();
        int end = 0;
        void AddUntil(int next, LineStyle style) {
            foreach(int stop in (ReadOnlySpan<int>)[Math.Min(first, next), Math.Min(last, next),
                                                    next]) {
                if(stop <= end) continue;
                bool isMarked = end >= first && end < last;
                spans.Add(new ValueSpan<TextRunProperties>(end, stop - end,
                                                           PropertiesOf(style, isMarked)));
                end = stop;
            }
        }
        foreach(LinePart part in look.Parts) {
            AddUntil(Shift(part.Start), look.Style);
            AddUntil(Shift(part.Start + part.Length), part.Style);
        }
        AddUntil(text.Length, look.Style);

        TextRunProperties usual = PropertiesOf(look.Style, false);
        return new TextLayout(
            text, usual.Typeface, usual.FontRenderingEmSize, usual.ForegroundBrush, TextAlignment,
            TextWrapping, null, null, FlowDirection, LimitOf(constraint.Width),
            LimitOf(constraint.Height), styles.LineHeightOf(look.Style), LetterSpacing, 0,
            usual.FontFeatures, spans, shapes);
    }

    static double LimitOf(double length) =>
        length == 0 ? double.PositiveInfinity : length;

    protected override void InvalidateTextLayout() {
        shapes.Invalidate();
        base.InvalidateTextLayout();
    }

    protected override Size MeasureOverride(Size availableSize) {
        constraint = availableSize;
        return base.MeasureOverride(availableSize);
    }

    // The base makes the layout again if there is more or less room than it was measured for.
    protected override Size ArrangeOverride(Size finalSize) {
        if(constraint.Width != finalSize.Width) {
            constraint = new Size(Math.Ceiling(finalSize.Width), double.PositiveInfinity);
        }
        return base.ArrangeOverride(finalSize);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
        base.OnPropertyChanged(change);
        if(change.Property == ThemeVariantScope.ActualThemeVariantProperty) InvalidateTextLayout();
    }
}


// LINE STYLES
// The font, the size and the color of each part of an entry of the script, in one theme and for one
// text size. All the rows share them.
//
class LineStyles {
    static readonly FontFeatureCollection LiningDigits = [FontFeature.Parse("lnum")];

    // The last ones that were asked for, which every row uses until the theme or the size changes.
    static LineStyles last;

    // What they are for. They keep the fonts that they have found, which end with the application,
    // as each of the tests does.
    readonly Application app;
    readonly ThemeVariant theme;
    readonly double textSize;
    readonly FontFamily serif;
    readonly TextRunProperties[] normal, selected;

    LineStyles(Control control, ThemeVariant theme, double textSize) {
        (app, this.theme, this.textSize) = (Application.Current, theme, textSize);
        serif = (FontFamily)Find("HeadingFont");
        LineStyle[] all = Enum.GetValues<LineStyle>();
        normal = Array.ConvertAll(all, style => Make(style, (IBrush)Find(style switch {
            LineStyle.Speaker                         => "SpeakerBrush",
            LineStyle.Cue                             => "CueBrush",
            LineStyle.Directions or LineStyle.Signs or
            LineStyle.Comment                         => "QuietBrush",
            _                                         => "InkBrush",
        })));
        // Only the main color can be read well on that of the selection.
        selected = Array.ConvertAll(all, style => Make(style, (IBrush)Find("InkBrush")));

        object Find(string key) => control.FindResource(theme, key);
    }

    // The size of the text of "control" is the one that the user chose.
    public static LineStyles Of(TextPresenter control) {
        ThemeVariant theme = control.ActualThemeVariant;
        double size = control.FontSize;
        if(last?.app != Application.Current || last.theme != theme || last.textSize != size) {
            last = new LineStyles(control, theme, size);
        }
        return last;
    }

    public TextRunProperties Get(LineStyle style, bool isSelected) =>
        (isSelected ? selected : normal)[(int)style];

    // Returns the style with another color.
    public TextRunProperties Make(LineStyle style, IBrush brush,
                                  TextDecorationCollection decorations = null) {
        bool isSans = style is LineStyle.Cue or LineStyle.Comment;
        var typeface = new Typeface(
            isSans ? FontFamily.Default : serif,
            style is LineStyle.Directions or LineStyle.Comment ? FontStyle.Italic
                                                               : FontStyle.Normal,
            style == LineStyle.Speaker ? FontWeight.Bold : FontWeight.Normal);
        // The usual digits of Georgia go above and below the line, which makes settings hard to
        // read.
        return new GenericTextRunProperties(
            typeface, SizeOf(style), decorations, brush,
            fontFeatures: style == LineStyle.Directions ? LiningDigits : null);
    }

    // The signs of a heading are as large as the rest of it.
    double SizeOf(LineStyle style) => Scale(style switch {
        LineStyle.Directions or LineStyle.Cue or LineStyle.Comment => 15,
        LineStyle.Chapter                                          => 22,
        LineStyle.Section                                          => 19,
        _                                                          => 16,
    });

    // "style" is that of the whole entry, so that a line is as high whatever is in it.
    public double LineHeightOf(LineStyle style) => Scale(style switch {
        LineStyle.Cue or LineStyle.Comment => 22,
        LineStyle.Chapter                  => 28,
        _                                  => 24,
    });

    double Scale(double normal) => Math.Round(normal * textSize / TextSize.Default);
}
