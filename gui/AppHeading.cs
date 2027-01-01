// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The top of the splash screen and of About: the logo between two halves of a waveform, the name of
// the app, and under that whatever line the window has in the XAML.

using System;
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

    readonly StackPanel parts = new() { HorizontalAlignment = HorizontalAlignment.Center };

    public AppHeading() {
        this[!BackgroundProperty] = new DynamicResourceExtension("BrandBrush");
        this[!BorderBrushProperty] = new DynamicResourceExtension("RuleBrush");
        BorderThickness = new Thickness(0, 0, 0, 1);
        Padding = new Thickness(20, 26, 20, 17);

        using var icon = AssetLoader.Open(new Uri("avares://script2audio-gui/logo.ico"));
        var logo = new Image { Source = new Bitmap(icon) };
        RenderOptions.SetBitmapInterpolationMode(logo, BitmapInterpolationMode.HighQuality);
        TextSizes.SetWidth(logo, LogoSide);
        TextSizes.SetHeight(logo, LogoSide);
        parts.Children.Add(new StackPanel {
            Orientation         = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Spacing             = 15,
            Children            = { new HalfWave(false), logo, new HalfWave(true) },
        });
        parts.Children.Add(new TextBlock {
            Margin              = new Thickness(0, 8, 0, 5),
            HorizontalAlignment = HorizontalAlignment.Center,
            LetterSpacing       = -1.5,
            [!TextBlock.FontFamilyProperty] = new DynamicResourceExtension("HeadingFont"),
            [!TextBlock.FontSizeProperty]   = new DynamicResourceExtension("BrandTextSize"),
            Inlines             = [
                new Run("script"),
                new Run("2") {
                    FontStyle = FontStyle.Italic,
                    [!TextElement.ForegroundProperty] = new DynamicResourceExtension("AccentBrush"),
                },
                new Run("audio"),
            ],
        });
        Child = parts;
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

    // The bars on one side of the logo, which get fainter away from it.
    sealed class HalfWave: Control {
        const double BarWidth = 2, Step = 5, Highest = 46;

        static readonly double[] Heights =
            [2, 4, 5, 9, 5, 12, 20, 8, 15, 28, 37, 16, 9, 24, 46, 27, 11, 19, 8, 5];

        static readonly StyledProperty<IBrush> BrushProperty =
            AvaloniaProperty.Register<HalfWave, IBrush>("Brush");

        // Whether the bars start beside the logo, as on its right.
        readonly bool isMirrored;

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
                double height = Heights[i] * scale, width = BarWidth * scale;
                using(context.PushOpacity(0.18 + i * 0.027)) {
                    context.DrawRectangle(brush, null,
                        new Rect(x, (Bounds.Height - height) / 2, width, height),
                        width / 2, width / 2);
                }
            }
        }
    }
}
