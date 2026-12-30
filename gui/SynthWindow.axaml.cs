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
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

public class SynthWindow: Window {
    // How many seconds a key that is clicked stays lit at least, and how long a note that is played
    // by itself takes to fade when its time is up.
    const double ShortestPress = 0.25, NoteFade = 0.08;

    // The least heights of the piano and of the recipe, which a sound without notes always has, and
    // how high the pads of the weather are, all but the first for text of the normal size. Two rows
    // of foley are a little lower, as it has menus too, which are this wide for text of the normal
    // size.
    const double LeastPianoHeight = 150, LeastRecipeHeight = 128, PadsHeight = 116,
                 FoleyPadsHeight = 76, MenuWidth = 136;

    // How far a step of the wheel goes along the instruments, in pixels.
    const double WheelStep = 60;

    // In the list of what a setting is for.
    const string Everything = "Everything";

    // One of the settings that are inserted at the cursor. "Name" is what it is remembered as,
    // "Word" is one of those of SynthEditor, and "RampTip" is null if it can't have a ramp.
    sealed record Setting(string Name, string Word, RadioButton Choice, ComboBox Box,
                          string InsertTip, string RampTip) {
        public string Title => (string)Choice.Content;

        // Whether it can be for a single sound of foley.
        public bool CanBeOwn => Word is SynthEditor.Volume or SynthEditor.Pan or
                                        SynthEditor.Force or SynthEditor.Voice;
    }

    readonly SynthEditor editor = new();
    readonly SoundEntry sound;
    readonly ScriptDocument document;
    readonly SoundCache sounds;
    readonly SamplePlayer player;

    readonly ComboBox kindBox, defaultBox, lengthBox, tempoBox, durationBox, forBox;
    readonly TextBox recipeBox, wordsBox;
    readonly TextBlock aboutText, status, morseText;
    readonly Control wordsPanel, notesPanel, pianoPanel, keysPanel, keysHelp, forPanel,
                     foleyPanel, settingLine, defaultPanel, instrumentRows, nextPanel;
    readonly TextBlock nextText;
    readonly Button useButton, deleteButton, tieButton, insertButton, rampButton, glideButton,
                    downButton, upButton, dropNextButton;
    readonly ToggleButton chordButton;

    // All of them, in the order that they are shown, the one that the line is for, and the names of
    // those that were used last, by SettingsGroup. "windowSettings" remembers these, and can be
    // null.
    readonly List<Setting> settings = [];
    Setting chosen;
    readonly Dictionary<string, string> lastSettings;
    readonly WindowSettings windowSettings;

    // What the user has chosen for the settings that can be for a single sound.
    string chosenFor = Everything;

    readonly PianoKeys piano;
    readonly ScrollViewer scroller, padsScroller;
    readonly SizeHandle recipeHandle;
    readonly DrumPads pads;
    readonly RecipeMarks marks;
    readonly PlayButtons playButtons;

    // The sounds of foley that have a pad, as places in SynthRecipe.Foley. None goes away while the
    // dialog is open, or the others would move.
    readonly List<int> foleyPads = [];

    // Has a button for each instrument that the recipe has or had, with its name as the Tag, which
    // don't go away either.
    readonly Panel playersPanel;

    // The instrument of the note that is played by itself, or null.
    string notePlayer;

