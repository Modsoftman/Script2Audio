// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The logo, drawn so that the head can speak: its mouth opens and closes, and the sound leaves it
// in waves. After a few seconds, a second head comes in from the right. The first makes room for
// her, and the two go on talking across the page. The shapes of the page and the first head are
// those of logo.svg, so change them here too if that changes.

using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

public class SpeakingLogo: Control {
    // What the logo shows of its drawing, as in the SVG.
    static readonly Rect Box = new(-12, 10, 240, 240);

    static readonly Geometry Page = Geometry.Parse(
        "M60 16H158L208 66V232Q208 244 196 244H60Q48 244 48 232V28Q48 16 60 16Z");
    static readonly Geometry Corner = Geometry.Parse("M158 16V58Q158 66 166 66H208Z");
    static readonly Geometry Text = Geometry.Parse("M78 56H126M78 82H176");
    static readonly IBrush PageBrush = Brushes.White, HeadBrush = Brush.Parse("#2F7DE1"),
                           CornerBrush = Brush.Parse("#A9C8F2");
    static readonly IPen Outline = new Pen(Brush.Parse("#14305C"), 10,
                                           lineJoin: PenLineJoin.Round);
    static readonly IPen TextPen = new Pen(CornerBrush, 12, lineCap: PenLineCap.Round);
    static readonly IPen HeadEdge = new Pen(PageBrush, 12.2, lineJoin: PenLineJoin.Round);
    static readonly Color WaveColor = Color.Parse("#D93A3A"), HerWaveColor = Color.Parse("#8E3FB0");
    static readonly Geometry Hair = Geometry.Parse(
        "M58 -7C22 -9 -9 15 -9 54C-9 84 -10 104 -24 120H30C37 104 31 90 35 74C39 57 48 47 62 42" +
        "C76 37 88 38 95 33C91 8 80 -5 58 -7Z");
    // Where her hair meets her face, as in Hair.
    static readonly Geometry HairLine = Geometry.Parse(
        "M30 120C37 104 31 90 35 74C39 57 48 47 62 42C76 37 88 38 95 33");
    static readonly IPen HairPen = new Pen(Brushes.White, 5);

    // How big the heads are next to their shapes, how high they are, and where the middle of one is
    // in its shape and its mouth from there.
    const double HeadScale = 1.15, HeadTop = 104, HeadMiddle = 54, MouthReach = 47, MouthY = 200;

    // Where the middle of each head is, first and in the end. Then they are as far from the page.
    const double HisStart = 72, HisEnd = -4, HerStart = 860, HerEnd = 260;

    // When she comes, and how long that takes, in seconds.
    const double Arrival = 4, ArrivalSeconds = 4.5;

    // How far from a mouth the waves start and go, at first and when they have to cross, and how
    // far they are apart and move in a second.
    const double FirstWave = 22, LastWave = 84, LastCrossing = 132, WaveSpacing = 17,
                 WaveSpeed = 62;

    // How many seconds she is behind him in the same speech, so that they take turns now and then
    // and otherwise talk at once.
    const double Behind = 2.6;

    // How long it has been speaking.
    public double Seconds {
        get => seconds;
        set {
            seconds = value;
            InvalidateVisual();
        }
    }
    double seconds;

    // Returns how loud he speaks at a time, from 0 to 1: in syllables, some of them stronger, with
    // a pause after every few words.
    public static double LevelAt(double seconds) {
        if(seconds <= 0) return 0;
        double syllable = Math.Abs(Math.Sin(seconds * 9.5 + Math.Sin(seconds * 2.3)));
        double stress = 0.7 + 0.3 * Math.Sin(seconds * 4.1);
        double phrase = Math.Clamp(4 * (Math.Sin(seconds * 1.5) + 0.75), 0, 1);
        return syllable * stress * phrase;
    }

    // Returns how far she has come, from 0 to 1. He makes room at the same time.
    public static double ArrivalAt(double seconds) {
        double part = Math.Clamp((seconds - Arrival) / ArrivalSeconds, 0, 1);
        return part * part * (3 - 2 * part);
    }

    static double HerLevelAt(double seconds) =>
        seconds < Arrival + ArrivalSeconds ? 0 : LevelAt(seconds - Behind);

