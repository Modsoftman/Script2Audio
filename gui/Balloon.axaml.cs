// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The balloon of the tutorial: a round box with a tail that points at what it explains. It is on a
// canvas over the whole window, and finds its own place there.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;

public class Balloon: UserControl {
    // How far the balloon is from what it points at, and from the edges of the window, at least.
    const double TailLength = 16, Gap = 8;

    const double Radius = 12, TailWidth = 18;

    // How far the outline is drawn from the corner of its own control. The effect that makes the
    // shadow would cut off anything above or left of that, such as the tail.
    const double Inset = 40;

    // Where it is, next to what it points at.
    enum Side { Below, Above, Left, Right }

    readonly Path shape;
    (Side Side, Point Tail, Size Size) drawn;

    public Balloon() {
        AvaloniaXamlLoader.Load(this);
        shape = this.FindControl<Path>("Shape");
        Canvas.SetLeft(shape, -Inset);
        Canvas.SetTop(shape, -Inset);
        this.FindControl<Button>("CloseButton").Click += (_, _) => Closed?.Invoke();
        Previous.Click += (_, _) => PreviousChosen?.Invoke();
        Next.Click += (_, _) => NextChosen?.Invoke();
    }

    // Raised by its buttons.
    public event Action Closed, PreviousChosen, NextChosen;

    public Button Previous => this.FindControl<Button>("PreviousButton");
    public Button Next => this.FindControl<Button>("NextButton");

    // Shows "text", and "count", which says where in the tour it is, or is empty. "hasPrevious" is
    // whether there is anything before it, and "isLast" whether there is nothing after it.
    public void Show(string text, string count, bool hasPrevious, bool isLast) {
        this.FindControl<TextBlock>("TipText").Text = text;
        this.FindControl<TextBlock>("CountText").Text = count;
        Previous.IsEnabled = hasPrevious;
        Next.Content = isLast ? "Finish" : "Next ▶";
    }

    // Moves it next to "target", a part of a canvas of size "area", where all of it can be seen:
    // below that if there is room, or else above or beside it.
    public void PointAt(Rect target, Size area) {
        Measure(Size.Infinity);
        Size size = DesiredSize;
        if(size.Width == 0) return;
        Side side = new[] { Side.Below, Side.Above, Side.Left, Side.Right }.FirstOrDefault(HasRoom);

        // It points near the start of something wide, as that is where people read from.
        var end = new Point(target.X + Math.Min(target.Width / 2, 60),
                            target.Y + Math.Min(target.Height / 2, 60));
        end = side switch {
            Side.Below => end.WithY(target.Bottom),
            Side.Above => end.WithY(target.Top),
            Side.Left  => end.WithX(target.Left),
            _          => end.WithX(target.Right),
        };
        Point place = side switch {
            Side.Below => new Point(end.X - size.Width / 4, end.Y + TailLength),
            Side.Above => new Point(end.X - size.Width / 4, end.Y - TailLength - size.Height),
            Side.Left  => new Point(end.X - TailLength - size.Width, end.Y - size.Height / 3),
            _          => new Point(end.X + TailLength, end.Y - size.Height / 3),
        };
        place = new Point(Fit(place.X, size.Width, area.Width),
                          Fit(place.Y, size.Height, area.Height));
        // Setting the same again would lay the window out again, which calls this.
        if(Canvas.GetLeft(this) != place.X) Canvas.SetLeft(this, place.X);
        if(Canvas.GetTop(this) != place.Y) Canvas.SetTop(this, place.Y);
        Draw(side, end - place, size);

        bool HasRoom(Side side) => side switch {
            Side.Below => target.Bottom + TailLength + size.Height + Gap <= area.Height,
            Side.Above => target.Top - TailLength - size.Height - Gap >= 0,
            Side.Left  => target.Left - TailLength - size.Width - Gap >= 0,
            _          => target.Right + TailLength + size.Width + Gap <= area.Width,
        };

        static double Fit(double start, double length, double room) {
            return Math.Round(Math.Max(Gap, Math.Min(start, room - length - Gap)));
        }
    }

    // Draws the outline, of size "size", with a tail to "tail" from the side that faces that.
    // "side" is where the balloon is.
    void Draw(Side side, Point tail, Size size) {
        if(drawn == (side, tail, size)) return;
        drawn = (side, tail, size);
        double right = size.Width, bottom = size.Height;
        // The middle of where the tail starts, clear of the round corners.
        const double half = TailWidth / 2, clear = Radius + half;
        double x = Math.Clamp(tail.X, clear, right - clear);
        double y = Math.Clamp(tail.Y, clear, Math.Max(clear, bottom - clear));
        // In a very small window the balloon may have to cover what it is about.
        bool hasTail = !new Rect(size).Contains(tail);

        var geometry = new StreamGeometry {
            Transform = new TranslateTransform(Inset, Inset),
        };
        using(StreamGeometryContext context = geometry.Open()) {
            context.BeginFigure(new Point(Radius, 0), isFilled: true);
            if(side == Side.Below) AddTail(new Point(x - half, 0), new Point(x + half, 0));
            context.LineTo(new Point(right - Radius, 0));
            AddCorner(new Point(right, Radius));
            if(side == Side.Left) AddTail(new Point(right, y - half), new Point(right, y + half));
            context.LineTo(new Point(right, bottom - Radius));
            AddCorner(new Point(right - Radius, bottom));
            if(side == Side.Above) {
                AddTail(new Point(x + half, bottom), new Point(x - half, bottom));
            }
            context.LineTo(new Point(Radius, bottom));
            AddCorner(new Point(0, bottom - Radius));
            if(side == Side.Right) AddTail(new Point(0, y + half), new Point(0, y - half));
            context.LineTo(new Point(0, Radius));
            AddCorner(new Point(Radius, 0));
            context.EndFigure(isClosed: true);

            void AddCorner(Point to) {
                context.ArcTo(to, new Size(Radius, Radius), 0, false, SweepDirection.Clockwise);
            }

            void AddTail(Point from, Point to) {
                if(!hasTail) return;
                context.LineTo(from);
                context.LineTo(tail);
                context.LineTo(to);
            }
        }
        shape.Data = geometry;
    }
}
