// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The handle under a box for long text, which makes only that box higher or lower. A double-click
// fits the box to its text.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

// How high the user made each kind of box, for text of the default size. "settings" remembers it,
// and can be null.
public class BoxHeights(WindowSettings settings) {
    readonly Dictionary<string, int> heights = settings?.ReadBoxHeights() ?? [];

    // Returns null if the user hasn't resized that kind.
    public int? Find(string kind) => heights.TryGetValue(kind, out int height) ? height : null;

    public void Keep(string kind, int height) {
        heights[kind] = height;
        settings?.WriteBoxHeight(kind, height);
    }

    public void Forget(string kind) {
        // A height of 0 is left out when they are read.
        if(heights.Remove(kind)) settings?.WriteBoxHeight(kind, 0);
    }
}

public class SizeHandle: Border {
    // How high each kind of box is until the user resizes it. Whatever isn't here is up to its
    // window until then.
    static readonly Dictionary<string, double> Normal = new() {
        ["File"] = 96, ["Recipe"] = 220, ["CueRecipe"] = 220, ["Description"] = 180,
        ["Comment"] = 96,
    };

    const int LeastLines = 2;

    public static readonly StyledProperty<TextBox> BoxProperty =
        AvaloniaProperty.Register<SizeHandle, TextBox>(nameof(Box));
    public static readonly StyledProperty<string> KindProperty =
        AvaloniaProperty.Register<SizeHandle, string>(nameof(Kind));

    // Set on a window, for all the handles in it.
    public static readonly AttachedProperty<BoxHeights> HeightsProperty =
        AvaloniaProperty.RegisterAttached<SizeHandle, Control, BoxHeights>("Heights",
                                                                         inherits: true);

    // While it is dragged, how much lower the end of the box is than the pointer.
    double? held;

    // How high the box is, and whether the user has changed that since it was last kept.
    double shown;
    bool isResized;

    public SizeHandle() {
        Child = MakeGrip();
    }

    // It can only be dragged by the grip, and a little around that. The glow is as wide as the box.
    public static Control MakeGrip() => new Panel {
        Children = {
            new Border { Width = 61, Background = Brushes.Transparent },
            new Grip {
                GlowDepth = 3, Margin = new Thickness(0, 1, 0, 0),
                VerticalAlignment = VerticalAlignment.Top,
            },
        },
    };

    // The box that is over it.
    public TextBox Box {
        get => GetValue(BoxProperty);
        set => SetValue(BoxProperty, value);
    }

    // What its height is remembered as. This can change, as the source of a sound does from a file
    // to a recipe.
    public string Kind {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public static BoxHeights GetHeights(Control control) => control.GetValue(HeightsProperty);
    public static void SetHeights(Control control, BoxHeights value) =>
        control.SetValue(HeightsProperty, value);

    // Whether the user has given this kind of box a height.
    public bool IsChosen => Kind is not null && GetHeights(this)?.Find(Kind) is not null;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
        base.OnPropertyChanged(change);
        if(change.Property != BoxProperty && change.Property != KindProperty &&
           change.Property != HeightsProperty) {
            return;
        }
        if(Box is null || Kind is null) return;
        if(GetHeights(this)?.Find(Kind) is int chosen) {
            TextSizes.SetHeight(Box, chosen);
        } else if(Normal.TryGetValue(Kind, out double height)) {
            TextSizes.SetHeight(Box, height);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e) {
        base.OnPointerPressed(e);
        if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        shown = Box.Bounds.Height;
        if(e.ClickCount == 2) {
            // The text can be laid out again for its new height, but wraps in the same places.
            Resize(FindText().Height);
            Keep();
            return;
        }
        // This goes by the box, because the handle moves along with its end.
        held = shown - e.GetPosition(Box).Y;
        e.Pointer.Capture(this);
        PseudoClasses.Set(":pressed", true);
    }

    protected override void OnPointerMoved(PointerEventArgs e) {
        base.OnPointerMoved(e);
        if(held is double below) Resize(e.GetPosition(Box).Y + below);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) {
        base.OnPointerCaptureLost(e);
        if(held is null) return;
        held = null;
        PseudoClasses.Set(":pressed", false);
        Keep();
    }

    void Resize(double height) {
        (double line, _) = FindText();
        height = Math.Max(height, line);
        if(Math.Abs(height - shown) < 1) return;
        shown = height;
        isResized = true;
        TextSizes.SetHeight(Box, shown / TextSizes.Growth);
    }

    void Keep() {
        if(isResized) GetHeights(this)?.Keep(Kind, (int)Math.Round(shown / TextSizes.Growth));
        isResized = false;
    }

    // Returns how high the box has to be for the fewest lines, and for all of its text.
    (double Least, double Height) FindText() {
        TextPresenter text = Box.GetVisualDescendants().OfType<TextPresenter>().First();
        ScrollViewer scroller = Box.GetVisualDescendants().OfType<ScrollViewer>().First();
        double around = Box.Bounds.Height - scroller.Viewport.Height;
        return (around + LeastLines * text.TextLayout.TextLines[0].Height,
                Math.Ceiling(around + text.TextLayout.Height));
    }
}
