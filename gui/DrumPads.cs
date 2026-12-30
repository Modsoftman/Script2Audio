// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The drums of the drum machine, the hits of foley or the kinds of weather, to click on. Like
// PianoKeys, it only draws them and says which is pressed. They are numbered as in the list that it
// is given, of which it can show only some.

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

    const int Columns = 5, LeastRows = 2;
    const double Gap = 6;

    static readonly IBrush Skin = new SolidColorBrush(Color.Parse("#FFFDF8"));
    static readonly IBrush Ink = new SolidColorBrush(Color.Parse("#3A2F22"));
    static readonly Pen Edge = new(new SolidColorBrush(Color.Parse("#A89878")));

    // Goes around the places that are still free.
    static readonly Pen FreeEdge =
        new(new SolidColorBrush(Color.Parse("#60A89878")), dashStyle: new DashStyle([3, 3], 0));

    IReadOnlyList<int> lit = [];
    IReadOnlyList<string> names = SynthRecipe.Drums;
    IReadOnlyList<int> shown;

    static DrumPads() {
        AffectsRender<DrumPads>(LitBrushProperty, TextElement.FontSizeProperty);
    }

    // Raised when a pad is pressed, with whether Shift was held.
    public event Action<int, bool> Pressed;

    // Raised when the pointer is let go after that, which can be more than once.
    public event Action Released;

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

    // Which of Names have a pad, in the order of the pads, or null if all have. There are then at
    // least two full rows of places.
    public IReadOnlyList<int> Shown {
        get => shown;
        set {
            if(shown == value || shown is not null && value is not null &&
               shown.SequenceEqual(value)) {
                return;
            }
            shown = value;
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

    // Returns how high all of it has to be, if two rows of pads are "height" high.
    public double FitRows(double height) => (height + Gap) * Rows / LeastRows - Gap;

    public static string TitleOf(string name) => name switch {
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

    int Count => shown?.Count ?? names.Count;

    // One row alone isn't any higher than each of two.
    int Rows => Math.Max(LeastRows, (Count + Columns - 1) / Columns);

    // Returns the index in Names of what the pad at "place" is for.
    int DrumAt(int place) => shown?[place] ?? place;

    Rect AreaOf(int place) {
        double width = (Bounds.Width + Gap) / Columns, height = (Bounds.Height + Gap) / Rows;
        return new Rect(place % Columns * width, place / Columns * height,
                        width - Gap, height - Gap);
    }

    public override void Render(DrawingContext context) {
        for(int place = 0; place < Count; place++) {
            int drum = DrumAt(place);
            Rect area = AreaOf(place);
            context.DrawRectangle(lit.Contains(drum) ? LitBrush : Skin, Edge, area.Deflate(0.5), 6);
            var title = new FormattedText(
                TitleOf(names[drum]), CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Typeface.Default,
                GetValue(TextElement.FontSizeProperty), Ink);
            context.DrawText(title, new Point(area.Center.X - title.Width / 2,
                                              area.Center.Y - title.Height / 2));
        }
        if(shown is null) return;
        for(int place = Count; place < Rows * Columns; place++) {
            context.DrawRectangle(null, FreeEdge, AreaOf(place).Deflate(0.5), 6);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e) {
        base.OnPointerPressed(e);
        if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        // The text keeps the focus, so that its cursor stays in sight.
        e.Handled = true;
        for(int place = 0; place < Count; place++) {
            if(!AreaOf(place).Contains(e.GetPosition(this))) continue;
            Pressed?.Invoke(DrumAt(place), e.KeyModifiers.HasFlag(KeyModifiers.Shift));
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
