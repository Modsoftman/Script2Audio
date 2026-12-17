// SPDX-License-Identifier: MIT
//
// The main window: opens, edits and saves one script. The controls change the document directly,
// so this handles the files, the menus and buttons, and what makes the separate text boxes of the
// entries behave like one page of text.

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;

public class MainWindow: Window {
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

    // Whether speech is being generated to play, which turns the Play button into a spinner.
    public static readonly StyledProperty<bool> IsGeneratingProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(IsGenerating));

    // Whether the sound in the panel has been started, and hasn't ended or been stopped. It can be
    // paused.
    public static readonly StyledProperty<bool> IsSoundStartedProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(IsSoundStarted));

    // Whether that sound can be heard now, which turns its Play button into a Pause button.
    public static readonly StyledProperty<bool> IsSoundPlayingProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(IsSoundPlaying));

    // How long the file of the sound in the panel is, in seconds, or null if that isn't known.
    public static readonly StyledProperty<double?> SoundLengthProperty =
        AvaloniaProperty.Register<MainWindow, double?>(nameof(SoundLength));

    const string GeneratingSpeech = "Generating the speech…";

    static readonly FilePickerFileType ScriptFiles = new FilePickerFileType("Scripts") {
        Patterns = ["*" + ScriptParser.FileExtension],
    };
    static readonly FilePickerFileType SoundFiles = new FilePickerFileType("Sounds") {
        Patterns = ["*.mp3", "*.wav"],
    };

    readonly TextBlock status;
    readonly Expander problemsPanel;
    readonly ItemsControl problemsList, voicesList, soundsList, entriesList;
    readonly ContentControl entryPanel;
    readonly TextBlock panelHint;
    readonly MenuItem restoreItem;

    // The entries that have been deleted, and where they were.
    readonly Stack<(TextEntry Entry, int Index)> deleted = new();

    // The file being edited, or null if it has never been saved, and what is in it.
    string path;
    byte[] saved;
    bool isRefreshing;

    // The mistakes in the document when it was last checked.
    IReadOnlyList<DocumentProblem> problems = [];

    // The box that the Edit menu works on.
    TextBox lastTextBox;

    // The entry that the panel shows, and where the cursor was last in its text. The text is kept
    // as well, to work out where that is after the panel changes it. OriginalText is what it was
    // when the entry was clicked.
    TextEntry current;
    string originalText = "", currentText = "";
    int currentPosition;

    bool canClose;

    // For choosing and hearing voices. The client is null if there is no key.
    readonly TaskAgiClient client;
    readonly SpeechCache speeches;
    readonly DialogSampler sampler;
    readonly SamplePlayer player;
    Task<IReadOnlyList<VoiceChoice>> loadingVoices;

    // The minutes of the TaskAGI plan, for the title bar.
    readonly UsageMeter usage = new();
    Task readingUsage = Task.CompletedTask;

    // Goes up whenever speech starts or stops, so that some that is still being generated can tell
    // that it isn't wanted any more.
    int playNumber;

    // The sound that was last started with the panel's button, until it stops, or null.
    SoundSample playingSound;

    // The file that SoundLength is for, and when that file was last changed.
    (string Path, DateTime Changed) measured;

    // The voices to look up the characters' in. These are the ones known without asking TaskAGI,
    // until it has listed the rest.
    IReadOnlyList<VoiceChoice> voices = VoiceChoice.KnownVoices();

    // The XAML loader needs a constructor without parameters.
    public MainWindow(): this(null, null, null, SpeechCache.DefaultFolder) {
    }

    // Requests go through "http" with the TaskAGI key "apiKey", which is null if there isn't one.
    // Voices are played with "player", and speech is kept in "speechFolder".
    public MainWindow(HttpClient http, string apiKey, SamplePlayer player, string speechFolder) {
        client = string.IsNullOrWhiteSpace(apiKey) ? null : new TaskAgiClient(http, apiKey);
        speeches = new SpeechCache(client, speechFolder);
        sampler = new DialogSampler(speeches);
        // This can be while a dialog covers the window, which still shows it.
        speeches.Generated += () => Dispatcher.UIThread.Post(ShowGenerated);
        this.player = player;
        if(player is not null) player.Finished += StopPlaying;
        AvaloniaXamlLoader.Load(this);
        status = this.FindControl<TextBlock>("Status");
        problemsPanel = this.FindControl<Expander>("ProblemsPanel");
        problemsList = this.FindControl<ItemsControl>("ProblemsList");
        voicesList = this.FindControl<ItemsControl>("VoicesList");
        soundsList = this.FindControl<ItemsControl>("SoundsList");
        entriesList = this.FindControl<ItemsControl>("EntriesList");
        restoreItem = this.FindControl<MenuItem>("RestoreItem");
        entryPanel = this.FindControl<ContentControl>("EntryPanel");
        panelHint = this.FindControl<TextBlock>("PanelHint");
        AddHandler(GotFocusEvent, OnAnyGotFocus, RoutingStrategies.Bubble);
        AddHandler(LostFocusEvent, OnAnyLostFocus, RoutingStrategies.Bubble);
        AddHandler(TextBox.TextChangedEvent, OnAnyTextChanged, RoutingStrategies.Bubble);
        foreach(ItemsControl list in PageLists) {
            list.AddHandler(KeyDownEvent, OnEntryKeyDown, RoutingStrategies.Tunnel);
            list.ContainerPrepared += (_, e) => {
                MarkCurrent();
                MarkReadiness(list, e.Container);
            };
        }
        entriesList.ContainerPrepared += (_, e) => MarkGenerated(e.Container);
        entriesList.AddHandler(TextInputEvent, OnEntryTextInput, RoutingStrategies.Tunnel);
        ShowNewDocument();
        // This gets the voices ready for when they are wanted. If it fails, it is only then that
        // the user needs to know.
        Opened += (_, _) => {
            _ = GetVoicesAsync();
            ReadUsage();
        };
        // The files of the sounds may have changed while another app was used.
        Activated += (_, _) => Refresh();
        Closed += (_, _) => StopPlaying();
    }

    ItemsControl[] PageLists => [voicesList, soundsList, entriesList];

    public ScriptDocument Document { get; private set; }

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

    public bool IsGenerated {
        get => GetValue(IsGeneratedProperty);
        private set => SetValue(IsGeneratedProperty, value);
    }

    public bool IsSoundStarted {
        get => GetValue(IsSoundStartedProperty);
        private set => SetValue(IsSoundStartedProperty, value);
    }

    public bool IsSoundPlaying {
        get => GetValue(IsSoundPlayingProperty);
        private set => SetValue(IsSoundPlayingProperty, value);
    }

    public double? SoundLength {
        get => GetValue(SoundLengthProperty);
        private set => SetValue(SoundLengthProperty, value);
    }

    public bool IsModified =>
        !ScriptDocumentFile.Write(Document).AsSpan().SequenceEqual(saved);

    // The folder that the paths of sounds are relative to, or null before the first save.
    public string Folder => path is null ? null : Path.GetDirectoryName(path);


    // Files

    void ShowNewDocument() {
        var document = new ScriptDocument { Title = "Untitled" };
        document.Entries.Add(new ScriptEntry(document, document.AddVoice().Name + ": "));
        ShowDocument(document, null, ScriptDocumentFile.Write(document), "New script");
    }

    // Opens the script at "newPath" in place of the current one. Returns false, after telling the
    // user why, if it can't be opened.
    public async Task<bool> OpenFileAsync(string newPath) {
        try {
            if(!HasScriptExtension(newPath)) {
                throw new InvalidDataException(
                    $"A script file's name must end in {ScriptParser.FileExtension}.");
            }
            newPath = Path.GetFullPath(newPath);
            byte[] file = await File.ReadAllBytesAsync(newPath);
            ScriptDocument document = ScriptDocumentFile.Read(file);

            // This is compared with what would be written, rather than with the file itself, so
            // that a file that is only laid out differently doesn't count as modified.
            byte[] contents = ScriptDocumentFile.Write(document);
            IReadOnlyList<VoiceEntry> chosen = VoiceDefaults.Apply(document);
            string message = $"Opened {newPath}";
            if(chosen.Count > 0) {
                message += ". Default voices were chosen for characters without one: " +
                           string.Join(", ", chosen.Select(v => $"{v.Name} ({v.Voice})"));
            }
            ShowDocument(document, newPath, contents, message);
            return true;
        } catch(Exception ex) when(IsFileError(ex)) {
            await MessageWindow.ShowAsync(this, $"Couldn't open {newPath}.\n\n{ex.Message}", "OK");
            return false;
        }
    }

    // Saves the script as "newPath". Returns false, after telling the user why, if it can't be
    // saved.
    public async Task<bool> SaveFileAsync(string newPath) {
        foreach(ScriptEntry entry in Document.Entries.ToList()) entry.Finish();
        FillIn();
        List<string> blocking = ScriptDocumentChecker.Check(Document, Folder)
            .Where(problem => problem.BlocksSaving).Select(problem => problem.Message).ToList();
        if(blocking.Count > 0) {
            await MessageWindow.ShowAsync(this,
                "The script can't be saved until these are put right, because they would be " +
                "read back as something else:\n\n" + string.Join('\n', blocking), "OK");
            return false;
        }

        try {
            byte[] contents = ScriptDocumentFile.Write(Document);
            await File.WriteAllBytesAsync(newPath, contents);
            path = newPath;
            saved = contents;
            sampler.KeepStates(Document);
        } catch(Exception ex) when(IsFileError(ex)) {
            await MessageWindow.ShowAsync(this, $"Couldn't save {newPath}.\n\n{ex.Message}", "OK");
            return false;
        }
        status.Text = $"Saved {newPath}";
        Refresh();
        return true;
    }

    void ShowDocument(ScriptDocument document, string newPath, byte[] contents, string message) {
        if(Document is not null) Document.Changed -= RefreshSoon;
        Document = document;
        path = newPath;
        saved = contents;
        lastTextBox = null;
        ShowInPanel(null);
        deleted.Clear();
        restoreItem.IsEnabled = false;

        sampler.RestoreStates(document);
        DataContext = document;
        document.Changed += RefreshSoon;
        status.Text = message;
        Refresh();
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
        string name = path is null ? "Untitled" : Path.GetFileName(path);
        Title = $"{(IsModified ? "*" : "")}{name} - script2audio";
        if(usage.Describe(DateTimeOffset.Now) is string minutes) Title += $" - {minutes}";
    }

    // Updates everything that depends on the whole document.
    void Refresh() {
        ShowTitle();
        StopChangedSound();

        problems = ScriptDocumentChecker.Check(Document, Folder);
        problemsPanel.IsVisible = problems.Count > 0;
        problemsPanel.Header = problems.Count == 1 ? "1 problem" : $"{problems.Count} problems";
        if(problemsList.ItemsSource is not IEnumerable<DocumentProblem> shown ||
           !shown.SequenceEqual(problems)) {
            problemsList.ItemsSource = problems;
        }
        ShowCurrentVoice();
        ShowSoundLength();
        ShowGenerated();
    }

    // Lets the user save any changes before they are lost. Returns false if they cancel.
    async Task<bool> ConfirmLosingChangesAsync() {
        if(!IsModified) return true;
        string name = path is null ? "the new script" : Path.GetFileName(path);
        string answer = await MessageWindow.ShowAsync(
            this, $"Do you want to save your changes to {name}?", "Save", "Don't Save", "Cancel");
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
            FileTypeChoices        = [ScriptFiles],
            ShowOverwritePrompt    = true,
        });
        string newPath = file?.TryGetLocalPath();
        if(newPath is null) return false;
        if(!HasScriptExtension(newPath)) {
            // Adding it here could replace a file that the dialog didn't ask about.
            await MessageWindow.ShowAsync(this,
                $"A script file's name must end in {ScriptParser.FileExtension}.", "OK");
            return false;
        }
        return await SaveFileAsync(newPath);
    }

    async Task OpenAsync() {
        if(!await ConfirmLosingChangesAsync()) return;
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions {
                Title                  = "Open Script",
                SuggestedStartLocation = await StartFolderAsync(),
                FileTypeFilter         = [ScriptFiles],
            });
        string newPath = files.FirstOrDefault()?.TryGetLocalPath();
        if(newPath is not null) await OpenFileAsync(newPath);
    }

    async Task NewAsync() {
        if(await ConfirmLosingChangesAsync()) ShowNewDocument();
    }

    // Turns the whole script into audio, in a dialog that first says what it will cost.
    async Task GenerateAsync() {
        StopPlaying();
        foreach(ScriptEntry entry in Document.Entries.ToList()) entry.Finish();
        FillIn();
        Refresh();
        if(problems.Count > 0) {
            problemsPanel.IsExpanded = true;
            await MessageWindow.ShowAsync(this,
                "The audio can't be generated until the problems at the bottom of the window are " +
                "put right.", "OK");
            return;
        }
        if(path is null) {
            string answer = await MessageWindow.ShowAsync(this,
                "The script has to be saved first, because the audio goes in the same folder.",
                "Save", "Cancel");
            if(answer != "Save" || !await SaveAsync()) return;
        }

        int requests = speeches.RequestCount;
        var window = new GenerateWindow(ScriptDocumentFile.Write(Document), path,
                                        new ScriptConverter(client, speeches), speeches,
                                        usage.MinutesRemaining);
        string result = await window.ShowDialog<string>(this);
        if(result is not null) status.Text = result;
        if(speeches.RequestCount != requests) ReadUsage();

        // Nothing is being typed now, so any speech belongs to its entry, even the current one.
        foreach(ScriptEntry entry in Document.Entries) {
            if(sampler.IsGenerated(entry)) entry.WasGenerated = true;
        }
        ShowGenerated();
    }

    async Task<IStorageFolder> StartFolderAsync() {
        return Folder is null ? null : await StorageProvider.TryGetFolderFromPathAsync(Folder);
    }

    static bool HasScriptExtension(string name) {
        return Path.GetExtension(name).Equals(ScriptParser.FileExtension,
                                              StringComparison.OrdinalIgnoreCase);
    }

    static bool IsFileError(Exception ex) {
        return ex is IOException or UnauthorizedAccessException or InvalidDataException;
    }

    protected override async void OnClosing(WindowClosingEventArgs e) {
        base.OnClosing(e);
        if(canClose || !IsModified) return;

        // The window has to stay open while the question is asked, and is then closed again.
        e.Cancel = true;
        if(!await ConfirmLosingChangesAsync()) return;
        canClose = true;
        Close();
    }

    protected override async void OnKeyDown(KeyEventArgs e) {
        Func<Task> action = (e.KeyModifiers, e.Key) switch {
            (KeyModifiers.Control, Key.N)                      => NewAsync,
            (KeyModifiers.Control, Key.O)                      => OpenAsync,
            (KeyModifiers.Control, Key.S)                      => SaveAsync,
            (KeyModifiers.Control | KeyModifiers.Shift, Key.S) => SaveAsAsync,
            (KeyModifiers.Control, Key.G)                      => GenerateAsync,
            _                                                  => null,
        };
        e.Handled = action is not null;
        base.OnKeyDown(e);
        if(action is not null) await action();
    }

    async void OnNew(object sender, RoutedEventArgs e) => await NewAsync();

    async void OnOpen(object sender, RoutedEventArgs e) => await OpenAsync();

    async void OnSave(object sender, RoutedEventArgs e) => await SaveAsync();

    async void OnSaveAs(object sender, RoutedEventArgs e) => await SaveAsAsync();

    async void OnGenerate(object sender, RoutedEventArgs e) => await GenerateAsync();

    void OnExit(object sender, RoutedEventArgs e) => Close();


    // The Edit menu

    void OnAnyGotFocus(object sender, RoutedEventArgs e) {
        if(e.Source is not Control control) return;
        if(control.FindAncestorOfType<TextBox>(includeSelf: true) is TextBox box) {
            if(box != lastTextBox) lastTextBox?.ClearSelection();
            lastTextBox = box;
            if(IsEntryBox(box)) ShowInPanel((TextEntry)box.DataContext);
        }
    }

    void OnUndo(object sender, RoutedEventArgs e) => EditText(box => box.Undo());

    void OnRedo(object sender, RoutedEventArgs e) => EditText(box => box.Redo());

    void OnCut(object sender, RoutedEventArgs e) => EditText(box => box.Cut());

    void OnCopy(object sender, RoutedEventArgs e) => EditText(box => box.Copy());

    void OnPaste(object sender, RoutedEventArgs e) => EditText(box => box.Paste());

    void OnSelectAll(object sender, RoutedEventArgs e) => EditText(box => box.SelectAll());

    void EditText(Action<TextBox> action) {
        // The last box may have gone, with its entry.
        if(lastTextBox?.IsAttachedToVisualTree() != true) return;
        lastTextBox.Focus();
        action(lastTextBox);
    }

    void OnRestoreEntry(object sender, RoutedEventArgs e) {
        if(deleted.Count == 0) return;
        (TextEntry entry, int index) = deleted.Pop();
        restoreItem.IsEnabled = deleted.Count > 0;

        // What it names may have been renamed or deleted since.
        entry.UpdateText();
        InsertEntry(Math.Min(index, Document.ListOf(entry).Count), entry);
        FillIn();
    }


    // The page of text

    static bool IsEntryBox(object control) {
        return control is TextBox box && box.Classes.Contains("line") &&
               box.DataContext is TextEntry;
    }

    // Shows the settings of "entry" in the panel, or a hint if it is null.
    void ShowInPanel(TextEntry entry) {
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
        originalText = entry?.Text ?? "";
        currentText = entry?.Text ?? "";
        currentPosition = currentText.Length;

        // Going through null makes new controls, so that none of them can carry anything over
        // from the last entry.
        entryPanel.Content = null;
        entryPanel.Content = entry;
        entryPanel.IsVisible = entry is not null;
        panelHint.IsVisible = entry is null;
        ShowCurrentVoice();
        ShowSoundLength();
        IsGenerated = HasSpeech(current);
        MarkCurrent();
    }

    void MarkCurrent() {
        foreach(ItemsControl list in PageLists) {
            foreach(ContentPresenter container in
                    list.GetRealizedContainers().OfType<ContentPresenter>()) {
                container.Classes.Set("current",
                    current is not null && list.ItemFromContainer(container) == current);
            }
        }
    }

    // Shows which entries are ready or have a mistake, and which have had their speech generated or
    // need it again. A change to a character or sound can change this for every entry that uses it.
    void ShowGenerated() {
        foreach(ItemsControl list in PageLists) {
            foreach(Control container in list.GetRealizedContainers()) {
                MarkReadiness(list, container);
            }
        }
        foreach(Control container in entriesList.GetRealizedContainers()) MarkGenerated(container);
        IsGenerated = HasSpeech(current);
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
            ScriptDocumentChecker.GetReadiness(entry, Document, problems, Folder);
        container.Classes.Set("ready", readiness == Readiness.Ready);
        container.Classes.Set("mistake", readiness == Readiness.Mistake);
    }

    bool HasSpeech(object item) => item is ScriptEntry entry && sampler.IsGenerated(entry);

    // Tidies up "entry" after another is clicked. A line of the lists that has been emptied is
    // taken away, unless the script needs it: then it gets back "text", what it was before.
    void FinishLine(TextEntry entry, string text) {
        if(entry is ScriptEntry { IsUnfinished: true } cue && entry != current) {
            cue.Finish();
            FillIn();
        }
        if(entry is ScriptEntry || entry == current || entry.Text.Trim() != "") return;
        if(Document.IsUsed(entry)) {
            entry.Text = text;
            status.Text = $"'{text}' was put back, because the script uses it.";
        } else {
            Document.ListOf(entry).Remove(entry);
        }
    }

    // Names are only listed once the user has finished typing them, which is when they leave.
    void OnAnyLostFocus(object sender, RoutedEventArgs e) {
        if(!IsEntryBox(e.Source)) return;
        var box = (TextBox)e.Source;
        if(box.DataContext == current) {
            currentText = current.Text;
            currentPosition = box.CaretIndex;
        }
        FillIn();
    }

    // Lists any new characters and sounds that the script names, and gives the characters voices.
    void FillIn() {
        int sounds = Document.Sounds.Count;
        Document.AddMissing();
        List<string> added = VoiceDefaults.Apply(Document)
            .Select(voice => $"{voice.Name} has the voice {voice.Voice}")
            .Concat(Document.Sounds.Skip(sounds).Select(sound => $"{sound.Name} needs a file"))
            .ToList();
        if(added.Count == 0) return;
        status.Text = "Added: " + string.Join(", ", added);

        // The panel's lists couldn't select these before.
        foreach(ComboBox list in entryPanel.GetVisualDescendants().OfType<ComboBox>()) {
            if(list.IsEditable) continue;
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
        if(box.IsFocused) {
            Dispatcher.UIThread.Post(() => SplitEntry(box, entry));
        } else if(entry == current) {
            currentPosition = MovePosition(currentText, entry.Text, currentPosition);
            currentText = entry.Text;
            box.CaretIndex = currentPosition;
        }
    }

    // Returns where "position" in the text "before" is in "after", which differs from it in one
    // place.
    static int MovePosition(string before, string after, int position) {
        int same = before.AsSpan().CommonPrefixLength(after);
        if(position <= same) return position;
        return Math.Clamp(position + after.Length - before.Length, same, after.Length);
    }

    // A brace at the start of a line is the start of a sound, which has an entry of its own. In an
    // empty entry there is nothing to do, as the entry turns into a cue by itself.
    void OnEntryTextInput(object sender, TextInputEventArgs e) {
        if(e.Text != "{" || !IsEntryBox(e.Source)) return;
        var box = (TextBox)e.Source;
        var entry = (ScriptEntry)box.DataContext;
        if(box.SelectionStart != box.SelectionEnd || entry.Text.Trim() == "") return;
        // Positions in the box are only right for the entry's text if they are the same.
        if(box.Text != entry.Text) return;
        // This is for a brace that starts a line.
        string before = entry.Text[..box.CaretIndex];
        if(before[(before.LastIndexOf('\n') + 1)..].Trim() != "") return;

        ScriptEntry cue = Document.StartCue(entry, box.CaretIndex);
        if(cue is null) return;
        e.Handled = true;
        GoToEntry(cue, cue.Text.Length);
    }

    // A blank line ends an entry of the script, and a new line ends one of the lists or a sound.
    // So typing or pasting one in "box" makes a new entry of what comes after it, and moves the
    // cursor there.
    void SplitEntry(TextBox box, TextEntry entry) {
        if(!Document.ListOf(entry).Contains(entry)) return;
        // Pasted text can have Windows line endings, which the entry's text doesn't.
        string beforeCaret = (box.Text ?? "")[..box.CaretIndex];
        int caret = beforeCaret.ReplaceLineEndings("\n").Length;
        IReadOnlyList<(TextEntry Entry, int Start)> pieces = Document.Split(entry);
        if(pieces.Count == 1) return;

        // Undoing the new line here would only split the entry again.
        box.IsUndoEnabled = false;
        box.IsUndoEnabled = true;
        (TextEntry piece, int start) = pieces.Last(p => p.Start <= caret);
        GoToEntry(piece, caret - start);
    }

    // Makes the keys that would cross a blank line in a page of text cross from one entry to the
    // next.
    void OnEntryKeyDown(object sender, KeyEventArgs e) {
        if(e.KeyModifiers != KeyModifiers.None || !IsEntryBox(e.Source)) return;
        var box = (TextBox)e.Source;
        var entry = (TextEntry)box.DataContext;
        List<TextEntry> page = [.. Document.Voices, .. Document.Sounds, .. Document.Entries];
        int index = page.IndexOf(entry), length = box.Text?.Length ?? 0;
        bool hasSelection = box.SelectionStart != box.SelectionEnd;
        bool atStart = box.CaretIndex == 0 && !hasSelection;
        bool atEnd = box.CaretIndex == length && !hasSelection;
        TextEntry previous = index > 0 ? page[index - 1] : null;
        TextEntry next = index + 1 < page.Count ? page[index + 1] : null;

        bool goesBack = e.Key == Key.Left && atStart || e.Key == Key.Up && IsOnLine(box, 0);
        bool goesOn = e.Key == Key.Right && atEnd || e.Key == Key.Down && IsOnLine(box, ^1);

        if(previous is not null && goesBack) {
            GoToEntry(previous, previous.Text.Length);
        } else if(next is not null && goesOn) {
            GoToEntry(next, 0);
        } else if(previous is not null && e.Key == Key.Back && atStart) {
            JoinEntries(previous, entry);
        } else if(next is not null && e.Key == Key.Delete && atEnd) {
            JoinEntries(entry, next);
        } else {
            return;
        }
        e.Handled = true;
    }

    // Returns whether the cursor is on line "line" of "box", as they are wrapped on screen.
    static bool IsOnLine(TextBox box, Index line) {
        TextPresenter presenter = box.GetVisualDescendants().OfType<TextPresenter>().First();
        int count = presenter.TextLayout.TextLines.Count;
        return presenter.TextLayout.GetLineIndexFromCharacterIndex(box.CaretIndex, false) ==
               line.GetOffset(count);
    }

    // Adds "second" to the end of "first", the entry before it, if they are in the same section.
    void JoinEntries(TextEntry first, TextEntry second) {
        if(first.GetType() != second.GetType()) return;
        if(first.Text.Trim() == "" && first is not ScriptEntry && !Document.IsUsed(first)) {
            // Keep the one that the script may use.
            Document.ListOf(first).Remove(first);
            GoToEntry(second, 0);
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
            // A sound stays on a line of its own, so only the cursor moves.
            bool isInSecond = second == current;
            GoToEntry(isInSecond ? first : second, isInSecond ? first.Text.Length : 0);
            return;
        }

        string start = first.Text;
        if(first is ScriptEntry && start.Trim() != "" && second.Text.Trim() != "") {
            start = start.TrimEnd() + "\n";
        }
        Document.ListOf(second).Remove(second);
        first.Text = start + second.Text;
        GoToEntry(first, start.Length);
    }


    // The entries

    void OnInsertDialog(object sender, RoutedEventArgs e) => InsertDialog(IndexAfterCurrent());

    void OnInsertCue(object sender, RoutedEventArgs e) => InsertCue(IndexAfterCurrent());

    void OnInsertPause(object sender, RoutedEventArgs e) => InsertPause(IndexAfterCurrent());

    void OnAppendDialog(object sender, RoutedEventArgs e) => InsertDialog(Document.Entries.Count);

    void OnAppendCue(object sender, RoutedEventArgs e) => InsertCue(Document.Entries.Count);

    void OnAppendPause(object sender, RoutedEventArgs e) => InsertPause(Document.Entries.Count);

    int IndexAfterCurrent() {
        int index = current is ScriptEntry entry ? Document.Entries.IndexOf(entry) : -1;
        return index < 0 ? Document.Entries.Count : index + 1;
    }

    void InsertDialog(int index) {
        // In a conversation, the next to speak is usually whoever spoke before the last one.
        List<VoiceEntry> speakers = Document.Entries.Take(index).Select(entry => entry.Speaker)
                                            .Where(speaker => speaker is not null).ToList();
        VoiceEntry speaker = speakers.Count > 1 ? speakers[^2]
            : Document.Voices.FirstOrDefault(voice => voice.Name != "") ?? Document.AddVoice();
        InsertEntry(index, new ScriptEntry(Document, speaker.Name + ": "));
    }

    void InsertCue(int index) {
        InsertEntry(index, new ScriptEntry(Document, "{" + FirstSound().Name + "}"));
    }

    void InsertPause(int index) {
        InsertEntry(index, new ScriptEntry(Document, "{pause; seconds=1}"));
    }

    void InsertEntry(int index, TextEntry entry) {
        Document.ListOf(entry).Insert(index, entry);
        GoToEntry(entry, entry.Text.Length);
    }

    void OnAddVoice(object sender, RoutedEventArgs e) {
        VoiceEntry voice = Document.AddVoice();
        GoToEntry(voice, voice.Name.Length, voice.Name.Length);
    }

    void OnAddSound(object sender, RoutedEventArgs e) {
        SoundEntry sound = Document.AddSound();
        GoToEntry(sound, sound.Name.Length, sound.Name.Length);
    }

    // Shows "entry" in the panel, scrolls to it and puts the cursor at "position" in its text,
    // once its box has been made. The "selected" characters before that are selected.
    void GoToEntry(TextEntry entry, int position, int selected = 0) {
        ShowInPanel(entry);
        currentPosition = position;
        Dispatcher.UIThread.Post(() => {
            Control container = PageLists.Select(list => list.ContainerFromItem(entry))
                                         .FirstOrDefault(found => found is not null);
            TextBox box = container?.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();
            if(box is null) return;
            container.BringIntoView();
            box.Focus();
            box.ClearSelection();
            box.CaretIndex = position;
            if(selected > 0) {
                box.SelectionStart = position - selected;
                box.SelectionEnd = position;
            }
        }, DispatcherPriority.Loaded);
    }

    // Returns a sound for a new cue, after adding one if there are none yet.
    SoundEntry FirstSound() {
        return Document.Sounds.FirstOrDefault(sound => sound.Name != "") ?? Document.AddSound();
    }

    async void OnDeleteEntry(object sender, RoutedEventArgs e) {
        if(Document.IsUsed(current)) {
            string name = current is VoiceEntry voice ? voice.Name : ((SoundEntry)current).Name;
            await MessageWindow.ShowAsync(this,
                $"The script uses '{name}'. Delete those entries, or change them to use another, " +
                "first.", "OK");
            return;
        }
        IList list = Document.ListOf(current);
        int index = list.IndexOf(current);
        if(index < 0) return;
        deleted.Push((current, index));
        list.RemoveAt(index);
        restoreItem.IsEnabled = true;
        status.Text = "Deleted an entry. Edit > Restore Deleted Entry brings it back.";

        ShowInPanel(null);
        if(list.Count > 0) GoToEntry((TextEntry)list[Math.Min(index, list.Count - 1)], 0);
    }

    void OnMoveUp(object sender, RoutedEventArgs e) => MoveCurrent(-1);

    void OnMoveDown(object sender, RoutedEventArgs e) => MoveCurrent(1);

    void MoveCurrent(int distance) {
        TextEntry entry = current;
        IList list = Document.ListOf(entry);
        int from = list.IndexOf(entry), to = from + distance, position = currentPosition;
        if(from < 0 || to < 0 || to >= list.Count) return;
        list.RemoveAt(from);
        list.Insert(to, entry);
        GoToEntry(entry, position);
    }


    // The panel

    // Returns TaskAGI's voices. They are only asked for once, unless that fails.
    Task<IReadOnlyList<VoiceChoice>> GetVoicesAsync() {
        if(loadingVoices is null || loadingVoices.IsFaulted) loadingVoices = LoadVoicesAsync();
        return loadingVoices;
    }

    async Task<IReadOnlyList<VoiceChoice>> LoadVoicesAsync() {
        if(client is null) throw new TaskAgiException(ApiKey.Missing);
        voices = VoiceChoice.FromList(await client.GetVoicesAsync());
        ShowCurrentVoice();
        return voices;
    }

    // Asks TaskAGI for the minutes used, and shows them in the title bar.
    void ReadUsage() {
        if(client is not null) readingUsage = ReadUsageAsync(readingUsage);
    }

    // Waits for "previous", the last reading, because the meter needs them in order.
    async Task ReadUsageAsync(Task previous) {
        await previous;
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
        var character = (VoiceEntry)current;
        var window = new VoiceWindow(character, GetVoicesAsync, client, player);
        VoiceChoice choice = await window.ShowDialog<VoiceChoice>(this);
        choice?.ApplyTo(character);
    }

    // Plays the dialog in the panel, or the sample dialog as the character there would say it. It
    // is only generated if it is new.
    async void OnPlay(object sender, RoutedEventArgs e) {
        if(IsGenerating) return;
        StopPlaying();
        int number = playNumber;
        int requests = speeches.RequestCount;
        try {
            status.Text = GeneratingSpeech;
            IsGenerating = true;
            byte[] speech = await (current is ScriptEntry entry
                ? sampler.GetAsync(entry)
                : sampler.GetAsync((VoiceEntry)current, SampleDialog));
            if(number != playNumber) return;
            IsGenerating = false;
            status.Text = "";
            player.Play(speech);
        } catch(Exception ex) when(ex is TaskAgiException || IsFileError(ex)) {
            if(number != playNumber) return;
            IsGenerating = false;
            status.Text = $"Couldn't play the dialog. {ex.Message}";
        } finally {
            // Playing speech that was kept uses no minutes.
            if(speeches.RequestCount != requests) ReadUsage();
            ShowGenerated();
        }
    }

    // Measures the file of the sound in the panel, if it isn't the one that was measured last.
    async void ShowSoundLength() {
        if(current is not SoundEntry sound) return;
        (string Path, DateTime Changed) file = default;
        try {
            string soundPath = SoundSampler.FindFile(sound, Folder);
            file = (soundPath, File.GetLastWriteTimeUtc(soundPath));
        } catch(Exception ex) when(IsFileError(ex)) {
            // There is no file to measure.
        }
        if(file == measured) return;
        measured = file;
        SoundLength = null;
        if(file.Path is null) return;
        double? length = await Task.Run(() => MeasureSound(file.Path));
        if(file == measured) SoundLength = length;
    }

    // Returns how many seconds long the file at "soundPath" is, or null if it can't be used. This
    // runs in the background, as LoadSound does. Play says what is wrong with a file.
    static double? MeasureSound(string soundPath) {
        try {
            return SoundSampler.Measure(soundPath);
        } catch(Exception ex) when(IsFileError(ex)) {
            return null;
        }
    }

    // Plays the sound in the panel, or the one that the cue there plays, as the cue plays it. While
    // it is playing this pauses it instead, and then goes on with it.
    async void OnPlaySound(object sender, RoutedEventArgs e) {
        int number = playNumber;
        try {
            if(IsSoundStarted) {
                if(IsSoundPlaying) {
                    player.Pause();
                } else {
                    player.Resume();
                }
                IsSoundPlaying = !IsSoundPlaying;
                return;
            }

            StopPlaying();
            number = playNumber;
            SoundSample sample = ReadSound();
            playingSound = sample;
            (byte[] audio, string problem) = await Task.Run(() => LoadSound(sample));
            if(number != playNumber) return;
            if(problem is not null) throw new InvalidDataException(problem);
            player.Play(audio, sample.Loop, sample.Seconds);
            status.Text = "";
            IsSoundStarted = IsSoundPlaying = player.CanControl;
        } catch(Exception ex) when(IsFileError(ex)) {
            if(number != playNumber) return;
            StopPlaying();
            status.Text = $"Couldn't play the sound. {ex.Message}";
        }
    }

    // Returns the audio of "sample", or what is wrong with its file. This runs in the background, as
    // a big file can take a while. An exception that left it would stop the debugger, even though
    // OnPlaySound would catch it.
    static (byte[] Audio, string Problem) LoadSound(SoundSample sample) {
        try {
            return (SoundSampler.Load(sample), null);
        } catch(Exception ex) when(IsFileError(ex)) {
            return (null, ex.Message);
        }
    }

    void OnStopSound(object sender, RoutedEventArgs e) => StopPlaying();

    // Returns what the sound or cue in the panel plays. Throws if there is a mistake in it.
    SoundSample ReadSound() {
        return current switch {
            SoundEntry sound                    => SoundSampler.Read(sound, Folder),
            ScriptEntry { Cue: not null } entry => SoundSampler.Read(entry.Cue, Folder),
            _                                   =>
                throw new InvalidDataException("It isn't a sound."),
        };
    }

    // Stops the sound if what it plays has been changed, so that the next Play uses the change, and
    // none is left playing when the cue becomes one that stops it, which has no buttons.
    void StopChangedSound() {
        if(playingSound is null) return;
        try {
            if(ReadSound() == playingSound) return;
        } catch(InvalidDataException) {
            // It can't be played as it is now.
        }
        StopPlaying();
    }

    // Stops the speech or sound if it is playing. Any speech that is still being generated is kept
    // for the next time, as it is already paid for, but isn't played.
    void StopPlaying() {
        playNumber++;
        player?.Stop();
        playingSound = null;
        IsSoundStarted = IsSoundPlaying = false;
        IsGenerating = false;
        if(status.Text == GeneratingSpeech) status.Text = "";
    }

    void OnChooseMood(object sender, RoutedEventArgs e) {
        var mood = (string)((Control)sender).DataContext;
        var entry = (SpeechEntry)current;
        bool isChosen = entry.Mood.Equals(mood, StringComparison.OrdinalIgnoreCase);
        entry.Mood = isChosen ? "" : mood;
    }

    void OnEditSpeaker(object sender, RoutedEventArgs e) {
        VoiceEntry speaker = ((ScriptEntry)current).Speaker;
        if(speaker is not null) GoToEntry(speaker, speaker.Text.Length);
    }

    void OnEditSound(object sender, RoutedEventArgs e) {
        SoundEntry sound = ((SoundCue)((Control)sender).DataContext).Sound;
        // A cue that has only just been started has no sound yet.
        if(Document.Sounds.Contains(sound)) GoToEntry(sound, sound.Text.Length);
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


    // The rest

    void OnGoToProblem(object sender, RoutedEventArgs e) {
        if(((DocumentProblem)((Control)sender).DataContext).Item is TextEntry entry) {
            GoToEntry(entry, 0);
        } else {
            this.FindControl<TextBox>("TitleBox").Focus();
        }
    }

    async void OnAbout(object sender, RoutedEventArgs e) {
        await MessageWindow.ShowAsync(this,
            "script2audio\n\nEdits scripts and turns them into audio.", "OK");
    }
}
