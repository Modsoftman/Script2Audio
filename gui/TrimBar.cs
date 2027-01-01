// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The waveform of a whole sound file, with a grip at each end to drag inwards. A grip is a thin
// line down the waveform, with a handle above it. What is between the lines is played, and the rest
// is trimmed. The arrow keys move a grip too.

using System;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;

public class TrimBar: Panel {
    // What the file sounds like, or null if it isn't known. The bar can't be used then.
    public static readonly StyledProperty<Waveform> WaveformProperty =
        AvaloniaProperty.Register<TrimBar, Waveform>(nameof(Waveform));

    // The two trims, as they are in the script: in seconds, and empty if there is none.
    public static readonly StyledProperty<string> TrimStartProperty =
        AvaloniaProperty.Register<TrimBar, string>(nameof(TrimStart), "");
    public static readonly StyledProperty<string> TrimEndProperty =
        AvaloniaProperty.Register<TrimBar, string>(nameof(TrimEnd), "");

    // Where in the file the sound has got to, in seconds, or null if it isn't playing.
    public static readonly StyledProperty<double?> PlayPositionProperty =
        AvaloniaProperty.Register<TrimBar, double?>(nameof(PlayPosition));

    // The size of a handle, which is a tab with two grooves and a point under it at the line. The
    // grip is as wide all the way down, so that the line is easy to catch.
    const double GripWidth = 13, HandleHeight = 20;

    static readonly Geometry
        Tab = Geometry.Parse("M2,0 H11 Q13,0 13,2 V13 L6.5,20 L0,13 V2 Q0,0 2,0 Z"),
        Grooves = Geometry.Parse("M4.5,4 V11 M8.5,4 V11");

    const double PlayLineWidth = 2;

    // Trims are set in steps of this many seconds, and at least one step of the sound is kept.
    const double Step = 0.01;

    // What the waveform is on.
    readonly Border field = MakePart("field");
    readonly WaveformView view = new();

    // These cover what is trimmed.
    readonly Border startCut = MakePart("cut"), endCut = MakePart("cut");
    readonly Border playLine = MakePart("now");

    // These show the loudest that audio can be.
    readonly Border topGuide = MakePart("guide"), bottomGuide = MakePart("guide");
    readonly Border startGrip = MakeGrip(), endGrip = MakeGrip();

    // The grip being dragged, or null, and how far the pointer is from the cut that it makes.
    Border dragged;
    double dragOffset;

    static TrimBar() {
        AffectsArrange<TrimBar>(WaveformProperty, TrimStartProperty, TrimEndProperty,
                                PlayPositionProperty);
    }

    public TrimBar() {
        // Without a background, only the parts would notice the pointer.
        Background = Brushes.Transparent;
        startGrip.Focusable = endGrip.Focusable = true;
        AutomationProperties.SetName(startGrip, "Trim start");
        AutomationProperties.SetName(endGrip, "Trim end");
        Children.AddRange([field, view, startCut, endCut, topGuide, bottomGuide, playLine,
                           startGrip, endGrip]);
        playLine.IsVisible = IsEnabled = false;
    }

    public Waveform Waveform {
        get => GetValue(WaveformProperty);
        set => SetValue(WaveformProperty, value);
    }

    // What the volume of the sound multiplies it by, which is how high the waveform is drawn.
    public double Level {
        get => view.Level;
        set {
            view.Level = value;
            UpdateLimiting();
        }
    }

    // What the limiter does to what is between the grips, or null until there is a waveform.
    public LimiterCurve Limiting => view.Limiting;

    public string TrimStart {
        get => GetValue(TrimStartProperty);
        set => SetValue(TrimStartProperty, value);
    }

    public string TrimEnd {
        get => GetValue(TrimEndProperty);
        set => SetValue(TrimEndProperty, value);
    }

    public double? PlayPosition {
        get => GetValue(PlayPositionProperty);
        set => SetValue(PlayPositionProperty, value);
    }

    // Where in the file the sound starts. Any silence that an encoder added is never played.
    public double SoundStart => Math.Max(StartSeconds, Waveform?.Padding ?? 0);

    // The trims as they are shown. Both are 0 until there is a waveform.
    public double StartSeconds => Read(TrimStart, Length ?? 0);
    public double EndSeconds => Read(TrimEnd, Length ?? 0);

    // How long the file is, in seconds, or null if it isn't known.
    double? Length => Waveform?.Seconds;

    // How wide the waveform is. There is room for half a handle on each side of it.
    double TrackWidth => Math.Max(1, Bounds.Width - GripWidth);

    // Returns how far across the bar a place in the file is.
    public double FindX(double seconds) {
        double part = Length is double length and > 0 ? seconds / length : 0;
        return GripWidth / 2 + part * TrackWidth;
    }

    static Border MakePart(string name) {
        var part = new Border();
        part.Classes.Add(name);
        return part;
    }

