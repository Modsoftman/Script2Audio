// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The drums of the drum machine, the hits of foley or the kinds of weather, to click on. Like
// PianoKeys, it only draws them and says which is pressed. They are numbered as in the list that it
// is given.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;

public class DrumPads: Control {
    // What a lit pad is filled with.
    public static readonly StyledProperty<IBrush> LitBrushProperty =
        AvaloniaProperty.Register<DrumPads, IBrush>(nameof(LitBrush), Brushes.Orange);

    const int Columns = 5;
    const double Gap = 6;

    static readonly IBrush Skin = new SolidColorBrush(Color.Parse("#FFFDF8"));
    static readonly IBrush Ink = new SolidColorBrush(Color.Parse("#3A2F22"));
    static readonly Pen Edge = new(new SolidColorBrush(Color.Parse("#A89878")));

    IReadOnlyList<int> lit = [];
    IReadOnlyList<string> names = SynthRecipe.Drums;

    static DrumPads() {
        AffectsRender<DrumPads>(LitBrushProperty, TextElement.FontSizeProperty);
    }

    // Raised when a pad is pressed, with whether Shift was held.
    public event Action<int, bool> Pressed;

    public IBrush LitBrush {
        get => GetValue(LitBrushProperty);
        set => SetValue(LitBrushProperty, value);
    }

    // What the pads are for, one of the lists of SynthRecipe.
    public IReadOnlyList<string> Names {
        get => names;
        set {
            if(names == value) return;
            names = value;
            InvalidateVisual();
        }
    }

    public IReadOnlyList<int> Lit {
        get => lit;
        set {
            if(lit.SequenceEqual(value)) return;
            lit = value;
            InvalidateVisual();
        }
    }

    static string TitleOf(string name) => name switch {
        "kick"   => "Kick",
        "snare"  => "Snare",
        "hat"    => "Closed hat",
        "open"   => "Open hat",
        "clap"   => "Clap",
        "high"   => "High tom",
        "mid"    => "Middle tom",
        "low"    => "Low tom",
        "ride"   => "Ride cymbal",
        "crash"  => "Crash cymbal",
        "woodstep"  => "Step on wood",
        "stonestep" => "Step on stone",
        "dooropen"  => "Door opens",
        "doorshut"  => "Door shuts",
        _        => char.ToUpperInvariant(name[0]) + name[1..],
    };

    Rect AreaOf(int drum) {
        // One row alone isn't any higher than each of two.
        int rows = Math.Max(2, (names.Count + Columns - 1) / Columns);
        double width = (Bounds.Width + Gap) / Columns, height = (Bounds.Height + Gap) / rows;
        return new Rect(drum % Columns * width, drum / Columns * height, width - Gap, height - Gap);
    }

    public override void Render(DrawingContext context) {
        for(int drum = 0; drum < names.Count; drum++) {
            Rect area = AreaOf(drum);
            context.DrawRectangle(lit.Contains(drum) ? LitBrush : Skin, Edge, area.Deflate(0.5), 6);
            var title = new FormattedText(
                TitleOf(names[drum]), CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Typeface.Default,
                GetValue(TextElement.FontSizeProperty), Ink);
            context.DrawText(title, new Point(area.Center.X - title.Width / 2,
                                              area.Center.Y - title.Height / 2));
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e) {
        base.OnPointerPressed(e);
        if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        // The text keeps the focus, so that its cursor stays in sight.
        e.Handled = true;
        for(int drum = 0; drum < names.Count; drum++) {
            if(!AreaOf(drum).Contains(e.GetPosition(this))) continue;
            Pressed?.Invoke(drum, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
            return;
        }
    }
}
