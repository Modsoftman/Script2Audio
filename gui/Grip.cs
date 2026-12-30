// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The raised piece in the middle of something that can be dragged. It is long, with its corners cut
// off, and has diagonal grooves across it. It can have a glow on both sides, along the line that it
// is on. While it is held, light runs from its middle through the grooves and out along the glow.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

// This is as long as the glow can be. The piece itself always has the same size.
public class Grip: Control {
    // How long and how deep the piece is, with a pixel each way for its shadow.
    const double Length = 53, Depth = 10;

    // How far each corner is cut off, along the grip and across it.
    const double Along = 7, Across = 3;

    // How far apart the grooves are, and how far they stay from the ends.
    const double Spacing = 4, Inset = 8;

    // How far the glow goes from the middle.
    const double Reach = 253;

    // The light that runs outwards: how far apart its bands are, how many pixels it moves in a
    // second, and how many seconds the glow takes to pulse once.
    const double BandSpacing = 44, Speed = 70, PulseSeconds = 1.4;

    // The light comes from the top left, whatever the colors.
    static readonly IBrush Shadow = new SolidColorBrush(Colors.Black, 0.1);
    static readonly IBrush Shine = new SolidColorBrush(Colors.White, 0.25);

    public static readonly StyledProperty<IBrush> FillProperty =
        AvaloniaProperty.Register<Grip, IBrush>(nameof(Fill));
    public static readonly StyledProperty<IBrush> LineProperty =
        AvaloniaProperty.Register<Grip, IBrush>(nameof(Line));
    public static readonly StyledProperty<IBrush> GlowProperty =
        AvaloniaProperty.Register<Grip, IBrush>(nameof(Glow));
    public static readonly StyledProperty<IBrush> LightProperty =
        AvaloniaProperty.Register<Grip, IBrush>(nameof(Light));
    public static readonly StyledProperty<double> GlowDepthProperty =
        AvaloniaProperty.Register<Grip, double>(nameof(GlowDepth));
    public static readonly StyledProperty<bool> IsUprightProperty =
        AvaloniaProperty.Register<Grip, bool>(nameof(IsUpright));
    public static readonly StyledProperty<bool> IsHeldProperty =
        AvaloniaProperty.Register<Grip, bool>(nameof(IsHeld));

    // When the animation started, or null before its first frame, and how many seconds it has run.
    TimeSpan? started;
    double seconds;
    bool isWaiting;

    static Grip() {
        AffectsRender<Grip>(FillProperty, LineProperty, GlowProperty, LightProperty,
                            GlowDepthProperty, IsUprightProperty, IsHeldProperty);
    }

