// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog that asks what kind of file to export the audio as, or a file for each chapter, and
// says how long the script is, how loud, and how big the files will be. It closes with the
// ExportOptions, or null if the user cancels.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

public class ExportOptionsWindow: Window {
    readonly LiveMix live;
    readonly ComboBox formatBox, channelsBox, qualityBox, loudnessBox, unnamedBox;
    readonly TextBlock formatText, factsText, sizeText, filesText, marksText, loudnessText,
                       levelsText, tagsText;
    readonly TextBox levelBox;
    readonly Button exportButton;
    readonly Control qualityPanel;
    readonly CheckBox marksBox, subtitlesBox, namesBox;
    readonly bool hasChapters, isByChapter;
    readonly IReadOnlyList<AudioFormat> formats;
    readonly BookMetadata metadata;

    // The characters whose names can be left out of the subtitles, and what was chosen before.
    readonly List<string> characters;
    readonly string firstUnnamed;

    // Whether the user wants chapter marks, which the box only shows if there can be any.
    bool wantsMarks;
    bool isShowing, isClosed;

    // The last level in the box that made sense, in LUFS.
    double customLevel;

    // How loud the mix is with each number of channels. That is null while it is being measured.
    readonly Dictionary<int, MixLevels> levels = new();
    readonly CancellationTokenSource closing = new();

    // The XAML loader needs a constructor without parameters.
    public ExportOptionsWindow(): this(null, ExportOptions.Default, "") {
    }

    // Asks how to export the mix of "live", which can be null, and suggests "options". "title" is
    // that of the script, and "hasChapters" whether it has any chapters. If "isByChapter", each of
    // them gets a file of its own. "metadata" is what the files are tagged with, apart from the
    // title. The path of its cover is relative to "folder", which can be null. "characters" is the
    // names of those in the script.
    public ExportOptionsWindow(LiveMix live, ExportOptions options, string title,
                               bool hasChapters = false, bool isByChapter = false,
                               BookMetadata metadata = null, string folder = null,
                               IEnumerable<string> characters = null) {
        this.live = live;
        this.hasChapters = hasChapters;
        this.isByChapter = isByChapter;
        this.metadata = metadata ?? BookMetadata.None;
        wantsMarks = options.ChapterMarks;
        customLevel = options.CustomLevel;
        AvaloniaXamlLoader.Load(this);
        formatBox = this.FindControl<ComboBox>("FormatBox");
        channelsBox = this.FindControl<ComboBox>("ChannelsBox");
        qualityBox = this.FindControl<ComboBox>("QualityBox");
        formatText = this.FindControl<TextBlock>("FormatText");
        factsText = this.FindControl<TextBlock>("FactsText");
        filesText = this.FindControl<TextBlock>("FilesText");
        sizeText = this.FindControl<TextBlock>("SizeText");
        qualityPanel = this.FindControl<Control>("QualityPanel");
        marksBox = this.FindControl<CheckBox>("MarksBox");
        marksText = this.FindControl<TextBlock>("MarksText");
        loudnessBox = this.FindControl<ComboBox>("LoudnessBox");
        loudnessText = this.FindControl<TextBlock>("LoudnessText");
        levelsText = this.FindControl<TextBlock>("LevelsText");
        tagsText = this.FindControl<TextBlock>("TagsText");
        levelBox = this.FindControl<TextBox>("LevelBox");
        exportButton = this.FindControl<Button>("ExportButton");
        subtitlesBox = this.FindControl<CheckBox>("SubtitlesBox");
        namesBox = this.FindControl<CheckBox>("NamesBox");
        this.FindControl<TextBlock>("ScriptTitle").Text = title;
        var header = this.FindControl<CoverHeader>("Header");
        header.Folder = folder;
        header.Path = this.metadata.Cover;
        this.FindControl<Control>("MarksPanel").IsVisible = !isByChapter;
        if(isByChapter) {
            Title = "Export Chapters";
            HelpLink.SetTopic(this, "export-a-file-for-each-chapter");
        }

        formats = isByChapter ? ExportOptions.ChapterFormats : ExportOptions.Formats;
        formatBox.ItemsSource = formats.Select(NameOf).ToArray();
        // The last choice may have been for one file, and not be there for chapters.
        formatBox.SelectedIndex = Math.Max(0, formats.ToList().IndexOf(options.Format));
        channelsBox.ItemsSource = new[] { "Automatic: stereo if needed", "Mono" };
        channelsBox.SelectedIndex = options.Mono ? 1 : 0;
        qualityBox.ItemsSource = new[] { "Smaller file", "Standard", "High" };
        qualityBox.SelectedIndex = (int)options.Quality;
        loudnessBox.ItemsSource = Enum.GetValues<LoudnessChoice>().Select(choice => choice switch {
            LoudnessChoice.Off    => "Off",
            LoudnessChoice.Custom => "Custom",
            _ => LoudnessPlan.DescribeTarget(LoudnessTarget.Find(choice, customLevel)),
        }).ToArray();
        loudnessBox.SelectedIndex = (int)options.Loudness;
        levelBox.Text = LoudnessTarget.WriteCustom(customLevel);
        foreach(ComboBox box in new[] { formatBox, channelsBox, qualityBox, loudnessBox }) {
            box.SelectionChanged += (_, _) => ShowChoice();
        }
        levelBox.TextChanged += (_, _) => ShowChoice();
        marksBox.IsCheckedChanged += (_, _) => {
            if(!isShowing) wantsMarks = marksBox.IsChecked == true;
        };
        subtitlesBox.IsChecked = options.Subtitles;
        namesBox.IsChecked = options.SpeakerNames;
        this.FindControl<TextBlock>("SubtitlesText").Text = isByChapter
            ? "An .srt file beside each chapter, with the same name."
            : "An .srt file beside the audio, with the same name.";
        this.characters = (characters ?? []).Where(name => name != "")
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        firstUnnamed = options.Unnamed;
        unnamedBox = this.FindControl<ComboBox>("UnnamedBox");
        unnamedBox.ItemsSource = this.characters.Prepend("None").ToArray();
        unnamedBox.SelectedIndex = 1 + this.characters.FindIndex(name =>
            name.Equals(options.Unnamed, StringComparison.OrdinalIgnoreCase));
        subtitlesBox.IsCheckedChanged += (_, _) => ShowChoice();
        namesBox.IsCheckedChanged += (_, _) => ShowChoice();
        ShowChoice();
        Opened += async (_, _) => {
            formatBox.Focus();
            await WaitForMixAsync();
        };
        Closed += (_, _) => {
            isClosed = true;
            closing.Cancel();
        };
    }

