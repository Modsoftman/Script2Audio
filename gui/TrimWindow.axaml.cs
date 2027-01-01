// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog that trims a sound, by dragging handles on its waveform, and sets its volume. It plays
// what is between the handles. It closes with true if the user wants the settings that it has then,
// and false if they cancel. It doesn't change the sound.

using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

public class TrimWindow: Window {
    // How much closer each press or turn of the wheel goes.
    const double ZoomStep = 1.5;

    // How far from the left the line that shows the position is after scrolling to it.
    const double ScrollMargin = 20;

    readonly SoundEntry sound;
    readonly string folder;
    readonly SoundCache sounds;
    readonly SamplePlayer player;
    readonly TrimBar bar;
    readonly ScrollViewer scroller;
    readonly TextBlock status, keptText;
    readonly Run startText, endText, highestText;
    readonly Border warning;
    readonly Button zoomOutButton, zoomInButton;
    readonly PlayButtons playButtons;
    readonly ComboBox volumeBox;

    // The percentage that every sound of the script is multiplied by, as well as by its own volume.
    readonly double sharedVolume;

    // Looks at how far the sound has got while it plays.
    readonly DispatcherTimer timer;

    // Whether the sound has been started, and hasn't ended. It can be paused.
    bool isStarted;

    // Goes up whenever the sound starts or stops, so that audio that is still being read can tell
    // that it isn't wanted any more.
    int playNumber;

    // How many times wider the waveform is than the room for it.
    double zoom = 1;

    // The XAML loader needs a constructor without parameters.
    public TrimWindow(): this(new SoundEntry(), null, new SoundCache(), null) {
    }

