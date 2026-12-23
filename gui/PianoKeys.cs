// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Three octaves of a piano, to click notes on. It only draws the keys and says which is pressed.
// The window that it is in decides which are lit. Keys are numbered as SynthRecipe.ReadKey does.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

public class PianoKeys: Control {
    // The first key on the left, which is always a C.
    public static readonly StyledProperty<int> FirstProperty =
        AvaloniaProperty.Register<PianoKeys, int>(nameof(First), 12 * 3);

    // What a lit key is filled with.
    public static readonly StyledProperty<IBrush> LitBrushProperty =
        AvaloniaProperty.Register<PianoKeys, IBrush>(nameof(LitBrush), Brushes.Orange);

    const int Octave = 12, Octaves = 3;
    const int WhiteKeys = 7 * Octaves + 1; // it ends with a C too

    // How wide and how high a black key is, as a part of a white one.
    const double BlackWidth = 0.6, BlackHeight = 0.62;

    const double LabelSize = 10, LabelGap = 4;

    // The keys of an octave that are white.
    static readonly int[] White = [0, 2, 4, 5, 7, 9, 11];

    static readonly IBrush Ivory = new SolidColorBrush(Color.Parse("#FFFDF8"));
    static readonly IBrush Ebony = new SolidColorBrush(Color.Parse("#3A2F22"));
    static readonly Pen Edge = new(new SolidColorBrush(Color.Parse("#A89878")));

    IReadOnlyList<int> lit = [];

    static PianoKeys() {
        AffectsRender<PianoKeys>(FirstProperty, LitBrushProperty);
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

    // Whether there are more keys below and above those that show.
    public bool CanGoDown => First > SynthRecipe.LowestKey;
    public bool CanGoUp => First + Octave * Octaves < SynthRecipe.HighestKey;

    public void GoDown() {
        if(CanGoDown) First -= Octave;
    }

    public void GoUp() {
        if(CanGoUp) First += Octave;
    }

    // Moves the keys as little as it takes for one that is lit to show, if none does.
    public void RevealLit() {
        int last = First + Octave * Octaves;
        if(lit.Count == 0 || lit.Any(key => key >= First && key <= last)) return;
        while(lit[0] < First && CanGoDown) GoDown();
        while(lit[0] > First + Octave * Octaves && CanGoUp) GoUp();
    }

    // Returns the keys that show, with where each is. The black ones come last, as they are on top.
    IEnumerable<(int Key, bool IsWhite, Rect Area)> FindKeys() {
        double width = Bounds.Width / WhiteKeys;
        for(int i = 0; i < WhiteKeys; i++) {
            yield return (First + i / 7 * Octave + White[i % 7], true,
                          new Rect(i * width, 0, width, Bounds.Height));
        }
        for(int i = 0; i < WhiteKeys - 1; i++) {
            // There is no black key between E and F, or B and C.
            if(i % 7 is 2 or 6) continue;
            yield return (First + i / 7 * Octave + White[i % 7] + 1, false,
                          new Rect((i + 1 - BlackWidth / 2) * width, 0, BlackWidth * width,
                                   Bounds.Height * BlackHeight));
        }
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
