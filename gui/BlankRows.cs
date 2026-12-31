// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The blank lines in one place of the script, each in a row of its own, while View > Blank Lines is
// on. One of them can have the cursor. They are drawn by one control, as a long script has hundreds
// of these places. MainWindow says how many there are, and does what the keys do.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

public class BlankRows: Control {
    public static readonly StyledProperty<int> CountProperty =
        AvaloniaProperty.Register<BlankRows, int>(nameof(Count));

    public static readonly StyledProperty<IBrush> RuleProperty =
        AvaloniaProperty.Register<BlankRows, IBrush>(nameof(Rule));

    // The colors of the bar at the side of the line with the cursor, and of the cursor.
    public static readonly StyledProperty<IBrush> BarProperty =
        AvaloniaProperty.Register<BlankRows, IBrush>(nameof(Bar));

    public static readonly StyledProperty<IBrush> CursorBrushProperty =
        AvaloniaProperty.Register<BlankRows, IBrush>(nameof(CursorBrush));

    // The color of the bar at the side of all the lines, or null if they have none.
    public static readonly StyledProperty<IBrush> ReadyBarProperty =
        AvaloniaProperty.Register<BlankRows, IBrush>(nameof(ReadyBar));

    public static readonly StyledProperty<double> RowHeightProperty =
        AvaloniaProperty.Register<BlankRows, double>(nameof(RowHeight), 22);

    // Where the text of the entries starts, after the bar.
    const double TextLeft = 18, BarWidth = 4;

    // Turns the cursor on and off while this has the focus.
    readonly DispatcherTimer blinking = new() { Interval = TimeSpan.FromSeconds(0.5) };
    bool isCursorOn;
    int index;

    static BlankRows() {
        FocusableProperty.OverrideDefaultValue<BlankRows>(true);
        CursorProperty.OverrideDefaultValue<BlankRows>(new Cursor(StandardCursorType.Ibeam));
        AffectsMeasure<BlankRows>(CountProperty, RowHeightProperty);
        AffectsRender<BlankRows>(CountProperty, RowHeightProperty, RuleProperty, BarProperty,
                                 CursorBrushProperty, ReadyBarProperty);
    }

    public BlankRows() {
        KeyboardNavigation.SetIsTabStop(this, false);
        blinking.Tick += (_, _) => {
            isCursorOn = !isCursorOn;
            InvalidateVisual();
        };
    }

    public int Count { get => GetValue(CountProperty); set => SetValue(CountProperty, value); }

    public double RowHeight {
        get => GetValue(RowHeightProperty);
        set => SetValue(RowHeightProperty, value);
    }

    public IBrush Rule { get => GetValue(RuleProperty); set => SetValue(RuleProperty, value); }

    public IBrush Bar { get => GetValue(BarProperty); set => SetValue(BarProperty, value); }

    public IBrush ReadyBar {
        get => GetValue(ReadyBarProperty);
        set => SetValue(ReadyBarProperty, value);
    }

    public IBrush CursorBrush {
        get => GetValue(CursorBrushProperty);
        set => SetValue(CursorBrushProperty, value);
    }

    // Which of the lines the cursor is in, from 0.
    public int Index {
        get => index;
        set {
            index = Math.Clamp(value, 0, Math.Max(Count - 1, 0));
            ShowCursor();
        }
    }

    // Where that line is on this control.
    public Rect Line => new(0, Index * RowHeight, Bounds.Width, RowHeight);

    protected override Size MeasureOverride(Size availableSize) => new(0, Count * RowHeight);

    public override void Render(DrawingContext context) {
        // This is for clicks.
        context.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        for(int i = 1; i <= Count; i++) {
            context.DrawRectangle(Rule, null, new Rect(0, i * RowHeight - 1, Bounds.Width, 1));
        }
        if(ReadyBar is not null) {
            context.DrawRectangle(ReadyBar, null, new Rect(0, 0, BarWidth, Bounds.Height));
        }
        if(!IsFocused || Count == 0) return;
        context.DrawRectangle(Bar, null, Line.WithWidth(BarWidth));
        if(isCursorOn) {
            context.DrawRectangle(CursorBrush, null,
                                  new Rect(TextLeft, Line.Y + 2, 1, RowHeight - 5));
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e) {
        base.OnPointerPressed(e);
        if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || !Focusable) return;
        Index = (int)(e.GetPosition(this).Y / RowHeight);
        Focus();
        e.Handled = true;
    }

    protected override void OnGotFocus(FocusChangedEventArgs e) {
        base.OnGotFocus(e);
        ShowCursor();
        blinking.Start();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e) {
        base.OnLostFocus(e);
        blinking.Stop();
        InvalidateVisual();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) {
        base.OnDetachedFromVisualTree(e);
        blinking.Stop();
    }

    // Shows the cursor for a whole blink, as after it moves.
    void ShowCursor() {
        isCursorOn = true;
        if(blinking.IsEnabled) {
            blinking.Stop();
            blinking.Start();
        }
        InvalidateVisual();
    }
}
