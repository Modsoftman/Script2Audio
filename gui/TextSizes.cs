// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Shows everything in every window in the size that the user chose for the text: the script, and
// in proportion to it the menus, labels, buttons, fields and icons. Also the keys that change it.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media.Transformation;

public class TextSizes {
    // The size of the text that an icon beside an entry was placed for, and how much further down
    // the middle of a line is when its text is a pixel larger.
    const double MarkTextSize = 15, MiddleShift = 0.68;

    // These give a control that many pixels, times Growth.
    public static readonly AttachedProperty<double> WidthProperty =
        AvaloniaProperty.RegisterAttached<TextSizes, Control, double>("Width", double.NaN);
    public static readonly AttachedProperty<double> MinWidthProperty =
        AvaloniaProperty.RegisterAttached<TextSizes, Control, double>("MinWidth", double.NaN);
    public static readonly AttachedProperty<double> MaxWidthProperty =
        AvaloniaProperty.RegisterAttached<TextSizes, Control, double>("MaxWidth", double.NaN);
    public static readonly AttachedProperty<double> HeightProperty =
        AvaloniaProperty.RegisterAttached<TextSizes, Control, double>("Height", double.NaN);
    public static readonly AttachedProperty<double> MinHeightProperty =
        AvaloniaProperty.RegisterAttached<TextSizes, Control, double>("MinHeight", double.NaN);
    public static readonly AttachedProperty<double> MaxHeightProperty =
        AvaloniaProperty.RegisterAttached<TextSizes, Control, double>("MaxHeight", double.NaN);

    static TextSizes() {
        Follow(WidthProperty, Layoutable.WidthProperty);
        Follow(MinWidthProperty, Layoutable.MinWidthProperty);
        Follow(MaxWidthProperty, Layoutable.MaxWidthProperty);
        Follow(HeightProperty, Layoutable.HeightProperty);
        Follow(MinHeightProperty, Layoutable.MinHeightProperty);
        Follow(MaxHeightProperty, Layoutable.MaxHeightProperty);
    }

    static void Follow(AttachedProperty<double> property, StyledProperty<double> target) {
        property.Changed.AddClassHandler<Control>((control, change) => {
            double length = change.GetNewValue<double>();
            control.Bind(target, control.GetResourceObservable(
                "TextGrowth", growth => growth is double number ? Math.Round(length * number)
                                                                : length));
        });
    }

    // How much larger the fields, the panel and the dialogs are than with text of the default size,
    // so that as much fits in them as then. With smaller text, they stay as they are, and more fits.
    public static double Growth { get; private set; } = 1;

    // Raised after that has changed.
    public static event Action Changed;

    public static double GetWidth(Control control) => control.GetValue(WidthProperty);
    public static void SetWidth(Control control, double value) =>
        control.SetValue(WidthProperty, value);

    public static double GetMinWidth(Control control) => control.GetValue(MinWidthProperty);
    public static void SetMinWidth(Control control, double value) =>
        control.SetValue(MinWidthProperty, value);

    public static double GetMaxWidth(Control control) => control.GetValue(MaxWidthProperty);
    public static void SetMaxWidth(Control control, double value) =>
        control.SetValue(MaxWidthProperty, value);

    public static double GetHeight(Control control) => control.GetValue(HeightProperty);
    public static void SetHeight(Control control, double value) =>
        control.SetValue(HeightProperty, value);

    public static double GetMinHeight(Control control) => control.GetValue(MinHeightProperty);
    public static void SetMinHeight(Control control, double value) =>
        control.SetValue(MinHeightProperty, value);

    public static double GetMaxHeight(Control control) => control.GetValue(MaxHeightProperty);
    public static void SetMaxHeight(Control control, double value) =>
        control.SetValue(MaxHeightProperty, value);

