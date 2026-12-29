// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog for choosing a character's voice. Selecting a voice plays its sample. It closes with
// the VoiceChoice, or null if it was cancelled.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;

public class VoiceWindow: Window {
    // Whether the sample can be heard now, is being downloaded, and is to be repeated.
    public static readonly StyledProperty<bool> IsSamplePlayingProperty =
        AvaloniaProperty.Register<VoiceWindow, bool>(nameof(IsSamplePlaying));
    public static readonly StyledProperty<bool> IsSampleLoadingProperty =
        AvaloniaProperty.Register<VoiceWindow, bool>(nameof(IsSampleLoading));
    public static readonly StyledProperty<bool> IsSampleLoopingProperty =
        AvaloniaProperty.Register<VoiceWindow, bool>(nameof(IsSampleLooping));

    // The language that is listed at first.
    const string DefaultLanguage = "English";

    readonly VoiceEntry character;
    readonly Func<Task<IReadOnlyList<VoiceChoice>>> getVoices;
    readonly TaskAgiClient client;
    readonly SamplePlayer player;
    readonly TextBlock status, countText, detailsHint;
    readonly ListBox voicesList;
    readonly TextBox searchBox;
    readonly ContentControl details;
    readonly Button chooseButton;

    // Each list of filters, what it filters by, and which voices it lets through whatever is
    // chosen.
    readonly (ComboBox                  List,
              Func<VoiceChoice, string> ValueOf,
              Func<VoiceChoice, bool>   PassesAny)[] filters;

    // The samples that have been downloaded, by address, so that they replay at once.
    readonly Dictionary<string, byte[]> samples;

    // Stops the sample that is being downloaded.
    CancellationTokenSource playing = new();

    // Whether the sample has been started, and hasn't ended. It can be paused.
    bool isSampleStarted;

    IReadOnlyList<VoiceChoice> choices = [];
    VoiceChoice selected;

    // Why the voices couldn't be listed, or empty.
    string loadProblem = "";

    // True while the lists are being changed by this class, rather than by the user.
    bool isUpdating;

    // The XAML loader needs a constructor without parameters.
    public VoiceWindow(): this(new VoiceEntry(), null, null, null, new()) {
    }

    // Chooses one of the voices that "getVoices" returns for "character". Samples are downloaded
    // with "client", which is null if there is no key, and played with "player". Those in "samples"
    // aren't downloaded again, and any others are added to it.
    public VoiceWindow(VoiceEntry                             character,
                       Func<Task<IReadOnlyList<VoiceChoice>>> getVoices,
                       TaskAgiClient                          client,
                       SamplePlayer                           player,
                       Dictionary<string, byte[]>             samples) {
        this.character = character;
        this.getVoices = getVoices;
        this.client = client;
        this.player = player;
        this.samples = samples;

        AvaloniaXamlLoader.Load(this);
        status = this.FindControl<TextBlock>("Status");
        countText = this.FindControl<TextBlock>("CountText");
        detailsHint = this.FindControl<TextBlock>("DetailsHint");
        voicesList = this.FindControl<ListBox>("VoicesList");
        searchBox = this.FindControl<TextBox>("SearchBox");
        details = this.FindControl<ContentControl>("Details");
        chooseButton = this.FindControl<Button>("ChooseButton");
        filters = [
            (this.FindControl<ComboBox>("TypeFilter"),     choice => choice.Type,     _ => false),
            (this.FindControl<ComboBox>("GenderFilter"),   choice => choice.Gender,   _ => false),
            (this.FindControl<ComboBox>("AgeFilter"),      choice => choice.Age,      _ => false),
            (this.FindControl<ComboBox>("LanguageFilter"), choice => choice.Language,
             choice => choice.SpeaksAnyLanguage),
        ];

        Title = character.Name.Trim() == "" ? "Choose a Voice"
                                            : $"Choose a Voice for {character.Name}";
        ShowFilters();
        searchBox.TextChanged += (_, _) => OnFilter();
        // Enter after a search would otherwise choose the selected voice and close the window.
        searchBox.KeyDown += (_, e) => e.Handled = e.Key == Key.Enter;
        // The window gets these keys first, so that they work wherever the focus is.
        AddHandler(KeyDownEvent, OnArrowKey, RoutingStrategies.Tunnel);
        voicesList.AddHandler(KeyDownEvent, OnListKey, RoutingStrategies.Tunnel);
        Opened += async (_, _) => await LoadAsync();
        if(player is not null) player.Finished += StopSample;
        Closed += (_, _) => {
            if(player is not null) player.Finished -= StopSample;
            StopSample();
        };
    }