    public IBrush Fill {
        get => GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    // The color of its outline and its grooves.
    public IBrush Line {
        get => GetValue(LineProperty);
        set => SetValue(LineProperty, value);
    }

    // The color of the glow, or null if there is none.
    public IBrush Glow {
        get => GetValue(GlowProperty);
        set => SetValue(GlowProperty, value);
    }

    // The color of the light that runs through it while it is held.
    public IBrush Light {
        get => GetValue(LightProperty);
        set => SetValue(LightProperty, value);
    }

    // How thick the glow is.
    public double GlowDepth {
        get => GetValue(GlowDepthProperty);
        set => SetValue(GlowDepthProperty, value);
    }

    public bool IsUpright {
        get => GetValue(IsUprightProperty);
        set => SetValue(IsUprightProperty, value);
    }

    // Whether it is being dragged, which animates it.
    public bool IsHeld {
        get => GetValue(IsHeldProperty);
        set => SetValue(IsHeldProperty, value);
    }

    protected override Size MeasureOverride(Size available) {
        return IsUpright ? new Size(Depth, Length) : new Size(Length, Depth);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
        base.OnPropertyChanged(change);
        if(change.Property != IsHeldProperty || !IsHeld) return;
        started = null;
        seconds = 0;
        WaitForFrame();
    }

    void WaitForFrame() {
        // A frame that was asked for the last time that it was held can still come.
        if(isWaiting || TopLevel.GetTopLevel(this) is not TopLevel window) return;
        isWaiting = true;
        window.RequestAnimationFrame(time => {
            isWaiting = false;
            if(!IsHeld) return;
            started ??= time;
            seconds = (time - started.Value).TotalSeconds;
            InvalidateVisual();
            WaitForFrame();
        });
    }

    // How bright the light is at a distance from the middle, from 0 to 1.
    double FindLight(double distance) {
        double wave = (1 + Math.Cos(2 * Math.PI * (distance - seconds * Speed) / BandSpacing)) / 2;
        // It comes up gently.
        return IsHeld ? wave * wave * Math.Min(1, seconds * 4) : 0;
    }

    // Returns what draws a line of the light that is this bright, from 0 to 1.
    Pen MakeLight(double strength) =>
        new(new SolidColorBrush(((ISolidColorBrush)Light).Color, strength), 1.5);

    // Everything is drawn as if the grip was lying down, and At turns it for one that is upright.
    Point At(double along, double across) =>
        IsUpright ? new Point(across, along) : new Point(along, across);

    public override void Render(DrawingContext context) {
        double length = IsUpright ? Bounds.Height : Bounds.Width;
        if(Glow is not null) DrawGlow(context, length);
        // On whole pixels, its outline is sharp.
        double start = Math.Round((length - Length) / 2);
        Point corner = At(start, 0);
        using(context.PushTransform(Matrix.CreateTranslation(corner.X, corner.Y))) {
            DrawPiece(context);
        }
    }

    void DrawGlow(DrawingContext context, double length) {
        double middle = length / 2, reach = Math.Min(Reach, middle);
        double top = (Depth - 1 - GlowDepth) / 2, bottom = top + GlowDepth;
        var area = new Rect(At(middle - reach, top), At(middle + reach, bottom));
        var fading = new LinearGradientBrush {
            StartPoint = RelativePoint.TopLeft,
            EndPoint = new RelativePoint(At(1, 0), RelativeUnit.Relative),
            GradientStops = {
                new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.Black, 0.44),
                new GradientStop(Colors.Black, 0.56), new GradientStop(Colors.Transparent, 1),
            },
        };
        double pulse = IsHeld ? 0.15 * Math.Sin(2 * Math.PI * seconds / PulseSeconds) : 0;
        using(context.PushClip(area))
        using(context.PushOpacityMask(fading, area)) {
            using(context.PushOpacity(0.4 + pulse)) context.FillRectangle(Glow, area);
            if(!IsHeld) return;
            // These slant like the grooves, and carry on from them.
            for(double x = Length / 2 - Inset; x < reach; x += Spacing) {
                Pen light = MakeLight(0.8 * FindLight(x));
                foreach(double place in new[] { middle - x, middle + x }) {
                    context.DrawLine(light, At(place - GlowDepth / 2, bottom),
                                     At(place + GlowDepth / 2, top));
                }
            }
        }
    }

    void DrawPiece(DrawingContext context) {
        // The outline is in the middle of its pixels.
        double far = Length - 1.5, low = Depth - 1.5;
        Point[] corners = [
            At(0.5 + Along, 0.5), At(far - Along, 0.5),
            At(far, Across), At(far, low - Across + 0.5),
            At(far - Along, low), At(0.5 + Along, low),
            At(0.5, low - Across + 0.5), At(0.5, Across),
        ];
        var shape = new StreamGeometry();
        using(StreamGeometryContext outline = shape.Open()) {
            outline.BeginFigure(corners[0], isFilled: true);
            foreach(Point corner in corners[1..]) outline.LineTo(corner);
            outline.EndFigure(isClosed: true);
        }
        var rounding = new LinearGradientBrush {
            StartPoint = RelativePoint.TopLeft,
            EndPoint = new RelativePoint(At(0, 1), RelativeUnit.Relative),
            GradientStops = {
                new GradientStop(Color.FromArgb(70, 255, 255, 255), 0),
                new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.45),
                new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.55),
                new GradientStop(Color.FromArgb(22, 0, 0, 0), 1),
            },
        };
        using(context.PushTransform(Matrix.CreateTranslation(1, 1))) {
            context.DrawGeometry(Shadow, null, shape);
        }
        context.DrawGeometry(Fill, null, shape);
        context.DrawGeometry(rounding, null, shape);
        context.DrawGeometry(null, new Pen(Line), shape);

        // Each groove is dark, with light on its lower edge.
        double length = Length - 1, top = 2, bottom = Depth - 3, slant = bottom - top;
        int last = (int)((length - 2 * Inset - slant) / Spacing);
        double start = (length - slant - last * Spacing) / 2;
        for(int i = 0; i <= last; i++) {
            double x = start + i * Spacing;
            Point from = At(x, bottom), to = At(x + slant, top);
            context.DrawLine(new Pen(Shine), At(x + 1, bottom), At(x + slant + 1, top));
            context.DrawLine(new Pen(Line), from, to);
            if(!IsHeld) continue;
            double distance = Math.Abs(x + slant / 2 - length / 2);
            context.DrawLine(MakeLight(FindLight(distance)), from, to);
        }
    }
}