    static Border MakeGrip() {
        Border grip = MakePart("grip"), line = MakePart("line");
        line.Width = 1;
        line.HorizontalAlignment = HorizontalAlignment.Center;
        line.Margin = new Thickness(0, HandleHeight, 0, 0);
        var tab = new Path { Data = Tab, VerticalAlignment = VerticalAlignment.Top };
        var grooves = new Path { Data = Grooves, VerticalAlignment = VerticalAlignment.Top };
        tab.Classes.Add("tab");
        grooves.Classes.Add("grooves");
        grip.Background = Brushes.Transparent;
        grip.Child = new Panel { Children = { line, tab, grooves } };
        return grip;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
        base.OnPropertyChanged(change);
        if(change.Property == PlayPositionProperty) playLine.IsVisible = PlayPosition is not null;
        if(change.Property == WaveformProperty) {
            view.Waveform = Waveform;
            IsEnabled = Length > 0;
        }
        if(change.Property == WaveformProperty || change.Property == TrimStartProperty ||
           change.Property == TrimEndProperty) {
            UpdateLimiting();
        }
    }

    void UpdateLimiting() {
        view.Limiting = Waveform?.FindLimiting(SoundStart, Waveform.Seconds - EndSeconds, Level);
    }

    // The line of each grip is exactly where it cuts.
    protected override Size ArrangeOverride(Size size) {
        double width = Math.Max(1, size.Width - GripWidth), margin = GripWidth / 2;
        double height = Math.Max(0, size.Height - HandleHeight);
        double left = 0, right = width;
        if(Length is double length and > 0) {
            left = StartSeconds / length * width;
            right = width - EndSeconds / length * width;
        }
        field.Arrange(new Rect(margin, HandleHeight, width, height));
        view.Arrange(new Rect(margin, HandleHeight, width, height));
        startCut.Arrange(new Rect(margin, HandleHeight, left, height));
        endCut.Arrange(new Rect(margin + right, HandleHeight, width - right, height));
        topGuide.Arrange(new Rect(margin, HandleHeight, width, 1));
        bottomGuide.Arrange(new Rect(margin, Math.Max(HandleHeight, size.Height - 1), width, 1));
        double played = Length > 0 ? (PlayPosition ?? 0) / Length.Value * width : 0;
        playLine.Arrange(new Rect(margin + played - PlayLineWidth / 2, HandleHeight,
                                  PlayLineWidth, height));
        startGrip.Arrange(new Rect(left, 0, GripWidth, size.Height));
        endGrip.Arrange(new Rect(right, 0, GripWidth, size.Height));
        return size;
    }

    // Returns the seconds in the text, as far as they can be shown on a bar of "length" seconds.
    static double Read(string text, double length) {
        double seconds = SoundSampler.ReadNumber(text ?? "") ?? 0;
        return double.IsNaN(seconds) ? 0 : Math.Clamp(seconds, 0, length);
    }

    // Trims that many seconds at the end that the grip is for, or as near to it as the other trim
    // allows.
    void Trim(Border grip, double seconds) {
        if(Length is not double length) return;
        string other = grip == startGrip ? TrimEnd : TrimStart;
        // These are whole steps. The small amount is for numbers that fall just short of one.
        double most = Math.Floor((length - Read(other, length)) / Step + 1e-6) - 1;
        double steps = Math.Clamp(Math.Round(seconds / Step), 0, Math.Max(0, most));
        string text = steps == 0
            ? "" : (steps * Step).ToString("0.##", CultureInfo.InvariantCulture);
        SetCurrentValue(grip == startGrip ? TrimStartProperty : TrimEndProperty, text);
    }

    // A press anywhere on the bar brings the nearer grip there, as it does on a slider. Grips that
    // overlap can still be told apart, by the side of them that is pressed.
    protected override void OnPointerPressed(PointerPressedEventArgs e) {
        base.OnPointerPressed(e);
        if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        double x = e.GetPosition(this).X;
        double fromStart = x - startGrip.Bounds.Center.X, fromEnd = x - endGrip.Bounds.Center.X;
        dragged = Math.Abs(fromStart) <= Math.Abs(fromEnd) ? startGrip : endGrip;
        bool isOnGrip = dragged.Bounds.Contains(e.GetPosition(this));
        dragOffset = !isOnGrip ? 0 : dragged == startGrip ? fromStart : fromEnd;
        dragged.Focus();
        e.Pointer.Capture(this);
        e.Handled = true;
        if(!isOnGrip) Drag(x);
    }

    protected override void OnPointerMoved(PointerEventArgs e) {
        base.OnPointerMoved(e);
        if(dragged is not null) Drag(e.GetPosition(this).X);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) {
        base.OnPointerReleased(e);
        dragged = null;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) {
        base.OnPointerCaptureLost(e);
        dragged = null;
    }

    void Drag(double x) {
        double seconds = (x - dragOffset - GripWidth / 2) / TrackWidth * (Length ?? 0);
        Trim(dragged, dragged == startGrip ? seconds : (Length ?? 0) - seconds);
    }

    protected override void OnKeyDown(KeyEventArgs e) {
        base.OnKeyDown(e);
        if(e.Key is not (Key.Left or Key.Right) || e.KeyModifiers != KeyModifiers.None ||
           e.Source is not Border grip || Length is not double length) return;
        bool isStart = grip == startGrip;
        double now = Read(isStart ? TrimStart : TrimEnd, length);
        Trim(grip, (e.Key == Key.Right) == isStart ? now + Step : now - Step);
        // It can be out of sight when the waveform is zoomed in.
        UpdateLayout();
        grip.BringIntoView();
        e.Handled = true;
    }
}
