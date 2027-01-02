// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog that makes a recipe for a sound without a file, with a piano or drums for the notes.
// The recipe is text, and SynthEditor does everything to it, so this only shows what that says. It
// closes with true if the user wants the recipe, and false if they cancel. It doesn't change the
// sound.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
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

    // The first and the longest of the notes that are made for a key that is held.
    const double ShortestHeld = 4, LongestHeld = 60;

    // Under the pedal, a note is made at least this long from the start. A shorter one could die
    // away before the next is ready, and then come back.
    const double ShortestSustained = 1;

    // The least heights of the piano and of the recipe, which a sound without notes always has, and
    // how wide the menus of foley are, all but the first for text of the normal size.
    const double LeastPianoHeight = 150, LeastRecipeHeight = 128, MenuWidth = 136;

    // How far everything is from the left and the right of the window.
    const double Side = 16;

    // How far a step of the wheel goes along the instruments, in pixels.
    const double WheelStep = 60;

    // In the list of what a setting is for.
    const string Everything = "Everything";

    // The narrowest that the explanation of a setting is beside its line, for text of the normal
    // size, before it goes under that.
    const double LeastHelpWidth = 230;

    // One of the settings that are inserted at the cursor. "Name" is what it is remembered as,
    // "Word" is one of those of SynthEditor, and "RampTip" is null if it can't have a ramp. "Value"
    // shows its value beside its name, in "Frame". "Help" is the short explanation, and "OwnHelp"
    // the one for a single sound, or null if that is the same.
    sealed record Setting(string Name, string Word, string Title, RadioButton Choice, ComboBox Box,
                          Border Frame, TextBlock Value, string Help, string OwnHelp,
                          string InsertTip, string RampTip) {

        // Whether it can be for a single sound of foley.
        public bool CanBeOwn => Word is SynthEditor.Volume or SynthEditor.Pan or
                                        SynthEditor.Force or SynthEditor.Voice;
    }

    readonly SynthEditor editor = new();
    readonly SoundEntry sound;
    readonly ScriptDocument document;
    readonly SoundCache sounds;
    readonly RecipeAudio audioSource;
    readonly SamplePlayer player;
    ScoreWindow score;
    internal event Action ScoreRequested;

    readonly ComboBox kindBox, defaultBox, lengthBox, tempoBox, forBox;
    readonly TextBox recipeBox, wordsBox;
    readonly TextBlock aboutText, status, morseText, valueHelp;
    readonly Control wordsPanel, notesPanel, pianoPanel, noInstrument, keysPanel,
                     keysHelp, auditionHelp,
                     foleyHelp, foleyAuditionHelp, padsLabel, forPanel, foleyPanel, settingsPanel,
                     settingLine, defaultPanel, rhythmTools, toolsLine,
                     instrumentRows, nextPanel, nextValuePanel,
                     valueHelpPanel;
    readonly TextBlock nextText;
    readonly Button useButton, deleteButton, tieButton, insertButton, rampButton, glideButton,
                    downButton, upButton, insertInstrumentButton, dropNextButton,
                    dropValueButton, setDefaultButton;
    readonly Button staccato, staccatissimo;
    readonly ToggleButton chordButton;
    readonly Button tapButton, fillButton, backButton, skipButton;
    readonly Control fillPanel;
    readonly TextBlock fillText;
    readonly CheckBox auditionBox;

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
    readonly Button scoreButton;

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

    // The tip of the tempo if it isn't in ticks.
    readonly object tempoTip;

    // What is wrong with playing it, or why a key can't be heard, until something changes.
    string playProblem;

    // Under the pedal, the oldest note ends when there would be more than this.
    const int MostStrikes = 24;

    // Keys or pads that were pressed, and sound until they are let go or, under the pedal, until
    // that is. "Seconds" is how long they last if that was only a click, and "Made" how long the
    // longest note is that was made for them so far. "Ready" is for when they can be heard.
    // "Ending" is null while they are held, by the user or the pedal. What can't be held, such as
    // drums, never is, and dies away by itself.
    sealed class Strike {
        public HeldNote Note;
        public IReadOnlyList<int> Keys;
        public string Recipe, Player;
        public double Tempo, Seconds, Made;
        public bool CanHold;
        public readonly TaskCompletionSource Ready = new();
        public readonly Stopwatch Time = Stopwatch.StartNew();
        public CancellationTokenSource Cancel = new();
        public object Ending;
    }

    // Those that are still lit, in the order that they were pressed, the one that the user holds
    // or null, and what plays them, which is null until there is something to play. "isStriking"
    // is whether they are what was played last, and not the recipe or a note in it.
    readonly List<Strike> strikes = [];
    Strike heldStrike;
    HeldNotes heldNotes;
    bool isStriking;

    // Whether Shift is held during an audition, which is like the sustain pedal of a piano.
    bool isPedalDown;

    // The keys that were just clicked, but can't be heard. They stay lit for a moment.
    IReadOnlyList<int> pressedKeys = [];
    readonly DispatcherTimer pressTimer = new();

    // While this is true, a key is being pressed that the user goes on holding.
    bool isKeyDown;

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

    // The rhythm that was made in the dialog for that and not used yet, or null.
    RhythmDraft tapped;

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
        audioSource = new RecipeAudio(sound, document, sounds);
        this.player = player;
        this.windowSettings = windowSettings;
        lastSettings = windowSettings?.ReadLastSettings() ?? [];
        AvaloniaXamlLoader.Load(this);
        kindBox = this.FindControl<ComboBox>("KindBox");
        defaultBox = this.FindControl<ComboBox>("DefaultBox");
        defaultPanel = this.FindControl<Control>("DefaultPanel");
        lengthBox = this.FindControl<ComboBox>("LengthBox");
        tempoBox = this.FindControl<ComboBox>("TempoBox");
        tempoTip = ToolTip.GetTip(tempoBox);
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
        staccato = this.FindControl<Button>("StaccatoButton");
        staccatissimo = this.FindControl<Button>("StaccatissimoButton");
        glideButton = this.FindControl<Button>("GlideButton");
        downButton = this.FindControl<Button>("DownButton");
        upButton = this.FindControl<Button>("UpButton");
        chordButton = this.FindControl<ToggleButton>("ChordButton");
        tapButton = this.FindControl<Button>("TapButton");
        fillButton = this.FindControl<Button>("FillButton");
        backButton = this.FindControl<Button>("BackButton");
        skipButton = this.FindControl<Button>("SkipButton");
        fillPanel = this.FindControl<Control>("FillPanel");
        fillText = this.FindControl<TextBlock>("FillText");
        piano = this.FindControl<PianoKeys>("Piano");
        piano.Height = LeastPianoHeight;
        scroller = this.FindControl<ScrollViewer>("Scroller");
        recipeHandle = this.FindControl<SizeHandle>("RecipeHandle");
        pianoPanel = this.FindControl<Control>("PianoPanel");
        noInstrument = this.FindControl<Control>("NoInstrument");
        keysHelp = this.FindControl<Control>("KeysHelp");
        auditionHelp = this.FindControl<Control>("AuditionHelp");
        foleyHelp = this.FindControl<Control>("FoleyHelp");
        foleyAuditionHelp = this.FindControl<Control>("FoleyAuditionHelp");
        padsLabel = this.FindControl<Control>("PadsLabel");
        auditionBox = this.FindControl<CheckBox>("AuditionBox");
        setDefaultButton = this.FindControl<Button>("SetDefaultButton");
        settingsPanel = this.FindControl<Control>("SettingsPanel");
        nextValuePanel = this.FindControl<Control>("NextValuePanel");
        dropValueButton = this.FindControl<Button>("DropValueButton");
        valueHelp = this.FindControl<TextBlock>("ValueHelp");
        valueHelpPanel = this.FindControl<Control>("ValueHelpPanel");
        pads = this.FindControl<DrumPads>("Pads");
        padsScroller = this.FindControl<ScrollViewer>("PadsScroller");
        keysPanel = this.FindControl<Control>("KeysPanel");
        instrumentRows = this.FindControl<Control>("InstrumentRows");
        rhythmTools = this.FindControl<Control>("RhythmTools");
        toolsLine = this.FindControl<Control>("ToolsLine");
        nextPanel = this.FindControl<Control>("NextPanel");
        nextText = this.FindControl<TextBlock>("NextText");
        dropNextButton = this.FindControl<Button>("DropNextButton");
        insertInstrumentButton = this.FindControl<Button>("InsertInstrumentButton");
        playersPanel = this.FindControl<Panel>("PlayersPanel");
        foleyPanel = this.FindControl<Control>("FoleyPanel");
        simplePanel = this.FindControl<Panel>("SimplePanel");
        forPanel = this.FindControl<Control>("ForPanel");
        forBox = this.FindControl<ComboBox>("ForBox");
        settingLine = this.FindControl<Control>("SettingLine");
        insertButton = this.FindControl<Button>("InsertButton");
        rampButton = this.FindControl<Button>("RampButton");
        playButtons = this.FindControl<PlayButtons>("PlayButtons");
        scoreButton = this.FindControl<Button>("ScoreButton");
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
                Text    = heading,
                Classes = { "caption" },
                Margin  = new Thickness(0, simplePanel.Children.Count == 0 ? 0 : 10, 0, 2),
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
            playProblem = null;
            editor.Set(recipeBox.Text ?? "", recipeBox.SelectionStart, recipeBox.SelectionEnd);
            ShowControls(editor.UnfinishedSound);
        };
        // The box itself handles these first. Every click on a note plays it, but a key only does
        // when it moves the cursor to another one.
        recipeBox.AddHandler(PointerPressedEvent, (_, e) => {
            if(!e.GetCurrentPoint(recipeBox).Properties.IsLeftButtonPressed) return;
            editor.FollowCursor();
            PlayNote();
            ShowControls();
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        int? place = null;
        recipeBox.AddHandler(KeyDownEvent, (_, e) => {
            place = editor.Place;
            // While notes are filled in, the arrows go from one to the next.
            if(editor.Fill is null || e.KeyModifiers != KeyModifiers.None ||
               e.Key is not (Key.Left or Key.Right)) {
                return;
            }
            e.Handled = true;
            GoToNote(e.Key == Key.Left ? editor.GoBack : editor.Skip);
        }, RoutingStrategies.Tunnel);
        recipeBox.AddHandler(KeyDownEvent, (_, e) => {
            bool isMove = e.Key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or
                                   Key.End && !e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            if(e.Handled && editor.Fill is not null && e.Key is Key.Left or Key.Right &&
               e.KeyModifiers == KeyModifiers.None) {
                return;
            }
            if(isMove && editor.Place != place) PlayNote();
            // An undo brings back the note that was filled in last, for another key.
            if(editor.Fill is not null && e.Key is Key.Z or Key.Y &&
               (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0) {
                Change(editor.SelectCurrent);
            }
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        recipeBox.AddHandler(TextInputEvent, TypeInRecipe, RoutingStrategies.Tunnel);
        recipeBox.LostFocus += (_, _) => {
            ShowFoleyPads();
            ShowPlayers();
        };
        // With Shift, a chord is finished once that is let go.
        AddHandler(KeyUpEvent, (_, e) => {
            if(e.Key is Key.LeftShift or Key.RightShift && chordButton.IsChecked != true) {
                FinishChord();
            }
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(KeyDownEvent, (_, e) => {
            if(e.Key is Key.LeftShift or Key.RightShift) MovePedal(true);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(KeyUpEvent, (_, e) => {
            if(e.Key is Key.LeftShift or Key.RightShift) MovePedal(false);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        // Shift can be let go while a menu or another window has the keys.
        AddHandler(PointerMovedEvent, (_, e) => {
            if(!e.KeyModifiers.HasFlag(KeyModifiers.Shift)) MovePedal(false);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        Deactivated += (_, _) => MovePedal(false);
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
                string length = (lengthBox.Text ?? "").Trim();
                // While the user is typing another one, it can be empty for a moment.
                if(length == "") return;
                Change(() => editor.Length = IsDefault(length) ? "" : length);
            }
        };
        lengthBox.LostFocus += (_, _) => ShowControls();
        const string FromHere = "Puts this where the cursor is, for everything after it, without " +
                                "waiting for the next note",
                     Type = " Choose a value, or type your own.";
        AddSetting("Volume", SynthEditor.Volume,
                   "How loud the notes are, from 0 to 100, which is full volume." + Type, FromHere,
                   "Has the volume change little by little from the cursor on, starting with the " +
                   "one that you see here. Add some notes, and then insert the volume to end at.",
                   "How loud this sound is, from 0 to 200. 50% is half of what the others have." +
                   Type);
        AddSetting("Tempo", SynthEditor.Tempo, "", FromHere,
                   "Has the tempo change little by little from the cursor on, starting with the " +
                   "one that you see here. Add some notes, and then insert the tempo to end at.");
        AddSetting("Pan", SynthEditor.Pan,
                   "Stereo pan: -100 is full left, 0 the middle, 100 full right." + Type, FromHere,
                   "Has the sound move little by little from the cursor on, starting with the " +
                   "pan that you see here. Add some notes, and then insert the pan to end at.");
        AddSetting("Key", SynthEditor.Key,
                   "Ab or Ab+ is A flat major, Ab- is A flat minor. The key signature changes " +
                   "how the notes are written. Their pitches stay the same.", FromHere);
        AddSetting("Meter", SynthEditor.Meter,
                   "Beats in a bar, up to 32, and which note each is: 2, 4, 8 or 16." + Type,
                   "Puts this where the cursor is. The first bar starts there, so notes that " +
                   "lead into it go in front.");
        AddSetting("Rubato", SynthEditor.Rubato,
                   "How much the beat gives way, and the bars in a phrase. The first goes from 0 " +
                   "to 200, but 100 is about as far as a real player would go. More is a " +
                   "deliberate exaggeration." + Type,
                   "Puts this where the cursor is. The first phrase starts there.");
        AddSetting("Accent", SynthEditor.Accent,
                   "How much softer the other beats are, from 0 to 100, and which are stressed." +
                   Type, FromHere);
        AddSetting("Hand", SynthEditor.Hand,
                   "On the score, l puts notes on the lower staff for the left hand, r on the " +
                   "upper for the right. Choose auto to let the score decide.", FromHere);
        AddSetting("Pedal", SynthEditor.Pedal,
                   "On holds the piano pedal down. Off lifts it. Change lifts and presses it " +
                   "again. Bar does that at each bar line.", FromHere);
        AddSetting("Force", SynthEditor.Force,
                   "How hard or strong each is, from 0 to 100, or in a range, as in 20..90." + Type,
                   FromHere,
                   "Has the force change little by little from the cursor on, starting with the " +
                   "one that you see here. Add some, and then insert the force to end at.",
                   "How hard this sound is, from 0 to 100. 50% is half of what the others have." +
                   Type);
        AddSetting("Uneven", SynthEditor.Uneven,
                   "How early or late each can be, from 0 to 50% of its duration." + Type,
                   FromHere);
        AddSetting("Voice", SynthEditor.Voice,
                   "Semitones higher, from -6 to 12. Below 0 is lower. Only voices change." + Type,
                   FromHere,
                   "Has the voices go up or down little by little from the cursor on, starting " +
                   "with the value that you see here. Add some, and then insert the value to end " +
                   "at.");
        playButtons.PropertyChanged += (_, e) => {
            // A sound that repeats is made differently, so that its last notes ring over the start.
            if(e.Property != PlayButtons.IsLoopingProperty) return;
            bool wasWanted = isStarted || playButtons.IsBusy;
            if(wasWanted) StopSound();
            PrepareSoon();
            if(wasWanted) OnPlay(this, null);
        };
        piano.Pressed += HoldKey;
        piano.Released += LetKeyGo;
        piano.PropertyChanged += (_, e) => {
            if(e.Property == PianoKeys.FirstProperty || e.Property == BoundsProperty) ShowOctaves();
        };
        pads.Pressed += HoldKey;
        pads.Released += LetKeyGo;
        scroller.SizeChanged += (_, _) => {
            PlaceHelp();
            ShareHeight();
            // The explanation may have gone to another place, which changes how much is left.
            ShareHeightSoon();
        };
        aboutText.PropertyChanged += (_, e) => {
            // Another sound has other things around the recipe, which have to be laid out first.
            if(e.Property == TextBlock.TextProperty) ShareHeightSoon();
        };
        if(player is not null) player.Finished += OnFinished;
        Closed += (_, _) => {
            if(player is not null) player.Finished -= OnFinished;
            StopSound();
            score = null;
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
        // This comes before Cancel, which Esc would press.
        if(e.Key == Key.Escape && !e.Handled && editor.Fill is not null) {
            e.Handled = true;
            OnFillDone(this, null);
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
        playProblem = null;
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
        foreach(Control box in new Control[] { lengthBox, setDefaultButton }) {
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
        padsLabel.IsVisible = foleyPanel.IsVisible;
        keysHelp.IsVisible = auditionHelp.IsVisible = !foleyPanel.IsVisible;
        // The hidden one still takes up its room.
        bool isAudition = auditionBox.IsChecked == true;
        // Without an instrument, there are no keys to explain.
        bool hasKeys = editor.NextInstrument is not null;
        bool isFilling = editor.Fill is not null;
        keysHelp.Opacity = foleyHelp.Opacity = hasKeys && !isAudition && !isFilling ? 1 : 0;
        auditionHelp.Opacity = foleyAuditionHelp.Opacity =
            hasKeys && isAudition && !isFilling ? 1 : 0;
        ShowFill();
        if(pads.IsVisible) pads.Names = editor.Hits;
        ShowFoleyPads(unfinished);
        forPanel.IsVisible = foleyPanel.IsVisible;
        ShowTopics(kind);
        pianoPanel.IsVisible = !pads.IsVisible;
        pianoPanel.Opacity = hasKeys ? 1 : 0;
        pianoPanel.IsEnabled = pianoPanel.IsHitTestVisible = hasKeys;
        noInstrument.IsVisible = pianoPanel.IsVisible && !hasKeys;
        // They stay where they are for the drums, which can't have them.
        tieButton.IsVisible = glideButton.IsVisible = instrumentRows.IsVisible =
            defaultPanel.IsVisible;
        toolsLine.IsVisible = instrumentRows.IsVisible || foleyPanel.IsVisible;
        ShowInstrument();
        ShowPlayers(unfinished);
        // All that any of its instruments can play stay there, so that nothing moves as the cursor
        // goes from one to another.
        double shape = piano.Shape;
        if(pianoPanel.IsVisible) piano.SetRange(editor.WidestRange, editor.Range);
        if(piano.Shape != shape) ShareHeightSoon();

        ShowLength();
        ShowIn(wordsBox, TextBox.TextProperty, wordsPanel.IsVisible ? editor.Words : "");
        morseText.Text = SynthRecipe.WriteMorse(wordsPanel.IsVisible ? editor.Words : "");
        deleteButton.IsEnabled = editor.HasTarget;
        tieButton.IsEnabled = editor.CanTie;
        staccato.IsVisible = staccatissimo.IsVisible = tieButton.IsVisible;
        staccato.IsEnabled = staccatissimo.IsEnabled = editor.CanArticulate;
        ShowSettings();
        glideButton.IsEnabled = editor.CanGlide && editor.Fill is null;
        LightKeys(FindLitKeys());

        string mistake = editor.Mistake;
        marks.Mistake = editor.FindMistake();
        useButton.IsEnabled = mistake is null;
        playButtons.IsEnabled = mistake is null && !SoundSampler.IsTbd(Recipe);
        string problem = mistake ?? Score.DescribeProblem(Recipe);
        scoreButton.IsEnabled = problem is null;
        score?.ShowRecipe(sound, document, sounds, problem is null ? Recipe : null);
        ToolTip.SetTip(scoreButton, problem ?? "Read and play this music");
        ToolTip.SetServiceEnabled(scoreButton, problem is not null);
        status.Text = editor.Text.Trim() == "" ? "" : playProblem ?? mistake ??
                      DescribeLength(SynthRecipe.Parse(Recipe));
        ToolTip.SetTip(status, status.Text == "" ? null : status.Text);
        ToolTip.SetServiceEnabled(status, true);
        // A recipe that has no notes yet is only unfinished.
        status.Classes.Set("mistake", (playProblem is not null || marks.Mistake is not null) &&
                                      status.Text != "");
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

    // Shows how long the note at the cursor is, or the next one. The default is the first choice.
    void ShowLength() {
        string standard = $"Default ({editor.DefaultLength})", length = editor.Length;
        string typed = (lengthBox.Text ?? "").Trim();
        string[] choices =
            [standard, ..editor.HasTicks ? Choices.Ticks : Choices.NoteLengths];
        // Other choices would empty the box.
        if(lengthBox.ItemsSource is not string[] old || !old.SequenceEqual(choices)) {
            lengthBox.ItemsSource = choices;
        }
        string shown = length == "" ? standard : length;
        if(typed == "" && lengthBox.IsKeyboardFocusWithin) shown = "";
        if(lengthBox.Text?.Trim() != shown) lengthBox.SetCurrentValue(ComboBox.TextProperty, shown);
        ToolTip.SetTip(lengthBox,
            "How long the next note that you add is. If the cursor is in a note, this changes " +
            "that one, and no others.\n\nDefault changes along with the default. A number stays. " +
            (editor.HasTicks
                ? "It is in ticks, such as 4 or 0.5, and you can type your own."
                : "1 is a whole note, 2 a half, 4 a quarter, 8 an eighth and so on. A dot makes " +
                  "one half as long again, and three with a t take as long as two without. You " +
                  "can type your own."));
        setDefaultButton.IsEnabled = editor.CanSetDefaultLength;
    }

    // Whether that is what the box for the duration shows for the default, which the user may have
    // typed only a part of.
    static bool IsDefault(string length) =>
        length.StartsWith("d", StringComparison.OrdinalIgnoreCase);

    void OnSetDefault(object sender, RoutedEventArgs e) {
        Change(editor.SetDefaultLength, returnsToText: true);
    }

    // If the pedal holds notes when the audition ends, they go in the recipe.
    void OnAudition(object sender, RoutedEventArgs e) {
        List<(string, IReadOnlyList<int>)> held = isPedalDown
            ? strikes.Where(strike => strike.CanHold && strike.Ending is null)
                     .GroupBy(strike => strike.Player, strike => strike.Keys)
                     .Select(own => (own.Key, (IReadOnlyList<int>)own.SelectMany(keys => keys)
                                                                     .Distinct().ToList()))
                     .ToList()
            : [];
        MovePedal(false);
        editor.ForgetTried();
        playProblem = null;
        ShowControls();
        recipeBox.Focus();
        if(held.Count == 0) return;
        Change(() => editor.PressAll(held), returnsToText: true);
        PlayAdded();
        if(editor.Fill is not null && !FinishChord()) GoToNote(editor.SelectCurrent, false);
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
        dropNextButton.IsVisible = isChanged || editor.CanChooseDefaultInstrument;
        insertInstrumentButton.IsEnabled = isChanged;
        string here = SynthKind.Find(editor.CursorInstrument)?.ShortTitle ?? "no instrument";
        ToolTip.SetTip(nextPanel, next is null
            ? "No instrument plays where the cursor is. Choose the one for the next note." :
            !isChanged ? next.About :
            $"{next.About}\n\nThe next note that you add will have this instrument, and so will " +
            $"those after it. Until then, the recipe stays as it is, with {here} at the cursor.");
        string back = isChanged ? $"Go back to what the recipe has at the cursor: {here}"
            : "Go back to the default instrument: " +
              SynthKind.Find(editor.DefaultInstrument)?.ShortTitle;
        ToolTip.SetTip(dropNextButton, back);
        AutomationProperties.SetName(dropNextButton, back);
        // The next key is for the note that glides, and not for another instrument.
        instrumentRows.IsEnabled = settingsPanel.IsEnabled = !editor.IsGliding;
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
        IReadOnlyList<string> lit = isStarted || score?.PlayingTime is not null
            ? playingTune?.FindInstruments(PlayingTime, score?.PlayingNotes) ?? []
            : [notePlayer, ..strikes.Select(strike => strike.Player)];
        foreach(Control button in playersPanel.Children) {
            button.Classes.Set("lit", lit.Contains((string)button.Tag));
        }
    }

    // Has the next key be for this instrument. The recipe stays as it is until then.
    void ChooseInstrument(string name) {
        Change(() => editor.ChooseNextInstrument(name), returnsToText: true);
    }

    void OnDropNext(object sender, RoutedEventArgs e) {
        Change(() => {
            if(editor.CanChooseDefaultInstrument) {
                editor.ChooseDefaultInstrument();
            } else {
                editor.DropNext(SynthEditor.Instrument);
            }
        }, returnsToText: true);
    }

    void OnInsertInstrument(object sender, RoutedEventArgs e) {
        Change(editor.InsertInstrument, returnsToText: true);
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

    // Returns the keys that are down where the sound has got to or, if it isn't started, those of
    // the note at the cursor.
    IReadOnlyList<int> FindLitKeys() {
        if(playingTune is not null) {
            return playingTune.FindKeys(PlayingTime, editor.Hits, score?.PlayingNotes);
        }
        IEnumerable<int> chord = chordButton.IsChecked == true ? editor.ChordKeys : [];
        // What a note has that is still to be filled in means nothing.
        IReadOnlyList<int> own = editor.IsCurrentLeft ? [] : editor.FindKeys(false);
        return own.Union(chord).Union(pressedKeys)
            .Union(strikes.SelectMany(strike => strike.Keys)).ToList();
    }

    // How many seconds of the notes have gone by where the sound has got to.
    double PlayingTime =>
        score?.PlayingTime ?? (player.Position ?? 0) % playingSeconds * playingTempo;

    // Brings the piano or the drums, and the notes that are lit in the recipe, up to date. The
    // piano only moves when other keys are lit, so that the user can look at the rest of it.
    internal void ShowKeys() {
        if(isStarted) {
            score?.FollowPlayer(PlayingTime, playButtons.IsPlaying, playButtons.IsLooping);
        } else if(score?.PlayingTime is not null) {
            // The score's words include the surrounding brackets. Use the editor's
            // positions for its own text, including any comments.
            playingTune ??= editor.ReadTune();
        } else {
            playingTune = null;
            score?.FollowPlayer(null);
        }
        IReadOnlyList<int> keys = FindLitKeys();
        if(!(pads.IsVisible ? pads.Lit : piano.Lit).SequenceEqual(keys)) LightKeys(keys);
        LightPlayers();
        marks.Light(playingTune?.FindWords(PlayingTime, score?.PlayingNotes) ?? []);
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

    double RoomAcross => scroller.Bounds.Width - 2 * Side;

    void ShareHeightSoon() {
        Dispatcher.UIThread.Post(() => {
            UpdateLayout();
            PlaceHelp();
            UpdateLayout();
            ShareHeight();
        }, DispatcherPriority.Loaded);
    }

    // Makes the piano as wide as the window, if there is room for how high that is, and has the
    // recipe take the height that is left. The arrows are only there if the window is too narrow
    // for all of the keys at their smallest. Everything has as much height, whether it has pads,
    // the usual keys or more of them, so that nothing else moves when another instrument is chosen,
    // and the pads of foley and weather are as large as those of the drums.
    // Once the user has given the recipe a height, it keeps that.
    void ShareHeight() {
        double leastRecipe = LeastRecipeHeight * TextSizes.Growth;
        double others = ((Control)scroller.Content).DesiredSize.Height - recipeBox.Height -
                        (notesPanel.IsVisible ? keysPanel.Height : 0);
        // Everything is laid out in whole pixels, so a fraction more would already have to scroll.
        double room = Math.Floor(scroller.Bounds.Height - others) - 1;
        double width = RoomAcross;
        if(notesPanel.IsVisible) {
            keysPanel.Height = Math.Max(
                LeastPianoHeight, Math.Min(width / PianoKeys.UsualShape, room - leastRecipe));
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

    // Opens the dialog for tapping a rhythm, writes the rhythm in the recipe, and starts to fill it
    // in. One that the user cancels is there again the next time.
    async void OnTapRhythm(object sender, RoutedEventArgs e) {
        StopSound();
        bool areDrums = editor.FindRhythmPlace().AreDrums;
        if(tapped?.Rhythm.AreDrums != areDrums) tapped = new RhythmDraft(areDrums);
        var window = new TapWindow(editor, tapped, audioSource.FindTempo(Recipe), player,
                                   windowSettings);
        DialogSizes.Remember(window, windowSettings);
        if(!await window.ShowDialog<bool>(this)) return;
        tapped = null;
        Change(() => editor.InsertRhythm(window.Rhythm, window.Meter),
               returnsToText: true);
    }


    // Filling in the notes of a rhythm

    void OnFill(object sender, RoutedEventArgs e) => GoToNote(editor.StartFill);

    void OnFillBack(object sender, RoutedEventArgs e) => GoToNote(editor.GoBack);

    void OnFillSkip(object sender, RoutedEventArgs e) => GoToNote(editor.Skip);

    void OnFillDone(object sender, RoutedEventArgs e) => GoToNote(editor.StopFill, false);

    // Goes to another note with "go", which changes nothing in the recipe, and plays it if it is
    // filled in, unless "isPlayed" is false. What sounds already goes on then.
    void GoToNote(Action go, bool isPlayed = true) {
        go();
        ShowText();
        ShowControls();
        recipeBox.Focus();
        if(isPlayed && editor.Fill is not null && !editor.IsCurrentLeft) PlayNote();
    }

    // Has the next key start another chord, and go in the next note if notes are filled in. Returns
    // whether it goes there.
    bool FinishChord() {
        if(!editor.FinishChord()) return false;
        GoToNote(() => { }, isPlayed: false);
        return true;
    }

    void ShowFill() {
        NotesToFill fill = editor.Fill;
        rhythmTools.IsVisible = defaultPanel.IsVisible;
        tapButton.IsEnabled = editor.CanInsertRhythm;
        fillButton.IsEnabled = editor.CanFill;
        // It keeps its room, so that nothing moves when it starts.
        fillPanel.IsVisible = defaultPanel.IsVisible;
        fillPanel.Opacity = fill is null ? 0 : 1;
        fillPanel.IsEnabled = fillPanel.IsHitTestVisible = fill is not null;
        marks.Frame(editor.NotesLeft, editor.CurrentPlace);
        if(fill is null) return;
        fillText.Text = $"Note {fill.Number} of {fill.All.Count}";
        backButton.IsEnabled = editor.CanGoBack;
        skipButton.IsEnabled = editor.CanSkip;
    }

    void OnDeleteNote(object sender, RoutedEventArgs e) {
        Change(editor.DeleteNote, returnsToText: true);
    }

    // Adds a setting whose name and box are called "name" in the XAML.
    void AddSetting(string name, string word, string help, string insertTip, string rampTip = null,
                    string ownHelp = null) {
        var button = this.FindControl<RadioButton>($"{name}Choice");
        string title = (string)button.Content;
        var value = new TextBlock {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment   = VerticalAlignment.Center,
            TextTrimming        = TextTrimming.CharacterEllipsis,
        };
        var frame = new Border { Classes = { "next" }, Child = value };
        TextSizes.SetWidth(frame, double.Parse((string)button.Tag, CultureInfo.InvariantCulture));
        button.Content = new StackPanel {
            Orientation = Orientation.Horizontal,
            Spacing     = 4,
            Children    = {
                new Panel {
                    VerticalAlignment = VerticalAlignment.Center,
                    Children          = {
                        new TextBlock { Text = title, Classes = { "light" } },
                        new TextBlock { Text = title, Classes = { "heavy" } },
                    },
                },
                frame,
            },
        };
        var setting = new Setting(name, word, title, button,
                                  this.FindControl<ComboBox>($"{name}Box"), frame, value, help,
                                  ownHelp ?? help, insertTip, rampTip);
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
            if(isShowing || e.Property != ComboBox.TextProperty) return;
            string value = (box.Text ?? "").Trim();
            // What can't be used isn't chosen, but stays in the box while the user is typing.
            if(editor.CanInsert(word, value, ChosenSound)) {
                editor.ChooseNext(word, value, ChosenSound);
            } else {
                editor.DropNext(word, ChosenSound);
            }
            playProblem = null;
            ShowControls();
        };
        box.LostFocus += (_, _) => ShowSettings();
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

    void ChooseSetting(Setting setting) {
        lastSettings[SettingsGroup] = setting.Name;
        windowSettings?.WriteLastSetting(SettingsGroup, setting.Name);
        ShowSettings();
    }

    // Shows the settings that the sound has with the values that the next note gets, and the line
    // for the one that is chosen, with what can be done with it. A ramp is for everything.
    void ShowSettings() {
        bool wasShowing = isShowing;
        isShowing = true;
        foreach(Setting setting in settings) {
            setting.Choice.IsVisible = editor.HasSetting(setting.Word);
        }
        Setting force = FindSetting(SynthEditor.Force);
        chosen = settings.Find(setting => setting.Choice.IsVisible &&
                     setting.Name == lastSettings.GetValueOrDefault(SettingsGroup)) ??
                 (force.Choice.IsVisible ? force : FindSetting(SynthEditor.Tempo));
        foreach(Setting setting in settings) {
            setting.Choice.IsChecked = setting.Choice.IsTabStop = setting.Box.IsVisible =
                setting == chosen;
        }
        ShowSounds();
        foreach(Setting setting in settings.Where(own => own.Choice.IsVisible)) ShowValue(setting);
        bool isChanged = editor.IsChanged(chosen.Word, ChosenSound);
        nextValuePanel.Classes.Set("changed", isChanged);
        // It keeps its room, or what comes after it would move.
        dropValueButton.Opacity = isChanged ? 1 : 0;
        dropValueButton.IsHitTestVisible = isChanged;
        string what = chosen.Title.TrimEnd('%', ' ').ToLowerInvariant();
        string here = $"Go back to the {what} at the cursor";
        ToolTip.SetTip(dropValueButton, here);
        AutomationProperties.SetName(dropValueButton, here);
        ShowHelp();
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

    // Shows the value of the setting beside its name and in its box, and whether the recipe has it.
    void ShowValue(Setting setting) {
        string sound = SoundOf(setting), value = editor.NextValue(setting.Word, sound);
        bool isChanged = editor.IsChanged(setting.Word, sound);
        bool isNone = value == "0" &&
                      setting.Word is (SynthEditor.Rubato or SynthEditor.Accent);
        setting.Value.Text = isNone ? "none" : value;
        setting.Frame.Classes.Set("changed", isChanged);
        ToolTip.SetTip(setting.Choice, !isChanged ? $"{setting.Title}: {setting.Value.Text}" :
            $"{setting.Title}: {setting.Value.Text}\n\nThe next note that you add will have " +
            "this, and so will those after it. Until then, the recipe stays as it is.");
        AutomationProperties.SetName(setting.Choice, $"{setting.Title}, {setting.Value.Text}" +
                                                     (isChanged ? ", not in the recipe yet" : ""));
        string typed = (setting.Box.Text ?? "").Trim();
        // The user may not have finished typing it, or have emptied it to follow the others.
        if(typed == value || setting.Box.IsKeyboardFocusWithin &&
           (typed == "" || !editor.CanInsert(setting.Word, typed, sound))) {
            return;
        }
        setting.Box.SetCurrentValue(ComboBox.TextProperty, value);
    }

    // Says what the setting is, or why the value that is chosen can't be used yet.
    void ShowHelp() {
        string sound = ChosenSound;
        if(chosen.Word == SynthEditor.Tempo) {
            ToolTip.SetTip(tempoBox, editor.HasTicks
                ? "How many ticks there are in a minute. At 60, a tick is a second." : tempoTip);
        }
        string wait = editor.DescribeWait(chosen.Word, sound);
        valueHelp.Text = wait is not null ? $"This waits for another place. {wait}" :
            chosen.Word == SynthEditor.Tempo
                ? (editor.HasTicks ? "Ticks in a minute. At 60, a tick is a second."
                                   : "Quarter notes in a minute. 60 is slow, and 160 fast.") +
                  " Choose a value, or type your own."
                : sound is null ? chosen.Help : chosen.OwnHelp;
        ToolTip.SetTip(valueHelp, wait is not null ? valueHelp.Text
            : $"{ToolTip.GetTip(chosen.Box)}\n\nYou can choose a value from the list, or type " +
              "any other. The next note that you add gets it.");
    }

    // Puts the explanation of the setting beside its line if there is room, or else under it. That
    // depends only on the width of the window and the kind of sound, so that nothing moves.
    void PlaceHelp() {
        settingLine.Measure(Size.Infinity);
        double room = RoomAcross - settingLine.DesiredSize.Width;
        bool isBeside = room >= LeastHelpWidth * TextSizes.Growth;
        DockPanel.SetDock(settingLine, isBeside ? Dock.Left : Dock.Top);
        valueHelpPanel.Margin = isBeside ? new Thickness(12, 0, 0, 0) : new Thickness(0, 2, 0, 0);
    }

    void OnDropValue(object sender, RoutedEventArgs e) {
        Change(() => editor.DropNext(chosen.Word, ChosenSound), returnsToText: true);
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
    string ChosenSound => SoundOf(chosen);
    string SoundOf(Setting setting) =>
        forPanel.IsVisible && setting.CanBeOwn && chosenFor != Everything ? chosenFor : null;

    void OnInsertSetting(object sender, RoutedEventArgs e) {
        Change(() => editor.InsertSetting(chosen.Word, ChosenValue, ChosenSound),
               returnsToText: true);
    }

    void OnStartRamp(object sender, RoutedEventArgs e) {
        Change(() => editor.StartRamp(chosen.Word), returnsToText: true);
    }

    void OnArticulation(object sender, RoutedEventArgs e) {
        string mark = sender == staccato ? "!" : "!!";
        Change(() => editor.SwitchArticulation(mark), returnsToText: true);
    }

    void OnTie(object sender, RoutedEventArgs e) {
        Change(editor.SwitchTie, returnsToText: true);
    }

    void OnGlide(object sender, RoutedEventArgs e) {
        Change(editor.SwitchGlide, returnsToText: true);
    }

    void OnInsertScope(object sender, RoutedEventArgs e) {
        Change(editor.InsertScope, returnsToText: true);
    }

    void OnInsertRepeat(object sender, RoutedEventArgs e) {
        Change(editor.InsertRepeat, returnsToText: true);
    }

    void OnInsertParallel(object sender, RoutedEventArgs e) {
        Change(editor.InsertParallel, returnsToText: true);
    }

    // Typing a + adds to the note before the cursor, and a ( is only typed. Both turn Chord
    // on, and a ) or a space after the chord turns it off again, unless the button was used to turn
    // it on.
    void TypeInRecipe(object sender, TextInputEventArgs e) {
        if(editor.Kind is not { HasTune: true }) return;
        if(e.Text == ")") {
            Change(() => e.Handled = editor.CloseChord());
            if(isChordTyped) chordButton.IsChecked = false;
        } else if(e.Text == "+" || e.Text == "(" && !editor.IsInChord) {
            if(e.Text == "+") {
                e.Handled = true;
                Change(editor.StartChord);
            }
            if(chordButton.IsChecked == true) return;
            isChordTyped = true;
            chordButton.IsChecked = true;
        } else if(e.Text == " " && isChordTyped && !editor.IsInChord) {
            chordButton.IsChecked = false;
        }
    }

    // The button makes a chord of the notes that are selected, to go on with. An audition changes
    // nothing.
    void OnChord(object sender, RoutedEventArgs e) {
        bool isOn = chordButton.IsChecked == true;
        isChordTyped = isChordTyped && isOn;
        if(!isOn) FinishChord();
        editor.EndChord();
        // The first key takes the place of what a note has that is still to be filled in.
        if(isOn && !isChordTyped && auditionBox.IsChecked != true && !editor.IsCurrentLeft) {
            bool isJoined = false;
            Change(() => isJoined = editor.JoinChord());
            if(isJoined) PlayAdded();
        }
        ShowControls();
        recipeBox.Focus();
    }

    void OnGoDown(object sender, RoutedEventArgs e) {
        piano.GoDown();
    }

    void OnGoUp(object sender, RoutedEventArgs e) {
        piano.GoUp();
    }

    // Is for a key or a pad, whose note sounds for as long as that is held.
    void HoldKey(int key, bool isShiftDown) {
        isKeyDown = true;
        PressKey(key, isShiftDown);
        isKeyDown = false;
    }

    // Is for when the user lets go of the key. Under the pedal, its note goes on.
    void LetKeyGo() {
        if(heldStrike is not Strike strike) return;
        heldStrike = null;
        if(!isPedalDown) LetGo(strike);
    }

    // Lets the note end, and its keys go dark along with it. A click has it end only after its
    // duration, unless "isDamped" is true.
    void LetGo(Strike strike, bool isDamped = false) {
        double time = strike.Time.Elapsed.TotalSeconds;
        if(isDamped) time = Math.Max(time, HeldNote.ClickSeconds);
        strike.Cancel.Cancel();
        strike.Note.Release(time);
        Darken(strike, time < HeldNote.ClickSeconds
                           ? Math.Max(ShortestPress, strike.Seconds) - time : 0);
    }

    async void Darken(Strike strike, double seconds) {
        object ending = strike.Ending = new object();
        if(seconds > 0) await Task.Delay(TimeSpan.FromSeconds(seconds));
        if(strike.Ending == ending && strikes.Remove(strike)) ShowKeys();
    }

    // Presses the pedal or lets go of it, if this is an audition. Pressing it also catches what
    // still sounds after a click. Letting go of it ends every note whose key isn't held.
    void MovePedal(bool isDown) {
        if(isDown == isPedalDown || isDown && auditionBox.IsChecked != true) return;
        isPedalDown = isDown;
        foreach(Strike strike in strikes.Where(own => own.CanHold && own != heldStrike).ToList()) {
            if(!isDown) {
                if(strike.Ending is null) LetGo(strike, isDamped: true);
            } else if(strike.Note.Hold()) {
                strike.Ending = null;
                strike.Cancel = new CancellationTokenSource();
                MakeLonger(strike);
            }
        }
    }

    // Ends the notes of a key that the pedal holds, for when the user presses it again. A real
    // piano would strike it again, but the user wanted a way to take back a mistake. Returns false
    // if there are none.
    bool TakeOut(int key) {
        List<Strike> held = strikes.Where(own => own.CanHold && own.Ending is null &&
                                                 own.Keys.Contains(key)).ToList();
        foreach(Strike strike in held) LetGo(strike, isDamped: true);
        return held.Count > 0;
    }

    // Changes the recipe as the key does, and plays what its note is now, with the rest of its
    // chord. For an audition, it only plays it.
    void PressKey(int key, bool isShiftDown) {
        if(auditionBox.IsChecked == true) {
            MovePedal(isShiftDown);
            // Under the pedal, the notes sound together anyway, and each can end by itself.
            if(!isPedalDown) {
                Audition(key, chordButton.IsChecked == true);
            } else if(!TakeOut(key)) {
                Audition(key, isChord: false);
            }
            return;
        }
        bool isChord = isShiftDown || chordButton.IsChecked == true, isHeard = false;
        Change(() => isHeard = editor.Press(key, isChord), returnsToText: true);
        StopSound();
        if(isHeard) PlayAdded();
        if(isHeard && !isChord && editor.Fill is not null) GoToNote(editor.GoOn, isPlayed: false);
    }

    // Plays the note that was just added, with the rest of its chord.
    void PlayAdded() {
        if(editor.Preview(true, out string recipe) is not SynthRecipe note) return;
        PlayKeys(note, recipe, editor.FindKeys(true));
        ShowControls();
    }

    // Plays the key with everything that is chosen, and changes nothing. If it can't be heard, the
    // line above the recipe says why. Under the pedal, the notes before it go on.
    void Audition(int key, bool isChord) {
        if(!isPedalDown || !isStriking) StopSound();
        playProblem = null;
        recipeBox.Focus();
        SynthRecipe note = editor.TryKey(key, isChord, out string recipe, out bool isSilent);
        IReadOnlyList<int> keys = isChord && !editor.IsGliding ? editor.ChordKeys : [key];
        if(note is null) {
            playProblem = "This can't be played with the duration and the settings that are " +
                          "chosen.";
        } else if(isSilent) {
            playProblem = "The volume is 0 here, so nothing can be heard. Choose another volume " +
                          "to hear it.";
        } else {
            PlayKeys(note, recipe, keys);
        }
        if(note is null || isSilent) {
            pressedKeys = keys;
            pressTimer.Interval = TimeSpan.FromSeconds(ShortestPress);
            pressTimer.Start();
        }
        ShowControls();
    }

    void ReleaseKeys() {
        pressTimer.Stop();
        pressedKeys = [];
        notePlayer = null;
        LightPlayers();
    }


    void OnScore(object sender, RoutedEventArgs e) {
        if(scoreButton.IsEnabled) ScoreRequested?.Invoke();
    }

    internal void ShowScore(ScoreWindow window) {
        score = window;
        score?.ShowRecipe(sound, document, sounds, scoreButton.IsEnabled ? Recipe : null);
        ShowKeys();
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
            playingTempo = audioSource.FindTempo(recipe);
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
        prepared = audioSource.LoadAsync(toPrepare.Recipe, toPrepare.IsLooping,
                                         cancelPrepared.Token);
    }

    void DropPrepared() {
        prepareTimer.Stop();
        cancelPrepared?.Cancel();
        (prepared, cancelPrepared) = (null, null);
    }

    // Plays the note that the cursor touches, if there is one, and lights up its instrument.
    void PlayNote() {
        if(editor.Preview(false, out string recipe) is not SynthRecipe note) return;
        StopSound();
        PlayNote(note, recipe);
    }

    // Plays "recipe", which is "note", a single one.
    void PlayNote(SynthRecipe note, string recipe) {
        double seconds = note.Seconds / audioSource.FindTempo(recipe);
        // A hit isn't held, so it is heard until it has died away.
        PlayFor(recipe, note.Hits is not null ? double.PositiveInfinity : seconds);
        notePlayer = note.Name;
        pressTimer.Interval = TimeSpan.FromSeconds(Math.Max(ShortestPress, seconds));
        pressTimer.Start();
        LightPlayers();
    }

    // Plays "recipe", which is "note", for keys that were just pressed, along with the notes that
    // the pedal holds. It goes on until LetGo, if it can be held.
    async void PlayKeys(SynthRecipe note, string recipe, IReadOnlyList<int> keys) {
        double tempo = audioSource.FindTempo(recipe), seconds = note.Seconds / tempo;
        var strike = new Strike {
            // Weather goes on for a while after its duration, and is heard until it has died away.
            Note    = new HeldNote(note.Hits is not null ? double.PositiveInfinity : seconds),
            Keys    = keys,
            Recipe  = recipe,
            Player  = note.Name,
            Tempo   = tempo,
            Seconds = seconds,
            CanHold = SynthEditor.Lengthen(recipe, 1) is not null,
        };
        isStriking = true;
        List<Strike> before = strikes.Where(own => own.CanHold && own.Ending is null).ToList();
        if(before.Count >= MostStrikes) LetGo(before[0], isDamped: true);
        strikes.Add(strike);
        if(strike.CanHold) MakeLonger(strike);
        if(isKeyDown && strike.CanHold) {
            heldStrike = strike;
        } else if(!strike.CanHold || !isPedalDown) {
            LetGo(strike);
        }
        LightPlayers();
        int number = playNumber;
        if(isPedalDown && strike.CanHold && seconds < ShortestSustained) {
            seconds = ShortestSustained;
            recipe = SynthEditor.Lengthen(recipe, seconds * tempo);
        }
        (byte[] audio, string problem) = await audioSource.LoadAsync(recipe, isLooping: false);
        if(number != playNumber) return;
        if(problem is not null) {
            StopSound();
            ShowPlayProblem(problem);
            return;
        }
        strike.Note.Add(audio, seconds);
        strike.Ready.SetResult();
        if(heldNotes?.Add(strike.Note) == true) return;
        heldNotes = new HeldNotes(strike.Note);
        ControlSound(() => player.PlayHeld(heldNotes));
    }

    // Makes longer notes in the background for as long as the strike is held, each while the one
    // before it sounds.
    async void MakeLonger(Strike strike) {
        CancellationToken cancel = strike.Cancel.Token;
        while(strike.Made * 3 <= LongestHeld) {
            double seconds = strike.Made == 0 ? Math.Max(ShortestHeld, strike.Seconds * 2)
                                              : strike.Made * 3;
            (byte[] audio, _) = await audioSource.LoadAsync(
                SynthEditor.Lengthen(strike.Recipe, seconds * strike.Tempo), isLooping: false,
                cancel);
            await strike.Ready.Task;
            if(audio is null || cancel.IsCancellationRequested) return;
            strike.Note.Add(audio, seconds);
            strike.Made = seconds;
        }
    }

    async void PlayFor(string recipe, double seconds) {
        int number = playNumber;
        (byte[] audio, string problem) = await audioSource.LoadAsync(recipe, isLooping: false);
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

    // Does something that uses the player.
    void ControlSound(Action action) {
        try {
            action();
        } catch(Exception ex) when(RecipeAudio.IsSoundError(ex)) {
            StopSound();
            ShowPlayProblem(ex.Message);
        }
    }

    void ShowPlayProblem(string problem) {
        playProblem = $"Couldn't play the sound. {problem}";
        ShowControls();
    }

    void OnFinished() {
        if(score?.PlayingTime is null) StopSound();
    }

    // Stops the sound, whether it is playing, paused or still being made.
    internal void StopSound() {
        score?.Stop();
        bool wasStarted = isStarted;
        playNumber++;
        player?.Stop();
        isStarted = playButtons.CanSkip = playButtons.IsPlaying = playButtons.IsBusy = false;
        playingTune = null;
        keysTimer.Stop();
        playProblem = null;
        foreach(Strike strike in strikes) strike.Cancel.Cancel();
        strikes.Clear();
        (heldStrike, heldNotes, isStriking) = (null, null, false);
        ReleaseKeys();
        if(wasStarted) ShowKeys();
    }


    // The other buttons

    void OnUse(object sender, RoutedEventArgs e) => Close(true);

    void OnCancel(object sender, RoutedEventArgs e) => Close(false);
}
