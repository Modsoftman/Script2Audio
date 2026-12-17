// SPDX-License-Identifier: MIT
//
// A bar that stands for the whole of a sound file, with a grip at each end to drag inwards. What is
// between the grips is played, and the rest is trimmed. The arrow keys move a grip too.

using System;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;

public class TrimBar: Panel {
    // How long the file is, in seconds, or null if it isn't known. The bar can't be used then.
    public static readonly StyledProperty<double?> LengthProperty =
        AvaloniaProperty.Register<TrimBar, double?>(nameof(Length));

    // The two trims, as they are in the script: in seconds, and empty if there is none.
    public static readonly StyledProperty<string> TrimStartProperty =
        AvaloniaProperty.Register<TrimBar, string>(
            nameof(TrimStart), "", defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<string> TrimEndProperty =
        AvaloniaProperty.Register<TrimBar, string>(
            nameof(TrimEnd), "", defaultBindingMode: BindingMode.TwoWay);

    const double GripWidth = 10, TrackHeight = 8;

    // Trims are set in steps of this many seconds, and at least one step of the sound is kept.
    const double Step = 0.01;

    readonly Border track = MakePart("track"), kept = MakePart("kept");
    readonly Border startGrip = MakePart("grip"), endGrip = MakePart("grip");

    // The grip being dragged, or null, and how far the pointer is from the cut that it makes.
    Border dragged;
    double dragOffset;

    static TrimBar() {
        AffectsArrange<TrimBar>(LengthProperty, TrimStartProperty, TrimEndProperty);
    }

    public TrimBar() {
        // Without a background, only the parts would notice the pointer.
        Background = Avalonia.Media.Brushes.Transparent;
        startGrip.Focusable = endGrip.Focusable = true;
        AutomationProperties.SetName(startGrip, "Trim start");
        AutomationProperties.SetName(endGrip, "Trim end");
        Children.AddRange([track, kept, startGrip, endGrip]);
        IsEnabled = false;
    }

    public double? Length {
        get => GetValue(LengthProperty);
        set => SetValue(LengthProperty, value);
    }

    public string TrimStart {
        get => GetValue(TrimStartProperty);
        set => SetValue(TrimStartProperty, value);
    }

    public string TrimEnd {
        get => GetValue(TrimEndProperty);
        set => SetValue(TrimEndProperty, value);
    }

    // The room between the grips when nothing is trimmed.
    double TrackWidth => Math.Max(1, Bounds.Width - 2 * GripWidth);

    static Border MakePart(string name) {
        var part = new Border();
        part.Classes.Add(name);
        return part;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
        base.OnPropertyChanged(change);
        if(change.Property == LengthProperty) IsEnabled = Length > 0;
    }

    // The grips are outside what is kept, so that they never cover each other.
    protected override Size ArrangeOverride(Size size) {
        double width = Math.Max(1, size.Width - 2 * GripWidth);
        double left = 0, right = width;
        if(Length is double length and > 0) {
            left = Read(TrimStart, length) / length * width;
            right = width - Read(TrimEnd, length) / length * width;
        }
        double top = (size.Height - TrackHeight) / 2;
        track.Arrange(new Rect(GripWidth, top, width, TrackHeight));
        kept.Arrange(new Rect(GripWidth + left, top, Math.Max(0, right - left), TrackHeight));
        startGrip.Arrange(new Rect(left, 0, GripWidth, size.Height));
        endGrip.Arrange(new Rect(GripWidth + right, 0, GripWidth, size.Height));
        return size;
    }

    // Returns the seconds in "text", as far as they can be shown on a bar of "length" seconds.
    static double Read(string text, double length) {
        double seconds = SoundSampler.ReadNumber(text ?? "") ?? 0;
        return double.IsNaN(seconds) ? 0 : Math.Clamp(seconds, 0, length);
    }

    // Trims "seconds" at the end that "grip" is for, or as near to it as the other trim allows.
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

    // A press anywhere on the bar brings the nearer grip there, as it does on a slider.
    protected override void OnPointerPressed(PointerPressedEventArgs e) {
        base.OnPointerPressed(e);
        if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        double x = e.GetPosition(this).X;
        double fromStart = x - startGrip.Bounds.Right, fromEnd = x - endGrip.Bounds.Left;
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
        double seconds = (x - dragOffset - GripWidth) / TrackWidth * (Length ?? 0);
        Trim(dragged, dragged == startGrip ? seconds : (Length ?? 0) - seconds);
    }

    protected override void OnKeyDown(KeyEventArgs e) {
        base.OnKeyDown(e);
        if(e.Key is not (Key.Left or Key.Right) || e.KeyModifiers != KeyModifiers.None ||
           e.Source is not Border grip || Length is not double length) return;
        bool isStart = grip == startGrip;
        double now = Read(isStart ? TrimStart : TrimEnd, length);
        Trim(grip, (e.Key == Key.Right) == isStart ? now + Step : now - Step);
        e.Handled = true;
    }
}
