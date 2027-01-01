// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The text of an entry in its box, and of a recipe in one. The name, the directions, the settings,
// the words, the instruments and so on each have their own font and color, also while they are
// typed. They are all in the one layout that the box has anyway, so that a row needs no more
// controls for them.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Styling;
using Avalonia.Utilities;


// What a LineText shows: an entry, or only the source of a sound, a recipe without its brackets, or
// the name or the comment of a sound whose recipe is hidden.
public enum LineKind { Entry, Source, Recipe, Name, Remark }


// LINE TEXT
// Does everything as a TextPresenter does, but for the layout, whose parts have their own look.
// That needs the space there is for the text and the cache of its shapes, which a TextPresenter
// keeps to itself, so this keeps its own of both, in the same way.
//
public class LineText: TextPresenter {
    // This is set on the box, which this is a part of.
    public static readonly AttachedProperty<LineKind> KindProperty =
        AvaloniaProperty.RegisterAttached<LineText, Control, LineKind>("Kind", inherits: true);

    static readonly LineLook NameLook = new(LineStyle.Name, []),
                             RemarkLook = new(LineStyle.Remark, []);

    readonly TextRunCache shapes = new();
    Size constraint;

    // What the shapes were made for.
    LineLook shapedLook;
    LineStyles shapedStyles;

    // What was read last, for a text that isn't an entry's own.
    (string Text, LineKind Kind, object Entry, LineLook Look) read;

    public static LineKind GetKind(Control control) => control.GetValue(KindProperty);
    public static void SetKind(Control control, LineKind value) =>
        control.SetValue(KindProperty, value);

    LineLook ReadLook(string text) {
        LineKind kind = GetKind(this);
        var entry = DataContext as TextEntry;
        if(kind == LineKind.Entry && text == entry?.Text) return entry.Look;
        if(read.Look is null || read.Text != text || read.Kind != kind || read.Entry != entry) {
            read = (text, kind, entry, kind switch {
                LineKind.Source => LineLook.ReadSource(text),
                LineKind.Recipe => LineLook.ReadRecipe(text),
                LineKind.Name   => NameLook,
                LineKind.Remark => RemarkLook,
                _               => entry is null ? null : LineLook.Read(entry, text),
            });
        }
        return read.Look;
    }

    protected override TextLayout CreateTextLayout() {
        string text = Text ?? "";
        if(ReadLook(text) is not LineLook look) return base.CreateTextLayout();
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
                return styles.Make(style, look.Style,
                                   brush ?? styles.Get(style, look.Style, false).ForegroundBrush,
                                   TextDecorations.Underline);
            }
            return isPlain ? styles.Make(style, look.Style, brush)
                           : styles.Get(style, look.Style, isMarked);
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
        if(change.Property == ThemeVariantScope.ActualThemeVariantProperty ||
           change.Property == KindProperty) {
            InvalidateTextLayout();
        }
    }
}


// LINE STYLES
// The font, the size and the color of each part of a line, in one theme and for one text size. All
// the rows share them, and so do the boxes for recipes, where everything has the size of the box.
//
class LineStyles {
    static readonly FontFeatureCollection LiningDigits = [FontFeature.Parse("lnum")];
    static readonly LineStyle[] All = Enum.GetValues<LineStyle>();

    // The last ones that were asked for: those of the rows, of the panel and of a dialog over
    // them. They are the same until the theme or the size changes.
    const int MostKept = 4;
    static readonly List<LineStyles> kept = [];

    // What they are for. They keep the fonts that they have found, which end with the application,
    // as each of the tests does.
    readonly Application app;
    readonly ThemeVariant theme;
    readonly double textSize, boxLineHeight;
    readonly bool isBox;
    readonly FontFamily serif;
    readonly IBrush[] brushes;

    // By the style of the part and then that of the whole.
    readonly TextRunProperties[,] normal = new TextRunProperties[All.Length, All.Length],
                                  selected = new TextRunProperties[All.Length, All.Length];