    // Starts with the trims and volume of "sound". Its path is relative to "folder", which is null
    // if the script has never been saved. "sounds" decodes it, and "player" plays it.
    // "sharedVolume" is the percentage that the script has for all its sounds.
    public TrimWindow(SoundEntry sound, string folder, SoundCache sounds, SamplePlayer player,
                      double sharedVolume = 100) {
        this.sharedVolume = sharedVolume;
        this.sound = sound;
        this.folder = folder;
        this.sounds = sounds;
        this.player = player;
        AvaloniaXamlLoader.Load(this);
        bar = this.FindControl<TrimBar>("TrimBar");
        scroller = this.FindControl<ScrollViewer>("Scroller");
        status = this.FindControl<TextBlock>("Status");
        startText = this.FindNameScope().Find<Run>("StartText");
        keptText = this.FindControl<TextBlock>("KeptText");
        endText = this.FindNameScope().Find<Run>("EndText");
        warning = this.FindControl<Border>("Warning");
        highestText = this.FindNameScope().Find<Run>("HighestText");
        zoomOutButton = this.FindControl<Button>("ZoomOutButton");
        zoomInButton = this.FindControl<Button>("ZoomInButton");
        playButtons = this.FindControl<PlayButtons>("PlayButtons");

        volumeBox = this.FindControl<ComboBox>("VolumeBox");

        Title = sound.Name.Trim() == "" ? "Trim & Level" : $"Trim & Level: {sound.Name.Trim()}";
        UseOriginal();
        ShowVolume();
        bar.PropertyChanged += (_, e) => {
            if(e.Property == TrimBar.TrimStartProperty || e.Property == TrimBar.TrimEndProperty) {
                StopSound();
                ShowTrims();
            }
        };
        volumeBox.PropertyChanged += (_, e) => {
            if(e.Property != ComboBox.TextProperty) return;
            StopSound();
            ShowVolume();
        };
        playButtons.PropertyChanged += (_, e) => {
            if(e.Property == PlayButtons.IsLoopingProperty) {
                player.IsLooping = playButtons.IsLooping;
            }
        };
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += (_, _) => ShowPosition();
        scroller.SizeChanged += (_, _) => ZoomTo(zoom, 0);
        // The scroller would otherwise use the wheel first.
        scroller.AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);
        Opened += async (_, _) => await LoadAsync();
        if(player is not null) player.Finished += StopSound;
        Closed += (_, _) => {
            if(player is not null) player.Finished -= StopSound;
            StopSound();
        };
        ZoomTo(1, 0);
    }

    // The settings to use, as they are in the script.
    public string TrimStart => bar.TrimStart;
    public string TrimEnd => bar.TrimEnd;
    public string Volume => volumeBox.Text ?? "";

    // Goes back to the settings that the sound has had since before the dialog was opened.
    void UseOriginal() {
        bar.TrimStart = sound.TrimStart;
        bar.TrimEnd = sound.TrimEnd;
        volumeBox.Text = sound.Volume;
    }

    async Task LoadAsync() {
        (Waveform waveform, string problem) = await Task.Run(ReadWaveform);
        status.Text = problem is null ? "" : $"Couldn't read the sound. {problem}";
        bar.Waveform = waveform;
        playButtons.IsEnabled = waveform is not null;
        ShowTrims();
        ZoomTo(1, 0);
    }

    // Returns the waveform of the sound, or what is wrong with its file. This runs in the
    // background, as a big file can take a while.
    (Waveform Waveform, string Problem) ReadWaveform() {
        try {
            return (sounds.Get(SoundSampler.FindFile(sound, folder)).Waveform, null);
        } catch(Exception ex) when(IsFileError(ex)) {
            return (null, ex.Message);
        }
    }

    static bool IsFileError(Exception ex) {
        return ex is IOException or InvalidDataException or UnauthorizedAccessException;
    }

    void ShowTrims() {
        if(bar.Waveform is not Waveform waveform) return;
        double kept = Math.Max(0, waveform.Seconds - bar.StartSeconds - bar.EndSeconds);
        startText.Text = Invariant($"{bar.StartSeconds:0.00}s");
        keptText.Text = Invariant($"{kept:0.00}s of {waveform.Seconds:0.00}s is kept");
        endText.Text = Invariant($"{bar.EndSeconds:0.00}s");
        ShowLimit();

        static string Invariant(FormattableString text) {
            return text.ToString(CultureInfo.InvariantCulture);
        }
    }

    // Draws the waveform as high as the volume makes it. One that isn't valid is drawn as 100%.
    void ShowVolume() {
        double volume = SoundSampler.ReadNumber(Volume) ?? 100;
        if(!(volume >= 0 && volume <= ScriptParser.MaxVolume)) volume = 100;
        bar.Level = Loudness.ToGain(volume * sharedVolume / 100);
        ShowLimit();
    }

    // Says whether the limiter has to turn the sound down, and the highest volume at which it
    // wouldn't. That is rounded down, so that it is never too high.
    void ShowLimit() {
        float lowest = bar.Limiting?.Lowest ?? 1;
        double highest = Loudness.ToVolume(bar.Level * lowest) / sharedVolume * 100;
        warning.IsVisible = lowest != 1;
        highestText.Text = $"{Math.Floor(highest)}% or less.";
    }


    // Zooming

    // Makes the waveform "wanted" times as wide as the room for it, as far as there is detail to
    // show. What is "x" pixels from the left of that room stays there.
    void ZoomTo(double wanted, double x) {
        double room = scroller.Bounds.Width;
        double widest = (bar.Waveform?.Seconds ?? 0) * Waveform.PartsPerSecond;
        double most = room > 0 ? Math.Max(1, widest / room) : 1;
        double place = bar.Bounds.Width > 0 ? (scroller.Offset.X + x) / bar.Bounds.Width : 0;
        zoom = Math.Clamp(wanted, 1, most);
        zoomOutButton.IsEnabled = zoom > 1;
        zoomInButton.IsEnabled = zoom < most;
        if(room <= 0) return;
        bar.Width = room * zoom;
        scroller.UpdateLayout();
        scroller.Offset = new Vector(Math.Max(0, place * bar.Width - x), 0);
    }

    void OnZoomIn(object sender, RoutedEventArgs e) {
        ZoomTo(zoom * ZoomStep, scroller.Bounds.Width / 2);
    }

    void OnZoomOut(object sender, RoutedEventArgs e) {
        ZoomTo(zoom / ZoomStep, scroller.Bounds.Width / 2);
    }

    // With Shift, or sideways on a touchpad, the wheel scrolls as usual.
    void OnWheel(object sender, PointerWheelEventArgs e) {
        if(e.KeyModifiers != KeyModifiers.None || e.Delta.Y == 0) return;
        ZoomTo(zoom * Math.Pow(ZoomStep, e.Delta.Y), e.GetPosition(scroller).X);
        e.Handled = true;
    }


    // Playing what is between the handles

    // Plays it from its start, or pauses it, and then goes on with it. If it is still being read,
    // this stops waiting for that.
    async void OnPlay(object sender, RoutedEventArgs e) {
        if(isStarted) {
            ControlSound(playButtons.IsPlaying ? player.Pause : player.Resume);
            playButtons.IsPlaying = isStarted && !playButtons.IsPlaying;
            return;
        }
        bool isWaiting = playButtons.IsBusy;
        StopSound();
        if(isWaiting) return;
        int number = playNumber;
        playButtons.IsBusy = true;
        // The sound itself keeps the settings that it has until the dialog closes. This leaves out
        // its tempo, pitch, pan and effect, because everything here is about the file as it
        // is.
        var trimmed = new SoundEntry {
            Name      = sound.Name,
            Path      = sound.Path,
            Volume    = Volume,
            TrimStart = TrimStart,
            TrimEnd   = TrimEnd,
        };
        (byte[] audio, string problem) = await Task.Run(() => LoadSound(trimmed));
        if(number != playNumber) return;
        playButtons.IsBusy = false;
        if(problem is not null) {
            ShowPlayProblem(problem);
            return;
        }
        ControlSound(() => {
            player.IsLooping = playButtons.IsLooping; // the main window has its own
            player.Play(audio);
            isStarted = playButtons.IsPlaying = true;
            ShowPosition();
            if(isStarted) timer.Start();
        });
    }

    // Moves the line to where the sound has got to. If that takes it out of sight, this scrolls to
    // it, but not if the user has scrolled away from it.
    void ShowPosition() {
        double? last = bar.PlayPosition, now = null;
        if(isStarted && player.Position is double played) {
            // There is some silence after the end, which isn't in the file.
            now = Math.Min(bar.SoundStart + played, bar.Waveform.Seconds - bar.EndSeconds);
        }
        bar.PlayPosition = now;
        if(last is null || now is null || !IsInSight(last.Value) || IsInSight(now.Value)) return;
        scroller.Offset = new Vector(Math.Max(0, bar.FindX(now.Value) - ScrollMargin), 0);

        bool IsInSight(double seconds) {
            double x = bar.FindX(seconds) - scroller.Offset.X;
            return x >= 0 && x <= scroller.Bounds.Width;
        }
    }

    void OnRewind(object sender, RoutedEventArgs e) {
        if(!isStarted) return;
        ControlSound(player.Rewind);
        ShowPosition();
    }

    // Returns the audio, or what is wrong with it. This runs in the background.
    (byte[] Audio, string Problem) LoadSound(SoundEntry trimmed) {
        try {
            SoundSample sample = SoundSampler.Read(trimmed, folder);
            sample = sample with { Volume = sample.Volume * sharedVolume / 100 };
            return (SoundSampler.LoadToPlay(sounds.Get(sample.Path), sample), null);
        } catch(Exception ex) when(IsFileError(ex)) {
            return (null, ex.Message);
        }
    }

    // Does something that uses the player.
    void ControlSound(Action action) {
        try {
            action();
        } catch(Exception ex) when(IsFileError(ex)) {
            StopSound();
            ShowPlayProblem(ex.Message);
        }
    }

    void ShowPlayProblem(string problem) => status.Text = $"Couldn't play the sound. {problem}";

    // Stops the sound, whether it is playing, paused or still being read.
    void StopSound() {
        playNumber++;
        player?.Stop();
        timer.Stop();
        isStarted = playButtons.IsPlaying = playButtons.IsBusy = false;
        ShowPosition();
        if(bar.Waveform is not null) status.Text = ""; // or it says why there is none
    }


    // The other buttons

    void OnReset(object sender, RoutedEventArgs e) => UseOriginal();

    void OnOk(object sender, RoutedEventArgs e) => Close(true);

    void OnCancel(object sender, RoutedEventArgs e) => Close(false);
}
