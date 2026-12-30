// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Slides what is in it up from its lower edge when it is opened, and down again when it is closed,
// while whatever is over it makes room.

using System;
using Avalonia;
using Avalonia.Controls;

public class SlidePanel: Decorator {
    // How many seconds it takes, and the most of that which one frame can use. The first frame is
    // slow, as it makes what is in the panel, and would otherwise be nearly all of it.
    const double Seconds = 0.18, LongestStep = 0.03;

    public static readonly StyledProperty<bool> IsOpenProperty =
        AvaloniaProperty.Register<SlidePanel, bool>(nameof(IsOpen));

    // How far open it is, from 0 to 1, and when the last frame was, or null before the first.
    double opened;
    TimeSpan? last;
    bool isWaiting;

    public SlidePanel() {
        ClipToBounds = true;
    }

    public bool IsOpen {
        get => GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    // Whether it has got to where it is going.
    public bool IsStill => opened == (IsOpen ? 1 : 0);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
        base.OnPropertyChanged(change);
        if(change.Property == IsOpenProperty) {
            // A second click while it goes away isn't for anything in it.
            IsHitTestVisible = IsOpen;
            last = null;
            WaitForFrame();
            Show();
        } else if(change.Property == ChildProperty) {
            Show();
        }
    }

    void WaitForFrame() {
        if(isWaiting || IsStill) return;
        if(TopLevel.GetTopLevel(this) is not TopLevel window) {
            opened = IsOpen ? 1 : 0;
            return;
        }
        isWaiting = true;
        window.RequestAnimationFrame(time => {
            isWaiting = false;
            double step = last is null ? 0 : (time - last.Value).TotalSeconds;
            last = time;
            step = Math.Min(step, LongestStep) / Seconds;
            opened = Math.Clamp(opened + (IsOpen ? step : -step), 0, 1);
            Show();
            WaitForFrame();
        });
    }

    // Nothing in it can have the focus once it is closed.
    void Show() {
        if(Child is not null) Child.IsVisible = IsOpen || opened > 0;
        InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size available) {
        if(Child is null) return default;
        Child.Measure(available.WithHeight(double.PositiveInfinity));
        Size size = Child.DesiredSize;
        // It starts and stops gently.
        double share = opened * opened * (3 - 2 * opened);
        return size.WithHeight(Math.Round(size.Height * share));
    }

    // All of it keeps its height, and what doesn't fit yet is under the lower edge.
    protected override Size ArrangeOverride(Size final) {
        Child?.Arrange(new Rect(0, 0, final.Width, Child.DesiredSize.Height));
        return final;
    }
}