    LineStyles(Control control, ThemeVariant theme, double textSize, bool isBox,
               double boxLineHeight) {
        (app, this.theme, this.textSize) = (Application.Current, theme, textSize);
        (this.isBox, this.boxLineHeight) = (isBox, boxLineHeight);
        serif = (FontFamily)control.FindResource(theme, "HeadingFont");
        brushes = Array.ConvertAll(All, style => (IBrush)control.FindResource(theme, style switch {
            LineStyle.Speaker or LineStyle.Name or
            LineStyle.Instrument                       => "AccentBrush",
            LineStyle.Cue                              => "CueBrush",
            LineStyle.Directions or LineStyle.Signs or
            LineStyle.Settings or LineStyle.Comment or
            LineStyle.Remark                           => "QuietBrush",
            _                                          => "InkBrush",
        }));
    }

    // In a row, the size of the text of "control" is the one that the user chose.
    public static LineStyles Of(TextPresenter control) {
        bool isBox = LineText.GetKind(control) is LineKind.Source or LineKind.Recipe;
        return Of(control, control.FontSize, isBox, control.LineHeight);
    }

    public static LineStyles Of(Control control, double size, bool isBox = false,
                                double lineHeight = 0) {
        ThemeVariant theme = control.ActualThemeVariant;
        if(kept.Count > 0 && kept[0].app != Application.Current) kept.Clear();
        LineStyles found = kept.Find(
            styles => styles.theme == theme && styles.textSize == size && styles.isBox == isBox &&
                      (!isBox || styles.boxLineHeight.Equals(lineHeight)));
        if(found is not null) return found;
        if(kept.Count == MostKept) kept.RemoveAt(0);
        kept.Add(new LineStyles(control, theme, size, isBox, lineHeight));
        return kept[^1];
    }

    public TextRunProperties Get(LineStyle style, LineStyle whole, bool isSelected) {
        // Only the main color can be read well on that of the selection.
        return (isSelected ? selected : normal)[(int)style, (int)whole] ??=
            Make(style, whole, brushes[(int)(isSelected ? LineStyle.Words : style)]);
    }

    // Returns the style with another color.
    public TextRunProperties Make(LineStyle style, LineStyle whole, IBrush brush,
                                  TextDecorationCollection decorations = null) {
        // A comment that is part of something else is as large as that, or lines would move while
        // one is typed.
        if(style == LineStyle.Remark) {
            style = whole == LineStyle.Remark ? LineStyle.Definition : whole;
        }
        bool isSerif = style is LineStyle.Words or LineStyle.Speaker or LineStyle.Directions or
                                LineStyle.Chapter or LineStyle.Section or LineStyle.Signs;
        var typeface = new Typeface(
            isSerif ? serif : FontFamily.Default,
            style is LineStyle.Directions or LineStyle.Comment ? FontStyle.Italic
                                                               : FontStyle.Normal,
            style switch {
                LineStyle.Speaker or LineStyle.Name => FontWeight.Bold,
                LineStyle.Instrument                => FontWeight.SemiBold,
                _                                   => FontWeight.Normal,
            });
        // The usual digits of Georgia go above and below the line, which makes settings hard to
        // read.
        return new GenericTextRunProperties(
            typeface, isBox ? textSize : SizeOf(style), decorations, brush,
            fontFeatures: style == LineStyle.Directions ? LiningDigits : null);
    }

    // The signs of a heading are as large as the rest of it.
    double SizeOf(LineStyle style) => Scale(style switch {
        LineStyle.Words or LineStyle.Speaker or LineStyle.Signs => 16,
        LineStyle.Chapter                                       => 22,
        LineStyle.Section                                       => 19,
        _                                                       => 15,
    });

    // "style" is that of the whole entry, so that a line is as high whatever is in it.
    public double LineHeightOf(LineStyle style) => isBox ? boxLineHeight : Scale(style switch {
        LineStyle.Words or LineStyle.Section => 24,
        LineStyle.Chapter                    => 28,
        _                                    => 22,
    });

    double Scale(double normal) => Math.Round(normal * textSize / TextSize.Default);
}
