// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The handle over a list at the bottom of the window. The list is as high as what is in it, up to
// a few rows, until the user drags the handle, and then keeps that height. A double-click has it
// fit what is in it again.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

public class ListHandle: Border {
    // How many rows the list shows at most until the user resizes it, and how much of the window
    // it can ever take.
    const int MostRows = 5;
    const double MostOfWindow = 0.6;

    // The least height, for text of the default size.
    const double LeastHeight = 28;

    public static readonly StyledProperty<Control> BoxProperty =
        AvaloniaProperty.Register<ListHandle, Control>(nameof(Box));
    public static readonly StyledProperty<ItemsControl> ListProperty =
        AvaloniaProperty.Register<ListHandle, ItemsControl>(nameof(List));
    public static readonly StyledProperty<string> KindProperty =
        AvaloniaProperty.Register<ListHandle, string>(nameof(Kind));

    // While it is dragged, how high the box would be with the pointer at the top of the window.
    double? held;

    // How high the user has made it since it was last kept, for text of the default size, or null.
    double? resized;

    TopLevel window;

    // It looks the same as the handle of a box for long text.
    protected override Type StyleKeyOverride => typeof(SizeHandle);

    public ListHandle() {
        Child = SizeHandle.MakeGrip();
    }

    // What gets the height. It is under the handle, and its end never moves.
    public Control Box {
        get => GetValue(BoxProperty);
        set => SetValue(BoxProperty, value);
    }

    // The rows, which are in the box.
    public ItemsControl List {
        get => GetValue(ListProperty);
        set => SetValue(ListProperty, value);
    }

    // What the height is remembered as.
    public string Kind {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
        base.OnPropertyChanged(change);
        if(change.Property == ListProperty && List is not null) {
            // This comes after its rows have their places, also when the text gets another size.
            List.SizeChanged += (_, _) => ShowHeight();
        }
        if(change.Property == BoxProperty || change.Property == ListProperty ||
           change.Property == KindProperty || change.Property == SizeHandle.HeightsProperty) {
            ShowHeight();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) {
        base.OnAttachedToVisualTree(e);
        window = TopLevel.GetTopLevel(this);
        window.SizeChanged += OnWindowSizeChanged;
        ShowHeight();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) {
        base.OnDetachedFromVisualTree(e);
        window.SizeChanged -= OnWindowSizeChanged;
        window = null;
    }

    void OnWindowSizeChanged(object sender, SizeChangedEventArgs e) => ShowHeight();

    // The height that was chosen is kept as it is, even if the window has no room for it now.
    void ShowHeight() {
        if(Box is null || List is null || Kind is null || window is null) return;
        double? chosen = resized ?? SizeHandle.GetHeights(this)?.Find(Kind);
        double most = window.ClientSize.Height * MostOfWindow;
        if(chosen is null && List.ItemCount > MostRows &&
           List.ContainerFromIndex(MostRows - 1) is Control last) {
            most = Math.Min(most, last.Bounds.Bottom);
        }
        Box.MaxHeight = most;
        TextSizes.SetHeight(Box, chosen ?? double.NaN);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e) {
        base.OnPointerPressed(e);
        if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        if(e.ClickCount == 2) {
            SizeHandle.GetHeights(this)?.Forget(Kind);
            ShowHeight();
            return;
        }
        held = Box.Bounds.Height + e.GetPosition(window).Y;
        e.Pointer.Capture(this);
        PseudoClasses.Set(":pressed", true);
    }

    protected override void OnPointerMoved(PointerEventArgs e) {
        base.OnPointerMoved(e);
        if(held is not double sum) return;
        double height = sum - e.GetPosition(window).Y;
        // A click isn't a choice.
        if(resized is null && Math.Abs(height - Box.Bounds.Height) < 1) return;
        resized = Math.Clamp(height / TextSizes.Growth, LeastHeight,
                             Math.Max(LeastHeight,
                                      window.ClientSize.Height * MostOfWindow / TextSizes.Growth));
        ShowHeight();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) {
        base.OnPointerCaptureLost(e);
        if(held is null) return;
        held = null;
        PseudoClasses.Set(":pressed", false);
        if(resized is double height) {
            SizeHandle.GetHeights(this)?.Keep(Kind, (int)Math.Round(height));
        }
        resized = null;
        ShowHeight();
    }
}