    // The simple effect that is chosen, or was last. Only one of them can be in a recipe.
    readonly Panel simplePanel;
    SynthKind simple = SynthKind.Simple[0].Kinds[0];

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
    // "sounds" makes the audio, and "player" plays it. "windowSettings" remembers which setting was
    // used last, and can be null.
    public SynthWindow(SoundEntry sound, ScriptDocument document, SoundCache sounds,
                       SamplePlayer player, WindowSettings windowSettings = null) {
        this.sound = sound;
        this.document = document;
        this.sounds = sounds;
        this.player = player;
        this.windowSettings = windowSettings;
        lastSettings = windowSettings?.ReadLastSettings() ?? [];
        AvaloniaXamlLoader.Load(this);
        kindBox = this.FindControl<ComboBox>("KindBox");
        defaultBox = this.FindControl<ComboBox>("DefaultBox");
        defaultPanel = this.FindControl<Control>("DefaultPanel");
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
        keysPanel = this.FindControl<Control>("KeysPanel");
        instrumentRows = this.FindControl<Control>("InstrumentRows");
        nextPanel = this.FindControl<Control>("NextPanel");
        nextText = this.FindControl<TextBlock>("NextText");
        dropNextButton = this.FindControl<Button>("DropNextButton");
        playersPanel = this.FindControl<Panel>("PlayersPanel");
        foleyPanel = this.FindControl<Control>("FoleyPanel");
        simplePanel = this.FindControl<Panel>("SimplePanel");
        forPanel = this.FindControl<Control>("ForPanel");
        forBox = this.FindControl<ComboBox>("ForBox");
        settingLine = this.FindControl<Control>("SettingLine");
        insertButton = this.FindControl<Button>("InsertButton");
        rampButton = this.FindControl<Button>("RampButton");
        playButtons = this.FindControl<PlayButtons>("PlayButtons");
        marks = this.FindControl<RecipeMarks>("Marks");

        Title = sound.Name.Trim() == "" ? "Synthesize" : $"Synthesize: {sound.Name.Trim()}";
        foreach(SynthKind kind in SynthKind.Single) AddItem(kindBox, kind, kind.Title);
        // One of them stands for all.
        AddItem(kindBox, simple, SynthKind.SimpleTitle);
        AddItem(kindBox, SynthKind.Music, SynthKind.Music.Title);
        AddItem(defaultBox, SynthKind.Music, SynthKind.NoDefaultTitle).FontStyle =
            FontStyle.Italic;
        foreach((string heading, IReadOnlyList<SynthKind> kinds) in SynthKind.Families) {
            var item = new ComboBoxItem { Content = heading, IsEnabled = false };
            // Otherwise, typing its first letter would choose it.
            TextSearch.SetText(item, " ");
            defaultBox.Items.Add(item);
            foreach(SynthKind kind in kinds) AddItem(defaultBox, kind, kind.Title);
        }
        foreach((string heading, IReadOnlyList<SynthKind> kinds) in SynthKind.Simple) {
            simplePanel.Children.Add(new TextBlock {
                Text   = heading,
                Margin = new Thickness(0, simplePanel.Children.Count == 0 ? 0 : 10, 0, 0),
            });
            foreach(SynthKind kind in kinds) simplePanel.Children.Add(MakeChoice(kind));
        }
        var menus = this.FindControl<Panel>("FoleyMenus");
        foreach(FoleyCategory category in FoleyCategory.All) menus.Children.Add(MakeMenu(category));
        var families = this.FindControl<Panel>("InstrumentMenus");
        foreach((string heading, IReadOnlyList<SynthKind> kinds) in SynthKind.Families) {
            families.Children.Add(MakeMenu(heading, kinds));
        }
        // There is only one row, so the wheel goes along it.
        var playersScroller = this.FindControl<ScrollViewer>("PlayersScroller");
        playersScroller.AddHandler(PointerWheelChangedEvent, (_, e) => {
            if(playersScroller.Extent.Width <= playersScroller.Viewport.Width) return;
            e.Handled = true;
            double step = (e.Delta.Y != 0 ? e.Delta.Y : e.Delta.X) * WheelStep;
            playersScroller.Offset = new Vector(playersScroller.Offset.X - step, 0);
        }, RoutingStrategies.Tunnel);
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
        recipeBox.LostFocus += (_, _) => {
            ShowFoleyPads();
            ShowPlayers();
        };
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
        const string FromHere = "Puts this where the cursor is, for everything after it";
        AddSetting("Volume", SynthEditor.Volume, FromHere,
                   "Has the volume change little by little from the cursor on. Add some notes, " +
                   "and then insert the volume to end at.");
        AddSetting("Tempo", SynthEditor.Tempo, FromHere,
                   "Has the tempo change little by little from the cursor on. Add some notes, " +
                   "and then insert the tempo to end at.");
        AddSetting("Pan", SynthEditor.Pan, FromHere,
                   "Has the sound move little by little from the cursor on. Add some notes, and " +
                   "then insert the pan to end at.");
        AddSetting("Duration", SynthEditor.Duration, FromHere);
        AddSetting("Meter", SynthEditor.Meter, "Puts this where the cursor is. The first bar " +
                   "starts there, so notes that lead into it go in front.");
        AddSetting("Rubato", SynthEditor.Rubato,
                   "Puts this where the cursor is. The first phrase starts there.");
        AddSetting("Accent", SynthEditor.Accent, FromHere);
        AddSetting("Force", SynthEditor.Force, FromHere,
                   "Has the force change little by little from the cursor on. Add some, and then " +
                   "insert the force to end at.");
        AddSetting("Uneven", SynthEditor.Uneven, FromHere);
        AddSetting("Voice", SynthEditor.Voice, FromHere,
                   "Has the voices go up or down little by little from the cursor on. Add some, " +
                   "and then insert the value to end at.");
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


    // Chooses the sound with this name, one of SynthRecipe.Names that isn't an instrument.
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
        SetTopic(kindBox, kind is { IsMusic: true } ? SynthKind.Music : kind);
        SetTopic(defaultBox, kind);
        HelpLink.SetTopic(FindSetting(SynthEditor.Force).Choice, "MUSIC_NOTATION.md#" +
            (kind?.Name == SynthRecipe.WeatherName ? "weather" : "foley"));
        bool hasTicks = kind is not null && SynthRecipe.HasTicks(kind.Name);
        foreach(Control box in new Control[] {
            FindSetting(SynthEditor.Duration).Choice, lengthBox,
        }) {
            HelpLink.SetTopic(box, "MUSIC_NOTATION.md#" + (hasTicks ? "ticks" : "durations"));
        }

        static void SetTopic(Control box, SynthKind kind) {
            HelpTopic about = HelpTopic.ForInstrument(kind?.Name);
            HelpLink.SetTopic(box, $"{about.Document}#{about.Heading}");
        }
    }

