// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog that makes a recipe for a sound without a file, with a piano or drums for the notes.
// The recipe is text, and SynthEditor does everything to it, so this only shows what that says. It
// closes with true if the user wants the recipe, and false if they cancel. It doesn't change the
// sound.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;

public class SynthWindow: Window {
    // How many seconds a key that is clicked stays lit at least, and how long a note that is played
    // by itself takes to fade when its time is up.
    const double ShortestPress = 0.25, NoteFade = 0.08;

    // The least heights of the piano and of the recipe, how high that is for a sound without
    // notes, how high the drums are when there is no piano to take turns with, all but the first
    // for text of the normal size. Two rows of foley are a little lower, as it has menus too, which
    // are this wide for text of the normal size.
    const double LeastPianoHeight = 150, LeastRecipeHeight = 128, PlainRecipeHeight = 186,
                 PadsHeight = 116, FoleyPadsHeight = 76, MenuWidth = 136;

    // In the list of what a setting is for.
    const string Everything = "Everything";

    readonly SynthEditor editor = new();
    readonly SoundEntry sound;
    readonly ScriptDocument document;
    readonly SoundCache sounds;
    readonly SamplePlayer player;

    readonly ComboBox kindBox, lengthBox, tempoBox, durationBox, forBox;
    readonly TextBox recipeBox, wordsBox;
    readonly TextBlock aboutText, status, morseText;
    readonly Control wordsPanel, notesPanel, pianoPanel, keysHelp, padsHelp, forcePanel,
                     unevenPanel, forPanel, voicePanel, foleyPanel, instrumentPanel, meterPanel,
                     rubatoPanel, accentPanel;
    readonly Button useButton, deleteButton, tieButton, tempoRampButton,
                    volumeRampButton, panRampButton, forceRampButton, voiceRampButton, glideButton,
                    downButton, upButton;
    readonly ToggleButton chordButton;

    // Each brings the Insert button of a setting that can be for a single sound up to date.
    readonly List<Action> settingButtons = [];
    readonly PianoKeys piano;
    readonly ScrollViewer scroller, padsScroller;
    readonly SizeHandle recipeHandle;
    readonly DrumPads pads;
    readonly RecipeMarks marks;
    readonly PlayButtons playButtons;

    // The sounds of foley that have a pad, as places in SynthRecipe.Foley. None goes away while the
    // dialog is open, or the others would move.
    readonly List<int> foleyPads = [];

    // The simple effect that is chosen, or was last. Only one of them can be in a recipe.
    readonly Panel simplePanel;
    SynthKind simple = SynthKind.All.First(kind => kind.IsSimple);

    // Whether this is changing the controls, and not the user.
    bool isShowing;

    // Whether the tempo and the durations are shown in ticks, and their tips if they aren't.
    bool hasTicks;
    readonly (object Tempo, object Duration) noteTips;

    // What is wrong with playing it, until something changes.
    string playProblem;

    // The keys that were just clicked, which stay lit for as long as their note is held.
    IReadOnlyList<int> pressedKeys = [];
    readonly DispatcherTimer pressTimer = new();

    // Whether Chord is on because the user typed a +.
    bool isChordTyped;

    // Whether the sound has been started, and hasn't ended. It can be paused.
    bool isStarted;

    // While the sound is started, its notes, whose words are where they are in the box, or null if
    // it has none, how many seconds of them go by in each second, and how long the audio is before
    // it repeats, if it does. The timer has the piano and the recipe follow it.
    SynthTune playingTune;
    double playingTempo, playingSeconds;
    readonly DispatcherTimer keysTimer = new() { Interval = TimeSpan.FromMilliseconds(30) };

    // The audio of the recipe as it is now, which is made once the user has left it alone for a
    // moment, so that Play has less to wait for. It is null until then, and "cancelPrepared" stops
    // it when the recipe changes.
    (string Recipe, bool IsLooping) toPrepare;
    Task<(byte[] Audio, string Problem)> prepared;
    CancellationTokenSource cancelPrepared;
    readonly DispatcherTimer prepareTimer = new() { Interval = TimeSpan.FromSeconds(0.5) };

    // Goes up whenever a sound starts or stops, so that audio that is still being made can tell
    // that it isn't wanted any more.
    int playNumber;

    // The XAML loader needs a constructor without parameters.
    public SynthWindow(): this(new SoundEntry(), new ScriptDocument(), new SoundCache(), null) {
    }

