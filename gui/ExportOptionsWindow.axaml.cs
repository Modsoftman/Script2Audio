// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog that asks what kind of file to export the audio as, and says how big it will be. It
// closes with the ExportOptions, or null if the user cancels.

using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

public class ExportOptionsWindow: Window {
    readonly LiveMix live;
    readonly ComboBox formatBox, channelsBox, qualityBox;
    readonly TextBlock formatText, sizeText;
    readonly Control qualityPanel;
    bool isClosed;

    // The XAML loader needs a constructor without parameters.
    public ExportOptionsWindow(): this(null, ExportOptions.Default) {
    }

    // Asks how to export the mix of "live", which can be null, and suggests "options".
    public ExportOptionsWindow(LiveMix live, ExportOptions options) {
        this.live = live;
        AvaloniaXamlLoader.Load(this);
        formatBox = this.FindControl<ComboBox>("FormatBox");
        channelsBox = this.FindControl<ComboBox>("ChannelsBox");
        qualityBox = this.FindControl<ComboBox>("QualityBox");
        formatText = this.FindControl<TextBlock>("FormatText");
        sizeText = this.FindControl<TextBlock>("SizeText");
        qualityPanel = this.FindControl<Control>("QualityPanel");

        formatBox.ItemsSource = ExportOptions.Formats.Select(NameOf).ToArray();
        formatBox.SelectedIndex = ExportOptions.Formats.ToList().IndexOf(options.Format);
        channelsBox.ItemsSource = new[] { "Automatic: stereo if a sound is", "Mono" };
        channelsBox.SelectedIndex = options.Mono ? 1 : 0;
        qualityBox.ItemsSource = new[] { "Smaller file", "Standard", "High" };
        qualityBox.SelectedIndex = (int)options.Quality;
        foreach(ComboBox box in new[] { formatBox, channelsBox, qualityBox }) {
            box.SelectionChanged += (_, _) => ShowChoice();
        }
        ShowChoice();
        Opened += async (_, _) => {
            formatBox.Focus();
            await WaitForMixAsync();
        };
        Closed += (_, _) => isClosed = true;
    }

    ExportOptions Options => new ExportOptions(
        ExportOptions.Formats[formatBox.SelectedIndex], channelsBox.SelectedIndex == 1,
        (AudioQuality)qualityBox.SelectedIndex);

    static string NameOf(AudioFormat format) {
        return format switch {
            AudioFormat.Mp3 => "MP3",
            AudioFormat.Ogg => "Ogg Vorbis",
            _               => "WAV",
        };
    }

    // Until everything has been decoded, nobody knows how long the audio is.
    async Task WaitForMixAsync() {
        while(!isClosed && live?.IsPreparing == true) await Task.Delay(20);
        if(!isClosed) ShowChoice();
    }

    void ShowChoice() {
        ExportOptions options = Options;
        qualityPanel.IsVisible = options.Format != AudioFormat.Wav;
        formatText.Text = options.Format switch {
            AudioFormat.Mp3 => "Plays almost everywhere.",
            AudioFormat.Ogg => "About as small as an MP3, but some players, such as Apple's, may " +
                               "not play it.",
            _               => "Not compressed, so it is large. It is best for editing in " +
                               "another app.",
        };
        // A mix that isn't complete would give the wrong length.
        sizeText.Text = live?.IsComplete == true
            ? $"{DescribeLength(live.Mix.Layout.Seconds)} long, about " +
              DescribeSize(options.EstimateSize(live.Mix.Layout))
            : "Working out the size…";
    }

    static string DescribeLength(double seconds) {
        TimeSpan length = TimeSpan.FromSeconds(Math.Round(seconds));
        return length.ToString(length.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss",
                               CultureInfo.InvariantCulture);
    }

    static string DescribeSize(long bytes) {
        double megabytes = Math.Max(bytes / 1e6, 0.1);
        return megabytes switch {
            < 10   => string.Create(CultureInfo.InvariantCulture, $"{megabytes:0.0} MB"),
            < 1000 => string.Create(CultureInfo.InvariantCulture, $"{megabytes:0} MB"),
            _      => string.Create(CultureInfo.InvariantCulture, $"{megabytes / 1000:0.0} GB"),
        };
    }

    void OnExport(object sender, RoutedEventArgs e) => Close(Options);

    void OnCancel(object sender, RoutedEventArgs e) => Close(null);
}
