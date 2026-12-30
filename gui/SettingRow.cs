// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// One setting in the panel: its label, its field, the unit, and ↺ to take it out of the script
// again. The rows under each other line up, and what is on one never moves when it is changed.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Layout;

public class SettingRow: Panel {
    // For text of the default size. The label, the unit and ↺ always have as much room, and the
    // field gets the rest, up to a limit. One without a unit has that room too, as the names of
    // effects are long. If too little is left, the label goes above the field. That only depends on
    // the width of the panel, so that every row does the same.
    const double LabelWidth = 90, UnitWidth = 67, ResetWidth = 22, LeastField = 84,
                 MostField = 136, InlineField = 136, LabelGap = 2;

    public static readonly StyledProperty<string> LabelProperty =
        AvaloniaProperty.Register<SettingRow, string>(nameof(Label));

    // What comes after the field, or null.
    public static readonly StyledProperty<string> UnitProperty =
        AvaloniaProperty.Register<SettingRow, string>(nameof(Unit));

    // The text of the setting, which is empty if the entry doesn't have it.
    public static readonly StyledProperty<string> ValueProperty =
        AvaloniaProperty.Register<SettingRow, string>(
            nameof(Value), defaultBindingMode: BindingMode.TwoWay);

    // What applies while it is empty.
    public static readonly StyledProperty<string> EmptyProperty =
        AvaloniaProperty.Register<SettingRow, string>(nameof(Empty));

    public static readonly StyledProperty<string> TipProperty =
        AvaloniaProperty.Register<SettingRow, string>(nameof(Tip));

    // Whether the label is always above the field, with ↺ at the end of its line. This is for rows
    // that go side by side, and they can't have a unit.
    public static readonly StyledProperty<bool> IsStackedProperty =
        AvaloniaProperty.Register<SettingRow, bool>(nameof(IsStacked));

    // Whether it has no label and is only as wide as it needs, to go after something on a line.
    public bool IsInline { get; set; }

    // Whether the entry can't do without it, so that there is no ↺.
    public bool IsRequired { get; set; }

    // Whether its field has several lines. The label and ↺ are then beside the first.
    public static readonly StyledProperty<bool> IsTallProperty =
        AvaloniaProperty.Register<SettingRow, bool>(nameof(IsTall));

    // Raised by ↺. The window changes the script, so that it can make that a step to undo.
    public static readonly RoutedEvent<RoutedEventArgs> ResetEvent =
        RoutedEvent.Register<SettingRow, RoutedEventArgs>("Reset", RoutingStrategies.Bubble);

    static SettingRow() {
        AffectsMeasure<SettingRow>(LabelProperty, IsStackedProperty, IsTallProperty);
        ValueProperty.Changed.AddClassHandler<SettingRow>((row, _) => row.ShowReset());
    }

    readonly TextBlock label = new() { Classes = { "label" } };
    TextBlock unit;
    Button reset;

    // The field, which is the only child that is given in the XAML. If there is none, the row makes
    // a field for Value, with a unit and ↺. One that is given gets all the room, but for ↺.
    Control field;

