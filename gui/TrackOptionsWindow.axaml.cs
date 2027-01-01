// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog that asks how to export a track for each character and sound, and says what volume
// the script would need for the limiter to have nothing to do. It closes with the TrackOptions, or
// null if the user cancels.

using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

public class TrackOptionsWindow: Window {
    readonly LiveMix live;
    readonly ComboBox formatBox;
    readonly CheckBox avoidBox;
    readonly TextBlock formatText, avoidText, limitText, sizeText, filesText;
    readonly Button exportButton;
    readonly CancellationTokenSource closing = new();

    // What volume of the script avoids all limiting, or null until that is known.
    double? volume;

    // The XAML loader needs a constructor without parameters.
    public TrackOptionsWindow(): this(null, new TrackOptions()) {
    }

    // Asks how to export the tracks of "live", which can be null, and suggests the options.
    public TrackOptionsWindow(LiveMix live, TrackOptions options) {
        this.live = live;
        AvaloniaXamlLoader.Load(this);
        formatBox = this.FindControl<ComboBox>("FormatBox");
        avoidBox = this.FindControl<CheckBox>("AvoidBox");
        formatText = this.FindControl<TextBlock>("FormatText");
        avoidText = this.FindControl<TextBlock>("AvoidText");
        limitText = this.FindControl<TextBlock>("LimitText");
        sizeText = this.FindControl<TextBlock>("SizeText");
        filesText = this.FindControl<TextBlock>("FilesText");
        exportButton = this.FindControl<Button>("ExportButton");

        formatBox.ItemsSource =
            TrackOptions.Formats.Select(ExportOptionsWindow.NameOf).ToArray();
        formatBox.SelectedIndex = TrackOptions.Formats.ToList().IndexOf(options.Format);
        avoidBox.IsChecked = options.AvoidLimiting;
        formatBox.SelectionChanged += (_, _) => ShowChoice();
        avoidBox.IsCheckedChanged += (_, _) => ShowChoice();
        ShowChoice();
        Opened += async (_, _) => {
            formatBox.Focus();
            await FindVolumeAsync();
        };
        Closed += (_, _) => closing.Cancel();
    }

    TrackOptions Options => new TrackOptions(TrackOptions.Formats[formatBox.SelectedIndex],
                                             avoidBox.IsChecked == true);

    // Until everything has been decoded, nobody knows what the tracks are. Going through a long
    // script for the volume then takes a moment too.
    async Task FindVolumeAsync() {
        while(!closing.IsCancellationRequested && live?.IsPreparing == true) await Task.Delay(20);
        if(closing.IsCancellationRequested) return;
        ShowChoice();
        if(live?.IsComplete != true) return;
        MixLayout layout = live.Mix.Layout;
        double? found = await Task.Run(() => {
            try {
                return TrackMixer.FindVolume(layout, closing.Token);
            } catch(OperationCanceledException) {
                return (double?)null;
            }
        });
        if(closing.IsCancellationRequested) return;
        volume = found;
        ShowChoice();
    }

    void ShowChoice() {
        TrackOptions options = Options;
        formatText.Text = ExportOptionsWindow.DescribeLossless(options.Format);
        exportButton.IsEnabled = live?.IsPreparing != true;
        // A mix that isn't complete would give the wrong tracks.
        MixLayout layout = live?.IsComplete == true ? live.Mix.Layout : null;
        bool isLimited = layout is not null && volume is not null && volume != layout.Volume;
        avoidText.Text = isLimited
            ? $"Temporarily set the script's volume from {Percent(layout.Volume)} to " +
              $"{Percent(volume.Value)} to avoid all limiting"
            : "Temporarily lower the script's volume to avoid all limiting";
        limitText.Text = layout is null || volume is null
            ? "Working out what volume that needs…"
            : !isLimited
            ? "Nothing in this script is limited, so this makes no difference to it."
            : options.AvoidLimiting
            ? "The tracks will be quieter than the mix, and nothing in them is turned down by " +
              "the limiter. The script itself isn't changed."
            : "The tracks will be turned down wherever the limiter does that in the mix, so " +
              "together they sound just like it.";
        sizeText.Text = layout is null ? "Working out the size…"
            : "About " + ExportOptionsWindow.DescribeSize(TrackMixer.EstimateSize(layout, options));
        filesText.Text = layout is null ? ""
            : $"{layout.Tracks.Count} {(layout.Tracks.Count == 1 ? "track" : "tracks")}, each " +
              ExportOptionsWindow.DescribeLength(layout.Seconds);
    }

    static string Percent(double volume) {
        return volume.ToString("0.##", CultureInfo.InvariantCulture) + "%";
    }

    void OnExport(object sender, RoutedEventArgs e) => Close(Options);

    void OnCancel(object sender, RoutedEventArgs e) => Close(null);
}
