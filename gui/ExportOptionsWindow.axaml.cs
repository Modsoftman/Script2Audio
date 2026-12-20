// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog that asks what kind of file to export the audio as, or a file for each chapter, and
// says how big that will be. It closes with the ExportOptions, or null if the user cancels.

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
    readonly TextBlock formatText, sizeText, marksText;
    readonly Control qualityPanel;
    readonly CheckBox marksBox;
    readonly bool hasChapters, isByChapter;

    // Whether the user wants chapter marks, which the box only shows if there can be any.
    bool wantsMarks;
    bool isShowing, isClosed;

    // The XAML loader needs a constructor without parameters.
    public ExportOptionsWindow(): this(null, ExportOptions.Default) {
    }

    // Asks how to export the mix of "live", which can be null, and suggests "options".
    // "hasChapters" is whether the script has any chapters. If "isByChapter", each of them gets a
    // file of its own.
    public ExportOptionsWindow(LiveMix live, ExportOptions options, bool hasChapters = false,
                               bool isByChapter = false) {
        this.live = live;
        this.hasChapters = hasChapters;
        this.isByChapter = isByChapter;
        wantsMarks = options.ChapterMarks;
        AvaloniaXamlLoader.Load(this);
        formatBox = this.FindControl<ComboBox>("FormatBox");
        channelsBox = this.FindControl<ComboBox>("ChannelsBox");
        qualityBox = this.FindControl<ComboBox>("QualityBox");
        formatText = this.FindControl<TextBlock>("FormatText");
        sizeText = this.FindControl<TextBlock>("SizeText");
        qualityPanel = this.FindControl<Control>("QualityPanel");
        marksBox = this.FindControl<CheckBox>("MarksBox");
        marksText = this.FindControl<TextBlock>("MarksText");
        this.FindControl<Control>("MarksPanel").IsVisible = !isByChapter;
        if(isByChapter) Title = "Export Chapters";

        formatBox.ItemsSource = ExportOptions.Formats.Select(NameOf).ToArray();
        formatBox.SelectedIndex = ExportOptions.Formats.ToList().IndexOf(options.Format);
        channelsBox.ItemsSource = new[] { "Automatic: stereo if a sound is", "Mono" };
        channelsBox.SelectedIndex = options.Mono ? 1 : 0;
        qualityBox.ItemsSource = new[] { "Smaller file", "Standard", "High" };
        qualityBox.SelectedIndex = (int)options.Quality;
        foreach(ComboBox box in new[] { formatBox, channelsBox, qualityBox }) {
            box.SelectionChanged += (_, _) => ShowChoice();
        }
        marksBox.IsCheckedChanged += (_, _) => {
            if(!isShowing) wantsMarks = marksBox.IsChecked == true;
        };
        ShowChoice();
        Opened += async (_, _) => {
            formatBox.Focus();
            await WaitForMixAsync();
        };
        Closed += (_, _) => isClosed = true;
    }

    ExportOptions Options => new ExportOptions(
        ExportOptions.Formats[formatBox.SelectedIndex], channelsBox.SelectedIndex == 1,
        (AudioQuality)qualityBox.SelectedIndex, wantsMarks);

    public static string NameOf(AudioFormat format) {
        return format switch {
            AudioFormat.Mp3  => "MP3",
            AudioFormat.Ogg  => "Ogg Vorbis",
            AudioFormat.Flac => "FLAC",
            _                => "WAV",
        };
    }

    // Until everything has been decoded, nobody knows how long the audio is.
    async Task WaitForMixAsync() {
        while(!isClosed && live?.IsPreparing == true) await Task.Delay(20);
        if(!isClosed) ShowChoice();
    }

    void ShowChoice() {
        ExportOptions options = Options;
        qualityPanel.IsVisible = options.Format is AudioFormat.Mp3 or AudioFormat.Ogg;
        formatText.Text = options.Format switch {
            AudioFormat.Mp3 => "Plays almost everywhere.",
            AudioFormat.Ogg => "About as small as an MP3, but some players, such as Apple's, may " +
                               "not play it.",
            _               => DescribeLossless(options.Format),
        };
        isShowing = true;
        marksBox.IsEnabled = hasChapters && options.CanHaveMarks;
        marksBox.IsChecked = marksBox.IsEnabled && wantsMarks;
        isShowing = false;
        marksText.Text = !hasChapters ? "This script has no chapters."
            : !options.CanHaveMarks   ? "A WAV can't have them."
            : "Let players that know chapters show them and go from one to another.";

        // A mix that isn't complete would give the wrong length.
        sizeText.Text = live?.IsComplete == true ? DescribeFiles(options, live.Mix.Layout)
                                                 : "Working out the size…";
    }

    string DescribeFiles(ExportOptions options, MixLayout layout) {
        int count = layout.Chapters.Count;
        string files = !isByChapter ? "" : count == 1 ? "1 file, " : $"{count} files, together ";
        return $"{files}{DescribeLength(layout.Seconds)} long, about " +
               DescribeSize(options.EstimateSize(layout));
    }

    // Says what "format", which loses nothing, is good for.
    public static string DescribeLossless(AudioFormat format) {
        return format == AudioFormat.Flac
            ? "Loses nothing, like a WAV, but is much smaller. Most audio editors can open it."
            : "Not compressed, so it is large, but any audio or video editor can open it.";
    }

    public static string DescribeLength(double seconds) {
        TimeSpan length = TimeSpan.FromSeconds(Math.Round(seconds));
        return length.ToString(length.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss",
                               CultureInfo.InvariantCulture);
    }

    public static string DescribeSize(long bytes) {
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