    // Shows the default instrument, which only music has.
    void ShowDefault(SynthKind kind) {
        defaultPanel.IsVisible = kind is { IsMusic: true };
        if(!defaultPanel.IsVisible) return;
        SelectItem(defaultBox, own => own == kind);
        bool hasNone = kind == SynthKind.Music;
        defaultBox.FontStyle = hasNone ? FontStyle.Italic : FontStyle.Normal;
        ToolTip.SetTip(defaultBox, hasNone ? SynthKind.NoDefaultAbout : kind.About);
    }

    static ComboBoxItem AddItem(ComboBox box, SynthKind kind, string title) {
        var item = new ComboBoxItem { Content = title, Tag = kind };
        box.Items.Add(item);
        return item;
    }

    static void SelectItem(ComboBox box, Predicate<SynthKind> matches) {
        box.SelectedItem = box.Items.OfType<ComboBoxItem>().FirstOrDefault(
            item => item.Tag is SynthKind own && matches(own));
    }

    // Brings everything but the text up to date with it. "unfinished" is a sound that gets no pad
    // yet, or null.
    void ShowControls(string unfinished = null) {
        isShowing = true;
        SynthKind kind = editor.Kind;
        SelectItem(kindBox, own => own == kind || own.IsSimple && kind is { IsSimple: true } ||
                                   own.IsMusic && kind is { IsMusic: true });
        ShowDefault(kind);
        simplePanel.IsVisible = kind is { IsSimple: true };
        if(simplePanel.IsVisible) simple = kind;
        foreach(RadioButton choice in simplePanel.Children.OfType<RadioButton>()) {
            choice.IsChecked = choice.Tag as SynthKind == simple;
        }
        aboutText.Text = simplePanel.IsVisible ? SynthKind.SimpleAbout :
                         defaultPanel.IsVisible ? SynthKind.Music.About : kind?.About ??
                         "These sounds need no file. The app makes them itself, for free.";
        notesPanel.IsVisible = kind is { HasTune: true };
        // With notes, there is too much under it for that to have a line of its own.
        aboutText.IsVisible = !notesPanel.IsVisible;
        ToolTip.SetTip(kindBox, notesPanel.IsVisible ? aboutText.Text : null);
        wordsPanel.IsVisible = kind is { HasTune: false, HasNotes: true };
        // They are for the instrument that is chosen, which can be another one.
        pads.IsVisible = padsScroller.IsVisible = editor.Hits is not null;
        foleyPanel.IsVisible = kind?.Name == SynthRecipe.FoleyName;
        keysHelp.IsVisible = !foleyPanel.IsVisible;
        if(pads.IsVisible) pads.Names = editor.Hits;
        ShowFoleyPads(unfinished);
        forPanel.IsVisible = foleyPanel.IsVisible;
        ShowTopics(kind);
        pianoPanel.IsVisible = !pads.IsVisible;
        // They stay where they are for the drums, which can't have them.
        tieButton.IsVisible = glideButton.IsVisible = instrumentRows.IsVisible =
            defaultPanel.IsVisible;
        ShowInstrument();
        ShowPlayers(unfinished);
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

    // Shows which instrument the next key is for, and whether the recipe has that there.
    void ShowInstrument() {
        SynthKind next = SynthKind.Find(editor.NextInstrument);
        bool isChanged = editor.IsChanged(SynthEditor.Instrument);
        nextText.Text = next?.ShortTitle ?? "No instrument";
        nextPanel.Classes.Set("changed", isChanged);
        dropNextButton.IsVisible = isChanged;
        string here = SynthKind.Find(editor.CursorInstrument)?.ShortTitle ?? "no instrument";
        ToolTip.SetTip(nextPanel, next is null
            ? "No instrument plays where the cursor is. Choose the one for the next note." :
            !isChanged ? next.About :
            $"{next.About}\n\nThe next note that you add will have this instrument, and so will " +
            $"those after it. Until then, the recipe stays as it is, with {here} at the cursor.");
        ToolTip.SetTip(dropNextButton, $"Go back to what the recipe has at the cursor: {here}");
        // The next key is for the note that glides, and not for another instrument.
        instrumentRows.IsEnabled = !editor.IsGliding;
    }

    // Adds a button for each instrument that the recipe has, but for "unfinished", after those that
    // are there already.
    void ShowPlayers(string unfinished = null) {
        IEnumerable<string> old = playersPanel.Children.Select(button => (string)button.Tag);
        foreach(string name in editor.Instruments.Where(name => name != unfinished).Except(old)
                                     .ToList()) {
            SynthKind kind = SynthKind.Find(name);
            var button = new Button {
                Classes = { "player" }, Content = kind.ShortTitle, Tag = name,
            };
            ToolTip.SetTip(button, kind.About);
            button.Click += (_, _) => ChooseInstrument(name);
            playersPanel.Children.Add(button);
        }
        LightPlayers();
    }

    // Lights up the instruments that are playing now.
    void LightPlayers() {
        IReadOnlyList<string> lit = isStarted
            ? playingTune?.FindInstruments(PlayingTime) ?? [] : [notePlayer];
        foreach(Control button in playersPanel.Children) {
            button.Classes.Set("lit", lit.Contains((string)button.Tag));
        }
    }

    // Has the next key be for this instrument. The recipe stays as it is until then.
    void ChooseInstrument(string name) {
        Change(() => editor.ChooseNextInstrument(name), returnsToText: true);
    }

    void OnDropNext(object sender, RoutedEventArgs e) {
        Change(() => editor.DropNext(SynthEditor.Instrument), returnsToText: true);
    }

    // Returns the button with the menu of a family of instruments.
    DropDownButton MakeMenu(string family, IReadOnlyList<SynthKind> kinds) {
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        foreach(SynthKind kind in kinds) {
            var item = new MenuItem { Header = kind.Title };
            ToolTip.SetTip(item, kind.About);
            item.Click += (_, _) => ChooseInstrument(kind.Name);
            menu.Items.Add(item);
        }
        return new DropDownButton {
            Content = family, Flyout = menu, VerticalAlignment = VerticalAlignment.Center,
        };
    }

    // More than two rows of pads scroll.
    void FitPads() => pads.Height = pads.FitRows(keysPanel.Height);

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
        LightPlayers();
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
    // for all of the keys at their smallest. All instruments have as much height, whether they have
    // pads, the usual keys or more of them, so that nothing else moves when another one is chosen.
    // Once the user has given the recipe a height, it keeps that.
    void ShareHeight() {
        bool isMusic = instrumentRows.IsVisible;
        double leastRecipe = LeastRecipeHeight * TextSizes.Growth;
        double others = ((Control)scroller.Content).DesiredSize.Height - recipeBox.Height -
                        (notesPanel.IsVisible ? keysPanel.Height : 0);
        // Everything is laid out in whole pixels, so a fraction more would already have to scroll.
        double room = Math.Floor(scroller.Bounds.Height - others) - 1;
        double width = scroller.Bounds.Width;
        if(notesPanel.IsVisible) {
            keysPanel.Height = isMusic
                ? Math.Max(LeastPianoHeight,
                           Math.Min(width / PianoKeys.UsualShape, room - leastRecipe))
                : (foleyPanel.IsVisible ? FoleyPadsHeight : PadsHeight) * TextSizes.Growth;
            piano.Height = Math.Clamp(width / piano.Shape, LeastPianoHeight,
                                      Math.Max(LeastPianoHeight, keysPanel.Height));
            FitPads();
            downButton.IsVisible = upButton.IsVisible = width < LeastPianoHeight * piano.Shape;
            room -= keysPanel.Height;
        }
        if(recipeHandle.IsChosen) return;
        recipeBox.Height = notesPanel.IsVisible ? Math.Max(leastRecipe, room) : leastRecipe;
    }

    void OnChooseKind(object sender, SelectionChangedEventArgs e) {
        if(!isShowing && kindBox.SelectedItem is ComboBoxItem { Tag: SynthKind kind }) {
            Change(() => editor.Choose(kind.IsSimple ? simple : kind));
        }
    }

    void OnChooseDefault(object sender, SelectionChangedEventArgs e) {
        if(!isShowing && defaultBox.SelectedItem is ComboBoxItem { Tag: SynthKind kind }) {
            Change(() => editor.ChooseInstrument(kind));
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

    // Adds a setting whose name and box are called "name" in the XAML.
    void AddSetting(string name, string word, string insertTip, string rampTip = null) {
        var setting = new Setting(name, word, this.FindControl<RadioButton>($"{name}Choice"),
                                  this.FindControl<ComboBox>($"{name}Box"), insertTip, rampTip);
        settings.Add(setting);
        (RadioButton choice, ComboBox box) = (setting.Choice, setting.Box);
        choice.IsCheckedChanged += (_, _) => {
            if(!isShowing && choice.IsChecked == true) ChooseSetting(setting);
        };
        // After a click, the value can be typed at once.
        choice.AddHandler(PointerReleasedEvent, (_, _) => {
            if(chosen == setting && choice.IsPointerOver) FocusValue(box);
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        // Tab stops only at the chosen one, and the arrows go to the others.
        choice.AddHandler(KeyDownEvent, (_, e) => {
            int step = e.Key switch {
                Key.Left or Key.Up    => -1,
                Key.Right or Key.Down => 1,
                _                     => 0,
            };
            if(step == 0 || e.KeyModifiers != KeyModifiers.None) return;
            e.Handled = true;
            List<Setting> shown = settings.Where(other => other.Choice.IsVisible).ToList();
            int next = (shown.IndexOf(setting) + step + shown.Count) % shown.Count;
            shown[next].Choice.IsChecked = true;
            shown[next].Choice.Focus(NavigationMethod.Directional);
        }, RoutingStrategies.Tunnel);
        box.PropertyChanged += (_, e) => {
            if(!isShowing && e.Property == ComboBox.TextProperty) ShowSettings();
        };
        box.AddHandler(KeyDownEvent, (_, e) => {
            if(e.Key != Key.Enter || box.IsDropDownOpen) return;
            e.Handled = true;
            if(insertButton.IsEnabled) OnInsertSetting(this, null);
        }, RoutingStrategies.Tunnel);
    }

    Setting FindSetting(string word) => settings.First(setting => setting.Word == word);

    void FocusValue(ComboBox box) {
        // The first time, the box in it has yet to be made.
        UpdateLayout();
        TextBox text = box.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();
        text?.Focus();
        text?.SelectAll();
    }

    // The kinds of sounds that each have a setting of their own that was used last.
    string SettingsGroup => editor.Kind?.Name switch {
        SynthRecipe.FoleyName   => "Foley",
        SynthRecipe.WeatherName => "Weather",
        _                       => "Notes",
    };

    // Whether the sound that is chosen has that setting. Foley and weather can't be mixed with
    // instruments, and don't sound like a machine anyway.
    bool HasSetting(Setting setting) {
        bool hasForce = editor.Kind is SynthKind kind && SynthRecipe.HasForce(kind.Name);
        return setting.Word switch {
            SynthEditor.Force                                             => hasForce,
            SynthEditor.Uneven or SynthEditor.Voice                       => foleyPanel.IsVisible,
            SynthEditor.Meter or SynthEditor.Rubato or SynthEditor.Accent => !hasForce,
            _                                                             => true,
        };
    }

    void ChooseSetting(Setting setting) {
        lastSettings[SettingsGroup] = setting.Name;
        windowSettings?.WriteLastSetting(SettingsGroup, setting.Name);
        ShowSettings();
    }

    // Shows the settings that the sound has, and the line for the one that is chosen, with what can
    // be done with it. A ramp is for everything.
    void ShowSettings() {
        bool wasShowing = isShowing;
        isShowing = true;
        foreach(Setting setting in settings) setting.Choice.IsVisible = HasSetting(setting);
        Setting force = FindSetting(SynthEditor.Force);
        // Weather has nothing after it.
        force.Choice.Classes.Set("last", !foleyPanel.IsVisible);
        chosen = settings.Find(setting => setting.Choice.IsVisible &&
                     setting.Name == lastSettings.GetValueOrDefault(SettingsGroup)) ??
                 (force.Choice.IsVisible ? force : FindSetting(SynthEditor.Tempo));
        foreach(Setting setting in settings) {
            setting.Choice.IsChecked = setting.Choice.IsTabStop = setting.Box.IsVisible =
                setting == chosen;
        }
        ShowSounds();
        HelpLink.SetTopic(settingLine, HelpLink.GetTopic(chosen.Choice));
        insertButton.IsEnabled = editor.CanInsert(chosen.Word, ChosenValue, ChosenSound);
        ToolTip.SetTip(insertButton, chosen.InsertTip);
        AutomationProperties.SetName(insertButton, $"Insert {chosen.Title}");
        rampButton.IsEnabled = chosen.RampTip is not null && ChosenSound is null &&
                               editor.CanStartRamp(chosen.Word);
        ToolTip.SetTip(rampButton, chosen.RampTip);
        AutomationProperties.SetName(rampButton, $"Start {chosen.Title.TrimEnd('%', ' ')} Ramp");
        isShowing = wasShowing;
    }

    // Brings the list of the sounds that a setting can be for up to date with the recipe. One that
    // is always for everything says so, and what the user has chosen comes back with the others.
    void ShowSounds() {
        List<string> choices = [Everything, ..editor.Sounds];
        if(!choices.Contains(chosenFor)) chosenFor = Everything;
        if(forBox.ItemsSource is not IEnumerable<string> old || !old.SequenceEqual(choices)) {
            forBox.ItemsSource = choices;
        }
        forBox.SelectedItem = chosen.CanBeOwn ? chosenFor : Everything;
        forBox.IsEnabled = chosen.CanBeOwn;
    }

    void OnChooseFor(object sender, SelectionChangedEventArgs e) {
        if(isShowing) return;
        chosenFor = forBox.SelectedItem as string ?? Everything;
        ShowSettings();
    }

    string ChosenValue => (chosen.Box.Text ?? "").Trim();

    // The sound that the setting is for, or null if it is for everything.
    string ChosenSound => forPanel.IsVisible && chosen.CanBeOwn && chosenFor != Everything
        ? chosenFor : null;

    void OnInsertSetting(object sender, RoutedEventArgs e) {
        Change(() => editor.InsertSetting(chosen.Word, ChosenValue, ChosenSound),
               returnsToText: true);
    }

    void OnStartRamp(object sender, RoutedEventArgs e) {
        Change(() => editor.StartRamp(chosen.Word), returnsToText: true);
    }

    void OnTie(object sender, RoutedEventArgs e) {
        Change(editor.SwitchTie, returnsToText: true);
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
        if(editor.Kind is not { HasTune: true }) return;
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
        if(!isHeard || !PlayNote(true)) return;
        pressedKeys = editor.FindKeys(true);
        ShowControls();
    }

    void ReleaseKeys() {
        pressTimer.Stop();
        pressedKeys = [];
        notePlayer = null;
        LightPlayers();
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
    // it, for as long as it is held, and lights up its instrument. Returns whether there is one.
    bool PlayNote(bool isBefore) {
        if(editor.Preview(isBefore, out string recipe) is not SynthRecipe note) return false;
        StopSound();
        double seconds = note.Seconds / FindTempo(recipe);
        // A hit isn't held, so it is heard until it has died away.
        PlayFor(recipe, note.Hits is not null ? double.PositiveInfinity : seconds);
        notePlayer = note.Name;
        pressTimer.Interval = TimeSpan.FromSeconds(Math.Max(ShortestPress, seconds));
        pressTimer.Start();
        LightPlayers();
        return true;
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
