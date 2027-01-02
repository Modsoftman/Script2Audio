// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The main window: opens, edits and saves one script. The controls change the document directly,
// so this handles the files, the menus and buttons, and what makes the separate text boxes of the
// entries behave like one page of text.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

// How MainWindow opens a script: to be edited, or as an example that can only be looked at and
// played, with the tour if it is the tutorial.
public enum OpenAs { Script, Example, Tutorial }

public partial class MainWindow: Window {
    // What is known about the voice of the character in the panel, or of whoever speaks the dialog
    // there, or null.
    public static readonly StyledProperty<VoiceChoice> CurrentVoiceProperty =
        AvaloniaProperty.Register<MainWindow, VoiceChoice>(nameof(CurrentVoice));

    // What the Play button in the panel has the character say. It is the same for them all, so that
    // they can be compared, and isn't part of the script.
    public static readonly StyledProperty<string> SampleDialogProperty =
        AvaloniaProperty.Register<MainWindow, string>(
            nameof(SampleDialog), "The quick brown fox jumps over the lazy dog.");

    // Whether the speech of the dialog in the panel has been generated, as the dialog is now.
    public static readonly StyledProperty<bool> IsGeneratedProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(IsGenerated));

    // How many takes that dialog has, as "of 2", and whether there are any to choose from.
    public static readonly StyledProperty<string> TakesNoteProperty =
        AvaloniaProperty.Register<MainWindow, string>(nameof(TakesNote), "");
    public static readonly StyledProperty<bool> HasTakesProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(HasTakes));

    // The take that is chosen in the panel, or null while there is no dialog there, or its take is
    // a mistake.
    public static readonly StyledProperty<int?> ChosenTakeProperty =
        AvaloniaProperty.Register<MainWindow, int?>(nameof(ChosenTake));

    // Whether another take can be generated, and whether the chosen one can be deleted.
    public static readonly StyledProperty<bool> CanMakeTakeProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(CanMakeTake));
    public static readonly StyledProperty<bool> CanDeleteTakeProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(CanDeleteTake));

    // Whether speech is being generated to play, which turns the Play button into a spinner.
    public static readonly StyledProperty<bool> IsGeneratingProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(IsGenerating));

    // Whether a sound is being read to play, which does the same.
    public static readonly StyledProperty<bool> IsReadingSoundProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(IsReadingSound));

    // Whether the sound in the panel, or the one of the cue there, can be played, and the tooltip
    // of its Play button, which says why if it can't.
    public static readonly StyledProperty<bool> CanPlaySoundProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(CanPlaySound));
    public static readonly StyledProperty<string> PlaySoundTipProperty =
        AvaloniaProperty.Register<MainWindow, string>(nameof(PlaySoundTip));

    // What the panel says beside its Play button about what that costs, and its tooltip.
    public static readonly StyledProperty<string> PlayCostProperty =
        AvaloniaProperty.Register<MainWindow, string>(nameof(PlayCost));
    public static readonly StyledProperty<string> PlayCostTipProperty =
        AvaloniaProperty.Register<MainWindow, string>(nameof(PlayCostTip));
    public static readonly StyledProperty<bool> IsPlayFreeProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(IsPlayFree));

    // Whether the speech or sound in the panel can be heard now, which turns its Play button into a
    // Pause button, and whether it is to be repeated.
    public static readonly StyledProperty<bool> IsSamplePlayingProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(IsSamplePlaying));
    // Whether that has been started, which stays so while it is paused.
    public static readonly StyledProperty<bool> IsSampleStartedProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(IsSampleStarted));
    public static readonly StyledProperty<bool> IsSampleLoopingProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(IsSampleLooping));

    // Whether TaskAGI's sample of the voice in the panel can be heard now, and is being downloaded.
    public static readonly StyledProperty<bool> IsVoicePlayingProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(IsVoicePlaying));
    public static readonly StyledProperty<bool> IsLoadingVoiceProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(IsLoadingVoice));

    // Whether there is anything in the script to play, and whether it can be heard now.
    public static readonly StyledProperty<bool> HasMixProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(HasMix));
    public static readonly StyledProperty<bool> IsMixPlayingProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(IsMixPlaying));

    // Whether what would be heard first is still being prepared, which turns the Play button of the
    // whole script into a spinner. While it plays, pressing that still pauses it.
    public static readonly StyledProperty<bool> IsMixBusyProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(IsMixBusy));

    // The heading in a row of the script as it is shown while the cursor isn't in it, with its
    // number in place of the signs, or null if it has none.
    public static readonly AttachedProperty<string> NumberedTextProperty =
        AvaloniaProperty.RegisterAttached<MainWindow, Control, string>("NumberedText");

    public static string GetNumberedText(Control row) => row.GetValue(NumberedTextProperty);
    public static void SetNumberedText(Control row, string text) {
        row.SetValue(NumberedTextProperty, text);
    }

    // The file that the chapter of a heading's row is in, or null if it is the script's own.
    public static readonly AttachedProperty<string> FileTextProperty =
        AvaloniaProperty.RegisterAttached<MainWindow, Control, string>("FileText");

    public static string GetFileText(Control row) => row.GetValue(FileTextProperty);
    public static void SetFileText(Control row, string text) {
        row.SetValue(FileTextProperty, text);
    }

    // What the row of a voice or sound says about how loud it is, and what that means.
    public static readonly AttachedProperty<string> LoudnessTextProperty =
        AvaloniaProperty.RegisterAttached<MainWindow, Control, string>("LoudnessText");
    public static readonly AttachedProperty<string> LoudnessTipProperty =
        AvaloniaProperty.RegisterAttached<MainWindow, Control, string>("LoudnessTip");

    public static string GetLoudnessText(Control row) => row.GetValue(LoudnessTextProperty);
    public static void SetLoudnessText(Control row, string text) {
        row.SetValue(LoudnessTextProperty, text);
    }
    public static string GetLoudnessTip(Control row) => row.GetValue(LoudnessTipProperty);
    public static void SetLoudnessTip(Control row, string tip) {
        row.SetValue(LoudnessTipProperty, tip);
    }

    // What a row says about what the limiter does to its entry.
    public static readonly AttachedProperty<string> LimitTipProperty =
        AvaloniaProperty.RegisterAttached<MainWindow, Control, string>("LimitTip");

    public static string GetLimitTip(Control row) => row.GetValue(LimitTipProperty);
    public static void SetLimitTip(Control row, string tip) => row.SetValue(LimitTipProperty, tip);

    // Whether the navigation pane is there.
    public static readonly StyledProperty<bool> IsNavigationOpenProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(IsNavigationOpen));

    // Whether the blank lines of the script are there.
    public static readonly StyledProperty<bool> IsShowingBlanksProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(IsShowingBlanks));

    // Whether the list of problems is there.
    public static readonly StyledProperty<bool> AreProblemsOpenProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(AreProblemsOpen));

    // Whether an example is open, which can't be changed.
    public static readonly StyledProperty<bool> IsReadOnlyProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(IsReadOnly));

    // Whether that is the one of the tutorial, with its tour.
    public static readonly StyledProperty<bool> IsTutorialProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(IsTutorial));

    // Whether a vocal sound can go where the cursor is.
    public static readonly StyledProperty<bool> CanInsertSoundProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(CanInsertSound));

    // Whether the current chapter is empty, so that one in a file can take its place.
    public static readonly StyledProperty<bool> CanLinkToFileProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(CanLinkToFile));

    // An entry that is nearer to the bottom of the window than this is scrolled further up when the
    // user or the audio gets to it.
    const double ScrollMargin = 80;

    // How much of a step or a checkpoint's name fits in the menu. The history shows it all.
    const int LongestMenuText = 45;

    // How much of the status line can be about what is left to generate.
    const double MostMissingWidth = 0.4;

    // How long to look for the scripts in File > Open Recent, in case a network drive is gone.
    static readonly TimeSpan RecentSearchLimit = TimeSpan.FromSeconds(1);

    const string GeneratingSpeech = "Generating the speech…";
    const string LoadingVoice = "Loading the sample of the voice…";
    const string PausedAtGap = "Paused, because this can't be played yet. It needs new speech, " +
                               "or has a mistake. Play goes on after it.";

    // What the tutorial is called, as where the example is installed is of no interest to the user.
    const string TutorialName = "Example Tutorial";
    const string TutorialNote = "The tutorial can't be changed. Help > Examples opens the same " +
                                "script, and File > Save As… there makes a copy that can.";
    const string ExampleNote = "This example can't be changed. File > Save As… makes a copy that " +
                               "can.";

    static readonly FilePickerFileType ScriptTypes = new FilePickerFileType("Scripts") {
        Patterns = ["*" + ScriptParser.FileExtension],
    };
    static readonly FilePickerFileType ChapterTypes = new FilePickerFileType("Chapters") {
        Patterns = ["*" + ChapterLinks.FileExtension],
    };
    static readonly FilePickerFileType OpenTypes = new FilePickerFileType("Scripts and chapters") {
        Patterns = ["*" + ScriptParser.FileExtension, "*" + ChapterLinks.FileExtension],
    };
    static readonly FilePickerFileType SoundFiles = new FilePickerFileType("Sounds") {
        Patterns = ["*.mp3", "*.ogg", "*.flac", "*.wav"],
    };
    static readonly FilePickerFileType PictureFiles = new FilePickerFileType("Pictures") {
        Patterns = ["*.jpg", "*.jpeg", "*.png"],
    };

    // The status line, with what is left to generate, and how many problems there are.
    readonly TextBlock status, missingText, problemsText;
    readonly Button problemsButton;
    readonly ProgressBar openingBar;
    readonly TextBlock mixTime;

    // Where a bookmark is named, and what had the focus before it was opened.
    readonly Popup bookmarkPopup;
    IInputElement focusedBefore;

    // The bookmark in the navigation pane that was last clicked for its menu, or null.
    OutlineItem menuItem;

    readonly ScrollViewer scroller;
    readonly ItemsControl problemsList, optionsList, metadataList, voiceOptionsList, voicesList,
                          soundOptionsList, soundsList, pronunciationsList, entriesList;
    // The whole panel, what is at the top of it, and the settings of the current entry.
    readonly DockPanel panelFrame;
    readonly TextBlock panelTitle;
    readonly Button bookmarkButton, moveUpButton, moveDownButton, deleteButton;
    readonly ContentControl playStrip, entryPanel;
    readonly TextBlock panelHint;
    readonly MenuItem undoItem, redoItem, checkpointsItem, deleteCheckpointItem, restoreItem,
                      saveAsDirectoryItem, openRecentItem, saveAsItem, findItem,
                      examplesItem;
    readonly Separator checkpointsSeparator;
    readonly MenuItem navigateMenu, showMetadataItem, showSoundsItem, showPronunciationsItem;
    readonly Separator outlineSeparator;
    readonly Grid columns;
    readonly ListBox outlineList;
    readonly TextBlock navigationHint;

    // Find and replace, for the document that is open. The match is what they last went to, or null
    // once the user has gone somewhere else.
    readonly FindBar findBar;
    ScriptSearch search;
    SearchMatch match;

    // The entries of the script that have a row so far, or null once the window has closed. Making a
    // row takes some milliseconds, so those of a long script are made a few at a time, for about
    // SliceTime, and the window does whatever else there is to do in between.
    RowList<ScriptEntry> rows;
    const int RowsAtOnce = 4;
    static readonly TimeSpan SliceTime = TimeSpan.FromMilliseconds(30);

    // The entries that have been deleted, and where they were. Some may be back in the document.
    // There is more than one together only for a chapter in a file of its own, heading first.
    // Sound is null unless it is a sound that went with its cues.
    readonly List<(IReadOnlyList<TextEntry> Entries, int Index, DeletedSound Sound)> deleted =
        new();

    // What can be undone and redone, and the window that lists it, or null if that isn't open.
    ScriptHistory history;
    HistoryWindow historyWindow;

    // Where the user has been, for Navigate > Back. IsPassing is whether they are being taken
    // through the script, rather than to somewhere that they chose, and isOnTrail whether they are
    // going back or forward.
    PlaceTrail trail;
    bool isPassing, isOnTrail;

    // The entry that the user last did something in, and how far down the window it was then.
    (TextEntry Entry, double Top) spot;

    // The checkpoints that the menu lists.
    IReadOnlyList<Checkpoint> shownCheckpoints = [];

    // The chapters, sections and bookmarks that the menu lists, and what the navigation pane does,
    // which starts with the title.
    IReadOnlyList<OutlineItem> shownOutline = [];

    // The titles of the headings, with their numbers.
    Dictionary<ScriptEntry, string> titles = [];
    readonly ObservableCollection<OutlineItem> navigation = new();

    // What the user last chose in the outline or the script, until the script scrolls again.
    // It can't get to the top if it is near the end.
    (ScriptEntry Entry, string Section)? chosenItem;
    Vector chosenOffset;

    // The blank lines, or null while they aren't shown, the controls that have those at the end of
    // each section, and the one that the cursor was in last, or null if it has gone to an entry or
    // a heading since.
    BlankLines blanks;
    readonly Dictionary<string, BlankRows> sectionBlanks;
    BlankRows lastBlank;

    // The label and the box of the heading of each section, by its name, and what the document had
    // when they were last shown.
    readonly Dictionary<string, (TextBlock Label, TextBox Box)> headings = [];
    readonly Dictionary<string, string> shownHeadings = [];

    WindowSettings windowSettings;

    // How much room the panel leaves for the script when the window isn't as it was.
    const int LeastScriptWidth = 300;
    int textSize = TextSize.Default;

    // How wide the user wants the panel to be with text of the default size, and how wide it was
    // made for that, which can be less if there is no room.
    double panelWidth = WindowSettings.DefaultPanelWidth, shownPanelWidth;
    int navigationWidth = new NavigationPane().Width;

    // The files being edited, and the path of the script's own, or null if it was never saved.
    ScriptFiles scriptFiles;
    string path => scriptFiles?.ScriptPath;

    // What other apps have put in those files that the user chose not to reload, so that they are
    // only asked once.
    readonly Dictionary<string, byte[]> declined = new(StringComparer.OrdinalIgnoreCase);
    bool isCheckingDisk;

    // Where the history was then.
    HistoryStep savedStep;
    bool isRefreshing;

    // The mistakes in the document when it was last checked.
    IReadOnlyList<DocumentProblem> problems = [];

    // What is known about the files of sounds, so that the disk isn't looked at after every letter
    // that is typed.
    readonly FileStates files = new(watch: true);

    // The sounds that were played or trimmed last, which the dialog that trims them shares.
    readonly SoundCache sounds;

    // The sounds whose recipes are hidden, which all those of several lines are when a script opens.
    // One that is written after that is shown until the user hides it.
    readonly HashSet<SoundEntry> folded = [];

    // What each section of the file has under its heading, the triangle that folds it and how many
    // entries it says that it has then, by the section's name, and the sections that are folded.
    readonly Dictionary<string, (Control Content, Button Fold, TextBlock Count)> sections = [];
    readonly HashSet<string> foldedSections = [];

    // What had the focus before a triangle was pressed.
    IInputElement focusedBeforeFold;

    // The menu of an entry.
    readonly MenuFlyout entryMenu;

    // The key that plays something and is still held down, which repeats it, or None.
    Key heldPlayKey;

    // Whether ShowMissing is about to run.
    bool isMissingDue;

    // Where the synthesized sounds are kept, the recipes of the script as it is on disk, and the
    // work of keeping them, one after another.
    readonly SynthStore synths;
    IReadOnlyList<string> savedRecipes = [];
    Task keeping = Task.CompletedTask;

    // The box that the Edit menu works on.
    TextBox lastTextBox;

    // The list of what a new block of the script can start with, the box that it is for, and the
    // block and text that Escape last closed it on, so that it stays closed until they change. Tab
    // asks for it, and then it offers a name that is already right too, until the text changes.
    Popup completionPopup;
    ListBox completionList;
    Control completionBox;
    (TextEntry Entry, string Text) dismissed, asked;

    // The blank line that Tab asked for the list in.
    (BlankRows Rows, int Index) askedBlank;

    // The entry that the panel shows, and where the cursor was last in its text. The text is kept
    // as well, to work out where that is after the panel changes it. OriginalText is what it was
    // when the entry was clicked.
    TextEntry current;
    string originalText = "", currentText = "";

    // Whether the script was playing until a menu was opened, which pauses it.
    bool isPausedByMenu;

    // Whether the audio is being paused because the user has gone to something else, which then has
    // to stay in sight.
    bool isPausedToLook;

    // TitleRow or ScriptHeading if that is selected, or null. Nothing is current then.
    Border selectedHeading;
    int currentPosition;

    bool canClose;

    // Runs the tour of the tutorial, and does nothing for any other script.
    readonly TutorialGuide guide;
    readonly PronunciationMarks pronunciationMarks;
    readonly MatchMarks matchMarks;

    // The entries of the script that have a yellow bar, and whether the one before does too.
    Dictionary<ScriptEntry, bool> readyRuns = new();

    // Makes the copy of changes that haven't been saved, a while after the first that isn't in it.
    readonly DispatcherTimer recoveryTimer;

    // For choosing and hearing voices. The client is null if there is no key.
    readonly HttpClient http;
    readonly ApiKey apiKey;
    TaskAgiClient client;
    readonly SpeechCache speeches;
    readonly DialogSampler sampler;
    readonly TakeKeeper takes;
    readonly SamplePlayer player;
    public ScoreWindow MusicScore { get; private set; }
    SynthWindow synthesizing;
    ScriptEntry scoreCue;
    Task<IReadOnlyList<VoiceChoice>> loadingVoices;

    // The samples of voices that have been downloaded, by address, so that they replay at once.
    readonly Dictionary<string, byte[]> voiceSamples = new();

    // The minutes of the TaskAGI plan, for the title bar.
    UsageMeter usage = new();
    Task readingUsage = Task.CompletedTask;

    // How many times the minutes have been asked for.
    int usageReadings;

    // Goes up whenever speech starts or stops, so that some that is still being generated can tell
    // that it isn't wanted any more.
    int playNumber;

    // What was last started with the panel's buttons, as ReadSample gave it, until it stops, or
    // null.
    object playingSample;

    // The voice whose sample is playing, or is being downloaded, as the character has it, or null.
    string playingVoice;

    // While that is a sound with a recipe, the entry that has the recipe, and how it goes through
    // it. Otherwise both are null. The timer has the notes light up.
    (TextEntry Entry, SoundRun Run) playingRecipe;
    readonly DispatcherTimer notesTimer = new() { Interval = TimeSpan.FromMilliseconds(30) };

    // What lights up the notes in the script, whether some are lit in the panel, and the tunes that
    // are playing, by the text that each was read from, and from where in it.
    readonly NoteLights noteLights;
    bool isPanelLit;
    Dictionary<(string Text, int Start), SynthTune> tunes = new();

    // The audio of the whole script, which follows every change to it, what plays it, and what
    // looks at how far that has got.
    readonly LiveMix live;
    readonly MixPlayback playback;
    readonly DispatcherTimer playbackTimer;

    // The entry that playback was last shown to be at, or null.
    ScriptEntry shownEntry;

    // Whether ShowTakes is about to run.
    bool isTakesDue;

    // The takes of the dialog in the panel that have speech, and whether ShowTakes is changing what
    // is chosen, rather than the user.
    IReadOnlyList<int> keptTakes = [];
    bool isShowingTakes;

    // Whether UpdateMix is about to run because something has been decoded, as 1 or 0.
    int isMixDue;

    // Whether the panel is being changed to follow playback, rather than because the user has gone
    // to another entry.
    bool isFollowing;

    // The voices to look up the characters' in. These are the ones known without asking TaskAGI,
    // until it has listed the rest.
    IReadOnlyList<VoiceChoice> voices = VoiceChoice.KnownVoices();

    // The XAML loader needs a constructor without parameters.
    public MainWindow(): this(null, null, null, null, SpeechCache.DefaultFolder) {
    }

    // Requests go through "http" with the TaskAGI key that "apiKey" finds, if there is one.
    // Voices are played with "player" and the whole script with "mixPlayer", and speech is kept in
    // "speechFolder".
    public MainWindow(HttpClient http, ApiKey apiKey, SamplePlayer player, IMixPlayer mixPlayer,
                      string speechFolder) {
        this.http = http;
        this.apiKey = apiKey;
        client = CreateClient();
        speeches = new SpeechCache(client, speechFolder);
        // Those of the examples come with the app.
        synths = new SynthStore(speechFolder, ExampleScript.SpeechIn(ExampleFolder));
        sounds = new SoundCache(store: synths);
        sampler = new DialogSampler(speeches);
        takes = new TakeKeeper(sampler);
        // This can be while a dialog covers the window, which still shows it.
        speeches.Generated += UpdateMixSoon;
        speeches.Requested += () => Dispatcher.UIThread.Post(ReadUsage);
        this.player = player;
        // The score and the dialogs also use this player. Let each finish its own sample.
        if(player is not null) {
            player.Finished += () => {
                if(IsSampleStarted || IsVoicePlaying) StopPlaying();
            };
        }
        live = new LiveMix(speeches, sounds: sounds);
        live.Decoded += UpdateMixSoon;
        live.LimitsFound += () => {
            Dispatcher.UIThread.Post(MarkLimits, DispatcherPriority.Background);
        };
        playback = new MixPlayback(mixPlayer);
        playbackTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        playbackTimer.Tick += (_, _) => FollowMix();
        notesTimer.Tick += (_, _) => ShowNotes();
        recoveryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        recoveryTimer.Tick += (_, _) => KeepChanges();
        AvaloniaXamlLoader.Load(this);
        KeepTipsOffTransport();
        status = this.FindControl<TextBlock>("Status");
        openingBar = this.FindControl<ProgressBar>("OpeningBar");
        scroller = this.FindControl<ScrollViewer>("ScriptScroller");
        missingText = this.FindControl<TextBlock>("MissingText");
        problemsText = this.FindControl<TextBlock>("ProblemsText");
        problemsButton = this.FindControl<Button>("ProblemsButton");
        problemsList = this.FindControl<ItemsControl>("ProblemsList");
        optionsList = this.FindControl<ItemsControl>("OptionsList");
        metadataList = this.FindControl<ItemsControl>("MetadataList");
        voiceOptionsList = this.FindControl<ItemsControl>("VoiceOptionsList");
        soundOptionsList = this.FindControl<ItemsControl>("SoundOptionsList");
        voicesList = this.FindControl<ItemsControl>("VoicesList");
        soundsList = this.FindControl<ItemsControl>("SoundsList");
        pronunciationsList = this.FindControl<ItemsControl>("PronunciationsList");
        entriesList = this.FindControl<ItemsControl>("EntriesList");
        undoItem = this.FindControl<MenuItem>("UndoItem");
        redoItem = this.FindControl<MenuItem>("RedoItem");
        checkpointsItem = this.FindControl<MenuItem>("CheckpointsItem");
        deleteCheckpointItem = this.FindControl<MenuItem>("DeleteCheckpointItem");
        checkpointsSeparator = this.FindControl<Separator>("CheckpointsSeparator");
        restoreItem = this.FindControl<MenuItem>("RestoreItem");
        saveAsDirectoryItem = this.FindControl<MenuItem>("SaveAsDirectoryItem");
        openRecentItem = this.FindControl<MenuItem>("OpenRecentItem");
        saveAsItem = this.FindControl<MenuItem>("SaveAsItem");
        findItem = this.FindControl<MenuItem>("FindItem");
        examplesItem = this.FindControl<MenuItem>("ExamplesItem");
        navigateMenu = this.FindControl<MenuItem>("NavigateMenu");
        showMetadataItem = this.FindControl<MenuItem>("ShowMetadataItem");
        showSoundsItem = this.FindControl<MenuItem>("ShowSoundsItem");
        showPronunciationsItem = this.FindControl<MenuItem>("ShowPronunciationsItem");
        outlineSeparator = this.FindControl<Separator>("OutlineSeparator");
        this.FindControl<MenuItem>("NavigationItem")[!!MenuItem.IsCheckedProperty] =
            this[!!IsNavigationOpenProperty];
        this.FindControl<MenuItem>("BlanksItem")[!!MenuItem.IsCheckedProperty] =
            this[!!IsShowingBlanksProperty];
        this.FindControl<MenuItem>("ProblemsItem")[!!MenuItem.IsCheckedProperty] =
            this[!!AreProblemsOpenProperty];
        sectionBlanks = new() {
            [""]               = this.FindControl<BlankRows>("TitleBlanks"),
            ["Metadata"]       = this.FindControl<BlankRows>("MetadataBlanks"),
            ["Voices"]         = this.FindControl<BlankRows>("VoicesBlanks"),
            ["Sounds"]         = this.FindControl<BlankRows>("SoundsBlanks"),
            ["Pronunciations"] = this.FindControl<BlankRows>("PronunciationsBlanks"),
            ["Script"]         = this.FindControl<BlankRows>("ScriptBlanks"),
        };
        foreach(string section in sectionBlanks.Keys.Where(name => name != "")) {
            var box = this.FindControl<TextBox>($"{section}Heading");
            headings[section] = (this.FindControl<TextBlock>($"{section}Label"), box);
            box.PropertyChanged += (_, e) => {
                if(e.Property == TextBox.TextProperty && box.IsFocused) {
                    Document.SetHeading(section, box.Text);
                }
            };
            box.LostFocus += (_, _) => FinishHeading(section);
            var fold = this.FindControl<Button>($"{section}Fold");
            sections[section] = (this.FindControl<Control>($"{section}Content"), fold,
                                 this.FindControl<TextBlock>($"{section}Count"));
            fold.AddHandler(PointerPressedEvent, (_, _) => {
                focusedBeforeFold = FocusManager.GetFocusedElement();
            }, RoutingStrategies.Tunnel);
        }
        columns = this.FindControl<Grid>("Columns");
        ShowPanelWidth();
        this.FindControl<GridSplitter>("NavigationSplitter").AddHandler(
            PointerPressedEvent, OnDividerPressed, RoutingStrategies.Tunnel);
        this.FindControl<GridSplitter>("PanelSplitter").AddHandler(
            PointerPressedEvent, OnDividerPressed, RoutingStrategies.Tunnel);
        SizeHandle.SetHeights(this, new BoxHeights(null));
        navigationHint = this.FindControl<TextBlock>("NavigationHint");
        outlineList = this.FindControl<ListBox>("OutlineList");
        outlineList.ItemsSource = navigation;
        outlineList.AddHandler(PointerPressedEvent, OnOutlinePressed, RoutingStrategies.Tunnel);
        outlineList.AddHandler(KeyDownEvent, OnOutlineKeyDown, RoutingStrategies.Tunnel);
        findBar = this.FindControl<FindBar>("FindBar");
        findBar.Edited += FindTyped;
        findBar.MoveRequested += FindAnother;
        findBar.ReplaceRequested += ReplaceMatch;
        findBar.ReplaceAllRequested += ReplaceAll;
        findBar.CloseRequested += CloseFind;
        noteLights = this.FindControl<NoteLights>("NoteLights");
        panelFrame = this.FindControl<DockPanel>("PanelFrame");
        panelTitle = this.FindControl<TextBlock>("PanelTitle");
        bookmarkButton = this.FindControl<Button>("BookmarkButton");
        moveUpButton = this.FindControl<Button>("MoveUpButton");
        moveDownButton = this.FindControl<Button>("MoveDownButton");
        deleteButton = this.FindControl<Button>("DeleteButton");
        mixTime = this.FindControl<TextBlock>("MixTime");
        bookmarkPopup = this.FindControl<Popup>("BookmarkPopup");
        playStrip = this.FindControl<ContentControl>("PlayStrip");
        entryPanel = this.FindControl<ContentControl>("EntryPanel");
        scroller.ScrollChanged += (_, e) => {
            if(e.ViewportDelta.X != 0) QueueCommentMeasure();
        };
        entryPanel.AddHandler(SettingRow.ResetEvent, OnResetSetting);
        panelHint = this.FindControl<TextBlock>("PanelHint");
        completionPopup = this.FindControl<Popup>("CompletionPopup");
        completionList = this.FindControl<ListBox>("CompletionList");
        // This is before the list box selects what was pressed, which is the same thing.
        completionList.AddHandler(PointerPressedEvent, OnCompletionPressed,
                                  RoutingStrategies.Tunnel);
        AddHandler(GotFocusEvent, OnAnyGotFocus, RoutingStrategies.Bubble);
        AddHandler(LostFocusEvent, OnAnyLostFocus, RoutingStrategies.Bubble);
        AddHandler(TextBox.TextChangedEvent, OnAnyTextChanged, RoutingStrategies.Bubble);
        // What is typed after going somewhere else is another step to undo.
        AddHandler(PointerPressedEvent, OnAnyPointerPressed, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, OnAnyKeyDown, RoutingStrategies.Tunnel);
        // This is on what is in the window, and not on the window, because the menu has to see the
        // key first. Letting go of Alt would otherwise open it.
        ((Control)Content).AddHandler(KeyDownEvent, OnTrailKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, (_, e) => {
            if(e.Key == heldPlayKey) heldPlayKey = Key.None;
        }, RoutingStrategies.Tunnel);
        AddHandler(TextInputEvent, OnAnyTextInput, RoutingStrategies.Tunnel);
        ((Control)scroller.Content).AddHandler(KeyDownEvent, OnBlankKeyDown,
                                               RoutingStrategies.Tunnel);
        ((Control)scroller.Content).AddHandler(TextInputEvent, OnBlankTextInput,
                                               RoutingStrategies.Tunnel);
        entryMenu = (MenuFlyout)this.FindResource("EntryMenu");
        entryMenu.Opening += (_, _) => ShowEntryCommands(entryMenu.Items);
        entryMenu.Closed += (_, _) => ForgetMenuPause();
        foreach(ItemsControl list in PageLists) {
            list.AddHandler(ContextRequestedEvent, OnEntryMenuRequested, RoutingStrategies.Tunnel);
            list.AddHandler(KeyDownEvent, OnEntryKeyDown, RoutingStrategies.Tunnel);
            list.AddHandler(KeyDownEvent, OnRowKeyDown, RoutingStrategies.Tunnel);
            list.ContainerPrepared += (_, e) => {
                // A row has the focus when its entry is selected without the cursor in its text.
                // Tab goes past it, to the text.
                e.Container.Focusable = true;
                e.Container.ContextFlyout = entryMenu;
                KeyboardNavigation.SetIsTabStop(e.Container, false);
                MarkCurrent(list, e.Container);
                MarkReadiness(list, e.Container);
                MarkBlanks(list, e.Container);
            };
        }
        TitleRow.AddHandler(KeyDownEvent, OnRowKeyDown, RoutingStrategies.Tunnel);
        ScriptHeading.AddHandler(KeyDownEvent, OnRowKeyDown, RoutingStrategies.Tunnel);
        // The arrow keys also work just after one of these buttons was used.
        this.FindControl<Border>("Transport").AddHandler(KeyDownEvent, OnRowKeyDown,
                                                         RoutingStrategies.Tunnel);
        entriesList.ContainerPrepared += (_, e) => {
            MarkGenerated(e.Container);
            MarkPlaying(e.Container);
            MarkOutline(e.Container);
        };
        entriesList.AddHandler(PointerPressedEvent, OnMarginPressed, RoutingStrategies.Tunnel);
        // This is before the next, which makes a cue of a brace.
        foreach(ItemsControl list in PageLists) {
            list.AddHandler(TextInputEvent, OnCommentTextInput, RoutingStrategies.Tunnel);
        }
        entriesList.AddHandler(TextInputEvent, OnEntryTextInput, RoutingStrategies.Tunnel);
        // What a block can start with depends on where the cursor is in it, and the box moves it
        // after these.
        foreach(ItemsControl list in new[] { entriesList, metadataList }) {
            list.AddHandler(KeyUpEvent, (_, _) => ShowCompletions(), handledEventsToo: true);
            list.AddHandler(PointerReleasedEvent, (_, _) => ShowCompletions(),
                            handledEventsToo: true);
        }
        // Moving the cursor scrolls too, so this stops whatever asks for it. Text without the
        // cursor also asks, when it is new or what was selected in it is cleared, and would go to
        // the very edge of the window. Only a match has to be seen while the cursor is elsewhere.
        ((Control)scroller.Content).AddHandler(RequestBringIntoViewEvent, (_, e) => {
            bool isUnwanted =
                e.TargetObject is TextPresenter { DataContext: TextEntry entry } text &&
                text.FindAncestorOfType<TextBox>()?.IsFocused != true && entry != match?.Entry;
            e.Handled |= isUnwanted || IsScrollBarHeld;
        });
        // The list stays where it was opened, so it has to be opened again under its box.
        scroller.ScrollChanged += (_, _) => {
            if(completionPopup.IsOpen) Dispatcher.UIThread.Post(() => ShowCompletions(true));
            FollowOutline();
        };
        (TextEntry Entry, double Top)? kept = null;
        ((ScriptScroller)scroller).WidthChanging += () => kept = FindKept();
        scroller.SizeChanged += (_, e) => {
            if(e.WidthChanged) PutBack(kept);
            KeepCurrentInView(e.PreviousSize.Height);
        };
        // A popup is a window of its own, which would stay in front of other apps.
        Deactivated += (_, _) => {
            completionPopup.IsOpen = false;
            // Another window gets it when the key is let go.
            heldPlayKey = Key.None;
        };
        this.FindControl<Border>("StatusBar").SizeChanged += (_, e) => {
            missingText.MaxWidth = e.NewSize.Width * MostMissingWidth;
        };
        ToolTip.SetServiceEnabled(status, true);
        status.PropertyChanged += (_, e) => {
            if(e.Property == TextBlock.TextProperty) ToolTip.SetTip(status, status.Text);
        };
        // It only says what can't be read in the line.
        status.AddHandler(ToolTip.ToolTipOpeningEvent, (_, e) => e.Cancel = !IsStatusCut);
        OpenPage = page => Launcher.LaunchFileInfoAsync(new FileInfo(page));
        OpenLink = url => Launcher.LaunchUriAsync(new Uri(url));
        StartSetup = StartProcess;
        guide = new TutorialGuide(this);
        pronunciationMarks = new PronunciationMarks(this, () => Document);
        matchMarks = this.FindControl<MatchMarks>("MatchMarks");
        matchMarks.FindRows = () =>
            PageRows.FindShown(scroller, PageLists)
                    .Select(row => (row.DataContext as TextEntry, row))
                    .Prepend((null, TitleRow));
        matchMarks.FindBox = (entry, position) => {
            TextBox box = entry is null ? this.FindControl<TextBox>("TitleBox")
                                        : BoxAt(entry, position);
            return (box, box is null ? 0 : StartOf(box));
        };
        guide.Finished += EndTutorial;
        ShowNewDocument();
        // This gets the voices ready for when they are wanted. If it fails, it is only then that
        // the user needs to know.
        Opened += (_, _) => {
            _ = GetVoicesAsync();
            ReadUsage();
        };
        // The files of the sounds may have changed while another app was used.
        Activated += (_, _) => {
            files.Forget();
            Refresh();
            ShowCompletions();
            Dispatcher.UIThread.Post(() => _ = CheckDiskAsync(), DispatcherPriority.Background);
        };
        // Or while this one was, by something in the background, such as a folder that syncs.
        files.Changed += () => Dispatcher.UIThread.Post(() => {
            RefreshSoon();
            // What another app writes can take it a moment.
            DispatcherTimer.RunOnce(() => {
                if(IsVisible) _ = CheckDiskAsync();
            }, TimeSpan.FromSeconds(1));
        });
        Closed += (_, _) => {
            MusicScore?.Close();
            rows = null;
            StopPlaying();
            live.Dispose();
            DiscardEffects();
            ControlMix(() => playback.Load(null));
            files.Dispose();
            KeepSounds();
            // The app ends after this, and would leave them half done.
            keeping.Wait();
            // By now the changes have been saved, or the user doesn't want them.
            recoveryTimer.Stop();
            Recovery?.Remove();
            KeepNavigation();
            WindowSettings?.WritePanelWidth(
                (int)Math.Round(PanelColumn.Width.Value / TextSizes.Growth));
        };
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
        base.OnPropertyChanged(change);
        // A voice sample or a preview in a different window has its own playback rules.
        if(change.Property == IsSampleLoopingProperty && IsSampleStarted) {
            player.IsLooping = IsSampleLooping;
        }
        // The sample dialog isn't part of the document, so Refresh isn't called for it.
        if(change.Property == SampleDialogProperty) {
            StopChangedSample();
            ShowPlayCost();
        }
        if(change.Property == ChosenTakeProperty && !isShowingTakes) ChooseTake();
        if(change.Property == IsGeneratingProperty || change.Property == IsMixPlayingProperty ||
           change.Property == IsReadOnlyProperty) {
            ShowTakeButtons();
        }
        if(change.Property == IsNavigationOpenProperty) ShowNavigation();
        if(change.Property == IsShowingBlanksProperty) ToggleBlanks();
        if(change.Property == IsReadOnlyProperty) Classes.Set("readonly", IsReadOnly);
        if(change.Property == IsTutorialProperty) Classes.Set("tutorial", IsTutorial);
        if(change.Property == IsMixPlayingProperty || change.Property == IsSamplePlayingProperty ||
           change.Property == IsVoicePlayingProperty) {
            guide.SetPlaying(IsMixPlaying || IsSamplePlaying || IsVoicePlaying,
                scrollsBack: change.Property == IsMixPlayingProperty && !isPausedToLook);
        }
    }

    ItemsControl[] PageLists =>
        [optionsList, metadataList, voiceOptionsList, voicesList, soundOptionsList, soundsList,
         pronunciationsList, entriesList];

    // Shows the page at a path in the user's browser, and returns whether it could. The tests
    // replace it.
    public Func<string, Task<bool>> OpenPage { get; set; }

    // Shows the web page at a URL in the user's browser, and returns whether it could. The tests
    // replace it.
    public Func<string, Task<bool>> OpenLink { get; set; }

    // Looks for a newer release, or null for no checks, as in tests about other things.
    public UpdateCheck Updates { get; set; }

    // Keeps a copy of changes that haven't been saved, or null to keep none, as in tests about
    // other things.
    public RecoveryStore Recovery { get; set; }

    // Remembers how the audio was last exported, or null to forget it when the window closes.
    public ExportSettings ExportSettings { get; set; }

    // Remembers the scripts for File > Open Recent, or null to list none.
    public RecentFiles RecentFiles { get; set; }

    // Remembers the size and place of the window, the sizes of the larger dialogs, the panel, the
    // navigation pane and the boxes for long text, the size of the text, the theme, the sections of
    // each script that are folded, and whether to show the blank lines and the splash screen. With
    // null, each is as it is the first time whenever the window opens, but the window itself has the
    // size in the XAML. This has to be set before the window opens.
    public WindowSettings WindowSettings {
        get => windowSettings;
        set {
            NavigationPane pane = value?.Read() ?? new NavigationPane();
            navigationWidth = pane.Width;
            IsNavigationOpen = pane.IsOpen;
            IsShowingBlanks = value?.ReadShowsBlankLines() == true;
            textSize = value?.ReadTextSize() ?? TextSize.Default;
            TextSizes.Show(textSize);
            ShowTheme(value?.ReadTheme() ?? AppTheme.System);
            ShowTooltips(value?.ReadShowsTooltips() != false);
            windowSettings = value;
            (commentWrapMode, commentWrapCharacters) =
                value?.ReadCommentWrap() ?? (CommentWrapMode.ScriptWidth, 72);
            SizeHandle.SetHeights(this, new BoxHeights(value));
            if(value is null) return;
            panelWidth = value.ReadPanelWidth();
            // The window can be smaller than when the panel got its width, on another screen.
            bool isBack = PlaceKeeper.Follow(this, value.ReadPlace(), value.WritePlace);
            ShowPanelWidth(isBack ? double.PositiveInfinity : Width);
        }
    }

    // How long the splash screen waits for GitHub, so that a bad connection doesn't keep the user
    // from their work.
    public TimeSpan WelcomeCheckLimit { get; set; } = TimeSpan.FromSeconds(5);

    // How long the splash screen says that it checks, at least, unless there is an update to offer,
    // as it would be annoying to have that only flash by.
    public TimeSpan WelcomeCheckTime { get; set; } = TimeSpan.FromSeconds(2);

    // The documents that come with the app.
    static string DocumentsFolder => Path.Combine(AppContext.BaseDirectory, "docs");
    public static string ExampleFolder => ExampleScript.InstalledFolder;

    // Ends once WelcomeAsync has kept the speech of the examples, if it does.
    Task keepingExamples = Task.CompletedTask;

    // How it was last exported from this window, or null if it hasn't been.
    ExportOptions exportOptions;
    TrackOptions trackOptions;

    // How long after a change its copy is made.
    public TimeSpan RecoveryDelay {
        get => recoveryTimer.Interval;
        set => recoveryTimer.Interval = value;
    }

    // Starts the setup at a path to update the app, and returns whether it could. The tests
    // replace it.
    public Func<string, bool> StartSetup { get; set; }

    // Where the setup of a newer version is downloaded to.
    public string UpdateFolder { get; set; } =
        Path.Combine(Path.GetTempPath(), "script2audio-update");

    // Whether this copy was installed by the setup, so that a newer setup can replace it.
    public bool IsInstalled { get; set; } = UpdateCheck.IsInstalled(AppContext.BaseDirectory);

    public ScriptDocument Document { get; private set; }
    public ScriptFiles Files => scriptFiles;

    public VoiceChoice CurrentVoice {
        get => GetValue(CurrentVoiceProperty);
        private set => SetValue(CurrentVoiceProperty, value);
    }

    public string SampleDialog {
        get => GetValue(SampleDialogProperty);
        set => SetValue(SampleDialogProperty, value);
    }

    public bool IsGenerating {
        get => GetValue(IsGeneratingProperty);
        private set => SetValue(IsGeneratingProperty, value);
    }

    public bool IsReadingSound {
        get => GetValue(IsReadingSoundProperty);
        private set => SetValue(IsReadingSoundProperty, value);
    }

    public bool CanPlaySound {
        get => GetValue(CanPlaySoundProperty);
        private set => SetValue(CanPlaySoundProperty, value);
    }

    public string PlaySoundTip {
        get => GetValue(PlaySoundTipProperty);
        private set => SetValue(PlaySoundTipProperty, value);
    }

    public string PlayCost {
        get => GetValue(PlayCostProperty);
        private set => SetValue(PlayCostProperty, value);
    }

    public string PlayCostTip {
        get => GetValue(PlayCostTipProperty);
        private set => SetValue(PlayCostTipProperty, value);
    }

    public bool IsPlayFree {
        get => GetValue(IsPlayFreeProperty);
        private set => SetValue(IsPlayFreeProperty, value);
    }

    public bool IsGenerated {
        get => GetValue(IsGeneratedProperty);
        private set => SetValue(IsGeneratedProperty, value);
    }

    public string TakesNote {
        get => GetValue(TakesNoteProperty);
        private set => SetValue(TakesNoteProperty, value);
    }

    public bool HasTakes {
        get => GetValue(HasTakesProperty);
        private set => SetValue(HasTakesProperty, value);
    }

    public int? ChosenTake {
        get => GetValue(ChosenTakeProperty);
        set => SetValue(ChosenTakeProperty, value);
    }

    public bool CanMakeTake {
        get => GetValue(CanMakeTakeProperty);
        private set => SetValue(CanMakeTakeProperty, value);
    }

    // Whether the take that the dialog uses has speech to delete, and nothing else is going on.
    public bool CanDeleteTake {
        get => GetValue(CanDeleteTakeProperty);
        private set => SetValue(CanDeleteTakeProperty, value);
    }

    // The takes to choose from for the dialog in the panel.
    public ObservableCollection<int> Takes { get; } = [];

    public bool IsSamplePlaying {
        get => GetValue(IsSamplePlayingProperty);
        private set => SetValue(IsSamplePlayingProperty, value);
    }

    public bool IsSampleStarted {
        get => GetValue(IsSampleStartedProperty);
        private set => SetValue(IsSampleStartedProperty, value);
    }

    public bool IsVoicePlaying {
        get => GetValue(IsVoicePlayingProperty);
        private set => SetValue(IsVoicePlayingProperty, value);
    }

    public bool IsLoadingVoice {
        get => GetValue(IsLoadingVoiceProperty);
        private set => SetValue(IsLoadingVoiceProperty, value);
    }

    public bool IsSampleLooping {
        get => GetValue(IsSampleLoopingProperty);
        set => SetValue(IsSampleLoopingProperty, value);
    }

    public bool HasMix {
        get => GetValue(HasMixProperty);
        private set => SetValue(HasMixProperty, value);
    }

    public bool IsShowingBlanks {
        get => GetValue(IsShowingBlanksProperty);
        set => SetValue(IsShowingBlanksProperty, value);
    }

    public bool AreProblemsOpen {
        get => GetValue(AreProblemsOpenProperty);
        set => SetValue(AreProblemsOpenProperty, value);
    }

    public bool IsNavigationOpen {
        get => GetValue(IsNavigationOpenProperty);
        set => SetValue(IsNavigationOpenProperty, value);
    }

    public bool CanInsertSound {
        get => GetValue(CanInsertSoundProperty);
        private set => SetValue(CanInsertSoundProperty, value);
    }

    public bool CanLinkToFile {
        get => GetValue(CanLinkToFileProperty);
        private set => SetValue(CanLinkToFileProperty, value);
    }

    public bool IsReadOnly {
        get => GetValue(IsReadOnlyProperty);
        private set => SetValue(IsReadOnlyProperty, value);
    }

    public bool IsTutorial {
        get => GetValue(IsTutorialProperty);
        private set => SetValue(IsTutorialProperty, value);
    }

    // Why nothing happens when the user tries to change an example.
    string ReadOnlyNote => IsTutorial ? TutorialNote : ExampleNote;

    // Whether some of the script is still being decoded.
    public bool IsPreparing => live.IsPreparing;

    public bool IsMixPlaying {
        get => GetValue(IsMixPlayingProperty);
        private set => SetValue(IsMixPlayingProperty, value);
    }

    public bool IsMixBusy {
        get => GetValue(IsMixBusyProperty);
        private set => SetValue(IsMixBusyProperty, value);
    }

    public bool IsModified => !IsReadOnly && scriptFiles.IsModified(Document);

    // The folder that the paths of sounds are relative to, or null before the first save.
    public string Folder => path is null ? null : Path.GetDirectoryName(path);


    // Files

    void ShowNewDocument() {
        var document = new ScriptDocument { Title = "Untitled" };
        document.Entries.Add(new ScriptEntry(document, document.AddVoice().Name + ": "));
        ShowDocument(document, new ScriptFiles(document), "New script");
    }

    // Keeps the speech that came along with a script, in folders next to it, and returns those.
    Task<IReadOnlyList<string>> AddSpeechBesideAsync(string script) => Task.Run(() => {
        IReadOnlyList<string> folders =
            SpeechCache.FindPortable(Path.GetDirectoryName(Path.GetFullPath(script)));
        foreach(string folder in folders) speeches.Add(folder);
        return folders;
    });

    // Opens a script in place of the current one. Returns false, after telling the user why, if it
    // can't be opened. "kind" is whether it is an example, to look at and not to change.
    public async Task<bool> OpenFileAsync(string newPath, OpenAs kind = OpenAs.Script) {
        bool isTutorial = kind == OpenAs.Tutorial;
        string lastStatus = status.Text;
        string chapter = null;
        try {
            if(ChapterLinks.IsChapterFile(newPath)) {
                chapter = Path.GetFullPath(newPath);
                (newPath, bool hasLink) = ChapterLinks.FindOwner(chapter);
                if(path is not null && ChapterLinks.IsSameFile(newPath, path)) {
                    if(GoToChapterIn(chapter)) return true;
                    // If the script on disk has a link that this one hasn't, it is read again.
                    if(!hasLink) {
                        await OfferToAddAsync(chapter);
                        return true;
                    }
                }
            }
            if(!HasScriptExtension(newPath)) {
                throw new InvalidDataException(
                    $"A script file's name must end in {ScriptParser.FileExtension}, and a " +
                    $"chapter's in {ChapterLinks.FileExtension}.");
            }
            newPath = Path.GetFullPath(newPath);
            // If it can't be read, the last script stays as it is.
            await File.ReadAllBytesAsync(newPath);

            // Reading a long script takes a moment. The last one mustn't look as if it could still
            // be used then, so this hides it, and waits until that can be seen.
            status.Text = DescribeOpening(newPath, isTutorial);
            scroller.Opacity = 0;
            await Dispatcher.UIThread.InvokeAsync(() => {}, DispatcherPriority.Background);
            // Its takes are looked for as soon as it is shown.
            IReadOnlyList<string> beside = await AddSpeechBesideAsync(newPath);
            // An example's speech is kept with the user's own, so that it plays without a key.
            if(kind != OpenAs.Script) {
                await keepingExamples;
                await Task.Run(() => speeches.Add(ExampleScript.SpeechIn(ExampleFolder)));
            }
            (ScriptDocument document, ScriptFiles opened) = ScriptFiles.Open(newPath);
            IReadOnlyList<string> recipes = FindRecipes(document);
            await Task.Run(() => {
                foreach(string folder in beside) synths.Add(folder, recipes);
            });
            IReadOnlyList<VoiceEntry> chosen = VoiceDefaults.Apply(document);
            string message = "Opened " + kind switch {
                OpenAs.Tutorial => "the example tutorial",
                OpenAs.Example  => $"the example {document.CleanTitle}",
                _               => newPath,
            };
            if(chosen.Count > 0) {
                message += ". Default voices were chosen for characters without one: " +
                           string.Join(", ", chosen.Select(v => $"{v.Name} ({v.Voice})"));
            }
            ShowDocument(document, opened, message, kind);
            if(kind == OpenAs.Script) RecentFiles?.Add(newPath);
            scroller.Opacity = 1;
            if(chapter is not null && !GoToChapterIn(chapter)) await OfferToAddAsync(chapter);
            return true;
        } catch(Exception ex) when(IsFileError(ex)) {
            scroller.Opacity = 1;
            status.Text = lastStatus;
            await MessageWindow.ShowErrorAsync(this,
                $"Couldn't open the {(isTutorial ? "example tutorial" : "script")}",
                isTutorial ? null : newPath, ex.Message);
            return false;
        }
    }

    // Selects the chapter that is in the file, whose path is a full one. Returns false if the
    // script that is open has none.
    bool GoToChapterIn(string chapter) {
        OutlineItem item = Document.Outline.FirstOrDefault(
            item => item.Entry is { IsLinked: true } entry &&
                    ChapterLinks.IsSameFile(
                        ChapterLinks.Resolve(Folder, entry.File.Path), chapter));
        if(item is null) return false;
        GoToItem(item);
        return true;
    }

    // Asks whether to add the chapter in the file, whose path is a full one, to the end of the
    // script, which it says it belongs to, but which has no link to it.
    async Task OfferToAddAsync(string chapter) {
        string link = ChapterLinks.Relate(Folder, chapter);
        ChapterText text = await ReadChapterAsync(chapter, link, File.ReadAllBytes);
        if(text is not { Mistake: null }) return;
        string title = text.Title;
        string message = $"{link} says that it is a chapter of this script, but the script has " +
                         "no link to it. It would be added as the last chapter.";
        if(Document.Entries.Any(entry => entry.StartsChapter && entry.Title == title)) {
            message += $"\n\nThere is already a chapter called “{title}”, which may be " +
                       "the same one.";
        }
        if(await MessageWindow.AskAsync(this, "Add this chapter to the script?", message,
                                        ["Add Chapter", "Cancel"]) != "Add Chapter") {
            return;
        }
        LinkToFile(null, link, text);
    }

    // Returns the chapter in the file at "chapter", a full path, which "link" leads to from the
    // script, and which "read" returns the bytes of. Returns null, after telling the user why, if
    // it can't be used, unless that is because it belongs to another script.
    async Task<ChapterText> ReadChapterAsync(string chapter, string link,
                                             Func<string, byte[]> read) {
        ChapterText text = ChapterLinks.Open(path, link, read, new HashSet<string>());
        string mistake = text.Owner is not null ? null
            : text.Mistake ?? (ChapterLinks.HasOtherChapters(text.Lines)
                ? "There is more than one chapter in it, and a file can only have one." : null);
        if(mistake is null) return text;
        await MessageWindow.ShowErrorAsync(this, "This file can't be used", chapter, mistake);
        return null;
    }

    // Puts the chapter, which is in the file that "link" leads to, in place of the empty one that
    // "heading" starts, or at the end of the script if that is null.
    void LinkToFile(ScriptEntry heading, string link, ChapterText chapter) {
        scriptFiles.Accept(chapter.FullPath);
        ScriptEntry added = null;
        history.Do(() => {
            if(heading is null) {
                heading = new ScriptEntry(Document, "## Chapter");
                Document.Entries.Add(heading);
            }
            added = Document.LinkToFile(heading, link, chapter);
            FillIn();
        }, description: $"Link to {link}");
        status.Text = $"Linked to {link}. The script itself isn't saved yet.";
        GoToEntry(added, 0, hasCursor: false);
    }

    // Saves the script with the files of its chapters. Returns false, after telling the user why,
    // if it can't be saved, or if they don't want to write over what another app has changed.
    public async Task<bool> SaveFileAsync(string newPath) {
        if(!await CheckCanSaveAsync()) return false;

        bool isSame = path is not null &&
                      ChapterLinks.IsSameFile(Path.GetFullPath(newPath), Path.GetFullPath(path));
        if(isSame && scriptFiles.FindConflicts(Document) is { Count: > 0 } conflicts) {
            string answer = await MessageWindow.AskAsync(this, "Save over another app's changes?",
                "Another app has changed what you are about to save over:\n\n" +
                string.Join('\n', conflicts), ["Save Anyway", "Cancel"],
                "If you save anyway, those changes are lost.", danger: "Save Anyway");
            if(answer != "Save Anyway") return false;
        }

        IReadOnlyList<string> left = [];
        try {
            if(isSame) {
                left = scriptFiles.Save(Document);
            } else {
                scriptFiles.SaveAs(Document, newPath);
            }
        } catch(Exception ex) when(IsFileError(ex)) {
            await MessageWindow.ShowErrorAsync(this, "Couldn't save the script", newPath,
                                               ex.Message);
            return false;
        }
        string message = $"Saved {newPath}";
        if(left.Count > 0) {
            message += $". Not deleted, as another app has changed or is using it: " +
                       string.Join(", ", left);
        }
        FinishSaving(message, isSame);
        return true;
    }

    // Returns false, after telling the user why, if the script has something in it that can't be
    // saved.
    async Task<bool> CheckCanSaveAsync() {
        FinishEntries();
        List<string> blocking = ScriptDocumentChecker.Check(Document, Folder, files)
            .Where(problem => problem.BlocksSaving).Select(problem => problem.Message).ToList();
        if(blocking.Count == 0) return true;
        await MessageWindow.ShowErrorAsync(this, "The script can't be saved yet",
            "These have to be put right first, because they would be read back as something else:",
            string.Join('\n', blocking));
        return false;
    }

    // Remembers that the document has just been saved as it is. "isSame" is whether that was over
    // the script as it was before, and not as another one.
    void FinishSaving(string message, bool isSame) {
        // It has another path now.
        if(!isSame) KeepFolding();
        IReadOnlyList<string> before = savedRecipes;
        savedRecipes = FindRecipes(Document);
        // A script that was saved as another one still uses its sounds.
        KeepSounds(isSame ? before.Where(old => !savedRecipes.Any(
                                recipe => SynthRecipe.AreSame(old, recipe))).ToList() : []);
        history.Break();
        savedStep = history.Steps[history.Index];
        sampler.KeepStates(Document);
        RecentFiles?.Add(Path.GetFullPath(path));
        status.Text = message;
        Refresh();
        KeepChanges();
    }

    // Returns the recipes of all the sounds of the script.
    static IReadOnlyList<string> FindRecipes(ScriptDocument document) {
        return document.Sounds.Concat(document.InlineSounds).Select(sound => sound.Path)
                       .Where(path => !SoundSampler.IsFile(path)).Distinct().ToList();
    }

    // Has what has been synthesized for the script as it is on disk kept, in the background, so
    // that it is ready the next time. What was only tried out is never kept. "unused" are the
    // recipes that the script has no more.
    void KeepSounds(IReadOnlyList<string> unused = null) {
        IReadOnlyList<string> recipes = savedRecipes;
        keeping = keeping.ContinueWith(_ => {
            synths.Delete(unused ?? []);
            sounds.Keep(recipes);
        }, TaskScheduler.Default);
    }

    // Saves the script in a folder that isn't the one that it is in, under the name that it has,
    // with the files of its chapters, its sounds, its cover and maybe its speech, where "folders"
    // says. The script has to have been saved before. Returns false, after telling the user why, if
    // it can't be done, or if they don't want to replace a script there.
    async Task<bool> SaveInFolderAsync(string newFolder, AssetFolders folders) {
        string newPath = Path.Combine(newFolder, Path.GetFileName(path));
        if(!await CheckCanSaveAsync()) return false;
        if(File.Exists(newPath)) {
            string answer = await MessageWindow.AskAsync(this, "Replace this script?",
                $"{newPath} is there already.", ["Replace", "Cancel"], danger: "Replace");
            if(answer != "Replace") return false;
        }

        IReadOnlyList<string> speech = [];
        if(folders.Speech != "") {
            if(FindAllTakes() is not ScriptTakes takes) return false;
            // What is in the script now is about to be saved.
            IReadOnlyList<string> recipes = FindRecipes(Document);
            speech = await Task.Run(() => {
                sounds.Keep(recipes);
                return speeches.FindPaths(takes.FileNames).Concat(synths.FindPaths(recipes))
                               .ToList();
            });
        }
        var assets = new ScriptAssets(Document, Folder, newFolder, folders, speech);
        status.Text = "Copying the files…";
        // Nothing may change until the copy is saved. Long sounds can take a while.
        var focused = FocusManager?.GetFocusedElement() as Control;
        IsEnabled = false;
        if(historyWindow is not null) historyWindow.IsEnabled = false;
        string problem = null;
        try {
            // An exception that left the task would stop the debugger, even if it is caught here.
            problem = await Task.Run(() => {
                try {
                    assets.Copy();
                    return null;
                } catch(Exception ex) when(IsFileError(ex)) {
                    return ex.Message;
                }
            });
            if(problem is null) {
                // The new paths aren't a step of their own, as undoing them would lead nowhere.
                history.Amend(() => {
                    assets.Apply();
                    try {
                        scriptFiles.SaveAs(Document, newPath, folders.Chapters);
                    } catch {
                        assets.Undo();
                        throw;
                    }
                });
            }
        } catch(Exception ex) when(IsFileError(ex)) {
            problem = ex.Message;
        } finally {
            IsEnabled = true;
            if(historyWindow is not null) historyWindow.IsEnabled = true;
            focused?.Focus();
        }
        if(problem is not null) {
            status.Text = "";
            await MessageWindow.ShowErrorAsync(this, "Couldn't save the script", newPath, problem);
            return false;
        }
        string message = $"Saved {newPath}, with its files";
        if(assets.Missing.Count > 0) {
            message += $". Not copied, as they weren't found: {string.Join(", ", assets.Missing)}";
        }
        FinishSaving(message, isSame: false);
        return true;
    }

    // Shows "document", which is in "newFiles", in place of the one before. "isReload" is whether
    // it is the same one, with whatever isn't saved still in it.
    void ShowDocument(ScriptDocument document, ScriptFiles newFiles, string message,
                      OpenAs kind = OpenAs.Script, bool isReload = false) {
        string newPath = newFiles.ScriptPath;
        bool isReadOnly = kind != OpenAs.Script, isTutorial = kind == OpenAs.Tutorial;
        guide.Start(null);
        (IsReadOnly, IsTutorial) = (isReadOnly, isTutorial);
        if(Document is not null) {
            if(!isReload) DiscardEffects();
            KeepSounds();
            Document.Changed -= RefreshSoon;
            ControlMix(() => playback.Load(null));
        }
        // This is before the history starts, so it isn't a step to undo.
        int moved = isReadOnly ? 0 : takes.Settle(document);
        if(moved > 0) {
            message += $". {moved} dialog{(moved == 1 ? "" : "s")} had a take that isn't on this " +
                       "computer, or has another number now, so the take was changed.";
        }
        Document = document;
        search = new ScriptSearch(document);
        match = null;
        // Nothing can be typed in it in the tutorial, and nothing replaced in an example.
        if(isReadOnly) findBar.IsVisible = false;
        string opened = isTutorial ? TutorialName : Path.GetFileName(newPath);
        history = new ScriptHistory(
            document, newPath is null ? "New script" : $"Opened {opened}");
        history.Changed += ShowHistory;
        trail = new PlaceTrail(document);
        // Nothing can be changed in an example.
        if(!isReadOnly) {
            history.Settling = () => KeepCursor(() => {
                MetadataForm?.Settle();
                takes.Settle(Document);
            });
            history.Restored = () => KeepCursor(() => takes.SettleRestored(Document));
        }
        savedStep = history.Steps[0];
        savedRecipes = FindRecipes(document);
        scriptFiles = newFiles;
        declined.Clear();
        lastTextBox = null;
        ShowInPanel(null);
        deleted.Clear();
        folded.Clear();
        // Long recipes would push the script far down the page.
        folded.UnionWith(document.Sounds.Where(sound => sound.Folded is not null));
        if(!isReload) {
            AreProblemsOpen = false;
            foldedSections.Clear();
            if(!isReadOnly && newPath is not null) {
                foldedSections.UnionWith((WindowSettings?.ReadFoldedSections(newPath) ?? [])
                    .Where(sections.ContainsKey));
            }
        }
        ShowHistory();
        historyWindow?.Follow(history);

        sampler.RestoreStates(document);
        blanks = null;
        ShowBlanks();
        DataContext = document;
        ShowFolding();
        document.Changed += RefreshSoon;
        // The rows take a while, and what is heard first can be prepared during that, so that Play
        // is ready almost as soon as the script can be seen.
        problems = ScriptDocumentChecker.Check(document, Folder, files);
        UpdateMix();
        ShowRows(message);
        Refresh();
        KeepChanges();
        if(isTutorial) guide.Start(document);
    }

    // Has the takes agree with the script as it was saved, if the changes since then are lost.
    void DiscardEffects() {
        if(IsModified) history.DiscardEffects(savedStep);
    }

    // Makes a change that can change the text that the user is typing in, and keeps the cursor
    // where it is in that.
    void KeepCursor(Action change) {
        var box = FocusManager?.GetFocusedElement() as TextBox;
        if(!IsEntryBox(box)) box = null;
        (string before, int position) = (box?.Text ?? "", box?.CaretIndex ?? 0);
        change();
        if(box is null || (box.Text ?? "") == before) return;
        box.CaretIndex = MovePosition(before, box.Text ?? "", position);
    }

    static string DescribeOpening(string path, bool isTutorial) {
        string name = isTutorial ? "the example tutorial"
            : path is null ? "the script" : Path.GetFileName(path);
        return $"Opening {name}…";
    }

    // Shows the entries of a document that has just been opened: enough to fill the window now, and
    // the rest bit by bit. The message becomes the status once they are all there.
    void ShowRows(string message) {
        rows = new RowList<ScriptEntry>(Document.Entries);
        entriesList.ItemsSource = rows;
        scroller.Offset = default;
        // Before the window has been laid out, there is no telling how many fill it.
        do {
            AddRows();
        } while(!rows.IsComplete && rows.Count < 60 &&
                scroller.Extent.Height < scroller.Viewport.Height + 200);

        if(rows.IsComplete) {
            openingBar.IsVisible = false;
            status.Text = message;
            return;
        }
        status.Text = DescribeOpening(path, IsTutorial);
        openingBar.Value = rows.Progress;
        openingBar.IsVisible = true;
        ShowMoreRowsSoon(rows, message);
    }

    // Goes on adding rows, unless another script has been opened by then. What the user does goes
    // first.
    void ShowMoreRowsSoon(RowList<ScriptEntry> added, string message) {
        Dispatcher.UIThread.Post(() => {
            if(added != rows) return;
            var time = Stopwatch.StartNew();
            while(!rows.IsComplete && time.Elapsed < SliceTime) AddRows();
            openingBar.Value = rows.Progress;
            if(!rows.IsComplete) {
                ShowMoreRowsSoon(added, message);
                return;
            }
            openingBar.IsVisible = false;
            // Something else may have happened in the meantime.
            if(status.Text == DescribeOpening(path, IsTutorial)) status.Text = message;
        }, DispatcherPriority.Background);
    }

    void AddRows() {
        rows.Grow(RowsAtOnce);
        scroller.UpdateLayout(); // which is what takes the time
    }

    // Makes the copy of the changes that haven't been saved, to recover if the app stops
    // unexpectedly, or deletes it if there are none. Returns whether it could be made, or null if
    // there are none.
    public bool? KeepChanges() {
        recoveryTimer.Stop();
        if(!IsModified) {
            Recovery?.Remove();
            return null;
        }
        return Recovery?.Keep(path, scriptFiles.Pack(Document)) ?? false;
    }

    // Offers the changes that were left behind when the app last stopped unexpectedly, if there
    // are any, one script at a time until the user recovers one. Returns whether they did. The
    // rest are offered the next time that the app is opened.
    public async Task<bool> OfferRecoveryAsync() {
        if(Recovery is null) return false;
        IReadOnlyList<RecoveryCopy> copies = Recovery.FindLeftBehind();
        try {
            foreach(RecoveryCopy copy in copies) {
                string name = copy.ScriptPath is null
                    ? "a new script" : Path.GetFileName(copy.ScriptPath);
                string answer = await MessageWindow.AskAsync(this, "Recover your changes?",
                    "script2audio closed unexpectedly. Do you want to recover your changes to " +
                    $"{name} from {copy.KeptAt:g}?", ["Recover", "Discard", "Later"],
                    "Discard deletes them for good.", danger: "Discard");
                if(answer == "Discard") RecoveryStore.Discard(copy);
                if(answer == "Recover" && await RecoverAsync(copy)) return true;
            }
            return false;
        } finally {
            foreach(RecoveryCopy copy in copies) copy.Dispose();
        }
    }

    // Opens the copy as changes to its script that haven't been saved, so that the script's own
    // file stays as it is until the user saves it. Returns false, after telling the user why, if it
    // can't be opened.
    async Task<bool> RecoverAsync(RecoveryCopy copy) {
        try {
            (ScriptDocument document, ScriptFiles recovered) =
                ScriptFiles.Recover(copy.ScriptPath, File.ReadAllBytes(copy.File));
            if(copy.ScriptPath is not null) await AddSpeechBesideAsync(copy.ScriptPath);
            ShowDocument(document, recovered, "Recovered your changes, which aren't saved yet");
            savedRecipes = []; // nobody knows which of them are in the file
        } catch(Exception ex) when(IsFileError(ex)) {
            await MessageWindow.ShowErrorAsync(this, "The changes couldn't be recovered",
                                               $"They are in this file:\n{copy.File}", ex.Message);
            return false;
        }
        // This window has a copy of its own by now, unless it couldn't be made.
        if(KeepChanges() != false) RecoveryStore.Discard(copy);
        return true;
    }

    // Asks whether to reload the files of the script that another app has changed, if any. That can
    // wait until the user is here and nothing else is open.
    async Task CheckDiskAsync() {
        if(isCheckingDisk || IsReadOnly || !IsActive || !IsEnabled ||
           OwnedWindows.Any(window => window != historyWindow)) {
            return;
        }
        isCheckingDisk = true;
        try {
            List<ChangedFile> changed = scriptFiles.FindChanged(Document)
                .Where(file => !declined.TryGetValue(file.Path, out byte[] last) ||
                               !last.AsSpan().SequenceEqual(file.Contents)).ToList();
            if(changed.Count == 0) return;
            string text = "Another app has changed what you have open:\n\n" +
                          $"{string.Join('\n', changed.Select(file => file.Name))}\n\n" +
                          "Do you want to reload it? This also starts a new history.";
            string lost = null;
            List<string> edited =
                changed.Where(file => file.IsEdited).Select(file => file.Name).ToList();
            if(edited.Count > 0) {
                lost = "This would lose the changes that you haven't saved in " +
                       $"{string.Join(", ", edited)}.";
            }
            ScriptDocument asked = Document;
            string answer = await MessageWindow.AskAsync(
                this, "The script has changed", text, ["Reload", "Keep Mine"], lost,
                danger: lost is null ? null : "Reload");
            if(Document != asked) return;
            if(answer == "Reload" && await ReloadAsync(changed)) return;
            foreach(ChangedFile file in changed) declined[file.Path] = file.Contents;
        } finally {
            isCheckingDisk = false;
        }
    }

    // Reads the changed files again, and keeps what isn't saved in the others. Returns false if
    // that can't be done, or the user would rather keep what would be lost.
    async Task<bool> ReloadAsync(IReadOnlyList<ChangedFile> changed) {
        try {
            (ScriptDocument document, ScriptFiles next) = scriptFiles.Reload(Document, changed);
            IReadOnlyList<string> dropped = scriptFiles.FindDropped(Document, next);
            if(dropped.Count > 0) {
                string answer = await MessageWindow.AskAsync(this, "Reload without your changes?",
                    "The script doesn't link to these any more, and you have changes in them " +
                    $"that aren't saved:\n\n{string.Join('\n', dropped)}",
                    ["Reload Anyway", "Keep Mine"], "Reloading would lose them.",
                    danger: "Reload Anyway");
                if(answer != "Reload Anyway") return false;
            }
            // This goes to the chapter that was reloaded. If there are several, it is the one that
            // is on the screen or else the first, and if there are none, the user stays in the
            // chapter that is on the screen. The cursor may be somewhere else.
            ScriptEntry top = Document.Entries.LastOrDefault(IsAtTop);
            ScriptEntry shown = top is null ? null : Document.ChapterOf(top);
            string shownPath = shown?.IsLinked == true
                ? ChapterLinks.Resolve(Folder, shown.File.Path) : null;
            List<string> reloaded = changed.Select(file => file.Path)
                .Where(ChapterLinks.IsChapterFile)
                .OrderByDescending(file => shownPath is not null &&
                                           ChapterLinks.IsSameFile(file, shownPath)).ToList();
            int row = Document.Entries.IndexOf(top);
            int chapter = Document.Entries.Where(e => e.StartsChapter).ToList().IndexOf(shown);
            Vector offset = scroller.Offset;
            VoiceDefaults.Apply(document);
            ShowDocument(document, next, "Reloaded what had changed", isReload: true);
            // The script may have no link to it any more.
            if(reloaded.Any(GoToChapterIn)) return true;
            OutlineItem item = chapter < 0
                ? null : Document.Outline.Where(i => i.IsChapter).ElementAtOrDefault(chapter);
            if(item is not null) {
                GoToItem(item);
            } else {
                GrowRowsFrom(row);
                Dispatcher.UIThread.Post(() => scroller.Offset = offset,
                                         DispatcherPriority.Background);
            }
            return true;
        } catch(Exception ex) when(IsFileError(ex)) {
            await MessageWindow.ShowErrorAsync(this, "Couldn't reload the script", null,
                                               ex.Message);
            return false;
        }
    }

    // Has the folders of the script and its chapters watched.
    void WatchFiles() {
        if(path is null) return;
        files.Exists(path);
        foreach(ScriptEntry entry in Document.Entries.Where(entry => entry.IsLinked)) {
            files.Exists(ChapterLinks.Resolve(Folder, entry.File.Path));
        }
    }

    // Calls Refresh once the document has stopped changing. Typing one letter can change several
    // things in it.
    void RefreshSoon() {
        if(isRefreshing) return;
        isRefreshing = true;
        Dispatcher.UIThread.Post(() => {
            isRefreshing = false;
            Refresh();
        });
    }

    void ShowTitle() {
        string name = IsTutorial ? TutorialName
            : path is null ? "Untitled"
            : IsReadOnly ? $"{Path.GetFileName(path)} (read-only)" : Path.GetFileName(path);
        Title = $"{(IsModified ? "*" : "")}{name} - script2audio";
        string minutes = usage.Describe(DateTime.UtcNow, TimeZoneInfo.Local);
        if(minutes is not null) Title += $" - {minutes}";
    }

    // Updates everything that depends on the whole document.
    void Refresh() {
        history.Record();
        FollowMetadata();
        if(IsShowingBlanks) ShowBlanks();
        RefreshCommentEditor();
        restoreItem.IsEnabled = FindDeleted() >= 0;
        ShowTitle();
        saveAsDirectoryItem.IsEnabled = path is not null && !IsReadOnly;
        saveAsItem.IsEnabled = findItem.IsEnabled = !IsTutorial;
        StopChangedSample();

        WatchFiles();
        problems = ScriptDocumentChecker.Check(Document, Folder, files);
        problemsButton.IsVisible = problems.Count > 0;
        problemsText.Text = CountProblems(problems.Count);
        this.FindControl<Control>("NoProblems").IsVisible = problems.Count == 0;
        if(problemsList.ItemsSource is not IEnumerable<DocumentProblem> shown ||
           !shown.SequenceEqual(problems)) {
            problemsList.ItemsSource = problems;
        }
        UpdateMix();
        ShowCurrentVoice();
        ShowCanInsertSound();
        ShowCanLinkToFile();
        ShowGenerated();
        ShowOutline();
        ShowFolding();
        ShowPanelTop();
        ShowMatchCount();
        pronunciationMarks.Update();
        // Starting it again doesn't put it off, so a copy is made while the user goes on typing.
        if(Recovery is not null) recoveryTimer.Start();
    }

    // Lets the user save any changes before they are lost. Returns false if they cancel.
    async Task<bool> ConfirmLosingChangesAsync() {
        if(!IsModified) return true;
        string name = path is null ? "the new script" : Path.GetFileName(path);
        string answer = await MessageWindow.AskAsync(
            this, "Save your changes?", $"You have changes to {name} that aren't saved.",
            ["Save", "Don't Save", "Cancel"], danger: "Don't Save");
        return answer switch {
            "Save"       => await SaveAsync(),
            "Don't Save" => true,
            _            => false,
        };
    }

    Task<bool> SaveAsync() {
        return path is null ? SaveAsAsync() : SaveFileAsync(path);
    }

    async Task<bool> SaveAsAsync() {
        IStorageFile file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions {
            Title                  = "Save Script As",
            SuggestedFileName      = path is null ? "Untitled" : Path.GetFileName(path),
            SuggestedStartLocation = await StartFolderAsync(),
            DefaultExtension       = ScriptParser.FileExtension[1..],
            FileTypeChoices        = [ScriptTypes],
            ShowOverwritePrompt    = true,
        });
        string newPath = file?.TryGetLocalPath();
        if(newPath is null) return false;
        if(!HasScriptExtension(newPath)) {
            // Adding it here could replace a file that the dialog didn't ask about.
            await MessageWindow.TellAsync(this, "Choose another name",
                $"A script file's name must end in {ScriptParser.FileExtension}.");
            return false;
        }
        return IsReadOnly ? await SaveExampleAsync(newPath) : await SaveFileAsync(newPath);
    }

    // Saves the example that is open as a script of the user's own, with its sounds and its cover,
    // and opens that, which can be changed. Its speech is kept already. Returns false, after
    // telling the user why, if it can't be done.
    public async Task<bool> SaveExampleAsync(string newPath) {
        string example = path;
        try {
            await Task.Run(() => ExampleScript.SaveCopy(example, newPath));
        } catch(Exception ex) when(IsFileError(ex)) {
            await MessageWindow.ShowErrorAsync(this, "Couldn't save the script", newPath,
                                               ex.Message);
            return false;
        }
        return await OpenFileAsync(newPath);
    }

    async void OnSaveAsDirectory(object sender, RoutedEventArgs e) {
        var window = new SaveDirectoryWindow(path);
        if(await window.ShowDialog<AssetFolders>(this) is AssetFolders folders) {
            await SaveInFolderAsync(window.Directory, folders);
        }
    }

    async Task OpenAsync() {
        if(!await ConfirmLosingChangesAsync()) return;
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions {
                Title                  = "Open Script",
                SuggestedStartLocation = await StartFolderAsync(),
                FileTypeFilter         = [OpenTypes],
            });
        string newPath = files.FirstOrDefault()?.TryGetLocalPath();
        if(newPath is not null) await OpenFileAsync(newPath);
    }

    // Does what comes first when the app starts, one thing at a time: offers changes to recover,
    // opens the script, whose path is null if none was named, or else shows the splash screen, and
    // looks for a newer version. Without the splash screen, that is in the background.
    // "showsWelcome" shows the splash screen even if the user asked not to see it, to try it out.
    public async Task StartAsync(string scriptPath, bool showsWelcome = false) {
        bool isRecovered = await OfferRecoveryAsync();
        showsWelcome |= WindowSettings?.ReadShowsWelcome() != false;
        if(!isRecovered && scriptPath is null && showsWelcome) {
            await WelcomeAsync();
            return;
        }
        Task checking = CheckForUpdatesQuietlyAsync();
        if(!isRecovered && scriptPath is not null) await OpenFileAsync(scriptPath);
        await checking;
    }

    // Shows the splash screen, which can only be used once a newer version has been looked for and
    // any offer of it answered. Then opens the tutorial if the user wants it.
    async Task WelcomeAsync() {
        var window = new WelcomeWindow();
        // The app may be closed before the check has ended.
        window.Closed += (_, _) => {
            if(window.IsUnwanted) WindowSettings?.HideWelcome();
        };
        Task<bool> answering = window.ShowDialog<bool>(this);
        // The first time, this takes a moment, which the user would otherwise wait for once they
        // open an example.
        keepingExamples = Task.Run(() => speeches.Add(ExampleScript.SpeechIn(ExampleFolder)));
        await CheckForUpdatesQuietlyAsync(window);
        window.IsReady = true;
        if(await answering) await OpenTutorialAsync();
    }

    // Opens the example of the tutorial where it is installed. Returns false if the user cancels
    // it, or, after telling them why, if it can't be opened.
    public Task<bool> OpenTutorialAsync() =>
        OpenExampleAsync(ExampleScript.TutorialIn(ExampleFolder), OpenAs.Tutorial);

    // Opens an example where it is installed, to look at and listen to but not to change. Returns
    // the same.
    public async Task<bool> OpenExampleAsync(string example, OpenAs kind = OpenAs.Example) {
        return await ConfirmLosingChangesAsync() && await OpenFileAsync(example, kind);
    }

    void OnEndTutorial(object sender, RoutedEventArgs e) => EndTutorial();

    // Leaves the tutorial for a new script.
    void EndTutorial() {
        StopPlaying();
        ShowNewDocument();
    }

    // Lists the examples that are installed in Help > Examples.
    void OnHelpMenuOpened(object sender, RoutedEventArgs e) {
        // The submenu's own opening comes here too, and mustn't change what is in it.
        if(e.Source != sender) return;
        examplesItem.Items.Clear();
        foreach(ExampleScript example in ExampleScript.FindAll(ExampleFolder)) {
            var item = new MenuItem { Header = MenuText(example.Title) };
            item.Click += async (_, _) => await OpenExampleAsync(example.FilePath);
            examplesItem.Items.Add(item);
        }
        examplesItem.IsEnabled = examplesItem.Items.Count > 0;
    }

    async Task NewAsync() {
        if(await ConfirmLosingChangesAsync()) ShowNewDocument();
    }

    // Generates the speech that is missing, in a dialog that first says what it will cost.
    async Task GenerateAsync() {
        if(!await FinishScriptAsync()) return;
        var window = new GenerateWindow(ScriptDocumentFile.Write(Document), Folder,
                                        new ScriptConverter(client, speeches), speeches,
                                        usage);
        string result = await window.ShowDialog<string>(this);
        if(result is not null) status.Text = result;

        // Nothing is being typed now, so any speech belongs to its entry, even the current one.
        foreach(ScriptEntry entry in Document.Entries) {
            if(sampler.IsGenerated(entry)) entry.WasGenerated = true;
        }
        Refresh();
    }

    // Gets the script ready to be generated or exported. Returns false, after telling the user why,
    // if there is something that they have to do first.
    async Task<bool> FinishScriptAsync() {
        StopPlaying();
        PauseMix(goToEntry: true);
        FinishEntries();
        Refresh();
        if(problems.Count > 0) {
            AreProblemsOpen = true;
            await MessageWindow.TellAsync(this, "The audio can't be made yet",
                "The problems at the bottom of the window have to be put right first.");
            return false;
        }
        if(path is null && Document.Sounds.Any(s => SoundSampler.IsFile(s.Path) &&
                                                    !Path.IsPathRooted(s.Path.Trim()))) {
            string answer = await MessageWindow.AskAsync(this, "Save the script first?",
                "The script has to be saved first, because its sounds are found from its folder.",
                ["Save", "Cancel"]);
            return answer == "Save" && await SaveAsync();
        }
        return true;
    }

    // Gets the script ready to be exported. Any speech that is missing is generated first, if the
    // user wants it to be. Returns false if the script can't be exported yet.
    async Task<bool> PrepareExportAsync() {
        if(!await FinishScriptAsync()) return false;
        if(!Document.Entries.Any(entry => entry.IsDialog || entry.Cue is not null)) {
            await MessageWindow.TellAsync(this, "Nothing to export", Mixer.NothingToExport);
            return false;
        }
        if(live.NeedsSpeech) await GenerateAsync();
        return !live.NeedsSpeech;
    }

    // Asks what kind of file to make, of the whole script or of each chapter. Returns null if the
    // user cancels that, or generating the speech that it needs.
    async Task<ExportOptions> AskHowToExportAsync(bool isByChapter) {
        if(!await PrepareExportAsync()) return null;
        ExportOptions suggested = exportOptions ?? ExportSettings?.Read() ?? ExportOptions.Default;
        suggested = suggested with {
            Unnamed = Subtitles.SuggestUnnamed(Document, suggested.Unnamed),
        };
        var window = new ExportOptionsWindow(live, suggested, FindTitle(), Document.HasChapters,
                                             isByChapter, Document.FindBookMetadata(Folder),
                                             Folder,
                                             Document.Voices.Select(v => v.Name.Trim()));
        ExportOptions options = await window.ShowDialog<ExportOptions>(this);
        if(options is null) return null;
        exportOptions = options;
        ExportSettings?.Write(options);
        return options;
    }

    // Makes a file of the whole script, of the kind and where the user chooses.
    async Task ExportAsync() {
        if(await AskHowToExportAsync(isByChapter: false) is not ExportOptions options) return;
        IStorageFile file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions {
            Title                  = "Export Audio",
            SuggestedFileName      = path is null ? "Untitled"
                                                  : Path.GetFileNameWithoutExtension(path),
            SuggestedStartLocation = await StartFolderAsync(),
            DefaultExtension       = options.Extension[1..],
            FileTypeChoices        = [new FilePickerFileType("Audio") {
                Patterns = ["*" + options.Extension],
            }],
            ShowOverwritePrompt    = true,
        });
        string audioPath = file?.TryGetLocalPath();
        if(audioPath is not null) await ExportFileAsync(audioPath, options);
    }

    // Makes a file of the whole script. Returns false if the user cancels it, or, after telling
    // them why, if it can't be made.
    public async Task<bool> ExportFileAsync(string audioPath, ExportOptions options) {
        string problem;
        LoudnessPlan plan = null;
        try {
            // Adding the extension here could replace a file that the dialog didn't ask about.
            if(!Path.GetExtension(audioPath).Equals(options.Extension,
                                                    StringComparison.OrdinalIgnoreCase)) {
                throw new IOException($"The audio's name must end in {options.Extension}.");
            }
            ScriptConverter.CheckAudioPath(Document.Sounds.Select(s => (s.Name, s.Path.Trim())),
                                           Folder, audioPath);
            // The dialog that asked where to put the audio only asked about that.
            string subtitlesPath = Subtitles.PathFor(audioPath);
            if(options.Subtitles && File.Exists(subtitlesPath)) {
                string answer = await MessageWindow.AskAsync(this, "Replace the subtitles too?",
                    $"{subtitlesPath} already exists.", ["Replace", "Cancel"], danger: "Replace");
                if(answer != "Replace") return false;
            }
            FileTags tags = MakeTags();
            var window = new ExportWindow(live, "Export Audio", (layout, onProgress, cancel) => {
                Mixer.WriteFile(audioPath, output => {
                    plan = Mixer.Export(layout, options, output, onProgress, cancel, tags);
                    Subtitles.WriteFile(layout, options, audioPath, cancel);
                    cancel.ThrowIfCancellationRequested();
                });
            });
            problem = await window.ShowDialog<string>(this);
        } catch(Exception ex) when(IsFileError(ex)) {
            problem = ex.Message;
        }
        string subtitles = options.Subtitles ? " and its subtitles" : "";
        return await ReportExportAsync(problem, audioPath + subtitles, plan);
    }

    // Returns the title of the script, or the name of its file if it has none.
    string FindTitle() {
        if(Document.CleanTitle != "") return Document.CleanTitle;
        return path is null ? "Untitled" : Path.GetFileNameWithoutExtension(path);
    }

    // Returns what to tag the files with: the title and the metadata that has no mistakes. Throws
    // if the cover can't be read.
    FileTags MakeTags() {
        return FileTags.Create(FindTitle(), Document.FindBookMetadata(Folder), Folder);
    }

    // Says that "exported" was made, or why not, if "problem" isn't empty. It is null if the user
    // cancelled it. "plan" is how loud it is, or null to say nothing about that, and "outside" is
    // about chapters that aren't as loud as they have to be, or null if there are none. Returns
    // whether it was made.
    async Task<bool> ReportExportAsync(string problem, string exported, LoudnessPlan plan = null,
                                       string outside = null) {
        if(problem is null) {
            status.Text = "Exporting the audio was cancelled.";
            return false;
        }
        if(problem != "") {
            await MessageWindow.ShowErrorAsync(this, "Couldn't export the audio", null, problem);
            return false;
        }
        List<string> lines = [$"Exported {exported}"];
        if(plan is not null) lines.Add(plan.Describe());
        if(outside is not null) lines.Add(outside);
        status.Text = string.Join(". ", lines);
        // The user has to see that it isn't what they asked for.
        if(outside is not null || plan is { Target: not null, IsReached: false }) {
            await MessageWindow.TellAsync(this, "The audio is exported",
                                          string.Join("\n\n", lines));
        }
        return true;
    }

    // Makes a file for each chapter, of the kind that the user chooses, in a new folder where they
    // choose.
    async Task ExportChaptersAsync() {
        if(await AskHowToExportAsync(isByChapter: true) is not ExportOptions options) return;
        if(await AskForFolderAsync("Choose Where to Put the Folder of Chapters",
                                   ChapterMixer.FindFolderName) is not string target) return;
        await ExportChaptersToAsync(target, options);
    }

    // Makes a file in "chaptersFolder" for each chapter, as "options" says. Returns false if the
    // user cancels it, or, after telling them why, if they can't be made.
    public async Task<bool> ExportChaptersToAsync(string chaptersFolder, ExportOptions options) {
        LoudnessPlan plan = null;
        FileTags tags;
        try {
            tags = MakeTags();
        } catch(Exception ex) when(IsFileError(ex)) {
            return await ReportExportAsync(ex.Message, chaptersFolder);
        }
        return await ExportFilesToAsync(
            chaptersFolder, "Export Chapters", "chapters",
            layout => ChapterMixer.FindFileNames(layout, options, tags),
            (layout, onProgress, cancel) =>
                plan = ChapterMixer.WriteFiles(layout, options, chaptersFolder, onProgress,
                                               cancel, tags),
            () => plan);
    }

    // Asks where to put a new folder, with "title" as the title of that dialog. "findName" makes
    // its name from that of the script. Returns its path, or null if the user cancels it.
    async Task<string> AskForFolderAsync(string title, Func<string, string> findName) {
        IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(
            new FolderPickerOpenOptions {
                Title                  = title,
                SuggestedStartLocation = await StartFolderAsync(),
            });
        if(folders.FirstOrDefault()?.TryGetLocalPath() is not string parent) return null;
        string name = path is null ? "Untitled" : Path.GetFileNameWithoutExtension(path);
        return Path.Combine(parent, findName(name));
    }

    // Makes a file for each character and sound, as the user chooses, in a new folder where they
    // choose.
    async Task ExportTracksAsync() {
        if(!await PrepareExportAsync()) return;
        var window = new TrackOptionsWindow(
            live, trackOptions ?? ExportSettings?.ReadTracks() ?? new TrackOptions());
        TrackOptions options = await window.ShowDialog<TrackOptions>(this);
        if(options is null) return;
        trackOptions = options;
        ExportSettings?.Write(options);
        if(await AskForFolderAsync("Choose Where to Put the Folder of Tracks",
                                   TrackMixer.FindFolderName) is not string target) return;
        await ExportTracksToAsync(target, options);
    }

    // Makes a file for each character and sound. Returns false if the user cancels it, or, after
    // telling them why, if they can't be made.
    public Task<bool> ExportTracksToAsync(string tracksFolder, TrackOptions options) {
        return ExportFilesToAsync(
            tracksFolder, "Multi-Track Export", "tracks",
            layout => TrackMixer.FindFileNames(layout, options),
            (layout, onProgress, cancel) =>
                TrackMixer.WriteFiles(layout, options, tracksFolder, onProgress, cancel));
    }

    // Makes the files that "findNames" names in "target" with "write", which is as for
    // ExportWindow, as is "title". "kind" is what the user calls the files. "findPlan" returns how
    // loud they are once they are made, or is null if there is nothing to say about that. Returns
    // false if the user cancels it, or, after telling them why, if they can't be made.
    async Task<bool> ExportFilesToAsync(
        string target, string title, string kind, Func<MixLayout, IReadOnlyList<string>> findNames,
        Action<MixLayout, Action<double>, CancellationToken> write,
        Func<LoudnessPlan> findPlan = null) {
        string problem;
        try {
            List<string> paths = live.Mix is null ? [] : findNames(live.Mix.Layout)
                .Select(name => Path.Combine(target, name)).ToList();
            foreach(string file in paths) {
                ScriptConverter.CheckAudioPath(
                    Document.Sounds.Select(s => (s.Name, s.Path.Trim())), Folder, file);
            }
            if(paths.Exists(File.Exists)) {
                string answer = await MessageWindow.AskAsync(this, $"Replace the {kind}?",
                    $"{target} already has {kind} with the same names. Anything else in the " +
                    "folder stays.", ["Replace", "Cancel"], danger: "Replace");
                if(answer != "Replace") return false;
            }
            problem = await new ExportWindow(live, title, write).ShowDialog<string>(this);
        } catch(Exception ex) when(IsFileError(ex)) {
            problem = ex.Message;
        }
        LoudnessPlan plan = findPlan?.Invoke();
        return await ReportExportAsync(problem, target, plan, plan?.DescribeChapters());
    }

    async Task<IStorageFolder> StartFolderAsync() {
        if(IsReadOnly) {
            return await StorageProvider.TryGetWellKnownFolderAsync(WellKnownFolder.Documents);
        }
        return Folder is null ? null : await StorageProvider.TryGetFolderFromPathAsync(Folder);
    }

    static bool HasScriptExtension(string name) {
        return Path.GetExtension(name).Equals(ScriptParser.FileExtension,
                                              StringComparison.OrdinalIgnoreCase);
    }

    static bool IsFileError(Exception ex) {
        return ex is IOException or UnauthorizedAccessException or InvalidDataException;
    }

    // This isn't async, because an error in it would then only be reported after the window had
    // closed, when the copy of the changes has been deleted.
    protected override void OnClosing(WindowClosingEventArgs e) {
        base.OnClosing(e);
        // SaveInFolderAsync is copying files, which would be left half done.
        if(!IsEnabled) e.Cancel = true;
        if(canClose || !IsEnabled || !IsModified) return;

        // The window has to stay open while the question is asked, and is then closed again.
        e.Cancel = true;
        AskAndClose();
    }

    async void AskAndClose() {
        if(!await ConfirmLosingChangesAsync()) return;
        canClose = true;
        Close();
    }

    // Whether this is one of the shortcuts that don't work in an example, as they would change it
    // or save over it. In the tutorial, those for finding something and Save As don't either.
    bool IsChange(KeyEventArgs e) {
        if(!IsTutorial && (e.Key == Key.F3 ||
                           (e.KeyModifiers, e.Key) is
                               (KeyModifiers.Control, Key.F) or
                               (KeyModifiers.Control | KeyModifiers.Shift, Key.S))) {
            return false;
        }
        return e.Key == Key.F3 || IsCommentKey(e) ||
               (e.KeyModifiers & ~KeyModifiers.Shift) == KeyModifiers.Control &&
               e.Key is Key.S or Key.G or Key.Z or Key.Y or Key.H or Key.F or Key.R;
    }

    // Whether this is Ctrl+/, which comments out the current entry, or uncomments it. On many
    // keyboards / needs Shift, and on some the key that has it on others has something else.
    static bool IsCommentKey(KeyEventArgs e) {
        if((e.KeyModifiers & ~KeyModifiers.Shift) != KeyModifiers.Control) return false;
        if(e.KeySymbol == "/" || e.Key == Key.Divide) return true;
        bool isSymbol = !string.IsNullOrEmpty(e.KeySymbol) && !char.IsControl(e.KeySymbol[0]);
        return e.Key == Key.Oem2 && e.KeyModifiers == KeyModifiers.Control && !isSymbol;
    }

    protected override async void OnKeyDown(KeyEventArgs e) {
        // The script is being copied, and the shortcuts would work all the same.
        if(!IsEnabled) {
            e.Handled = true;
            return;
        }
        if(IsReadOnly && IsChange(e)) {
            e.Handled = true;
            status.Text = ReadOnlyNote;
            return;
        }
        if(guide.IsOpen && e.Key == Key.Escape) {
            e.Handled = true;
            guide.Close();
            return;
        }
        if(ChangeTextSize(e)) {
            e.Handled = true;
            return;
        }
        Func<Task> action = (e.KeyModifiers, e.Key) switch {
            (KeyModifiers.Control, Key.N)                      => NewAsync,
            (KeyModifiers.Control, Key.O)                      => OpenAsync,
            (KeyModifiers.Control, Key.S)                      => SaveAsync,
            (KeyModifiers.Control | KeyModifiers.Shift, Key.S) => SaveAsAsync,
            (KeyModifiers.Control, Key.G)                      => GenerateAsync,
            (KeyModifiers.Control, Key.E)                      => ExportAsync,
            (KeyModifiers.Control | KeyModifiers.Shift, Key.E) => ExportTracksAsync,
            (KeyModifiers.Control, Key.Z)                      => Run(Undo),
            (KeyModifiers.Control, Key.Y)                      => Run(Redo),
            (KeyModifiers.Control | KeyModifiers.Shift, Key.Z) => Run(Redo),
            (KeyModifiers.Control, Key.H)                      => Run(OpenHistory),
            (KeyModifiers.Control, Key.F)                      => Run(() => OpenFind(false)),
            (KeyModifiers.Control, Key.R)                      => Run(() => OpenFind(true)),
            (KeyModifiers.None, Key.F3)                        => Run(() => FindAnother(true)),
            (KeyModifiers.Shift, Key.F3)                       => Run(() => FindAnother(false)),
            (KeyModifiers.None, Key.Escape) when findBar.IsVisible => Run(CloseFind),
            (KeyModifiers.Control | KeyModifiers.Shift, Key.O) =>
                Run(() => IsNavigationOpen = !IsNavigationOpen),
            (KeyModifiers.Alt, Key.Left)                       => Run(GoBack),
            (KeyModifiers.Alt, Key.Right)                      => Run(GoForward),
            (KeyModifiers.Alt, Key.Up)                         => Run(() => MoveByKey(-1)),
            (KeyModifiers.Alt, Key.Down)                       => Run(() => MoveByKey(1)),
            (KeyModifiers.None or KeyModifiers.Shift, Key.F5)  => Run(() => PlayByKey(e)),
            _ when IsCommentKey(e)                             => Run(ToggleComment),
            _                                                  => null,
        };
        e.Handled = action is not null;
        base.OnKeyDown(e);
        if(action is not null) await action();

        static Func<Task> Run(Action action) => () => {
            action();
            return Task.CompletedTask;
        };
    }

    // Does what one of the two Play buttons does. A key that is held down is sent again and again,
    // which would pause what it has just started.
    void PlayByKey(KeyEventArgs e) {
        if(heldPlayKey == e.Key) return;
        heldPlayKey = e.Key;
        if(e.KeyModifiers == KeyModifiers.Shift) {
            PlayMix();
        } else {
            _ = PlayEntryAsync();
        }
    }

    void MoveByKey(int distance) {
        if(IsReadOnly) {
            status.Text = ReadOnlyNote;
        } else {
            MoveCurrent(distance);
        }
    }

    async void OnNew(object sender, RoutedEventArgs e) => await NewAsync();

    async void OnOpen(object sender, RoutedEventArgs e) => await OpenAsync();

    async void OnFileMenuOpened(object sender, RoutedEventArgs e) {
        // The submenu's own opening comes here too, and mustn't change what is in it.
        if(e.Source == sender) await ShowRecentAsync();
    }

    // Lists the scripts that were open last in File > Open Recent, apart from the one that is open
    // and any that aren't there now.
    async Task ShowRecentAsync() {
        openRecentItem.IsEnabled = false;
        if(RecentFiles is null) return;
        IReadOnlyList<string> found = await RecentFiles.FindAsync(RecentSearchLimit);
        openRecentItem.Items.Clear();
        foreach(string recent in found) {
            if(path is not null && ChapterLinks.IsSameFile(recent, path)) continue;
            // The number is the key for the item, which is 0 for the tenth.
            int number = openRecentItem.Items.Count + 1;
            var item = new MenuItem {
                Header = $"{(number < 10 ? $"_{number}" : "1_0")}  " +
                         $"{MenuText(Path.GetFileName(recent))}  –  " +
                         MenuText(ShortenFolder(Path.GetDirectoryName(recent))),
            };
            ToolTip.SetTip(item, recent);
            item.Click += async (_, _) => await OpenRecentAsync(recent);
            openRecentItem.Items.Add(item);
        }
        openRecentItem.IsEnabled = openRecentItem.Items.Count > 0;
    }

    // Returns as much of the end of the folder's path as fits in a menu, as that says more than its
    // start.
    static string ShortenFolder(string folder) {
        if(folder.Length <= LongestMenuText) return folder;
        string end = folder[^(LongestMenuText - 1)..];
        int slash = end.IndexOf(Path.DirectorySeparatorChar);
        return "…" + (slash >= 0 ? end[slash..] : end);
    }

    async Task OpenRecentAsync(string recent) {
        if(await ConfirmLosingChangesAsync()) await OpenFileAsync(recent);
    }

    async void OnSave(object sender, RoutedEventArgs e) => await SaveAsync();

    async void OnSaveAs(object sender, RoutedEventArgs e) => await SaveAsAsync();

    async void OnGenerate(object sender, RoutedEventArgs e) => await GenerateAsync();

    async void OnExport(object sender, RoutedEventArgs e) => await ExportAsync();

    async void OnExportChapters(object sender, RoutedEventArgs e) => await ExportChaptersAsync();

    async void OnExportTracks(object sender, RoutedEventArgs e) => await ExportTracksAsync();

    void OnExit(object sender, RoutedEventArgs e) => Close();


    // The Edit menu

    void OnAnyGotFocus(object sender, RoutedEventArgs e) {
        if(e.Source is not Control control) return;
        bool isInFindBar = findBar.IsVisualAncestorOf(control);
        if(match is not null && !isInFindBar && control is not MenuItem &&
           control != BoxOf(match)) {
            ForgetMatch();
        }
        if(control.FindAncestorOfType<TextBox>(includeSelf: true) is TextBox box) {
            if(box != lastTextBox) lastTextBox?.ClearSelection();
            lastTextBox = box;
            lastBlank = null;
            if(IsEntryBox(box)) {
                ShowInPanel((TextEntry)box.DataContext);
                FollowCommentAt((TextEntry)box.DataContext, CaretOf(box));
                box.PropertyChanged -= OnEntryBoxChanged;
                box.PropertyChanged += OnEntryBoxChanged;
            } else if(box.DataContext is MetadataField field) {
                ShowInPanel(field.Entry);
            }
        } else if(IsRow(control)) {
            // The Edit menu works on the text of the entry that is selected.
            TextBox text = BoxAt((TextEntry)control.DataContext, 0);
            if(text != lastTextBox) lastTextBox?.ClearSelection();
            lastTextBox = text;
            ShowInPanel((TextEntry)control.DataContext);
        } else if(control == TitleRow || control == ScriptHeading) {
            lastTextBox?.ClearSelection();
            lastTextBox = control == TitleRow ? this.FindControl<TextBox>("TitleBox") : null;
            SelectHeading((Border)control);
        } else if(control is BlankRows line) {
            lastTextBox?.ClearSelection();
            lastTextBox = null;
            ShowInPanel(null);
            lastBlank = line;
        }
        ShowCanInsertSound();
        ShowCanLinkToFile();
        // Leaving the text that has the match took the selection away.
        if(isInFindBar && match is not null) SelectMatch();
        // This is once the cursor has been put where it goes.
        Dispatcher.UIThread.Post(() => ShowCompletions());

        if(control is not MenuItem) {
            ForgetMenuPause();
        } else if(IsMixPlaying) {
            isPausedByMenu = true;
        }
        // Playback would take the focus away from these when it gets to the next entry.
        if(panelFrame.IsVisualAncestorOf(control) || control is MenuItem || isInFindBar ||
           control == TitleRow || control == ScriptHeading || control is BlankRows ||
           control == this.FindControl<TextBox>("TitleBox")) {
            PauseMix(goToEntry: false);
        }
    }

    void OnMenuClosed(object sender, RoutedEventArgs e) => ForgetMenuPause();

    void OnEditMenuOpened(object sender, RoutedEventArgs e) => ShowEntryCommands(sender, e);

    void OnAudioMenuOpened(object sender, RoutedEventArgs e) => ShowEntryCommands(sender, e);

    void ShowEntryCommands(object sender, RoutedEventArgs e) {
        // The submenu's own opening comes here too.
        if(e.Source == sender) ShowEntryCommands(((MenuItem)sender).Items);
    }

    // Says in a menu what its commands for the current entry do now, and dims those that can't do
    // anything.
    void ShowEntryCommands(IEnumerable<object> items) {
        bool isEntry = current is not null && Document.ListOf(current).Contains(current);
        foreach(MenuItem item in items.OfType<MenuItem>()) {
            bool? canDo = item.Tag switch {
                "Cut"          => !IsReadOnly && lastTextBox?.CanCut == true,
                "Copy"         => lastTextBox?.CanCopy == true,
                "Paste"        => !IsReadOnly && lastTextBox?.CanPaste == true,
                "PlayEntry"    => CanPlayEntry,
                "PlayScript"   => HasMix,
                "PlayFromHere" => HasMix && current is ScriptEntry,
                "NewTake"      => SelectedComment is null && CanMakeTake,
                "Append"       => !IsReadOnly,
                "Bookmark"     => !IsReadOnly && current is ScriptEntry { CanMark: true },
                "Comment"      => !IsReadOnly && isEntry &&
                                  (SelectedComment is null || current.IsComment),
                "WrapComments" => !IsReadOnly && HasLineComments(),
                "MoveUp"       => CanMoveCurrent(-1),
                "MoveDown"     => CanMoveCurrent(1),
                "Delete"       => CanDeleteCurrent,
                _              => null,
            };
            if(canDo is bool can) item.IsEnabled = can;
            if(item.Tag is "PlayEntry") {
                item.Header = IsSamplePlaying ? "Pause _Entry" : "Play _Entry";
            } else if(item.Tag is "PlayScript") {
                // Opening the menu pauses it, but only once one of its items has the focus.
                item.Header = IsMixPlaying || isPausedByMenu ? "Pause _Script" : "Play _Script";
            } else if(item.Tag is "Comment") {
                item.Header = SelectedComment is not null || current?.IsComment == true
                    ? "Unco_mment" : "Co_mment Out";
                ShowCommentKey(item);
            } else if(item.Tag is "Delete") {
                item.Header = SelectedComment is not null ? "De_lete Comment" : "De_lete Entry";
            }
        }
    }

    // Shows the shortcut of the item, once that has its parts. Avalonia writes Key.OemQuestion by
    // its name.
    static void ShowCommentKey(MenuItem item) {
        item.InputGesture ??= new KeyGesture(Key.OemQuestion, KeyModifiers.Control);
        Dispatcher.UIThread.Post(() => {
            string name = item.InputGesture.ToString("p", null);
            foreach(TextBlock text in item.GetVisualDescendants().OfType<TextBlock>()) {
                if(text.Text == name) text.Text = CommentKey;
            }
        }, DispatcherPriority.Loaded);
    }

    // Goes to the entry that its menu is about to open for, as a click there does, but leaves what
    // is selected in its text. Nothing scrolls, as the pointer is there.
    void OnEntryMenuRequested(object sender, ContextRequestedEventArgs e) {
        var source = e.Source as Visual;
        Control row = source?.GetSelfAndVisualAncestors().OfType<Control>().FirstOrDefault(IsRow);
        if(row is null || source is BlankRows) {
            e.Handled = true;
            return;
        }
        completionPopup.IsOpen = false;
        TextBox box = source.FindAncestorOfType<TextBox>(includeSelf: true);
        if(IsEntryBox(box) && !IsTutorial) {
            if(!box.IsFocused) box.Focus();
        } else if(row.DataContext != current) {
            row.Focus();
        }
    }

    // These are once the menu has given the focus back, or that would pause what they start.
    void OnMenuPlayEntry(object sender, RoutedEventArgs e) {
        Dispatcher.UIThread.Post(() => _ = PlayEntryAsync(), DispatcherPriority.Background);
    }

    void OnMenuPlayScript(object sender, RoutedEventArgs e) {
        // Then it was playing until the menu was opened, and this is Pause.
        if(isPausedByMenu) return;
        Dispatcher.UIThread.Post(PlayMix, DispatcherPriority.Background);
    }

    void OnMenuPlayFromHere(object sender, RoutedEventArgs e) {
        Dispatcher.UIThread.Post(() => {
            if(!IsMixPlaying) PlayMix();
        }, DispatcherPriority.Background);
    }

    void OnMenuBookmark(object sender, RoutedEventArgs e) {
        Dispatcher.UIThread.Post(() => OnBookmark(sender, e), DispatcherPriority.Background);
    }

    // The shortcut of Edit > Comment Out, as the menu shows it.
    internal const string CommentKey = "Ctrl+/";

    void OnToggleComment(object sender, RoutedEventArgs e) => ToggleComment();

    // Makes the current entry a comment, or what it was before if it is one, as one step to undo.
    // A character or a sound that the script uses can't be, as the script would lose its name.
    void ToggleComment() {
        if(IsReadOnly || current is null || !Document.ListOf(current).Contains(current)) return;
        if(SelectedComment is not null && !current.IsComment) {
            status.Text = "This comment is part of an entry. Only one in a row of its own can be " +
                          "uncommented.";
            return;
        }
        if(!current.IsComment && Document.IsUsed(current)) {
            string name = current is VoiceEntry voice ? voice.Name : ((SoundEntry)current).Name;
            status.Text = $"'{name}' can't be commented out, because the script uses it.";
            return;
        }
        TextEntry entry = current;
        IReadOnlyList<TextEntry> became = [];
        CommentPanel panel = CurrentComment();
        bool uncommenting = entry.IsComment;
        history.Do(() => became = uncommenting && panel is not null
            ? Document.Uncomment(entry, panel.Comment) : Document.ToggleComment(entry));
        // The panel changes to suit what the entry is now.
        ShowInPanel(null);
        status.Text = uncommenting ? "Uncommented."
            : ScriptComments.IsLineComment(entry.Text)
            ? "Commented out with // because a line ends in */. Wrap All Comments can change it."
            : "Commented out. It isn't spoken or sent to TaskAGI. Ctrl+/ uncomments it.";
        GoToEntry(became[0], became[0].ContentStart, hasCursor: false);
    }

    // This is once whatever was chosen in the menu has been told.
    void ForgetMenuPause() => Dispatcher.UIThread.Post(() => isPausedByMenu = false);

    void OnUndo(object sender, RoutedEventArgs e) => Undo();

    void OnRedo(object sender, RoutedEventArgs e) => Redo();

    void OnHistory(object sender, RoutedEventArgs e) => OpenHistory();

    void OnCut(object sender, RoutedEventArgs e) => EditText(box => box.Cut());

    void OnCopy(object sender, RoutedEventArgs e) => EditText(box => box.Copy());

    void OnPaste(object sender, RoutedEventArgs e) {
        if(lastBlank is not null) {
            _ = PasteInBlankAsync(lastBlank);
        } else {
            EditText(box => box.Paste());
        }
    }

    void OnSelectAll(object sender, RoutedEventArgs e) => EditText(box => box.SelectAll());

    void EditText(Action<TextBox> action) {
        // The last box may have gone, with its entry.
        if(lastTextBox?.IsAttachedToVisualTree() != true) return;
        lastTextBox.Focus();
        action(lastTextBox);
    }

    void OnRestoreEntry(object sender, RoutedEventArgs e) {
        int last = FindDeleted();
        if(last < 0) return;
        (IReadOnlyList<TextEntry> entries, int index, DeletedSound sound) = deleted[last];
        if(sound is not null) {
            history.Do(() => {
                Document.RestoreSound(sound);
                GoToEntry(sound.Sound, sound.Sound.Text.Length);
                FillIn();
            }, description: $"Restore the sound '{sound.Sound.Name}' and its cues");
            return;
        }
        IList list = Document.ListOf(entries[0]);
        index = Math.Min(index, list.Count);
        if(entries[0] is ScriptEntry { HasFile: true }) {
            // It mustn't divide another chapter, or it would get the rest of that.
            while(index < list.Count && !Document.Entries[index].StartsChapter) index++;
        }
        history.Do(() => {
            foreach(TextEntry entry in entries.Where(entry => !list.Contains(entry))) {
                // What it names may have been renamed or deleted since.
                entry.UpdateText();
                list.Insert(index++, entry);
            }
            GoToEntry(entries[0], entries[0].Text.Length);
            FillIn();
        });
    }

    // Returns which of the deleted entries was the last, leaving out those that are back in the
    // document, or -1 if there are none.
    int FindDeleted() {
        return deleted.FindLastIndex(
            item => !Document.ListOf(item.Entries[0]).Contains(item.Entries[0]));
    }


    // Find and replace

    void OnFind(object sender, RoutedEventArgs e) => OpenFind(false);

    void OnReplace(object sender, RoutedEventArgs e) => OpenFind(true);

    // Opens the bar, with what is needed to replace text if "replaces" is true. Text that is
    // selected in the script is what to find.
    void OpenFind(bool replaces) {
        TextBox box = lastTextBox;
        bool isInScript = !findBar.IsKeyboardFocusWithin && box?.IsAttachedToVisualTree() == true &&
                          (IsEntryBox(box) || box.Name == "TitleBox");
        string selected = isInScript ? box.SelectedText ?? "" : "";
        if(box?.DataContext is ScriptEntry { IsDialog: true }) {
            selected = ScriptSearch.JoinLines(selected);
        }
        if(selected == "" || selected.Contains('\n')) {
            findBar.Open(replaces, null);
            ShowMatchCount();
            return;
        }
        // The title has the whole document as its DataContext.
        var entry = box.DataContext as TextEntry;
        int start = StartOf(box) + Math.Min(box.SelectionStart, box.SelectionEnd);
        findBar.Open(replaces, selected);
        GoToMatch(search.FindNext(findBar.Options, entry, start));
    }

    // Closes the bar. If the cursor was in it, it goes to the match, or back to where it was.
    void CloseFind() {
        bool hadFocus = findBar.IsKeyboardFocusWithin;
        SearchMatch last = match;
        findBar.IsVisible = false;
        matchMarks.Show(null, null);
        if(!hadFocus) return;
        if(last is not null) {
            GoToMatch(last);
        } else if(current is not null) {
            GoToEntry(current, Math.Min(currentPosition, current.Text.Length),
                      hasCursor: !IsHidden(current, currentPosition));
        } else {
            (selectedHeading ?? TitleRow).Focus();
        }
    }

    // Finds what has been typed so far, starting with the match that there was for less of it.
    void FindTyped() {
        (TextEntry entry, int position) = SearchPlace(isForward: false);
        GoToMatch(search.FindNext(findBar.Options, entry, position));
    }

    void FindAnother(bool isForward) {
        if(findBar.Options.Text == "") {
            OpenFind(false);
            return;
        }
        (TextEntry entry, int position) = SearchPlace(isForward);
        GoToMatch(isForward ? search.FindNext(findBar.Options, entry, position)
                            : search.FindPrevious(findBar.Options, entry, position));
        if(match is null) status.Text = $"'{findBar.Options.Text}' wasn't found.";
    }

    // Returns where to search from: the match, or else the cursor or what is selected. Entry is
    // null for the title. Going forward starts at the end of it, and going back at the start.
    (TextEntry Entry, int Position) SearchPlace(bool isForward) {
        if(IsAtMatch) return (match.Entry, isForward ? match.End : match.Start);
        if(FocusManager.GetFocusedElement() is TextBox box && IsEntryBox(box)) {
            return ((TextEntry)box.DataContext, StartOf(box) +
                    (isForward ? Math.Max(box.SelectionStart, box.SelectionEnd)
                               : Math.Min(box.SelectionStart, box.SelectionEnd)));
        }
        if(current is not null) return (current, currentPosition);
        return selectedHeading == ScriptHeading ? (Document.Entries.FirstOrDefault(), 0)
                                                : (null, 0);
    }

    // Whether the match is still what the user is at. The cursor can have been moved in its text.
    bool IsAtMatch => match is not null &&
        (BoxOf(match) is not { IsFocused: true } box ||
         (Math.Min(box.SelectionStart, box.SelectionEnd),
          Math.Max(box.SelectionStart, box.SelectionEnd)) == RangeIn(box, match.Start, match.End));

    // Returns the box that the match is in, or null if it hasn't been made yet.
    TextBox BoxOf(SearchMatch found) {
        if(found.Entry is null) return this.FindControl<TextBox>("TitleBox");
        return BoxAt(found.Entry, found.Start);
    }

    // Shows the match, which is null if there is none. The cursor stays in the bar if it is there.
    void GoToMatch(SearchMatch found) {
        ForgetMatch();
        match = found;
        ShowMatchCount();
        if(match is null) return;
        bool canFocus = !findBar.IsKeyboardFocusWithin;
        if(match.Entry is not null) {
            // The comment and the name can be seen anyway.
            if(match.Entry is SoundEntry { Folded: FoldedSound seen } &&
               !seen.Shows(match.Start, match.Length)) {
                Unfold(match.Entry);
            }
            Pass(() => GoToEntry(match.Entry, match.End, match.Length, canFocus));
            MarkMatch(match);
            return;
        }
        Pass(() => SelectHeading(TitleRow));
        TitleRow.BringIntoView();
        if(canFocus) BoxOf(match).Focus();
        SelectMatch();
    }

    // Selects the match in its box, once whatever is happening to the focus is over.
    void SelectMatch() {
        SearchMatch shown = match;
        Dispatcher.UIThread.Post(() => {
            if(shown != match || BoxOf(shown) is not TextBox box) return;
            (int start, int end) = RangeIn(box, shown.Start, shown.End);
            box.CaretIndex = end;
            box.SelectionStart = start;
            box.SelectionEnd = end;
        }, DispatcherPriority.Loaded);
    }

    // Takes the selection off the match, if there is one. Searching goes on from where it started.
    void ForgetMatch() {
        if(match is null) return;
        SearchMatch last = match;
        match = null;
        if(BoxOf(last) is { IsFocused: false } box) box.ClearSelection();
        if(last.Entry is not null && last.Entry == current) currentPosition = last.Start;
        MarkMatch(last);
        ShowMatchCount();
    }

    // Shows or hides the number over the heading that the match is in, if it is in one.
    void MarkMatch(SearchMatch changed) {
        if(changed.Entry is ScriptEntry entry && RowOf(entry) is Control row) MarkOutline(row);
    }

    // Shows how many matches there are, while the bar is open. A change to the script can take
    // away the one that it was at.
    void ShowMatchCount() {
        if(!findBar.IsVisible) return;
        List<SearchMatch> matches = search.FindAll(findBar.Options);
        if(match is not null && !matches.Contains(match)) {
            ForgetMatch();
            return;
        }
        matchMarks.Show(matches, match);
        findBar.ShowCount(match is null ? 0 : matches.IndexOf(match) + 1, matches.Count);
    }

    // Replaces the match and goes to the next one, or only goes to one if the user isn't at any.
    void ReplaceMatch() {
        if(!IsAtMatch || !search.FindAll(findBar.Options).Contains(match)) {
            FindAnother(true);
            return;
        }
        SearchMatch replaced = match;
        string replacement = findBar.Replacement;
        ForgetMatch();
        history.Do(() => {
            search.Replace(replaced, replacement);
            FillIn();
        });
        GoToMatch(search.FindNext(findBar.Options, replaced.Entry,
                                  replaced.Start + replacement.Length));
    }

    void ReplaceAll() {
        SearchOptions options = findBar.Options;
        if(options.Text == "") return;
        ForgetMatch();
        string message = "";
        history.Do(() => {
            int count = search.ReplaceAll(options, findBar.Replacement);
            message = count == 0 ? $"'{options.Text}' wasn't found."
                : $"Replaced {count} {(count == 1 ? "match" : "matches")}.";
            status.Text = message;
            FillIn();
        }, description: ScriptSearch.Describe(options.Text, findBar.Replacement));
        // That may have something to say about new characters and sounds.
        if(status.Text != message) status.Text = $"{message} {status.Text}";
        ShowMatchCount();
    }


    // Undo, redo and the history

    void Undo() {
        // This has to come first, as it can add a step.
        history.Break();
        GoToStep(history.Index - 1);
    }

    void Redo() {
        history.Break();
        GoToStep(history.Index + 1);
    }

    void OpenHistory() {
        if(historyWindow is null) {
            historyWindow = new HistoryWindow();
            historyWindow.StepChosen += GoToStep;
            historyWindow.Closed += (_, _) => historyWindow = null;
            historyWindow.Follow(history);
            DialogSizes.Remember(historyWindow, WindowSettings);
            historyWindow.Show(this);
        } else {
            historyWindow.Activate();
        }
    }

    // Makes the document what it was after that step of the history, and goes to what that changed.
    void GoToStep(int index) => Pass(() => MakeStep(index));

    void MakeStep(int index) {
        // The history's window can still be used while a dialog is open, which may be about the
        // document as it is.
        if(OwnedWindows.Any(window => window != historyWindow)) return;
        PauseMix(goToEntry: false);
        string undone = history.Steps[history.Index].Description;
        int distance = index - history.Index;
        HistoryPlace place;
        bool wasThere = current is MetadataEntry line && Document.Metadata.Contains(line);
        try {
            place = history.GoTo(index);
        } catch(Exception ex) when(IsFileError(ex)) {
            if(current is not null && !Document.ListOf(current).Contains(current)) {
                ShowInPanel(null);
            }
            SelectInPanel();
            status.Text = $"Couldn't {(distance < 0 ? "undo" : "redo")} it. {ex.Message}";
            return;
        }
        if(place is null) return;
        // Deleting a take can leave the script the same.
        RefreshSoon();
        status.Text = distance == -1 ? $"Undone: {undone}"
            : distance == 1 ? $"Redone: {history.Steps[index].Description}"
            : $"Went {(distance < 0 ? "back" : "forward")} to: {history.Steps[index].Description}";

        if(StayInMetadata(place, wasThere)) return;
        if(current is not null && !Document.ListOf(current).Contains(current)) ShowInPanel(null);
        RefreshCommentEditor(resetText: true);
        SelectInPanel();
        currentText = originalText = current?.Text ?? "";

        // Someone who is using the panel, the history or find and replace stays there.
        bool canFocus = historyWindow?.IsActive != true && !findBar.IsKeyboardFocusWithin &&
                        !bookmarkPopup.IsOpen &&
                        !(place.Entry == current && panelFrame.IsKeyboardFocusWithin);
        if(place.Entry is not null) {
            // The panel shows a change to a recipe that is hidden.
            GoToEntry(place.Entry, place.Position, canFocus: canFocus,
                      hasCursor: !IsHidden(place.Entry, place.Position));
        } else if(canFocus) {
            TextBox titleBox = this.FindControl<TextBox>("TitleBox");
            titleBox.Focus();
            titleBox.CaretIndex = place.Position;
        }
    }

    async void OnAddCheckpoint(object sender, RoutedEventArgs e) {
        PauseMix(goToEntry: false);
        // This can add a step, which the checkpoint is then for.
        history.Break();
        string name = await new AddCheckpointWindow(history).ShowDialog<string>(this);
        if(name is null) return;
        history.AddCheckpoint(name);
        status.Text = $"Added the checkpoint “{name}”";
    }

    async void OnDeleteCheckpoint(object sender, RoutedEventArgs e) {
        PauseMix(goToEntry: false);
        history.Break();
        string[] names = await new DeleteCheckpointWindow(history).ShowDialog<string[]>(this);
        if(names is null) return;
        history.DeleteCheckpoints(names);
        status.Text = names.Length == 1 ? $"Deleted the checkpoint “{names[0]}”"
                                        : $"Deleted {names.Length} checkpoints";
    }

    void GoToCheckpoint(string name) {
        // This has to come first, as it can take away the checkpoints that are after here.
        history.Break();
        if(history.FindCheckpoint(name) is not Checkpoint checkpoint) return;
        GoToStep(checkpoint.Index);
        if(history.Index == checkpoint.Index) status.Text = $"At the checkpoint “{name}”";
    }

    // Lists the checkpoints in their menu, if they have changed.
    void ShowCheckpoints() {
        IReadOnlyList<Checkpoint> checkpoints = history.Checkpoints;
        deleteCheckpointItem.IsEnabled = checkpointsSeparator.IsVisible = checkpoints.Count > 0;
        if(checkpoints.SequenceEqual(shownCheckpoints)) return;
        shownCheckpoints = checkpoints;

        int first = checkpointsItem.Items.IndexOf(checkpointsSeparator) + 1;
        while(checkpointsItem.Items.Count > first) checkpointsItem.Items.RemoveAt(first);
        foreach(Checkpoint checkpoint in checkpoints) {
            var item = new MenuItem { Header = MenuText(checkpoint.Name) };
            item.Click += (_, _) => GoToCheckpoint(checkpoint.Name);
            checkpointsItem.Items.Add(item);
        }
    }

    // Returns as much of the text as fits in a menu.
    static string MenuText(string text) {
        if(text.Length > LongestMenuText) {
            // This doesn't leave half of a character that takes two chars, such as an emoji.
            int length = LongestMenuText - 1;
            if(char.IsHighSurrogate(text[length - 1])) length--;
            text = text[..length].TrimEnd() + "…";
        }
        // A single underscore would mark the next letter as the key for the item.
        return text.Replace("_", "__");
    }

    // Shows in the Edit menu what can be undone and redone, and the checkpoints.
    void ShowHistory() {
        undoItem.IsEnabled = history.CanUndo;
        undoItem.Header = history.CanUndo ? Describe("_Undo", history.Index) : "_Undo";
        redoItem.IsEnabled = history.CanRedo;
        redoItem.Header = history.CanRedo ? Describe("_Redo", history.Index + 1) : "_Redo";

        ShowCheckpoints();

        string Describe(string action, int index) {
            return $"{action}: {MenuText(history.Steps[index].Description)}";
        }
    }

    void OnAnyKeyDown(object sender, KeyEventArgs e) {
        // These join two entries, even in a box that is only read.
        if(IsReadOnly && e.Key is Key.Back or Key.Delete && !IsInFindBar(e)) {
            e.Handled = true;
            status.Text = ReadOnlyNote;
            return;
        }
        bool isMove = e.Key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or
                               Key.PageUp or Key.PageDown or Key.Tab;
        if(isMove) history.Break();
    }


    void OnAnyPointerPressed(object sender, PointerPressedEventArgs e) {
        history.Break();
        PointerPointProperties pressed = e.GetCurrentPoint(this).Properties;
        if(pressed.PointerUpdateKind is PointerUpdateKind.XButton1Pressed
                                     or PointerUpdateKind.XButton2Pressed) {
            e.Handled = true;
            if(pressed.PointerUpdateKind == PointerUpdateKind.XButton1Pressed) {
                GoBack();
            } else {
                GoForward();
            }
            return;
        }
        // Whoever clicks in an entry, or in its settings, is there to do something.
        if(e.Source is Visual source && (((Visual)scroller.Content).IsVisualAncestorOf(source) ||
                                         panelFrame.IsVisualAncestorOf(source))) {
            trail.Stay();
            NoteSpotSoon();
        }
    }


    // Whether the event is about something in the bar for finding, which works in an example too.
    bool IsInFindBar(RoutedEventArgs e) =>
        e.Source is Visual source && findBar.IsVisualAncestorOf(source);

    // Keeps what is typed out of an example, before a brace or a space can start another entry.
    void OnAnyTextInput(object sender, TextInputEventArgs e) {
        if(!IsReadOnly || IsInFindBar(e)) return;
        e.Handled = true;
        status.Text = ReadOnlyNote;
    }


    // Back, forward and the recent places

    // Where the user is, or null if that isn't a place to come back to.
    HistoryPlace Here {
        get {
            if(selectedHeading == TitleRow) return new HistoryPlace(null, 0);
            if(current is null) return null;
            // If it has been scrolled out of sight, this is where it was before that.
            NoteSpot();
            return new HistoryPlace(current, FindCursor(),
                                    spot.Entry == current ? spot.Top : null);
        }
    }

    // Notes how far down the window the current entry is, if it can be seen. Scrolling doesn't do
    // this by itself, or the last place before it goes out of sight would count.
    void NoteSpot() {
        if(!IsAway && current is not null &&
           RowOf(current).TranslatePoint(default, scroller) is Point top) {
            spot = (current, top.Y);
        }
    }

    // Does that once the script has been scrolled to wherever the user is going.
    void NoteSpotSoon() => Dispatcher.UIThread.Post(NoteSpot, DispatcherPriority.Background);

    // Whether the user can't see what is selected, as after scrolling, or it isn't a place. Back
    // then goes to where they last were.
    bool IsAway {
        get {
            Control row = IsInFolded(current) ? null
                : current is not null ? RowOf(current)
                : selectedHeading == TitleRow ? TitleRow : null;
            return row?.TranslatePoint(default, scroller) is not Point top ||
                   top.Y + row.Bounds.Height <= 0 || top.Y >= scroller.Viewport.Height;
        }
    }

    // Does something that takes the user through the script. Where that goes only becomes a place
    // to come back to if they stop there.
    void Pass(Action action) {
        bool wasPassing = isPassing;
        isPassing = true;
        try {
            action();
        } finally {
            isPassing = wasPassing;
        }
    }

    // Notes where the user goes, for the trail.
    void NoteMove(HistoryPlace from, HistoryPlace to) {
        if(!isOnTrail) trail.Move(from, to, isPassing || isFollowing);
    }

    void GoBack() {
        trail.Note(Here);
        GoToPlace(trail.GoBack(IsAway), "There is nowhere to go back to.");
    }

    void GoForward() {
        trail.Note(Here);
        GoToPlace(trail.GoForward(), "There is nowhere to go forward to.");
    }

    // Goes to a place that the trail is at already, or says "problem" if it is null. The cursor
    // goes where it was, but if the script is playing, only the audio goes there.
    void GoToPlace(HistoryPlace place, string problem = null) {
        if(place is null) {
            status.Text = problem;
            return;
        }
        status.Text = "";
        isOnTrail = true;
        try {
            if(place.Entry is null) {
                ChooseItem(navigation[0]);
            } else {
                GoToEntry(place.Entry, place.Position,
                          hasCursor: !IsMixPlaying && !IsHidden(place.Entry, place.Position),
                          top: place.Top);
            }
        } finally {
            isOnTrail = false;
        }
    }

    // A text box would move the cursor for these, so they are handled before it gets them.
    // OnKeyDown handles them when nothing in the window has the focus.
    void OnTrailKeyDown(object sender, KeyEventArgs e) {
        if(!IsEnabled || e.KeyModifiers != KeyModifiers.Alt) return;
        switch(e.Key) {
        case Key.Left:
            GoBack();
            break;
        case Key.Right:
            GoForward();
            break;
        // These open a list of values in the panel, and are nothing to do with the script in the bar
        // for finding and in the navigation pane.
        case Key.Up or Key.Down when IsInFindBar(e) || e.Source is Visual source &&
            (source.FindAncestorOfType<ComboBox>(includeSelf: true) is not null ||
             outlineList.IsVisualAncestorOf(source)):
            return;
        case Key.Up:
            MoveByKey(-1);
            break;
        case Key.Down:
            MoveByKey(1);
            break;
        default:
            return;
        }
        e.Handled = true;
    }

    void OnGoBack(object sender, RoutedEventArgs e) => AfterMenu(GoBack);

    void OnGoForward(object sender, RoutedEventArgs e) => AfterMenu(GoForward);

    void OnNavigateMenuOpened(object sender, RoutedEventArgs e) {
        // The submenu's own opening comes here too, and mustn't change what is in it.
        if(e.Source == sender) ShowPlaces();
    }

    // Shows in the Navigate menu where Back and Forward go, and the recent places.
    void ShowPlaces() {
        trail.Note(Here);
        Show("BackItem", "_Back", trail.FindBack(IsAway));
        Show("ForwardItem", "_Forward", trail.FindForward());

        var recentItem = this.FindControl<MenuItem>("RecentPlacesItem");
        recentItem.Items.Clear();
        foreach(HistoryPlace place in trail.Recent) {
            var item = new MenuItem { Header = Describe(place) };
            item.Click += (_, _) => AfterMenu(() => {
                trail.Note(Here);
                trail.Note(place);
                GoToPlace(place);
            });
            recentItem.Items.Add(item);
        }
        recentItem.IsEnabled = recentItem.Items.Count > 0;

        void Show(string name, string action, HistoryPlace place) {
            var item = this.FindControl<MenuItem>(name);
            item.IsEnabled = place is not null;
            item.Header = place is null ? action : $"{action}: {Describe(place)}";
        }

        string Describe(HistoryPlace place) {
            return $"{MenuText(NameOf(place.Entry))} ({trail.FindPercent(place)}%)";
        }
    }

    // Returns what to call the entry in a menu, on one line. It is null for the title.
    string NameOf(TextEntry entry) {
        string name;
        if(entry is null) {
            name = navigation[0].Name;
        } else if(entry is ScriptEntry part) {
            name = titles.TryGetValue(part, out string title) ? title : part.BookmarkName.Trim();
            if(name == "") name = part.Summary;
        } else {
            string text = entry.IsComment ? entry.Text : entry.Content;
            name = text.Split('\n').Select(line => line.Trim())
                       .FirstOrDefault(line => line != "") ?? "";
        }
        return name == "" ? "Empty entry" : name;
    }


    // The Navigate menu, the navigation pane and the bookmarks

    void OnShowTitle(object sender, RoutedEventArgs e) => ChooseInMenu(navigation[0]);

    void OnShowMetadata(object sender, RoutedEventArgs e) => ShowSection("Metadata");

    void OnShowVoices(object sender, RoutedEventArgs e) => ShowSection("Voices");

    void OnShowSounds(object sender, RoutedEventArgs e) => ShowSection("Sounds");

    void OnShowPronunciations(object sender, RoutedEventArgs e) => ShowSection("Pronunciations");

    void OnShowScript(object sender, RoutedEventArgs e) => ShowSection("Script");

    Border TitleRow => (Border)this.FindControl<TextBox>("TitleBox").Parent;

    // Opens the section, scrolls to it and selects the first thing in it, or the heading of the
    // script. That is once closing the menu has given the focus back.
    void ShowSection(string section) {
        OpenSection(section);
        if(section == "Script") GrowRowsFrom(0);
        Dispatcher.UIThread.Post(() => {
            TextEntry first = section switch {
                "Metadata"       => Document.Metadata.FirstOrDefault(),
                "Voices"         => (TextEntry)Document.Voices.FirstOrDefault() ??
                                    Document.VoiceOptions,
                "Sounds"         => (TextEntry)Document.Sounds.FirstOrDefault() ??
                                    Document.SoundOptions,
                "Pronunciations" => Document.Pronunciations.FirstOrDefault(),
                _                => null,
            };
            if(first is null) {
                ScriptHeading.Focus();
            } else {
                SelectEntry(first);
            }
        }, DispatcherPriority.Background);
        ScrollToTop(() => SectionOf(section),
                    navigation.FirstOrDefault(item => item.Section == section));
    }

    Border SectionOf(string section) => this.FindControl<Border>($"{section}Section");

    void GoToItem(OutlineItem item) {
        if(item.IsTitle) {
            ScrollToTop(() => TitleRow, item);
            return;
        }
        int index = Document.Entries.IndexOf(item.Entry);
        if(index < 0) return;
        OpenSection("Script");
        GrowRowsFrom(index);
        ScrollToTop(() => entriesList.ContainerFromItem(item.Entry), item);
    }

    // Makes the rows up to that entry of the script, from 0, and enough after it to fill the
    // window, as they may not all be there while a long script opens.
    void GrowRowsFrom(int index) {
        const double lowestRow = 30;
        int more = (int)Math.Ceiling(scroller.Viewport.Height / lowestRow);
        rows?.GrowTo(Math.Min(Document.Entries.Count, index + 1 + more));
    }

    // Scrolls until the control that "find" returns is at the top, or as near as the end of the
    // page allows. A bookmark goes in the middle instead, as what is above it isn't another part of
    // the script. This doesn't select anything. The navigation pane shows "item" as where that is,
    // if it isn't null.
    void ScrollToTop(Func<Control> find, OutlineItem item = null) {
        // Closing the menu gives the focus back to the box that had it, which scrolls to that.
        Dispatcher.UIThread.Post(() => {
            scroller.UpdateLayout();
            Control found = find();
            if(found?.TranslatePoint(default, (Visual)scroller.Content) is Point place) {
                double above = item?.IsBookmark == true ? SpaceInMiddle(found) : 0;
                scroller.Offset = scroller.Offset.WithY(Math.Max(0, place.Y - above));
                chosenItem = item is null ? null : (item.Entry, item.Section);
                chosenOffset = scroller.Offset;
                FollowOutline();
                NoteSpotSoon();
            }
        }, DispatcherPriority.Background);
    }

    // Returns how much of the window is above the row when it is in the middle. One that is too
    // high to fit starts at the top.
    double SpaceInMiddle(Control row) {
        return Math.Max(0, (scroller.Viewport.Height - row.Bounds.Height) / 2);
    }

    // Scrolls to the row if some of it can't be seen, or it is almost at the bottom, and leaves
    // room for the entries around it, which show what it is about. It goes in the middle, unless it
    // is only just out of sight, as when the arrow keys or the audio get to the edge. The script
    // then moves less, so that it is easier to follow. If "oldTop" isn't null, it goes back to
    // being that far down the window, wherever it is now, unless the window is too small for that
    // now.
    void ShowRow(Control row, double? oldTop = null) {
        // A row in a section that is folded has nowhere to scroll to.
        if(row is null || !row.IsEffectivelyVisible || IsScrollBarHeld) return;
        scroller.UpdateLayout();
        if(row.TranslatePoint(default, (Visual)scroller.Content) is not Point place) return;
        double height = scroller.Viewport.Height, quarter = height / 4;
        double top = place.Y - scroller.Offset.Y, bottom = top + row.Bounds.Height;
        bool isAbove = top < 0, isBelow = bottom > height - Math.Min(ScrollMargin, quarter);
        bool isBack = oldTop + Math.Min(row.Bounds.Height, height) <= height;
        // One that fills the window can't be shown any better.
        if(!isBack && isAbove == isBelow) return;
        double above = isBack ? oldTop.Value
            : isAbove && top >= -quarter ? quarter
            : isBelow && bottom <= height + quarter
                ? Math.Max(0, height - quarter - row.Bounds.Height)
            : SpaceInMiddle(row);
        scroller.Offset = scroller.Offset.WithY(Math.Max(0, place.Y - above));
        // Whatever gets the focus next asks to be scrolled to, which goes by where it is now.
        scroller.UpdateLayout();
    }

    // Adds or removes the bookmark of the entry whose right margin is pressed. The row would
    // otherwise get the focus, and take the cursor away from wherever the user is typing.
    void OnMarginPressed(object sender, PointerPressedEventArgs e) {
        Control row = (e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<Control>()
            .FirstOrDefault(control => entriesList.ItemFromContainer(control) is not null);
        if(IsReadOnly || row?.DataContext is not ScriptEntry entry) return;
        // The note is over the margin, and may be what was pressed, so this goes by the place.
        Panel margin = row.GetVisualDescendants().OfType<Panel>()
            .First(panel => panel.Classes.Contains("bookmark"));
        PointerPoint point = e.GetCurrentPoint(margin);
        if(!margin.IsVisible || !point.Properties.IsLeftButtonPressed ||
           !new Rect(margin.Bounds.Size).Contains(point.Position)) {
            return;
        }
        e.Handled = true;
        // While the box has the focus, nothing else keeps the cursor between the same letters.
        TextBox box = lastTextBox?.IsFocused == true && lastTextBox.DataContext == entry &&
                      IsEntryBox(lastTextBox) ? lastTextBox : null;
        (string before, int caret) = (entry.Text, box?.CaretIndex ?? 0);
        history.Do(() => entry.IsMarked = !entry.IsMarked);
        if(box is not null) box.CaretIndex = MovePosition(before, entry.Text, caret);
    }

    // Adds a bookmark to the entry in the panel, if it has none, and lets the user name it.
    void OnBookmark(object sender, RoutedEventArgs e) {
        if(IsReadOnly || current is not ScriptEntry { CanMark: true } entry) return;
        if(!entry.IsMarked) history.Do(() => entry.IsMarked = true);
        ShowBookmark(entry, this.FindControl<Border>("PanelTop"),
                     PlacementMode.BottomEdgeAlignedRight);
    }

    // Shows the box with the name of the entry's bookmark beside "target".
    void ShowBookmark(ScriptEntry entry, Control target, PlacementMode placement) {
        // It would take the focus along to the next entry.
        PauseMix(goToEntry: false);
        bookmarkPopup.IsOpen = false;
        focusedBefore = FocusManager.GetFocusedElement();
        (bookmarkPopup.PlacementTarget, bookmarkPopup.Placement) = (target, placement);
        ((Control)bookmarkPopup.Child).DataContext = entry;
        bookmarkPopup.IsOpen = true;
        // This is once it is on the screen, and a menu that it was chosen in has closed.
        Dispatcher.UIThread.Post(() => {
            if(!bookmarkPopup.IsOpen) return;
            var box = this.FindControl<TextBox>("BookmarkNameBox");
            box.Focus();
            box.SelectAll();
        }, DispatcherPriority.Background);
    }

    void OnBookmarkNameKeyDown(object sender, KeyEventArgs e) {
        if(e.Key is not (Key.Enter or Key.Escape)) return;
        e.Handled = true;
        bookmarkPopup.IsOpen = false;
    }

    void OnBookmarkClosed(object sender, EventArgs e) {
        history.Break();
        // It can have gone since, with the entry that it belonged to.
        if(focusedBefore is Visual before && before.IsAttachedToVisualTree()) focusedBefore.Focus();
        focusedBefore = null;
    }

    void OnRemoveNamedBookmark(object sender, RoutedEventArgs e) {
        var entry = (ScriptEntry)((Control)sender).DataContext;
        bookmarkPopup.IsOpen = false;
        history.Do(() => entry.IsMarked = false);
    }

    // The menu of a bookmark in the navigation pane. Nothing else there has one.
    void OnOutlineMenuOpening(object sender, CancelEventArgs e) {
        menuItem ??= outlineList.SelectedItem as OutlineItem;
        e.Cancel = menuItem?.IsBookmark != true;
        foreach(string name in new[] { "RenameBookmarkItem", "RemoveBookmarkItem" }) {
            this.FindControl<MenuItem>(name).IsEnabled = !IsReadOnly;
        }
        // It isn't closed then.
        if(e.Cancel) menuItem = null;
    }

    // What is chosen in it comes first.
    void OnOutlineMenuClosed(object sender, RoutedEventArgs e) {
        Dispatcher.UIThread.Post(() => menuItem = null, DispatcherPriority.Background);
    }

    void OnRenameBookmark(object sender, RoutedEventArgs e) {
        (ScriptEntry entry, Control row) =
            (menuItem?.Entry, outlineList.ContainerFromIndex(navigation.IndexOf(menuItem)));
        if(IsReadOnly || entry is not { IsMarked: true } || row is null) return;
        // Closing the menu gives the focus back first.
        Dispatcher.UIThread.Post(
            () => ShowBookmark(entry, row, PlacementMode.BottomEdgeAlignedLeft),
            DispatcherPriority.Background);
    }

    void OnRemoveBookmark(object sender, RoutedEventArgs e) {
        ScriptEntry entry = menuItem?.Entry;
        if(!IsReadOnly && entry is not null) history.Do(() => entry.IsMarked = false);
    }

    // Shows which entries of the script have a bookmark or are headings, and lists them in the menu
    // and the navigation pane, if they have changed.
    void ShowOutline() {
        IReadOnlyList<OutlineItem> outline = Document.Outline;
        titles = outline.Where(item => !item.IsBookmark)
                        .ToDictionary(item => item.Entry, item => item.Name);
        foreach(Control container in entriesList.GetRealizedContainers()) MarkOutline(container);
        // This is when a file has the section.
        showSoundsItem.IsVisible = Document.Sounds.Count > 0 || Document.SoundOptions.Text != "";
        showPronunciationsItem.IsVisible = Document.Pronunciations.Count > 0;
        showMetadataItem.IsVisible = Document.Metadata.Count > 0;
        ShowMetadataSection();
        outlineSeparator.IsVisible = outline.Count > 0;
        navigationHint.IsVisible = outline.All(item => item.IsBookmark);
        this.FindControl<MenuItem>("ExportChaptersItem").IsEnabled = Document.HasChapters;

        // Only what is different is changed, so that the pane stays where it is scrolled to.
        string title = Document.CleanTitle;
        List<OutlineItem> items = [new OutlineItem(null, title == "" ? "Title" : title, 0)];
        foreach((string section, bool isThere) in new[] {
            ("Metadata", showMetadataItem.IsVisible), ("Voices", true),
            ("Sounds", showSoundsItem.IsVisible),
            ("Pronunciations", showPronunciationsItem.IsVisible), ("Script", true),
        }) {
            if(isThere) items.Add(new OutlineItem(null, section, 0) { Section = section });
        }
        items.AddRange(outline.Select(item => item with { Depth = item.Depth + 1 }));
        for(int i = 0; i < items.Count; i++) {
            if(i == navigation.Count) {
                navigation.Add(items[i]);
            } else if(navigation[i] != items[i]) {
                navigation[i] = items[i];
            }
        }
        while(navigation.Count > items.Count) navigation.RemoveAt(navigation.Count - 1);
        FollowOutline();

        if(outline.SequenceEqual(shownOutline)) return;
        shownOutline = outline;
        int first = navigateMenu.Items.IndexOf(outlineSeparator) + 1;
        while(navigateMenu.Items.Count > first) navigateMenu.Items.RemoveAt(first);
        foreach(OutlineItem item in outline) {
            var row = new MenuItem {
                Header = new string(' ', 4 * item.Depth) + MenuText(item.Name),
            };
            row.Click += (_, _) => ChooseInMenu(item);
            navigateMenu.Items.Add(row);
        }
    }

    void MarkOutline(Control container) {
        var entry = entriesList.ItemFromContainer(container) as ScriptEntry;
        container.Classes.Set("bookmarked", entry?.IsMarked == true);
        container.Classes.Set("canBookmark", entry?.CanMark == true);
        container.Classes.Set("chapter", entry?.Level == DivisionLevel.Chapter);
        container.Classes.Set("section", entry?.Level == DivisionLevel.Section);
        container.Classes.Set("cue", entry is { Cue: not null, IsComment: false });
        // The number is over the box, where it would hide a match.
        bool isNumbered = entry?.IsDivision == true && entry.Title.Contains('#') &&
                          titles.ContainsKey(entry) && match?.Entry != entry;
        container.Classes.Set("numbered", isNumbered);
        SetNumberedText(container, !isNumbered ? null
            : $"{ScriptParser.SignsOf(entry.Level)} {titles[entry]}");
        container.Classes.Set("linked", entry?.IsLinked == true);
        SetFileText(container, entry?.IsLinked == true ? entry.File.Path : null);
    }

    // Opens or closes the navigation pane, as IsNavigationOpen says.
    void ShowNavigation() {
        if(!IsNavigationOpen) ReadNavigationWidth();
        this.FindControl<DockPanel>("Navigation").IsVisible = IsNavigationOpen;
        this.FindControl<GridSplitter>("NavigationSplitter").IsVisible = IsNavigationOpen;
        ColumnDefinition pane = columns.ColumnDefinitions[0];
        pane.MinWidth = IsNavigationOpen ? NavigationPane.MinWidth : 0;
        pane.MaxWidth = NavigationPane.MaxWidth;
        pane.Width = new GridLength(IsNavigationOpen ? navigationWidth : 0);
        columns.ColumnDefinitions[1].Width = new GridLength(IsNavigationOpen ? 7 : 0);
        KeepNavigation();
        FollowOutline();
    }

    ColumnDefinition PanelColumn => columns.ColumnDefinitions[4];

    // Gives the panel its width, in proportion to the text, but leaves some of a window that is
    // "room" wide for the script.
    void ShowPanelWidth(double room = double.PositiveInfinity) {
        double least = Math.Round(WindowSettings.MinPanelWidth * TextSizes.Growth);
        double others = LeastScriptWidth + (IsNavigationOpen ? navigationWidth : 0);
        shownPanelWidth = Math.Max(least, Math.Min(Math.Round(panelWidth * TextSizes.Growth),
                                                   room - others));
        PanelColumn.MinWidth = least;
        PanelColumn.Width = new GridLength(shownPanelWidth);
    }

    // A double-click on one of the two dividers gives the pane or the panel its normal width. The
    // divider doesn't see that press, or it would start to drag from the old width.
    void OnDividerPressed(object sender, PointerPressedEventArgs e) {
        if(e.ClickCount != 2 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        if(((Control)sender).Name == "NavigationSplitter") {
            navigationWidth = new NavigationPane().Width;
            columns.ColumnDefinitions[0].Width = new GridLength(navigationWidth);
        } else {
            panelWidth = WindowSettings.DefaultPanelWidth;
            ShowPanelWidth(ClientSize.Width);
        }
    }

    // Notes how wide the user has made the panel, if they have since it was last given a width.
    void ReadPanelWidth() {
        double width = PanelColumn.Width.Value;
        if(width != shownPanelWidth) panelWidth = width / TextSizes.Growth;
    }

    // Notes how wide the user has made the navigation pane, if it is there.
    void ReadNavigationWidth() {
        GridLength width = columns.ColumnDefinitions[0].Width;
        if(width is { IsAbsolute: true, Value: > 0 }) navigationWidth = (int)width.Value;
    }

    void KeepNavigation() {
        ReadNavigationWidth();
        WindowSettings?.Write(new NavigationPane(IsNavigationOpen, navigationWidth));
    }

    // Goes to what is pressed in the navigation pane. It would otherwise get the focus, and take
    // the cursor away from wherever the user is typing.
    void OnOutlinePressed(object sender, PointerPressedEventArgs e) {
        PointerPointProperties pressed = e.GetCurrentPoint(outlineList).Properties;
        var row = (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true);
        if(pressed.IsRightButtonPressed) {
            // Only its menu opens, which the title hasn't got.
            menuItem = row?.DataContext as OutlineItem ?? navigation[0];
            e.Handled = true;
        }
        if(!pressed.IsLeftButtonPressed || row?.DataContext is not OutlineItem item) return;
        e.Handled = true;
        ChooseItem(item);
    }

    // Goes to what was chosen in the Navigate menu, as choosing it in the navigation pane does.
    void ChooseInMenu(OutlineItem item) => AfterMenu(() => ChooseItem(item));

    // Does something that was chosen in the menu and goes somewhere in the script. If the script
    // was playing, it plays again first, so that the audio goes there too.
    void AfterMenu(Action action) {
        bool wasPlaying = IsMixPlaying || isPausedByMenu;
        // Closing the menu gives the focus back to the entry that had it, which would take the
        // audio there, so this comes after that.
        Dispatcher.UIThread.Post(() => {
            if(wasPlaying && !IsMixPlaying) {
                ControlMix(() => playback.Play(playback.Entry));
            }
            action();
        }, DispatcherPriority.Background);
    }

    // Goes to what was chosen in the navigation pane, and selects it without putting the cursor in
    // its text. If the script is playing, the audio goes there too. The title is then the first
    // entry of the script, as selecting the title itself would pause it.
    void ChooseItem(OutlineItem item) {
        if(item.Section is not null) {
            ShowSection(item.Section);
            return;
        }
        if(IsMixPlaying && item.IsTitle) {
            ScriptEntry first = PartsOfScript[0];
            SkipTo(_ => first);
            GrowRowsFrom(Document.Entries.IndexOf(first));
            ScrollToTop(() => entriesList.ContainerFromItem(first));
            return;
        }
        if(IsMixPlaying) {
            SkipTo(_ => item.Entry);
        } else if(item.IsTitle) {
            TitleRow.Focus();
        } else {
            GoToEntry(item.Entry, item.Entry.ContentStart, hasCursor: false);
        }
        GoToItem(item);
    }

    // The arrow keys choose an item in the navigation pane, and Enter goes to it.
    void OnOutlineKeyDown(object sender, KeyEventArgs e) {
        if(e.Key != Key.Enter || outlineList.SelectedItem is not OutlineItem item) return;
        e.Handled = true;
        ChooseItem(item);
    }

    // Choosing a bookmarked entry or heading in the script is like choosing it in the pane.
    // Once the script scrolls again, follow playback or the top of the page.
    void FollowOutline(ScriptEntry selected = null) {
        if(selected is not null && !IsMixPlaying) {
            chosenItem = selected.IsMarked || selected.IsDivision ? (selected, null) : null;
            chosenOffset = scroller.Offset;
        }
        if(!IsNavigationOpen || navigation.Count == 0) return;
        if(scroller.Offset != chosenOffset) chosenItem = null;
        int index = -1;
        if(chosenItem is { } chosen) {
            for(int i = 0; i < navigation.Count; i++) {
                if((navigation[i].Entry, navigation[i].Section) != chosen) continue;
                index = i;
                break;
            }
        }
        bool reveal = selected is not null && index >= 0;
        if(index < 0) {
            int playing = IsMixPlaying ? Document.Entries.IndexOf(playback.Entry) : -1;
            // They are in order, so this halves how many are left each time. The title is first,
            // and is always before everything else.
            index = 0;
            int after = navigation.Count;
            while(after - index > 1) {
                int middle = (index + after) / 2;
                bool isPast = playing >= 0
                    ? Document.Entries.IndexOf(navigation[middle].Entry) <= playing
                    : IsAtTop(navigation[middle]);
                (index, after) = isPast ? (middle, after) : (index, middle);
            }
        }
        if(outlineList.SelectedIndex == index && !reveal) return;
        outlineList.SelectedIndex = index;
        outlineList.ScrollIntoView(index);
    }

    // Whether that is where the script is scrolled to, or above it.
    bool IsAtTop(OutlineItem item) =>
        item.Section is null ? IsAtTop(item.Entry) : IsAtTop(SectionOf(item.Section));

    // One that has no row yet is further down, and one that is hidden isn't anywhere.
    bool IsAtTop(ScriptEntry entry) =>
        !IsSectionFolded("Script") && IsAtTop(entriesList.ContainerFromItem(entry));

    bool IsAtTop(Control part) {
        const double slack = 2;
        return part?.TranslatePoint(default, (Visual)scroller.Content)?.Y <=
               scroller.Offset.Y + slack;
    }


    // The page of text

    static bool IsEntryBox(object control) {
        return control is TextBox { DataContext: TextEntry } box &&
               (box is FoldedBox || box.Classes.Contains("line"));
    }

    // Where the text of the box of an entry starts in the entry's own, which is only further on for
    // the name of a sound whose recipe is hidden.
    static int StartOf(TextBox box) => (box as FoldedBox)?.Start ?? 0;

    // Where the cursor of the box is in the entry's text.
    static int CaretOf(TextBox box) => StartOf(box) + box.CaretIndex;

    // Returns as much of a part of the entry's text as is in the box, as positions in that.
    static (int Start, int End) RangeIn(TextBox box, int start, int end) {
        int first = StartOf(box), length = box.Text?.Length ?? 0;
        return (Math.Clamp(start - first, 0, length), Math.Clamp(end - first, 0, length));
    }

    // Returns the box for that position, or null if it hasn't been made. A position in the hidden
    // recipe goes to the name.
    TextBox BoxAt(TextEntry entry, int position) {
        if(RowOf(entry) is not Control row) return null;
        if(!IsFolded(entry)) return BoxIn(row);
        FoldedSound shown = ((SoundEntry)entry).Folded;
        bool isBelow = shown.Below is not null && position >= shown.BelowStart;
        bool isName = !isBelow && (shown.Comment is null || position > shown.Comment.Length);
        return row.GetVisualDescendants().OfType<FoldedBox>()
                  .FirstOrDefault(box => box.IsName == isName && box.IsBelow == isBelow);
    }

    // Whether this is the row of an entry, which is what has the focus when the entry is selected
    // without the cursor in its text.
    static bool IsRow(object control) {
        return control is ContentPresenter { Focusable: true, DataContext: TextEntry };
    }

    // Returns the box with the text of the row's entry, or null if it hasn't been made.
    static TextBox BoxIn(Control row) {
        return row.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();
    }

    // Shows the settings of the entry in the panel, or a hint if it is null.
    void ShowInPanel(TextEntry entry, int? position = null) {
        if(isFollowing && CommentEditor?.Editor.IsFocused == true) return;
        lastBlank = null;
        if(entry != current) NoteMove(Here, entry is null ? null : new HistoryPlace(entry, 0));
        selectedHeading?.Classes.Set("current", false);
        selectedHeading = null;
        if(position is null && !isFollowing && entry is ScriptEntry block) FollowOutline(block);
        if(entry == current) return;
        StopPlaying();
        // This notes whether "entry" has speech, before it can be changed.
        ShowGenerated();
        if(current is not null) {
            // This can be while the focus is moving, which is no time to take a box away.
            (TextEntry last, string text) = (current, originalText);
            Dispatcher.UIThread.Post(() => FinishLine(last, text));
        }
        current = entry;
        // What comes after this is prepared first. Showing it can take a while, above all if its
        // row isn't there yet.
        if(entry is ScriptEntry place) live.PrepareFrom(place);
        ShowPlayable();
        originalText = entry?.Text ?? "";
        currentText = entry?.Text ?? "";
        currentPosition = entry is { IsComment: true } ? 0 : currentText.Length;

        // Going through null has KeptPanels clear the controls, so that none of them can carry
        // anything over from the last entry. The form for the metadata is the same for all of its
        // lines, though, and the cursor can be in it.
        CommentText? comment = position is int at ? CommentForPanel(entry, at) : null;
        bool isInForm = comment is null && MetadataForm is not null &&
                        entry is MetadataEntry { IsComment: false };
        if(!isInForm) entryPanel.Content = null;
        playStrip.Content = null;
        bookmarkPopup.IsOpen = false;
        if(!isInForm) entryPanel.Content = comment is CommentText selected
            ? new CommentPanel(entry, selected) : PanelContentOf(entry);
        ShowTakes();
        ShowPanelTop();
        QueueCommentMeasure();
        FollowMetadata();
        entryPanel.IsVisible = entry is not null;
        panelHint.IsVisible = entry is null;
        ShowCurrentVoice();
        IsGenerated = HasSpeech(current);
        MarkCurrent();
        MarkAllPlaying();
        ShowNotes();
        if(entry is not null && !isFollowing) MoveMix(entry);
        ShowMixBusy(); // Play starts from here now
        NoteSpotSoon();
    }

    // Returns what the panel shows for the entry: its settings, or what a comment has instead. A
    // line of the metadata has a form with all of them.
    object PanelContentOf(TextEntry entry) {
        return entry is { IsComment: true } &&
               CommentText.Find(entry.Text).FirstOrDefault() is { Length: > 0 } comment
                    ? new CommentPanel(entry, comment)
             : entry is MetadataEntry ? new MetadataForm(Document, history.DoTyping) : entry;
    }

    // The form that the panel shows, or null if it shows something else.
    MetadataForm MetadataForm => entryPanel.Content as MetadataForm;

    // Has the form show what the script has now, and which line is the current one. While the
    // cursor is in the script, that field has to be in sight.
    void FollowMetadata() {
        MetadataForm form = MetadataForm;
        if(form is null) return;
        form.Follow(current);
        if(form.Find(current) is not MetadataField field) return;
        Dispatcher.UIThread.Post(() => {
            if(form == MetadataForm && field.IsCurrent && !panelFrame.IsKeyboardFocusWithin) {
                BoxOf(field)?.BringIntoView();
            }
        }, DispatcherPriority.Loaded);
    }

    // Returns null if the form isn't shown yet.
    TextBox BoxOf(MetadataField field) => entryPanel.GetVisualDescendants().OfType<TextBox>()
        .FirstOrDefault(box => box.DataContext == field);

    // After undo or redo, keeps the user who is in the form there. "place" is where the change was,
    // and "wasThere" is whether the script had the current line. Returns whether they were in it.
    bool StayInMetadata(HistoryPlace place, bool wasThere) {
        if(MetadataForm is not MetadataForm form || !panelFrame.IsKeyboardFocusWithin) return false;
        MetadataField last = form.Find(current), changed = null;
        if(last is null) return false;
        form.Follow(null);
        if(place.Entry is MetadataEntry line) changed = form.Find(line);
        // A line that has gone leaves its field empty, and the place is then a line next to it.
        if(wasThere && !Document.Metadata.Contains(current)) changed = last;
        if(changed is null) return false;
        ShowInPanel(changed.Entry);
        BoxOf(changed)?.Focus();
        currentText = originalText = current.Text;
        return true;
    }

    // Shows the panel again if the current entry has become a comment as it was typed, or stopped
    // being one.
    void ShowPanelKind() {
        if(current is null || CommentEditor?.Editor.IsFocused == true) return;
        int position = lastTextBox is { IsFocused: true } && IsEntryBox(lastTextBox)
            ? CaretOf(lastTextBox) : currentPosition;
        FollowCommentAt(current, position);
    }

    // Shows what the current entry is, at the top of the panel, with what can be done with it, and
    // the play strip if there is anything to play. What a kind of entry never has is left out, and
    // what this one can't have is dimmed.
    void ShowPanelTop() {
        if(MusicScore is not null && synthesizing is null) FollowScore();
        bool isComment = current is { IsComment: true } || SelectedComment is not null;
        panelTitle.Text = current switch {
            null                                   => "Settings",
            _ when isComment                       => "Comment",
            VoiceOptionsEntry                      => "Options of all voices",
            SoundOptionsEntry                      => "Options of all sounds",
            OptionsEntry                           => "Script options",
            MetadataEntry                          => "Metadata",
            VoiceEntry                             => "Character",
            SoundEntry                             => "Sound",
            PronunciationEntry                     => "Pronunciation",
            ScriptEntry { IsDivision: true }       => "Heading",
            ScriptEntry { Cue: { IsPause: true } } => "Pause",
            ScriptEntry { Cue: not null }          => "Sound cue",
            _                                      => "Dialog",
        };

        var block = current as ScriptEntry;
        bool canHaveBookmark = block is { IsDivision: false } && !isComment;
        bookmarkButton.IsVisible = canHaveBookmark;
        this.FindControl<Border>("BookmarkDivider").IsVisible = canHaveBookmark;
        // The style for an example can't change what is set here.
        bookmarkButton.IsEnabled = !IsReadOnly && block?.CanMark == true;
        bool isMarked = block?.IsMarked == true;
        this.FindControl<Control>("BookmarkFill").IsVisible = isMarked;
        string name = isMarked ? "Rename or remove the bookmark" : "Add a bookmark";
        AutomationProperties.SetName(bookmarkButton, name);
        ToolTip.SetTip(bookmarkButton, isMarked ? name : $"{name}, to find this again from the " +
            "navigation pane or the Navigate menu. It changes nothing that is heard.");
        // Undo, or typing in the text, can have taken it away, or its entry.
        if(bookmarkPopup.IsOpen &&
           ((Control)bookmarkPopup.Child).DataContext is ScriptEntry named &&
           !(named.IsMarked && Document.Entries.Contains(named))) {
            bookmarkPopup.IsOpen = false;
        }

        bool canMove = SelectedComment is not null || current is not (null or OptionsEntry);
        foreach(Control control in new Control[] {
            moveUpButton, moveDownButton, deleteButton, this.FindControl<Border>("DeleteDivider"),
        }) {
            control.IsVisible = canMove;
        }
        moveUpButton.IsEnabled = CanMoveCurrent(-1);
        moveDownButton.IsEnabled = CanMoveCurrent(1);
        deleteButton.IsEnabled = CanDeleteCurrent;

        this.FindControl<Border>("PlayStripBorder").IsVisible = HasPlayStrip;
        // It keeps its controls, whatever is typed, until this is another entry.
        object shown = HasPlayStrip ? current : null;
        if(playStrip.Content != shown) playStrip.Content = shown;
    }

    // Whether the current entry is something to hear.
    bool HasPlayStrip => SelectedComment is null && current is { IsComment: false } and
        (SoundEntry or PronunciationEntry or ScriptEntry { IsDialog: true } or
         ScriptEntry { Cue: { IsPause: false } });

    Border ScriptHeading => this.FindControl<Border>("ScriptSection");

    // The heading is TitleRow or ScriptHeading, which have no settings. For the second, what is
    // appended then goes at the start of the script.
    void SelectHeading(Border heading) {
        ShowInPanel(null);
        if(heading == TitleRow) NoteMove(null, new HistoryPlace(null, 0));
        selectedHeading = heading;
        heading.Classes.Set("current", true);
    }

    void MarkCurrent() {
        foreach(ItemsControl list in PageLists) {
            foreach(Control container in list.GetRealizedContainers()) MarkCurrent(list, container);
        }
    }

    void MarkCurrent(ItemsControl list, Control container) {
        container.Classes.Set("current",
            current is not null && list.ItemFromContainer(container) == current);
    }

    // Shows which entries can be heard, are being prepared or have a mistake, and which have had
    // their speech generated or need it again. A change to a character or sound can change this for every
    // entry that uses it.
    void ShowGenerated() {
        readyRuns = live.FindReadyRuns(Document.Entries, problems);
        foreach(ItemsControl list in PageLists) {
            foreach(Control container in list.GetRealizedContainers()) {
                MarkReadiness(list, container);
            }
        }
        speeches.LookQuickly(() => {
            foreach(Control row in entriesList.GetRealizedContainers()) MarkGenerated(row);
            return true;
        });
        IsGenerated = HasSpeech(current);
        ShowPlayable();
        ShowTakesSoon();
    }

    // Shows which takes the dialog in the panel has. The list is only of those that can be heard,
    // and of the one that the dialog uses, even if it has to be generated.
    void ShowTakes() {
        var dialog = SelectedComment is null ? current as ScriptEntry : null;
        keptTakes = dialog is null ? []
            : IsReadOnly ? sampler.FindTakes(dialog) : sampler.CloseGaps(dialog);
        int? used = ReadShownTake().Take;
        // Before there are any, the box is empty, or it would say "1 of 0".
        if(keptTakes.Count == 0) used = null;
        List<int> all = keptTakes.Concat(used is int take ? [take] : [])
                                 .Distinct().Order().ToList();
        isShowingTakes = true;
        if(!Takes.SequenceEqual(all)) {
            Takes.Clear();
            foreach(int number in all) Takes.Add(number);
        }
        ChosenTake = used;
        isShowingTakes = false;
        TakesNote = $"of {keptTakes.Count}";
        HasTakes = keptTakes.Count > 0;
        ShowTakeButtons();
    }

    void ShowTakeButtons() {
        int? used = ReadShownTake().Take;
        // The first take is up to Play.
        CanMakeTake = !IsReadOnly && !IsGenerating &&
                      keptTakes.Count is > 0 and < ScriptParser.MaxTake;
        CanDeleteTake = !IsReadOnly && !IsGenerating && !IsMixPlaying &&
                        used is int take && keptTakes.Contains(take);
    }

    // Returns the dialog in the panel and its take, or null for what there isn't or is a mistake.
    (ScriptEntry Entry, int? Take) ReadShownTake() {
        if(SelectedComment is not null || current is not ScriptEntry { IsDialog: true } entry) {
            return (null, null);
        }
        return (entry, entry.Take.Trim() == "" ? 1 : ScriptParser.ReadTake(entry.Take));
    }

    // Uses the take that the user has chosen in the panel, and plays it once. While the script
    // plays, it is only heard in that. This never generates any.
    void ChooseTake() {
        (ScriptEntry entry, int? used) = ReadShownTake();
        if(IsReadOnly || entry is null || ChosenTake is not int take || take == used) return;
        entry.Take = take == 1 ? "" : $"{take}";
        // This is once Refresh has been called for that.
        Dispatcher.UIThread.Post(() => {
            if(!IsMixPlaying) _ = SayTakeAsync();
        });
    }

    // Generates another take of the dialog in the panel, and plays it once. That uses the user's
    // minutes, so nothing but this button does it.
    async void OnNewTake(object sender, RoutedEventArgs e) {
        // The dialog can have changed since they were last looked for.
        ShowTakes();
        if(!CanMakeTake) return;
        StopPlaying();
        PauseMix(goToEntry: false);
        ReadShownTake().Entry.Take = $"{keptTakes[^1] + 1}";
        await PlaySpeechAsync(isOnce: true);
    }

    // Plays the dialog in the panel once, even if Repeat is on, unless it would have to be
    // generated.
    async Task SayTakeAsync() {
        if(IsReadOnly || !HasSpeech(current)) return;
        StopPlaying();
        await PlaySpeechAsync(isOnce: true);
    }

    // Asks which takes of the whole script to delete, and does it as one step of the history. Its
    // synthesized sounds can go too, which is no step, as they are only made again.
    async void OnDeleteTakes(object sender, RoutedEventArgs e) {
        if(FindAllTakes() is not ScriptTakes found) return;
        // What it has now, and what is kept of it as it was saved.
        List<string> recipes = FindRecipes(Document).Union(savedRecipes).ToList();
        TakeTotals kept;
        try {
            kept = recipes.Count > 0 ? synths.Measure(recipes) : null;
        } catch(Exception ex) when(IsFileError(ex)) {
            status.Text = $"Couldn't look for the synthesized sounds. {ex.Message}";
            return;
        }
        var dialog = new DeleteTakesWindow(found, kept);
        if(!await dialog.ShowDialog<bool>(this)) return;
        status.Text = "";
        if(dialog.DeletesUnused || dialog.DeletesAll) DeleteTakes(found, dialog.DeletesAll);
        if(!dialog.DeletesSounds) return;

        // Closing the script would keep them again, and so would what is still being kept.
        savedRecipes = [];
        await keeping;
        foreach(string recipe in recipes) sounds.Forget(recipe);
        UpdateMixSoon();
        string message = "Deleted the synthesized sounds of this script. They are made again " +
                         "when they are needed.";
        status.Text = string.IsNullOrEmpty(status.Text) ? message : $"{status.Text} {message}";
    }

    // Does that if there is no speech, but maybe synthesized sounds, which "all" has the totals of.
    // Nothing is lost with those.
    async Task DeleteSoundsAsync(TakeTotals all) {
        if(all.Count == 0) {
            status.Text = "There are no takes to delete.";
            return;
        }
        string count = DeleteAllTakesWindow.DescribeSounds(all);
        string answer = await MessageWindow.AskAsync(this, "Delete the synthesized sounds?",
            $"There are no takes, but {count} on this computer. They are made again when a " +
            "script needs them, which is free.", ["Delete", "Cancel"], danger: "Delete");
        if(answer != "Delete") return;
        savedRecipes = [];
        speeches.DeleteAll();
        status.Text = $"Deleted {count}.";
    }

    // Asks before it deletes the speech of every script there has been, with or without this one's.
    // It can't be undone.
    async void OnDeleteAllTakes(object sender, RoutedEventArgs e) {
        if(FindAllTakes() is not ScriptTakes own) return;
        bool isKept = false;
        try {
            IReadOnlySet<string> ownNames = own.FileNames.Concat(
                SynthStore.FileNames(FindRecipes(Document))).ToHashSet();
            TakeTotals all = speeches.MeasureAll(), others = speeches.MeasureAll(ownNames);
            TakeTotals allSounds = speeches.MeasureSounds(),
                       otherSounds = speeches.MeasureSounds(ownNames);
            if(all.Count == 0) {
                await DeleteSoundsAsync(allSounds);
                return;
            }
            var warning = new DeleteAllTakesWindow(all, others, own.MistakenCount, allSounds,
                                                   otherSounds);
            if(!await warning.ShowDialog<bool>(this)) return;
            isKept = warning.KeepsScript;
            // Closing the script would keep its sounds again.
            if(!isKept) savedRecipes = [];
            string count = DeleteTakesWindow.Count((isKept ? others : all).Count, true);
            status.Text = isKept ? $"Deleted {count}. Those of this script are still here."
                                 : $"Deleted {count}, from all scripts.";
            speeches.DeleteAll(isKept ? ownNames : null);
        } catch(Exception ex) when(IsFileError(ex)) {
            status.Text = $"Couldn't delete all the takes. {ex.Message}";
        }
        // The rest is only for this script. Some can have gone even if there was a problem.
        if(isKept && own.MistakenCount == 0) return;
        if(!isKept) history.ForgetEffects();
        history.Do(() => {
            if(!isKept) {
                foreach(ScriptEntry entry in Document.Entries) entry.WasGenerated = false;
            }
            takes.SettleRestored(Document);
        }, description: "Go back to the first takes");
        Refresh();
        ShowTakes();
    }

    // Stops the audio and returns the takes of the script, or null if they can't be found.
    ScriptTakes FindAllTakes() {
        StopPlaying();
        PauseMix(goToEntry: false);
        // Everything has to be read as it is now.
        history.Break();
        try {
            return sampler.FindAllTakes(Document);
        } catch(Exception ex) when(IsFileError(ex)) {
            status.Text = $"Couldn't look for the takes. {ex.Message}";
            return null;
        }
    }

    // Deletes the unused takes, or all of them if "isAll" is true.
    void DeleteTakes(ScriptTakes found, bool isAll) {
        int count = found.Unused.Count + (isAll ? found.Used.Count : 0);
        string what = (isAll && count > 1 ? "all " : "") + DeleteTakesWindow.Count(count, isAll);
        try {
            history.DoWithEffect(() => found.Delete(isAll), $"Delete {what}");
        } catch(Exception ex) when(IsFileError(ex)) {
            status.Text = $"Couldn't delete the takes. {ex.Message}";
            return;
        }
        Refresh();
        ShowTakes();
        status.Text = $"Deleted {what}. Until you close the script, Edit > Undo brings " +
                      $"{(count == 1 ? "it" : "them")} back.";
    }

    async void OnDeleteTake(object sender, RoutedEventArgs e) {
        (ScriptEntry entry, int? take) = ReadShownTake();
        if(!CanDeleteTake) return;
        StopPlaying();
        try {
            history.DoWithEffect(() => sampler.DeleteTake(entry), $"Delete take {take}");
        } catch(Exception ex) when(ex is TaskAgiException || IsFileError(ex)) {
            status.Text = $"Couldn't delete take {take}. {ex.Message}";
            return;
        }
        Refresh();
        ShowTakes();
        status.Text = "";
        await SayTakeAsync();
        // Playing it clears this, or says what is wrong.
        if(status.Text is null or "") {
            status.Text = $"Deleted take {take}. Edit > Undo brings it back.";
        }
    }

    // Does that once, however often this is called before then, and after what the user does in the
    // meantime, because it looks for many files.
    void ShowTakesSoon() {
        if(isTakesDue) return;
        isTakesDue = true;
        Dispatcher.UIThread.Post(() => {
            isTakesDue = false;
            if(IsVisible) ShowTakes();
        }, DispatcherPriority.Background);
    }

    // Shows whether the pronunciation or the sound in the panel, or the sound of the cue there, can
    // be played. A sound that has been started can always be paused, even if its file has gone.
    void ShowPlayable() {
        ShowCanPlay();
        ShowPlayCost();
    }

    // Shows beside Play whether it is free, or about how many minutes it uses. There is nothing if
    // it can't be played.
    void ShowPlayCost() {
        double? minutes = current switch {
            null or { IsComment: true }                 => null,
            SoundEntry or ScriptEntry { Cue: not null } => CanPlaySound ? 0 : null,
            ScriptEntry dialog                          => sampler.FindMinutes(dialog),
            PronunciationEntry pronunciation => sampler.FindMinutes(pronunciation, Document),
            VoiceEntry character => sampler.FindMinutes(character, SampleDialog, Document),
            _                    => null,
        };
        IsPlayFree = minutes == 0;
        // An example has the speech of its dialogs, and never uses the user's minutes for the rest.
        bool isMissing = IsReadOnly && minutes > 0;
        string about = minutes < 0.01 ? "less than 0.01" : $"about {minutes:0.00}";
        PlayCost = minutes is null ? ""
            : IsPlayFree ? "Free"
            : isMissing ? "No speech"
            : minutes < 0.01 ? "<0.01 min" : $"~{minutes:0.00} min";
        PlayCostTip = minutes is null ? null
            : current is SoundEntry or ScriptEntry { Cue: not null }
                ? "Sounds never use your TaskAGI minutes."
            : IsPlayFree
                ? "This has been generated already, so playing it uses none of your TaskAGI " +
                  "minutes."
            : isMissing
                ? "This hasn't been generated, and an example never uses your TaskAGI minutes."
            : $"This has to be generated first, which uses {about} of your TaskAGI minutes. Then " +
              "it is free to play, until you change something that TaskAGI is sent.";
    }

    void ShowCanPlay() {
        if(current is PronunciationEntry pronunciation) {
            ReadSample(out string mistake);
            CanPlaySound = mistake is null;
            string name = DialogSampler.FindSpeaker(pronunciation, Document)?.Name;
            PlaySoundTip = CanPlaySound
                ? $"Hear {name} say this again and again, until you stop it. It uses your " +
                  "TaskAGI quota the first time, and again only if you change it."
                : $"This can't be played. {mistake}";
            return;
        }
        if(current is not (SoundEntry or ScriptEntry { Cue: not null })) return;
        var sample = (SoundSample)ReadSample(out string problem);
        if(sample is not null && SoundSampler.IsFile(sample.Path) && !files.Exists(sample.Path)) {
            problem = $"There is no file '{sample.Path}'.";
        }
        CanPlaySound = problem is null || IsSampleStarted;
        PlaySoundTip = CanPlaySound ? "Hear this with the settings below, or pause it"
                                    : $"This can't be played. {problem}";
    }

    void MarkGenerated(Control container) {
        if(entriesList.ItemFromContainer(container) is not ScriptEntry entry) return;
        SpeechState state = sampler.GetState(entry);
        // The entry being typed in can match other speech for a moment, on the way to something
        // longer. That isn't speech of its own.
        if(state == SpeechState.Generated && entry != current) entry.WasGenerated = true;
        container.Classes.Set("generated", state == SpeechState.Generated);
        container.Classes.Set("outofdate", state == SpeechState.OutOfDate);
    }

    void MarkReadiness(ItemsControl list, Control container) {
        if(list.ItemFromContainer(container) is not TextEntry entry) return;
        Readiness readiness =
            ScriptDocumentChecker.GetReadiness(entry, Document, problems, Folder, files);
        container.Classes.Set("ready", readiness == Readiness.Ready);
        container.Classes.Set("comment", entry.IsComment);
        // Some mistakes are only found when the file of a sound is read.
        container.Classes.Set("mistake", readiness == Readiness.Mistake ||
            entry is ScriptEntry block && live.StateOf(block) == MixState.Mistake);
        bool isJoined = false;
        container.Classes.Set("mixed", entry is ScriptEntry line
            ? readyRuns.TryGetValue(line, out isJoined) : live.IsReady(entry));
        container.Classes.Set("joined", isJoined);
        if(entry is VoiceEntry or SoundEntry) MarkLoudness(container, entry);
        if(entry is SoundEntry sound) MarkFolding(container, sound);
        MarkLimit(container, entry);
    }

    // Whether the lines of the entry's recipe are hidden.
    bool IsFolded(TextEntry entry) {
        return entry is SoundEntry { Folded: not null } sound && folded.Contains(sound);
    }

    // Whether that position of the entry's text is in a recipe that is hidden.
    bool IsHidden(TextEntry entry, int position) {
        if(!IsFolded(entry)) return false;
        FoldedSound shown = ((SoundEntry)entry).Folded;
        return position > shown.NameEnd && !shown.Shows(position, 0);
    }

    // Shows whether the row has a recipe whose lines can be hidden, and hides them if they are.
    void MarkFolding(Control container, SoundEntry sound) {
        container.Classes.Set("foldable", sound.Folded is not null);
        container.Classes.Set("folded", IsFolded(sound));
    }

    void OnToggleFold(object sender, RoutedEventArgs e) {
        var sound = (SoundEntry)((Control)sender).DataContext;
        SetFolded(sound, !folded.Contains(sound));
    }

    // Shows the lines of the entry's recipe if they are hidden. This is only for what has to be
    // seen or typed there, as the comment and the name have boxes of their own.
    public void Unfold(TextEntry entry) {
        if(IsFolded(entry)) SetFolded((SoundEntry)entry, false);
    }

    // Shows or hides the lines of the sound's recipe. The Edit menu then works on what took the
    // place of the box that had the cursor last.
    void SetFolded(SoundEntry sound, bool isFolded) {
        bool isLast = lastTextBox?.DataContext == sound;
        bool hadFocus = isLast && lastTextBox.IsFocused;
        int position = isLast ? CaretOf(lastTextBox) : 0;
        if(isFolded) {
            folded.Add(sound);
        } else {
            folded.Remove(sound);
        }
        if(RowOf(sound) is not Control row) return;
        MarkFolding(row, sound);
        if(isFolded && sound.Folded is FoldedSound shown &&
           CurrentComment() is { } panel && panel.Entry == sound &&
           !shown.Shows(panel.Comment.Start, panel.Comment.Length)) {
            entryPanel.Content = sound;
            ShowPanelTop();
        }
        UpdateLayout();
        if(!isLast || BoxAt(sound, position) is not TextBox box) return;
        lastTextBox = box;
        box.CaretIndex = RangeIn(box, position, position).End;
        if(hadFocus) box.Focus();
    }

    // Puts what was typed or pasted in the comment or the name of a sound whose recipe is hidden in
    // the script, as far as it can go there without changing the recipe.
    void ChangeFolded(FoldedBox box) {
        string typed = box.Text ?? "";
        if(typed == (box.Shown ?? "") || IsReadOnly ||
           box.DataContext is not SoundEntry { Folded: FoldedSound shown } sound) {
            return;
        }
        (string fitted, int position) = box.IsName
            ? FoldedSound.FitName(typed, box.CaretIndex)
            : FoldedSound.FitComment(typed, box.CaretIndex);
        string text = box.IsName ? shown.ReplaceName(sound, fitted)
                                 : shown.ReplaceComment(sound, fitted, box.IsBelow);
        if(text is null) {
            status.Text = "A name can't start a comment, because the recipe would be part of it.";
            box.Text = box.Shown;
            return;
        }
        if(box.IsName && typed.Contains(':')) {
            status.Text = "A name can't have a colon, because that is where it ends.";
        }
        // Another comment can still be typed in place of one that is gone.
        bool isStarting = !box.IsName && fitted == "";
        box.Take(() => sound.Text = text, isStarting ? typed : fitted, position);
        trail.Stay();
        NoteSpotSoon();
    }


    // Folding the sections

    bool IsSectionFolded(string section) => foldedSections.Contains(section);

    // Whether the entry, which can be null, is in a section that is folded.
    bool IsInFolded(TextEntry entry) {
        return entry is not null && IsSectionFolded(BlankLines.SectionOf(entry));
    }

    // Shows what is under the heading, for whatever has to be seen or changed there.
    void OpenSection(string section) {
        if(IsSectionFolded(section)) FoldSections([section], false);
    }

    void OnFoldSection(object sender, RoutedEventArgs e) {
        var section = (string)((Control)sender).Tag;
        IInputElement before = focusedBeforeFold;
        focusedBeforeFold = null;
        FoldSections([section], !IsSectionFolded(section));
        // A click leaves the cursor where it was, if that can still be seen.
        if(before is Control { IsEffectivelyVisible: true } control) control.Focus();
    }

    void OnViewMenuOpened(object sender, RoutedEventArgs e) {
        if(e.Source != sender) return;
        this.FindControl<MenuItem>("FoldAllItem").Header =
            AreAllFolded ? "Un_fold All Sections" : "_Fold All Sections";
    }

    bool AreAllFolded => sections.Keys.All(
        section => IsSectionFolded(section) || !SectionOf(section).IsVisible);

    // This is once the menu has given the focus back.
    void OnFoldAll(object sender, RoutedEventArgs e) => Dispatcher.UIThread.Post(
        () => FoldSections(sections.Keys, !AreAllFolded), DispatcherPriority.Background);

    // Leaves only the headings of the sections, or shows what is under them again. This is only
    // about the window, so it isn't a change to the script.
    void FoldSections(IReadOnlyCollection<string> which, bool isFolded) {
        if(isFolded) {
            LeaveSections(which);
            foldedSections.UnionWith(which);
        } else {
            foldedSections.ExceptWith(which);
        }
        ShowFolding();
        KeepFolding();
    }

    // Takes the user out of the sections, so that nothing can be typed, pasted, replaced or deleted
    // in them once they are out of sight.
    void LeaveSections(IReadOnlyCollection<string> which) {
        bool IsIn(TextEntry entry) =>
            entry is not null && which.Contains(BlankLines.SectionOf(entry));
        if(match is not null && IsIn(match.Entry)) ForgetMatch();
        foreach(string section in which) {
            if(sections[section].Content.IsKeyboardFocusWithin) sections[section].Fold.Focus();
        }
        if(IsIn(lastTextBox?.DataContext as TextEntry)) lastTextBox = null;
        if(IsIn(current) || lastBlank is not null &&
                            which.Contains(BlankLines.SectionOf(GapOf(lastBlank)))) {
            ShowInPanel(null);
        }
    }

    static string CountProblems(int count) => count == 1 ? "1 problem" : $"{count:N0} problems";

    // Shows which sections are folded, with how many entries and mistakes those have. Comments
    // aren't counted.
    void ShowFolding() {
        foreach((string section, (Control content, Button fold, TextBlock count)) in sections) {
            bool isFolded = IsSectionFolded(section);
            content.IsVisible = !isFolded;
            fold.Classes.Set("shut", isFolded);
            int mistakes = !isFolded ? 0 : problems.Count(
                problem => problem.Item is TextEntry entry &&
                           BlankLines.SectionOf(entry) == section);
            string hidden = mistakes == 0 ? "" : CountProblems(mistakes);
            this.FindControl<TextBlock>($"{section}Mistakes").Text = hidden;
            this.FindControl<Border>($"{section}Bar").IsVisible = mistakes > 0;
            string name = isFolded ? "Show" : "Fold";
            AutomationProperties.SetName(
                fold, $"{name} {section}{(mistakes == 0 ? "" : $", {hidden}")}");
            ToolTip.SetTip(fold, isFolded ? "Show what is in this section"
                                          : "Fold this section, so that only its heading is left");
            count.Text = isFolded ? CountEntries(section) : "";
        }
    }

    string CountEntries(string section) {
        (IEnumerable<TextEntry> entries, string one, string many) = section switch {
            "Metadata"       => (Document.Metadata, "field", "fields"),
            "Voices"         => (Document.Voices, "character", "characters"),
            "Sounds"         => (Document.Sounds, "sound", "sounds"),
            "Pronunciations" => ((IEnumerable<TextEntry>)Document.Pronunciations,
                                 "pronunciation", "pronunciations"),
            _                => (Document.Entries, "entry", "entries"),
        };
        int count = entries.Count(entry => !entry.IsComment && entry.Text.Trim() != "");
        return string.Create(CultureInfo.InvariantCulture,
                             $"{count:N0} {(count == 1 ? one : many)}");
    }

    // Remembers it for the script on this computer. An example always opens with everything shown.
    void KeepFolding() {
        if(path is null || IsReadOnly) return;
        WindowSettings?.WriteFoldedSections(Path.GetFullPath(path), foldedSections);
    }


    // Shows where the limiter steps in, once that has been found.
    void MarkLimits() {
        if(!IsVisible) return;
        foreach(ItemsControl list in PageLists) {
            foreach(Control container in list.GetRealizedContainers()) {
                if(list.ItemFromContainer(container) is TextEntry entry) {
                    MarkLimit(container, entry);
                }
            }
        }
    }

    void MarkLimit(Control container, TextEntry entry) {
        LimitInfo limit = live.LimitOf(entry);
        container.Classes.Set("limited", limit is not null);
        SetLimitTip(container, limit is null ? null : DescribeLimit(entry, limit));
    }

    // Returns what the limiter does to the entry, and how to avoid it.
    static string DescribeLimit(TextEntry entry, LimitInfo limit) {
        string percent = limit.Percent < 1 ? "less than 1" : Whole(limit.Percent);
        (string what, string when) = entry switch {
            VoiceOptionsEntry              => ("the voices", "any of them speaks"),
            SoundOptionsEntry              => ("the sounds", "any of them plays"),
            OptionsEntry                   => (Mix(), "anything plays"),
            VoiceEntry                     => ("this voice", "it speaks"),
            SoundEntry                     => ("this sound", "it plays"),
            ScriptEntry { IsDialog: true } => (Mix(), "this is spoken"),
            _                              => (Mix(), "this plays"),
        };
        string tip = limit switch {
            { IsAlone: true } when entry is OptionsEntry =>
                "At least one of the sounds is too loud when it is played by itself, so the " +
                "limiter turns it down.",
            { IsAlone: true } =>
                $"Played by itself, this is too loud: the limiter turns it down for {percent}% " +
                "of the time.",
            _ => $"Too loud: the limiter turns {what} down for {percent}% of the time that {when}.",
        };
        if(!limit.IsFixable) {
            return tip + " Even a volume of 0% here wouldn't avoid that, because the rest is too " +
                         "loud without it.";
        }
        return tip + (limit.Volume < 1 ? " Only a volume of 0% here would avoid that."
                         : $" A volume of {Whole(limit.Volume)}% or less here would avoid that.");

        string Mix() => limit.IsOnlySounds ? "the sounds" : "the whole mix";
        static string Whole(double value) {
            return Math.Round(value).ToString(CultureInfo.InvariantCulture);
        }
    }

    // Shows how loud a voice or a sound is, next to the character who speaks the most.
    void MarkLoudness(Control container, TextEntry entry) {
        EntryLoudness loudness = live.LoudnessOf(entry);
        container.Classes.Set("partial", loudness?.Missing > 0);
        if(loudness is null) {
            SetLoudnessText(container, entry.Content.Trim() == "" ? "" : "–");
            SetLoudnessTip(container, entry is VoiceEntry
                ? "This will show how loud the voice is, once its dialogs have speech"
                : "This will show how loud the sound is, once it can be played and a dialog has " +
                  "speech to compare it with");
            return;
        }
        SetLoudnessText(container, Percent(loudness.Percent));
        string tip = loudness.Main == entry
            ? "This character speaks the most, so the other voices and the sounds are compared " +
              "with it."
            : $"This sounds {Percent(loudness.Percent)} as loud as " +
              $"{((VoiceEntry)loudness.Main).Name}, who speaks the most.";
        tip += " The volumes of single dialogs and cues aren't counted.";
        if(entry is VoiceEntry && Percent(loudness.Quietest) != Percent(loudness.Loudest)) {
            tip += $" Its dialogs go from {Percent(loudness.Quietest)} to " +
                   $"{Percent(loudness.Loudest)}.";
        }
        if(loudness.Missing > 0) {
            tip += loudness.Missing == 1
                ? " 1 dialog without speech is left out."
                : $" {loudness.Missing} dialogs without speech are left out.";
        }
        SetLoudnessTip(container, tip);

        static string Percent(double value) {
            return Math.Round(value).ToString(CultureInfo.InvariantCulture) + "%";
        }
    }

    bool HasSpeech(object item) => item is ScriptEntry entry && sampler.IsGenerated(entry);

    // Tidies up the entry after another is clicked. A line of the lists that has been emptied is
    // taken away, unless the script needs it: then it gets back "text", what it was before.
    void FinishLine(TextEntry entry, string text) {
        // Undo can have taken it away.
        if(entry == current || !Document.ListOf(entry).Contains(entry)) return;
        if(entry is OptionsEntry options) {
            history.Amend(options.Finish);
            return;
        }
        if(entry is ScriptEntry { IsUnfinished: true } cue) {
            history.Amend(() => {
                cue.Finish();
                FillIn();
            });
        }
        if(entry.Text.Trim() != "") return;
        // An empty one stays in the script, unless it looks like a blank line, which it isn't.
        if(entry is ScriptEntry { HasFile: var hasFile } && (hasFile || blanks is null)) return;
        if(Document.IsUsed(entry)) {
            history.Amend(() => entry.Text = text);
            status.Text = $"'{text}' was put back, because the script uses it.";
        } else {
            history.Amend(() => Document.ListOf(entry).Remove(entry));
        }
    }

    // Closes the options and cues that are still being typed, and lists what is new.
    void FinishEntries() {
        history.Amend(() => {
            Document.Options.Finish();
            Document.VoiceOptions.Finish();
            Document.SoundOptions.Finish();
            foreach(ScriptEntry entry in Document.Entries.ToList()) entry.Finish();
            FillIn();
        });
    }

    // Names are only listed once the user has finished typing them, which is when they leave.
    void OnAnyLostFocus(object sender, RoutedEventArgs e) {
        if(!IsEntryBox(e.Source)) return;
        var box = (TextBox)e.Source;
        // The selection has gone by now, but the cursor is still at one end of where it was.
        if(match is not null && match.Entry == box.DataContext) {
            (int start, int end) = RangeIn(box, match.Start, match.End);
            if(box.CaretIndex != start && box.CaretIndex != end) ForgetMatch();
        }
        if(box is FoldedBox part) {
            ChangeFolded(part);
            part.Leave();
        }
        if(box.DataContext == current) {
            currentText = current.Text;
            currentPosition = CaretOf(box);
        }
        FillIn();
        Dispatcher.UIThread.Post(() => ShowCompletions());
    }

    // Lists any new characters and sounds that the script names, and gives the characters voices.
    void FillIn() {
        if(IsReadOnly) return;
        int sounds = Document.Sounds.Count;
        List<string> added = [];
        history.Amend(() => {
            Document.AddMissing();
            added = VoiceDefaults.Apply(Document)
                .Select(voice => $"{voice.Name} has the voice {voice.Voice}")
                .Concat(Document.Sounds.Skip(sounds).Select(sound => $"{sound.Name} needs a file"))
                .ToList();
        });
        if(added.Count == 0) return;
        status.Text = "Added: " + string.Join(", ", added);
        SelectInPanel();
    }

    // Selects the character or sound of the current entry in the panel's list, which couldn't do
    // that before it was listed.
    void SelectInPanel() {
        foreach(ComboBox list in entryPanel.GetVisualDescendants().OfType<ComboBox>()) {
            // Those of the other kinds of entry are kept, but aren't about anything.
            if(list.IsEditable || list.DataContext is null) continue;
            list.SetCurrentValue(ComboBox.SelectedItemProperty,
                                 list.DataContext is SoundCue cue
                                     ? cue.Sound
                                     : (current as ScriptEntry)?.Speaker);
        }
    }

    void OnAnyTextChanged(object sender, TextChangedEventArgs e) {
        if(!IsEntryBox(e.Source)) return;
        var box = (TextBox)e.Source;
        var entry = (TextEntry)box.DataContext;
        if(box is FoldedBox part) {
            ChangeFolded(part);
        } else if(box.IsFocused) {
            trail.Stay();
            NoteSpotSoon();
            Dispatcher.UIThread.Post(() => {
                if(MakeBlank(entry)) return;
                SplitEntry(box, entry);
                ShowCompletions();
            });
        } else if(entry == current) {
            currentPosition = MovePosition(currentText, entry.Text, currentPosition);
            currentText = entry.Text;
            box.CaretIndex = currentPosition;
        }
        // Rewrapping a comment above a cue can put the old position inside the comment.
        if(entry == current) ShowPanelKind();
    }

    // Returns where a position in the text "before" is in "after", which differs from it in one
    // place.
    static int MovePosition(string before, string after, int position) {
        int same = before.AsSpan().CommonPrefixLength(after);
        if(position <= same) return position;
        return Math.Clamp(position + after.Length - before.Length, same, after.Length);
    }

    // A brace at the start of a line is the start of a sound, which has an entry of its own. In an
    // empty entry there is nothing to do, as the entry turns into a cue by itself.
    // The same goes for the space that makes a heading of the signs before it.
    void OnEntryTextInput(object sender, TextInputEventArgs e) {
        if(e.Text is not ("{" or " ") || !IsEntryBox(e.Source)) return;
        var box = (TextBox)e.Source;
        var entry = (ScriptEntry)box.DataContext;
        if(e.Text == " ") {
            // Anything in history.Do is a step of its own, so most spaces mustn't get that far.
            if(box.SelectionStart != box.SelectionEnd || box.Text != entry.Text ||
               !ScriptDocument.StartsDivision(entry, box.CaretIndex)) {
                return;
            }
            ScriptEntry division = null;
            history.Do(() => division = Document.StartDivision(entry, box.CaretIndex));
            e.Handled = true;
            GoToEntry(division, division.Text.Length);
            return;
        }
        if(box.SelectionStart != box.SelectionEnd || entry.Text.Trim() == "") return;
        // Positions in the box are only right for the entry's text if they are the same.
        if(box.Text != entry.Text) return;
        // This is for a brace that starts a line.
        string before = entry.Text[..box.CaretIndex];
        if(before[(before.LastIndexOf('\n') + 1)..].Trim() != "") return;

        ScriptEntry cue = null;
        history.Do(() => cue = Document.StartCue(entry, box.CaretIndex));
        if(cue is null) return;
        e.Handled = true;
        GoToEntry(cue, cue.Text.Length);
    }

    // Some of what starts a comment, or is typed after one, needs more than the letter.
    void OnCommentTextInput(object sender, TextInputEventArgs e) {
        if(string.IsNullOrEmpty(e.Text) || !IsEntryBox(e.Source)) return;
        var box = (TextBox)e.Source;
        var entry = (TextEntry)box.DataContext;
        if(CanEditAtCaret(box, entry)) {
            e.Handled = Retype(box, entry,
                               CommentTyping.Type(Document, entry, CaretOf(box), e.Text));
        }
    }

    // Whether what is typed can be put in the entry's text instead of the box. Positions in the box
    // are only right for that if they have the same.
    bool CanEditAtCaret(TextBox box, TextEntry entry) {
        string shown = box is FoldedBox part ? part.Shown : entry.Text;
        return !IsReadOnly && box.SelectionStart == box.SelectionEnd && box.Text == shown;
    }

    // Gives the entry in the box the text, with the cursor at the position, as one step to undo.
    // Returns false if there is none. Unlike GoToEntry, this scrolls no more than typing does.
    bool Retype(TextBox box, TextEntry entry, (string Text, int Position)? typed) {
        if(typed is not (string text, int position)) return false;
        if(text != entry.Text) history.Do(() => entry.Text = text);
        PutCursor(box, entry, position);
        return true;
    }

    // Puts the cursor at that position in the text of the entry that the box is for. In a sound
    // whose recipe is hidden, that can be in the other box.
    void PutCursor(TextBox box, TextEntry entry, int position) {
        if(box is FoldedBox && BoxAt(entry, position) is TextBox other && other != box) {
            other.Focus();
            box = other;
        }
        box.CaretIndex = RangeIn(box, position, position).End;
    }

    // Moves between the visible boxes while keeping the hidden lines out of the caret order.
    // Returns whether there is no more to do.
    bool UseFoldedKey(Key key, FoldedBox box, SoundEntry sound) {
        if(RowOf(sound) is not Control row) return false;
        bool hasSelection = box.SelectionStart != box.SelectionEnd;
        bool atStart = box.CaretIndex == 0 && !hasSelection;
        bool atEnd = box.CaretIndex == (box.Text?.Length ?? 0) && !hasSelection;
        bool back = key == Key.Left && atStart || key == Key.Up && IsOnLine(box, 0);
        bool forward = key == Key.Right && atEnd || key == Key.Down && IsOnLine(box, ^1);
        if(back || forward) {
            var boxes = row.GetVisualDescendants().OfType<FoldedBox>()
                           .Where(other => other.IsVisible).ToList();
            int to = boxes.IndexOf(box) + (back ? -1 : 1);
            if(to >= 0 && to < boxes.Count) {
                FoldedBox other = boxes[to];
                string text = other.Text ?? "";
                int point = key == Key.Left ? text.Length : 0;
                if(key == Key.Up) point = Math.Min(text.Length,
                    text.LastIndexOf('\n') + 1 + box.CaretIndex);
                if(key == Key.Down) {
                    int lineEnd = text.IndexOf('\n');
                    int lineStart = (box.Text ?? "").LastIndexOf('\n') + 1;
                    int column = Math.Max(0, box.CaretIndex - lineStart);
                    point = Math.Min(lineEnd < 0 ? text.Length : lineEnd, column);
                }
                other.Focus();
                other.CaretIndex = point;
                return true;
            }
        }
        if(!box.IsName && box.Shown is null && key is Key.Enter or Key.Back && atEnd) {
            FoldedBox name = row.GetVisualDescendants().OfType<FoldedBox>()
                                .First(other => other.IsName);
            name.Focus();
            name.CaretIndex = box.IsBelow ? name.Text?.Length ?? 0 : 0;
            return true;
        }
        if(UseCommentKey(key, box, sound)) return true;
        // Enter over a selection in a comment goes on with a line of its own.
        return key == Key.Enter && (box.IsName || !hasSelection) || key == Key.Delete && atEnd;
    }

    // Does what Enter, Backspace and Delete do differently in and around a comment that is part of
    // an entry. Returns whether that was anything.
    bool UseCommentKey(Key key, TextBox box, TextEntry entry) {
        if(key is not (Key.Enter or Key.Back or Key.Delete) || !CanEditAtCaret(box, entry)) {
            return false;
        }
        int caret = CaretOf(box);
        if(key == Key.Enter) {
            if(Retype(box, entry, CommentTyping.Enter(entry, caret))) return true;
            // A new line in the box under a hidden recipe would be more of the comment.
            if(box is not FoldedBox { IsBelow: true, Shown: not null }) return false;
            AddUnderComment(entry);
            return true;
        }
        if(key == Key.Back && Retype(box, entry, CommentTyping.Backspace(entry, caret))) {
            return true;
        }
        if(!CommentTyping.BreaksName(Document, entry, key == Key.Back ? caret - 1 : caret)) {
            return false;
        }
        string name = entry is VoiceEntry voice ? voice.Name : ((SoundEntry)entry).Name;
        status.Text = $"'{name}' has to stay on a line of its own, apart from the comment. To " +
                      "delete the comment, select all of it.";
        return true;
    }

    // A blank line ends an entry of the script, and a new line ends one of the lists or a sound. So
    // typing or pasting one makes a new entry of what comes after it, with the character's name if
    // it is a dialog, and moves the cursor there.
    void SplitEntry(TextBox box, TextEntry entry) {
        if(!Document.ListOf(entry).Contains(entry)) return;
        // Pasted text can have Windows line endings, which the entry's text doesn't.
        string beforeCaret = (box.Text ?? "")[..box.CaretIndex];
        int caret = beforeCaret.ReplaceLineEndings("\n").Length;
        if(!ScriptDocument.CanSplit(entry)) return;
        IReadOnlyList<(TextEntry Entry, int Start, int Added)> pieces = [];
        string problem = null;
        (TextEntry piece, int start, int added) = (null, 0, 0);
        BlankGap gap = null;
        // As many new lines as were typed after what is there are as many blank lines.
        string typed = beforeCaret.ReplaceLineEndings("\n");
        int lines = typed[typed.TrimEnd().Length..].Count(c => c == '\n');
        history.Do(() => {
            pieces = entry is ScriptEntry script ? sampler.Split(script, out problem)
                                                 : Document.Split(entry);
            (piece, start, added) = pieces.Last(p => p.Start <= caret);
            if(blanks is not null && piece != entry && piece.Text.Trim() == "") {
                gap = blanks.Replace(piece, lines);
            }
        });
        if(gap is not null) {
            GoToBlank(gap, lines - 1);
        } else {
            GoToEntry(piece, caret - start + added);
        }
        if(problem is not null) {
            status.Text = $"The parts have to be generated again, because {problem}.";
        }
    }

    // Makes the keys that would cross a blank line in a page of text cross from one entry to the
    // next, and the keys of the list of what a block can start with work.
    void OnEntryKeyDown(object sender, KeyEventArgs e) {
        if(e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.Control &&
           IsEntryBox(e.Source) && e.Source is TextBox commentBox) {
            e.Handled = ExitComment(commentBox, (TextEntry)commentBox.DataContext);
            return;
        }
        if(e.KeyModifiers != KeyModifiers.None || !IsEntryBox(e.Source)) return;
        if(completionPopup.IsOpen && e.Source == completionBox && UseCompletionKey(e.Key)) {
            e.Handled = true;
            return;
        }
        // Tab opens the list if it has anything to offer, even after Escape has closed it, or where
        // the name is already right.
        if(e.Key == Key.Tab && !completionPopup.IsOpen) {
            var (dismissedBefore, askedBefore) = (dismissed, asked);
            var tabbed = (TextEntry)((TextBox)e.Source).DataContext;
            (dismissed, asked) = (default, (tabbed, tabbed.Text));
            ShowCompletions();
            if(completionPopup.IsOpen) {
                e.Handled = true;
                return;
            }
            (dismissed, asked) = (dismissedBefore, askedBefore);
        }
        var box = (TextBox)e.Source;
        var entry = (TextEntry)box.DataContext;
        List<TextEntry> page = Document.Page.Where(other => !IsInFolded(other)).ToList();
        int index = page.IndexOf(entry), length = box.Text?.Length ?? 0;
        bool hasSelection = box.SelectionStart != box.SelectionEnd;
        bool atStart = box.CaretIndex == 0 && !hasSelection;
        bool atEnd = box.CaretIndex == length && !hasSelection;
        // Whether there is nothing of the entry above the box, or under it, for the cursor.
        var part = box as FoldedBox;
        FoldedSound shown = part is null ? null : ((SoundEntry)entry).Folded;
        bool isFirst = part is null || !part.IsBelow && (!part.IsName || shown?.Comment is null);
        bool isLast = part is null || part.IsBelow || part.IsName && shown?.Below is null;
        TextEntry previous = index > 0 ? page[index - 1] : null;
        TextEntry next = index + 1 < page.Count ? page[index + 1] : null;

        bool goesBack = isFirst &&
                        (e.Key == Key.Left && atStart || e.Key == Key.Up && IsOnLine(box, 0));
        bool goesOn = isLast &&
                      (e.Key == Key.Right && atEnd || e.Key == Key.Down && IsOnLine(box, ^1));

        if(blanks is not null) {
            bool isDone = goesBack || goesOn
                ? MoveFrom(stop => stop.Entry == entry, goesBack ? -1 : 1)
                : ChangeBlanksBeside(e.Key, entry, atStart && isFirst, atEnd && part is null);
            if(isDone) {
                e.Handled = true;
                return;
            }
        }
        if(previous is not null && goesBack) {
            Pass(() => GoToEntry(previous, previous.Text.Length));
        } else if(next is not null && goesOn) {
            Pass(() => GoToEntry(next, 0));
        } else if(part is not null && UseFoldedKey(e.Key, part, (SoundEntry)entry)) {
            // It has been done.
        } else if(UseCommentKey(e.Key, box, entry)) {
            // It has been done.
        } else if(entry is OptionsEntry && e.Key == Key.Enter) {
            // There is only one line of these, so this goes on to what is under it.
            if(next is not null) GoToEntry(next, 0);
        } else if(previous is not null && e.Key == Key.Back && atStart && isFirst) {
            // Only what is in sight changes while a recipe is hidden.
            if(part is null || previous.IsComment || previous.Text.Trim() == "") {
                JoinEntries(previous, entry);
            }
        } else if(next is not null && e.Key == Key.Delete && atEnd) {
            JoinEntries(entry, next);
        } else {
            return;
        }
        e.Handled = true;
    }

    // Makes the up and down arrows go from one entry to another while none has the cursor, and
    // Enter put the cursor in the one that is selected.
    void OnRowKeyDown(object sender, KeyEventArgs e) {
        var titleBox = this.FindControl<TextBox>("TitleBox");
        if(e.KeyModifiers != KeyModifiers.None || IsEntryBox(e.Source) ||
           titleBox.IsKeyboardFocusWithin) {
            return;
        }
        if(e.Key == Key.Enter && e.Source == TitleRow) {
            e.Handled = true;
            titleBox.Focus();
            titleBox.CaretIndex = titleBox.Text?.Length ?? 0;
            return;
        }
        if(e.Key == Key.Enter && IsRow(e.Source)) {
            e.Handled = true;
            var entry = (TextEntry)((Control)e.Source).DataContext;
            // The comment comes first in a sound whose recipe is hidden.
            int position = CurrentComment() is { } panel && panel.Entry == entry
                ? panel.Comment.End : entry.Text.Length;
            if(SelectedComment is null && IsFolded(entry)) {
                FoldedSound shown = ((SoundEntry)entry).Folded;
                position = shown.Comment?.Length ?? shown.NameEnd;
            }
            GoToEntry(entry, position);
            return;
        }
        if(e.Key is not (Key.Up or Key.Down)) return;
        e.Handled = true;
        // While it plays, the audio would pause at anything that isn't in the script, and go
        // straight on from what takes no time, so that Up would never get past that.
        List<TextEntry> page = IsMixPlaying ? [.. PartsOfScript]
                                            : Document.Page.Where(
                                                  part => IsShown(part) && !IsInFolded(part))
                                                      .ToList();
        int step = e.Key == Key.Up ? -1 : 1;
        if(!IsMixPlaying && current is not null && IsRow(e.Source) &&
           TryMoveCommentSelection(current, step)) return;
        int index = page.IndexOf(current ?? playback.Entry) + step;
        if(!IsMixPlaying) {
            // The title comes before everything, and the heading of the script just before its first
            // entry.
            int first = page.Count - (IsSectionFolded("Script") ? 0 : Document.Entries.Count);
            Border heading = null;
            if(selectedHeading == ScriptHeading) {
                index = step < 0 ? first - 1 : first;
            } else if(selectedHeading == TitleRow) {
                index = step < 0 ? -1 : 0;
            } else if(index == (step < 0 ? first - 1 : first)) {
                heading = ScriptHeading;
            } else if(index == -1) {
                heading = TitleRow;
            }
            if(heading is not null) {
                heading.BringIntoView();
                Pass(() => heading.Focus());
                return;
            }
        }
        while(IsMixPlaying && index >= 0 && index < page.Count &&
              playback.Mix.TakesNoTime((ScriptEntry)page[index])) {
            index += step;
        }
        if(index >= 0 && index < page.Count) {
            TextEntry entry = page[index];
            int point = !IsMixPlaying && step < 0 &&
                        CommentText.At(entry.Text, entry.Text.Length) is { } comment
                ? comment.Start : 0;
            Pass(() => GoToEntry(entry, point, hasCursor: false));
        }
    }

    // Shows what the block of the script that has the focus can start with, where its cursor is,
    // in a list under its box, or hides the list if that is nothing. If "isMoved" is true, it is opened again, to go
    // where the box is now.
    void ShowCompletions(bool isMoved = false) {
        IReadOnlyList<ScriptCompletion> found = [];
        var focused = FocusManager?.GetFocusedElement() as Control;
        var line = focused as BlankRows;
        if(line is not null) {
            // Only Tab opens it in a blank line.
            if(!IsReadOnly && IsActive && askedBlank == (line, line.Index)) {
                found = blanks?.FindChoices(GapOf(line)) ?? [];
            }
        } else if(!IsReadOnly && IsActive && IsEntryBox(focused) &&
                  focused.DataContext is TextEntry entry && dismissed != (entry, entry.Text)) {
            int position = Math.Min(((TextBox)focused).CaretIndex, entry.Text.Length);
            bool isAsked = asked == (entry, entry.Text);
            if(entry.Text == "" && blanks is not null && !isAsked) {
                // Neither does it open by itself in an entry that looks like one.
            } else if(entry is ScriptEntry && Document.Entries.Contains(entry)) {
                found = ScriptCompletion.Find(Document, entry.Text, position, isAsked,
                                              (ScriptEntry)entry);
            } else if(entry is MetadataEntry metadata && Document.Metadata.Contains(metadata)) {
                found = ScriptCompletion.FindField(Document, metadata, position, isAsked);
            }
        }
        if(found.Count == 0) {
            completionPopup.IsOpen = false;
            return;
        }

        if(completionList.ItemsSource is not IEnumerable<ScriptCompletion> shown ||
           !shown.SequenceEqual(found)) {
            completionList.ItemsSource = found;
            completionList.SelectedIndex = 0;
        } else if(!completionPopup.IsOpen && !isMoved) {
            // It can be the same as the last time that it was open.
            completionList.SelectedIndex = 0;
        }
        if(focused != completionBox || isMoved) completionPopup.IsOpen = false;
        completionBox = focused;
        completionPopup.PlacementTarget = focused;
        completionPopup.PlacementRect = line?.Line;
        completionPopup.IsOpen = true;
    }

    // Moves through the list of what a block can start with, and chooses from it, if the key is one
    // that does that. Returns whether it was.
    bool UseCompletionKey(Key key) {
        int count = completionList.ItemCount;
        switch(key) {
        case Key.Up:
        case Key.Down:
            int index = completionList.SelectedIndex + (key == Key.Up ? -1 : 1);
            completionList.SelectedIndex = Math.Clamp(index, 0, count - 1);
            completionList.ScrollIntoView(completionList.SelectedIndex);
            return true;
        case Key.Tab:
        case Key.Enter:
            if(completionList.SelectedItem is not ScriptCompletion chosen) return false;
            Complete(chosen);
            return true;
        case Key.Escape:
            askedBlank = default;
            if(completionBox is not BlankRows) {
                var entry = (TextEntry)completionBox.DataContext;
                dismissed = (entry, entry.Text);
            }
            completionPopup.IsOpen = false;
            return true;
        default:
            return false;
        }
    }

    void OnCompletionPressed(object sender, PointerPressedEventArgs e) {
        var item = (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true);
        if(item?.DataContext is not ScriptCompletion chosen) return;
        e.Handled = true;
        // A right-click is for the menu of the entry that the list happens to be over.
        if(e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) {
            Complete(chosen);
        } else {
            completionPopup.IsOpen = false;
        }
    }

    // Makes the block that the list is for into what was chosen, and puts the cursor where the rest
    // of it is typed.
    void Complete(ScriptCompletion chosen) {
        completionPopup.IsOpen = false;
        if(completionBox is BlankRows line) {
            if(StartEntry(line, chosen.Text) is TextEntry started) {
                GoToEntry(started, chosen.Position, chosen.Selected);
            }
            return;
        }
        var entry = (TextEntry)completionBox.DataContext;
        history.Do(() => entry.Text = chosen.Text);
        GoToEntry(entry, chosen.Position, chosen.Selected);
    }


    // The blank lines

    // How many blank lines the row of an entry has above the entry.
    public static readonly AttachedProperty<int> BlankCountProperty =
        AvaloniaProperty.RegisterAttached<MainWindow, Control, int>("BlankCount");

    public static int GetBlankCount(Control row) => row.GetValue(BlankCountProperty);
    public static void SetBlankCount(Control row, int count) {
        row.SetValue(BlankCountProperty, count);
    }

    // Shows as many blank lines as the file would have, or none if IsShowingBlanks is false.
    void ShowBlanks() {
        if(!IsShowingBlanks) {
            blanks = null;
        } else if(blanks is null) {
            blanks = new BlankLines(Document);
        } else {
            blanks.Renew();
        }
        foreach(ItemsControl list in PageLists) {
            foreach(Control container in list.GetRealizedContainers()) MarkBlanks(list, container);
        }
        foreach((string section, BlankRows rows) in sectionBlanks) {
            rows.Count = blanks?.CountAt(new BlankGap(null, section)) ?? 0;
        }
        ShowHeadings();
    }

    // Shows the headings of the sections as the file has them while the blank lines are shown, in
    // boxes if they can be changed, and otherwise always the same.
    void ShowHeadings() {
        foreach((string section, (TextBlock label, TextBox box)) in headings) {
            string heading = Document.HeadingOf(section);
            label.Text = blanks is null ? section : heading;
            // One that is being typed isn't right until it is whole.
            if(!box.IsFocused || shownHeadings.GetValueOrDefault(section) != heading) {
                if((box.Text ?? "").Trim() != heading) box.Text = heading;
            }
            shownHeadings[section] = heading;
            box.IsVisible = blanks is not null && !IsReadOnly;
            label.IsVisible = !box.IsVisible;
        }
    }

    // Puts back a heading that has been left with anything but its capitals changed.
    void FinishHeading(string section) {
        TextBox box = headings[section].Box;
        string heading = Document.HeadingOf(section);
        if(box.Text == heading) return;
        if(!Document.SetHeading(section, box.Text)) {
            status.Text = $"The heading was put back. Only the capitals of '{section}' can change.";
        }
        box.Text = heading;
    }

    void GoToHeading(string section, bool atEnd) {
        TextBox box = headings[section].Box;
        box.Focus();
        box.CaretIndex = atEnd ? box.Text.Length : 0;
    }

    // The keys that leave the heading of a section, or change the blank lines beside it. Returns
    // whether it was one.
    bool UseHeadingKey(Key key, string section) {
        TextBox box = headings[section].Box;
        bool hasSelection = box.SelectionStart != box.SelectionEnd;
        bool atStart = box.CaretIndex == 0 && !hasSelection;
        bool atEnd = box.CaretIndex == (box.Text?.Length ?? 0) && !hasSelection;
        if(key == Key.Up || key == Key.Left && atStart) {
            if(!MoveFrom(stop => stop.Heading == section, -1)) {
                this.FindControl<TextBox>("TitleBox").Focus();
            }
            return true;
        }
        if(key == Key.Down || key == Key.Right && atEnd) {
            return MoveFrom(stop => stop.Heading == section, 1);
        }
        if(IsReadOnly) return false;
        BlankGap above = blanks.AboveHeading(section), below = blanks.UnderHeading(section);
        switch(key) {
        case Key.Enter:
            if(above is null) return true;
            if(atStart) {
                ChangeBlanks(above, 1);
            } else {
                ChangeBlanks(below, 1);
                GoToBlank(below, 0);
            }
            return true;
        case Key.Back when atStart:
            if(above is not null) ChangeBlanks(above, -1);
            return true;
        case Key.Delete when atEnd:
            if(below is not null) ChangeBlanks(below, -1);
            return true;
        default:
            return false;
        }
    }

    void MarkBlanks(ItemsControl list, Control container) {
        if(list.ItemFromContainer(container) is not TextEntry entry) return;
        SetBlankCount(container, blanks?.CountAt(new BlankGap(entry)) ?? 0);
        container.IsVisible = IsShown(entry);
    }

    // Whether the entry has a row that can be seen. Empty options aren't a line of the file, so
    // they would look like a blank line that isn't there.
    bool IsShown(TextEntry entry) {
        return blanks is null || entry is not OptionsEntry || entry.Text != "";
    }

    // Shows or hides the blank lines, as IsShowingBlanks says, and keeps what the user is looking
    // at where it is.
    void ToggleBlanks() {
        Classes.Set("blanks", IsShowingBlanks);
        WindowSettings?.WriteShowsBlankLines(IsShowingBlanks);
        if(Document is null) return;
        bool wasInBlank = lastBlank is not null;
        TextEntry near = !wasInBlank ? null
            : GapOf(lastBlank).Below ?? blanks?.EntryAbove(GapOf(lastBlank));
        TextEntry kept = near ?? current ?? Document.Page.FirstOrDefault(entry => TopOf(entry) > 0);
        double? top = TopOf(kept);
        if(IsShowingBlanks && !IsReadOnly) {
            // These aren't in the file either.
            List<ScriptEntry> empty = Document.Entries.Where(
                entry => entry.Text.Trim() == "" && !entry.HasFile && entry != current).ToList();
            if(empty.Count > 0) {
                history.Amend(() => empty.ForEach(entry => Document.Entries.Remove(entry)));
            }
        }
        ShowBlanks();
        scroller.UpdateLayout();
        if(TopOf(kept) is double now && top is double before) {
            scroller.Offset = scroller.Offset.WithY(Math.Max(0, scroller.Offset.Y + now - before));
        }
        if(IsShowingBlanks || !wasInBlank) return;
        if(near is not null) {
            GoToEntry(near, 0);
        } else {
            this.FindControl<TextBox>("TitleBox").Focus();
        }
    }

    void OnLargerText(object sender, RoutedEventArgs e) {
        SetTextSize(TextSize.Step(textSize, 1));
    }

    void OnSmallerText(object sender, RoutedEventArgs e) {
        SetTextSize(TextSize.Step(textSize, -1));
    }

    void OnResetTextSize(object sender, RoutedEventArgs e) => SetTextSize(TextSize.Default);

    // Changes the size of the text if the key is one of the shortcuts for that, also for a dialog
    // that is over this window. Returns false if it isn't.
    public bool ChangeTextSize(KeyEventArgs e) {
        if(TextSizes.SizeAfter(e, textSize) is not int size) return false;
        SetTextSize(size);
        return true;
    }

    void OnChooseTheme(object sender, RoutedEventArgs e) {
        var theme = (AppTheme)((MenuItem)sender).Tag;
        ShowTheme(theme);
        WindowSettings?.WriteTheme(theme);
    }

    void OnShowTooltips(object sender, RoutedEventArgs e) {
        bool shows = ((MenuItem)sender).IsChecked;
        ShowTooltips(shows);
        WindowSettings?.WriteShowsTooltips(shows);
    }

    // Shows or hides the tooltips of every window that only explain something, and the mark in the
    // menu with them. GuiApp.axaml says which always stay.
    void ShowTooltips(bool shows) {
        Application.Current.Resources["ShowsTooltips"] = shows;
        this.FindControl<MenuItem>("TooltipsItem").IsChecked = shows;
    }

    // Changes every window, and which theme has the mark in the menu.
    void ShowTheme(AppTheme theme) {
        Application.Current.RequestedThemeVariant = theme switch {
            AppTheme.Light => ThemeVariant.Light,
            AppTheme.Dark  => ThemeVariant.Dark,
            _              => ThemeVariant.Default,
        };
        foreach(MenuItem item in this.FindControl<MenuItem>("ThemeMenu").Items.OfType<MenuItem>()) {
            item.IsChecked = (AppTheme)item.Tag == theme;
        }
    }

    void SetTextSize(int size) {
        if(size == textSize) return;
        (TextEntry Entry, double Top)? kept = FindKept();
        ReadPanelWidth();
        ReadNavigationWidth();
        textSize = size;
        TextSizes.Show(size);
        QueueCommentMeasure();
        ShowPanelWidth(ClientSize.Width);
        WindowSettings?.WriteTextSize(size);
        scroller.UpdateLayout();
        PutBack(kept);
    }

    // Lines wrap in other places once the size of the text or the width of the script changes.
    // Returns what has to stay where it is then, with how far down the window that is: the current
    // entry, or the first one in the window if that can't be seen.
    (TextEntry Entry, double Top)? FindKept() {
        bool IsInView(TextEntry entry) => TopOf(entry) is double top && top >= 0 &&
                                          top < scroller.Viewport.Height;
        TextEntry kept = IsInView(current) ? current : Document?.Page.FirstOrDefault(IsInView);
        return TopOf(kept) is double top ? (kept, top) : null;
    }

    // Scrolls it back to there.
    void PutBack((TextEntry Entry, double Top)? place) {
        if(place is not (TextEntry kept, double before) || TopOf(kept) is not double now) return;
        // The title stays in view at the top of the script.
        if(kept != current && scroller.Offset.Y == 0) return;
        // The current entry can have become too high for the room under it.
        double bottom = before + RowOf(kept).Bounds.Height;
        double hidden = kept == current ? Math.Max(0, bottom - scroller.Viewport.Height) : 0;
        double moved = now - before + Math.Min(hidden, before);
        scroller.Offset = scroller.Offset.WithY(Math.Max(0, scroller.Offset.Y + moved));
    }

    // Returns how far down the window the text of the entry is, without its blank lines, or null if
    // it has no row, or is in a section that is folded.
    double? TopOf(TextEntry entry) {
        return entry is null || IsInFolded(entry) ? null
            : RowOf(entry)?.GetVisualDescendants().OfType<Border>().FirstOrDefault()
                          ?.TranslatePoint(default, scroller)?.Y;
    }

    BlankGap GapOf(BlankRows rows) {
        return rows.DataContext is TextEntry entry ? new BlankGap(entry)
            : new BlankGap(null, sectionBlanks.First(pair => pair.Value == rows).Key);
    }

    // Puts the cursor in one of the blank lines of that place. This is at once, and not later as
    // GoToEntry does it, so that what is typed next gets there.
    void GoToBlank(BlankGap gap, int index) {
        OpenSection(BlankLines.SectionOf(gap));
        ShowBlanks();
        if(gap.Below is ScriptEntry entry) GrowRowsFrom(Document.Entries.IndexOf(entry));
        UpdateLayout();
        BlankRows rows = gap.Below is null ? sectionBlanks[gap.Section]
            : RowOf(gap.Below)?.GetVisualDescendants().OfType<BlankRows>().FirstOrDefault();
        if(rows is null || rows.Count == 0) return;
        rows.Index = index;
        rows.Focus();
        if(rows.TranslatePoint(rows.Line.Position, scroller) is not Point place) return;
        double lowest = scroller.Viewport.Height - rows.RowHeight - ScrollMargin;
        double hidden = place.Y < 0 ? place.Y : Math.Max(0, place.Y - Math.Max(0, lowest));
        scroller.Offset = scroller.Offset.WithY(Math.Max(0, scroller.Offset.Y + hidden));
    }

    // Goes from the entry or the blank lines that "isHere" finds to what is before or after.
    // Returns false if there is nothing.
    bool MoveFrom(Predicate<(BlankGap Gap, TextEntry Entry, string Heading)> isHere, int step) {
        List<(BlankGap Gap, TextEntry Entry, string Heading)> stops = blanks.ListStops().FindAll(
            stop => stop.Heading is not null ? headings[stop.Heading].Box.IsEffectivelyVisible
                : !IsSectionFolded(stop.Entry is null ? BlankLines.SectionOf(stop.Gap)
                                                      : BlankLines.SectionOf(stop.Entry)) &&
                  (stop.Entry is null || IsShown(stop.Entry)));
        int index = stops.FindIndex(isHere) + step;
        if(index < 0 || index >= stops.Count) return false;
        (BlankGap gap, TextEntry entry, string heading) = stops[index];
        Pass(() => {
            if(heading is not null) {
                GoToHeading(heading, atEnd: step < 0);
            } else if(entry is null) {
                GoToBlank(gap, step < 0 ? blanks.CountAt(gap) - 1 : 0);
            } else {
                GoToEntry(entry, step < 0 ? entry.Text.Length : 0);
            }
        });
        return true;
    }

    // Adds or takes away blank lines in one place, as one step to undo. Returns false if they have
    // to stay.
    bool ChangeBlanks(BlankGap gap, int change) => ChangeBlanks(gap, change, out _);

    bool ChangeBlanks(BlankGap gap, int change, out (TextEntry Entry, int Position)? joined) {
        // Nothing changes out of sight.
        joined = null;
        OpenSection(BlankLines.SectionOf(gap));
        history.Amend(blanks.Settle);
        int count = blanks.CountAt(gap) + change;
        if(count < blanks.LeastAt(gap)) return false;
        (TextEntry Entry, int Position)? result = null;
        history.Do(() => result = blanks.ChangeCount(gap, count),
                   description: change > 0 ? "Add a blank line" : "Remove a blank line");
        joined = result;
        ShowBlanks();
        RefreshSoon();
        return true;
    }

    // Does what Enter, Backspace and Delete do at the ends of an entry while the blank lines are
    // shown. Returns whether that was anything.
    bool ChangeBlanksBeside(Key key, TextEntry entry, bool atStart, bool atEnd) {
        if(IsReadOnly || key is not (Key.Enter or Key.Back or Key.Delete) ||
           entry.Text.Trim() == "") {
            return false;
        }
        blanks.Renew();
        BlankGap above = new(entry), below = blanks.After(entry);
        if(key == Key.Enter && atStart) return ChangeBlanks(above, 1);
        if(key == Key.Enter && entry is OptionsEntry) {
            ChangeBlanks(below, 1);
            GoToBlank(below, 0);
            return true;
        }
        BlankGap closing = key == Key.Back && atStart ? above :
                           key == Key.Delete && atEnd ? below : null;
        if(closing is null || blanks.CountAt(closing) == 0 ||
           !ChangeBlanks(closing, -1, out var joined)) return false;
        if(joined is (TextEntry kept, int position)) GoToEntry(kept, position);
        return true;
    }

    // The keys of a blank line, and those that go into the first from the title.
    void OnBlankKeyDown(object sender, KeyEventArgs e) {
        if(blanks is null) return;
        if(e.Source == this.FindControl<TextBox>("TitleBox")) {
            if(e.KeyModifiers != KeyModifiers.None) return;
            if(e.Key == Key.Down) {
                e.Handled = MoveFrom(_ => false, 1);
            } else if(e.Key == Key.Enter && !IsReadOnly) {
                e.Handled = true;
                ChangeBlanks(blanks.UnderHeading(""), 1);
                GoToBlank(blanks.UnderHeading(""), 0);
            }
            return;
        }
        if(e.Source is TextBox box && headings.FirstOrDefault(pair => pair.Value.Box == box).Key
               is string section) {
            if(e.KeyModifiers == KeyModifiers.None) e.Handled = UseHeadingKey(e.Key, section);
            return;
        }
        if(e.Source is not BlankRows rows) return;
        if(e.Key == Key.V && e.KeyModifiers == KeyModifiers.Control && !IsReadOnly) {
            e.Handled = true;
            _ = PasteInBlankAsync(rows);
            return;
        }
        if(e.KeyModifiers != KeyModifiers.None) return;
        if(completionPopup.IsOpen && completionBox == rows && UseCompletionKey(e.Key)) {
            e.Handled = true;
            return;
        }
        BlankGap gap = GapOf(rows);
        int index = rows.Index;
        e.Handled = true;
        switch(e.Key) {
        case Key.Up or Key.Left:
        case Key.Down or Key.Right:
            int step = e.Key is Key.Up or Key.Left ? -1 : 1;
            if(index + step >= 0 && index + step < rows.Count) {
                rows.Index = index + step;
                GoToBlank(gap, rows.Index);
            } else if(!MoveFrom(stop => stop.Gap == gap, step) && step < 0) {
                this.FindControl<TextBox>("TitleBox").Focus();
            }
            break;
        case Key.Enter when !IsReadOnly:
            ChangeBlanks(gap, 1);
            GoToBlank(gap, index + 1);
            break;
        case Key.Back when !IsReadOnly:
        case Key.Delete when !IsReadOnly:
            // Backspace goes to the end of the line above, and Delete stays where it is.
            bool isBack = e.Key == Key.Back;
            TextEntry above = blanks.EntryAbove(gap);
            if(!ChangeBlanks(gap, -1, out var joined)) {
                status.Text = "This blank line has to stay, or what is above it and what is " +
                              "below it would be read as one.";
            } else if(joined is (TextEntry kept, int position)) {
                GoToEntry(kept, isBack ? position - 1 : position);
            } else if(isBack && index == 0 && above is not null) {
                GoToEntry(above, above.Text.Length);
            } else if(isBack && index == 0 && BlankLines.SectionOf(gap) != "") {
                GoToHeading(BlankLines.SectionOf(gap), atEnd: true);
            } else if(isBack ? rows.Count > 0 : index < rows.Count) {
                GoToBlank(gap, isBack ? Math.Max(0, index - 1) : index);
            } else if(gap.Below is not null) {
                GoToEntry(gap.Below, 0);
            } else if(!MoveFrom(stop => stop.Entry is not null && stop.Entry == above, 1)) {
                this.FindControl<TextBox>("TitleBox").Focus();
            }
            break;
        case Key.Enter:
            status.Text = ReadOnlyNote;
            break;
        case Key.Tab when !IsReadOnly:
            // It never goes anywhere else, even if there is nothing to list.
            askedBlank = (rows, index);
            ShowCompletions();
            if(!completionPopup.IsOpen) status.Text = "There is nothing to choose from here.";
            break;
        default:
            e.Handled = false;
            break;
        }
    }

    // What is typed in a blank line starts an entry there.
    void OnBlankTextInput(object sender, TextInputEventArgs e) {
        if(e.Source is not BlankRows rows || string.IsNullOrEmpty(e.Text)) return;
        e.Handled = true;
        // A line of spaces is as blank as before.
        if(e.Text.Trim() != "") StartEntry(rows, e.Text);
    }

    async Task PasteInBlankAsync(BlankRows rows) {
        string text = Clipboard is null ? null : await Clipboard.TryGetTextAsync();
        text = text?.ReplaceLineEndings("\n").Trim('\n');
        if(string.IsNullOrWhiteSpace(text) || lastBlank != rows || IsReadOnly) return;
        if(StartEntry(rows, text) is TextEntry entry && lastTextBox?.DataContext == entry) {
            SplitEntry(lastTextBox, entry);
        }
    }

    // Makes an entry with the text of the blank line that the cursor is in, and puts the cursor at
    // its end. Returns null if it can't be one. As with GoToBlank, this is at once.
    TextEntry StartEntry(BlankRows rows, string text) {
        (BlankGap gap, int index) = (GapOf(rows), rows.Index);
        completionPopup.IsOpen = false;
        askedBlank = default;
        history.Amend(blanks.Settle);
        TextEntry entry = null;
        history.DoTyping(() => entry = blanks.Start(gap, index, text));
        if(entry is null) {
            status.Text = "Only the line of options in square brackets can go here, and there is " +
                          "one already.";
            return null;
        }
        ShowBlanks();
        if(entry is ScriptEntry script) GrowRowsFrom(Document.Entries.IndexOf(script));
        ShowInPanel(entry);
        UpdateLayout();
        Control row = RowOf(entry);
        if(row is null || BoxIn(row) is not TextBox box) {
            GoToEntry(entry, entry.Text.Length);
            return entry;
        }
        box.Focus();
        box.CaretIndex = entry.Text.Length;
        ShowRow(row);
        return entry;
    }

    // Makes a blank line of an entry when the last of its text is deleted, if it can be one.
    bool MakeBlank(TextEntry entry) {
        if(blanks is null || entry.Text != "" || !Document.ListOf(entry).Contains(entry)) {
            return false;
        }
        (BlankGap Gap, int Index)? made = null;
        history.Amend(() => made = blanks.Clear(entry));
        if(made is not (BlankGap gap, int index)) return false;
        GoToBlank(gap, index);
        RefreshSoon();
        return true;
    }

    // Returns whether the cursor is on that line of the box, as they are wrapped on screen.
    static bool IsOnLine(TextBox box, Index line) {
        TextPresenter presenter = box.GetVisualDescendants().OfType<TextPresenter>().First();
        int count = presenter.TextLayout.TextLines.Count;
        return presenter.TextLayout.GetLineIndexFromCharacterIndex(box.CaretIndex, false) ==
               line.GetOffset(count);
    }

    // Adds an entry to the end of the one before it, if they are in the same section.
    void JoinEntries(TextEntry first, TextEntry second) {
        if(first.GetType() != second.GetType()) return;
        if(first.Text.Trim() == "" && first is not ScriptEntry && !Document.IsUsed(first)) {
            // Keep the one that the script may use.
            history.Do(() => Document.ListOf(first).Remove(first));
            GoToEntry(second, 0);
            return;
        }
        (TextEntry Entry, int Position)? attached = null;
        if(first.IsComment || second.IsComment) {
            history.Do(() => attached = Document.JoinComment(first, second));
        }
        if(attached is (TextEntry kept, int at)) {
            GoToEntry(kept, at);
            return;
        }
        if(Document.IsUsed(second)) {
            status.Text = $"'{second.Text}' can't be joined to another line, because the script " +
                          "uses it.";
            return;
        }

        bool isCue = first is ScriptEntry { IsDialog: false } ||
                     second is ScriptEntry { IsDialog: false };
        if(isCue && first.Text.Trim() != "" && second.Text.Trim() != "") {
            // A sound or a heading stays on a line of its own, so only the cursor moves.
            bool isInSecond = second == current;
            GoToEntry(isInSecond ? first : second, isInSecond ? first.Text.Length : 0);
            return;
        }

        // The rest is added after a recipe, which has to be seen then.
        if(second.Text.Trim() != "") Unfold(first);
        int position = 0;
        history.Do(() => {
            ScriptDocument.DropSharedSettings(first, second);
            string start = first.Text;
            if(first is ScriptEntry && start.Trim() != "" && second.Text.Trim() != "") {
                start = start.TrimEnd() + "\n";
            }
            // A bookmark can only go at the start of what they become.
            bool isMarked = second is ScriptEntry { IsMarked: true };
            string name = (second as ScriptEntry)?.BookmarkName;
            if(isMarked) ((ScriptEntry)second).IsMarked = false;
            string joined = start + ScriptDocument.TextToJoin(first, second);
            Document.ListOf(second).Remove(second);
            first.Text = joined;
            if(isMarked && first is ScriptEntry entry) {
                entry.IsMarked = true;
                if(entry.BookmarkName == "") entry.BookmarkName = name;
            }
            position = MovePosition(joined, first.Text, start.Length);
        });
        GoToEntry(first, position);
    }


    // The entries

    void OnAppendDialog(object sender, RoutedEventArgs e) => InsertDialog(IndexAfterCurrent());

    void OnAppendCue(object sender, RoutedEventArgs e) => InsertCue(IndexAfterCurrent());

    // These have the names that the kinds of sounds have in SynthWindow.
    void OnAppendFoley(object sender, RoutedEventArgs e) {
        AppendSynthesized(SynthRecipe.FoleyName);
    }

    void OnAppendWeather(object sender, RoutedEventArgs e) {
        AppendSynthesized(SynthRecipe.WeatherName);
    }

    void OnAppendSimple(object sender, RoutedEventArgs e) {
        AppendSynthesized(SynthKind.Simple[0].Kinds[0].Name);
    }

    void OnAppendMusic(object sender, RoutedEventArgs e) {
        AppendSynthesized(SynthRecipe.MusicName);
    }

    // Adds a cue with a sound that the user makes for it, unless they cancel. "name" is the one of
    // the sound that is chosen to begin with.
    async void AppendSynthesized(string name) {
        int index = IndexAfterCurrent();
        if(await SynthesizeAsync(new SoundEntry(), name) is not string recipe) return;
        history.Do(() => {
            var entry = new ScriptEntry(Document, $"{{{SoundSampler.Tbd}}}");
            entry.Cue.Sound.Path = recipe;
            InsertEntry(index, entry);
        });
    }

    // Opens the dialog that makes a recipe for "sound", which it doesn't change. Returns the
    // recipe, or null if the user cancels.
    async Task<string> SynthesizeAsync(SoundEntry sound, string name = null) {
        StopPlaying();
        PauseMix(goToEntry: false);
        var window = new SynthWindow(sound, Document, sounds, player, WindowSettings);
        if(name is not null) window.Choose(name);
        SizeHandle.SetHeights(window, SizeHandle.GetHeights(this));
        DialogSizes.Remember(window, WindowSettings);
        // Lend the detached window to the draft. The script keeps its original recipe
        // until the user accepts the change.
        synthesizing = window;
        window.ScoreRequested += OpenScore;
        window.ShowScore(MusicScore);
        try {
            return await window.ShowDialog<bool>(this) ? window.Recipe : null;
        } finally {
            synthesizing = null;
            if(MusicScore is not null) {
                FollowScore();
                ShowNotes();
            }
        }
    }

    void OnAppendPause(object sender, RoutedEventArgs e) => InsertPause(IndexAfterCurrent());

    void OnAppendChapter(object sender, RoutedEventArgs e) {
        InsertDivision(DivisionLevel.Chapter, IndexAfterCurrent());
    }

    void OnAppendSection(object sender, RoutedEventArgs e) {
        InsertDivision(DivisionLevel.Section, IndexAfterCurrent());
    }

    void OnAddDialog(object sender, RoutedEventArgs e) => InsertDialog(Document.Entries.Count);

    void OnAddCue(object sender, RoutedEventArgs e) => InsertCue(Document.Entries.Count);

    void OnAddPause(object sender, RoutedEventArgs e) => InsertPause(Document.Entries.Count);

    void OnAddChapter(object sender, RoutedEventArgs e) {
        InsertDivision(DivisionLevel.Chapter, Document.Entries.Count);
    }

    void OnAddSection(object sender, RoutedEventArgs e) {
        InsertDivision(DivisionLevel.Section, Document.Entries.Count);
    }

    // Returns where the Append menu puts an entry: after the current one, at the start if the
    // heading of the script is selected, or at the end if the user isn't in the script. If the
    // cursor is in a blank line, it is where that is.
    int IndexAfterCurrent() {
        if(selectedHeading == ScriptHeading) return 0;
        if(lastBlank?.DataContext is ScriptEntry below) return Document.Entries.IndexOf(below);
        int index = current is ScriptEntry entry ? Document.Entries.IndexOf(entry) : -1;
        return index < 0 ? Document.Entries.Count : index + 1;
    }

    void InsertDialog(int index) => history.Do(() => {
        // In a conversation, the next to speak is usually whoever spoke before the last one.
        List<VoiceEntry> speakers = Document.Entries.Take(index).Select(entry => entry.Speaker)
                                            .Where(speaker => speaker is not null).ToList();
        VoiceEntry speaker = speakers.Count > 1 ? speakers[^2]
            : Document.Voices.FirstOrDefault(voice => voice.Name != "") ?? Document.AddVoice();
        InsertEntry(index, new ScriptEntry(Document, speaker.Name + ": "));
    });

    void InsertCue(int index) => history.Do(() => {
        InsertEntry(index, new ScriptEntry(Document, "{" + FirstSound().Name + "}"));
    });

    void InsertPause(int index) => history.Do(() => {
        InsertEntry(index, new ScriptEntry(Document, "{pause 1}"));
    });

    // Adds a heading with a title that is selected to be typed over.
    void InsertDivision(DivisionLevel level, int index) {
        string title = ScriptDocument.MakeTitle(level);
        var division = new ScriptEntry(Document, "") { Level = level, Title = title };
        history.Do(() => Document.Entries.Insert(index, division));
        GoToEntry(division, division.Text.Length, title.Length);
    }

    void InsertEntry(int index, TextEntry entry) {
        Document.ListOf(entry).Insert(index, entry);
        GoToEntry(entry, entry.Text.Length);
    }

    void OnAddMetadata(object sender, RoutedEventArgs e) {
        MetadataEntry metadata = null;
        history.Do(() => metadata = Document.AddMetadata());
        ShowMetadataSection();
        GoToEntry(metadata, 0);
        Dispatcher.UIThread.Post(() => ShowCompletions());
    }

    void ShowMetadataSection() {
        this.FindControl<Control>("MetadataSection").IsVisible = Document.Metadata.Count > 0;
    }

    void OnAddVoice(object sender, RoutedEventArgs e) {
        VoiceEntry voice = null;
        history.Do(() => voice = Document.AddVoice());
        GoToEntry(voice, voice.Name.Length, voice.Name.Length);
    }

    void OnAddSound(object sender, RoutedEventArgs e) {
        SoundEntry sound = null;
        history.Do(() => sound = Document.AddSound());
        GoToEntry(sound, sound.Name.Length, sound.Name.Length);
    }

    void OnAddPronunciation(object sender, RoutedEventArgs e) => AddPronunciation(null);

    // Adds a pronunciation of what is selected in a dialog, or goes to the one that it has. If
    // nothing is, this does as the button in the section does.
    void OnAppendPronunciation(object sender, RoutedEventArgs e) {
        string word = null;
        if(IsEntryBox(lastTextBox) && lastTextBox.DataContext is ScriptEntry entry &&
           entry == current) {
            int start = lastTextBox.SelectionStart, end = lastTextBox.SelectionEnd;
            word = Pronouncer.ReadWord(entry, Math.Min(start, end), Math.Max(start, end));
        }
        PronunciationEntry known = word is null ? null : Document.Pronunciations.FirstOrDefault(
            other => other.Word.Trim().Equals(word, StringComparison.OrdinalIgnoreCase));
        if(known is null) {
            AddPronunciation(word);
        } else {
            GoToEntry(known, known.Text.Length);
        }
    }

    // Adds a pronunciation of the word, with the cursor where to type how it is said. If that is
    // null, the word is one to be typed over.
    void AddPronunciation(string word) {
        PronunciationEntry entry = null;
        history.Do(() => entry = Document.AddPronunciation(word));
        if(word is null) {
            GoToEntry(entry, entry.Word.Length, entry.Word.Length);
        } else {
            GoToEntry(entry, entry.Text.Length);
        }
    }

    // Shows "entry" in the panel, scrolls to it and puts the cursor at "position" in its text,
    // once its box has been made. The "selected" characters before that are selected. If
    // "canFocus" is false, the focus stays where it is. If "hasCursor" is false, the row gets the
    // focus and not the box, so the cursor doesn't show and nothing can be typed. A recipe that is
    // hidden stays so, and the cursor goes to the nearest place in the comment or the name. A
    // section that is folded is opened. "top" is how far down the window to put it, or null for
    // wherever suits it.
    void GoToEntry(TextEntry entry, int position, int selected = 0, bool canFocus = true,
                   bool hasCursor = true, double? top = null) {
        if(isFollowing && CommentEditor?.Editor.IsFocused == true) return;
        // Someone who has folded the script while it plays wants it to stay so.
        if(!isFollowing && IsInFolded(entry)) OpenSection(BlankLines.SectionOf(entry));
        ShowInPanel(entry, isFollowing ? null : position);
        currentPosition = position;
        if(!isFollowing) FollowCommentAt(entry, position);
        // While a long script opens, its row may not be there yet, nor those after it.
        if(entry is ScriptEntry part) GrowRowsFrom(Document.Entries.IndexOf(part));
        Dispatcher.UIThread.Post(() => {
            // The user, or playback, may have gone somewhere else since.
            if(entry != current || IsInFolded(entry)) return;
            // A new row has no box before this, and it can still be to come.
            UpdateLayout();
            Control container = RowOf(entry);
            TextBox box = BoxAt(entry, position);
            if(box is null) return;
            ShowRow(container, top);
            if(!canFocus && entry is ScriptEntry block) FollowOutline(block);
            box.ClearSelection();
            (int start, int end) = RangeIn(box, position - selected, position);
            box.CaretIndex = end;
            // Focus follows the new caret, so the panel never opens for the old position.
            if(canFocus) (hasCursor && !IsTutorial ? box : container).Focus();
            if(selected > 0) {
                box.SelectionStart = start;
                box.SelectionEnd = end;
            }
        }, DispatcherPriority.Loaded);
    }

    // Scrolls to the current entry if all of it could be seen while the script was "oldHeight"
    // high, as the list of problems takes some of that, a little at a time, when it is opened.
    void KeepCurrentInView(double oldHeight) {
        Control row = current is null || IsInFolded(current) ? null : RowOf(current);
        if(row?.TranslatePoint(default, scroller) is not Point top || top.Y < 0) return;
        // The line under it doesn't have to be there.
        double bottom = top.Y + row.Bounds.Height - 2;
        if(bottom <= oldHeight && bottom > scroller.Bounds.Height) {
            Dispatcher.UIThread.Post(() => ShowRow(row), DispatcherPriority.Loaded);
        }
    }

    // Returns null if the entry has no row yet.
    public Control RowOf(TextEntry entry) {
        return PageLists.Select(list => list.ContainerFromItem(entry))
                        .FirstOrDefault(found => found is not null);
    }

    // Returns the box of the title, or the heading of the section, whose name is as Tutorial has
    // it.
    public Control HeadingOf(string name) {
        if(name == Tutorial.Title) return this.FindControl<TextBox>("TitleBox");
        return this.FindControl<Border>($"{name}Section").GetVisualDescendants()
                   .OfType<TextBlock>().First(text => text.Classes.Contains("section"));
    }

    // Selects what the tip is about, so that the panel shows its settings, and leaves the focus
    // where it is. The audio pauses, or it would go on somewhere else.
    public void SelectForTutorial(TutorialTip tip) {
        StopPlaying();
        PauseMix(goToEntry: false);
        Pass(() => {
            if(tip.Entry is not null) {
                // The name can be seen while the recipe is hidden.
                if(tip.Entry is SoundEntry { Folded: FoldedSound shown } &&
                   !shown.Shows(tip.Start, tip.Length)) {
                    Unfold(tip.Entry);
                }
                GoToEntry(tip.Entry, 0, canFocus: false);
            } else if(tip.Heading == Tutorial.Title) {
                SelectHeading(TitleRow);
            } else if(tip.Heading == "Script") {
                SelectHeading(ScriptHeading);
            } else if(tip.Heading is not null) {
                ShowInPanel(null);
            }
        });
    }

    // Gives the focus to what is selected, without putting the cursor in its text.
    public void FocusCurrent() {
        if(current is not null) {
            SelectEntry(current);
        } else {
            (selectedHeading ?? TitleRow).Focus();
        }
    }

    // Goes to the entry without putting the cursor in its text. This is for whatever goes there to
    // look or listen, and not to type.
    void SelectEntry(TextEntry entry) {
        GoToEntry(entry, entry == current ? currentPosition : 0, hasCursor: false);
    }

    // Returns a sound for a new cue, after adding one if there are none yet.
    SoundEntry FirstSound() {
        return Document.Sounds.FirstOrDefault(sound => sound.Name != "") ?? Document.AddSound();
    }

    // Deletes a sound that the script uses, along with all of its cues, if the user agrees.
    async Task DeleteSoundAsync(SoundEntry sound) {
        int count = Document.FindCues(sound).Count, index = Document.Sounds.IndexOf(sound);
        string cues = count == 1 ? "its cue" : $"its {count} cues";
        string answer = await MessageWindow.AskAsync(this, "Delete this sound?",
            $"The script uses '{sound.Name}'. Do you want to delete it and {cues}?",
            ["Delete", "Cancel"], danger: "Delete");
        if(answer != "Delete") return;
        DeletedSound gone = null;
        history.Do(() => gone = Document.DeleteSound(sound),
                   description: $"Delete the sound '{sound.Name}' and {cues}");
        status.Text = $"Deleted '{sound.Name}' and {cues}. Edit > Undo or Restore Deleted " +
                      "Entry brings them back.";
        deleted.RemoveAll(item => item.Entries[0] == sound);
        deleted.Add(([sound], index, gone));
        ShowInPanel(null);
        if(Document.Sounds.Count > 0) {
            SelectEntry(Document.Sounds[Math.Min(index, Document.Sounds.Count - 1)]);
        }
    }

    bool CanDeleteCurrent => !IsReadOnly && current is not null &&
                             (SelectedComment is not null || current is not OptionsEntry) &&
                             Document.ListOf(current).Contains(current);

    async void OnDeleteEntry(object sender, RoutedEventArgs e) {
        if(!IsReadOnly && SelectedComment is CommentPanel panel &&
           (!panel.Entry.IsComment || CommentText.Find(panel.Entry.Text).Count > 1 ||
            panel.Entry is OptionsEntry)) {
            DeleteSelectedComment();
            return;
        }
        if(!CanDeleteCurrent) return;
        if(current is SoundEntry sound && Document.IsUsed(sound)) {
            await DeleteSoundAsync(sound);
            return;
        }
        if(Document.IsUsed(current)) {
            string name = ((VoiceEntry)current).Name;
            await MessageWindow.TellAsync(this, "This character is used",
                $"The script uses '{name}'. Delete those entries, or change them to use another, " +
                "first.");
            return;
        }
        IList list = Document.ListOf(current);
        int index = list.IndexOf(current);
        IReadOnlyList<TextEntry> entries = [current];
        string what = "an entry", later = "";
        if(current is ScriptEntry { HasFile: true } heading) {
            string file = heading.File.Path;
            bool isUnwanted = false;
            if(File.Exists(ChapterLinks.Resolve(Folder, file))) {
                string answer = await MessageWindow.AskAsync(this, "Delete the chapter's file too?",
                    "This deletes the whole chapter from the script. Do you want to delete its " +
                    $"file from the disk too?\n\n{file}\n\nThe file is only deleted when you " +
                    "save the script.", ["Delete File Too", "Keep File", "Cancel"],
                    danger: "Delete File Too");
                if(answer is not ("Delete File Too" or "Keep File")) return;
                isUnwanted = answer == "Delete File Too";
            }
            scriptFiles.SetUnwanted(heading.File, isUnwanted);
            entries = Document.FindChapter(index);
            what = "a chapter";
            if(isUnwanted) later = $" {file} will be deleted when you save the script.";
        }
        deleted.RemoveAll(item => item.Entries[0] == entries[0]);
        deleted.Add((entries, index, null));
        history.Do(() => {
            for(int i = entries.Count; i > 0; i--) list.RemoveAt(index);
        });
        status.Text = $"Deleted {what}. Edit > Undo or Restore Deleted Entry brings it back." +
                      later;

        ShowInPanel(null);
        if(list.Count > 0) SelectEntry((TextEntry)list[Math.Min(index, list.Count - 1)]);
    }

    void OnMoveUp(object sender, RoutedEventArgs e) => MoveCurrent(-1);

    void OnMoveDown(object sender, RoutedEventArgs e) => MoveCurrent(1);

    // Whether the current entry can go that far up, if it is negative, or down. It stays in its
    // section.
    bool CanMoveCurrent(int distance) {
        if(SelectedComment is not null) return CanMoveSelectedComment(distance);
        if(!CanDeleteCurrent) return false;
        IList list = Document.ListOf(current);
        int to = list.IndexOf(current) + distance;
        return to >= 0 && to < list.Count;
    }

    // Someone who is typing in it goes on with that.
    void MoveCurrent(int distance) {
        if(!CanMoveCurrent(distance)) return;
        if(SelectedComment is not null) {
            MoveSelectedComment(distance);
            return;
        }
        PauseMix(goToEntry: false);
        TextEntry entry = current;
        bool hasCursor = lastTextBox is { IsFocused: true } && IsEntryBox(lastTextBox) &&
                         lastTextBox.DataContext == entry;
        int position = FindCursor();
        // Leaving the text can change the script, which has to be before this step. The row is made
        // again, so its box can't keep the focus.
        if(hasCursor) RowOf(entry).Focus();
        IList list = Document.ListOf(entry);
        int from = list.IndexOf(entry);
        history.Do(() => {
            list.RemoveAt(from);
            list.Insert(from + distance, entry);
        }, moved: entry);
        GoToEntry(entry, position, hasCursor: hasCursor);
    }


    // The panel

    // Returns TaskAGI's voices. They are only asked for once, unless that fails.
    Task<IReadOnlyList<VoiceChoice>> GetVoicesAsync() {
        if(loadingVoices is null || loadingVoices.IsFaulted) loadingVoices = LoadVoicesAsync();
        return loadingVoices;
    }

    async Task<IReadOnlyList<VoiceChoice>> LoadVoicesAsync() {
        if(client is null) throw new TaskAgiException(ApiKey.Missing);
        TaskAgiClient asked = client;
        IReadOnlyList<VoiceChoice> found = VoiceChoice.FromList(await asked.GetVoicesAsync());
        // If the key has changed since, the voices of the new one are on their way.
        if(asked != client) return found;
        voices = found;
        ShowCurrentVoice();
        return voices;
    }

    // Asks TaskAGI for the minutes used, and shows them in the title bar. This is done after every
    // request for speech.
    void ReadUsage() {
        if(client is not null) readingUsage = ReadUsageAsync(readingUsage, client, usage);
    }

    // Waits for "previous", the last reading, because the meter needs them in order. The key may
    // change meanwhile, so the account to ask and its meter are "client" and "usage". If another
    // reading is asked for during the wait, this one is left to it, so that they don't pile up and
    // use TaskAGI's limit on requests.
    async Task ReadUsageAsync(Task previous, TaskAgiClient client, UsageMeter usage) {
        int number = ++usageReadings;
        await previous;
        if(number != usageReadings) return;
        try {
            usage.Add(await client.GetUsageAsync());
            ShowTitle();
        } catch(TaskAgiException) {
            // It isn't worth interrupting the user for. The title keeps what it had.
        }
    }

    void ShowCurrentVoice() {
        VoiceEntry character = current as VoiceEntry ?? (current as ScriptEntry)?.Speaker;
        CurrentVoice = character is null
            ? null : voices.FirstOrDefault(voice => voice.IsVoiceOf(character));
    }

    async void OnChangeVoice(object sender, RoutedEventArgs e) {
        StopPlaying();
        PauseMix(goToEntry: false);
        var character = (VoiceEntry)current;
        var window = new VoiceWindow(character, GetVoicesAsync, client, player, voiceSamples);
        DialogSizes.Remember(window, WindowSettings);
        VoiceChoice choice = await window.ShowDialog<VoiceChoice>(this);
        if(choice is not null) history.Do(() => choice.ApplyTo(character));
    }

    // Plays TaskAGI's sample of the character's voice, or stops it. This never uses the user's
    // minutes, so it works in the examples too.
    async void OnPlayVoice(object sender, RoutedEventArgs e) {
        bool isStop = playingVoice is not null;
        StopPlaying();
        if(isStop) return;
        PauseMix(goToEntry: false);

        var character = (VoiceEntry)current;
        int number = playNumber;
        playingVoice = character.Voice;
        try {
            status.Text = LoadingVoice;
            IsLoadingVoice = true;
            VoiceChoice voice = (await GetVoicesAsync())
                .FirstOrDefault(choice => choice.IsVoiceOf(character));
            if(number != playNumber) return;
            if(string.IsNullOrEmpty(voice?.Sample)) {
                throw new TaskAgiException("TaskAGI has no sample of this voice.");
            }
            if(!voiceSamples.TryGetValue(voice.Sample, out byte[] sample)) {
                sample = await client.DownloadSampleAsync(voice.Sample);
                voiceSamples[voice.Sample] = sample;
                if(number != playNumber) return;
            }
            IsLoadingVoice = false;
            player.IsLooping = false;
            player.Play(sample);
            status.Text = "";
            IsVoicePlaying = true;
        } catch(Exception ex) when(ex is TaskAgiException || IsFileError(ex)) {
            if(number != playNumber) return;
            StopPlaying();
            status.Text = $"Couldn't play the sample. {ex.Message}";
        }
    }

    async void OnTrim(object sender, RoutedEventArgs e) {
        StopPlaying();
        PauseMix(goToEntry: false);
        var sound = (SoundEntry)current;
        var window = new TrimWindow(sound, Folder, sounds, player,
                                    SoundSampler.SharedVolume(Document));
        DialogSizes.Remember(window, WindowSettings);
        if(!await window.ShowDialog<bool>(this)) return;
        history.Do(() => {
            sound.TrimStart = window.TrimStart;
            sound.TrimEnd = window.TrimEnd;
            sound.Volume = window.Volume;
        });
    }

    // Plays what is in the panel, or pauses it, and then goes on with it. If it is a sound that is
    // still being read, it stops waiting for that.
    async void OnPlaySample(object sender, RoutedEventArgs e) => await PlayCurrentAsync();

    // Whether the Play button above the settings would do something.
    bool CanPlayEntry => HasPlayStrip &&
        (current is ScriptEntry { IsDialog: true } ? !IsReadOnly || HasSpeech(current)
         : CanPlaySound && !(IsReadOnly && current is PronunciationEntry));

    // Does what that button does. The words to try a character with aren't in the script, and only
    // their own button plays them.
    async Task PlayEntryAsync() {
        // Clicking the button would have left the text, which lists the names that are new in it.
        FillIn();
        ShowPlayable();
        if(CanPlayEntry) {
            await PlayCurrentAsync();
        } else {
            status.Text = HasPlayStrip
                ? "This can't be played. Play in the panel says why, if you point at it."
                : "There is nothing to play here. Go to a dialog, a sound or a cue first.";
        }
    }

    async Task PlayCurrentAsync() {
        if(IsGenerating) return;
        if(IsReadingSound) {
            StopPlaying();
            return;
        }
        // These are only stopped, as there is hardly anything in them to go on from.
        if(IsSampleStarted && current is PronunciationEntry or VoiceEntry) {
            StopPlaying();
            return;
        }
        // An example never uses the user's minutes.
        if(IsReadOnly && current is PronunciationEntry) return;
        if(IsReadOnly && current is SpeechEntry && !HasSpeech(current) &&
           current is not ScriptEntry { Cue: not null }) {
            return;
        }
        if(IsSampleStarted) {
            ControlSample(IsSamplePlaying ? player.Pause : player.Resume);
            IsSamplePlaying = IsSampleStarted && !IsSamplePlaying;
            return;
        }
        StopPlaying();
        PauseMix(goToEntry: false);
        await (current is SoundEntry or ScriptEntry { Cue: not null } ? PlaySoundAsync()
                                                                      : PlaySpeechAsync());
    }

    void OnRewindSample(object sender, RoutedEventArgs e) {
        if(IsSampleStarted) ControlSample(player.Rewind);
    }

    void OnSkipSample(object sender, double seconds) {
        if(IsSampleStarted) ControlSample(() => player.Skip(seconds));
    }

    // Does something of the player's to what is playing.
    void ControlSample(Action action) {
        try {
            action();
        } catch(IOException ex) {
            StopPlaying();
            status.Text = $"Couldn't play it. {ex.Message}";
        }
    }

    // Plays "audio" as SamplePlayer.Play does, and shows that.
    void StartSample(byte[] audio, bool loop = false, double? seconds = null,
                     double rampStart = 0, double rampEnd = 0, bool isOnce = false) {
        player.IsLooping = IsSampleLooping && !isOnce; // the dialogs have their own
        player.Play(audio, loop, seconds, rampStart, rampEnd);
        status.Text = "";
        IsSampleStarted = IsSamplePlaying = true;
    }

    // Plays the dialog in the panel, or the sample dialog as the character there would say it, or
    // the pronunciation there until it is stopped. It is only generated if it is new. "isOnce" is
    // whether to leave out Repeat.
    async Task PlaySpeechAsync(bool isOnce = false) {
        int number = playNumber;
        try {
            status.Text = GeneratingSpeech;
            IsGenerating = true;
            playingSample = ReadSample(out _);
            byte[] speech = await (current switch {
                ScriptEntry entry                => sampler.GetAsync(entry),
                PronunciationEntry pronunciation =>
                    sampler.GetRepeatingAsync(pronunciation, Document),
                _                                =>
                    sampler.GetAsync((VoiceEntry)current, SampleDialog, Document),
            });
            if(number != playNumber) return;
            IsGenerating = false;
            // The words to try a voice with have no Repeat button.
            StartSample(speech, loop: current is PronunciationEntry,
                        isOnce: isOnce || current is VoiceEntry);
        } catch(Exception ex) when(ex is TaskAgiException || IsFileError(ex)) {
            if(number != playNumber) return;
            StopPlaying();
            string what = current is PronunciationEntry ? "pronunciation" : "dialog";
            status.Text = $"Couldn't play the {what}. {ex.Message}";
        } finally {
            ShowGenerated();
        }
    }

    // Plays the sound in the panel, or the one that the cue there plays, as the cue plays it.
    async Task PlaySoundAsync() {
        int number = playNumber;
        try {
            var sample = (SoundSample)ReadSample(out string mistake) ??
                         throw new InvalidDataException(mistake);
            playingSample = sample;
            IsReadingSound = true;
            (byte[] audio, string problem) = await Task.Run(() => LoadSound(sample));
            if(number != playNumber) return;
            IsReadingSound = false;
            if(problem is not null) throw new InvalidDataException(problem);
            StartSample(audio, sample.Loop, sample.Seconds, sample.RampStart,
                        sample.RampEnd);
            playingRecipe = (current is ScriptEntry cue ? FindRecipe(cue) : current,
                             new SoundRun(sample.Path, sample.TrimStart, sample.Tempo,
                                          sample.Loop ? SoundSampler.FindSeconds(audio) : null));
            notesTimer.Start();
            ShowNotes();
        } catch(Exception ex) when(IsFileError(ex)) {
            if(number != playNumber) return;
            StopPlaying();
            status.Text = $"Couldn't play the sound. {ex.Message}";
        }
    }

    // Returns the sound's audio, or what is wrong with its file. This runs in the background, as a
    // big file can take a while. An exception that left it would stop the debugger, even though
    // PlaySoundAsync would catch it.
    (byte[] Audio, string Problem) LoadSound(SoundSample sample) {
        try {
            return (sounds.GetToPlay(sample), null);
        } catch(Exception ex) when(IsFileError(ex)) {
            return (null, ex.Message);
        }
    }

    // Returns everything about what Play would play that can be heard, as something to compare.
    // This is null if there is a mistake in it, and "problem" is then what is wrong with a sound
    // or a pronunciation.
    // It doesn't throw, as it is called after every letter that is typed.
    object ReadSample(out string problem) {
        problem = null;
        return current switch {
            SoundEntry sound                    =>
                SoundSampler.TryRead(sound, Folder, out problem, Document),
            ScriptEntry { Cue: not null } entry =>
                SoundSampler.TryRead(entry.Cue, Folder, out problem, Document),
            ScriptEntry entry                   => DialogSampler.ReadContents(entry),
            PronunciationEntry pronunciation    =>
                DialogSampler.ReadContents(pronunciation, Document, out problem),
            VoiceEntry character                =>
                DialogSampler.ReadContents(character, SampleDialog, Document),
            _                                   => null,
        };
    }

    // Stops what is playing, or is paused or being generated, if it has been changed, so that the
    // next Play uses the change. A cue that becomes one that stops a sound has no buttons either.
    void StopChangedSample() {
        if(playingVoice is not null && playingVoice != (current as VoiceEntry)?.Voice) {
            StopPlaying();
        }
        if(playingSample is null || playingSample.Equals(ReadSample(out _))) return;
        StopPlaying();
    }

    // Stops the speech or sound if it is playing. Any speech that is still being generated is kept
    // for the next time, as it is already paid for, but isn't played.
    void StopPlaying() {
        playNumber++;
        if(synthesizing is null) MusicScore?.Stop();
        player?.Stop();
        playingSample = null;
        playingVoice = null;
        IsSampleStarted = IsSamplePlaying = IsVoicePlaying = false;
        IsGenerating = IsReadingSound = IsLoadingVoice = false;
        playingRecipe = default;
        notesTimer.Stop();
        ShowNotes();
        if(status.Text is GeneratingSpeech or LoadingVoice) status.Text = "";
    }

    // Takes the setting out, as clearing its field does, but always as a step of its own.
    void OnResetSetting(object sender, RoutedEventArgs e) {
        if(IsReadOnly) return;
        var row = (SettingRow)e.Source;
        history.Do(() => row.SetCurrentValue(SettingRow.ValueProperty, ""));
    }

    void OnChooseAction(object sender, RoutedEventArgs e) {
        var action = (CueAction)((Control)sender).Tag;
        SoundCue cue = ((ScriptEntry)current).Cue;
        if(IsReadOnly || cue.Action == action) return;
        (IReadOnlyList<string> gone, IReadOnlyList<string> back) = ([], []);
        history.Do(() => (gone, back) = cue.ChangeAction(action));
        string what = action == CueAction.Stop ? "stops a sound" : "waits for a sound";
        status.Text = gone.Count > 0
            ? $"Took out {Join(gone)}, which a cue that {what} can't have. Play, or Undo, brings " +
              $"{(gone.Count == 1 ? "it" : "them")} back."
            : back.Count > 0 ? $"Brought back {Join(back)}." : "";

        static string Join(IReadOnlyList<string> names) => names.Count == 1 ? names[0]
            : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";
    }

    void OnChooseMood(object sender, RoutedEventArgs e) {
        var mood = (string)((Control)sender).DataContext;
        var entry = (SpeechEntry)current;
        bool isChosen = entry.Mood.Equals(mood, StringComparison.OrdinalIgnoreCase);
        entry.Mood = isChosen ? "" : mood;
    }

    void OnEntryBoxChanged(object sender, AvaloniaPropertyChangedEventArgs e) {
        if(e.Property != TextBox.CaretIndexProperty) return;
        ShowCanInsertSound();
        if(sender is TextBox { IsFocused: true, DataContext: TextEntry entry } box) {
            FollowCommentAt(entry, CaretOf(box));
        }
    }

    // Returns where the cursor is in the text of the current entry, or was before the focus went to
    // the panel. If something is selected, it is the start of that.
    int FindCursor() {
        if(lastTextBox is null || !IsEntryBox(lastTextBox) || lastTextBox.DataContext != current) {
            return currentPosition;
        }
        return StartOf(lastTextBox) +
               Math.Min(lastTextBox.CaretIndex,
                        Math.Min(lastTextBox.SelectionStart, lastTextBox.SelectionEnd));
    }

    void ShowCanInsertSound() {
        CanInsertSound = !IsReadOnly && current is ScriptEntry entry &&
                         entry.CanInsertSound(FindCursor());
    }

    void ShowCanLinkToFile() {
        CanLinkToFile = !IsReadOnly && current is ScriptEntry entry &&
                        Document.CanLinkToFile(entry);
    }

    // Lists the vocal sounds under the button, and puts the one that is chosen where the cursor is.
    void OnInsertSound(object sender, RoutedEventArgs e) {
        var menu = new MenuFlyout();
        foreach(string tag in ScriptParser.SoundTags) {
            string name = tag.Replace('_', ' ');
            var item = new MenuItem { Header = char.ToUpperInvariant(name[0]) + name[1..] };
            item.Click += (_, _) => InsertSound(tag);
            menu.Items.Add(item);
        }
        menu.ShowAt((Control)sender);
    }

    void InsertSound(string tag) {
        ShowCanInsertSound();
        if(!CanInsertSound) return;
        var entry = (ScriptEntry)current;
        int position = FindCursor();
        history.Do(() => position = entry.InsertSound(tag, position));
        GoToEntry(entry, position);
    }

    void OnChooseLevel(object sender, RoutedEventArgs e) {
        ((ScriptEntry)current).Level = (DivisionLevel)((Control)sender).Tag;
    }

    // The folder that the last linked chapter is in, or the script's if there is none.
    string ChapterFolder =>
        Document.Entries.LastOrDefault(entry => entry.IsLinked)?.File.Path is string last
            ? Path.GetDirectoryName(ChapterLinks.Resolve(Folder, last)) : Folder;

    // Returns the heading of the chapter that is in the file, whose path is a full one, or null.
    ScriptEntry FindChapterIn(string full) {
        return Document.Entries.FirstOrDefault(entry => entry.IsLinked && ChapterLinks.IsSameFile(
            ChapterLinks.Resolve(Folder, entry.File.Path), full));
    }

    // A chapter's file may not have been saved yet.
    bool IsTaken(string full) => File.Exists(full) || FindChapterIn(full) is not null;

    // Has the user save a script that has never been saved. Returns false if they don't.
    async Task<bool> SaveForLinksAsync() {
        if(path is not null) return true;
        string answer = await MessageWindow.AskAsync(this, "Save the script first?",
            "The script has to be saved first, because the links to its chapters start from " +
            "its folder.", ["Save", "Cancel"]);
        return answer == "Save" && await SaveAsync();
    }

    // Puts a chapter from a file that the user chooses in place of the current one, which is empty.
    async void OnLinkToFile(object sender, RoutedEventArgs e) {
        var heading = (ScriptEntry)current;
        if(!await SaveForLinksAsync()) return;
        IReadOnlyList<IStorageFile> chosen = await StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions {
                Title                  = "Link to Existing File",
                SuggestedStartLocation =
                    await StorageProvider.TryGetFolderFromPathAsync(ChapterFolder),
                FileTypeFilter         = [ChapterTypes],
            });
        string file = chosen.FirstOrDefault()?.TryGetLocalPath();
        if(file is not null) await LinkToFileAsync(heading, Path.GetFullPath(file));
    }

    // Links the empty chapter that "heading" starts to the file that was chosen, whose path is a
    // full one, or to a copy of that if it can't be used where it is.
    async Task LinkToFileAsync(ScriptEntry heading, string chosen) {
        if(!Document.CanLinkToFile(heading)) return;
        if(FindChapterIn(chosen) is ScriptEntry other) {
            await MessageWindow.TellAsync(this, "This file is already linked",
                $"{Path.GetFileName(chosen)} is already in this script, as the chapter " +
                $"“{titles[other]}”. A file can only be linked to once.");
            return;
        }
        if(!ChapterLinks.IsChapterFile(chosen)) {
            await MessageWindow.TellAsync(this, "Choose another file",
                $"The name of a chapter's file must end in {ChapterLinks.FileExtension}.");
            return;
        }
        string link = ChapterLinks.Relate(Folder, chosen);
        bool canLink = ChapterLinks.Split($"[{link}]") is not null &&
                       ChapterLinks.Resolve(Folder, link) is not null;
        ChapterText chapter = null;
        if(canLink) {
            chapter = await ReadChapterAsync(chosen, link, File.ReadAllBytes);
            if(chapter is null) return;
        }
        if(!canLink || chapter.Owner is not null) {
            string reason = canLink
                ? $"It is a chapter of another script, {chapter.Owner}."
                : "The script can't link to it where it is. It has to be on the same drive, " +
                  "without square brackets in its path.";
            string folder = ChapterFolder;
            string name = ChapterLinks.FindFreeName(
                Path.GetFileNameWithoutExtension(chosen).Replace('[', '_').Replace(']', '_'),
                name => IsTaken(Path.Combine(folder, name + ChapterLinks.FileExtension)));
            string copy = Path.Combine(folder, name + ChapterLinks.FileExtension);
            link = ChapterLinks.Relate(Folder, copy);
            string answer = await MessageWindow.AskAsync(this, "Link to a copy of this file?",
                $"{chosen}\n\n{reason}\n\nDo you want to make a copy of it for this script, " +
                $"{link}? The file itself stays as it is.", ["Link to Copy", "Cancel"]);
            if(answer != "Link to Copy") return;
            try {
                byte[] contents = ChapterLinks.MakeCopy(File.ReadAllBytes(chosen), copy, path);
                chapter = await ReadChapterAsync(chosen, link, _ => contents);
                if(chapter is null) return;
                using var stream = new FileStream(copy, FileMode.CreateNew);
                stream.Write(contents);
            } catch(Exception ex) when(IsFileError(ex)) {
                await MessageWindow.ShowErrorAsync(this, "Couldn't make the copy", link,
                                                   ex.Message);
                return;
            }
        }
        LinkToFile(heading, link, chapter);
    }

    // Puts the current chapter in a file of its own, which the user chooses.
    async void OnMoveToFile(object sender, RoutedEventArgs e) {
        var heading = (ScriptEntry)current;
        if(!await SaveForLinksAsync()) return;
        string start = ChapterFolder;
        string name = ChapterLinks.SuggestName(
            heading.Title,
            Document.FindChapter(Document.Entries.IndexOf(heading))
                    .Where(entry => entry.IsDialog).Select(entry => entry.Words),
            name => IsTaken(Path.Combine(start, name + ChapterLinks.FileExtension)));
        IStorageFile file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions {
            Title                  = "Move Chapter to File",
            SuggestedFileName      = name,
            SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(start),
            DefaultExtension       = ChapterLinks.FileExtension[1..],
            FileTypeChoices        = [ChapterTypes],
            ShowOverwritePrompt    = true,
        });
        string chosen = file?.TryGetLocalPath();
        if(chosen is null || !Document.Entries.Contains(heading)) return;
        await MoveToFileAsync(heading, chosen);
    }

    // Puts the chapter that "heading" starts in the file that was chosen, in place of any that is
    // there, and writes that at once. Nothing else is saved, so the script on disk has the chapter
    // itself until the user saves it.
    async Task MoveToFileAsync(ScriptEntry heading, string chosen) {
        string link = ChapterLinks.Relate(Folder, chosen);
        string mistake =
            !ChapterLinks.IsChapterFile(chosen)
                ? $"The name of a chapter's file must end in {ChapterLinks.FileExtension}."
            : ChapterLinks.Split($"[{link}]") is null
                ? "The path of a chapter's file can't have square brackets in it."
            : ChapterLinks.Resolve(Folder, link) is null
                ? "A chapter's file has to be on the same drive as the script."
            : FindChapterIn(Path.GetFullPath(chosen)) is not null
                ? "Another chapter of this script is in that file."
            : null;
        if(mistake is not null) {
            await MessageWindow.TellAsync(this, "Choose another file", mistake);
            return;
        }
        // The file dialog has asked about replacing it.
        scriptFiles.Accept(chosen);
        history.Do(() => Document.MoveToFile(heading, link));
        List<TextEntry> chapter =
            [.. Document.FindChapter(Document.Entries.IndexOf(heading))];
        if(ScriptDocumentChecker.Check(Document, Folder, files).Any(
               problem => problem.BlocksSaving && chapter.Contains(problem.Item))) {
            status.Text = $"{link} will be made when you save the script, as the chapter has " +
                          "mistakes that have to be put right first.";
            return;
        }
        try {
            scriptFiles.SaveChapter(Document, heading.File);
        } catch(Exception ex) when(IsFileError(ex)) {
            await MessageWindow.ShowErrorAsync(this, "Couldn't save the chapter", link, ex.Message);
            return;
        }
        status.Text = $"Saved the chapter in {link}. The script itself isn't saved yet.";
        Refresh();
    }

    void OnBringBack(object sender, RoutedEventArgs e) {
        var heading = (ScriptEntry)current;
        string link = heading.File.Path;
        history.Do(() => heading.File = null);
        status.Text = $"The chapter is in the script again. {link} is left as it is, and " +
                      "isn't used.";
    }

    // Makes a script of its own from the current chapter, in a file that the user chooses.
    async void OnExportToScript(object sender, RoutedEventArgs e) {
        var heading = (ScriptEntry)current;
        FinishEntries();
        IStorageFolder start = await StartFolderAsync();
        string startPath = start?.TryGetLocalPath();
        string name = ChapterLinks.SuggestName(
            heading.Title,
            Document.FindChapter(Document.Entries.IndexOf(heading))
                    .Where(entry => entry.IsDialog).Select(entry => entry.Words),
            name => startPath is not null &&
                    File.Exists(Path.Combine(startPath, name + ScriptParser.FileExtension)));
        IStorageFile file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions {
            Title                  = "Export Chapter to Script File",
            SuggestedFileName      = name,
            SuggestedStartLocation = start,
            DefaultExtension       = ScriptParser.FileExtension[1..],
            FileTypeChoices        = [ScriptTypes],
            ShowOverwritePrompt    = true,
        });
        string chosen = file?.TryGetLocalPath();
        if(chosen is null || !Document.Entries.Contains(heading)) return;
        chosen = Path.GetFullPath(chosen);
        string mistake =
            !HasScriptExtension(chosen)
                ? $"A script file's name must end in {ScriptParser.FileExtension}."
            : path is not null && ChapterLinks.IsSameFile(chosen, Path.GetFullPath(path))
                ? "That is the script that you have open. Choose another name."
            : null;
        if(mistake is not null) {
            await MessageWindow.TellAsync(this, "Choose another file", mistake);
            return;
        }
        try {
            ScriptFiles.WriteSafely(
                [(chosen, ChapterExporter.Export(Document, heading, Folder, chosen))]);
        } catch(Exception ex) when(IsFileError(ex)) {
            await MessageWindow.ShowErrorAsync(this, "Couldn't export the chapter", chosen,
                                               ex.Message);
            return;
        }
        status.Text = $"Exported a copy of the chapter to {chosen}";
        IReadOnlyList<string> left = ChapterExporter.FindLeftOut(Document, heading, live.Mix);
        if(left.Count > 0) {
            status.Text += ". These sounds from before it may still have been playing, and " +
                           $"aren't in it: {string.Join(", ", left)}";
        }
    }

    // Puts a copy of a script that the user chooses in place of the current chapter, which is
    // empty.
    async void OnImportScript(object sender, RoutedEventArgs e) {
        var heading = (ScriptEntry)current;
        IReadOnlyList<IStorageFile> chosen = await StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions {
                Title                  = "Import from Script File",
                SuggestedStartLocation = await StartFolderAsync(),
                FileTypeFilter         = [ScriptTypes],
            });
        string file = chosen.FirstOrDefault()?.TryGetLocalPath();
        if(file is not null) await ImportScriptAsync(heading, file);
    }

    // Imports a script into the empty chapter that "heading" starts, once the user has said what to
    // do about each thing that both scripts have, but not the same. Nothing changes before that.
    async Task ImportScriptAsync(ScriptEntry heading, string file) {
        string name = Path.GetFileName(file);
        ScriptImporter importer;
        try {
            if(!HasScriptExtension(file)) {
                throw new InvalidDataException(
                    $"A script file's name must end in {ScriptParser.FileExtension}.");
            }
            importer = ScriptImporter.Open(file);
            await AddSpeechBesideAsync(file);
        } catch(Exception ex) when(IsFileError(ex)) {
            await MessageWindow.ShowErrorAsync(this, "Couldn't import the script", file,
                                               ex.Message);
            return;
        }
        if(importer.HasLinks && !await SaveForLinksAsync()) return;
        FinishEntries();
        IReadOnlyList<ImportConflict> conflicts = importer.FindConflicts(Document, Folder,
                                                                         heading);
        for(int i = 0; i < conflicts.Count; i++) {
            var window = new ImportConflictWindow(importer, conflicts[i], name, i + 1,
                                                  conflicts.Count);
            if(!await window.ShowDialog<bool>(this)) {
                status.Text = "Nothing was imported";
                return;
            }
        }
        if(!Document.CanLinkToFile(heading)) return;
        int count = 0;
        history.Do(() => {
            count = importer.Apply(heading);
            FillIn();
        }, description: $"Import {name}");
        GoToEntry(heading, 0, hasCursor: false);
        status.Text = $"Imported {count} chapter{(count == 1 ? "" : "s")} from {name}";
        if(importer.HasLinks) {
            status.Text += ". The copies of its chapters' files are made when you save the script";
        }
        if(importer.StillPlaying.Count > 0) {
            status.Text += ". Still playing after it, until you stop them: " +
                           string.Join(", ", importer.StillPlaying);
        }
    }

    // Puts a chapter in place of the link to it that the user has typed.
    async void OnLoadChapter(object sender, RoutedEventArgs e) {
        var entry = (ScriptEntry)current;
        if(path is null) {
            await MessageWindow.TellAsync(this, "The script isn't saved yet",
                "Save the script first, because the link starts from its folder.");
            return;
        }
        HashSet<string> used = Document.Entries.Where(other => other.IsLinked)
            .Select(other => ChapterLinks.Resolve(Folder, other.File.Path).ToUpperInvariant())
            .ToHashSet();
        ChapterText chapter =
            ChapterLinks.Open(path, entry.UnfollowedLink, File.ReadAllBytes, used);
        if(chapter.Mistake is not null) {
            await MessageWindow.ShowErrorAsync(this, "Couldn't load the chapter",
                                               entry.UnfollowedLink, chapter.Mistake);
            return;
        }
        scriptFiles.Accept(chapter.FullPath);
        ScriptEntry heading = null;
        history.Do(() => heading = ScriptDocumentFile.LoadChapter(Document, entry, chapter),
                   description: $"Load {entry.UnfollowedLink}");
        GoToEntry(heading, 0, hasCursor: false);
    }

    void OnEditSpeaker(object sender, RoutedEventArgs e) {
        VoiceEntry speaker = ((ScriptEntry)current).Speaker;
        if(speaker is not null) SelectEntry(speaker);
    }

    void OnEditSound(object sender, RoutedEventArgs e) {
        SoundEntry sound = ((SoundCue)((Control)sender).DataContext).Sound;
        // A cue that has only just been started has no sound yet.
        if(Document.Sounds.Contains(sound)) {
            SelectEntry(sound);
        } else if(Document.FindInline(sound) is ScriptEntry entry) {
            SelectEntry(entry);
        }
    }

    // Moves the sound that is in the current cue to the list, and asks for its name if it has none
    // that can be used.
    async void OnNameSound(object sender, RoutedEventArgs e) {
        var entry = (ScriptEntry)current;
        SoundEntry sound = entry.Cue.Sound;
        string name = sound.Name.Trim();
        if(ScriptDocumentChecker.DescribeNameMistake(Document, sound, name) is not null) {
            name = await new NameSoundWindow(Document, sound).ShowDialog<string>(this);
            if(name is null) return;
        }
        history.Do(() => {
            entry.Finish();
            Document.NameSound(entry, name);
        }, description: $"Move '{name}' to Sounds");
        SelectInPanel();
        status.Text = $"'{name}' is in Sounds now, so any cue can play it.";
    }

    async void OnBrowse(object sender, RoutedEventArgs e) {
        var sound = (SoundEntry)current;
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions {
                Title                  = "Choose a Sound",
                SuggestedStartLocation = await StartFolderAsync(),
                FileTypeFilter         = [SoundFiles],
            });
        string soundPath = files.FirstOrDefault()?.TryGetLocalPath();
        if(soundPath is null) return;

        // Scripts use forward slashes, which work on every system.
        if(Folder is not null) soundPath = Path.GetRelativePath(Folder, soundPath);
        sound.Path = soundPath.Replace(Path.DirectorySeparatorChar, '/');
    }

    void OnScore(object sender, RoutedEventArgs e) => OpenScore();

    SoundEntry ScoreSound => current as SoundEntry ?? (current as ScriptEntry)?.Cue?.Sound;

    // A cue can keep playing under a dialog. Keep that music in view until another
    // music cue takes its place, even as the script follows the speech.
    ScriptEntry MusicCue() {
        if(IsSampleStarted || IsReadingSound) return null;
        if(!IsMixPlaying && (current is not ScriptEntry || current != playback.Entry)) return null;
        return playback.Sounds.LastOrDefault(cue =>
            Score.DescribeProblem(cue.Cue?.Sound?.Path) is null);
    }

    void FollowScore() {
        scoreCue = MusicCue();
        SoundEntry sound = scoreCue?.Cue.Sound ?? ScoreSound;
        if(Score.DescribeProblem(sound?.Path) is not null) {
            MusicScore.ShowRecipe(sound is { IsRecipe: true } ? sound : null, Document,
                                  sounds, null);
            return;
        }
        TextEntry written = Document.FindInline(sound) ?? (TextEntry)sound;
        MusicScore.ShowRecipe(sound, Document, sounds, sound.Path, written.SourceText);
    }

    // A regular window can go behind the script and be brought back from the taskbar.
    // Opening it must leave any playback in progress alone.
    void OpenScore() {
        if(MusicScore is not null) {
            if(MusicScore.WindowState == WindowState.Minimized) {
                MusicScore.WindowState = WindowState.Normal;
            }
            MusicScore.Activate();
            return;
        }
        MusicScore = new ScoreWindow(player, WindowSettings) { BeforePlay = BeforeScore };
        MusicScore.TimeChanged += () => {
            synthesizing?.ShowKeys();
            ShowNotes();
        };
        MusicScore.Closed += (_, _) => {
            MusicScore = null;
            scoreCue = null;
            synthesizing?.ShowScore(null);
        };
        if(synthesizing is not null) {
            synthesizing.ShowScore(MusicScore);
        } else {
            FollowScore();
            ShowNotes();
        }
        MusicScore.Show();
    }

    // A detached window can still get a click while a dialog is using the player.
    bool BeforeScore() {
        Window owner = synthesizing ?? (Window)this;
        Window busy = owner.OwnedWindows.FirstOrDefault(w =>
            w is VoiceWindow or TrimWindow or TapWindow);
        if(busy is not null) {
            busy.Activate();
            return false;
        }
        if(synthesizing is not null) {
            synthesizing.StopSound();
        } else {
            StopPlaying();
            PauseMix(goToEntry: false);
        }
        return true;
    }

    // Opens the dialog for a sound that needs no file.
    async void OnSynthesize(object sender, RoutedEventArgs e) {
        SoundEntry sound = current as SoundEntry ?? ((ScriptEntry)current).Cue.Sound;
        if(await SynthesizeAsync(sound) is not string recipe) return;
        history.Do(() => {
            // The trims were for the file that it had.
            if(SoundSampler.IsFile(sound.Path) || SoundSampler.IsTbd(sound.Path)) {
                sound.TrimStart = sound.TrimEnd = "";
            }
            sound.Path = recipe;
        });
    }

    // Makes the synthesized sound in the panel again, whatever was kept of it, and plays it. If
    // that can make a difference that is easy to hear, it gets another seed.
    async void OnRegenerate(object sender, RoutedEventArgs e) {
        SoundEntry sound = current as SoundEntry ?? (current as ScriptEntry)?.Cue?.Sound;
        if(IsReadOnly || sound is not { IsRecipe: true }) return;
        StopPlaying();
        PauseMix(goToEntry: false);
        string recipe = SynthRecipe.Reseed(sound.Path);
        sounds.Forget(sound.Path);
        sounds.Forget(recipe);
        if(recipe != sound.Path) {
            history.Do(() => sound.Path = recipe, description: "Regenerate a sound");
        }
        // The mix has to be made again even if the script is the same.
        UpdateMixSoon();
        await PlaySoundAsync();
    }


    async void OnBrowseCover(object sender, RoutedEventArgs e) {
        var cover = (MetadataField)((Control)sender).DataContext;
        ShowInPanel(cover.Entry);
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions {
                Title                  = "Choose a Cover",
                SuggestedStartLocation = await StartFolderAsync(),
                FileTypeFilter         = [PictureFiles],
            });
        string picturePath = files.FirstOrDefault()?.TryGetLocalPath();
        if(picturePath is null) return;
        if(Folder is not null) picturePath = Path.GetRelativePath(Folder, picturePath);
        cover.Value = picturePath.Replace(Path.DirectorySeparatorChar, '/');
    }


    // Pastes several lines as one, as the value is a single line in the file. The box would leave
    // out all but the first.
    async void OnPasteValue(object sender, RoutedEventArgs e) {
        var box = (TextBox)sender;
        if(box.IsReadOnly) return;
        e.Handled = true;
        string text = Clipboard is null ? null : await Clipboard.TryGetTextAsync();
        if(string.IsNullOrEmpty(text)) return;
        text = text.ReplaceLineEndings("\n").Trim('\n');
        box.SelectedText = Regex.Replace(text, @"\s*\n\s*", " ");
    }


    // The audio of the whole script

    // Brings the mix up to date with the document, and goes on playing it if it was.
    void UpdateMix() {
        bool wasPlaying = IsMixPlaying;
        ScriptMix mix = live.Update(Document, problems, Folder, files, current as ScriptEntry);
        ControlMix(() => playback.Load(mix));
        if(wasPlaying && playback.State == PlaybackState.Paused) ShowGap();
        ShowMissingSoon();
    }

    // Shows in the status line how much speech Generate would make, after what the user does in the
    // meantime. An example never makes any.
    void ShowMissingSoon() {
        if(isMissingDue) return;
        isMissingDue = true;
        Dispatcher.UIThread.Post(() => {
            isMissingDue = false;
            if(!IsVisible) return;
            (int count, double minutes) = IsReadOnly ? (0, 0) : sampler.FindMissing(
                Document.Entries.Where(entry => live.StateOf(entry) == MixState.NoSpeech));
            missingText.Text = count == 0 ? "" : string.Create(CultureInfo.InvariantCulture,
                $"{count:N0} {(count == 1 ? "dialog needs" : "dialogs need")} speech, " +
                $"{(minutes < 0.01 ? "less than 0.01" : $"about {minutes:0.00}")} min");
            ToolTip.SetTip(missingText, count == 0 ? null
                : $"{missingText.Text}. Audio > Generate Speech… makes all of it.");
        }, DispatcherPriority.Background);
    }

    // Does that once, however often this is called before then. It can be called on any thread. What
    // the user does in the meantime goes first.
    void UpdateMixSoon() {
        if(Interlocked.Exchange(ref isMixDue, 1) == 1) return;
        Dispatcher.UIThread.Post(() => {
            Interlocked.Exchange(ref isMixDue, 0);
            if(!IsVisible) return;
            UpdateMix();
            ShowGenerated();
        }, DispatcherPriority.Background);
    }

    // Has the tooltips of the buttons that play the script open above all of those. At the bottom
    // of the screen, they would otherwise be moved over the other buttons, and take their clicks.
    void KeepTipsOffTransport() {
        var transport = this.FindControl<Border>("Transport");
        foreach(Control control in transport.GetLogicalDescendants().OfType<Control>()) {
            if(ToolTip.GetTip(control) is null) continue;
            ToolTip.SetPlacement(control, PlacementMode.Custom);
            ToolTip.SetCustomPopupPlacementCallback(control, place => {
                Rect all = new Rect(transport.Bounds.Size).TransformToAABB(
                    transport.TransformToVisual(this) ?? Matrix.Identity);
                place.AnchorRectangle = place.AnchorRectangle.WithY(all.Y);
                (place.Anchor, place.Gravity) = (PopupAnchor.Top, PopupGravity.Top);
                place.Offset = new Point(0, -2);
            });
        }
    }

    // Plays it from the entry that the user has gone to, or pauses it.
    void OnPlayMix(object sender, RoutedEventArgs e) => PlayMix();

    void PlayMix() {
        if(IsMixPlaying) {
            PauseMix(goToEntry: true);
            return;
        }
        // The mouse can't press it then, but the keyboard can.
        if(IsMixBusy || !HasMix) return;
        OpenSection("Script");
        StopPlaying();
        shownEntry = null; // so that this goes there, even if it is where it was paused
        ControlMix(() => {
            // It would otherwise play what is still being prepared as it was before.
            playback.Load(live.CatchUp());
            bool isPlaying = playback.Play(current as ScriptEntry);
            status.Text = isPlaying ? "" : "Nothing from here on can be played yet. Generate its " +
                                           "speech to hear it.";
        });
    }

    void OnLoop(object sender, RoutedEventArgs e) {
        ControlMix(() => playback.SetLooping(((ToggleButton)sender).IsChecked == true));
    }

    // These go to another part of the script, and take the audio along. They are as useful for
    // editing when there is nothing to play.

    void OnRewindToStart(object sender, RoutedEventArgs e) => SkipTo(parts => parts[0]);

    void OnRewind(object sender, RoutedEventArgs e) {
        List<ScriptEntry> parts = PartsOfScript;
        if(parts.Count == 0) return;
        ScriptEntry entry = null;
        ControlMix(() => entry = playback.FindBack(parts, PlaceInScript));
        if(entry is not null) SkipTo(_ => entry);
    }

    void OnSkipBack(object sender, RoutedEventArgs e) => SkipSeconds(-PlayButtons.SkipSeconds);

    void OnSkipOn(object sender, RoutedEventArgs e) => SkipSeconds(PlayButtons.SkipSeconds);

    // Goes through the time of the script, also into other entries, and selects the one that it
    // gets to. It stays paused if it isn't playing, and Play then goes on from there.
    void SkipSeconds(double seconds) {
        StopPlaying();
        ControlMix(() => playback.Skip(seconds, PlaceInScript));
        if(!IsMixPlaying) GoToPlaying();
        ShowMixBusy();
    }

    void OnForward(object sender, RoutedEventArgs e) {
        SkipTo(parts => parts[Math.Min(parts.Count - 1, parts.IndexOf(PlaceInScript) + 1)]);
    }

    void OnForwardToEnd(object sender, RoutedEventArgs e) => SkipTo(parts => parts[^1]);

    // The entry of the script that the user is in, or where the audio is if they aren't in any.
    ScriptEntry PlaceInScript => current as ScriptEntry ?? playback.Entry;

    // The entries of the script that aren't blank.
    List<ScriptEntry> PartsOfScript =>
        Document.Entries.Where(part => part.Text.Trim() != "").ToList();

    // Goes to the start of the entry that "choose" picks from those that aren't blank. If the audio
    // is playing, it goes on from there, or pauses if that can't be played.
    void SkipTo(Func<List<ScriptEntry>, ScriptEntry> choose) {
        List<ScriptEntry> parts = PartsOfScript;
        if(parts.Count == 0) return;
        ScriptEntry entry = choose(parts);
        StopPlaying();
        // GoToEntry only moves the audio if it is playing and this is another entry.
        if(entry == current || !IsMixPlaying) ControlMix(() => playback.GoTo(entry));
        GoToEntry(entry, entry.ContentStart, hasCursor: false);
    }

    // Pauses the audio, if it is playing. If "goToEntry" is true, the entry that it had got to is
    // selected.
    void PauseMix(bool goToEntry) {
        if(!IsMixPlaying) return;
        isPausedToLook = !goToEntry;
        ControlMix(playback.Pause);
        isPausedToLook = false;
        if(goToEntry) GoToPlaying();
    }

    // Moves the audio to the entry, which the user has gone to, if it is playing. It pauses if it
    // can't play that: a part without speech, or a character or sound, which the user wants to look
    // at.
    void MoveMix(TextEntry entry) {
        if(!IsMixPlaying) return;
        if(entry is not ScriptEntry part) {
            PauseMix(goToEntry: false);
            return;
        }
        ControlMix(() => {
            playback.GoTo(part);
            // The user is there already. Scrolling would move the text under the pointer.
            shownEntry = playback.Entry;
        });
        // ShowPlayback takes that for nothing new, but the navigation pane has to go there too.
        if(IsMixPlaying) chosenItem = null;
        FollowOutline();
        if(playback.State == PlaybackState.Paused) status.Text = PausedAtGap;
    }

    // Shows how far the audio has got. It pauses by itself at anything that can't be played.
    void FollowMix() {
        // A button that loses the focus while it is held down isn't clicked.
        if(this.FindControl<Border>("Transport").GetVisualDescendants().OfType<Button>()
               .Any(button => button.IsPressed)) {
            return;
        }
        ControlMix(playback.Update);
        if(playback.State == PlaybackState.Paused) ShowGap();
    }

    // Shows where the audio has paused by itself, and why.
    void ShowGap() {
        status.Text = PausedAtGap;
        GoToPlaying();
    }

    // Selects the entry that the audio has got to.
    void GoToPlaying() {
        if(playback.Entry is not ScriptEntry entry || !Document.Entries.Contains(entry)) return;
        // Someone who is typing there needs the cursor to stay where it is.
        if(FocusManager.GetFocusedElement() is TextBox box && IsEntryBox(box) &&
           box.DataContext == entry) {
            return;
        }
        isFollowing = true;
        SelectEntry(entry);
        isFollowing = false;
    }

    // Does something of the playback's, and shows what came of it.
    void ControlMix(Action action) {
        try {
            action();
        } catch(IOException ex) {
            playback.Stop();
            status.Text = $"Couldn't play the audio. {ex.Message}";
        }
        ShowPlayback();
    }

    // Shows what playback is doing, in the buttons and the script. While it plays, the entry
    // that it has got to is selected, and the script scrolls to it.
    void ShowPlayback() {
        HasMix = live.HasAudio || live.IsPreparing;
        IsMixPlaying = playback.State == PlaybackState.Playing;
        ShowMixBusy();
        playbackTimer.IsEnabled = IsMixPlaying;
        MarkAllPlaying();
        if(MusicScore is not null && synthesizing is null && scoreCue != MusicCue()) FollowScore();
        ShowNotes();

        if(playback.Entry == shownEntry) return;
        shownEntry = playback.Entry;
        // The navigation pane goes on from what was chosen in it.
        if(IsMixPlaying) chosenItem = null;
        FollowOutline();
        if(shownEntry is null || !IsMixPlaying) return;
        GoToPlaying();
        ShowRow(entriesList.ContainerFromItem(shownEntry));
    }

    // Shows where the audio is, or where Play would start, and how long all of it is. That isn't
    // known until everything can be played.
    void ShowMixTime() {
        // This is while another script is opened too, when there is none.
        if(playback.Mix is not ScriptMix mix || !live.HasAudio) {
            mixTime.Text = "";
            return;
        }
        double time = playback.Time;
        if(!IsMixPlaying) {
            ScriptEntry next = mix.FindNext(PlaceInScript);
            time = playback.FindPause(PlaceInScript) ?? (next is null ? 0 : mix.StartOf(next));
        }
        mixTime.Text = Format(time) +
                       (live.IsComplete ? $" of {Format(mix.Layout.Seconds)}" : "");

        static string Format(double seconds) {
            TimeSpan length = TimeSpan.FromSeconds(Math.Max(0, seconds));
            return length.ToString(length.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss",
                                   CultureInfo.InvariantCulture);
        }
    }

    // Shows whether Play has to wait for what it would play, or is waiting for it already.
    void ShowMixBusy() {
        ShowMixTime();
        ScriptEntry place = PlaceInScript;
        IsMixBusy = IsMixPlaying ? playback.IsWaiting
                                 : live.MustWait(place, playback.FindPause(place));
    }

    // Whether the user is holding the scroll bar of the script with the mouse. Nothing else may
    // scroll it then, so that they can look around while the audio plays. It scrolls again when the
    // audio gets to the next entry after that. Its bars are in its template. Looking through all
    // the rows for them takes milliseconds.
    bool IsScrollBarHeld => scroller
        .GetTemplateDescendants().OfType<ScrollBar>().SelectMany(bar => bar.GetVisualDescendants())
        .Any(part => part is Thumb thumb && thumb.Classes.Contains(":pressed") ||
                     part is Button { IsPressed: true });

    void MarkAllPlaying() {
        foreach(Control container in entriesList.GetRealizedContainers()) MarkPlaying(container);
    }

    // Whether to show where the audio has got to. During a pause that is only while Play would go
    // on from there, and not once the user has gone to another entry.
    bool IsPlaybackShown =>
        IsMixPlaying || current is not ScriptEntry || current == playback.Entry;

    // Marks the entry that the audio has got to, and the sounds there.
    void MarkPlaying(Control container) {
        object entry = entriesList.ItemFromContainer(container);
        bool isShown = IsPlaybackShown;
        bool isPlaying = isShown && entry is not null && entry == playback.Entry;
        container.Classes.Set("playing", isPlaying);
        container.Classes.Set("sounding",
                              isShown && !isPlaying && playback.Sounds.Contains(entry));
    }

    // A preview in Score or the panel takes precedence over a paused mix. For a cue,
    // light up the inline recipe. Score can also play the recipe in Sounds directly.
    void ShowNotes() {
        var words = new List<(TextBox, SynthToken)>();
        var used = new Dictionary<(string, int), SynthTune>();
        IReadOnlyList<SynthToken> inPanel = [];
        double? scoreTime = null;
        bool moving = false, loop = false;
        if(MusicScore?.PlayingTime is double time) {
            SoundEntry sound = MusicScore.Sound;
            Add(Document.FindInline(sound) ?? (TextEntry)sound, MusicScore.Recipe, time);
        } else if(IsSampleStarted) {
            if(playingRecipe.Run is SoundRun run) {
                double place = run.PlaceAt(player.Position ?? 0);
                Add(playingRecipe.Entry, run.Path, place);
                if(MusicScore?.Recipe is string recipe && SynthRecipe.AreSame(recipe, run.Path)) {
                    scoreTime = place;
                    moving = IsSamplePlaying;
                    loop = run.Repeat.HasValue;
                }
            }
        } else if(IsPlaybackShown) {
            foreach(ScriptEntry cue in playback.Sounds) {
                SoundRun run = playback.Mix.RunOf(cue);
                double place = run.PlaceAt(playback.Time - playback.Mix.SoundStartOf(cue));
                Add(FindRecipe(cue), run.Path, place);
                if(cue == scoreCue && MusicScore?.Recipe is string recipe &&
                   SynthRecipe.AreSame(recipe, run.Path)) {
                    scoreTime = place;
                    moving = IsMixPlaying;
                    loop = run.Repeat.HasValue;
                }
            }
        }
        if(synthesizing is null) MusicScore?.FollowPlayer(scoreTime, moving, loop);
        tunes = used;
        noteLights.Light(words);
        if(inPanel.Count == 0 && !isPanelLit) return;
        isPanelLit = inPanel.Count > 0;
        RecipeMarks marks = entryPanel.GetVisualDescendants().OfType<RecipeMarks>()
                                      .FirstOrDefault(marks => marks.DataContext is not null);
        // Someone who is typing in the box needs it to stay where it is.
        marks?.Light(inPanel, scrolls: !marks.Box.IsFocused);

        void Add(TextEntry entry, string recipe, double place) {
            SoundEntry sound = entry as SoundEntry ?? (entry as ScriptEntry)?.Cue?.Sound;
            // While a change to the recipe is prepared, the one from before is still heard.
            if(sound is null || !sound.IsRecipe || !SynthRecipe.AreSame(sound.Path, recipe)) {
                return;
            }
            ItemsControl list = entry is SoundEntry ? soundsList : entriesList;
            TextBox box = list.ContainerFromItem(entry)?.GetVisualDescendants().OfType<TextBox>()
                              .FirstOrDefault();
            if(box is not null) {
                // The name of a sound can have a bracket in it.
                int start = entry is SoundEntry
                    ? ScriptComments.Mask(entry.Text).IndexOf(':') + 1 : 0;
                words.AddRange(FindWords(entry.Text, start, place).Select(word => (box, word)));
            }
            if(entry == current) inPanel = FindWords(entry.SourceText, 0, place);
        }

        IReadOnlyList<SynthToken> FindWords(string text, int start, double place) {
            if(!tunes.TryGetValue((text, start), out SynthTune tune)) {
                tune = SynthRecipe.ReadTune(text, start);
            }
            used[(text, start)] = tune;
            return tune?.FindWords(place, MusicScore?.PlayingNotes) ?? [];
        }
    }

    // Returns the cue that has the recipe of the sound that this one plays, which is another if it
    // carries on a loop, or null if the sound is in Sounds.
    ScriptEntry FindRecipe(ScriptEntry cue) {
        return cue.Cue is { IsInline: true } ? cue : Document.Entries.FirstOrDefault(
            other => other.Cue is { IsInline: true } own && own.Sound == cue.Cue?.Sound);
    }


    // The status line and the problems

    // Whether some of the message can't be read in the line.
    bool IsStatusCut => status.Text?.Contains('\n') == true ||
                        status.TextLayout.TextLines.Any(line => line.HasCollapsed);

    void OnToggleProblems(object sender, RoutedEventArgs e) => AreProblemsOpen = !AreProblemsOpen;

    void OnGoToProblem(object sender, RoutedEventArgs e) {
        if(((DocumentProblem)((Control)sender).DataContext).Item is TextEntry entry) {
            SelectEntry(entry);
        } else {
            this.FindControl<TextBox>("TitleBox").Focus();
        }
    }


    // The rest

    // F1 is up to HelpLink.
    async void OnHelp(object sender, RoutedEventArgs e) {
        await ShowHelpAsync(new HelpTopic(HelpPages.Help, null), this);
    }

    async void OnStoryHelp(object sender, RoutedEventArgs e) {
        await ShowHelpAsync(HelpTopic.Parse(HelpPages.StoryHeading), this);
    }

    async void OnScriptFormat(object sender, RoutedEventArgs e) {
        await ShowHelpAsync(new HelpTopic(HelpPages.ScriptFormat, null), this);
    }

    // Shows the topic in the browser. "owner" is the window that asked, which says if that fails.
    // The pages are made each time, because the temporary folder can be emptied, and the app
    // updated.
    public async Task ShowHelpAsync(HelpTopic topic, Window owner) {
        string page, problem = null;
        try {
            page = HelpPages.Write(DocumentsFolder,
                                   Path.Combine(Path.GetTempPath(), "script2audio-help"),
                                   topic.Document);
            if(topic.Heading is not null) page = HelpPages.WriteJump(page, topic.Heading);
            if(await OpenPage(page)) return;
        } catch(Exception ex) when(IsFileError(ex)) {
            (page, problem) = (null, ex.Message);
        }
        // It can have been closed in the meantime.
        if(!owner.IsVisible) return;
        if(problem is null) {
            await MessageWindow.TellAsync(owner, "The help couldn't be opened in a browser",
                                          $"It is in this file:\n\n{page}");
        } else {
            await MessageWindow.ShowErrorAsync(owner, "Couldn't show the help", null, problem);
        }
    }

    async void OnOpenExample(object sender, RoutedEventArgs e) => await OpenTutorialAsync();

    // The key isn't part of the script, so this has nothing to do with the history.
    async void OnSetKey(object sender, RoutedEventArgs e) {
        PauseMix(goToEntry: false);
        string saved = null;
        SetKeyWindow window;
        try {
            try {
                saved = apiKey.FindSaved();
            } catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException) {
                // Setting another one may still work.
            }
            window = new SetKeyWindow(saved, apiKey.IsFromEnvironment,
                                      (key, cancellation) =>
                                          ApiKey.CheckAsync(http, key, cancellation));
            if(!await window.ShowDialog<bool>(this)) return;
            apiKey.Save(window.Key);
        } catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException) {
            await MessageWindow.ShowErrorAsync(this, "This couldn't be saved", null, ex.Message);
            return;
        }
        // The session's minutes go on being counted, as it is still the same account.
        if(window.Key == (saved ?? "")) return;
        UseKey();
        status.Text = window.Key == "" ? "Removed the saved TaskAGI key"
                                       : "Saved the TaskAGI key";
    }

    // Starts using the key that there is now, which can be for another account.
    void UseKey() {
        client = speeches.Client = CreateClient();
        usage = new UsageMeter();
        voices = VoiceChoice.KnownVoices();
        loadingVoices = null;
        ShowTitle();
        ShowCurrentVoice();
        _ = GetVoicesAsync();
        ReadUsage();
    }

    // Returns what reaches TaskAGI with the key that there is now, or null if there isn't one.
    TaskAgiClient CreateClient() {
        try {
            return apiKey?.Find() is string key ? new TaskAgiClient(http, key) : null;
        } catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException) {
            // Scripts can be edited without a key, and the list of voices says there is none.
            return null;
        }
    }

    async void OnAbout(object sender, RoutedEventArgs e) {
        AboutWindow window = null;
        window = new AboutWindow(async () => await ShowHelpAsync(
            new HelpTopic(HelpPages.Notices, null), window));
        await window.ShowDialog(this);
    }

    async void OnCheckForUpdates(object sender, RoutedEventArgs e) {
        await CheckForUpdatesAsync();
    }

    // Shows the notes of every release, which GitHub has.
    async void OnReleaseNotes(object sender, RoutedEventArgs e) {
        if(Updates is null) return;
        await new ReleaseNotesWindow(Updates).ShowDialog(this);
    }

    // Asks GitHub whether there is a newer version, and offers it. Says what it found, or why it
    // couldn't look.
    async Task CheckForUpdatesAsync() {
        if(Updates is null) return;
        Update update;
        try {
            update = await Updates.CheckAsync();
        } catch(Exception ex) when(UpdateCheck.IsFailure(ex)) {
            await MessageWindow.ShowErrorAsync(this, "Couldn't check for a newer version", null,
                                               ex.Message);
            return;
        }
        if(update is null) {
            await MessageWindow.TellAsync(this, "You have the latest version",
                $"This is script2audio {Updates.Current.ToString(3)}.");
            return;
        }
        await OfferUpdateAsync(update, this);
    }

    // Does the same when the app starts, but says nothing unless there is a version that the user
    // hasn't skipped or been offered in the last day. It is offered over "splash", the splash
    // screen, which this then doesn't keep waiting for long and tells what it found, or over this
    // window if that is null or was closed. If any other dialog is open, it is left for the next start.
    public async Task CheckForUpdatesQuietlyAsync(WelcomeWindow splash = null) {
        if(Updates is null) return;
        Task shown = splash is null ? Task.CompletedTask : Task.Delay(WelcomeCheckTime);
        Update update;
        try {
            using var limit = new CancellationTokenSource();
            if(splash is not null) limit.CancelAfter(WelcomeCheckLimit);
            update = await Updates.CheckAsync(limit.Token);
        } catch(Exception ex) when(UpdateCheck.IsFailure(ex)) {
            await shown;
            splash?.ShowResult("Couldn't check for a new version.");
            return;
        }
        // The app may have been closed by now.
        bool isOffered = update is not null && IsVisible &&
                         !OwnedWindows.Any(window => window != splash) &&
                         Updates.ShouldOffer(update, DateTime.UtcNow);
        // An offer comes at once, as it says more than the splash screen does.
        if(!isOffered) await shown;
        splash?.ShowResult(update is null
            ? "You have the latest version."
            : $"Version {update.Version.ToString(3)} is available.", isLatest: update is null);
        if(isOffered) await OfferUpdateAsync(update, splash is { IsVisible: true } ? splash : this);
    }

    // Offers the update over "owner", which is this window or the splash screen, and does what the
    // user chooses.
    async Task OfferUpdateAsync(Update update, Window owner) {
        Updates.MarkOffered(update, DateTime.UtcNow);
        PauseMix(goToEntry: false);
        var window = new UpdateWindow(update, Updates, IsInstalled, UpdateFolder);
        switch(await window.ShowDialog<UpdateAction>(owner)) {
        case UpdateAction.Skip:
            Updates.Skip(update);
            break;
        case UpdateAction.OpenPage:
            if(!await OpenLink(update.Page)) {
                await MessageWindow.TellAsync(owner, "The page couldn't be opened in a browser",
                                              $"It is at:\n\n{update.Page}");
            }
            break;
        case UpdateAction.Install:
            await InstallAsync(window.SetupPath, owner);
            break;
        }
    }

    // Closes the app, letting the user save their changes first, and runs the setup, which installs
    // the new version and opens it again. Nothing happens if the user cancels. "owner" is the
    // window to say so over if it can't be run.
    async Task InstallAsync(string setup, Window owner) {
        if(!await ConfirmLosingChangesAsync()) return;
        if(!StartSetup(setup)) {
            await MessageWindow.TellAsync(owner, "The setup couldn't be started",
                                          $"It is in this file:\n\n{setup}");
            return;
        }
        canClose = true;
        Close();
    }

    // Starts the setup quietly, closing any other copy of the app, and has it open the new
    // version when it is done.
    static bool StartProcess(string setup) {
        try {
            Process.Start(new ProcessStartInfo(setup) {
                Arguments       = "/SILENT /SP- /SUPPRESSMSGBOXES /NORESTART " +
                                  "/CLOSEAPPLICATIONS /RELAUNCH",
                UseShellExecute = true,
            });
            return true;
        } catch(Exception ex) when(ex is Win32Exception or InvalidOperationException) {
            return false;
        }
    }
}