    ExportOptions Options => new ExportOptions(
        formats[formatBox.SelectedIndex], channelsBox.SelectedIndex == 1,
        (AudioQuality)qualityBox.SelectedIndex, wantsMarks,
        (LoudnessChoice)loudnessBox.SelectedIndex, customLevel) {
        Subtitles    = subtitlesBox.IsChecked == true,
        SpeakerNames = namesBox.IsChecked == true,
        Unnamed      = characters.Count == 0 ? firstUnnamed
            : unnamedBox.SelectedIndex > 0   ? characters[unnamedBox.SelectedIndex - 1]
            : ExportOptions.Nobody,
    };

    public static string NameOf(AudioFormat format) {
        return format switch {
            AudioFormat.Mp3  => "MP3",
            AudioFormat.M4b  => "M4B audiobook",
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

    // Finds out how loud the mix is, in the background, unless that has been done, and shows it.
    async void Measure(MixLayout layout, int channels) {
        if(isClosed || !levels.TryAdd(channels, null)) return;
        CancellationToken cancel = closing.Token;
        // An exception that left it would stop the debugger, even if something caught it.
        MixLevels found = await Task.Run(() => {
            try {
                return LoudnessAnalysis.FindPlan(layout, channels, null, cancellation: cancel)
                                       .Levels;
            } catch(OperationCanceledException) {
                return null;
            }
        });
        levels[channels] = found;
        if(!isClosed) ShowChoice();
    }

    // Shows what the options do to the loudness, and how loud the script is without that.
    void ShowLoudness(ExportOptions options) {
        bool isCustom = options.Loudness == LoudnessChoice.Custom;
        this.FindControl<Control>("LevelPanel").IsVisible = isCustom;
        bool isWrong = isCustom && LoudnessTarget.ReadCustom(levelBox.Text) is null;
        exportButton.IsEnabled = !isWrong;
        loudnessText.Classes.Set("wrong", isWrong);
        loudnessText.Text = options.Loudness switch {
            LoudnessChoice.Off       => "As loud as when you play it.",
            LoudnessChoice.Podcast   => "What Apple Podcasts asks for, and right for most others.",
            LoudnessChoice.YouTube   => "YouTube turns down anything louder, so more gains nothing.",
            LoudnessChoice.Audiobook => "The level and the peaks that ACX asks for, among other " +
                                        "rules.",
            _ => isWrong ? "Type a number from -30 to -10."
                         : "From -30 to -10. The closer it is to -10, the louder.",
        };

        MixLevels now = null;
        if(live?.IsComplete == true) {
            MixLayout layout = live.Mix.Layout;
            int channels = options.ChannelsFor(layout);
            Measure(layout, channels);
            now = levels.GetValueOrDefault(channels);
        }
        levelsText.Text = now is null ? "Measuring how loud the script is…"
            : now.IsSilent ? "The script is silent."
            : $"Now at {LoudnessPlan.ListLevels(now)}";
    }

    void ShowChoice() {
        if(LoudnessTarget.ReadCustom(levelBox.Text) is double level) customLevel = level;
        ExportOptions options = Options;
        ShowLoudness(options);
        qualityPanel.IsVisible = options.Format is AudioFormat.Mp3 or AudioFormat.M4b
                                                 or AudioFormat.Ogg;
        formatText.Text = options.Format switch {
            AudioFormat.Mp3 => "Plays almost everywhere.",
            AudioFormat.M4b => "A whole audiobook in one file, for apps such as BookPlayer.",
            AudioFormat.Ogg => "As small as an MP3, but Apple's players may not play it.",
            _               => DescribeLossless(options.Format),
        };
        isShowing = true;
        marksBox.IsEnabled = hasChapters && options.CanHaveMarks;
        marksBox.IsChecked = marksBox.IsEnabled && wantsMarks;
        isShowing = false;
        marksText.Text = !hasChapters ? "This script has no chapters."
            : !options.CanHaveMarks   ? "A WAV can't have them."
            : "Let listeners go from chapter to chapter in players that can.";
        this.FindControl<Control>("NamesPanel").IsVisible = options.Subtitles;
        this.FindControl<Control>("UnnamedPanel").IsVisible = options.SpeakerNames &&
                                                              characters.Count > 0;
        tagsText.Text = DescribeTags(options.Format, metadata, isByChapter);

        // One that isn't complete would give the wrong length.
        MixLayout layout = live?.IsComplete == true ? live.Mix.Layout : null;
        ShowFiles(options, layout);
        factsText.Text = layout is null ? "Working out the length…" : DescribeScript(layout);
    }

    // Shows how big the files will be, and how many. "layout" is null until that is known.
    void ShowFiles(ExportOptions options, MixLayout layout) {
        sizeText.Text = layout is null ? "Working out the size…"
                                       : $"About {DescribeSize(options.EstimateSize(layout))}";
        if(!isByChapter) {
            filesText.Text = "1 audio file" + (options.Subtitles ? " + subtitles" : "");
        } else if(layout is not null) {
            int count = layout.Chapters.Count;
            filesText.Text = Count(count, "audio file") +
                             (options.Subtitles ? $" + {Count(count, "subtitle file")}" : "");
        }
    }

    string DescribeScript(MixLayout layout) {
        // What comes before the first chapter isn't one.
        int chapters = layout.Chapters.Count(chapter => chapter.Number > 0);
        return DescribeLength(layout.Seconds) +
               (chapters == 0 ? "" : $"  ·  {Count(chapters, "chapter")}") +
               (isByChapter ? "  ·  Separate files" : "  ·  Single file");
    }

    static string Count(int number, string noun) => $"{number} {noun}{(number == 1 ? "" : "s")}";

    // Says what files of "format" are tagged with, when the script has "metadata", and if
    // "isByChapter", what else is in their folder.
    public static string DescribeTags(AudioFormat format, BookMetadata metadata, bool isByChapter) {
        string folder = !isByChapter ? ""
            : metadata.Cover is null ? " The folder also has a playlist."
            : " The folder also has the cover and a playlist.";
        if(format == AudioFormat.Wav) return "A WAV can't have tags." + folder;
        List<string> parts = ["Title"];
        parts.AddRange(BookMetadata.Fields.Where(field => metadata.Get(field) is not null)
                                          .Select(field => field.ToLowerInvariant()));
        string list = parts.Count == 1 ? "Only the title"
            : string.Join(", ", parts.SkipLast(1)) + " and " + parts[^1];
        string hint = parts.Count > 1 ? ""
            : " Add a Metadata section to the script for the author, the cover and more.";
        return $"{(isByChapter ? "Tracks of an audiobook. " : "")}{list}.{hint}{folder}";
    }

    // Says what a format that loses nothing is good for.
    public static string DescribeLossless(AudioFormat format) {
        return format == AudioFormat.Flac
            ? "Loses nothing, like a WAV, but smaller. Most audio editors can open it."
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