    // Starts with the recipe of "sound", if it has one. "document" is the script that it is in,
    // "sounds" makes the audio, and "player" plays it.
    public SynthWindow(SoundEntry sound, ScriptDocument document, SoundCache sounds,
                       SamplePlayer player) {
        this.sound = sound;
        this.document = document;
        this.sounds = sounds;
        this.player = player;
        AvaloniaXamlLoader.Load(this);
        kindBox = this.FindControl<ComboBox>("KindBox");
        lengthBox = this.FindControl<ComboBox>("LengthBox");
        tempoBox = this.FindControl<ComboBox>("TempoBox");
        durationBox = this.FindControl<ComboBox>("DurationBox");
        noteTips = (ToolTip.GetTip(tempoBox), ToolTip.GetTip(durationBox));
        recipeBox = this.FindControl<TextBox>("RecipeBox");
        wordsBox = this.FindControl<TextBox>("WordsBox");
        aboutText = this.FindControl<TextBlock>("AboutText");
        status = this.FindControl<TextBlock>("Status");
        morseText = this.FindControl<TextBlock>("MorseText");
        wordsPanel = this.FindControl<Control>("WordsPanel");
        notesPanel = this.FindControl<Control>("NotesPanel");
        useButton = this.FindControl<Button>("UseButton");
        deleteButton = this.FindControl<Button>("DeleteButton");
        tieButton = this.FindControl<Button>("TieButton");
        tempoRampButton = this.FindControl<Button>("TempoRampButton");
        volumeRampButton = this.FindControl<Button>("VolumeRampButton");
        panRampButton = this.FindControl<Button>("PanRampButton");
        forceRampButton = this.FindControl<Button>("ForceRampButton");
        voiceRampButton = this.FindControl<Button>("VoiceRampButton");
        glideButton = this.FindControl<Button>("GlideButton");
        downButton = this.FindControl<Button>("DownButton");
        upButton = this.FindControl<Button>("UpButton");
        chordButton = this.FindControl<ToggleButton>("ChordButton");
        piano = this.FindControl<PianoKeys>("Piano");
        piano.Height = LeastPianoHeight;
        scroller = this.FindControl<ScrollViewer>("Scroller");
        recipeHandle = this.FindControl<SizeHandle>("RecipeHandle");
        pianoPanel = this.FindControl<Control>("PianoPanel");
        keysHelp = this.FindControl<Control>("KeysHelp");
        pads = this.FindControl<DrumPads>("Pads");
        padsScroller = this.FindControl<ScrollViewer>("PadsScroller");
        padsHelp = this.FindControl<Control>("PadsHelp");
        foleyPanel = this.FindControl<Control>("FoleyPanel");
        simplePanel = this.FindControl<Panel>("SimplePanel");
        forcePanel = this.FindControl<Control>("ForcePanel");
        unevenPanel = this.FindControl<Control>("UnevenPanel");
        voicePanel = this.FindControl<Control>("VoicePanel");
        forPanel = this.FindControl<Control>("ForPanel");
        forBox = this.FindControl<ComboBox>("ForBox");
        instrumentPanel = this.FindControl<Control>("InstrumentPanel");
        meterPanel = this.FindControl<Control>("MeterPanel");
        rubatoPanel = this.FindControl<Control>("RubatoPanel");
        accentPanel = this.FindControl<Control>("AccentPanel");
        playButtons = this.FindControl<PlayButtons>("PlayButtons");
        marks = this.FindControl<RecipeMarks>("Marks");

        Title = sound.Name.Trim() == "" ? "Synthesize" : $"Synthesize: {sound.Name.Trim()}";
        foreach((string heading, IReadOnlyList<SynthKind> kinds) in SynthKind.Groups) {
            if(heading is not null) {
                var item = new ComboBoxItem { Content = heading, IsEnabled = false };
                // Otherwise, typing its first letter would choose it.
                TextSearch.SetText(item, " ");
                kindBox.Items.Add(item);
            }
            foreach(SynthKind kind in kinds) {
                if(kind.IsSimple) simplePanel.Children.Add(MakeChoice(kind));
                // The first stands for all of them.
                if(kind.IsSimple && kind != simple) continue;
                kindBox.Items.Add(new ComboBoxItem {
                    Content = kind.IsSimple ? SynthKind.SimpleTitle : kind.Title,
                    Tag     = kind,
                });
            }
        }
        var menus = this.FindControl<Panel>("FoleyMenus");
        foreach(FoleyCategory category in FoleyCategory.All) menus.Children.Add(MakeMenu(category));
        if(SynthRecipe.IsRecipe(sound.Path)) {
            string recipe = SynthRecipe.Unwrap(sound.Path);
            editor.Set(recipe, recipe.Length, recipe.Length);
            recipeBox.Text = recipe;
            recipeBox.CaretIndex = recipe.Length;
        }
        recipeBox.PropertyChanged += (_, e) => {
            if(isShowing || e.Property != TextBox.TextProperty &&
               e.Property != TextBox.SelectionStartProperty &&
               e.Property != TextBox.SelectionEndProperty) {
                return;
            }
            if(e.Property == TextBox.TextProperty) StopSound();
            pressedKeys = [];
            editor.Set(recipeBox.Text ?? "", recipeBox.SelectionStart, recipeBox.SelectionEnd);
            ShowControls(editor.UnfinishedSound);
        };
        // The box itself handles these first. Every click on a note plays it, but a key only does
        // when it moves the cursor to another one.
        recipeBox.AddHandler(PointerPressedEvent, (_, e) => {
            if(e.GetCurrentPoint(recipeBox).Properties.IsLeftButtonPressed) PlayNote(false);
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        int? place = null;
        recipeBox.AddHandler(KeyDownEvent, (_, _) => place = editor.Place,
                             RoutingStrategies.Tunnel);
        recipeBox.AddHandler(KeyDownEvent, (_, e) => {
            bool isMove = e.Key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or
                                   Key.End && !e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            if(isMove && editor.Place != place) PlayNote(false);
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        recipeBox.AddHandler(TextInputEvent, TypeInRecipe, RoutingStrategies.Tunnel);
        recipeBox.LostFocus += (_, _) => ShowFoleyPads();
        pressTimer.Tick += (_, _) => {
            ReleaseKeys();
            ShowControls();
        };
        keysTimer.Tick += (_, _) => ShowKeys();
        prepareTimer.Tick += (_, _) => Prepare();
        wordsBox.PropertyChanged += (_, e) => {
            if(!isShowing && e.Property == TextBox.TextProperty) {
                Change(() => editor.Words = wordsBox.Text ?? "");
            }
        };
        lengthBox.PropertyChanged += (_, e) => {
            if(!isShowing && e.Property == ComboBox.TextProperty) {
                Change(() => editor.Length = lengthBox.Text ?? "");
            }
        };
        ConnectSetting(SynthEditor.Instrument, "InstrumentBox", "InstrumentButton");
        ConnectSetting(SynthEditor.Tempo, "TempoBox", "TempoButton");
        ConnectSetting(SynthEditor.Meter, "MeterBox", "MeterButton");
        ConnectSetting(SynthEditor.Rubato, "RubatoBox", "RubatoButton");
        ConnectSetting(SynthEditor.Accent, "AccentBox", "AccentButton");
        ConnectSetting(SynthEditor.Duration, "DurationBox", "DurationButton");
        ConnectSetting(SynthEditor.Volume, "VolumeBox", "VolumeButton");
        ConnectSetting(SynthEditor.Pan, "PanBox", "PanButton");
        ConnectSetting(SynthEditor.Force, "ForceBox", "ForceButton");
        ConnectSetting(SynthEditor.Uneven, "UnevenBox", "UnevenButton");
        ConnectSetting(SynthEditor.Voice, "VoiceBox", "VoiceButton");
        playButtons.PropertyChanged += (_, e) => {
            // A sound that repeats is made differently, so that its last notes ring over the start.
            if(e.Property != PlayButtons.IsLoopingProperty) return;
            bool wasWanted = isStarted || playButtons.IsBusy;
            if(wasWanted) StopSound();
            PrepareSoon();
            if(wasWanted) OnPlay(this, null);
        };
        piano.Pressed += PressKey;
        piano.PropertyChanged += (_, e) => {
            if(e.Property == PianoKeys.FirstProperty || e.Property == BoundsProperty) ShowOctaves();
        };
        pads.Pressed += PressKey;
        scroller.SizeChanged += (_, _) => ShareHeight();
        aboutText.PropertyChanged += (_, e) => {
            // Another sound has other things around the recipe, which have to be laid out first.
            if(e.Property == TextBlock.TextProperty) ShareHeightSoon();
        };
        // So does another instrument in the same recipe.
        pads.PropertyChanged += (_, e) => {
            if(e.Property == IsVisibleProperty) ShareHeightSoon();
        };
        if(player is not null) player.Finished += StopSound;
        Closed += (_, _) => {
            if(player is not null) player.Finished -= StopSound;
            StopSound();
            DropPrepared();
        };
        Opened += (_, _) => (editor.Kind is null ? (Control)kindBox : recipeBox).Focus();
        ShowControls();
    }

    // The recipe, as it goes in the script.
    public string Recipe => editor.Recipe;


    // The main window has the size of the text for this one too.
    protected override void OnKeyDown(KeyEventArgs e) {
        if((Owner as MainWindow)?.ChangeTextSize(e) == true) {
            e.Handled = true;
            ShareHeightSoon();
        }
        base.OnKeyDown(e);
    }


    // Chooses the sound with this name, one of SynthRecipe.Names.
    public void Choose(string name) {
        Change(() => editor.Choose(SynthKind.All.First(kind => kind.Name == name)));
    }


    // Changing the recipe

    // Changes the recipe, and shows what comes of it. If "returnsToText" is true, the text gets the
    // focus back.
    void Change(Action change, bool returnsToText = false) {
        string before = editor.Text;
        change();
        if(editor.Text != before) StopSound();
        ShowText();
        ShowControls();
        if(returnsToText) recipeBox.Focus();
    }

    // Brings the box up to date with the recipe. It only replaces what is different, as if the user
    // had typed it, so that Ctrl+Z works.
    void ShowText() {
        isShowing = true;
        string old = recipeBox.Text ?? "", text = editor.Text;
        if(old != text) {
            int shorter = Math.Min(old.Length, text.Length), start = 0, end = 0;
            while(start < shorter && old[start] == text[start]) start++;
            while(end < shorter - start && old[^(end + 1)] == text[^(end + 1)]) end++;
            recipeBox.SelectionStart = start;
            recipeBox.SelectionEnd = old.Length - end;
            recipeBox.SelectedText = text[start..^end];
        }
        recipeBox.CaretIndex = editor.SelectionEnd;
        recipeBox.SelectionStart = editor.SelectionStart;
        recipeBox.SelectionEnd = editor.SelectionEnd;
        isShowing = false;
    }

    // Has F1 be about the sound that is chosen, where that makes a difference.
    void ShowTopics(SynthKind kind) {
        HelpTopic about = HelpTopic.ForInstrument(kind?.Name);
        HelpLink.SetTopic(kindBox, $"{about.Document}#{about.Heading}");
        HelpLink.SetTopic(forcePanel, "MUSIC_NOTATION.md#" +
            (kind?.Name == SynthRecipe.WeatherName ? "weather" : "foley"));
        bool hasTicks = kind is not null && SynthRecipe.HasTicks(kind.Name);
        foreach(Control box in new[] { durationBox, lengthBox }) {
            HelpLink.SetTopic(box, "MUSIC_NOTATION.md#" + (hasTicks ? "ticks" : "durations"));
        }
    }

    // Brings everything but the text up to date with it. "unfinished" is a sound that gets no pad
    // yet, or null.
    void ShowControls(string unfinished = null) {
        isShowing = true;
        SynthKind kind = editor.Kind;
        kindBox.SelectedItem = kindBox.Items.OfType<ComboBoxItem>().FirstOrDefault(
            item => item.Tag is SynthKind own &&
                    (own == kind || own.IsSimple && kind is { IsSimple: true }));
        simplePanel.IsVisible = kind is { IsSimple: true };
        if(simplePanel.IsVisible) simple = kind;
        foreach(RadioButton choice in simplePanel.Children.Cast<RadioButton>()) {
            choice.IsChecked = choice.Tag == simple;
        }
        aboutText.Text = simplePanel.IsVisible ? SynthKind.SimpleAbout : kind?.About ??
                         "These sounds need no file. The app makes them itself, for free.";
        notesPanel.IsVisible = kind is { IsInstrument: true };
        // With notes, there is too much under it for that to have a line of its own.
        aboutText.IsVisible = !notesPanel.IsVisible;
        ToolTip.SetTip(kindBox, notesPanel.IsVisible ? aboutText.Text : null);
        wordsPanel.IsVisible = kind is { IsInstrument: false, HasNotes: true };
        // They are for the instrument where the cursor is, which can be another one.
        pads.IsVisible = padsScroller.IsVisible = editor.Hits is not null;
        foleyPanel.IsVisible = kind?.Name == SynthRecipe.FoleyName;
        padsHelp.IsVisible = pads.IsVisible && !foleyPanel.IsVisible;
        if(pads.IsVisible) pads.Names = editor.Hits;
        ShowFoleyPads(unfinished);
        forcePanel.IsVisible = kind is not null && SynthRecipe.HasForce(kind.Name);
        unevenPanel.IsVisible = kind?.Name == SynthRecipe.FoleyName;
        voicePanel.IsVisible = forPanel.IsVisible = unevenPanel.IsVisible;
        ShowSounds();
        ShowTopics(kind);
        // Foley and weather can't be mixed with instruments, and don't sound like a machine anyway.
        instrumentPanel.IsVisible = meterPanel.IsVisible = rubatoPanel.IsVisible =
            accentPanel.IsVisible = !forcePanel.IsVisible;
        pianoPanel.IsVisible = keysHelp.IsVisible = tieButton.IsVisible = glideButton.IsVisible =
            !pads.IsVisible;
        // All that any of its instruments can play stay there, so that nothing moves as the cursor
        // goes from one to another.
        double shape = piano.Shape;
        if(pianoPanel.IsVisible) piano.SetRange(editor.WidestRange, editor.Range);
        if(piano.Shape != shape) ShareHeightSoon();

        ShowTicks();
        ShowIn(lengthBox, ComboBox.TextProperty, editor.Length);
        ShowIn(wordsBox, TextBox.TextProperty, wordsPanel.IsVisible ? editor.Words : "");
        morseText.Text = SynthRecipe.WriteMorse(wordsPanel.IsVisible ? editor.Words : "");
        deleteButton.IsEnabled = editor.HasTarget;
        tieButton.IsEnabled = editor.CanTie;
        tempoRampButton.IsEnabled = editor.CanStartRamp(SynthEditor.Tempo);
        ShowSettings();
        glideButton.IsEnabled = editor.CanGlide;
        LightKeys(FindLitKeys());

        string mistake = editor.Mistake;
        marks.Mistake = editor.FindMistake();
        useButton.IsEnabled = mistake is null;
        playButtons.IsEnabled = mistake is null && !SoundSampler.IsTbd(Recipe);
        status.Text = editor.Text.Trim() == "" ? "" : mistake ?? playProblem ??
                      DescribeLength(SynthRecipe.Parse(Recipe));
        ToolTip.SetTip(status, status.Text == "" ? null : status.Text);
        isShowing = false;
        PrepareSoon();

        // What the user is typing may have a blank at its end that isn't in the recipe, or be empty
        // for a moment.
        static void ShowIn(Control box, StyledProperty<string> property, string text) {
            string shown = (box.GetValue(property) ?? "").Trim();
            if(shown == "" && box.IsKeyboardFocusWithin) return;
            if(shown != text) box.SetCurrentValue(property, text);
        }
    }

    // Adds a pad for each sound of foley that the recipe has, but for "unfinished", after those
    // that are there already.
    void ShowFoleyPads(string unfinished = null) {
        foleyPads.AddRange(editor.Sounds.Where(name => name != unfinished)
            .Select(name => SynthRecipe.ReadKey(name, SynthRecipe.Foley).Value).Except(foleyPads));
        pads.Shown = foleyPanel.IsVisible ? [..foleyPads] : null;
        FitPads();
    }

    // More than two rows of pads scroll.
    void FitPads() => pads.Height = pads.FitRows(padsScroller.Height);

    // Returns the button with the menu of a category, whose sounds work as their pads do.
    DropDownButton MakeMenu(FoleyCategory category) {
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        foreach(string name in category.Sounds) {
            var item = new MenuItem { Header = DrumPads.TitleOf(name) };
            bool isShiftDown = false;
            item.AddHandler(PointerReleasedEvent, (_, e) => {
                isShiftDown = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            }, RoutingStrategies.Tunnel);
            item.Click += (_, _) => {
                PressKey(SynthRecipe.ReadKey(name, SynthRecipe.Foley).Value, isShiftDown);
                isShiftDown = false;
            };
            menu.Items.Add(item);
        }
        var button = new DropDownButton { Content = category.Name, Flyout = menu };
        TextSizes.SetWidth(button, MenuWidth);
        return button;
    }

    // Has the boxes for the tempo and the durations offer ticks or note lengths. What is in them is
    // only replaced when that changes, as it would mean something else.
    void ShowTicks() {
        if(hasTicks == editor.HasTicks) return;
        hasTicks = editor.HasTicks;
        lengthBox.ItemsSource = durationBox.ItemsSource =
            hasTicks ? Choices.Ticks : Choices.NoteLengths;
        tempoBox.Text = hasTicks ? "60" : "120";
        durationBox.Text = hasTicks ? SynthTune.DefaultTicks : SynthTune.DefaultLength;
        ToolTip.SetTip(tempoBox, hasTicks
            ? "How many ticks there are in a minute. At 60, a tick is a second." : noteTips.Tempo);
        ToolTip.SetTip(durationBox, hasTicks
            ? "How many ticks each one takes that doesn't have a duration of its own, such as 4 or " +
              "0.5" : noteTips.Duration);
    }

    // Returns the keys that are down where the sound has got to or, if it isn't started, those of
    // the note at the cursor.
    IReadOnlyList<int> FindLitKeys() {
        if(isStarted && playingTune is not null) {
            return playingTune.FindKeys(PlayingTime, editor.Hits);
        }
        return editor.FindKeys(chordButton.IsChecked == true).Union(pressedKeys).ToList();
    }

    // How many seconds of the notes have gone by where the sound has got to.
    double PlayingTime => (player.Position ?? 0) % playingSeconds * playingTempo;

    // Brings the piano or the drums, and the notes that are lit in the recipe, up to date. The
    // piano only moves when other keys are lit, so that the user can look at the rest of it.
    void ShowKeys() {
        IReadOnlyList<int> keys = FindLitKeys();
        if(!(pads.IsVisible ? pads.Lit : piano.Lit).SequenceEqual(keys)) LightKeys(keys);
        marks.Light(isStarted && playingTune is not null ? playingTune.FindWords(PlayingTime) : []);
    }

    void LightKeys(IReadOnlyList<int> keys) {
        if(pads.IsVisible) {
            pads.Lit = keys;
            return;
        }
        piano.Lit = keys;
        piano.RevealLit();
    }

    static string DescribeLength(SynthRecipe recipe) {
        bool isRinging = recipe.Tune is { Notes.Count: > 0 } tune &&
                         tune.Volumes.Any(part => part[^1].To > 0);
        return recipe.Seconds == 0 ? "" : string.Create(CultureInfo.InvariantCulture,
            $"{recipe.Seconds:0.0#} seconds{(isRinging ? ", and then it fades" : "")}") +
            DescribeBars(recipe.Tune?.Bars);
    }

    // A bar that isn't full is often one with a wrong duration in it.
    static string DescribeBars(double? bars) {
        if(bars is not double count) return "";
        double whole = Math.Floor(count);
        string text = whole == 1 ? "1 bar" : $"{whole} bars";
        return ". " + (whole == count ? text : whole == 0 ? "Part of a bar"
                                                          : $"{text} and part of another") + ".";
    }

    void ShowOctaves() {
        downButton.IsEnabled = piano.CanGoDown;
        upButton.IsEnabled = piano.CanGoUp;
    }

    void ShareHeightSoon() {
        Dispatcher.UIThread.Post(() => {
            UpdateLayout();
            ShareHeight();
        }, DispatcherPriority.Loaded);
    }

    // Makes the piano as wide as the window, if there is room for how high that is, and has the
    // recipe take the height that is left. The arrows are only there if the window is too narrow
    // for all of the keys at their smallest. Drums that take turns with a piano, as the cursor goes
    // from one part to another, are as high as that, so that nothing else moves. Once the user has
    // given the recipe a height, it keeps that.
    void ShareHeight() {
        bool hasPiano = notesPanel.IsVisible && pianoPanel.IsVisible;
        bool hasPads = notesPanel.IsVisible && pads.IsVisible;
        Control keys = hasPads ? padsScroller : piano;
        double leastRecipe = LeastRecipeHeight *
                             TextSizes.Growth;
        double others = ((Control)scroller.Content).DesiredSize.Height - recipeBox.Height -
                        (hasPiano || hasPads ? keys.Height : 0);
        // Everything is laid out in whole pixels, so a fraction more would already have to scroll.
        double room = Math.Floor(scroller.Bounds.Height - others) - 1;
        double width = scroller.Bounds.Width;
        if(hasPiano || hasPads) {
            keys.Height = hasPads && !editor.IsMixed
                ? (foleyPanel.IsVisible ? FoleyPadsHeight : PadsHeight) * TextSizes.Growth
                : Math.Max(LeastPianoHeight, Math.Min(width / piano.Shape, room - leastRecipe));
            FitPads();
            downButton.IsVisible = upButton.IsVisible = width < LeastPianoHeight * piano.Shape;
            room -= keys.Height;
        }
        if(recipeHandle.IsChosen) return;
        recipeBox.Height = notesPanel.IsVisible ? Math.Max(leastRecipe, room)
                                                : PlainRecipeHeight * TextSizes.Growth;
    }

    void OnChooseKind(object sender, SelectionChangedEventArgs e) {
        if(!isShowing && kindBox.SelectedItem is ComboBoxItem { Tag: SynthKind kind }) {
            Change(() => editor.Choose(kind.IsSimple ? simple : kind));
        }
    }

    // Returns the button that chooses one of the simple effects.
    RadioButton MakeChoice(SynthKind kind) {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap };
        text.Inlines.Add(new Run(kind.Title) { FontWeight = FontWeight.Bold });
        text.Inlines.Add(new Run($"  {kind.About}"));
        var choice = new RadioButton { Content = text, Tag = kind, GroupName = "Simple" };
        AutomationProperties.SetName(choice, kind.Title);
        choice.IsCheckedChanged += (_, _) => {
            if(!isShowing && choice.IsChecked == true) Change(() => editor.Choose(kind));
        };
        return choice;
    }

    void OnInsertRest(object sender, RoutedEventArgs e) {
        Change(editor.InsertRest, returnsToText: true);
    }

    void OnDeleteNote(object sender, RoutedEventArgs e) {
        Change(editor.DeleteNote, returnsToText: true);
    }

    // Has the button put the setting in the recipe, with what is in the box, which does nothing
    // until then. Enter in the box does the same.
    // Brings the list of the sounds that a setting can be for up to date with the recipe.
    void ShowSounds() {
        List<string> choices = [Everything, ..editor.Sounds];
        if(forBox.ItemsSource is IEnumerable<string> old && old.SequenceEqual(choices)) return;
        object chosen = forBox.SelectedItem;
        forBox.ItemsSource = choices;
        forBox.SelectedItem = chosen is string sound && choices.Contains(sound) ? sound
                                                                                : Everything;
    }

    // Shows which settings and ramps can be inserted for what is chosen. A ramp is for everything.
    void ShowSettings() {
        bool isForAll = ChosenSound is null;
        volumeRampButton.IsEnabled = isForAll && editor.CanStartRamp(SynthEditor.Volume);
        panRampButton.IsEnabled = isForAll && editor.CanStartRamp(SynthEditor.Pan);
        forceRampButton.IsEnabled = isForAll && editor.CanStartRamp(SynthEditor.Force);
        voiceRampButton.IsEnabled = isForAll && editor.CanStartRamp(SynthEditor.Voice);
        foreach(Action show in settingButtons) show();
    }

    void OnChooseFor(object sender, SelectionChangedEventArgs e) {
        if(!isShowing) ShowSettings();
    }

    // The sound that the settings are for, or null if they are for everything.
    string ChosenSound => forPanel.IsVisible && forBox.SelectedItem is string sound &&
                          sound != Everything ? sound : null;

    void ConnectSetting(string setting, string boxName, string buttonName) {
        var box = this.FindControl<ComboBox>(boxName);
        var button = this.FindControl<Button>(buttonName);
        bool canBeOwn = setting is SynthEditor.Volume or SynthEditor.Pan or SynthEditor.Force or
                                   SynthEditor.Voice;
        string Value() => (box.Text ?? "").Trim();
        string Sound() => canBeOwn ? ChosenSound : null;
        void ShowButton() => button.IsEnabled = editor.CanInsert(setting, Value(), Sound());
        void Insert() {
            Change(() => editor.InsertSetting(setting, Value(), Sound()), returnsToText: true);
        }
        if(canBeOwn) settingButtons.Add(ShowButton);
        button.Click += (_, _) => Insert();
        box.PropertyChanged += (_, e) => {
            if(e.Property == ComboBox.TextProperty) ShowButton();
        };
        box.AddHandler(KeyDownEvent, (_, e) => {
            if(e.Key != Key.Enter || box.IsDropDownOpen) return;
            e.Handled = true;
            if(button.IsEnabled) Insert();
        }, RoutingStrategies.Tunnel);
    }

    void OnTie(object sender, RoutedEventArgs e) {
        Change(editor.SwitchTie, returnsToText: true);
    }

    void OnStartTempoRamp(object sender, RoutedEventArgs e) {
        Change(() => editor.StartRamp(SynthEditor.Tempo), returnsToText: true);
    }

    void OnStartVolumeRamp(object sender, RoutedEventArgs e) {
        Change(() => editor.StartRamp(SynthEditor.Volume), returnsToText: true);
    }

    void OnStartPanRamp(object sender, RoutedEventArgs e) {
        Change(() => editor.StartRamp(SynthEditor.Pan), returnsToText: true);
    }

    void OnStartForceRamp(object sender, RoutedEventArgs e) {
        Change(() => editor.StartRamp(SynthEditor.Force), returnsToText: true);
    }

    void OnStartVoiceRamp(object sender, RoutedEventArgs e) {
        Change(() => editor.StartRamp(SynthEditor.Voice), returnsToText: true);
    }

    void OnGlide(object sender, RoutedEventArgs e) {
        Change(editor.SwitchGlide, returnsToText: true);
    }

    void OnInsertRepeat(object sender, RoutedEventArgs e) {
        Change(editor.InsertRepeat, returnsToText: true);
    }

    void OnInsertParallel(object sender, RoutedEventArgs e) {
        Change(editor.InsertParallel, returnsToText: true);
    }

    // Typing a + adds to the note before the cursor, and a ( starts a new chord. Both turn Chord
    // on, and a ) or a space after the chord turns it off again, unless the button was used to turn
    // it on.
    void TypeInRecipe(object sender, TextInputEventArgs e) {
        if(editor.Kind is not { IsInstrument: true }) return;
        if(e.Text == ")") {
            Change(() => e.Handled = editor.CloseChord());
            if(isChordTyped) chordButton.IsChecked = false;
        } else if(e.Text == "+" || e.Text == "(" && !editor.IsInChord) {
            e.Handled = true;
            Change(e.Text == "+" ? editor.StartChord : editor.OpenChord);
            if(chordButton.IsChecked == true) return;
            chordButton.IsChecked = true;
            isChordTyped = true;
        } else if(e.Text == " " && isChordTyped && !editor.IsInChord) {
            chordButton.IsChecked = false;
        }
    }

    void OnChord(object sender, RoutedEventArgs e) {
        isChordTyped = false;
        ShowControls();
        recipeBox.Focus();
    }

    void OnGoDown(object sender, RoutedEventArgs e) {
        piano.GoDown();
    }

    void OnGoUp(object sender, RoutedEventArgs e) {
        piano.GoUp();
    }

    // Changes the recipe as the key does, and plays what its note is now, with the rest of its
    // chord.
    void PressKey(int key, bool isShiftDown) {
        bool isChord = isShiftDown || chordButton.IsChecked == true, isHeard = false;
        Change(() => isHeard = editor.Press(key, isChord), returnsToText: true);
        StopSound();
        if(!isHeard || PlayNote(true) is not double seconds) return;
        pressedKeys = editor.FindKeys(true);
        pressTimer.Interval = TimeSpan.FromSeconds(Math.Max(ShortestPress, seconds));
        pressTimer.Start();
        ShowControls();
    }

    void ReleaseKeys() {
        pressTimer.Stop();
        pressedKeys = [];
    }


    // Playing it

    // Plays the sound from its start, or pauses it, and then goes on with it. If it is still being
    // made, this stops waiting for that.
    async void OnPlay(object sender, RoutedEventArgs e) {
        if(isStarted) {
            ControlSound(playButtons.IsPlaying ? player.Pause : player.Resume);
            playButtons.IsPlaying = isStarted && !playButtons.IsPlaying;
            return;
        }
        bool isWaiting = playButtons.IsBusy;
        StopSound();
        if(isWaiting || editor.Mistake is not null) return;
        int number = playNumber;
        playButtons.IsBusy = true;
        bool isLooping = playButtons.IsLooping;
        string recipe = Recipe;
        Prepare();
        (byte[] audio, string problem) = await prepared;
        if(number != playNumber) return;
        playButtons.IsBusy = false;
        if(problem is not null) {
            ShowPlayProblem(problem);
            return;
        }
        ControlSound(() => {
            Play(audio, isLooping);
            isStarted = playButtons.CanSkip = playButtons.IsPlaying = true;
            playingTune = editor.ReadTune();
            playingTempo = FindTempo(recipe);
            // Without a repeat, the player goes on for a moment after the end, with silence, which
            // mustn't light up the first notes again.
            playingSeconds = isLooping ? SoundSampler.FindSeconds(audio)
                                       : double.PositiveInfinity;
            if(playingTune is not null) keysTimer.Start();
        });
    }

    // Has the audio of the recipe made in a moment, unless it changes again before that. What was
    // made of an older one is dropped. This does nothing if only the cursor has moved.
    void PrepareSoon() {
        (string, bool) wanted = (Recipe, playButtons.IsLooping);
        if(player is null || toPrepare == wanted) return;
        DropPrepared();
        toPrepare = wanted;
        if(playButtons.IsEnabled) prepareTimer.Start();
    }

    // Starts on it now, if that hasn't been done.
    void Prepare() {
        prepareTimer.Stop();
        if(prepared is not null) return;
        cancelPrepared = new CancellationTokenSource();
        prepared = LoadAsync(toPrepare.Recipe, toPrepare.IsLooping, cancelPrepared.Token);
    }

    void DropPrepared() {
        prepareTimer.Stop();
        cancelPrepared?.Cancel();
        (prepared, cancelPrepared) = (null, null);
    }

    // Plays the note that the cursor touches or, if "isBefore" is true, that or the last one before
    // it, for as long as it is held. Returns how many seconds that is, or null if there is nothing
    // to play.
    double? PlayNote(bool isBefore) {
        if(editor.Preview(isBefore, out string recipe) is not SynthRecipe note) return null;
        StopSound();
        double seconds = note.Seconds / FindTempo(recipe);
        // A hit isn't held, so it is heard until it has died away.
        PlayFor(recipe, note.Hits is not null ? double.PositiveInfinity : seconds);
        return seconds;
    }

    async void PlayFor(string recipe, double seconds) {
        int number = playNumber;
        (byte[] audio, string problem) = await LoadAsync(recipe, isLooping: false);
        if(number != playNumber) return;
        if(problem is not null) {
            ShowPlayProblem(problem);
            return;
        }
        // A long note can fade away before its time is up, and mustn't start again then.
        seconds = Math.Min(seconds, SoundSampler.FindSeconds(audio));
        ControlSound(() => {
            player.IsLooping = false;
            player.Play(audio, loop: true, seconds, rampEnd: Math.Min(NoteFade, seconds / 2));
        });
    }

    void Play(byte[] audio, bool isLooping) {
        player.IsLooping = false; // the main window has its own
        player.Play(audio, isLooping);
    }

    void OnRewind(object sender, RoutedEventArgs e) {
        if(isStarted) ControlSound(player.Rewind);
    }

    void OnSkip(object sender, double seconds) {
        if(isStarted) ControlSound(() => player.Skip(seconds));
    }

    // Returns a sound like the one in the script, but with this recipe and no trims.
    SoundEntry MakeSound(string recipe) => new() {
        Name   = sound.Name,
        Path   = recipe,
        Volume = sound.Volume,
        Tempo  = sound.Tempo,
        Pitch  = sound.Pitch,
        Pan    = sound.Pan,
        Effect = sound.Effect,
    };

    // Returns how many times faster the recipe is played, because of the sound and the script.
    double FindTempo(string recipe) {
        return SoundSampler.TryRead(MakeSound(recipe), null, out _, document)?.Tempo ?? 1;
    }

    // Returns the audio of "recipe" with the volume, tempo, pitch, pan and effect of the sound, to
    // be repeated if "isLooping" is true, or what is wrong with it. It is made in the background,
    // and both are null if "cancel" is cancelled.
    async Task<(byte[] Audio, string Problem)> LoadAsync(string recipe, bool isLooping,
                                                         CancellationToken cancel = default) {
        SoundSample sample = SoundSampler.TryRead(MakeSound(recipe), null, out string mistake,
                                                  document);
        if(sample is null) return (null, mistake);
        sample = sample with { Loop = isLooping };
        return await Task.Run<(byte[], string)>(() => {
            try {
                DecodedSound decoded = sounds.Get(sample.Path, isLooping, cancel);
                return (SoundSampler.LoadToPlay(decoded, sample), null);
            } catch(OperationCanceledException) {
                return (null, null);
            } catch(Exception ex) when(IsSoundError(ex)) {
                return (null, ex.Message);
            }
        });
    }

    static bool IsSoundError(Exception ex) {
        return ex is IOException or InvalidDataException or UnauthorizedAccessException;
    }

    // Does something that uses the player.
    void ControlSound(Action action) {
        try {
            action();
        } catch(Exception ex) when(IsSoundError(ex)) {
            StopSound();
            ShowPlayProblem(ex.Message);
        }
    }

    void ShowPlayProblem(string problem) {
        playProblem = $"Couldn't play the sound. {problem}";
        ShowControls();
    }

    // Stops the sound, whether it is playing, paused or still being made.
    void StopSound() {
        bool wasStarted = isStarted;
        playNumber++;
        player?.Stop();
        isStarted = playButtons.CanSkip = playButtons.IsPlaying = playButtons.IsBusy = false;
        playingTune = null;
        keysTimer.Stop();
        playProblem = null;
        ReleaseKeys();
        if(wasStarted) ShowKeys();
    }


    // The other buttons

    void OnUse(object sender, RoutedEventArgs e) => Close(true);

    void OnCancel(object sender, RoutedEventArgs e) => Close(false);
}
