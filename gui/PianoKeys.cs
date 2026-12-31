// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// A piano to click notes on, with as many octaves as there is room for, from three up to all that
// it has. It only draws the keys and says which is pressed. The window that it is in decides which
// keys it has, which of them can be played, and which are lit. Keys are numbered as
// SynthRecipe.ReadKey does, and white ones also by themselves, from C0, which is 0.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;

public class PianoKeys: Control {
    // The number of the first white key on the left, which is a C unless it is the lowest one.
    public static readonly StyledProperty<int> FirstProperty =
        AvaloniaProperty.Register<PianoKeys, int>(nameof(First), Octave * 3);

    // The number of the white key that is drawn on the left. It slides to where First is, so that
    // it can be seen which way the keys move.
    static readonly StyledProperty<double> LeftProperty =
        AvaloniaProperty.Register<PianoKeys, double>("Left", Octave * 3);

    // What the keys are filled with, those that the instrument can't play, their outlines and their
    // names, and a lit key.
    public static readonly StyledProperty<IBrush> WhiteBrushProperty =
        AvaloniaProperty.Register<PianoKeys, IBrush>(nameof(WhiteBrush));
    public static readonly StyledProperty<IBrush> BlackBrushProperty =
        AvaloniaProperty.Register<PianoKeys, IBrush>(nameof(BlackBrush));
    public static readonly StyledProperty<IBrush> DullWhiteBrushProperty =
        AvaloniaProperty.Register<PianoKeys, IBrush>(nameof(DullWhiteBrush));
    public static readonly StyledProperty<IBrush> DullBlackBrushProperty =
        AvaloniaProperty.Register<PianoKeys, IBrush>(nameof(DullBlackBrush));
    public static readonly StyledProperty<IBrush> EdgeBrushProperty =
        AvaloniaProperty.Register<PianoKeys, IBrush>(nameof(EdgeBrush));
    public static readonly StyledProperty<IBrush> InkBrushProperty =
        AvaloniaProperty.Register<PianoKeys, IBrush>(nameof(InkBrush));
    public static readonly StyledProperty<IBrush> LitBrushProperty =
        AvaloniaProperty.Register<PianoKeys, IBrush>(nameof(LitBrush));

    // How many white keys an octave has, and how many keys.
    const int Octave = 7, OctaveKeys = 12;
    const int FewestShown = 3 * Octave + 1;

    static readonly TimeSpan SlideTime = TimeSpan.FromSeconds(0.35);

    // The keys always have the shape of those of a real piano, whose white ones are 23.5 by 150 mm,
    // and whose black ones are 13.7 by 95 mm. The height of this decides how big they are.
    const double WhiteShape = 23.5 / 150, BlackWidth = 13.7 / 23.5, BlackHeight = 95.0 / 150;

    // How far the black key after each white one is to the right of the line between that and the
    // next, as a part of the width of a white one. Only the one in the middle of three is right on
    // it.
    static readonly double[] BlackShift = [-0.1, 0.1, 0, -0.13, 0, 0.13, 0];

    const double LabelPart = 10.0 / 14, LabelGap = 4;

    // The keys of an octave that are white.
    static readonly int[] White = [0, 2, 4, 5, 7, 9, 11];

    readonly PenCase pens = new();

    IReadOnlyList<int> lit = [];

    // The keys that it has, which start and end with a white one, and those that can be played.
    SynthRange range = SynthRecipe.FindRange(null), playable = SynthRecipe.FindRange(null);

    static PianoKeys() {
        AffectsRender<PianoKeys>(LeftProperty, WhiteBrushProperty, BlackBrushProperty,
                                 DullWhiteBrushProperty, DullBlackBrushProperty,
                                 EdgeBrushProperty, InkBrushProperty, LitBrushProperty);
    }

    public PianoKeys() {
        ClipToBounds = true;
        Transitions = [
            new DoubleTransition {
                Property = LeftProperty,
                Duration = SlideTime,
                Easing   = new CubicEaseInOut(),
            },
        ];
    }

    // Raised when a key is pressed, with whether Shift was held.
    public event Action<int, bool> Pressed;

    // Raised when the pointer is let go after that, which can be more than once.
    public event Action Released;

    public int First {
        get => GetValue(FirstProperty);
        set => SetValue(FirstProperty, value);
    }

    public IBrush WhiteBrush {
        get => GetValue(WhiteBrushProperty);
        set => SetValue(WhiteBrushProperty, value);
    }

    public IBrush BlackBrush {
        get => GetValue(BlackBrushProperty);
        set => SetValue(BlackBrushProperty, value);
    }

    public IBrush DullWhiteBrush {
        get => GetValue(DullWhiteBrushProperty);
        set => SetValue(DullWhiteBrushProperty, value);
    }

    public IBrush DullBlackBrush {
        get => GetValue(DullBlackBrushProperty);
        set => SetValue(DullBlackBrushProperty, value);
    }

    public IBrush EdgeBrush {
        get => GetValue(EdgeBrushProperty);
        set => SetValue(EdgeBrushProperty, value);
    }

    public IBrush InkBrush {
        get => GetValue(InkBrushProperty);
        set => SetValue(InkBrushProperty, value);
    }

    public IBrush LitBrush {
        get => GetValue(LitBrushProperty);
        set => SetValue(LitBrushProperty, value);
    }

    public IReadOnlyList<int> Lit {
        get => lit;
        set {
            if(lit.SequenceEqual(value)) return;
            lit = value;
            InvalidateVisual();
        }
    }

    // How many white keys show, which is all of them, or some octaves and one more C. It is worked
    // out from the exact sizes, as those that this ends up with are rounded to the pixels of the
    // screen, and could be too small.
    int shown = FewestShown;