    // Returns the same as LevelAt for whoever is on the right.
    public static double RightLevelAt(double seconds) =>
        seconds < Arrival + ArrivalSeconds ? LevelAt(seconds) : HerLevelAt(seconds);

    public override void Render(DrawingContext context) {
        double scale = Math.Min(Bounds.Width / Box.Width, Bounds.Height / Box.Height);
        using var all = context.PushTransform(
            Matrix.CreateTranslation(-Box.X, -Box.Y) * Matrix.CreateScale(scale, scale));
        context.DrawGeometry(PageBrush, Outline, Page);
        context.DrawGeometry(CornerBrush, Outline, Corner);
        context.DrawGeometry(null, TextPen, Text);

        double arrival = ArrivalAt(seconds);
        double his = HisStart + (HisEnd - HisStart) * arrival;
        double hers = HerStart + (HerEnd - HerStart) * arrival;
        DrawHead(context, his, 1, LevelAt(seconds), false);
        if(arrival > 0) DrawHead(context, hers, -1, HerLevelAt(seconds), true);

        double last = LastWave + (LastCrossing - LastWave) * arrival;
        DrawWaves(context, his, 1, last, LevelAt, WaveColor);
        if(arrival == 1) DrawWaves(context, hers, -1, last, HerLevelAt, HerWaveColor);
    }

    // "middle" is where the middle of the head is, and "side" is 1 if it looks to the right, or -1
    // for the left.
    static void DrawHead(DrawingContext context, double middle, int side, double open,
                         bool hasLongHair) {
        Geometry head = MakeHead(open);
        using var place = context.PushTransform(
            Matrix.CreateTranslation(-HeadMiddle, 0) *
            Matrix.CreateScale(HeadScale * side, HeadScale) *
            Matrix.CreateTranslation(middle, HeadTop));
        if(hasLongHair) context.DrawGeometry(null, HeadEdge, Hair);
        context.DrawGeometry(null, HeadEdge, head);
        context.DrawGeometry(HeadBrush, null, head);
        if(hasLongHair) {
            context.DrawGeometry(HeadBrush, null, Hair);
            context.DrawGeometry(null, HairPen, HairLine);
        }
    }

    // Returns the head with its mouth this far open, from 0 to 1. The jaw turns in the corner of
    // the mouth, so the chin moves less than the lip.
    static Geometry MakeHead(double open) {
        double lip = 14 * open - 8, chin = lip / 2;
        return Geometry.Parse(string.Create(CultureInfo.InvariantCulture,
            $"M20 120V98C7 86 0 69 0 50C0 20 22 0 50 0C76 0 92 15 94 37Q94 43 97 48L107 64" +
            $"Q109 70 103 71L97 72L99 80L76 85L96 {93 + lip}Q97 {96 + lip} 95 {99 + lip}" +
            $"C96 {107 + chin} 91 {111 + chin} 83 {111 + chin}H68V120Z"));
    }

    // Draws the waves from the mouth of a head, with "middle" and "side" as for DrawHead. Each is
    // as strong as the sound was when it left the mouth.
    void DrawWaves(DrawingContext context, double middle, int side, double last,
                   Func<double, double> levelAt, Color color) {
        double first = seconds * WaveSpeed % WaveSpacing;
        for(double radius = FirstWave + first; radius < last; radius += WaveSpacing) {
            double way = (radius - FirstWave) / (last - FirstWave);
            double level = levelAt(seconds - (radius - FirstWave) / WaveSpeed);
            double strength = Math.Min(1, 1.5 * level) * Math.Min(1, 5 * way) *
                              Math.Min(1, 3 * (1 - way));
            if(strength < 0.02) continue;
            // They go up and down by as much as those of the logo.
            double x = middle + side * (MouthReach + radius * Math.Cos(Math.PI / 6));
            double y = radius / 2;
            var arc = new StreamGeometry();
            using(StreamGeometryContext path = arc.Open()) {
                path.BeginFigure(new Point(x, MouthY - y), isFilled: false);
                path.ArcTo(new Point(x, MouthY + y), new Size(radius, radius), 0, false,
                           side > 0 ? SweepDirection.Clockwise : SweepDirection.CounterClockwise);
                path.EndFigure(isClosed: false);
            }
            var pen = new Pen(new SolidColorBrush(color, strength), 9.5, lineCap: PenLineCap.Round);
            context.DrawGeometry(null, pen, arc);
        }
    }
}
