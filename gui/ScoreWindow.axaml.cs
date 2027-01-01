// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// A read-only visit to the music of a recipe. The script never sees the choice of staves.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

public class ScoreWindow: Window {
    static readonly int[] sizes = [0, 6, 8, 10, 12, 16];
    static bool inferKeys;

    Score score, writtenScore, inferred;
    SynthTune tune;
    readonly ScoreView view;
    readonly ComboBox size, scope;
    readonly CheckBox free, infer;
    readonly List<CheckBox> choices = [];
    readonly HashSet<int> hidden = [];
    readonly Button staves;
    readonly TextBlock bar, status;
    readonly PlayButtons buttons;
    RecipeAudio source;
    (SoundEntry Sound, ScriptDocument Document, string Recipe, string Written) showing;
    readonly SamplePlayer player;
    double tempo;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(20) };

    bool updating, started;
    ScoreBar[] timeline = [];
    double position, loopSeconds = double.PositiveInfinity;
    double? following;
    bool moving, repeating;
    CancellationTokenSource loading;
    internal Func<bool> BeforePlay { get; set; }
    public event Action TimeChanged;

    // Positions shared with the editor are in the recipe's own seconds, before any
    // change of tempo. Only the window that started the sound controls the player.
    public double? PlayingTime => started ? position * tempo : null;
    public IReadOnlySet<int> PlayingNotes { get; private set; }
    public string Recipe => showing.Recipe;
    public SoundEntry Sound => showing.Sound;

    public ScoreWindow(): this(null, null) {}

    public ScoreWindow(SamplePlayer player, WindowSettings settings) {
        AvaloniaXamlLoader.Load(this);
        this.player = player;
        infer = this.FindControl<CheckBox>("InferKeys");
        infer.IsChecked = inferKeys;
        Activated += (_, _) => infer.IsChecked = inferKeys;
        infer.IsCheckedChanged += (_, _) => {
            inferKeys = infer.IsChecked == true;
            ShowMusic();
        };
        DialogSizes.Remember(this, settings);

        view = this.FindControl<ScoreView>("Music");
        buttons = this.FindControl<PlayButtons>("Transport");
        size = this.FindControl<ComboBox>("NoteSize");
        scope = this.FindControl<ComboBox>("Scope");
        free = this.FindControl<CheckBox>("Free");
        staves = this.FindControl<Button>("Staves");
        bar = this.FindControl<TextBlock>("BarText");
        status = this.FindControl<TextBlock>("Status");
        size.ItemsSource = new[] { "Fit", "60%", "80%", "100%", "120%", "160%" };
        size.SelectedIndex = Math.Max(0, Array.IndexOf(sizes, settings?.ReadScoreSize() ?? 0));
        size.SelectionChanged += (_, _) => {
            if(size.SelectedIndex < 0) return;
            settings?.WriteScoreSize(sizes[size.SelectedIndex]);
            ShowMusic();
        };
        scope.ItemsSource = new[] { "All", "Only what is seen" };
        scope.SelectedIndex = 0;
        scope.SelectionChanged += (_, _) => {
            if(hidden.Count > 0) ChangeSound();
        };
        free.IsCheckedChanged += (_, _) => {
            if(updating || score is null) return;
            foreach(ScoreStaff staff in score.Staves.Where(s => s.IsFree)) {
                Hide(staff, free.IsChecked != true);
            }
            ShowChoice();
        };
        view.Marked += OnMark;
        buttons.PropertyChanged += (_, e) => {
            if(e.Property == PlayButtons.IsLoopingProperty) ChangeSound();
        };
        timer.Tick += (_, _) => Follow();
        if(player is not null) player.Finished += OnFinished;
        Closed += (_, _) => {
            if(player is not null) player.Finished -= OnFinished;
            Stop();
        };
        Opened += (_, _) => view.Focus();
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
    }

    // A panel can refresh often without changing the music. Keep the mark, the chosen
    // staves and any audio in progress until the user actually changes the recipe.
    public void ShowRecipe(SoundEntry sound, ScriptDocument document, SoundCache sounds,
                           string recipe, string written = null) {
        infer.IsChecked = inferKeys;
        Title = string.IsNullOrWhiteSpace(sound?.Name) ? "Score" : $"Score: {sound.Name}";
        if(showing == (sound, document, recipe, written)) return;
        bool editing = sound is not null && sound == showing.Sound && document == showing.Document;
        Stop();
        showing = (sound, document, recipe, written);
        score = writtenScore = inferred = null;
        source = null;
        tune = null;
        following = null;
        position = 0;
        timeline = [];
        // Typing at the end of a long piece shouldn't take the reader back to bar 1.
        view.ResetPlace(keepScroll: editing);
        ShowStatus("");
        AutomationProperties.SetName(view, "Score");
        bar.Text = "";
        hidden.Clear();
        choices.Clear();
        var list = this.FindControl<StackPanel>("StaffList");
        list.Children.Clear();
        var empty = this.FindControl<TextBlock>("Empty");
        empty.IsVisible = recipe is null;
        view.IsVisible = staves.IsEnabled = recipe is not null;
        if(recipe is null) {
            empty.Text = sound is null
                ? "Choose a sound or cue with a music recipe to see its score."
                : "The score will return when the music recipe is complete.";
            staves.Content = "Staves ▾";
            free.IsChecked = free.IsEnabled = buttons.CanPlay = false;
            return;
        }
        source = new RecipeAudio(sound, document, sounds);
        tempo = source.FindTempo(recipe);
        tune = SynthRecipe.ReadTune(written ?? recipe) ?? SynthRecipe.Parse(recipe).Tune;
        ChooseScore();
        foreach(ScoreStaff staff in score.Staves) {
            var choice = new CheckBox { Content = staff.Name, IsChecked = true };
            list.Children.Add(choice);
            choices.Add(choice);
            choice.IsCheckedChanged += (_, _) => {
                if(updating) return;
                Hide(staff, choice.IsChecked != true);
                ShowChoice();
            };
        }
        free.IsEnabled = score.Staves.Any(staff => staff.IsFree);
        ShowChoice();
        ChangeSound();
    }

    void ChooseScore() {
        score = inferKeys ? inferred ??= new Score(tune, inferKeys: true)
                          : writtenScore ??= new Score(tune);
    }

    void Hide(ScoreStaff staff, bool hide) {
        if(hide) {
            hidden.Add(staff.Id);
        } else {
            hidden.Remove(staff.Id);
        }
    }

    void OnShowAll(object sender, RoutedEventArgs e) {
        if(score is null) return;
        hidden.Clear();
        ShowChoice();
    }

    void OnHideAll(object sender, RoutedEventArgs e) {
        if(score is null) return;
        hidden.UnionWith(score.Staves.Select(staff => staff.Id));
        ShowChoice();
    }

    void ShowChoice() {
        updating = true;
        foreach(ScoreStaff staff in score.Staves) {
            choices[staff.Id].IsChecked = !hidden.Contains(staff.Id);
        }
        free.IsChecked = score.Staves.Any(s => s.IsFree && !hidden.Contains(s.Id));
        staves.Content = hidden.Count == 0 ? "Staves ▾" : $"Staves ({hidden.Count} hidden) ▾";
        updating = false;
        ShowMusic();
        if(OnlyVisible) ChangeSound();
    }

    bool OnlyVisible => scope.SelectedIndex == 1;

    void ShowMusic() {
        if(tune is null) return;
        ChooseScore();
        var first = score.Staves.FirstOrDefault(s => !s.IsFree && !hidden.Contains(s.Id));
        timeline = score.Bars.Where(b => b.Staff == first?.Id).ToArray();
        bool marked = view.Mark is not null;
        view.ShowScore(score, hidden, sizes[size.SelectedIndex]);
        if(marked && view.Mark is null) {
            ShowStatus("");
            AutomationProperties.SetName(view, "Score");
        }
        Follow();
    }

    void OnMark(ScoreSign sign) {
        if(sign?.Word is null) return;
        string name = score.Staves[sign.Staff].Name;
        string where = sign.Word.IsFree ? "free timing"
                     : sign.Bar <= 0 ? "pickup" : $"bar {sign.Bar}";
        ShowStatus($"{sign.Word.Token.Text}  ·  {name}, {where}");
        AutomationProperties.SetName(view, status.Text);
        Seek(sign.Start / tempo);
    }

    void ShowStatus(string text) {
        status.Text = text;
        ToolTip.SetTip(status, text);
    }

    void Seek(double seconds) {
        position = seconds;
        if(started && player.Position is double now) Control(() => player.Skip(seconds - now));
        Follow();
    }

    void OnRewind(object sender, RoutedEventArgs e) => Seek(0);

    void OnSkip(object sender, double seconds) {
        if(started) Control(() => player.Skip(seconds));
        Follow();
    }

    void Follow() {
        if(started && player.Position is double now) position = now % loopSeconds;
        double time = following ?? position * tempo;
        view.ShowTime(time, following.HasValue ? moving : buttons.IsPlaying,
                      following.HasValue ? repeating : buttons.IsLooping);
        ScoreBar here = timeline.LastOrDefault(b => b.Start <= time);
        bar.Text = here is null ? "" : here.Number <= 0 ? "Pickup"
            : $"Bar {here.Number} of {timeline[^1].Number}";
        if(started) TimeChanged?.Invoke();
    }

    // Follow a preview or a cue without moving the mark where Score's own Play starts.
    public void FollowPlayer(double? time, bool playing = false, bool loop = false) {
        if(score is null || started || loading is not null) return;
        if(time is null && following is null) return;
        (following, moving, repeating) = (time, playing, loop);
        Follow();
    }

    void OnPlay(object sender, RoutedEventArgs e) {
        if(!buttons.CanPlay) return;
        if(started) {
            Control(() => {
                if(buttons.IsPlaying) {
                    player.Pause();
                } else {
                    player.Resume();
                }
                buttons.IsPlaying = !buttons.IsPlaying;
                if(buttons.IsPlaying) {
                    timer.Start();
                } else {
                    timer.Stop();
                }
            });
            Follow();
        } else if(loading is not null) {
            Stop();
        } else {
            if(BeforePlay?.Invoke() == false) return;
            following = null;
            Load();
        }
    }

    // Hold the place while the new audio is made. Otherwise a short piece can finish before
    // we hear any of the chosen staves. If paused, wait for Play before making the new sound.
    void ChangeSound() {
        if(score is null) return;
        bool playing = buttons.IsPlaying || loading is not null;
        if(started && player.Position is double now) position = now % loopSeconds;
        Stop();
        buttons.CanPlay = player is not null && (!OnlyVisible || hidden.Count < choices.Count);
        buttons.PlayTip = buttons.CanPlay ? "Hear the score, or pause it"
                                          : "Show a staff or choose All to hear the music.";
        Follow();
        if(playing && buttons.CanPlay) Load();
    }

    async void Load() {
        using var request = new CancellationTokenSource();
        loading = request;
        buttons.IsBusy = true;
        bool loop = buttons.IsLooping;
        var notes = OnlyVisible && hidden.Count > 0 ? score.VisibleNotes(hidden) : null;
        tempo = source.FindTempo(showing.Recipe);
        (byte[] audio, string problem) = await source.LoadAsync(showing.Recipe, loop, request.Token,
                                                               notes);
        if(request.IsCancellationRequested) return;
        loading = null;
        buttons.IsBusy = false;
        if(audio is null) {
            Stop();
            ShowStatus($"Couldn't play the sound. {problem}");
            return;
        }
        Control(() => {
            loopSeconds = loop ? SoundSampler.FindSeconds(audio) : double.PositiveInfinity;
            player.IsLooping = false;
            player.Play(audio, loop, from: position % loopSeconds);
            PlayingNotes = notes;
            started = buttons.CanSkip = buttons.IsPlaying = true;
            timer.Start();
            Follow();
        });
    }

    void Control(Action action) {
        try {
            action();
        } catch(Exception ex) when(RecipeAudio.IsSoundError(ex)) {
            Stop();
            ShowStatus($"Couldn't play the sound. {ex.Message}");
        }
    }

    void OnFinished() {
        if(!started) return;
        Stop();
        position = view.Mark?.Start / tempo ?? 0;
        Follow();
    }

    public void Stop() {
        loading?.Cancel();
        loading = null;
        timer.Stop();
        bool wasStarted = started;
        if(wasStarted) {
            player.Stop();
            view.ShowTime(position * tempo, false, buttons.IsLooping);
        }
        started = buttons.IsPlaying = buttons.IsBusy = buttons.CanSkip = false;
        PlayingNotes = null;
        if(wasStarted) TimeChanged?.Invoke();
    }

    void OnKey(object sender, KeyEventArgs e) {
        if(score is null && e.Key != Key.Escape) return;
        if(e.KeyModifiers != KeyModifiers.None || size.IsDropDownOpen || scope.IsDropDownOpen ||
           staves.Flyout.IsOpen) return;
        switch(e.Key) {
        case Key.Escape: Close(); break;
        case Key.Space: OnPlay(this, e); break;
        case Key.Left: view.MoveMark(-1); break;
        case Key.Right: view.MoveMark(1); break;
        default: return;
        }
        e.Handled = true;
    }

    void OnClose(object sender, RoutedEventArgs e) => Close();
}