    // The numbers of the lowest and the highest white key, and how many there are.
    int Lowest => CountWhite(range.Lowest);
    int Highest => CountWhite(range.Highest);
    int All => Highest - Lowest + 1;

    // The last white key that shows.
    int Last => First + shown - 1;

    // How wide all of the keys are, as a part of how high they are.
    public double Shape => All * WhiteShape;

    // What Shape is with the keys that most instruments have.
    public static double UsualShape { get; } = ShapeOf(SynthRecipe.FindRange(null));

    static double ShapeOf(SynthRange range) =>
        (CountWhite(range.Highest) - CountWhite(range.Lowest) + 1) * WhiteShape;


    // SET RANGE
    // Has it show the keys of "all", and dulls those that aren't in "own", which can't be pressed.
    //
    public void SetRange(SynthRange all, SynthRange own) {
        if(range == all && playable == own) return;
        (range, playable) = (all, own);
        First = Math.Clamp(First, Lowest, Math.Max(Lowest, Highest - shown + 1));
        InvalidateMeasure();
        InvalidateVisual();
    }


    // It is only as wide as the keys that fit. Its height has to be set.
    protected override Size MeasureOverride(Size available) {
        double keyWidth = Height * WhiteShape;
        double room = available.Width / keyWidth + 0.007;
        shown = room >= All ? All
                            : Math.Max(FewestShown, (int)((room - 1) / Octave) * Octave + 1);
        // With more keys, it may have to start further down to have enough of them.
        First = Math.Min(First, Highest - shown + 1);
        InvalidateVisual();
        return new Size(shown * keyWidth, Height);
    }

    // Returns the number of a white key.
    static int CountWhite(int key) =>
        key / OctaveKeys * Octave + Array.IndexOf(White, key % OctaveKeys);

    static int KeyOf(int white) => white / Octave * OctaveKeys + White[white % Octave];

    // Whether there are more keys below and above those that show.
    public bool CanGoDown => First > Lowest;
    public bool CanGoUp => Last < Highest;

    // These go to the next C, as the lowest key can be another one.
    public void GoDown() {
        if(CanGoDown) First = Math.Max(Lowest, (First - 1) / Octave * Octave);
    }

    public void GoUp() {
        if(CanGoUp) First = Math.Min(Highest - shown + 1, (First / Octave + 1) * Octave);
    }

    // Moves the keys as little as it takes for one that is lit to show, if none does.
    public void RevealLit() {
        if(lit.Count == 0 || lit.Any(key => key >= KeyOf(First) && key <= KeyOf(Last))) return;
        while(lit[0] < KeyOf(First) && CanGoDown) GoDown();
        while(lit[0] > KeyOf(Last) && CanGoUp) GoUp();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs e) {
        base.OnPropertyChanged(e);
        if(e.Property == FirstProperty) SetValue(LeftProperty, First);
    }

    // Returns the keys that show, with where each is. The black ones come last, as they are on top.
    IEnumerable<(int Key, bool IsWhite, Rect Area)> FindKeys() {
        double width = Bounds.Width / shown;
        // While it slides after it was made wider, or was given other keys, there would be nothing
        // past the ends.
        double left = Math.Clamp(GetValue(LeftProperty), Lowest,
                                 Math.Max(Lowest, Highest - shown + 1));
        for(int i = (int)left; i <= Highest && i < left + shown; i++) {
            yield return (KeyOf(i), true, new Rect((i - left) * width, 0, width, Bounds.Height));
        }
        // While it slides, one can stick out from between the last white one and one that has gone.
        // Between the last one and the next, it only shows once that does.
        for(int i = Math.Max(Lowest, (int)left - 1); i < Highest && i < left + shown - 1; i++) {
            // There is no black key between E and F, or B and C.
            if(i % Octave is 2 or 6) continue;
            yield return (KeyOf(i) + 1, false,
                          new Rect((i - left + 1 + BlackShift[i % Octave] - BlackWidth / 2) * width,
                                   0, BlackWidth * width, Bounds.Height * BlackHeight));
        }
    }

    public override void Render(DrawingContext context) {
        Pen edge = pens.Get(EdgeBrush, 1);
        foreach((int key, bool isWhite, Rect area) in FindKeys()) {
            bool isDull = !playable.Contains(key);
            IBrush brush = lit.Contains(key) ? LitBrush
                         : isWhite           ? (isDull ? DullWhiteBrush : WhiteBrush)
                                             : (isDull ? DullBlackBrush : BlackBrush);
            context.DrawRectangle(brush, edge, area.Deflate(0.5), 2);
            if(!isWhite || key % OctaveKeys != 0) continue;
            var label = new FormattedText(
                SynthRecipe.NameKey(key), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                Typeface.Default,
                GetValue(TextElement.FontSizeProperty) * LabelPart, InkBrush);
            context.DrawText(label, new Point(area.Center.X - label.Width / 2,
                                              area.Bottom - label.Height - LabelGap));
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e) {
        base.OnPointerPressed(e);
        if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        // The text keeps the focus, so that its cursor stays in sight.
        e.Handled = true;
        Point place = e.GetPosition(this);
        foreach((int key, _, Rect area) in FindKeys().Reverse()) {
            if(!area.Contains(place)) continue;
            if(!playable.Contains(key)) return;
            Pressed?.Invoke(key, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
            return;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) {
        base.OnPointerReleased(e);
        if(e.InitialPressMouseButton == MouseButton.Left) Released?.Invoke();
    }

    // The pointer can also be taken away, as when another window comes to the front.
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) {
        base.OnPointerCaptureLost(e);
        Released?.Invoke();
    }
}
