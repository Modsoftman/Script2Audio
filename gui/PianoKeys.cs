// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// A piano to click notes on, with as many octaves as there is room for, from three up to all that
// the instruments can play. It only draws the keys and says which is pressed.
// The window that it is in decides which are lit. Keys are numbered as SynthRecipe.ReadKey does.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

public class PianoKeys: Control {
    // The first key on the left, which is always a C.
    public static readonly StyledProperty<int> FirstProperty =
        AvaloniaProperty.Register<PianoKeys, int>(nameof(First), 12 * 3);

    // How many white keys there are to the left of what is drawn, from the lowest one on. It slides
    // to where First is, so that it can be seen which way the keys move.
    static readonly StyledProperty<double> LeftProperty =
        AvaloniaProperty.Register<PianoKeys, double>("Left", CountWhite(12 * 3));

    // What a lit key is filled with.
    public static readonly StyledProperty<IBrush> LitBrushProperty =
        AvaloniaProperty.Register<PianoKeys, IBrush>(nameof(LitBrush), Brushes.Orange);

    const int Octave = 12, FewestOctaves = 3;
    const int MostOctaves = (SynthRecipe.HighestKey - SynthRecipe.LowestKey) / Octave;

    static readonly TimeSpan SlideTime = TimeSpan.FromSeconds(0.35);

    // The keys always have the shape of those of a real piano, whose white ones are 23.5 by 150 mm,
    // and whose black ones are 13.7 by 95 mm. The height of this decides how big they are.
    const double WhiteShape = 23.5 / 150, BlackWidth = 13.7 / 23.5, BlackHeight = 95.0 / 150;

    // How far the black key after each white one is to the right of the line between that and the
    // next, as a part of the width of a white one. Only the one in the middle of three is right on
    // it.
    static readonly double[] BlackShift = [-0.1, 0.1, 0, -0.13, 0, 0.13, 0];

    const double LabelSize = 10, LabelGap = 4;

    // The keys of an octave that are white.
    static readonly int[] White = [0, 2, 4, 5, 7, 9, 11];

    static readonly IBrush Ivory = new SolidColorBrush(Color.Parse("#FFFDF8"));
    static readonly IBrush Ebony = new SolidColorBrush(Color.Parse("#3A2F22"));
    static readonly Pen Edge = new(new SolidColorBrush(Color.Parse("#A89878")));

    IReadOnlyList<int> lit = [];

    static PianoKeys() {
        AffectsRender<PianoKeys>(LeftProperty, LitBrushProperty);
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

    public int First {
        get => GetValue(FirstProperty);
        set => SetValue(FirstProperty, value);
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

    // How many octaves show. After them comes one more C. It is worked out from the exact sizes, as
    // those that this ends up with are rounded to the pixels of the screen, and could be too small.
    int octaves = FewestOctaves;

    // How wide all of the keys are, as a part of how high they are.
    public const double Shape = (7 * MostOctaves + 1) * WhiteShape;

    // It is only as wide as the keys that fit. Its height has to be set.
    protected override Size MeasureOverride(Size available) {
        double keyWidth = Height * WhiteShape;
        octaves = (int)Math.Clamp((available.Width / keyWidth - 1) / 7 + 0.001, FewestOctaves,
                                  MostOctaves);
        // With more octaves, it may have to start further down to have keys for all of them.
        First = Math.Min(First, SynthRecipe.HighestKey - Octave * octaves);
        InvalidateVisual();
        return new Size((7 * octaves + 1) * keyWidth, Height);
    }

    // How many white keys there are from the lowest one up to this one, a C.
    static int CountWhite(int key) => (key - SynthRecipe.LowestKey) / Octave * 7;

    // Whether there are more keys below and above those that show.
    public bool CanGoDown => First > SynthRecipe.LowestKey;
    public bool CanGoUp => First + Octave * octaves < SynthRecipe.HighestKey;

    public void GoDown() {
        if(CanGoDown) First -= Octave;
    }

    public void GoUp() {
        if(CanGoUp) First += Octave;
    }

    // Moves the keys as little as it takes for one that is lit to show, if none does.
    public void RevealLit() {
        int last = First + Octave * octaves;
        if(lit.Count == 0 || lit.Any(key => key >= First && key <= last)) return;
        while(lit[0] < First && CanGoDown) GoDown();
        while(lit[0] > First + Octave * octaves && CanGoUp) GoUp();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs e) {
        base.OnPropertyChanged(e);
        if(e.Property == FirstProperty) SetValue(LeftProperty, CountWhite(First));
    }

    // Returns the keys that show, with where each is. The black ones come last, as they are on top.
    IEnumerable<(int Key, bool IsWhite, Rect Area)> FindKeys() {
        const int all = 7 * MostOctaves + 1;
        int shown = 7 * octaves + 1;
        double width = Bounds.Width / shown;
        // While it slides after it was made wider, there would be nothing past the last key.
        double left = Math.Min(GetValue(LeftProperty), all - shown);
        for(int i = (int)left; i < all && i < left + shown; i++) {
            yield return (KeyOf(i), true, new Rect((i - left) * width, 0, width, Bounds.Height));
        }
        // While it slides, one can stick out from between the last white one and one that has gone.
        // Between the last one and the next, it only shows once that does.
        for(int i = Math.Max(0, (int)left - 1); i < all - 1 && i < left + shown - 1; i++) {
            // There is no black key between E and F, or B and C.
            if(i % 7 is 2 or 6) continue;
            yield return (KeyOf(i) + 1, false,
                          new Rect((i - left + 1 + BlackShift[i % 7] - BlackWidth / 2) * width, 0,
                                   BlackWidth * width, Bounds.Height * BlackHeight));
        }

        static int KeyOf(int i) => SynthRecipe.LowestKey + i / 7 * Octave + White[i % 7];
    }

    public override void Render(DrawingContext context) {
        foreach((int key, bool isWhite, Rect area) in FindKeys()) {
            IBrush brush = lit.Contains(key) ? LitBrush : isWhite ? Ivory : Ebony;
            context.DrawRectangle(brush, Edge, area.Deflate(0.5), 2);
            if(!isWhite || key % Octave != 0) continue;
            var label = new FormattedText(
                SynthRecipe.NameKey(key), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                Typeface.Default, LabelSize, Ebony);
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
            Pressed?.Invoke(key, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
            return;
        }
    }
}
