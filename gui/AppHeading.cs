// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The top of the splash screen and of About: the logo between two halves of a waveform, the name of
// the app, and under that whatever line the window has in the XAML. In About, all of it is alive:
// the logo speaks and gets company, the waveform is of what they say, and the 2 can't keep still.

using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Metadata;
using Avalonia.Platform;

public class AppHeading: Border {
    const double LogoSide = 86;

    // How far the box of the 2 is turned, in degrees.
    const double Slant = -8;

    // How far each half of the waveform moves aside.
    const double MostRoom = 27;

    readonly StackPanel parts = new() { HorizontalAlignment = HorizontalAlignment.Center };
    readonly Border logo = new();
    readonly Border name = new() {
        Margin              = new Thickness(0, 8, 0, 5),
        HorizontalAlignment = HorizontalAlignment.Center,
    };
    readonly HalfWave left = new(false), right = new(true);
    readonly SpeakingLogo speaker = new();
    readonly BoxedTwo two = new();

    // When the first frame was, and whether the next has been asked for.
    TimeSpan? started;
    bool isWaiting;

    public AppHeading() {
        this[!BackgroundProperty] = new DynamicResourceExtension("BrandBrush");
        this[!BorderBrushProperty] = new DynamicResourceExtension("RuleBrush");
        BorderThickness = new Thickness(0, 0, 0, 1);
        Padding = new Thickness(20, 26, 20, 17);

        using var icon = AssetLoader.Open(new Uri("avares://script2audio-gui/logo.ico"));
        var image = new Image { Source = new Bitmap(icon) };
        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
        logo.Child = image;
        TextSizes.SetWidth(logo, LogoSide);
        TextSizes.SetHeight(logo, LogoSide);
        parts.Children.Add(new StackPanel {
            Orientation         = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Spacing             = 15,
            Children            = { left, logo, right },
        });
        name.Child = new TextBlock {
            Inlines = [
                new Run("script"),
                new Run("2") {
                    FontStyle = FontStyle.Italic,
                    [!TextElement.ForegroundProperty] = new DynamicResourceExtension("AccentBrush"),
                },
                new Run("audio"),
            ],
        };
        name[!TextElement.FontFamilyProperty] = new DynamicResourceExtension("HeadingFont");
        name[!TextElement.FontSizeProperty] = new DynamicResourceExtension("BrandTextSize");
        name.SetValue(TextBlock.LetterSpacingProperty, -1.5);
        parts.Children.Add(name);
        Child = parts;
    }