    public string Label {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string Unit {
        get => GetValue(UnitProperty);
        set => SetValue(UnitProperty, value);
    }

    public string Value {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public string Empty {
        get => GetValue(EmptyProperty);
        set => SetValue(EmptyProperty, value);
    }

    public string Tip {
        get => GetValue(TipProperty);
        set => SetValue(TipProperty, value);
    }

    // What the field offers. Without any, it is only a box to type in.
    public string[] Choices { get; set; }

    // Whether there is ↺ for a field that is given in the XAML, which then has to be for Value too.
    // The fields that the row makes always have it.
    public bool CanReset { get; set; }

    public bool IsStacked {
        get => GetValue(IsStackedProperty);
        set => SetValue(IsStackedProperty, value);
    }

    public bool IsTall {
        get => GetValue(IsTallProperty);
        set => SetValue(IsTallProperty, value);
    }

    protected override void OnInitialized() {
        base.OnInitialized();
        label[!TextBlock.TextProperty] = this[!LabelProperty];
        field = Children.SingleOrDefault();
        Children.Insert(0, label);
        if(field is not null) {
            ShowReset();
            return;
        }

        field = Choices is null
            ? new TextBox {
                [!!TextBox.TextProperty]           = this[!!ValueProperty],
                [!TextBox.PlaceholderTextProperty] = this[!EmptyProperty],
            }
            : new ComboBox {
                IsEditable                          = true,
                ItemsSource                         = Choices,
                HorizontalAlignment                 = HorizontalAlignment.Stretch,
                [!!ComboBox.TextProperty]           = this[!!ValueProperty],
                [!ComboBox.PlaceholderTextProperty] = this[!EmptyProperty],
            };
        CanReset = true;
        field[!ToolTip.TipProperty] = this[!TipProperty];
        AutomationProperties.SetName(field, Unit is null ? Label : $"{Label}, {Unit}");
        unit = new TextBlock { Classes = { "unit" }, Text = Unit };
        Children.AddRange([field, unit]);
        ShowReset();
    }

    // Most settings are empty, and a button takes time to make, so there is none until it is
    // needed.
    void ShowReset() {
        bool isSet = !string.IsNullOrWhiteSpace(Value);
        if(reset is null && isSet && CanReset && !IsRequired && field is not null) {
            // Clicking it leaves the cursor where it is.
            reset = new Button {
                Classes = { "reset", "changes" }, Content = "↺", Focusable = false,
            };
            AutomationProperties.SetName(reset, $"Take out {Label}");
            ToolTip.SetTip(reset, "Take this setting out of the script again, so that what the " +
                                  "empty field shows in gray applies");
            reset.Click += (_, _) => RaiseEvent(new RoutedEventArgs(ResetEvent, this));
            Children.Add(reset);
        }
        if(reset is not null) reset.IsVisible = isSet;
    }

    protected override Size MeasureOverride(Size available) {
        foreach(Control child in Children) {
            if(child != field) child.Measure(Size.Infinity);
        }
        (Rect at, _) = Place(available.Width);
        field.Measure(new Size(at.Width, double.PositiveInfinity));
        (_, double height) = Place(available.Width);
        bool isNatural = IsInline || double.IsInfinity(available.Width);
        return new Size(isNatural ? at.Right + (IsInline ? InlineAfter : 0) : available.Width,
                        height);
    }

    protected override Size ArrangeOverride(Size final) {
        (Rect at, _) = Place(final.Width);
        bool isAbove = at.Y > 0;
        // A field that wraps has the label beside its first line.
        double line = field is VoiceLine voice ? voice.FirstLine
                    : IsTall ? Math.Min(label.DesiredSize.Height + 14, final.Height) : final.Height;
        Arrange(label, 0, isAbove ? 0 : (line - label.DesiredSize.Height) / 2);
        field.Arrange(at.WithHeight(final.Height - at.Y));
        double middle = at.Y + (final.Height - at.Y) / 2;
        if(unit is not null) {
            Arrange(unit, at.Right + 6 * TextSizes.Growth, middle - unit.DesiredSize.Height / 2);
        }
        if(reset is null) return final;
        if(IsStacked) middle = label.DesiredSize.Height / 2;
        if(IsTall) middle = at.Y + line / 2;
        Arrange(reset, final.Width - reset.DesiredSize.Width,
                middle - reset.DesiredSize.Height / 2);
        return final;
    }

    static void Arrange(Control child, double left, double top) {
        child.Arrange(new Rect(new Point(left, Math.Round(top)), child.DesiredSize));
    }

    double InlineAfter => (unit?.DesiredSize.Width ?? 0) + (6 + ResetWidth) * TextSizes.Growth;

    // Returns where the field goes in a row of that width, and how high the row is.
    (Rect Field, double Height) Place(double width) {
        double growth = TextSizes.Growth;
        double left = LabelWidth * growth, after = (UnitWidth + ResetWidth) * growth;
        bool isAbove = IsStacked || width - left - after < LeastField * growth;
        double top = 0;
        if(isAbove) {
            left = 0;
            top = string.IsNullOrEmpty(Label) ? 0 : label.DesiredSize.Height + LabelGap;
        }
        double room = Math.Max(0, width - left);
        if(CanReset && !IsStacked) {
            room = Math.Max(0, room - (Unit is null ? ResetWidth * growth : after));
            // One that is given can have long text in it.
            if(unit is not null) room = Math.Min(room, MostField * growth);
        }
        if(IsInline) {
            left = top = 0;
            room = Math.Max(0, Math.Min(InlineField * growth, width - InlineAfter));
        }
        double height = field.DesiredSize.Height;
        return (new Rect(left, top, room, height),
                Math.Max(top + height, label.DesiredSize.Height));
    }
}