    public bool IsSamplePlaying {
        get => GetValue(IsSamplePlayingProperty);
        private set => SetValue(IsSamplePlayingProperty, value);
    }

    public bool IsSampleLoading {
        get => GetValue(IsSampleLoadingProperty);
        private set => SetValue(IsSampleLoadingProperty, value);
    }

    public bool IsSampleLooping {
        get => GetValue(IsSampleLoopingProperty);
        set => SetValue(IsSampleLoopingProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
        base.OnPropertyChanged(change);
        if(change.Property == IsSampleLoopingProperty) player.IsLooping = IsSampleLooping;
    }

    async Task LoadAsync() {
        status.Text = "Loading the voices…";
        try {
            choices = await getVoices();
        } catch(TaskAgiException ex) {
            choices = VoiceChoice.KnownVoices();
            loadProblem = $"{ex.Message} Only the voices that script2audio knows are listed, " +
                          "without samples.";
        }
        if(!IsVisible) return; // it was closed while they loaded

        status.Text = loadProblem;
        ShowFilters();
        Select(choices.FirstOrDefault(choice => choice.IsVoiceOf(character)));
        ShowVoices();
        if(selected is not null) voicesList.ScrollIntoView(selected);
        voicesList.Focus();
    }


    // The filters

    // Offers the values that the voices have.
    void ShowFilters() {
        isUpdating = true;
        foreach((ComboBox list, Func<VoiceChoice, string> valueOf, _) in filters) {
            list.ItemsSource = FilterOption.FromValues(choices.Select(valueOf))
                                           .Prepend(FilterOption.Any).ToList();
        }
        ResetFilters();
        isUpdating = false;
    }

    // Goes back to the default language, if there are voices in it, and any value for the rest.
    void ResetFilters() {
        foreach((ComboBox list, _, _) in filters) {
            list.SelectedItem = list.Name == "LanguageFilter"
                ? list.Items.Cast<FilterOption>().FirstOrDefault(
                      option => option.Value == DefaultLanguage, FilterOption.Any)
                : FilterOption.Any;
        }
    }

    void OnFilter(object sender, SelectionChangedEventArgs e) => OnFilter();

    void OnFilter() {
        if(!isUpdating) ShowVoices();
    }

    void OnClearFilters(object sender, RoutedEventArgs e) {
        isUpdating = true;
        ResetFilters();
        searchBox.Text = "";
        isUpdating = false;
        ShowVoices();
        if(selected is not null) voicesList.ScrollIntoView(selected);
    }

    // Lists the voices that pass every filter and match the search. The selected one stays
    // selected, even if it isn't among them.
    void ShowVoices() {
        List<VoiceChoice> shown = choices.Where(choice => Passes(choice, null)).ToList();

        isUpdating = true;
        CountOptions();
        voicesList.ItemsSource = shown;
        voicesList.SelectedItem = shown.Contains(selected) ? selected : null;
        isUpdating = false;
        countText.Text = shown.Count == choices.Count
            ? $"{shown.Count} voices" : $"{shown.Count} of {choices.Count} voices";
    }

    // Counts each list's options among the voices that pass the other filters and the search,
    // so that a number says how many voices choosing it would list. What is chosen stays so.
    void CountOptions() {
        foreach((ComboBox list, Func<VoiceChoice, string> valueOf,
                 Func<VoiceChoice, bool> passesAny) in filters) {
            string chosen = ((FilterOption)list.SelectedItem)?.Value;
            List<VoiceChoice> counted = choices.Where(choice => Passes(choice, list)).ToList();
            List<FilterOption> options = FilterOption
                .FromValues(choices.Select(valueOf), counted.Select(valueOf),
                            counted.Count(passesAny))
                .Prepend(FilterOption.Any).ToList();
            list.ItemsSource = options;
            list.SelectedItem = options.First(option => option.Value == chosen);
        }
    }

    // Returns whether the choice matches the search and passes every filter but "except", which is
    // null to apply them all.
    bool Passes(VoiceChoice choice, ComboBox except) {
        return choice.Matches(searchBox.Text)
            && filters.All(filter => filter.List == except
                || filter.PassesAny(choice)
                || ((FilterOption)filter.List.SelectedItem).Allows(filter.ValueOf(choice)));
    }


    // The selected voice

    void Select(VoiceChoice choice) {
        selected = choice;
        details.Content = choice;
        details.IsVisible = choice is not null;
        detailsHint.IsVisible = choice is null;
        chooseButton.IsEnabled = choice is not null;
    }

    async void OnSelect(object sender, SelectionChangedEventArgs e) {
        if(isUpdating || voicesList.SelectedItem is not VoiceChoice choice) return;
        Select(choice);
        await PlaySampleAsync();
    }

    // Up and Down go to the next voice in the list, and Left and Right to its ends. They always
    // select a voice and play it, even if it is the one that was selected already.
    async void OnArrowKey(object sender, KeyEventArgs e) {
        if(e.KeyModifiers != KeyModifiers.None) return;
        // The index is -1 if the selected voice isn't listed.
        int index = voicesList.SelectedIndex, last = voicesList.ItemCount - 1;
        int? target = e.Key switch {
            Key.Up    => index < 0 ? last : Math.Max(index - 1, 0),
            Key.Down  => Math.Min(index + 1, last),
            Key.Left  => 0,
            Key.Right => last,
            _         => null,
        };
        if(target is null) return;
        e.Handled = true;
        if(last < 0) return;

        isUpdating = true;
        voicesList.SelectedIndex = target.Value;
        isUpdating = false;
        voicesList.ScrollIntoView(target.Value);
        // Enter then chooses the voice, and a list of filters that is open closes.
        foreach((ComboBox list, _, _) in filters) list.IsDropDownOpen = false;
        voicesList.Focus();
        Select((VoiceChoice)voicesList.SelectedItem);
        await PlaySampleAsync();
    }

    // Enter chooses the voice. The list would otherwise keep the key from the default button.
    void OnListKey(object sender, KeyEventArgs e) {
        if(e.Key != Key.Enter || selected is null) return;
        e.Handled = true;
        Close(selected);
    }

    // Plays the sample, or pauses it, and then goes on with it.
    async void OnPlay(object sender, RoutedEventArgs e) {
        if(IsSampleLoading) return;
        if(!isSampleStarted) {
            await PlaySampleAsync();
            return;
        }
        ControlSample(IsSamplePlaying ? player.Pause : player.Resume);
        IsSamplePlaying = isSampleStarted && !IsSamplePlaying;
    }

    void OnRewind(object sender, RoutedEventArgs e) {
        if(isSampleStarted) ControlSample(player.Rewind);
    }

    // Does something of the player's to the sample.
    void ControlSample(Action action) {
        try {
            action();
        } catch(IOException ex) {
            StopSample();
            status.Text = $"Couldn't play the sample. {ex.Message}";
        }
    }

    // Plays the sample of the selected voice, if it has one, in place of any other.
    async Task PlaySampleAsync() {
        StopSample();
        VoiceChoice choice = selected;
        if(string.IsNullOrEmpty(choice.Sample)) return;

        CancellationToken stopped = playing.Token;
        try {
            if(!samples.TryGetValue(choice.Sample, out byte[] sample)) {
                status.Text = $"Loading the sample of {choice.Name}…";
                IsSampleLoading = true;
                sample = await client.DownloadSampleAsync(choice.Sample, stopped);
                samples[choice.Sample] = sample;
            }
            if(stopped.IsCancellationRequested) return;
            status.Text = loadProblem;
            IsSampleLoading = false;
            player.IsLooping = IsSampleLooping;
            player.Play(sample);
            isSampleStarted = IsSamplePlaying = true;
        } catch(OperationCanceledException) {
            // Another voice was selected, or the window was closed.
        } catch(Exception ex) when(ex is TaskAgiException || ex is IOException ||
                                   ex is UnauthorizedAccessException) {
            if(!stopped.IsCancellationRequested) {
                StopSample();
                status.Text = $"Couldn't play the sample. {ex.Message}";
            }
        }
    }

    // Stops the sample, whether it is playing or still on its way.
    void StopSample() {
        playing.Cancel();
        playing = new CancellationTokenSource();
        player?.Stop();
        isSampleStarted = IsSamplePlaying = IsSampleLoading = false;
        status.Text = loadProblem;
    }


    // Closing, which also stops the sample

    void OnChoose(object sender, RoutedEventArgs e) => Close(selected);

    void OnCancel(object sender, RoutedEventArgs e) => Close(null);

    void OnDoubleTapped(object sender, TappedEventArgs e) {
        // Not the scroll bar, or the space under the last voice.
        bool isRow = (e.Source as Control)?.FindAncestorOfType<ListBoxItem>(true) is not null;
        if(isRow && selected is not null) Close(selected);
    }
}