    // Whether it moves for as long as it is shown.
    public bool IsLively {
        get => isLively;
        set {
            if(value == isLively) return;
            isLively = value;
            if(!isLively) return;
            logo.Child = speaker;
            // The second head passes in front of the waveform.
            logo.ZIndex = 1;
            name.Child = new StackPanel {
                Orientation = Orientation.Horizontal,
                Children    = { new TextBlock { Text = "script" }, two,
                                new TextBlock { Text = "audio" } },
            };
            WaitForFrame();
        }
    }
    bool isLively;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) {
        base.OnAttachedToVisualTree(e);
        WaitForFrame();
    }

    void WaitForFrame() {
        if(!isLively || isWaiting || TopLevel.GetTopLevel(this) is not TopLevel window) return;
        isWaiting = true;
        window.RequestAnimationFrame(time => {
            isWaiting = false;
            started ??= time;
            double seconds = (time - started.Value).TotalSeconds;
            speaker.Seconds = left.Seconds = right.Seconds = seconds;
            // They make room for the second head.
            double room = MostRoom * SpeakingLogo.ArrivalAt(seconds) * logo.Bounds.Width / LogoSide;
            left.RenderTransform = new TranslateTransform(-room, 0);
            right.RenderTransform = new TranslateTransform(room, 0);
            two.RenderTransform = new RotateTransform(
                Slant + 9 * Math.Sin(seconds * 12) * Math.Sin(seconds * 1.3));
            WaitForFrame();
        });
    }

    // What is under the name, such as the version.
    [Content]
    public Control Line {
        get => line;
        set {
            if(line is not null) parts.Children.Remove(line);
            line = value;
            parts.Children.Add(line);
        }
    }
    Control line;

    // The 2 in a square box. It goes by the shape of the digit, which a font puts anywhere but in
    // the middle of its line.
    sealed class BoxedTwo: Control {
        // How long a side is, and how round the corners are, for a text size of 1.
        const double Side = 0.98, Corner = 0.16;

        static readonly StyledProperty<IBrush> BoxBrushProperty =
            AvaloniaProperty.Register<BoxedTwo, IBrush>("BoxBrush");
        static readonly StyledProperty<IBrush> DigitBrushProperty =
            AvaloniaProperty.Register<BoxedTwo, IBrush>("DigitBrush");

        static BoxedTwo() {
            AffectsRender<BoxedTwo>(BoxBrushProperty, DigitBrushProperty);
            AffectsMeasure<BoxedTwo>(TextElement.FontSizeProperty);
        }

        public BoxedTwo() {
            Margin = new Thickness(5, 0);
            VerticalAlignment = VerticalAlignment.Center;
            this[!BoxBrushProperty] = new DynamicResourceExtension("AccentBrush");
            this[!DigitBrushProperty] = new DynamicResourceExtension("BrandBrush");
        }

        protected override Size MeasureOverride(Size available) {
            double side = Math.Round(Side * TextElement.GetFontSize(this));
            return new Size(side, side);
        }

        public override void Render(DrawingContext context) {
            double size = TextElement.GetFontSize(this), corner = Corner * size;
            context.DrawRectangle(GetValue(BoxBrushProperty), null, new Rect(Bounds.Size), corner,
                                  corner);
            var text = new FormattedText("2", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface(TextElement.GetFontFamily(this), FontStyle.Italic), size * 1.15,
                GetValue(DigitBrushProperty));
            Geometry digit = text.BuildGeometry(default);
            Point middle = new Rect(Bounds.Size).Center - digit.Bounds.Center;
            using(context.PushTransform(Matrix.CreateTranslation(middle.X, middle.Y))) {
                context.DrawGeometry(GetValue(DigitBrushProperty), null, digit);
            }
        }
    }

    // The bars on one side of the logo, which get fainter away from it.
    sealed class HalfWave: Control {
        const double BarWidth = 2, Step = 5, Highest = 46;

        static readonly double[] Heights =
            [2, 4, 5, 9, 5, 12, 20, 8, 15, 28, 37, 16, 9, 24, 46, 27, 11, 19, 8, 5];

        static readonly StyledProperty<IBrush> BrushProperty =
            AvaloniaProperty.Register<HalfWave, IBrush>("Brush");

        // Whether the bars start beside the logo, as on its right.
        readonly bool isMirrored;

        // How long the logo has been speaking, or null if it doesn't.
        public double Seconds {
            get => seconds ?? 0;
            set {
                seconds = value;
                InvalidateVisual();
            }
        }
        double? seconds;

        static HalfWave() {
            AffectsRender<HalfWave>(BrushProperty);
        }

        public HalfWave(bool isMirrored) {
            this.isMirrored = isMirrored;
            VerticalAlignment = VerticalAlignment.Center;
            TextSizes.SetWidth(this, Heights.Length * Step - (Step - BarWidth));
            TextSizes.SetHeight(this, Highest);
            this[!BrushProperty] = new DynamicResourceExtension("AccentBrush");
        }

        public override void Render(DrawingContext context) {
            IBrush brush = GetValue(BrushProperty);
            double scale = Bounds.Height / Highest;
            for(int i = 0; i < Heights.Length; i++) {
                double x = (isMirrored ? Heights.Length - 1 - i : i) * Step * scale;
                double height = FindHeight(i) * scale, width = BarWidth * scale;
                using(context.PushOpacity(0.18 + i * 0.027)) {
                    context.DrawRectangle(brush, null,
                        new Rect(x, (Bounds.Height - height) / 2, width, height),
                        width / 2, width / 2);
                }
            }
        }

        // What the logo says runs outwards through the bars.
        double FindHeight(int i) {
            if(seconds is not double time) return Heights[i];
            double away = Heights.Length - 1 - i;
            time -= away * 0.035;
            double level = isMirrored ? SpeakingLogo.RightLevelAt(time)
                                      : SpeakingLogo.LevelAt(time);
            double ripple = 1 + 0.35 * Math.Sin(time * 11 + i * 2.1);
            return Math.Clamp(Heights[i] * (0.25 + 1.1 * level) * ripple, BarWidth, Highest);
        }
    }
}