    // Changes the resources that the styles use.
    public static void Show(int size) {
        double scale = (double)size / TextSize.Default, growth = Math.Max(1, scale);
        double Of(double normal) => Math.Round(normal * scale);

        // The marks beside an entry are level with the first line of its text.
        TransformOperations.Builder shift = TransformOperations.CreateBuilder(1);
        shift.AppendTranslate(0, Math.Round(1.1 * scale));
        double down = Math.Round((size - MarkTextSize) * MiddleShift);
        TransformOperations.Builder foldShift = TransformOperations.CreateBuilder(1);
        foldShift.AppendTranslate(0, down);
        TransformOperations.Builder iconShift = TransformOperations.CreateBuilder(2);
        iconShift.AppendTranslate(0, down);
        iconShift.AppendScale(scale, scale);

        // The box of a check box, which has its own size, is level with the first line beside it.
        TransformOperations.Builder checkShift = TransformOperations.CreateBuilder(1);
        checkShift.AppendTranslate(0, Math.Round((Of(14) - 14) * 0.4));

        var sizes = new ResourceDictionary {
            ["TextGrowth"] = growth,
            // What the user types, and the headings of the script.
            ["TextSize"]            = (double)size,
            ["TitleTextSize"]       = Of(26),
            // The name of a voice in its dialog, and what is read there at leisure.
            ["VoiceNameTextSize"]   = Of(28),
            ["ReadingTextSize"]     = Of(17),
            ["ReadingLineHeight"]   = Of(25),
            // The name of the app on the splash screen and in About.
            ["BrandTextSize"]       = Of(39),
            ["HeadlineTextSize"]    = Of(22),
            ["ChapterTextSize"]     = Of(21),
            ["PageHeadingTextSize"] = Of(19),
            ["SectionTextSize"]     = Of(18),
            // The number of the beat while the metronome counts in.
            ["CountTextSize"]       = Of(64),
            // Fluent's own, for the menus, the buttons and all other text, and for tooltips.
            ["ControlContentThemeFontSize"] = Of(14),
            ["ToolTipContentThemeFontSize"] = Of(12),
            ["ToolTipMaxWidth"]             = Of(320),
            ["MenuBarItemPadding"]          = new Thickness(Of(5), 2),
            ["MenuBarHeight"]               = Math.Max(32, Of(32)),
            // What is typed in the panel, and how high its fields and buttons are.
            ["FieldTextSize"]           = Of(15),
            ["FieldHeight"]             = Of(26),
            // The lines of the lists above the script, and of a recipe in its dialog.
            ["LineTextHeight"]          = Of(22),
            ["RecipeLineHeight"]        = Of(24),
            // The labels of the fields, and explanations.
            ["NoteTextSize"]            = Of(13),
            ["OutlineTitleTextSize"]    = Of(18),
            ["OutlineTextSize"]         = Of(15),
            ["OutlineBookmarkTextSize"] = Of(14),
            ["OutlineIconSize"]         = Of(17),
            ["BalloonLineHeight"]       = Of(20),
            ["BlankRowHeight"]          = Of(23),
            // How high the icons are, and how wide the round buttons.
            ["IconSize"]            = Of(10),
            ["RibbonSize"]          = Of(11),
            ["LoopIconSize"]        = Of(12),
            ["PanelIconSize"]       = Of(14),
            ["PanelIconWidth"]      = Of(25),
            ["SpinnerSize"]         = Of(14),
            ["HelpButtonSize"]      = Of(28),
            ["SmallHelpButtonSize"] = Of(22),
            // The marks beside an entry, and the room for them. An icon grows from its middle.
            ["CheckShift"]      = checkShift.Build(),
            ["MarkTextSize"]    = Of(15),
            ["MarkShift"]       = shift.Build(),
            ["FoldShift"]       = foldShift.Build(),
            ["MarkIconShift"]   = iconShift.Build(),
            ["MarkMargin"]      = new Thickness(0, 10, Of(12), 0),
            // What is playing has a wider sign, which has to cover the note and not touch the ribbon.
            ["NowMargin"]       = new Thickness(0, 10, Of(6), 0),
            ["LoudnessMargin"]  = new Thickness(0, 5, Of(18), 0),
            ["LimitMargin"]     = new Thickness(0, 13, Of(42) - 8, 0),
            ["LineLimitMargin"] = new Thickness(0, 8, Of(70) - 8, 0),
            ["BookmarkWidth"]   = Of(34),
            ["BookmarkMargin"]  = new Thickness(Of(6) - 3.5, 15, 0, 0),
            ["EntryPadding"]    = new Thickness(14, 10, Of(58), 10),
            ["CuePadding"]      = new Thickness(14, 4, Of(58), 4),
            ["HeadingPadding"]  = new Thickness(14, 16, Of(58), 10),
            ["LinkedPadding"]   = new Thickness(14, 16, Of(58), Of(24)),
            ["FileMargin"]      = new Thickness(14, 0, Of(58), 6),
            ["LinePadding"]     = new Thickness(14, 4, Of(86), 4),
            ["FoldedMargin"]    = new Thickness(14, 0, Of(86), 0),
        };
        // All of them change at once, as every control looks for its own again each time.
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        if(dictionaries.Count == 0) {
            dictionaries.Add(sizes);
        } else {
            dictionaries[0] = sizes;
        }
        if(growth == Growth) return;
        Growth = growth;
        Changed?.Invoke();
    }

    // Returns the size that the key changes "size" to, or null if it isn't one of the shortcuts for
    // that. On many keyboards + needs Shift, and on others = does.
    public static int? SizeAfter(KeyEventArgs e, int size) {
        if((e.KeyModifiers & ~KeyModifiers.Shift) != KeyModifiers.Control) return null;
        if(e.Key is Key.OemPlus or Key.Add) return TextSize.Step(size, 1);
        if(e.KeyModifiers != KeyModifiers.Control) return null;
        return e.Key switch {
            Key.OemMinus or Key.Subtract => TextSize.Step(size, -1),
            Key.D0 or Key.NumPad0        => TextSize.Default,
            _                            => null,
        };
    }
}
