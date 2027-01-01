// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog for tapping a rhythm. It closes with true if the user wants the rhythm that it has
// then, and false if they cancel. It doesn't change the recipe.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

public class TapWindow: Window {
    // How long no key does anything after the last tap. Otherwise one that comes too late could
    // press a button, or a second Esc close the dialog.
    static readonly TimeSpan Pause = TimeSpan.FromSeconds(0.5);

    const int CountInBars = 2;

    // How many bars without a tap end it after there were some, if the user didn't choose a number
    // of bars.
    const int EmptyBars = 2;

    // Slower or faster than this, nobody can tap to it.
    const double LeastTempo = 20, MostTempo = 400;

    // How long a drum sounds when it is played back, in seconds.
    const double HitSeconds = 0.06;

    // How far across the line of blocks the time gets before that moves along. The rest shows what
    // comes next.
    const double FollowPart = 0.35;

    // The delays that can be set, in milliseconds. Many tap a little early.
    const int LeastDelay = -200, MostDelay = 500;

    // What the user taps to for calibrating: each beat, up to halfway to the next one, in as many
    // bars of 4/4, on a grid of sixteenths. If the ticks come faster than this, the sound can be so
    // late that nobody can tell which of them a tap is for.
    const double MostCalibrationTempo = 200;
    const int CalibrationBars = 4;
    static readonly Fraction CalibrationStep = new(1, 4);

    // It ends before that if there are enough taps, and then none for this many beats and seconds.
    const double EmptyBeats = 2, EmptySeconds = 2;

    // How long it seems to work out the delays, so that the user notices that it does.
    static readonly TimeSpan WorkingTime = TimeSpan.FromSeconds(2.5);

    const string NoMeter = "None";

    // What Choices.TapSteps stands for, in quarter notes, and which of them is chosen at first.
    static readonly Fraction[] Steps = [new(1, 1), new(1, 2), new(1, 4), new(1, 3)];
    const int UsualStep = 1;

    // The names that the choices are remembered under.
    const string BarsSetting = "TapBars", StepSetting = "TapStep", TicksSetting = "TapMetronome",
                 TonesSetting = "TapTones", DownSetting = "TapDelay",
                 UpSetting = "TapReleaseDelay";

    readonly SynthEditor editor;
    readonly RhythmDraft draft;
    readonly SamplePlayer player;
    readonly WindowSettings settings;
    readonly ComboBox meterBox, barsBox, stepBox, tempoBox;
    readonly CheckBox ticksBox, tonesBox;
    readonly RadioButton halfChoice, normalChoice, doubleChoice;
    readonly Button helpButton, startButton, playButton, useButton, cancelButton, tempoButton;
    readonly ToggleButton calibrateButton;
    readonly TextBlock tempoText, lengthText, status, countText;
    readonly Border lineFrame, workingBox;

    // The settings that are only for the rhythm, and those that are for calibrating too.
    readonly Control[] rhythmControls, sharedControls;
    readonly WrapPanel beatsPanel;
    readonly TextBox lengthsBox, downBox, upBox;
    readonly RecipeMarks marks;
    readonly RhythmLine line;
    readonly ScrollViewer scroller;
    readonly DispatcherTimer timer, workingTimer;

    // The tempo of the recipe where the rhythm goes, as it is heard.
    readonly double heardTempo;

    // The time signature that there is already, as the box has it.
    readonly string ownMeter;

    // Where the rhythm goes, with the time signature that is chosen, and the beats there.
    RhythmPlace place;
    Metronome metronome;
    List<MetronomeBeat> strong = [];

    // Makes the sound from when the window opens until it closes. "problem" is why it can't.
    TapClock clock = new();
    string problem;

    // While a rhythm is tapped: every key so far, with infinity as the end of one that is still
    // held, and which of them each key that is down belongs to. That is -1 for one that was pressed
    // during the count-in, which is only heard. "sounding" is the key that was pressed last.
    bool isTapping;

    // As long as Calibrate is pressed in, what the metronome was before, or else null. "trace" is
    // what was tapped for that, or null, and "outcome" what came of it. Until the delays are worked
    // out, that is null too.
    (Metronome Metronome, List<MetronomeBeat> Strong)? calibrating;
    TappedRhythm trace;
    string outcome;
    readonly List<Tap> taps = [];
    readonly Dictionary<int, int> held = [];
    int sounding;

    // How many quarter notes the metronome had ticked before the rhythm started: those of the
    // count-in and, once there is a tap, the bars that the user waited after it. "wanted" is how
    // many are tapped, or null.
    double origin;
    Fraction? wanted;

    // All keys that are down, and until when none does anything.
    readonly HashSet<int> down = [];
    DateTime quietUntil;

    bool isPlaying;

    // What is wrong with the durations that are typed.
    string mistake;

    // Whether the controls are being filled in, and not changed by the user.
    bool isShowing;

