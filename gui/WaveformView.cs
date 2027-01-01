// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Draws the waveform of a whole sound, as wide as the control is.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

public class WaveformView: Control {
    // What to draw, or null for nothing.
    public static readonly StyledProperty<Waveform> WaveformProperty =
        AvaloniaProperty.Register<WaveformView, Waveform>(nameof(Waveform));

    public static readonly StyledProperty<IBrush> FillProperty =
        AvaloniaProperty.Register<WaveformView, IBrush>(nameof(Fill));

    // What to multiply the sound by. At 1 it is as loud as in its file.
    public static readonly StyledProperty<double> LevelProperty =
        AvaloniaProperty.Register<WaveformView, double>(nameof(Level), 1);

    // What the limiter does to the sound at that level, or null if that isn't known.
    public static readonly StyledProperty<LimiterCurve> LimitingProperty =
        AvaloniaProperty.Register<WaveformView, LimiterCurve>(nameof(Limiting));

    // For what the limiter takes away, and for the dotted lines at the loudest that it allows.
    public static readonly StyledProperty<IBrush> OverFillProperty =
        AvaloniaProperty.Register<WaveformView, IBrush>(nameof(OverFill));
    public static readonly StyledProperty<IBrush> CeilingBrushProperty =
        AvaloniaProperty.Register<WaveformView, IBrush>(nameof(CeilingBrush));

    // The dots and the gaps of the dotted lines.
    const int Dot = 2, Gap = 3;

    static readonly DashStyle Dots = new([Dot, Gap], 0);

    // For the dotted lines. It is kept, rather than made each time that this is drawn.
    Pen ceilingPen;

    // The part of this that can be seen. When it is zoomed in, the rest can be very wide.
    Rect visible;

    static WaveformView() {
        AffectsRender<WaveformView>(WaveformProperty, FillProperty, LevelProperty,
                                    LimitingProperty, OverFillProperty, CeilingBrushProperty);
    }

    public WaveformView() {
        EffectiveViewportChanged += (_, e) => {
            visible = e.EffectiveViewport;
            InvalidateVisual();
        };
    }

    public Waveform Waveform {
        get => GetValue(WaveformProperty);
        set => SetValue(WaveformProperty, value);
    }

    public IBrush Fill {
        get => GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public double Level {
        get => GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    public LimiterCurve Limiting {
        get => GetValue(LimitingProperty);
        set => SetValue(LimitingProperty, value);
    }

    public IBrush OverFill {
        get => GetValue(OverFillProperty);
        set => SetValue(OverFillProperty, value);
    }

    public IBrush CeilingBrush {
        get => GetValue(CeilingBrushProperty);
        set => SetValue(CeilingBrushProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
        if(change.Property == CeilingBrushProperty) ceilingPen = new Pen(CeilingBrush, 1, Dots);
        base.OnPropertyChanged(change);
    }

    // The top and bottom are as loud as audio can be. Anything louder is cut off there.
    double FindY(double sample) => (1 - Math.Clamp(sample, -1, 1)) * Bounds.Height / 2;

    // Draws what is heard over what there would be without the limiter, so that what it takes away
    // can be seen.
    public override void Render(DrawingContext context) {
        Rect area = new Rect(Bounds.Size).Intersect(visible);
        if(Waveform is null || area.Width <= 0) return;
        using(context.PushClip(new Rect(Bounds.Size))) {
            if(Limiting?.Lowest < 1) {
                context.DrawGeometry(OverFill, null, MakeShape(area, null));
                context.DrawGeometry(Fill, null, MakeShape(area, Limiting));
            } else {
                context.DrawGeometry(Fill, null, MakeShape(area, null));
            }

            // The dots have to stay where they are as this is scrolled.
            double left = Math.Floor(area.Left / (Dot + Gap)) * (Dot + Gap);
            foreach(double ceiling in new[] { Limiter.Ceiling, -Limiter.Ceiling }) {
                double y = Math.Floor(FindY(ceiling)) + 0.5;
                context.DrawLine(ceilingPen, new Point(left, y), new Point(area.Right, y));
            }
        }
    }

    // Returns the shape of the sound, after what "limiting" does to it, if that isn't null. It has
    // a point above and below the middle for each pixel across.
    StreamGeometry MakeShape(Rect area, LimiterCurve limiting) {
        int first = (int)area.Left, count = (int)Math.Ceiling(area.Right) - first + 1;
        double secondsPerPixel = Waveform.Seconds / Bounds.Width;
        var ranges = new (double Low, double High)[count];
        for(int i = 0; i < count; i++) {
            double start = (first + i) * secondsPerPixel;
            ranges[i] = Waveform.FindRange(start, start + secondsPerPixel, limiting);
        }

        // Silence is still a thin line.
        var shape = new StreamGeometry();
        using(StreamGeometryContext drawing = shape.Open()) {
            drawing.BeginFigure(new Point(first, Bounds.Height / 2), isFilled: true);
            for(int i = 0; i < count; i++) {
                drawing.LineTo(new Point(first + i, FindY(ranges[i].High * Level) - 0.5));
            }
            for(int i = count - 1; i >= 0; i--) {
                drawing.LineTo(new Point(first + i, FindY(ranges[i].Low * Level) + 0.5));
            }
            drawing.EndFigure(isClosed: true);
        }
        return shape;
    }
}