    // The XAML loader needs a constructor without parameters.
    public TapWindow(): this(new SynthEditor(), new RhythmDraft(false), 1, null, null) {
    }

    // "editor" has the recipe, with the cursor where the rhythm goes, and isn't changed. "draft" is
    // the rhythm to go on with, and keeps what is done here. "speed" is how many times faster than
    // its own tempo the recipe is heard. "player" and "settings" can be null.
    public TapWindow(SynthEditor editor, RhythmDraft draft, double speed, SamplePlayer player,
                     WindowSettings settings) {
        (this.editor, this.draft, this.player, this.settings) = (editor, draft, player, settings);
        AvaloniaXamlLoader.Load(this);
        meterBox = this.FindControl<ComboBox>("MeterBox");
        barsBox = this.FindControl<ComboBox>("BarsBox");
        stepBox = this.FindControl<ComboBox>("StepBox");
        tempoBox = this.FindControl<ComboBox>("TempoBox");
        downBox = this.FindControl<TextBox>("DownBox");
        upBox = this.FindControl<TextBox>("UpBox");
        calibrateButton = this.FindControl<ToggleButton>("CalibrateButton");
        ticksBox = this.FindControl<CheckBox>("TicksBox");
        tonesBox = this.FindControl<CheckBox>("TonesBox");
        halfChoice = this.FindControl<RadioButton>("HalfChoice");
        normalChoice = this.FindControl<RadioButton>("NormalChoice");
        doubleChoice = this.FindControl<RadioButton>("DoubleChoice");
        helpButton = this.FindControl<Button>("HelpButton");
        startButton = this.FindControl<Button>("StartButton");
        playButton = this.FindControl<Button>("PlayButton");
        useButton = this.FindControl<Button>("UseButton");
        cancelButton = this.FindControl<Button>("CancelButton");
        tempoButton = this.FindControl<Button>("TempoButton");
        tempoText = this.FindControl<TextBlock>("TempoText");
        lengthText = this.FindControl<TextBlock>("LengthText");
        status = this.FindControl<TextBlock>("Status");
        countText = this.FindControl<TextBlock>("CountText");
        lineFrame = this.FindControl<Border>("LineFrame");
        workingBox = this.FindControl<Border>("WorkingBox");
        rhythmControls = FindAll("MeterField", "BarsField", "StepField", "TicksBox", "FeelPanel",
                                 "BeatsRow");
        sharedControls = FindAll("TempoField", "TonesBox", "DelayPanel");
        beatsPanel = this.FindControl<WrapPanel>("BeatsPanel");
        lengthsBox = this.FindControl<TextBox>("LengthsBox");
        marks = this.FindControl<RecipeMarks>("Marks");
        line = this.FindControl<RhythmLine>("Line");
        scroller = this.FindControl<ScrollViewer>("Scroller");

        place = editor.FindRhythmPlace();
        heardTempo = Math.Round(place.Tempo * speed, 1);
        ownMeter = place.Meter is Meter own ? $"{own.Beats}/{own.Unit}" : NoMeter;
        isShowing = true;
        meterBox.ItemsSource = Choices.Meters.Prepend(ownMeter).Distinct().ToList();
        meterBox.SelectedItem = ownMeter;
        string wait = editor.DescribeMeterWait();
        meterBox.IsEnabled = wait is null;
        ToolTip.SetTip(meterBox, wait ??
            "How many beats there are in a bar. If you change it, it goes in the recipe, in " +
            "front of the rhythm, and a new bar starts there.");
        Dictionary<string, string> last = settings?.ReadLastSettings() ?? [];
        barsBox.SelectedIndex = Math.Max(0, Array.IndexOf(
            Choices.TapBars, last.GetValueOrDefault(BarsSetting)));
        int step = Array.IndexOf(Choices.TapSteps, last.GetValueOrDefault(StepSetting));
        stepBox.SelectedIndex = step < 0 ? UsualStep : step;
        ticksBox.IsChecked = last.GetValueOrDefault(TicksSetting) != "off";
        tonesBox.IsChecked = last.GetValueOrDefault(TonesSetting) == "on";
        downBox.Text = last.GetValueOrDefault(DownSetting) ?? "0";
        upBox.Text = last.GetValueOrDefault(UpSetting) ?? "0";
        tempoBox.Text = WriteTempo(heardTempo);
        tempoText.Text = speed == 1 ? $"{WriteTempo(place.Tempo)} in the recipe"
            : $"{WriteTempo(place.Tempo)} in the recipe, heard at {WriteTempo(heardTempo)}";
        isShowing = false;
        UseMeter();

        tempoBox.PropertyChanged += (_, e) => {
            if(e.Property != ComboBox.TextProperty || isShowing) return;
            StopPlaying();
            ShowAll();
        };
        downBox.PropertyChanged += OnDelayChanged;
        upBox.PropertyChanged += OnDelayChanged;
        lengthsBox.PropertyChanged += (_, e) => {
            if(isShowing) return;
            if(e.Property == TextBox.TextProperty) {
                ReadLengths();
            } else if(e.Property == TextBox.SelectionStartProperty ||
                      e.Property == TextBox.SelectionEndProperty) {
                SelectOnLine();
            }
        };
        lengthsBox.LostFocus += (_, _) => {
            draft.EndTyping();
            // What is right is written as it is everywhere else.
            if(mistake is null) ShowAll();
        };
        line.Changed += (rhythm, note) => {
            StopPlaying();
            draft.Change(rhythm);
            mistake = null;
            ShowAll();
            line.Selected = note;
            SelectInBox();
        };
        line.SelectionChanged += SelectInBox;
        line.Pressed += () => Press(MouseKey);
        line.Released += () => Release(MouseKey);

        // These see every key before anything in the window does.
        AddHandler(KeyDownEvent, OnAnyKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(KeyUpEvent, OnAnyKeyUp, RoutingStrategies.Tunnel, handledEventsToo: true);
        Deactivated += (_, _) => {
            if(isTapping) StopTapping();
            // The window doesn't hear of it when these are let go.
            down.Clear();
        };
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += (_, _) => ShowTime();
        workingTimer = new DispatcherTimer { Interval = WorkingTime };
        workingTimer.Tick += (_, _) => FinishCalibrating();
        Opened += (_, _) => {
            OpenSound();
            startButton.Focus();
        };
        Closed += (_, _) => {
            timer.Stop();
            workingTimer.Stop();
            clock.Dispose();
            RememberChoices();
        };
        ShowAll();

        Control[] FindAll(params string[] names) =>
            names.Select(name => this.FindControl<Control>(name)).ToArray();
    }

    // The rhythm to use, and the time signature to set in front of it, or null if it stays as it
    // is.
    public Rhythm Rhythm => draft.Rhythm;
    public string Meter => ChosenMeter == ownMeter ? null : ChosenMeter;

    // Whether no key may do what it usually does, not even F1.
    public bool TakesKeys => isTapping || IsQuiet;

    bool IsQuiet => down.Count > 0 && quietUntil != default || DateTime.UtcNow < quietUntil;

    // For calibrating, it always counts when a key is let go.
    bool AreDrums => Rhythm.AreDrums && calibrating is null;

    string ChosenMeter => meterBox.SelectedItem as string ?? ownMeter;
    bool HasTicks => ticksBox.IsChecked == true || calibrating is not null;
    Fraction Step => calibrating is not null ? CalibrationStep
                                             : Steps[Math.Max(0, stepBox.SelectedIndex)];
    // Here, a bar always starts with the rhythm, wherever it goes in one of the recipe. Otherwise
    // the count-in would start in the middle of a bar.
    RhythmGrid Grid => new(Step, metronome.Bar);

    // The tapping tempo, or null if what is typed isn't one.
    double? Tempo =>
        double.TryParse(tempoBox.Text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture,
                        out double tempo) && tempo is >= LeastTempo and <= MostTempo ? tempo : null;

    bool CanCalibrate => Tempo <= MostCalibrationTempo;

    // Whether the delays are being worked out, or seem to be.
    bool IsWorking => trace is not null && outcome is null;

    // How late the taps are, or null if what is typed is no delay.
    TapDelay? Delay => ReadDelay(downBox) is double down && ReadDelay(upBox) is double up
        ? new TapDelay(down, up) : null;

    // In seconds.
    static double? ReadDelay(TextBox box) =>
        double.TryParse(box.Text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                        CultureInfo.InvariantCulture, out double delay) &&
        delay is >= LeastDelay and <= MostDelay ? delay / 1000 : null;

    static string WriteTempo(double tempo) => tempo.ToString("0.#", CultureInfo.InvariantCulture);

    void OpenSound() {
        if(player is null) return;
        try {
            clock = player.OpenTaps();
        } catch(IOException ex) {
            problem = $"There is no sound: {ex.Message}";
            ShowAll();
        }
    }


    // The controls

    void OnChooseMeter(object sender, SelectionChangedEventArgs e) {
        if(isShowing) return;
        StopPlaying();
        UseMeter();
        ShowAll();
    }

    // Finds the bars for the time signature that is chosen, and starts with what is usual for it.
    void UseMeter() {
        place = editor.FindRhythmPlace(Meter);
        BeatFeel feel = Metronome.FindUsualFeel(place.Meter);
        isShowing = true;
        halfChoice.IsChecked = feel == BeatFeel.Half;
        normalChoice.IsChecked = feel == BeatFeel.Normal;
        doubleChoice.IsChecked = feel == BeatFeel.Double;
        isShowing = false;
        UseFeel(feel);
    }

    void UseFeel(BeatFeel feel) {
        metronome = new Metronome(place.Meter, feel);
        strong = metronome.FindStrong(place.Accent).ToList();
        line.BeamLength = metronome.BeamLength;
        beatsPanel.Children.Clear();
        foreach(MetronomeBeat beat in metronome.Beats) {
            var button = new ToggleButton {
                Content   = beat.IsOff ? "&" : beat.Word,
                Tag       = beat,
                IsChecked = strong.Contains(beat),
                IsEnabled = place.Meter is not null,
            };
            button.Classes.AddRange(["chip", "beat"]);
            AutomationProperties.SetName(button, $"Strong tick on beat {beat.Word}");
            ToolTip.SetTip(button, "Pressed in, this beat has a strong tick");
            button.IsCheckedChanged += (_, _) => {
                StopPlaying();
                if(button.IsChecked == true) {
                    strong.Add(beat);
                } else {
                    strong.Remove(beat);
                }
                ShowAll();
            };
            beatsPanel.Children.Add(button);
        }
    }

    void OnChooseFeel(object sender, RoutedEventArgs e) {
        if(isShowing || sender is not RadioButton { IsChecked: true }) return;
        StopPlaying();
        UseFeel(sender == halfChoice ? BeatFeel.Half
              : sender == doubleChoice ? BeatFeel.Double : BeatFeel.Normal);
        ShowAll();
    }

    void OnChooseStep(object sender, SelectionChangedEventArgs e) {
        if(isShowing) return;
        StopPlaying();
        if(draft.Tapped is not null) mistake = null;
        draft.Round(Step);
        ShowAll();
    }

    void OnChooseTicks(object sender, RoutedEventArgs e) {
        if(isShowing) return;
        StopPlaying();
        ShowAll();
    }

    // These are the same the next time that the dialog opens.
    void RememberChoices() {
        settings?.WriteLastSetting(BarsSetting, (string)barsBox.SelectedItem);
        settings?.WriteLastSetting(StepSetting, (string)stepBox.SelectedItem);
        settings?.WriteLastSetting(TicksSetting, ticksBox.IsChecked == true ? "on" : "off");
        if(Delay is not null) {
            settings?.WriteLastSetting(DownSetting, downBox.Text);
            settings?.WriteLastSetting(UpSetting, upBox.Text);
        }
        settings?.WriteLastSetting(TonesSetting, tonesBox.IsChecked == true ? "on" : "off");
    }

    void OnResetTempo(object sender, RoutedEventArgs e) => tempoBox.Text = WriteTempo(heardTempo);


    // Shows the rhythm in both places, and what can be done with it.
    void ShowAll() {
        isShowing = true;
        // Undo can have brought back another rounding.
        if(draft.Tapped is TappedRhythm tapped) {
            stepBox.SelectedIndex = Array.IndexOf(Steps, tapped.Grid.Step);
        }
        // What is being typed stays as it is typed.
        Rhythm typed = Rhythm.TryParse(lengthsBox.Text ?? "", Rhythm.AreDrums, out _, out _);
        if(mistake is null && (typed?.Text != Rhythm.Text || !lengthsBox.IsFocused) &&
           lengthsBox.Text != Rhythm.Text) {
            lengthsBox.Text = Rhythm.Text;
        }
        if(mistake is null) marks.Mistake = null;
        isShowing = false;
        ShowLine();

        bool hasNotes = Rhythm.Notes.Count > 0 && mistake is null, hasTempo = Tempo is not null;
        bool isCalibrating = calibrating is not null, isFree = !isTapping && !isCalibrating;
        foreach(Control control in rhythmControls) control.IsEnabled = isFree;
        foreach(Control control in sharedControls) control.IsEnabled = !isTapping && !IsWorking;
        lengthsBox.IsEnabled = isFree;
        helpButton.IsEnabled = cancelButton.IsEnabled = !isTapping;
        useButton.IsEnabled = hasNotes && isFree;
        playButton.IsEnabled = hasNotes && hasTempo && isFree;
        startButton.IsEnabled = isTapping || hasTempo && Delay is not null &&
                                             (!isCalibrating || CanCalibrate);
        startButton.Content = isTapping ? "■ Stop" : isCalibrating ? "● Calibrate Again"
                            : Rhythm.Notes.Count > 0 ? "● Do Over" : "● Start";
        playButton.Content = isPlaying ? "■ Stop" : "▶ Play Back";
        calibrateButton.IsChecked = isCalibrating;
        calibrateButton.IsEnabled = isCalibrating || !isTapping && CanCalibrate;
        ToolTip.SetTip(calibrateButton, isTapping ? "Stops, and finds the delays from your taps"
            : isCalibrating ? "Goes back to your rhythm, and keeps the delays"
            : hasTempo && !CanCalibrate
            ? $"The ticks are too fast for this. Set a tapping tempo up to {MostCalibrationTempo}."
            : "Finds the delays for you: press a key on each tick, and let it go on each tock. " +
              "The ticks are at the tapping tempo. The rhythm that you have stays as it is.");
        lineFrame.Classes.Set("calibrating", isCalibrating);
        workingBox.Classes.Set("busy", IsWorking);
        // The mouse doesn't change what was tapped for calibrating.
        line.IsTapping = isTapping || isCalibrating;
        tempoButton.IsEnabled = Tempo != heardTempo;
        AutomationProperties.SetName(line, Rhythm.Parts.Count == 0 ? "Rhythm"
                                                                   : $"Rhythm: {Rhythm.Text}");
        lengthText.Text = Rhythm.Parts.Count == 0 ? "" : metronome.DescribeLength(Rhythm.Length);
        status.Text = DescribeState();
        status.Classes.Set("mistake", !hasTempo || Delay is null ||
                                      isFree && (mistake is not null || draft.Lost > 0));
    }

    string DescribeState() {
        if(isTapping && calibrating is not null) {
            return "Calibrating: press any key on each tick, and let it go on each tock. When " +
                   "you have done that for a few bars, just stop.";
        }
        if(isTapping) {
            return "Start when you are ready: the first key that you press is the first note. " +
                   (Rhythm.AreDrums ? "" : "Hold each for as long as its note. ") + "Esc stops." +
                   (problem is null ? "" : $" {problem}");
        }
        if(calibrating is null && mistake is not null) return mistake;
        if(Tempo is null) {
            return $"The tapping tempo has to be a number from {LeastTempo} to {MostTempo}.";
        }
        if(Delay is null) return $"The delays have to be numbers from {LeastDelay} to {MostDelay}.";
        if(calibrating is not null) {
            return outcome ?? "Finding out how late you pressed the keys and let them go.";
        }
        if(problem is not null) return problem;
        if(draft.Lost > 0) {
            return (draft.Lost == 1 ? "1 tap" : $"{draft.Lost} taps") + " didn't fit before the " +
                   "end. If they belong there, choose a shorter note in Round to.";
        }
        if(Rhythm.Notes.Count == 0) {
            return "Press Start, then tap the rhythm on any keys. You can also draw it on the " +
                   "line with the mouse, or type its durations.";
        }
        return draft.Tapped is null && draft.LastTapped is not null
            ? "Round to is only for your own changes now. To round your taps again, undo those " +
              "changes with Ctrl+Z."
            : Rhythm.AreDrums
            ? "Click on the line to add a hit, drag one to move it, and press Delete to take " +
              "one out."
            : "Drag the end of a note, or the note itself. Click in a rest to add one, " +
              "double-click a note to divide it, and press Delete to make a rest of it.";
    }

    void ShowLine(double? now = null) {
        IReadOnlyList<(double, double)> places = [];
        if(trace is not null) {
            Rhythm tapped = trace.Round(out _, out places);
            line.Show(tapped, Grid, BeatPlaces, places);
            return;
        }
        draft.LastTapped?.Round(out _, out places);
        line.Show(Rhythm, Grid, BeatPlaces, places, now);
    }

    IReadOnlyList<double> BeatPlaces =>
        metronome.Beats.Select(beat => beat.Place.ToDouble()).ToList();


    // The durations as text

    void ReadLengths() {
        StopPlaying();
        Rhythm read = Rhythm.TryParse(lengthsBox.Text ?? "", Rhythm.AreDrums, out mistake,
                                      out (int Start, int End) blamed);
        marks.Mistake = mistake is null ? null : blamed;
        if(read is not null && read.Text != Rhythm.Text) draft.Change(read, isTyped: true);
        ShowAll();
        SelectOnLine();
    }

    // Returns where in the box each note is, in order.
    List<SynthToken> FindWords() => SynthTune.FindTokens(lengthsBox.Text ?? "")
        .Where(word => !word.Text.StartsWith(SynthTune.Rest)).ToList();

    // Lights up the note or the rest that is played, as in a recipe.
    void LightWord(double now) {
        double end = 0;
        int part = Rhythm.Parts.TakeWhile(
            own => (end += own.Length.ToDouble()) <= now).Count();
        marks.Light(SynthTune.FindTokens(lengthsBox.Text ?? "").Skip(part).Take(1).ToList());
    }

    void SelectOnLine() {
        if(mistake is not null || !lengthsBox.IsFocused) return;
        int at = Math.Min(lengthsBox.SelectionStart, lengthsBox.SelectionEnd);
        line.Selected = FindWords().FindIndex(word => word.Start <= at && at <= word.End);
    }

    void SelectInBox() {
        List<SynthToken> words = FindWords();
        if(mistake is not null || line.Selected < 0 || line.Selected >= words.Count) return;
        isShowing = true;
        (lengthsBox.SelectionStart, lengthsBox.SelectionEnd) =
            (words[line.Selected].Start, words[line.Selected].End);
        isShowing = false;
    }


    // Tapping

    void OnStart(object sender, RoutedEventArgs e) {
        if(isTapping) {
            StopTapping();
        } else if(calibrating is not null) {
            // The second click of a double-click on Stop mustn't start again.
            if(!IsQuiet) StartTapping(CalibrationBars);
        } else {
            StartTapping(int.TryParse(barsBox.SelectedItem as string, out int bars) ? bars : null);
        }
    }

    // Has the user press a key on each beat of a 4/4, whatever is set here, and let it go halfway
    // to the next one, to find how late they are. The button stays pressed in after that, with the
    // taps on the line, until the user presses it again.
    void OnCalibrate(object sender, RoutedEventArgs e) {
        if(isTapping) {
            StopTapping();
        } else if(calibrating is not null) {
            LeaveCalibrating();
        } else {
            StopPlaying();
            calibrating = (metronome, strong);
            metronome = new Metronome(global::Meter.Common, BeatFeel.Double);
            strong = [metronome.Beats[0]];
            line.BeamLength = metronome.BeamLength;
            StartTapping(CalibrationBars);
        }
    }

    // Shows the rhythm again. If the delays weren't worked out yet, they stay what they were.
    void LeaveCalibrating() {
        workingTimer.Stop();
        (metronome, strong) = calibrating.Value;
        calibrating = null;
        trace = null;
        outcome = null;
        line.BeamLength = metronome.BeamLength;
        scroller.Offset = default;
        ShowAll();
    }

    // Sets the delays if the taps are good enough for that, and says what came of it.
    void FinishCalibrating() {
        workingTimer.Stop();
        if(metronome.FindDelay(trace) is TapDelay late) {
            isShowing = true;
            downBox.Text = Write(late.Down);
            upBox.Text = Write(late.Up);
            isShowing = false;
            draft.SetDelay(Delay.Value);
            outcome = $"You pressed about {downBox.Text} ms and let go about {upBox.Text} ms " +
                      "late, as the arrows show. Your taps now count as that much earlier. Press " +
                      "Calibrate to go back to your rhythm.";
        } else {
            outcome = (trace.Taps.Count < Metronome.FewestTaps ? "Those taps were too few"
                                                               : "Those taps were too uneven") +
                      " to find the delays, which are what they were. Try again, or press " +
                      "Calibrate to go back to your rhythm.";
        }
        ShowAll();

        static string Write(double seconds) => Math.Clamp(Math.Round(seconds * 1000), LeastDelay,
                                                MostDelay).ToString(CultureInfo.InvariantCulture);
    }

    void OnDelayChanged(object sender, AvaloniaPropertyChangedEventArgs e) {
        if(e.Property != TextBox.TextProperty || isShowing) return;
        StopPlaying();
        if(Delay is TapDelay delay) draft.SetDelay(delay);
        ShowAll();
    }

    // Taps that many bars, or until the user stops if it is null.
    void StartTapping(int? bars) {
        if(Tempo is not double tempo) return;
        StopPlaying();
        workingTimer.Stop();
        trace = null;
        outcome = null;
        taps.Clear();
        held.Clear();
        quietUntil = default;
        origin = HasTicks ? CountInBars * metronome.Bar.ToDouble() : 0;
        wanted = null;
        if(bars is int count) {
            wanted = new Fraction(metronome.Bar.Top * count, metronome.Bar.Bottom);
        }
        isTapping = true;
        // Nothing that a key could press or type in has the focus.
        line.Selected = -1;
        line.Focus();
        ShowAll();
        clock.Play(HasTicks ? MakeTicks(-origin, double.PositiveInfinity, tempo) : [], []);
        timer.Start();
        ShowTime();
    }

    // Returns the ticks between these places of the rhythm, with their times after the first place.
    IEnumerable<(double Time, TickKind Kind)> MakeTicks(double from, double to, double tempo) {
        // The thread for the sound reads them, so what the user changes later mustn't matter.
        var stressed = strong.ToHashSet();
        bool isCalibrating = calibrating is not null;
        return metronome.FindTicks(from, to).Select(
            tick => ((tick.Place - from) * 60 / tempo,
                     stressed.Contains(tick.Beat) ? TickKind.Strong
                     : !tick.Beat.IsOff ? TickKind.Beat
                     : isCalibrating ? TickKind.Tock : TickKind.Between));
    }

    // How many quarter notes after its start the rhythm is, while it is tapped or played back. It
    // is negative during the count-in.
    double Now => (clock.Now - LateBy) * Tempo.Value / 60 - origin;

    // Without ticks, there is nothing that the taps could be late for.
    double LateBy => Late.Down;
    TapDelay Late => calibrating is not null || isTapping && !HasTicks ? default
                                                                       : Delay ?? default;

    // What was tapped up to now, with the seconds from the start of the rhythm.
    TappedRhythm Collect(double seconds) => new(
        taps.Select(tap => tap with { End = Math.Min(tap.End, seconds) }).ToList(), Tempo.Value,
        Grid, wanted, HasTicks, AreDrums, Late);

    // In seconds, without taking off the delay, which can still be changed later.
    double TapTime => clock.Now - origin * 60 / Tempo.Value;

    // "key" tells the keys apart.
    void Press(int key) {
        double time = TapTime;
        if(!isTapping || held.ContainsKey(key)) return;
        if(tonesBox.IsChecked == true) clock.Press();
        sounding = key;
        if(HasTicks && taps.Count == 0) {
            // The metronome goes on until the user starts, and those bars aren't part of it.
            if(metronome.FindFirstBar((time - LateBy) * Tempo.Value / 60,
                                      Step) is not double waited) {
                held[key] = -1;
                return;
            }
            origin += waited;
            time -= waited * 60 / Tempo.Value;
        }
        held[key] = taps.Count;
        taps.Add(new Tap(time, double.PositiveInfinity));
        // How long a drum is held means nothing.
        if(AreDrums) clock.Unpress();
        ShowTime();
    }

    void Release(int key) {
        double time = TapTime;
        if(!isTapping || !held.Remove(key, out int tap)) return;
        if(key == sounding) clock.Unpress();
        if(tap < 0) return;
        taps[tap] = taps[tap] with { End = time };
        ShowTime();
    }

    // Whether there are enough taps to calibrate with, and the user doesn't go on.
    bool HasStopped(double seconds) =>
        taps.Count >= Metronome.FewestTaps && held.Count == 0 &&
        seconds - taps.Max(tap => tap.End) >= Math.Max(EmptySeconds, EmptyBeats * 60 / Tempo.Value);

    void StopTapping() {
        if(!isTapping) return;
        TappedRhythm tapped = Collect(TapTime);
        isTapping = false;
        quietUntil = DateTime.UtcNow + Pause;
        clock.Stop();
        timer.Stop();
        held.Clear();
        if(calibrating is not null) {
            if(tapped.Taps.Count == 0) {
                LeaveCalibrating();
            } else {
                // What is missing to the end isn't a rest.
                trace = tapped with { Length = null };
                workingTimer.Start();
                scroller.Offset = default;
            }
        // Without a tap, the rhythm that there was stays.
        } else if(tapped.Round(out _).Notes.Count > 0) {
            draft.Tap(tapped);
            mistake = null;
        }
        ShowTimeOnBeats(null);
        ShowAll();
        line.Focus();
    }

    // Has the line and the beats show how far it has got, and ends it if it is time for that.
    void ShowTime() {
        if(isPlaying) {
            ShowPlaying();
            return;
        }
        if(!isTapping) return;
        double now = Now, seconds = TapTime;
        // Without ticks, the first tap is the start.
        double start = HasTicks || taps.Count == 0 ? 0 : taps[0].Start * Tempo.Value / 60;
        now -= start;
        // Until there is one, it never ends by itself, and goes through the first bar again and
        // again, as that is where the tap will be.
        bool isWaiting = taps.Count == 0;
        if(isWaiting) {
            if(now > 0) now %= metronome.Bar.ToDouble();
        } else {
            double last = held.Values.Any(tap => tap >= 0) ? now
                : (taps.Max(tap => tap.End) - LateBy) * Tempo.Value / 60 - start;
            if(calibrating is not null && HasStopped(seconds)) {
                StopTapping();
                return;
            }
            double end = wanted?.ToDouble() ??
                         Math.Max(0, last) + EmptyBars * metronome.Bar.ToDouble();
            if(now >= end) {
                StopTapping();
                return;
            }
        }
        // Until it ends, what is missing to the end isn't a rest yet, nor part of the last drum.
        Rhythm live = (Collect(seconds) with { Length = null }).Round(
            out _, out IReadOnlyList<(double, double)> places);
        // How long the last drum is depends on when the next one comes.
        bool isHeld = live.AreDrums ? taps.Count > 0 : held.Values.Any(tap => tap >= 0);
        line.Show(live, Grid, BeatPlaces, places,
                  isWaiting && !HasTicks || now < 0 ? null : now,
                  isHeld ? now : null);
        Follow(now);
        ShowTimeOnBeats(HasTicks ? now : null);
    }

    // Lights up the beat that is heard, and shows its number during the count-in.
    void ShowTimeOnBeats(double? now) {
        MetronomeBeat? beat = null;
        if(now is double time) {
            double bar = metronome.Bar.ToDouble();
            // Before the first tick is heard, there was none that this could be.
            double end = Math.Max(time, -origin) + 1e-6;
            foreach((double at, MetronomeBeat own) in metronome.FindTicks(end - bar, end)) {
                beat = own;
            }
        }
        foreach(Control button in beatsPanel.Children) {
            button.Classes.Set("now", beat is not null && beat.Equals(button.Tag));
        }
        countText.Text = !(now < 0) ? "" : beat is { IsOff: true } ? "&" : beat?.Word;
    }

    void Follow(double now) {
        double x = line.FindX(now), room = scroller.Viewport.Width;
        line.RoomAhead = room * (1 - FollowPart);
        if(x >= scroller.Offset.X && x <= scroller.Offset.X + room * FollowPart) return;
        scroller.Offset = new Vector(Math.Max(0, x - room * FollowPart), 0);
    }


    // Playing it back

    void OnPlay(object sender, RoutedEventArgs e) {
        if(isPlaying) {
            StopPlaying();
            return;
        }
        if(Tempo is not double tempo) return;
        origin = 0;
        double beat = 60 / tempo;
        List<(double, double)> tones = Rhythm.Notes.Select(note => {
            double start = note.Start.ToDouble() * beat, end = note.End.ToDouble() * beat;
            return (start, Rhythm.AreDrums ? Math.Min(end, start + HitSeconds) : end);
        }).ToList();
        clock.Play(HasTicks ? MakeTicks(0, Rhythm.Length.ToDouble(), tempo) : [], tones);
        isPlaying = true;
        ShowAll();
        timer.Start();
    }

    void ShowPlaying() {
        // The user can be dragging a note, which mustn't jump back.
        if(Now >= Rhythm.Length.ToDouble() || line.IsDragging) {
            StopPlaying();
            return;
        }
        double now = Math.Max(0, Now);
        ShowLine(now);
        Follow(now);
        ShowTimeOnBeats(HasTicks ? now : null);
        LightWord(now);
    }

    void StopPlaying() {
        if(!isPlaying) return;
        isPlaying = false;
        clock.Stop();
        timer.Stop();
        ShowTimeOnBeats(null);
        marks.Light([]);
        if(line.IsDragging) {
            playButton.Content = "▶ Play Back";
        } else {
            ShowAll();
        }
    }


    // The keys

    // Stands for the button of the mouse, which no key has the number of.
    const int MouseKey = -1;

    // The key itself, whatever Shift makes of it, or for those that have no name what they mean.
    static int Identify(KeyEventArgs e) {
        return e.PhysicalKey != PhysicalKey.None ? (int)e.PhysicalKey : 10_000 + (int)e.Key;
    }

    // The system uses these itself.
    static bool IsForSystem(Key key) {
        return key is Key.LWin or Key.RWin or Key.VolumeUp or Key.VolumeDown or Key.VolumeMute;
    }

    void OnAnyKeyDown(object sender, KeyEventArgs e) {
        if(IsForSystem(e.Key)) return;
        bool wasQuiet = IsQuiet;
        // A key that is held is pressed again and again.
        bool isNew = down.Add(Identify(e));
        if(isTapping) {
            e.Handled = true;
            if(e.Key == Key.Escape) {
                StopTapping();
            } else if(isNew) {
                Press(Identify(e));
            }
            return;
        }
        if(wasQuiet) {
            e.Handled = true;
            return;
        }
        quietUntil = default;
        if(e.Handled) return;
        if((Owner?.Owner as MainWindow)?.ChangeTextSize(e) == true) {
            e.Handled = true;
        } else if(calibrating is not null) {
            // The rhythm that an undo would change can't be seen.
            if(e.Key != Key.Escape) return;
            e.Handled = true;
            LeaveCalibrating();
        } else if(e.KeyModifiers == KeyModifiers.Control && e.Key is Key.Z or Key.Y &&
                  !tempoBox.IsKeyboardFocusWithin) {
            e.Handled = true;
            Undo(isRedo: e.Key == Key.Y);
        } else if(e.Key == Key.Escape && isPlaying) {
            e.Handled = true;
            StopPlaying();
        } else if(e.Key == Key.Escape && lengthsBox.IsFocused) {
            e.Handled = true;
            line.Focus();
        }
    }

    void OnAnyKeyUp(object sender, KeyEventArgs e) {
        if(IsForSystem(e.Key)) return;
        bool wasQuiet = IsQuiet;
        down.Remove(Identify(e));
        if(isTapping) Release(Identify(e));
        if(isTapping || wasQuiet) e.Handled = true;
    }

    void Undo(bool isRedo) {
        StopPlaying();
        // What is typed and wrong isn't a step, but it goes away first.
        if(mistake is null || isRedo) {
            if(isRedo) {
                draft.Redo();
            } else {
                draft.Undo();
            }
        }
        if(Delay is TapDelay delay) draft.SetDelay(delay);
        mistake = null;
        isShowing = true;
        lengthsBox.Text = Rhythm.Text;
        isShowing = false;
        ShowAll();
    }


    // The other buttons

    void OnUse(object sender, RoutedEventArgs e) => Close(true);

    void OnCancel(object sender, RoutedEventArgs e) => Close(false);
}
