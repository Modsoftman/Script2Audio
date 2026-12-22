// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for the GUI, which run its real windows without a screen.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;
using Arc = Avalonia.Controls.Shapes.Arc;

public sealed class GuiTests: IDisposable {
    const string Script = """
        The Visitor

        Voices

        Mara: Nadia
        Tom:

        Sounds

        door: door.mp3
        bell: bell.mp3

        Script

        Mara: [sad] Who's there? Hello?

        {bell; under}

        Tom: Me.

        """;

    static readonly HeadlessUnitTestSession Session =
        HeadlessUnitTestSession.StartNew(typeof(GuiTests));

    // Remembers what it was asked to play, instead of making a sound.
    sealed class SilentPlayer: SamplePlayer {
        public byte[] Playing { get; private set; }

        public bool IsPaused { get; private set; }
        public bool Loops { get; private set; }
        public double? Seconds { get; private set; }

        public override double? Position => Played;

        // What Position says, as nothing is really played.
        public double? Played { get; set; }

        public (double Start, double End) Ramps { get; private set; }

        public override void Play(byte[] audio, bool loop = false, double? seconds = null,
                                  double rampStart = 0, double rampEnd = 0) {
            Ramps = (rampStart, rampEnd);
            (Playing, IsPaused, Loops, Seconds) = (audio, false, loop, seconds);
            Rewinds = 0;
        }

        public override void Pause() => IsPaused = true;

        public override void Resume() => IsPaused = false;

        // How many times it has gone back to the start of what is playing.
        public int Rewinds { get; private set; }

        public override void Rewind() => Rewinds++;

        public override void Stop() => Playing = null;

        // Does what reaching the end of the audio does.
        public void Finish() => End();
    }

    readonly FakeTaskAgi server = new();
    readonly SilentPlayer player = new();
    readonly FakeMixPlayer mixPlayer = new();
    string apiKey = "key";

    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;

    // The session finds this by name.
    public static AppBuilder BuildAvaloniaApp() {
        return AppBuilder.Configure<GuiApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
    }

    public void Dispose() {
        OnceUnused(() => Directory.Delete(folder, recursive: true));
    }

    // Does "change" to the files of sounds once the window isn't reading any of them in the
    // background, which closing it doesn't wait for either.
    static void OnceUnused(Action change) {
        Assert.True(System.Threading.SpinWait.SpinUntil(() => {
            try {
                change();
                return true;
            } catch(IOException) {
                return false;
            }
        }, 10000));
    }

    // The key comes from the environment variable, except in tests that set apiKey to null.
    ApiKey Keys => new ApiKey(apiKey, Path.Combine(folder, "settings"), folder);

    string ScriptPath => Path.Combine(folder, "a.s2a");

    // Runs "test" in the GUI's thread, with a window showing Script. "prepare", if it isn't null,
    // is given the window before it opens.
    Task Run(Func<MainWindow, Task> test, Action<MainWindow> prepare = null) {
        return Session.Dispatch(async () => {
            File.WriteAllText(ScriptPath, Script.ReplaceLineEndings("\n"));
            var window = new MainWindow(new HttpClient(server), Keys, player, mixPlayer,
                                        Path.Combine(folder, "speech"));
            prepare?.Invoke(window);
            window.Show();
            // As StartAsync does, which only the tests about it call.
            _ = window.CheckForUpdatesQuietlyAsync();
            Assert.True(await window.OpenFileAsync(ScriptPath));
            Dispatcher.UIThread.RunJobs();
            await test(window);
            // This deletes any audio that was generated, without asking about changes.
            Assert.True(await window.OpenFileAsync(ScriptPath));
            // That stops it watching for changes to the files of sounds, which would otherwise be
            // reported after this test has finished, when nothing can handle them. Opening the
            // script chose a voice for Tom, so it asks about that change first.
            window.Close();
            Dispatcher.UIThread.RunJobs();
            if(window.OwnedWindows.OfType<MessageWindow>().SingleOrDefault() is MessageWindow
                   question) {
                Click(Find<Button>(question, b => b.Content as string == "Don't Save")[0]);
            }
            Assert.False(window.IsVisible);
            return true;
        }, default);
    }

    static T[] Find<T>(Visual root, Func<T, bool> matches = null) where T: Control {
        Dispatcher.UIThread.RunJobs();
        return root.GetVisualDescendants().OfType<T>()
                   .Where(control => control.IsEffectivelyVisible)
                   .Where(matches ?? (_ => true)).ToArray();
    }

    static void Click(Button button) {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    static void ClickMenu(MainWindow window, string header) {
        MenuItem item = window.GetVisualDescendants().OfType<Menu>().Single().Items
            .OfType<MenuItem>().SelectMany(menu => menu.Items.OfType<MenuItem>())
            .Single(i => (string)i.Header == header);
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    static TextBox[] EntryBoxes(MainWindow window) {
        return Find<TextBox>(window, box => box.Classes.Contains("line") &&
                                            box.DataContext is ScriptEntry);
    }

    // The boxes of the Voices section, or the Sounds section.
    static TextBox[] LineBoxes<T>(MainWindow window) where T: TextEntry {
        return Find<TextBox>(window, box => box.Classes.Contains("line") && box.DataContext is T);
    }

    // The controls of the panel on the right.
    static T[] InPanel<T>(MainWindow window, Func<T, bool> matches = null) where T: Control {
        return Find(window.FindControl<ContentControl>("EntryPanel"), matches);
    }

    // Puts the cursor in entry number "index", from 0, as clicking there does.
    static TextBox Enter(MainWindow window, int index, int position = 0) {
        return Enter(EntryBoxes(window)[index], position);
    }

    static TextBox Enter(TextBox box, int position = 0) {
        box.Focus();
        box.CaretIndex = position;
        Dispatcher.UIThread.RunJobs();
        return box;
    }

    static void Press(Window window, PhysicalKey key) {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    static void Type(MainWindow window, string text) {
        foreach(char letter in text) {
            window.KeyTextInput(letter.ToString());
            Dispatcher.UIThread.RunJobs();
        }
    }

    [Fact]
    public Task AboutCreditsTheAuthorAndGivesTheVersion() => Run(window => {
        ClickMenu(window, "_About script2audio");
        var about = (AboutWindow)Assert.Single(window.OwnedWindows);
        Assert.NotNull(Assert.Single(Find<Image>(about)).Source);
        Assert.Contains("David A. Penny", about.FindControl<TextBlock>("CreditText").Text);
        // VERSION is at the top of the repository, above the folder the tests are built in.
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while(!File.Exists(Path.Combine(folder.FullName, "VERSION"))) folder = folder.Parent;
        var version = File.ReadAllText(Path.Combine(folder.FullName, "VERSION")).Trim();
        Assert.Equal($"Version {version}", about.FindControl<TextBlock>("VersionText").Text);
        string opened = null;
        window.OpenPage = page => {
            opened = Path.GetFileName(page);
            return Task.FromResult(true);
        };
        Click(about.FindControl<HyperlinkButton>("LicensesLink"));
        Assert.Equal("THIRD_PARTY_NOTICES.html", opened);
        Click(about.FindControl<Button>("OkButton"));
        Assert.Empty(window.OwnedWindows);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ClickingAnEntryShowsItInThePanel() => Run(window => {
        Assert.False(window.FindControl<ContentControl>("EntryPanel").IsVisible);
        Point middle = EntryBoxes(window)[0].TranslatePoint(new Point(60, 20), window).Value;
        window.MouseDown(middle, MouseButton.Left);
        window.MouseUp(middle, MouseButton.Left);
        ComboBox[] lists = InPanel<ComboBox>(window, list => !list.IsEditable);
        Assert.Equal("Mara", ((VoiceEntry)lists[0].SelectedItem).Name);
        Assert.Single(lists);
        Assert.Equal("sad", Assert.Single(InPanel<ToggleButton>(window,
            button => button is not CheckBox && button.IsChecked == true &&
                      button.DataContext is string)).Content);

        // The second is only a sound, so it has no directions.
        Enter(window, 1);
        Assert.Equal("bell", ((SoundEntry)Assert.Single(
            InPanel<ComboBox>(window, list => !list.IsEditable)).SelectedItem).Name);

        // Looking at entries must not change them.
        Enter(window, 2);
        Enter(window, 0);
        Assert.Equal(["Mara: [sad] Who's there? Hello?", "{bell; under}", "Tom: Me."],
                     EntryBoxes(window).Select(box => box.Text));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ThePanelChangesTheText() => Run(window => {
        TextBox box = Enter(window, 0, 20);
        Click(InPanel<ToggleButton>(window, b => b.Content as string == "happy")[0]);
        Assert.StartsWith("Mara: [happy] Who's", box.Text);
        InPanel<ComboBox>(window, list => list.IsEditable)[0].SelectedItem = "0.8";
        Assert.StartsWith("Mara: [happy; speed=0.8] Who's", box.Text);
        InPanel<ComboBox>(window, list => !list.IsEditable)[0].SelectedIndex = 1;
        Assert.Equal("Tom: [happy; speed=0.8] Who's there? Hello?", box.Text);
        Click(InPanel<ToggleButton>(window, b => b.Content as string == "happy")[0]);
        Assert.StartsWith("Tom: [speed=0.8] Who's", box.Text);

        // A mood typed there keeps the focus, letter by letter.
        TextBox mood = InPanel<TextBox>(window, b => b.Name == "MoodBox")[0];
        mood.Focus();
        Type(window, "sad and slow");
        Assert.StartsWith("Tom: [sad and slow; speed=0.8] Who's", box.Text);

        TextBox cue = Enter(window, 1);
        InPanel<CheckBox>(window, b => b.Content as string == "Loop")[0].IsChecked = true;
        InPanel<ComboBox>(window, list => !list.IsEditable)[0].SelectedIndex = 0;
        Assert.Equal("{door; under; loop}", cue.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TypingInTheTextChangesThePanel() => Run(window => {
        TextBox box = Enter(window, 2, 5);
        Type(window, "[Sad; speed=1.25; tempo=1.5; pause=1; take=1] ");
        Assert.Equal("Tom: [Sad; speed=1.25; tempo=1.5; pause=1; take=1] Me.", box.Text);
        Assert.Equal("Sad", InPanel<TextBox>(window, b => b.Name == "MoodBox")[0].Text);
        Assert.Equal(["1.25", "1.5", "", "", "", "", "1", "1"],
                     InPanel<ComboBox>(window, list => list.IsEditable)
                         .Select(list => list.Text ?? ""));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ADialogCanHaveItsOwnLanguage() => Run(window => {
        ComboBox Language() => Assert.Single(InPanel<ComboBox>(
            window, list => list.ItemsSource == ScriptParser.Languages));
        Enter(LineBoxes<VoiceEntry>(window)[0]);
        Language().Text = "en";
        TextBox box = Enter(window, 0);
        Assert.Equal("en", Language().PlaceholderText);
        Language().Text = "fr";
        Dispatcher.UIThread.RunJobs();
        Assert.StartsWith("Mara: [sad; language=fr] Who's", box.Text);
        Enter(LineBoxes<VoiceEntry>(window)[0]);
        Assert.Equal("en", Language().Text);
        return Task.CompletedTask;
    });

    // The list says which takes are free to choose. As it gets shorter, the take has to stay.
    [Fact]
    public Task ThePanelShowsWhichTakesThereAre() => Run(window => {
        string[] Listed() {
            Dispatcher.UIThread.RunJobs();
            return window.Takes.Select(take => take + (take.IsGenerated ? "♪" : "")).ToArray();
        }
        ComboBox Box() => InPanel<ComboBox>(window, list => list.Name == "DialogTake")[0];
        void Play() {
            Click(InPanel<Button>(window, button => button.Name == "PlayButton")[0]);
            WaitFor(() => window.IsGenerated && !window.IsGenerating);
        }

        TextBox text = Enter(window, 0);
        Assert.Equal(["1"], Listed());
        Assert.Equal("", window.TakesNote);
        Play();
        Assert.Equal(["1♪", "2"], Listed());
        Assert.Equal("1 take generated", window.TakesNote);

        Box().SelectedIndex = 1;
        Assert.StartsWith("Mara: [sad; take=2] Who's", text.Text);
        Assert.Equal(["1♪", "2"], Listed());
        Play();
        Assert.Equal(["1♪", "2♪", "3"], Listed());
        Assert.Equal("2 takes generated", window.TakesNote);
        Assert.Equal("2", Box().Text);

        // Other words have no takes yet.
        var entry = (ScriptEntry)text.DataContext;
        string words = entry.Words;
        entry.Words = "Bye.";
        Assert.Equal(["1"], Listed());
        Assert.Equal(("", ""), (Box().Text ?? "", entry.Take));
        entry.Words = words;
        Assert.Equal(["1♪", "2♪", "3"], Listed());
        Assert.Equal(("2", "2"), (Box().Text, entry.Take));

        Box().SelectedIndex = 0;
        Assert.Equal(["1♪", "2♪", "3"], Listed());
        Assert.True(window.IsGenerated);

        Enter(window, 2);
        Assert.Equal(["1"], Listed());
        Enter(window, 0);
        Assert.Equal(["1♪", "2♪", "3"], Listed());
        Assert.Equal(("1", "1"), (Box().Text, entry.Take));
        return Task.CompletedTask;
    });

    // Has speech generated for takes 1 to "count" of the first dialog, each longer than the last,
    // and returns the list of takes in the panel, which is at the last of them.
    ComboBox GenerateTakes(MainWindow window, int count) {
        Enter(window, 0);
        ComboBox box = InPanel<ComboBox>(window, list => list.Name == "DialogTake")[0];
        for(int take = 1; take <= count; take++) {
            box.Text = $"{take}";
            Dispatcher.UIThread.RunJobs();
            server.Audio = FakeMp3.Clip(frames: take + 1);
            Click(InPanel<Button>(window, button => button.Name == "PlayButton")[0]);
            WaitFor(() => window.IsGenerated && !window.IsGenerating);
        }
        Dispatcher.UIThread.RunJobs();
        return box;
    }

    // A new one is generated for that. Those that the user only comes past, with undo or by going
    // to another dialog, aren't, as it would have to be paid for.
    [Fact]
    public Task ChoosingATakeSaysItOnce() => Run(window => {
        ComboBox box = GenerateTakes(window, 2);
        byte[] second = player.Playing;
        window.IsSampleLooping = true;
        box.Focus();
        box.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        WaitFor(() => window.IsSamplePlaying);
        Assert.NotEqual(second, player.Playing);
        Assert.False(player.IsLooping);
        box.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        WaitFor(() => window.IsSamplePlaying);
        Assert.Equal(second, player.Playing);

        server.Audio = FakeMp3.Clip(frames: 9);
        box.SelectedIndex = 2;
        Dispatcher.UIThread.RunJobs();
        WaitFor(() => window.IsSamplePlaying);
        Assert.Equal(server.Audio, player.Playing);
        Assert.Equal(3, SpeechRequests.Length);

        ScriptEntry entry = window.Document.Entries[0];
        box.SelectedIndex = 3;
        WaitFor(() => SpeechRequests.Length == 4 && window.IsSamplePlaying);
        box.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        WaitFor(() => window.IsSamplePlaying);
        Enter(window, 2);
        Enter(window, 0);
        InPanel<ComboBox>(window, list => list.Name == "DialogTake")[0].Focus();
        window.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.Control);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("4", entry.Take);
        Assert.Null(player.Playing);
        Assert.Equal(4, SpeechRequests.Length);
        return Task.CompletedTask;
    });

    // The arrow keys can go through an open list, and only what is then chosen may be paid for.
    [Fact]
    public Task GoingThroughTheTakesGeneratesNothing() => Run(window => {
        ComboBox box = GenerateTakes(window, 1);
        box.Focus();
        box.IsDropDownOpen = true;
        Dispatcher.UIThread.RunJobs();
        box.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.Single(SpeechRequests);
        box.IsDropDownOpen = false;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("2", window.Document.Entries[0].Take);
        WaitFor(() => window.IsSamplePlaying && window.IsGenerated);
        Assert.Equal(2, SpeechRequests.Length);
        return Task.CompletedTask;
    });

    // Only deleting all of them asks again, and Enter there is Cancel.
    [Fact]
    public Task TheTakesOfTheScriptCanBeDeleted() => Run(window => {
        GenerateTakes(window, 3);
        ScriptEntry entry = window.Document.Entries[0];
        T Open<T>(Window owner) where T: Window {
            Dispatcher.UIThread.RunJobs();
            return owner.OwnedWindows.OfType<T>().Single();
        }
        DeleteTakesWindow OpenFromMenu() {
            window.FindControl<MenuItem>("FileMenu").Items.OfType<MenuItem>()
                  .Single(item => item.Header as string == "_Delete Takes…")
                  .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            return Open<DeleteTakesWindow>(window);
        }
        string Status() => window.FindControl<TextBlock>("Status").Text;

        DeleteTakesWindow dialog = OpenFromMenu();
        Assert.Equal(("1", "2"), (dialog.FindControl<TextBlock>("UsedCount").Text,
                                  dialog.FindControl<TextBlock>("UnusedCount").Text));
        Click(dialog.FindControl<Button>("DeleteButton"));
        Assert.False(dialog.IsVisible);
        Assert.Equal(("", "1 take generated"), (entry.Take, window.TakesNote));
        Assert.StartsWith("Deleted 2 unused takes.", Status());

        // Now there are no unused ones, so nothing is chosen.
        dialog = OpenFromMenu();
        Assert.False(dialog.FindControl<RadioButton>("UnusedButton").IsEnabled);
        Assert.False(dialog.FindControl<Button>("DeleteButton").IsEnabled);
        dialog.FindControl<RadioButton>("AllButton").IsChecked = true;
        Click(dialog.FindControl<Button>("DeleteButton"));
        var warning = Open<DeleteAllTakesWindow>(dialog);
        Assert.Contains("1 take, 0.1 MB", warning.FindControl<TextBlock>("TotalsText").Text);
        warning.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.False(warning.IsVisible);
        Assert.True(dialog.IsVisible);
        Assert.True(window.IsGenerated);

        Click(dialog.FindControl<Button>("DeleteButton"));
        Click(Open<DeleteAllTakesWindow>(dialog).FindControl<Button>("DeleteAllButton"));
        Assert.False(window.IsGenerated);
        Assert.StartsWith("Deleted 1 take.", Status());
        for(int i = 0; i < 2; i++) {
            window.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.Control);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.Equal(("3", "3 takes generated"), (entry.Take, window.TakesNote));

        Assert.Equal(3, SpeechRequests.Length);
        return Task.CompletedTask;
    });

    // That is for every script, so nothing brings it back.
    [Fact]
    public Task AllTheSpeechCanBeDeleted() => Run(window => {
        GenerateTakes(window, 3);
        ScriptEntry entry = window.Document.Entries[0];
        string Status() => window.FindControl<TextBlock>("Status").Text;
        void Choose() {
            window.FindControl<MenuItem>("FileMenu").Items.OfType<MenuItem>()
                  .Single(item => item.Header as string == "De_lete ALL Takes…")
                  .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Dispatcher.UIThread.RunJobs();
        }
        DeleteAllTakesWindow Warning() =>
            window.OwnedWindows.OfType<DeleteAllTakesWindow>().Single();
        void Undo() {
            window.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.Control);
            Dispatcher.UIThread.RunJobs();
        }
        // Undo could bring this one back until now.
        Click(InPanel<Button>(window, button => button.Name == "DeleteTakeButton")[0]);
        Assert.Equal("2 takes generated", window.TakesNote);

        Choose();
        // The script's own are kept unless the user says so, and there are no others.
        string Totals() => Warning().FindControl<TextBlock>("TotalsText").Text;
        bool CanDelete() => Warning().FindControl<Button>("DeleteAllButton").IsEnabled;
        CheckBox KeepBox() => Warning().FindControl<CheckBox>("KeepScriptBox");
        Assert.True(KeepBox().IsVisible);
        Assert.Contains("0 takes", Totals());
        Assert.False(CanDelete());
        KeepBox().IsChecked = false;
        Assert.Contains("2 takes", Totals());
        Assert.Contains("EVERY script", Totals());
        Assert.True(CanDelete());
        Warning().KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(window.OwnedWindows);
        Assert.Equal("2 takes generated", window.TakesNote);

        // Another dialog is as good as another script.
        string text = entry.Text;
        entry.Text = "Narrator: Something else.";
        Dispatcher.UIThread.RunJobs();
        Assert.False(window.IsGenerated);
        Choose();
        Assert.False(KeepBox().IsVisible);
        Assert.Contains("2 takes", Totals());
        Click(Warning().FindControl<Button>("KeepButton"));
        entry.Text = text;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("2 takes generated", window.TakesNote);

        Choose();
        KeepBox().IsChecked = false;
        Click(Warning().FindControl<Button>("DeleteAllButton"));
        Assert.Equal("Deleted 2 takes, from all scripts.", Status());
        Assert.Equal(("", false), (entry.Take, window.IsGenerated));
        Undo();
        Undo();
        Assert.Equal(("", false), (entry.Take, window.IsGenerated));

        Choose();
        Assert.Equal("There are no takes to delete.", Status());
        Assert.Empty(window.OwnedWindows);
        Assert.Equal(3, SpeechRequests.Length);
        return Task.CompletedTask;
    });

    // Clicking one in the list is how most people choose it.
    [Fact]
    public Task ClickingANewTakeGeneratesIt() => Run(window => {
        ComboBox box = GenerateTakes(window, 1);
        box.IsDropDownOpen = true;
        Dispatcher.UIThread.RunJobs();
        var item = (ComboBoxItem)box.ContainerFromIndex(1);
        TopLevel root = TopLevel.GetTopLevel(item);
        Point place = item.TranslatePoint(new Point(10, 10), root).Value;
        root.MouseDown(place, MouseButton.Left);
        root.MouseUp(place, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        WaitFor(() => window.IsSamplePlaying && window.IsGenerated);
        Assert.False(box.IsDropDownOpen);
        Assert.Equal("2", window.Document.Entries[0].Take);
        Assert.Equal(2, SpeechRequests.Length);
        return Task.CompletedTask;
    });

    // Another mood has no takes, so it starts again at the first, in the same step of the history.
    // In the text, the cursor stays where it is in the words.
    [Fact]
    public Task AChangedDialogStartsAgainAtItsFirstTake() => Run(window => {
        ComboBox box = GenerateTakes(window, 2);
        ScriptEntry entry = window.Document.Entries[0];
        void Go(PhysicalKey key) {
            window.KeyPressQwerty(key, RawInputModifiers.Control);
            Dispatcher.UIThread.RunJobs();
        }
        box.Focus();
        entry.Mood = "happy";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(("", ""), (entry.Take, box.Text ?? ""));
        Go(PhysicalKey.Z);
        Assert.Equal(("sad", "2"), (entry.Mood, entry.Take));
        Go(PhysicalKey.Y);
        Assert.Equal(("happy", ""), (entry.Mood, entry.Take));
        entry.Mood = "sad";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(("2", "2"), (entry.Take, box.Text));

        TextBox text = Enter(window, 0);
        text.CaretIndex = text.Text.Length;
        Type(window, "!");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Mara: [sad] Who's there? Hello?!", text.Text.ReplaceLineEndings(" "));
        Assert.Equal(text.Text.Length, text.CaretIndex);
        Type(window, "?");
        Assert.EndsWith("!?", text.Text);
        window.KeyPressQwerty(PhysicalKey.Backspace, RawInputModifiers.None);
        window.KeyPressQwerty(PhysicalKey.Backspace, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.StartsWith("Mara: [sad; take=2]", text.Text);
        Assert.Equal(text.Text.Length, text.CaretIndex);
        return Task.CompletedTask;
    });

    // On another computer, or after a change outside the app, a script can name takes that aren't
    // there.
    [Fact]
    public Task OpeningAScriptCorrectsItsTakes() => Run(async window => {
        GenerateTakes(window, 2);
        File.WriteAllText(ScriptPath, File.ReadAllText(ScriptPath)
            .Replace("Mara: [sad] ", "Mara: [sad; take=5] ").Replace("Tom: ", "Tom: [take=3] "));
        Assert.True(await window.OpenFileAsync(ScriptPath));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["2", "", ""], window.Document.Entries.Select(entry => entry.Take));
        Assert.True(window.IsModified);
        Assert.Contains("2 dialogs had a take",
                        window.FindControl<TextBlock>("Status").Text);
    });

    // The next take gets the number of the one that is deleted, and is heard.
    [Fact]
    public Task ATakeCanBeDeleted() => Run(window => {
        ComboBox box = GenerateTakes(window, 3);
        byte[] third = player.Playing;
        ScriptEntry entry = window.Document.Entries[0];
        Button delete = InPanel<Button>(window, button => button.Name == "DeleteTakeButton")[0];
        void Go(PhysicalKey key) {
            window.KeyPressQwerty(key, RawInputModifiers.Control);
            Dispatcher.UIThread.RunJobs();
        }

        box.SelectedIndex = 3;
        Dispatcher.UIThread.RunJobs();
        Assert.False(delete.IsEnabled); // there is nothing to delete yet
        box.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.True(delete.IsEnabled);
        Click(delete);
        WaitFor(() => window.IsSamplePlaying);
        Assert.Equal(third, player.Playing);
        Assert.Equal(("2", "2"), (box.Text, entry.Take));
        Assert.Equal("2 takes generated", window.TakesNote);
        Assert.StartsWith("Deleted take 2.", window.FindControl<TextBlock>("Status").Text);

        // The script is the same after this as before it, but it can still be undone.
        Go(PhysicalKey.Z);
        Assert.Equal(("2", "3 takes generated"), (entry.Take, window.TakesNote));
        Go(PhysicalKey.Y);
        Assert.Equal(("2", "2 takes generated"), (entry.Take, window.TakesNote));

        // The last one leaves the one before.
        Click(delete);
        Assert.Equal(("", true), (entry.Take, window.IsGenerated));
        Click(delete);
        Assert.Equal(("", false), (entry.Take, window.IsGenerated));
        Assert.False(delete.IsEffectivelyVisible);
        Assert.StartsWith("Deleted take 1.", window.FindControl<TextBlock>("Status").Text);
        for(int i = 0; i < 3; i++) Go(PhysicalKey.Z);
        Assert.Equal(("2", "3 takes generated"), (entry.Take, window.TakesNote));
        Assert.Equal(3, SpeechRequests.Length);
        return Task.CompletedTask;
    });

    // The file has the numbers from before the take was deleted, so the takes have to as well.
    // After saving, it has the new ones.
    [Theory]
    [InlineData(false, 3)]
    [InlineData(true, 2)]
    public Task LosingChangesBringsBackTheTakes(bool isSaved, int left) => Run(async window => {
        GenerateTakes(window, 3);
        Assert.True(await window.SaveFileAsync(ScriptPath));
        Click(InPanel<Button>(window, button => button.Name == "DeleteTakeButton")[0]);
        Assert.Equal("2", window.Document.Entries[0].Take);
        if(isSaved) Assert.True(await window.SaveFileAsync(ScriptPath));
        window.Document.Entries[0].Pause = "1";
        Assert.True(await window.OpenFileAsync(ScriptPath));
        Enter(window, 0);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal($"{left} takes generated", window.TakesNote);
        Assert.Equal($"{left}", window.Document.Entries[0].Take);
        Assert.True(window.IsGenerated);
    });

    // A line of this section is edited like those of the others.
    [Fact]
    public Task PronunciationsAreEditedLikeOtherEntries() => Run(window => {
        TextBox[] Lines() => LineBoxes<PronunciationEntry>(window);
        string[] Texts() => Lines().Select(box => box.Text).ToArray();
        var navigate = window.FindControl<MenuItem>("ShowPronunciationsItem");
        Assert.Empty(Lines());
        Assert.False(navigate.IsVisible);
        Click(Find<Button>(window, b => b.Content as string == "Add pronunciation")[0]);
        Type(window, "Hello");
        Assert.True(navigate.IsVisible);
        InPanel<TextBox>(window, box => box.Name == "ReplacementBox")[0].Text = "hel-OH";
        InPanel<CheckBox>(window)[0].IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Hello: hel-OH; match-case"], Texts());

        // Enter starts another line.
        Enter(Lines()[0], Texts()[0].Length);
        Press(window, PhysicalKey.Enter);
        Type(window, "Me: mee; language=fr");
        Assert.Equal(["Hello: hel-OH; match-case", "Me: mee; language=fr"], Texts());
        Assert.Equal("mee", InPanel<TextBox>(window, b => b.Name == "ReplacementBox")[0].Text);
        Assert.Equal("fr", Assert.Single(InPanel<ComboBox>(window)).Text);

        Click(InPanel<Button>(window, b => b.Content as string == "↑ Move up")[0]);
        Assert.StartsWith("Me:", Texts()[0]);
        Click(InPanel<Button>(window, b => b.Content as string == "✕ Delete")[0]);
        Assert.Equal(["Hello: hel-OH; match-case"], Texts());
        ClickMenu(window, "Restore _Deleted Entry");
        Assert.Equal(["Me: mee; language=fr", "Hello: hel-OH; match-case"], Texts());
        window.FindControl<MenuItem>("UndoItem").RaiseEvent(
            new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Hello: hel-OH; match-case"], Texts());
        return Task.CompletedTask;
    });

    [Fact]
    public Task AppendingAPronunciationUsesWhatIsSelected() => Run(window => {
        TextBox box = Enter(window, 0);
        int start = box.Text.IndexOf("Hello");
        (box.SelectionStart, box.SelectionEnd) = (start, start + 5);
        ClickMenu(window, "P_ronunciation");
        Assert.Equal("Hello: ", LineBoxes<PronunciationEntry>(window)[0].Text);
        Type(window, "hel-OH");
        Assert.Equal("Hello: hel-OH", LineBoxes<PronunciationEntry>(window)[0].Text);

        // It is only listed once.
        Enter(box);
        (box.SelectionStart, box.SelectionEnd) = (start, start + 5);
        ClickMenu(window, "P_ronunciation");
        Assert.True(LineBoxes<PronunciationEntry>(window).Single().IsFocused);

        // A name isn't said, so this starts one to type over.
        Enter(box);
        (box.SelectionStart, box.SelectionEnd) = (0, 4);
        ClickMenu(window, "P_ronunciation");
        Assert.Equal(2, window.Document.Pronunciations.Count);
        Assert.DoesNotContain("Mara", window.Document.Pronunciations[1].Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task AppendingMetadataShowsTheSection() => Run(window => {
        var section = window.FindControl<Control>("MetadataSection");
        Assert.False(section.IsVisible);
        Assert.False(window.FindControl<MenuItem>("ShowMetadataItem").IsVisible);
        // The Navigate menu has an item with the same words.
        window.FindControl<MenuItem>("AddMetadataItem").RaiseEvent(
            new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.True(section.IsVisible);
        TextBox box = LineBoxes<MetadataEntry>(window).Single();
        Assert.True(box.IsFocused);
        Assert.Equal(BookMetadata.Fields, Completions(window));
        Type(window, "au");
        Assert.Equal(["Author"], Completions(window));
        Press(window, PhysicalKey.Enter);
        Type(window, "Zoé Doe");
        Assert.Equal("Author: Zoé Doe", box.Text);
        Assert.Contains("Metadata\n\nAuthor: Zoé Doe\n\nVoices", Text(window));
        Assert.True(window.FindControl<MenuItem>("ShowMetadataItem").IsVisible);

        // Enter starts another line.
        Press(window, PhysicalKey.Enter);
        Assert.DoesNotContain("Author", Completions(window));
        Type(window, "Narrator: Me");
        Assert.Equal(["Author: Zoé Doe", "Narrator: Me"],
                     LineBoxes<MetadataEntry>(window).Select(b => b.Text));
        window.Document.Metadata.RemoveAt(1);
        Dispatcher.UIThread.RunJobs();
        box = Enter(LineBoxes<MetadataEntry>(window).Single());

        // Only the cover has a file to choose.
        bool CanBrowse() => InPanel<Button>(window, button => button.Name == "CoverButton").Any();
        Assert.False(CanBrowse());
        window.Document.Metadata[0].Field = "cover";
        Assert.True(CanBrowse());

        window.Document.Metadata.Clear();
        Dispatcher.UIThread.RunJobs();
        Assert.False(section.IsVisible);
        return Task.CompletedTask;
    });

    [Fact]
    public void TheExportDialogSaysWhatFilesAreTaggedWith() {
        string Describe(AudioFormat format, BookMetadata metadata, bool isByChapter = false) =>
            ExportOptionsWindow.DescribeTags(format, metadata, isByChapter);
        var metadata = new BookMetadata { Cover = "c.jpg", Year = "2026", Author = "Me" };

        // What is given, in the order of the fields, and the hint only when nothing is.
        Assert.Contains("the title, the author, the cover and the year.",
                        Describe(AudioFormat.Flac, metadata));
        Assert.DoesNotContain("Add a Metadata section", Describe(AudioFormat.Flac, metadata));
        Assert.Contains("tagged with the title. Add a Metadata section",
                        Describe(AudioFormat.Ogg, BookMetadata.None, true));

        // A folder of chapters has the cover beside the files only if there is one, and a WAV
        // has no tags.
        Assert.Contains("also has a playlist", Describe(AudioFormat.Ogg, BookMetadata.None, true));
        Assert.Contains("also has the cover", Describe(AudioFormat.Wav, metadata, true));
        Assert.DoesNotContain("folder", Describe(AudioFormat.Mp3, metadata));
        Assert.DoesNotContain("tagged with", Describe(AudioFormat.Wav, metadata));
    }

    [Fact]
    public Task WordsWithAPronunciationAreMarkedAndHaveATooltip() => Run(async window => {
        window.Height = 1000; // so that all of the script is on screen
        var marks = new PronunciationMarks(window, () => window.Document);
        string[] Marked() => marks.FindWords().Select(
            found => found.Box.Text.Substring(found.Word.Start, found.Word.Length)).ToArray();
        Assert.Empty(Marked());
        window.Document.Pronunciations.Add(new PronunciationEntry { Text = "hello: hel-OH" });
        window.Document.Pronunciations.Add(new PronunciationEntry { Text = "me: mee" });
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Hello", "Me"], Marked());

        TextBox box = EntryBoxes(window)[0];
        Rect word = Assert.Single(marks.FindWords().First().Lines);
        Visual page = window.FindControl<TipMarks>("PronunciationMarks");
        Point over = page.TranslatePoint(word.Center, window).Value;
        window.MouseMove(over);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Said as “hel-OH”", ToolTip.GetTip(box));
        // The pointer hardly ever stops as soon as it is over the word.
        window.MouseMove(over + new Point(1, 0));
        for(int i = 0; i < 100 && !ToolTip.GetIsOpen(box); i++) {
            await Task.Delay(30);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.True(ToolTip.GetIsOpen(box));
        window.MouseMove(over - new Point(word.Width, 0));
        Dispatcher.UIThread.RunJobs();
        Assert.Null(ToolTip.GetTip(box));
        Assert.False(ToolTip.GetIsOpen(box));

        // They follow the text, and a change to the list.
        Enter(window, 0, 6);
        Type(window, "Me. ");
        Assert.Equal(["Me", "Hello", "Me"], Marked());
        window.Document.Pronunciations.RemoveAt(0);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Me", "Me"], Marked());
    });

    // Only those on screen are looked for.
    [Fact]
    public Task WordsAreMarkedWhereThePageIsScrolledTo() => Run(window => {
        window.Document.Pronunciations.Add(new PronunciationEntry { Text = "hello: hel-OH" });
        for(int i = 0; i < 200; i++) {
            window.Document.Entries.Add(new ScriptEntry(window.Document, $"Mara: {i} hello."));
        }
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var marks = new PronunciationMarks(window, () => window.Document);
        var scroller = window.FindControl<ScrollViewer>("ScriptScroller");
        scroller.Offset = new Vector(0, scroller.Extent.Height / 2);
        Dispatcher.UIThread.RunJobs();
        var found = marks.FindWords().ToArray();
        Assert.InRange(found.Length, 5, 60);
        var page = window.FindControl<TipMarks>("PronunciationMarks");
        double middle = page.TranslatePoint(found[found.Length / 2].Lines[0].Center,
                                            scroller).Value.Y;
        Assert.InRange(middle, 0, scroller.Viewport.Height);
        scroller.Offset = new Vector(0, scroller.Extent.Height);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("199", marks.FindWords().Last().Box.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task APronunciationRepeatsUntilItIsStopped() => Run(async window => {
        server.Audio = Tones.Mp3(1000, 0.5);
        window.Document.Pronunciations.Add(new PronunciationEntry { Text = "hello: hel-OH" });
        Dispatcher.UIThread.RunJobs();
        Enter(LineBoxes<PronunciationEntry>(window)[0]);
        Assert.Empty(InPanel<Button>(window, b => b.Name == "RewindSampleButton"));
        Assert.Empty(InPanel<ToggleButton>(window, b => b.Name == "LoopSampleButton"));
        Button play = InPanel<Button>(window, b => b.Name == "PlayButton")[0];
        Assert.Contains("Hear Mara say", (string)ToolTip.GetTip(play));
        async Task Play() {
            Click(play);
            for(int i = 0; i < 200 && player.Playing is null; i++) {
                await Task.Delay(20);
                Dispatcher.UIThread.RunJobs();
            }
            Assert.NotNull(player.Playing);
            Assert.True(player.Loops);
            Assert.Null(player.Seconds);
        }
        int Requests() => server.Requests.Count(r => r.Method == "POST");
        await Play();
        Assert.Contains("hel-OH", server.Requests.Last(r => r.Method == "POST").Body);
        Assert.True(window.IsSamplePlaying);
        Click(play);
        Assert.Null(player.Playing);
        Assert.False(window.IsSamplePlaying);
        await Play();
        Assert.Equal(1, Requests());

        // A change stops it, and so does going somewhere else.
        window.Document.Pronunciations[0].Replacement = "hal-LOW";
        Dispatcher.UIThread.RunJobs();
        Assert.Null(player.Playing);
        await Play();
        Assert.Equal(2, Requests());
        Enter(window, 0);
        Assert.Null(player.Playing);

        Enter(LineBoxes<PronunciationEntry>(window)[0]);
        window.Document.Pronunciations[0].Replacement = "";
        Dispatcher.UIThread.RunJobs();
        play = InPanel<Button>(window, b => b.Name == "PlayButton")[0];
        Assert.False(play.IsEffectivelyEnabled);
        Assert.Contains("It has no pronunciation", (string)ToolTip.GetTip(play));
    });

    // The bar beside it shows whether everything that it changes can be heard.
    [Fact]
    public Task APronunciationShowsIfItsDialogsAreGenerated() => Run(async window => {
        server.Audio = Tones.Mp3(1000, 0.5);
        window.Document.Pronunciations.Add(new PronunciationEntry { Text = "me: mee" });
        Dispatcher.UIThread.RunJobs();
        bool IsMixed() => window.RowOf(window.Document.Pronunciations[0]).Classes
                                .Contains("mixed");
        Assert.False(IsMixed());
        Enter(window, 2);
        Click(InPanel<Button>(window, b => b.Name == "PlayButton")[0]);
        for(int i = 0; i < 200 && !IsMixed(); i++) {
            await Task.Delay(20);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.True(IsMixed());
        window.Document.Pronunciations[0].Replacement = "may";
        Dispatcher.UIThread.RunJobs();
        Assert.False(IsMixed());
        Assert.Contains("outofdate", window.RowOf(window.Document.Entries[2]).Classes);
    });

    // All the voices, a character and a dialog have a pitch, and the script and the sounds don't.
    [Fact]
    public Task ThePitchIsInThePanelAndTheText() => Run(window => {
        ComboBox[] Pitches() => InPanel<ComboBox>(window, b => b.ItemsSource == Choices.Pitches);
        TextBox line = Enter(LineBoxes<VoiceOptionsEntry>(window)[0]);
        Type(window, "pitch=-1");
        ComboBox pitch = Assert.Single(Pitches());
        Assert.Equal("-1", pitch.Text);
        pitch.Text = "-2.5";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("[pitch=-2.5]", line.Text);
        Enter(LineBoxes<VoiceEntry>(window)[0]);
        Assert.Single(Pitches()).Text = "3";
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("; pitch=3", LineBoxes<VoiceEntry>(window)[0].Text);
        Enter(window, 0);
        Assert.Single(Pitches()).Text = "4";
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("pitch=4]", window.Document.Entries[0].Text);
        Enter(LineBoxes<OptionsEntry>(window)[0]);
        Assert.Empty(Pitches());
        Enter(LineBoxes<SoundOptionsEntry>(window)[0]);
        Assert.Empty(Pitches());
        return Task.CompletedTask;
    });

    // The line under the title is for the whole script, and changing the tempo isn't paid for.
    [Fact]
    public Task TheScriptsTempoChangesWhatIsPlayed() => Run(async window => {
        server.Audio = Tones.Mp3(1000, 1);
        Enter(window, 0);
        Click(InPanel<Button>(window, b => b.Name == "PlayButton")[0]);
        await Until(() => player.Playing is not null);
        Assert.False(SoundSampler.IsWav(player.Playing)); // it is as it was generated

        TextBox line = Enter(LineBoxes<OptionsEntry>(window)[0]);
        Type(window, "tempo=1");
        ComboBox tempo = InPanel<ComboBox>(window)[0];
        Assert.Equal("1", tempo.Text);
        tempo.Text = "2";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("[tempo=2]", line.Text);
        Assert.StartsWith("The Visitor\n[tempo=2]\n\nVoices\n", Text(window));
        Assert.Null(player.Playing);
        Enter(window, 0);
        Click(InPanel<Button>(window, b => b.Name == "PlayButton")[0]);
        await Until(() => player.Playing is not null);
        Assert.Equal(0.5, Tones.Length(Tones.DecodeWav(player.Playing).Samples), 0.03);
        Assert.Single(server.Requests, request => request.Method == "POST");

        line.Text = "[tempo=9]";
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(window.FindControl<ItemsControl>("ProblemsList").Items,
                        item => ((DocumentProblem)item).Item is OptionsEntry);

        Enter(window, 2);
        PressControl(window, PhysicalKey.Z);
        Assert.Equal("[tempo=2]", line.Text);
        Assert.True(line.IsFocused);
        Assert.Equal("2", InPanel<ComboBox>(window)[0].Text);

        // What is left unfinished is put right, and Enter goes on instead of adding a line.
        line.Text = "tempo=1.5";
        Enter(line);
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.True(LineBoxes<VoiceOptionsEntry>(window)[0].IsFocused);
        Assert.Equal("[tempo=1.5]", line.Text);
        Enter(line);
        line.Text = "";
        Enter(window, 0);
        Assert.Equal(3, LineBoxes<OptionsEntry>(window).Length); // with those of the sections
        Assert.StartsWith("The Visitor\n\nVoices\n", Text(window));

        async Task Until(Func<bool> isDone) {
            for(int i = 0; i < 1000 && !isDone(); i++) {
                await Task.Delay(10);
                Dispatcher.UIThread.RunJobs();
            }
            Assert.True(isDone());
        }
    });

    [Fact]
    public Task NewNamesAreListedOnLeavingTheEntry() => Run(window => {
        TextBox box = Enter(window, 2, 0);
        box.Text = "Grandma: Me.";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, window.Document.Voices.Count);
        InPanel<TextBox>(window, b => b.Name == "MoodBox")[0].Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Grandma", window.Document.Voices[2].Name);
        Assert.Equal("Sarah", window.Document.Voices[2].Voice);
        ComboBox[] lists = InPanel<ComboBox>(window, list => !list.IsEditable);
        Assert.Same(window.Document.Voices[2], lists[0].SelectedItem);

        // The list still follows the text.
        box.Text = "Mara: Me.";
        Dispatcher.UIThread.RunJobs();
        Assert.Same(window.Document.Voices[0], lists[0].SelectedItem);
        return Task.CompletedTask;
    });

    [Fact]
    public Task VoicesAndSoundsAreEditedAsTextOrInThePanel() => Run(window => {
        Assert.Equal(["Mara: Nadia", "Tom: Victor"],
                     LineBoxes<VoiceEntry>(window).Select(b => b.Text));
        TextBox mara = Enter(LineBoxes<VoiceEntry>(window)[0], 4);
        Type(window, "h");
        Assert.Equal("Marah", InPanel<TextBox>(window, b => b.Name == "NameBox")[0].Text);
        Assert.StartsWith("Marah: [sad]", EntryBoxes(window)[0].Text);
        Click(InPanel<ToggleButton>(window, b => b.Content as string == "awe")[0]);
        InPanel<ComboBox>(window)[0].SelectedItem = "0.8";
        Assert.Equal("Marah: Nadia; speed=0.8 [awe]", mara.Text);

        TextBox door = Enter(LineBoxes<SoundEntry>(window)[0]);
        InPanel<ComboBox>(window)[1].SelectedItem = "50";
        Assert.Equal("door: door.mp3; volume=50", door.Text);
        door.Text = "door: creak.mp3";
        Assert.Equal("creak.mp3", InPanel<TextBox>(window, b => b.Name is null)[0].Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task EnterAddsACharacterWhoThenGetsAVoice() => Run(window => {
        TextBox tom = LineBoxes<VoiceEntry>(window)[1];
        Enter(tom, tom.Text.Length);
        Press(window, PhysicalKey.Enter);
        Type(window, "Mrs Gale");
        Assert.Equal("Mrs Gale", window.Document.Voices[2].Name);
        Press(window, PhysicalKey.ArrowDown);
        Assert.True(LineBoxes<SoundOptionsEntry>(window)[0].IsFocused);
        Assert.Equal("Mrs Gale: Sarah", LineBoxes<VoiceEntry>(window)[2].Text);

        Enter(LineBoxes<VoiceEntry>(window)[2]).Text = "";
        Enter(window, 0);
        Assert.Equal(2, window.Document.Voices.Count);
        return Task.CompletedTask;
    });

    [Fact]
    public Task WhatTheScriptUsesCantBeDeleted() => Run(window => {
        string before = Text(window);
        Enter(LineBoxes<VoiceEntry>(window)[0]).Text = "";
        Enter(window, 0);
        Assert.Equal(before, Text(window));

        Enter(LineBoxes<VoiceEntry>(window)[1]);
        Press(window, PhysicalKey.Backspace);
        Click(InPanel<Button>(window, b => b.Content as string == "✕ Delete")[0]);
        Click(Find<Button>((MessageWindow)window.OwnedWindows.Single())[0]);
        Assert.Equal(before, Text(window));
        return Task.CompletedTask;
    });

    [Fact]
    public Task EditGoesToTheCharacterOrSound() => Run(window => {
        object Selected() {
            return (window.FocusManager.GetFocusedElement() as ContentPresenter)?.DataContext;
        }
        Enter(window, 1);
        Click(InPanel<Button>(window, b => b.Content as string == "Edit")[0]);
        Assert.Same(window.Document.Sounds[1], Selected());
        Enter(window, 2);
        Click(InPanel<Button>(window, b => b.Content as string == "Edit")[0]);
        Assert.Same(window.Document.Voices[1], Selected());
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheSoundsSectionIsThereWithoutAnySounds() => Run(window => {
        window.Document.Entries.Clear();
        window.Document.Sounds.Clear();
        Assert.Single(Find<TextBlock>(window, text => text.Text == "Sounds"));
        Click(Find<Button>(window, b => b.Content as string == "Add sound")[0]);
        TextBox sound = LineBoxes<SoundEntry>(window)[0];
        Assert.Equal("sound 1", sound.SelectedText);
        Type(window, "bell");
        Assert.Equal("bell: ", sound.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task BlankLinesSplitAndBackspaceJoins() => Run(window => {
        Enter(window, 2, 8);
        Press(window, PhysicalKey.Enter);
        Press(window, PhysicalKey.Enter);
        Type(window, "Mara: Yes.");
        Assert.Equal(["Tom: Me.", "Mara: Yes."], EntryBoxes(window).Skip(2).Select(b => b.Text));

        // Going back over the line between them joins them, and Enter makes it again.
        EntryBoxes(window)[3].CaretIndex = 0;
        Press(window, PhysicalKey.Backspace);
        Assert.Equal("Tom: Me.\nMara: Yes.", EntryBoxes(window)[2].Text);
        Press(window, PhysicalKey.Enter);
        Assert.Equal(["Tom: Me.", "Mara: Yes."], EntryBoxes(window).Skip(2).Select(b => b.Text));
        Assert.True(EntryBoxes(window)[3].IsFocused);

        Press(window, PhysicalKey.ArrowUp);
        Assert.True(EntryBoxes(window)[2].IsFocused);
        Press(window, PhysicalKey.ArrowDown);
        Assert.True(EntryBoxes(window)[3].IsFocused);
        return Task.CompletedTask;
    });

    [Fact]
    public Task SavesWhatIsEdited() => Run(async window => {
        Enter(window, 0);
        InPanel<ComboBox>(window, list => !list.IsEditable)[0].SelectedIndex = 1;
        Enter(window, 2).Text = "Tom: [whispering] It's me.";

        Enter(LineBoxes<VoiceEntry>(window)[1]);
        InPanel<TextBox>(window, box => box.Name == "NameBox")[0].Text = "Old Tom";
        Enter(LineBoxes<SoundEntry>(window)[0]).Text = "door: creak.mp3";
        Dispatcher.UIThread.RunJobs();

        Assert.True(await window.SaveFileAsync(ScriptPath));
        Assert.False(window.IsModified);
        Assert.Equal("""
            The Visitor

            Voices

            Mara: Nadia
            Old Tom: Victor

            Sounds

            door: creak.mp3
            bell: bell.mp3

            Script

            Old Tom: [sad] Who's there? Hello?

            {bell; under}

            Old Tom: [whispering] It's me.

            """.ReplaceLineEndings("\n"), File.ReadAllText(ScriptPath));
    });

    // The controls of a moved or deleted entry are taken off screen, which must not change it.
    [Fact]
    public Task MovesDeletesAndRestoresEntries() => Run(window => {
        ScriptEntry first = window.Document.Entries[0];
        string before = Text(window);
        Enter(window, 0);
        Click(InPanel<Button>(window, b => b.Content as string == "↓ Move down")[0]);
        Assert.Same(first, window.Document.Entries[1]);
        Click(InPanel<Button>(window, b => b.Content as string == "↑ Move up")[0]);
        Assert.Equal(before, Text(window));

        Click(InPanel<Button>(window, b => b.Content as string == "✕ Delete")[0]);
        Assert.Equal(2, window.Document.Entries.Count);
        Assert.Equal(0, SelectedEntry(window));
        ClickMenu(window, "Restore _Deleted Entry");
        Assert.Equal(before, Text(window));
        Assert.Equal("Mara", ((VoiceEntry)InPanel<ComboBox>(window)[0].SelectedItem).Name);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ABraceStartsASoundImmediately() => Run(window => {
        // In a new entry, made with Enter.
        Enter(window, 2, 8);
        Press(window, PhysicalKey.Enter);
        Type(window, "{");
        Assert.Equal(["Tom: Me.", "{"], EntryBoxes(window).Skip(2).Select(b => b.Text));
        Assert.True(EntryBoxes(window)[3].IsFocused);
        ComboBox sound = InPanel<ComboBox>(window, list => !list.IsEditable).Single();
        Assert.Empty(InPanel<TextBox>(window, b => b.Name == "MoodBox"));
        Assert.Null(sound.SelectedItem);

        // It stays one as the name is typed, and half a name isn't added to the list.
        Type(window, "gon");
        Assert.Same(sound, InPanel<ComboBox>(window, list => !list.IsEditable).Single());
        Assert.Equal(2, window.Document.Sounds.Count);
        Type(window, "g; under}");
        Assert.Equal("{gong; under}", EntryBoxes(window)[3].Text);

        // After a sound, one Enter starts another entry. A sound that is left without its
        // closing brace gets it.
        Press(window, PhysicalKey.Enter);
        Type(window, "{door");
        Enter(window, 0);
        Assert.Equal(["{gong; under}", "{door}"],
                     EntryBoxes(window).Skip(3).Select(b => b.Text));
        Assert.Equal(["door", "bell", "gong"], window.Document.Sounds.Select(s => s.Name));
        return Task.CompletedTask;
    });

    // The names in the list of what a new block can start with, or null if it isn't open.
    static string[] Completions(MainWindow window) {
        Dispatcher.UIThread.RunJobs();
        if(!window.FindControl<Popup>("CompletionPopup").IsOpen) return null;
        return window.FindControl<ListBox>("CompletionList").Items
                     .Cast<ScriptCompletion>().Select(c => c.Name).ToArray();
    }

    static string ChosenCompletion(MainWindow window) {
        return ((ScriptCompletion)window.FindControl<ListBox>("CompletionList").SelectedItem).Name;
    }

    [Fact]
    public Task ANewBlockOffersTheCharactersSoundsAndPause() => Run(window => {
        Assert.Null(Completions(window));
        Enter(window, 2, 8);
        Assert.Null(Completions(window));
        Press(window, PhysicalKey.Enter);
        Press(window, PhysicalKey.Enter);
        Assert.Equal(["Mara", "Tom", "door", "bell", "pause", "chapter", "section"],
                     Completions(window));
        Assert.Equal("Mara", ChosenCompletion(window));

        // Typing narrows it down, and Tab chooses.
        Type(window, "t");
        Assert.Equal(["Tom"], Completions(window));
        Press(window, PhysicalKey.Tab);
        TextBox box = EntryBoxes(window)[3];
        Assert.Equal("Tom: ", box.Text);
        Assert.True(box.IsFocused);
        Assert.Equal(5, box.CaretIndex);
        Assert.Null(Completions(window));
        Type(window, "Hi.");
        Assert.Equal("Tom: Hi.", box.Text);

        // Choosing is a step of its own to undo.
        window.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.Control);
        window.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.Control);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("t", EntryBoxes(window)[3].Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ArrowKeysChooseACompletion() => Run(window => {
        Enter(window, 2, 8);
        Press(window, PhysicalKey.Enter);
        Press(window, PhysicalKey.Enter);
        Type(window, "{");
        Assert.Equal(["door", "bell", "pause"], Completions(window));
        Press(window, PhysicalKey.ArrowDown);
        Press(window, PhysicalKey.ArrowDown);
        Press(window, PhysicalKey.ArrowDown);
        Assert.Equal("pause", ChosenCompletion(window));
        Press(window, PhysicalKey.ArrowUp);
        Assert.Equal("bell", ChosenCompletion(window));
        Assert.True(EntryBoxes(window)[3].IsFocused);
        Press(window, PhysicalKey.ArrowDown);

        // The seconds of a pause are selected, to be typed over.
        Press(window, PhysicalKey.Tab);
        Type(window, "3");
        Assert.Equal("{pause 3}", EntryBoxes(window)[3].Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ChangingANameOffersOnlyTheCharacters() => Run(window => {
        // A name that is listed is already right.
        TextBox box = Enter(window, 2, 3);
        Assert.Null(Completions(window));
        Press(window, PhysicalKey.Backspace);
        Press(window, PhysicalKey.Backspace);
        Press(window, PhysicalKey.Backspace);
        Assert.Equal(": Me.", box.Text);
        Assert.Equal(["Mara", "Tom"], Completions(window));
        Type(window, "m");
        Assert.Equal(["Mara"], Completions(window));
        Press(window, PhysicalKey.Tab);
        Assert.Equal("Mara: Me.", box.Text);
        Assert.Equal(6, box.CaretIndex);
        Assert.Null(Completions(window));

        // Moving the cursor past the name closes the list.
        box.Text = "Ma: Me.";
        Enter(box, 2);
        Assert.Equal(["Mara"], Completions(window));
        Press(window, PhysicalKey.ArrowRight);
        Press(window, PhysicalKey.ArrowRight);
        Assert.Null(Completions(window));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TabOffersAnotherForANameThatIsRight() => Run(window => {
        TextBox box = Enter(window, 2, 0);
        Assert.Null(Completions(window));
        Press(window, PhysicalKey.Tab);
        Assert.Equal(["Mara", "Tom"], Completions(window));
        Assert.True(box.IsFocused);
        Press(window, PhysicalKey.Tab);
        Assert.Equal("Mara: Me.", box.Text);
        Assert.Null(Completions(window));

        // Past the name, Tab has nothing to offer, and does what it would anyway.
        Enter(box, 7);
        Press(window, PhysicalKey.Tab);
        Assert.Null(Completions(window));
        Assert.False(box.IsFocused);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ChangingASoundOffersTheSounds() => Run(window => {
        TextBox box = Enter(window, 1, 5);
        Assert.Null(Completions(window));
        Press(window, PhysicalKey.Backspace);
        Press(window, PhysicalKey.Backspace);
        Press(window, PhysicalKey.Backspace);
        Assert.Equal("{b; under}", box.Text);
        Assert.Equal(["bell"], Completions(window));
        Press(window, PhysicalKey.Backspace);
        Assert.Equal(["door", "bell"], Completions(window));
        Type(window, "d");
        Press(window, PhysicalKey.Enter);
        Assert.Equal("{door; under}", box.Text);
        Assert.Equal(5, box.CaretIndex);
        Assert.Null(Completions(window));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ClickingACompletionChoosesIt() => Run(window => {
        Enter(window, 2, 8);
        Press(window, PhysicalKey.Enter);
        Press(window, PhysicalKey.Enter);
        ListBoxItem bell = Find<ListBoxItem>(window.FindControl<ListBox>("CompletionList"))
            .Single(item => ((ScriptCompletion)item.DataContext).Name == "bell");
        TopLevel popup = TopLevel.GetTopLevel(bell);
        Point middle = bell.TranslatePoint(new Point(10, 5), popup).Value;
        popup.MouseDown(middle, MouseButton.Left);
        popup.MouseUp(middle, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("{bell}", EntryBoxes(window)[3].Text);
        Assert.True(EntryBoxes(window)[3].IsFocused);
        Assert.Null(Completions(window));
        return Task.CompletedTask;
    });

    [Fact]
    public Task EscapeClosesTheCompletionsUntilMoreIsTyped() => Run(window => {
        Enter(window, 2, 8);
        Press(window, PhysicalKey.Enter);
        Press(window, PhysicalKey.Enter);
        Press(window, PhysicalKey.Escape);
        Assert.Null(Completions(window));
        Type(window, "M");
        Assert.Equal(["Mara"], Completions(window));
        Type(window, "x");
        Assert.Null(Completions(window));

        // Tab opens it again, where it would be.
        Press(window, PhysicalKey.Backspace);
        Press(window, PhysicalKey.Escape);
        Assert.Null(Completions(window));
        Press(window, PhysicalKey.Tab);
        Assert.Equal(["Mara"], Completions(window));
        Assert.Equal(3, FocusedEntry(window));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ABraceInAnEmptyEntryCanBeFinishedInThePanel() => Run(window => {
        TextBox box = Enter(window, 2);
        box.Text = "";
        Type(window, "{");
        Click(InPanel<Button>(window, b => b.Content as string == "Edit")[0]);
        InPanel<ComboBox>(window, list => !list.IsEditable).Single().SelectedIndex = 1;
        Assert.Equal("{bell}", box.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ABraceAtTheStartOfADialogPutsASoundBeforeIt() => Run(window => {
        Enter(window, 2);
        Type(window, "{door}");
        Assert.Equal(["{door}", "Tom: Me."], EntryBoxes(window).Skip(2).Select(b => b.Text));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ASoundInsideADialogIsAMistake() => Run(window => {
        Enter(window, 0, 24);
        Type(window, " {door}");
        Assert.Equal("Mara: [sad] Who's there? {door} Hello?", EntryBoxes(window)[0].Text);
        Assert.Equal(3, EntryBoxes(window).Length);
        Assert.Contains(window.FindControl<ItemsControl>("ProblemsList").Items
                              .Cast<DocumentProblem>(),
                        problem => problem.Message.Contains("on a line of its own"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task BackspaceDoesntJoinASoundToADialog() => Run(window => {
        Enter(window, 2);
        Press(window, PhysicalKey.Backspace);
        Assert.Equal(3, EntryBoxes(window).Length);
        Assert.True(EntryBoxes(window)[1].IsFocused);
        return Task.CompletedTask;
    });

    [Fact]
    public Task AddsEntriesAfterTheCurrentOne() => Run(window => {
        Enter(window, 0);
        ClickMenu(window, "_Dialog");
        Assert.Equal("Mara: ", window.Document.Entries[1].Text);
        Assert.Equal(4, window.Document.Entries.Count);
        Assert.True(EntryBoxes(window)[1].IsFocused);
        Type(window, "Hi.");
        Assert.Equal("Mara: Hi.", window.Document.Entries[1].Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task EditMenuUsesTheLastTextBox() => Run(window => {
        TextBox words = Enter(window, 2);
        words.CaretIndex = 5;
        window.KeyTextInput("Yes. ");
        Assert.Equal("Tom: Yes. Me.", words.Text);
        window.GetVisualDescendants().OfType<Button>().First().Focus();
        ClickMenu(window, "_Undo: Add “Yes.” to Tom's dialog “Yes. Me.”");
        Assert.Equal("Tom: Me.", words.Text);
        ClickMenu(window, "Select _All");
        Assert.Equal("Tom: Me.", words.SelectedText);
        return Task.CompletedTask;
    });

    static void PressControl(TopLevel window, PhysicalKey key,
                             RawInputModifiers more = RawInputModifiers.None) {
        window.KeyPressQwerty(key, RawInputModifiers.Control | more);
        window.KeyReleaseQwerty(key, RawInputModifiers.Control | more);
        Dispatcher.UIThread.RunJobs();
    }

    static T InFindBar<T>(MainWindow window, string name) where T: Control {
        return window.FindControl<FindBar>("FindBar").FindControl<T>(name);
    }

    static string FindCount(MainWindow window) {
        Dispatcher.UIThread.RunJobs();
        return InFindBar<TextBlock>(window, "CountText").Text;
    }

    [Fact]
    public Task FindGoesFromMatchToMatch() => Run(window => {
        var bar = window.FindControl<FindBar>("FindBar");
        Enter(window, 0);
        PressControl(window, PhysicalKey.F);
        Assert.True(bar.IsVisible);
        Assert.False(InFindBar<Button>(window, "ReplaceButton").IsEffectivelyVisible);
        var find = InFindBar<TextBox>(window, "FindBox");
        Assert.True(find.IsFocused);

        InFindBar<ComboBox>(window, "ScopeBox").SelectedIndex = (int)SearchScope.Everywhere;

        // More of a word stays at the same match, and so does less of it after a mistake.
        TextBox first = EntryBoxes(window)[0], last = EntryBoxes(window)[2];
        Type(window, "m");
        Assert.Equal("M", first.SelectedText);
        Type(window, "e");
        Assert.Equal("Me", last.SelectedText);
        Assert.Equal("", first.SelectedText);
        Assert.Equal("1 of 1", FindCount(window));
        Type(window, "x");
        Assert.Equal("No matches", FindCount(window));
        Assert.Equal("", last.SelectedText);
        Press(window, PhysicalKey.Backspace);
        Assert.Equal("Me", last.SelectedText);
        Assert.True(find.IsFocused);

        // After the last entry it goes on from the title, and back.
        find.Text = "o";
        TextBox title = window.FindControl<TextBox>("TitleBox");
        Assert.Equal("1 of 10", FindCount(window));
        Assert.Equal("o", title.SelectedText);
        Press(window, PhysicalKey.Enter);
        Assert.Equal("2 of 10", FindCount(window));
        Assert.Equal("", title.SelectedText);
        foreach(string count in new[] { "1 of 10", "10 of 10" }) {
            window.KeyPressQwerty(PhysicalKey.F3, RawInputModifiers.Shift);
            Assert.Equal(count, FindCount(window));
        }
        Assert.Equal((1, 2), (last.SelectionStart, last.SelectionEnd)); // in Tom's name

        // Escape leaves the cursor at the match, and F3 goes on from there without the bar.
        Press(window, PhysicalKey.Escape);
        Assert.False(bar.IsVisible);
        Assert.True(last.IsFocused);
        Assert.Equal("o", last.SelectedText);
        Press(window, PhysicalKey.F3);
        Assert.True(title.IsFocused);
        Assert.Equal("o", title.SelectedText);
        return Task.CompletedTask;
    });

    [Fact]
    public Task FindStartsWithWhatIsSelected() => Run(async window => {
        TextBox box = Enter(window, 0);
        box.SelectionStart = 12;
        box.SelectionEnd = 17;
        PressControl(window, PhysicalKey.F);
        Assert.Equal("Who's", InFindBar<TextBox>(window, "FindBox").Text);
        Assert.Equal("Who's", box.SelectedText);
        Assert.Equal("1 of 1", FindCount(window));

        // Somewhere else, the match is over.
        Enter(window, 2);
        Assert.Equal("", box.SelectedText);
        Assert.Equal("1 match", FindCount(window));

        // It starts with only the dialog, and keeps what is chosen, for other scripts too.
        InFindBar<TextBox>(window, "FindBox").Text = "mara";
        Assert.Equal("No matches", FindCount(window));
        InFindBar<ComboBox>(window, "ScopeBox").SelectedIndex = (int)SearchScope.Everywhere;
        Assert.Equal("1 of 2", FindCount(window));
        PressControl(window, PhysicalKey.F);
        Press(window, PhysicalKey.Escape);
        Assert.True(await window.OpenFileAsync(ScriptPath));
        PressControl(window, PhysicalKey.F);
        Assert.Equal("2 matches", FindCount(window));

        // A selection can go over the end of a line.
        box = EntryBoxes(window)[2];
        box.Text = "Tom: It's\nme.";
        Enter(box);
        box.SelectionStart = 5;
        box.SelectionEnd = 12;
        PressControl(window, PhysicalKey.F);
        Assert.Equal("It's me", InFindBar<TextBox>(window, "FindBox").Text);
        Assert.Equal("It's\nme", box.SelectedText);
    });

    // The number of a heading is over its text, and would hide the match.
    [Fact]
    public Task FindShowsAMatchInANumberedHeading() => Run(window => {
        window.Document.Entries.Add(new ScriptEntry(window.Document, "## Part #: the storm"));
        Dispatcher.UIThread.RunJobs();
        TextBlock[] Numbers() => Find<TextBlock>(window, t => t.Classes.Contains("numbered"));
        Assert.Single(Numbers());
        PressControl(window, PhysicalKey.F);
        InFindBar<ComboBox>(window, "ScopeBox").SelectedIndex = (int)SearchScope.Script;
        InFindBar<TextBox>(window, "FindBox").Focus();
        Type(window, "storm");
        Assert.Equal("storm", EntryBoxes(window)[^1].SelectedText);
        Assert.Empty(Numbers());
        Type(window, "s");
        Assert.Single(Numbers());
        return Task.CompletedTask;
    });

    [Fact]
    public Task ReplacesMatchesOneByOneOrAllAtOnce() => Run(window => {
        string before = Text(window);
        Enter(window, 0);
        PressControl(window, PhysicalKey.R);
        Type(window, "e");
        TextBox replace = InFindBar<TextBox>(window, "ReplaceBox");
        replace.Focus();
        Type(window, "ee");
        Assert.Equal("1 of 4", FindCount(window)); // there? Hello? Me.
        // Two of them are in one word, and what was put there isn't found again.
        Press(window, PhysicalKey.Enter);
        Press(window, PhysicalKey.Enter);
        TextBox box = EntryBoxes(window)[0];
        Assert.Equal("Mara: [sad] Who's theeree? Hello?", box.Text);
        Assert.Equal((28, 29), (box.SelectionStart, box.SelectionEnd));
        Assert.True(replace.IsFocused);

        // The keys undo the script and not the box, and the cursor stays.
        PressControl(window, PhysicalKey.Z);
        PressControl(window, PhysicalKey.Z);
        Assert.Equal(before, Text(window));
        Assert.True(replace.IsFocused);

        Click(InFindBar<Button>(window, "ReplaceAllButton"));
        Assert.Equal(["Mara: [sad] Who's theeree? Heello?", "{bell; under}", "Tom: Mee."],
                     EntryBoxes(window).Select(b => b.Text));
        Assert.Equal("Replaced 4 matches.", window.FindControl<TextBlock>("Status").Text);
        PressControl(window, PhysicalKey.Z);
        Assert.Equal(before, Text(window));
        Assert.Equal("Undone: Replace “e” with “ee”",
                     window.FindControl<TextBlock>("Status").Text);
        return Task.CompletedTask;
    });

    // Playback would take the cursor out of the bar when it got to the next entry.
    [Fact]
    public Task FindPausesTheScript() => Run(window => {
        Generate(window);
        WaitForMix(window);
        Click(Transport(window)[0]);
        Assert.True(window.IsMixPlaying);
        PressControl(window, PhysicalKey.F);
        Assert.False(window.IsMixPlaying);
        return Task.CompletedTask;
    });

    [Fact]
    public Task FindGoesToAnEntryThatHasNoRowYet() => Run(async window => {
        string longer = Script + string.Concat(Enumerable.Repeat("\nTom: Me.\n", 400)) +
                        "\nTom: Zebra.\n";
        string file = Path.Combine(folder, "long.s2a");
        File.WriteAllText(file, longer.ReplaceLineEndings("\n"));
        Assert.True(await window.OpenFileAsync(file));
        ScriptEntry zebra = window.Document.Entries[^1];
        Assert.Null(window.RowOf(zebra));
        window.KeyPressQwerty(PhysicalKey.F, RawInputModifiers.Control);
        window.KeyTextInput("zebra");
        Dispatcher.UIThread.RunJobs();
        TextBox box = window.RowOf(zebra).GetVisualDescendants().OfType<TextBox>().First();
        Assert.Equal("Zebra", box.SelectedText);
        Assert.True(InFindBar<TextBox>(window, "FindBox").IsFocused);
    });

    static ListBox StepList(HistoryWindow history) => history.FindControl<ListBox>("StepList");

    static string[] Steps(HistoryWindow history) {
        Dispatcher.UIThread.RunJobs();
        return StepList(history).Items.Cast<HistoryStep>().Select(s => s.Description).ToArray();
    }

    static HistoryWindow OpenHistory(MainWindow window) {
        PressControl(window, PhysicalKey.H);
        return window.OwnedWindows.OfType<HistoryWindow>().Single();
    }

    [Fact]
    public Task TheKeysUndoAndRedoEveryKindOfChange() => Run(window => {
        var texts = new List<string> { Text(window) };
        void Did() {
            Dispatcher.UIThread.RunJobs();
            Assert.NotEqual(texts[^1], Text(window));
            texts.Add(Text(window));
        }

        TextBox box = Enter(window, 0, 31);
        Type(window, " No?");
        Did();
        InPanel<ComboBox>(window, list => list.IsEditable)[3].SelectedItem = "50";
        Did();
        InPanel<ComboBox>(window, list => list.IsEditable)[3].SelectedItem = "75";
        Did();
        InPanel<ComboBox>(window, list => !list.IsEditable)[0].SelectedIndex = 1;
        Did();
        Click(InPanel<Button>(window, b => b.Content as string == "↓ Move down")[0]);
        Did();
        Click(InPanel<Button>(window, b => b.Content as string == "✕ Delete")[0]);
        Did();
        ClickMenu(window, "S_ound");
        Did();
        TextBox name = InPanel<TextBox>(window, b => b.Name == "NameBox")[0];
        name.Focus();
        name.CaretIndex = name.Text.Length;
        Type(window, "23");
        Did();
        window.FindControl<TextBox>("TitleBox").Focus();
        Type(window, "x");
        Did();

        // The controls must not change anything by themselves, or there would be nothing to redo.
        for(int times = 0; times < 2; times++) {
            foreach(string text in Enumerable.Reverse(texts).Skip(1)) {
                PressControl(window, PhysicalKey.Z);
                Assert.Equal(text, Text(window));
            }
            PressControl(window, PhysicalKey.Z);
            Assert.False(window.FindControl<MenuItem>("UndoItem").IsEnabled);
            foreach(string text in texts.Skip(1)) {
                if(times == 0) PressControl(window, PhysicalKey.Y);
                if(times == 1) PressControl(window, PhysicalKey.Z, RawInputModifiers.Shift);
                Assert.Equal(text, Text(window));
            }
            Assert.False(window.FindControl<MenuItem>("RedoItem").IsEnabled);
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task UndoGoesToWhatItChanged() => Run(window => {
        Enter(window, 2, 8);
        Type(window, " Hello.");
        Enter(window, 0, 3);
        PressControl(window, PhysicalKey.Z);
        TextBox box = EntryBoxes(window)[2];
        Assert.True(box.IsFocused);
        Assert.Equal(8, box.CaretIndex);
        Assert.Equal("Undone: Add “Hello.” to Tom's dialog “Me. Hello.”",
                     window.FindControl<TextBlock>("Status").Text);

        // In the panel, the focus stays there, and typing goes on.
        TextBox mood = InPanel<TextBox>(window, b => b.Name == "MoodBox")[0];
        mood.Focus();
        Type(window, "sad");
        Assert.Equal("Tom: [sad] Me.", box.Text);
        PressControl(window, PhysicalKey.Z);
        Assert.Equal("Tom: Me.", box.Text);
        Assert.True(mood.IsFocused);
        Type(window, "awe");
        Assert.Equal("Tom: [awe] Me.", box.Text);

        // The list has the character again after it was taken out and put back.
        Enter(window, 2, 0).Text = "Grandma: Me.";
        Enter(window, 0);
        Assert.Equal(3, window.Document.Voices.Count);
        PressControl(window, PhysicalKey.Z);
        Assert.Equal(2, window.Document.Voices.Count);
        PressControl(window, PhysicalKey.Y);
        Assert.Equal("Grandma", ((VoiceEntry)InPanel<ComboBox>(window)[0].SelectedItem).Name);
        return Task.CompletedTask;
    });

    [Fact]
    public Task NewLinesCanBeUndone() => Run(window => {
        string before = Text(window);
        Enter(window, 0, 31);
        Press(window, PhysicalKey.Enter);
        Press(window, PhysicalKey.Enter);
        Assert.Equal(4, EntryBoxes(window).Length);
        Type(window, "Tom: Hi.");
        // Leaving it must not add a step.
        Enter(window, 0);
        HistoryWindow history = OpenHistory(window);
        Assert.Equal(["Opened a.s2a",
                      "Add a new line to Mara's dialog “Who's there? Hello?”",
                      "Start a new entry", "Add Tom's dialog “Hi.”"], Steps(history));
        history.Close();
        for(int i = 0; i < 3; i++) PressControl(window, PhysicalKey.Z);
        Assert.Equal(before, Text(window));
        for(int i = 0; i < 3; i++) PressControl(window, PhysicalKey.Y);
        Assert.Equal(["Mara: [sad] Who's there? Hello?", "Tom: Hi.", "{bell; under}", "Tom: Me."],
                     EntryBoxes(window).Select(box => box.Text));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheHistoryGoesToTheStepThatIsClicked() => Run(async window => {
        HistoryWindow history = OpenHistory(window);
        Assert.Equal(["Opened a.s2a"], Steps(history));
        Assert.Same(history, OpenHistory(window));

        // It follows what is done in the main window.
        string before = Text(window);
        Enter(window, 0);
        InPanel<ComboBox>(window, list => list.IsEditable)[3].SelectedItem = "50";
        Dispatcher.UIThread.RunJobs();
        InPanel<ComboBox>(window, list => list.IsEditable)[3].SelectedItem = "75";
        Click(InPanel<Button>(window, b => b.Content as string == "↓ Move down")[0]);
        string after = Text(window);
        const string Dialog = "Mara's dialog “Who's there? Hello?”";
        Assert.Equal(["Opened a.s2a", $"Set volume to 50% for {Dialog}",
                      $"Change volume from 50% to 75% for {Dialog}", $"Move {Dialog} down"],
                     Steps(history));
        Assert.Equal(3, StepList(history).SelectedIndex);

        void ClickStep(int index) {
            Control item = StepList(history).ContainerFromIndex(index);
            Point middle = item.TranslatePoint(new Point(20, 8), history).Value;
            history.MouseDown(middle, MouseButton.Left);
            history.MouseUp(middle, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }
        ClickStep(1);
        Assert.Equal("50", window.Document.Entries[0].Volume);
        Assert.Equal(4, Steps(history).Length);
        Assert.Equal([1.0, 1.0, 0.45, 0.45],
                     Find<StackPanel>(StepList(history), panel =>
                         panel.Children is [TextBlock, ..] && panel.DataContext is HistoryStep)
                         .Select(panel => panel.Opacity));
        ClickStep(0);
        Assert.Equal(before, Text(window));
        Assert.False(history.FindControl<Button>("UndoButton").IsEnabled);
        ClickStep(3);
        Assert.Equal(after, Text(window));

        Click(history.FindControl<Button>("UndoButton"));
        Assert.Equal(2, StepList(history).SelectedIndex);
        PressControl(history, PhysicalKey.Z);
        Assert.Equal(1, StepList(history).SelectedIndex);
        PressControl(history, PhysicalKey.Y);
        Assert.Equal(2, StepList(history).SelectedIndex);

        // It does nothing while a dialog is open, which may be about the script.
        ClickMenu(window, "_About script2audio");
        ClickStep(0);
        Assert.Equal(2, StepList(history).SelectedIndex);
        window.OwnedWindows.OfType<AboutWindow>().Single().Close();

        // Another script has a history of its own.
        Assert.True(await window.OpenFileAsync(ScriptPath));
        Assert.Equal(["Opened a.s2a"], Steps(history));

        history.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Empty(window.OwnedWindows);
    });

    // The items of the Checkpoints menu: the two that are always there, and then the checkpoints.
    static MenuItem[] CheckpointItems(MainWindow window) {
        Dispatcher.UIThread.RunJobs();
        return window.FindControl<MenuItem>("CheckpointsItem").Items.OfType<MenuItem>().ToArray();
    }

    static string[] CheckpointNames(MainWindow window) {
        return CheckpointItems(window).Skip(2).Select(item => (string)item.Header).ToArray();
    }

    static void ClickItem(MenuItem item) {
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    static void AddCheckpoint(MainWindow window, string name) {
        ClickItem(CheckpointItems(window)[0]);
        var dialog = window.OwnedWindows.OfType<AddCheckpointWindow>().Single();
        dialog.FindControl<TextBox>("NameBox").Text = name;
        Dispatcher.UIThread.RunJobs();
        Click(dialog.FindControl<Button>("AddButton"));
    }

    static void SetTitle(MainWindow window, string title) {
        window.Document.Title = title;
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task CheckpointsAreInTheMenuAndTheHistory() => Run(window => {
        Assert.Empty(CheckpointNames(window));
        Assert.False(CheckpointItems(window)[1].IsEnabled);
        Assert.False(window.FindControl<Separator>("CheckpointsSeparator").IsVisible);

        SetTitle(window, "One");
        AddCheckpoint(window, "first_draft");
        SetTitle(window, "Two");
        SetTitle(window, "Three");
        AddCheckpoint(window, "Third");
        // This is earlier in the history, though it is added later.
        PressControl(window, PhysicalKey.Z);
        AddCheckpoint(window, " Second ");
        Assert.Equal(["first__draft", "Second", "Third"], CheckpointNames(window));
        Assert.True(window.FindControl<Separator>("CheckpointsSeparator").IsVisible);

        ClickItem(CheckpointItems(window)[2]);
        Assert.Equal("One", window.Document.Title);
        Assert.Equal("At the checkpoint “first_draft”",
                     window.FindControl<TextBlock>("Status").Text);
        ClickItem(CheckpointItems(window)[4]);
        Assert.Equal("Three", window.Document.Title);

        HistoryWindow history = OpenHistory(window);
        TextBlock[] shown = Find<TextBlock>(history, text => text.Classes.Contains("checkpoint"));
        Assert.Equal(["⚑ first_draft", "⚑ Second", "⚑ Third"], shown.Select(text => text.Text));
        Point middle = shown[1].TranslatePoint(new Point(10, 5), history).Value;
        history.MouseDown(middle, MouseButton.Left);
        history.MouseUp(middle, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Two", window.Document.Title);

        // Doing something else takes away what was after it.
        SetTitle(window, "Other");
        Assert.Equal(["first__draft", "Second"], CheckpointNames(window));
        Assert.Equal(["⚑ first_draft", "⚑ Second"],
                     Find<TextBlock>(history, text => text.Classes.Contains("checkpoint"))
                         .Select(text => text.Text));
        history.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task ACheckpointNeedsANameOfItsOwn() => Run(window => {
        ClickItem(CheckpointItems(window)[0]);
        var dialog = window.OwnedWindows.OfType<AddCheckpointWindow>().Single();
        var name = dialog.FindControl<TextBox>("NameBox");
        var add = dialog.FindControl<Button>("AddButton");
        Assert.True(name.IsFocused);
        Assert.Equal("Checkpoint 1", name.SelectedText);
        dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Checkpoint 1"], CheckpointNames(window));

        ClickItem(CheckpointItems(window)[0]);
        dialog = window.OwnedWindows.OfType<AddCheckpointWindow>().Single();
        name = dialog.FindControl<TextBox>("NameBox");
        add = dialog.FindControl<Button>("AddButton");
        var taken = dialog.FindControl<TextBlock>("TakenText");
        Assert.Equal("Checkpoint 2", name.Text);
        Assert.Equal(0, taken.Opacity);
        name.Text = "checkpoint 1";
        Dispatcher.UIThread.RunJobs();
        Assert.False(add.IsEnabled);
        Assert.Equal(1, taken.Opacity);
        name.Text = " ";
        Dispatcher.UIThread.RunJobs();
        Assert.False(add.IsEnabled);
        Assert.Equal(0, taken.Opacity);
        dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Checkpoint 1"], CheckpointNames(window));
        return Task.CompletedTask;
    });

    // The chapters, sections and bookmarks in the Navigate menu.
    static MenuItem[] BookmarkItems(MainWindow window) {
        Dispatcher.UIThread.RunJobs();
        return window.FindControl<MenuItem>("NavigateMenu").Items
                     .SkipWhile(item => item is not Separator { Name: "OutlineSeparator" })
                     .OfType<MenuItem>().ToArray();
    }

    static string[] BookmarkNames(MainWindow window) {
        return BookmarkItems(window).Select(item => (string)item.Header).ToArray();
    }

    // Uses the check box in the panel for the entry that is there.
    static void SetBookmark(MainWindow window, bool isMarked) {
        InPanel<CheckBox>(window, b => b.Name == "BookmarkBox")[0].IsChecked = isMarked;
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task BookmarksAreInTheNavigateMenu() => Run(window => {
        object[] Marked() => Ribbons(window).Select(ribbon => ribbon.DataContext).ToArray();
        var separator = window.FindControl<Separator>("OutlineSeparator");
        Assert.False(separator.IsVisible);
        Assert.Empty(Marked());

        // One is typed, and the other is from the panel.
        Enter(window, 2, 5);
        Type(window, "[#mark] ");
        Assert.True(InPanel<CheckBox>(window, b => b.Name == "BookmarkBox")[0].IsChecked);
        Enter(window, 0);
        SetBookmark(window, true);
        Assert.Equal("Mara: [sad; #mark] Who's there? Hello?", EntryBoxes(window)[0].Text);
        Assert.True(separator.IsVisible);
        Assert.Equal(["Mara: Who's there? Hello?", "Tom: Me."], BookmarkNames(window));
        Assert.Equal([window.Document.Entries[0], window.Document.Entries[2]], Marked());

        Enter(window, 2);
        Click(InPanel<Button>(window, b => b.Content as string == "↑ Move up")[0]);
        Click(InPanel<Button>(window, b => b.Content as string == "↑ Move up")[0]);
        Assert.Equal(["Tom: Me.", "Mara: Who's there? Hello?"], BookmarkNames(window));

        SetBookmark(window, false);
        Assert.Equal("Tom: Me.", EntryBoxes(window)[0].Text);
        Assert.Equal(["Mara: Who's there? Hello?"], BookmarkNames(window));
        PressControl(window, PhysicalKey.Z);
        Assert.Equal(2, BookmarkNames(window).Length);
        foreach(ScriptEntry entry in window.Document.Entries) entry.IsMarked = false;
        Assert.Empty(BookmarkNames(window));
        Assert.False(separator.IsVisible);
        return Task.CompletedTask;
    });

    static Panel[] Ribbons(MainWindow window) {
        return Find<Panel>(window, panel => panel.Classes.Contains("bookmark") &&
                                            panel.Children[0].IsEffectivelyVisible);
    }

    static void ClickAt(MainWindow window, Control control, Point place) {
        place = control.TranslatePoint(place, window).Value;
        window.MouseDown(place, MouseButton.Left);
        window.MouseUp(place, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task ClickingTheMarginAddsABookmark() => Run(window => {
        Panel[] Margins() => Find<Panel>(window, panel => panel.Classes.Contains("bookmark"));
        Assert.Empty(Ribbons(window));
        Assert.Equal(window.Document.Entries, Margins().Select(margin => margin.DataContext));
        Assert.All(Margins(), margin => Assert.Null(ToolTip.GetTip(margin)));

        TextBox box = Enter(window, 2, "Tom: Me".Length);
        ClickAt(window, Margins()[2], new Point(6, 5));
        Assert.Equal("Tom: [#mark] Me.", box.Text);
        Assert.True(box.IsFocused);
        Assert.Equal("Tom: [#mark] Me".Length, box.CaretIndex);
        ClickAt(window, Margins()[0], new Point(6, 5));
        Assert.Equal("Mara: [sad; #mark] Who's there? Hello?", EntryBoxes(window)[0].Text);
        Assert.True(box.IsFocused);
        Assert.Equal(2, Ribbons(window).Length);
        Assert.NotNull(ToolTip.GetTip(Ribbons(window)[0]));

        // Clicking the text beside it does nothing but go there.
        ClickAt(window, Margins()[1], new Point(-40, 20));
        Assert.True(EntryBoxes(window)[1].IsFocused);
        Assert.Equal(2, Ribbons(window).Length);

        // Text without a name has no place for one.
        window.Document.Entries[1].Text = "Nobody says this.";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, Margins().Length);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ClickingTheNoteAddsABookmark() => Run(window => {
        Enter(window, 0);
        Click(PlayButton(window));
        player.Finish();
        TextBlock note = Find<TextBlock>(window, text => text.Classes.Contains("mark"))[0];
        ClickAt(window, note, new Point(note.Bounds.Width / 2 - 2, note.Bounds.Height / 2));
        Assert.Single(Ribbons(window));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ABookmarkCanHaveAName() => Run(window => {
        TextBox[] Names() => InPanel<TextBox>(window, box => box.Name == "BookmarkNameBox");
        Enter(window, 0);
        Assert.Empty(Names());
        SetBookmark(window, true);
        TextBox name = Assert.Single(Names());
        Assert.Equal("custom name", name.PlaceholderText);
        Assert.Equal(["Mara: Who's there? Hello?"], BookmarkNames(window));

        name.Focus();
        Type(window, "The end; or not");
        Assert.Equal("The end; or not", name.Text);
        Assert.Equal("Mara: [sad; #mark The end; or not] Who's there? Hello?",
                     EntryBoxes(window)[0].Text);
        Assert.Equal(["The end; or not"], BookmarkNames(window));
        SetBookmark(window, false);
        Assert.Empty(Names());
        Assert.Equal("Mara: [sad] Who's there? Hello?", EntryBoxes(window)[0].Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ClickingTheRibbonRemovesABookmark() => Run(window => {
        void ClickRibbon(int index) {
            ClickAt(window, Ribbons(window)[index], new Point(6, 20));
        }
        Enter(window, 0);
        SetBookmark(window, true);
        Enter(window, 2);
        SetBookmark(window, true);
        TextBox box = Enter(window, 2, "Tom: [#mark] Me".Length);

        // The cursor stays where it is, whether or not it is in that entry.
        ClickRibbon(0);
        Assert.Equal("Mara: [sad] Who's there? Hello?", EntryBoxes(window)[0].Text);
        Assert.True(box.IsFocused);
        Assert.Equal("Tom: [#mark] Me".Length, box.CaretIndex);
        ClickRibbon(0);
        Assert.Equal("Tom: Me.", box.Text);
        Assert.True(box.IsFocused);
        Assert.Equal("Tom: Me".Length, box.CaretIndex);
        Assert.Empty(Ribbons(window));
        PressControl(window, PhysicalKey.Z);
        Assert.Equal("Tom: [#mark] Me.", box.Text);
        return Task.CompletedTask;
    });

    static ListBox Pane(MainWindow window) {
        Dispatcher.UIThread.RunJobs();
        return window.FindControl<ListBox>("OutlineList");
    }

    static string[] PaneNames(MainWindow window) {
        return Pane(window).Items.Cast<OutlineItem>()
                           .Select(item => new string('-', item.Depth) + item.Name).ToArray();
    }

    static string PaneItem(MainWindow window) {
        return ((OutlineItem)Pane(window).SelectedItem)?.Name;
    }

    [Fact]
    public Task ChaptersAndSectionsAreInTheMenuAndThePane() => Run(window => {
        Assert.False(window.IsNavigationOpen);
        Assert.False(Pane(window).IsEffectivelyVisible);
        window.KeyPressQwerty(PhysicalKey.O, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.True(Pane(window).IsEffectivelyVisible);
        Assert.True(window.FindControl<MenuItem>("NavigationItem").IsChecked);
        var hint = window.FindControl<TextBlock>("NavigationHint");
        Assert.True(hint.IsVisible);
        Assert.Equal(["The Visitor"], PaneNames(window));

        // The title of a new one is there to be typed over.
        Enter(window, 0);
        ClickMenu(window, "C_hapter");
        Type(window, "The Storm: 1");
        Assert.Equal("## The Storm: 1", window.Document.Entries[1].Text);
        Enter(window, 2);
        SetBookmark(window, true);
        ClickMenu(window, "S_ection");
        Assert.Equal(["The Visitor", "The Storm: 1", "-bell", "-Section 1.1"], PaneNames(window));
        Assert.Equal(["The Storm: 1", "    bell", "    Section 1.1"], BookmarkNames(window));
        Assert.False(hint.IsVisible);
        // Nothing was taken for a character.
        Assert.Equal(["Mara", "Tom"], window.Document.Voices.Select(voice => voice.Name));

        // It can be changed in the panel, which has nothing else for it.
        Assert.Empty(InPanel<CheckBox>(window, b => b.Name == "BookmarkBox"));
        InPanel<TextBox>(window, box => box.Name == "DivisionTitleBox")[0].Text = "Dawn";
        Click(InPanel<RadioButton>(window, b => b.Content as string == "Chapter")[0]);
        Assert.Equal("## Dawn", window.Document.Entries[3].Text);
        Assert.Equal(["The Visitor", "The Storm: 1", "-bell", "Dawn"], PaneNames(window));

        window.Document.Title = "";
        window.Document.Entries.RemoveAt(1);
        Assert.Equal(["Title", "bell", "Dawn"], PaneNames(window));
        return Task.CompletedTask;
    });

    static string[] Texts(MainWindow window) {
        return window.Document.Entries.Select(entry => entry.Text).ToArray();
    }

    // Wherever a line starts with the signs, they make an entry of their own.
    [Theory]
    [InlineData(0, 0, "## Dawn", "## Dawn|Mara: [sad] Who's there? Hello?|{bell; under}|Tom: Me.")]
    [InlineData(1, 0, "### Dawn", "Mara: [sad] Who's there? Hello?|### Dawn|{bell; under}|Tom: Me.")]
    [InlineData(2, 8, "\n## Dawn", "Mara: [sad] Who's there? Hello?|{bell; under}|Tom: Me.|## Dawn")]
    [InlineData(0, 24, "\n## Dawn", "Mara: [sad] Who's there?|## Dawn|Mara: Hello?|{bell; under}|" +
                                   "Tom: Me.")]
    [InlineData(2, 8, "\n\nTom: ## Dawn",
                "Mara: [sad] Who's there? Hello?|{bell; under}|Tom: Me.|## Dawn")]
    [InlineData(2, 8, " Say # 1", "Mara: [sad] Who's there? Hello?|{bell; under}|Tom: Me. Say # 1")]
    public Task AHeadingCanBeTypedAnywhere(int index, int position, string typed,
                                           string expected) => Run(window => {
        Enter(window, index, position);
        foreach(char letter in typed) {
            if(letter == '\n') Press(window, PhysicalKey.Enter); else Type(window, $"{letter}");
        }
        Assert.Equal(expected.Split('|'), Texts(window));
        Assert.Equal(["Mara", "Tom"], window.Document.Voices.Select(voice => voice.Name));
        for(int i = 0; i < 50 && Texts(window)[0] != "Mara: [sad] Who's there? Hello?"; i++) {
            ClickItem(window.FindControl<MenuItem>("UndoItem"));
        }
        Assert.Equal("Mara: [sad] Who's there? Hello?", Texts(window)[0]);
        return Task.CompletedTask;
    });

    [Fact]
    public Task AChapterCanGoAnywhere() => Run(window => {
        Enter(window, 0, 5);
        ClickMenu(window, "C_hapter");
        Assert.Equal("## Chapter #", Texts(window)[1]);
        Click(Find<Button>(window, button => button.Content as string == "Add chapter")[0]);
        Type(window, "The End");
        Assert.Equal("## The End", Texts(window)[^1]);

        Enter(window, 0);
        Click(Find<Button>(window, button => button.Content as string == "Add section")[0]);
        Assert.Equal("### Section #", Texts(window)[^1]);

        // From the heading of the script, it goes at the start, and from above that at the end.
        window.FindControl<Border>("ScriptSection").Focus();
        Dispatcher.UIThread.RunJobs();
        ClickMenu(window, "S_ection");
        Assert.Equal("### Section #", Texts(window)[0]);
        LineBoxes<VoiceEntry>(window)[0].Focus();
        Dispatcher.UIThread.RunJobs();
        ClickMenu(window, "_Pause");
        Assert.Equal("{pause 1}", Texts(window)[^1]);

        // An empty entry becomes the heading, from the menu or the list.
        Enter(window, 0);
        Press(window, PhysicalKey.End);
        Press(window, PhysicalKey.Enter);
        Type(window, "chap");
        Press(window, PhysicalKey.Enter);
        Assert.Equal(["### Section #", "## Chapter #", "Mara: [sad] Who's there? Hello?"],
                     Texts(window)[..3]);
        Enter(window, 1);
        Press(window, PhysicalKey.End);
        Press(window, PhysicalKey.Enter);
        Type(window, "sec");
        Assert.Equal(["section"], Completions(window));
        Press(window, PhysicalKey.Enter);
        Type(window, "Dusk");
        Assert.Equal(["## Chapter #", "### Dusk"], Texts(window)[1..3]);
        return Task.CompletedTask;
    });

    // The number is drawn over the text, until the cursor is in it.
    [Fact]
    public Task AHeadingShowsItsNumber() => Run(window => {
        string Shown(int index) {
            Dispatcher.UIThread.RunJobs();
            return EntryBoxes(window)[index].FindAncestorOfType<ContentPresenter>()
                .GetVisualDescendants().OfType<TextBlock>()
                .SingleOrDefault(text => text.Classes.Contains("numbered") &&
                                         text.IsEffectivelyVisible)?.Text;
        }
        window.Document.Entries.Insert(0, new ScriptEntry(window.Document, "## Chapter #"));
        window.Document.Entries.Insert(2, new ScriptEntry(window.Document, "### Part #: b"));
        Assert.Equal("## Chapter 1", Shown(0));
        Assert.Equal("### Part 1.1: b", Shown(2));
        Assert.Null(Shown(1));
        Enter(window, 2);
        Assert.Null(Shown(2));
        Assert.Equal("### Part #: b", EntryBoxes(window)[2].Text);
        Enter(window, 1);
        window.Document.Entries.Insert(0, new ScriptEntry(window.Document, "## Start"));
        Assert.Equal("### Part 2.1: b", Shown(3));
        Assert.Null(Shown(0));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheTitleCanHaveASign() => Run(window => {
        SetTitle(window, "# The Guest");
        window.IsNavigationOpen = true;
        Assert.Equal(["The Guest"], PaneNames(window));
        Assert.Equal("# The Guest", window.FindControl<TextBox>("TitleBox").Text);
        Assert.Empty(ScriptDocumentChecker.Check(window.Document, null));
        return Task.CompletedTask;
    });

    [Fact]
    public Task EnterEndsAHeading() => Run(window => {
        Click(Find<Button>(window, button => button.Content as string == "Add chapter")[0]);
        Type(window, "Dawn");
        Press(window, PhysicalKey.Enter);
        Type(window, "Tom: Hi.");
        Assert.Equal(["## Dawn", "Tom: Hi."],
                     window.Document.Entries.TakeLast(2).Select(entry => entry.Text));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ThePaneScrollsAndFollows() => Run(async window => {
        string path = WriteLongScript(300);
        File.WriteAllText(path, File.ReadAllText(path)
            .Replace("Tom: This is line 100.", "## One\n\nTom: This is line 100.")
            .Replace("Tom: This is line 200.", "## Two\n\nTom: This is line 200."));
        Assert.True(await window.OpenFileAsync(path));
        window.IsNavigationOpen = true;
        string title = window.Document.Title;
        Assert.Equal([title, "One", "Two"], PaneNames(window));
        Assert.Equal(title, PaneItem(window));

        // Pressing one selects it, without a cursor.
        Enter(window, 5, 3);
        var scroller = window.FindControl<ScrollViewer>("ScriptScroller");
        ClickAt(window, Pane(window).ContainerFromIndex(2), new Point(20, 8));
        ScriptEntry two = window.Document.Entries.Single(entry => entry.Title == "Two");
        TextBox heading = EntryBoxes(window).Single(b => b.DataContext == two);
        Assert.InRange(heading.TranslatePoint(default, scroller).Value.Y, -1, 1);
        Assert.Equal(window.Document.Entries.IndexOf(two), SelectedEntry(window));
        Assert.Same(two, window.FindControl<ContentControl>("EntryPanel").Content);
        Assert.Equal("Two", PaneItem(window));

        scroller.Offset -= new Vector(0, 50);
        Assert.Equal("One", PaneItem(window));
        ClickMenu(window, "_Title");
        Assert.Equal(title, PaneItem(window));
        Assert.Same(TitleRow(window), window.FocusManager.GetFocusedElement());

        // The keys work too.
        Pane(window).ContainerFromIndex(0).Focus();
        Press(window, PhysicalKey.ArrowDown);
        Press(window, PhysicalKey.Enter);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("One", PaneItem(window));
        Assert.True(scroller.Offset.Y > 1000);
    });

    [Fact]
    public async Task ThePaneIsRemembered() {
        var settings = new WindowSettings(Path.Combine(folder, "settings"));
        await Run(window => {
            window.IsNavigationOpen = true;
            window.FindControl<Grid>("Columns").ColumnDefinitions[0].Width = new GridLength(300);
            return Task.CompletedTask;
        }, window => window.WindowSettings = settings);
        Assert.Equal(new NavigationPane(true, 300), settings.Read());
        await Run(window => {
            Assert.Equal(300, window.FindControl<DockPanel>("Navigation").Bounds.Width);
            window.IsNavigationOpen = false;
            Assert.Equal(new NavigationPane(false, 300), settings.Read());
            return Task.CompletedTask;
        }, window => window.WindowSettings = settings);
    }

    [Fact]
    public Task NavigateSelectsAndScrolls() => Run(async window => {
        var sounds = window.FindControl<MenuItem>("ShowSoundsItem");
        Assert.True(sounds.IsVisible);
        string path = WriteLongScript(300);
        File.WriteAllText(path, File.ReadAllText(path).Replace("is line 200.", "[#mark] is."));
        Assert.True(await window.OpenFileAsync(path));
        Assert.False(sounds.IsVisible);
        var scroller = window.FindControl<ScrollViewer>("ScriptScroller");
        double TopOf(Visual control) => control.TranslatePoint(default, scroller).Value.Y;
        void AssertAtTop(Visual control) => Assert.InRange(TopOf(control), -1, 1);

        // This one has no row yet.
        Assert.InRange(CountRows(window), 5, 100);
        MenuItem item = window.FindControl<MenuItem>("NavigateMenu").Items.OfType<MenuItem>()
                              .Last();
        Assert.Equal("Tom: This is.", item.Header);
        ClickItem(item);
        Assert.True(CountRows(window) > 200);
        AssertAtTop(EntryBoxes(window)[200]);
        Assert.Equal(200, SelectedEntry(window));

        Enter(window, 5, 3);
        ClickItem(item);
        AssertAtTop(EntryBoxes(window)[200]);
        Assert.Equal(200, SelectedEntry(window));
        ClickMenu(window, "S_cript");
        AssertAtTop(window.FindControl<Border>("ScriptSection"));
        Assert.True(window.FindControl<Border>("ScriptSection").IsFocused);
        ClickMenu(window, "_Voices");
        AssertAtTop(window.FindControl<Border>("VoicesSection"));
        Assert.Same(window.Document.Voices[0],
                    window.FindControl<ContentControl>("EntryPanel").Content);
        ClickMenu(window, "_Title");
        Assert.Equal(0, scroller.Offset.Y);
        Assert.Same(TitleRow(window), window.FocusManager.GetFocusedElement());

        // With the real menu, the focus goes there, back and then to what was chosen.
        Enter(window, 5, 3);
        ChooseLastPlace(window);
        AssertAtTop(EntryBoxes(window)[200]);
        Assert.Equal(200, SelectedEntry(window));
    });

    // The row of the title, which can be selected without a cursor in the title.
    static Control TitleRow(MainWindow window) {
        return (Control)window.FindControl<TextBox>("TitleBox").Parent;
    }

    // Opens the Navigate menu with the keyboard, and chooses the last item.
    static void ChooseLastPlace(MainWindow window) {
        window.KeyPressQwerty(PhysicalKey.AltLeft, RawInputModifiers.Alt);
        window.KeyPressQwerty(PhysicalKey.N, RawInputModifiers.Alt);
        window.KeyReleaseQwerty(PhysicalKey.N, RawInputModifiers.Alt);
        window.KeyReleaseQwerty(PhysicalKey.AltLeft, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.FindControl<MenuItem>("NavigateMenu").IsSubMenuOpen);
        Press(window, PhysicalKey.ArrowUp);
        Press(window, PhysicalKey.Enter);
        Assert.False(window.FindControl<MenuItem>("NavigateMenu").IsSubMenuOpen);
    }

    [Fact]
    public Task JoiningAndSplittingKeepABookmark() => Run(window => {
        Enter(window, 2, 8);
        Press(window, PhysicalKey.Enter);
        Press(window, PhysicalKey.Enter);
        // Without a name, there is nowhere to put it.
        Assert.False(InPanel<CheckBox>(window, b => b.Name == "BookmarkBox")[0].IsEnabled);
        Type(window, "Tom: [#mark Yes] Yes.");
        Enter(window, 3);
        Press(window, PhysicalKey.Backspace);
        Assert.Equal("Tom: [#mark Yes] Me.\nYes.", EntryBoxes(window)[2].Text);
        Assert.Equal("Tom: [#mark Yes] Me.\n".Length, EntryBoxes(window)[2].CaretIndex);

        Press(window, PhysicalKey.Enter);
        Assert.Equal(["Tom: [#mark Yes] Me.", "Tom: Yes."],
                     EntryBoxes(window).Skip(2).Select(b => b.Text));
        Assert.Equal(["Yes"], BookmarkNames(window));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ABookmarkKeepsTheSpeech() => Run(window => {
        int Generated() => server.Requests.Count(request => request.Url.EndsWith("/tts"));
        Enter(window, 0);
        Click(PlayButton(window));
        Assert.Equal(1, Generated());
        SetBookmark(window, true);
        Assert.StartsWith("Mara: [sad; #mark]", EntryBoxes(window)[0].Text);
        Assert.True(window.IsGenerated);
        player.Finish();
        Click(PlayButton(window));
        Assert.Equal(1, Generated());
        return Task.CompletedTask;
    });

    [Fact]
    public Task DeletesTheCheckpointsThatAreSelected() => Run(window => {
        foreach(string name in new[] { "A", "B", "C" }) {
            SetTitle(window, name);
            AddCheckpoint(window, name);
        }
        ClickItem(CheckpointItems(window)[1]);
        var dialog = window.OwnedWindows.OfType<DeleteCheckpointWindow>().Single();
        var list = dialog.FindControl<ListBox>("CheckpointList");
        var delete = dialog.FindControl<Button>("DeleteButton");
        Assert.Equal(["A", "B", "C"], list.Items.Cast<string>());
        Assert.False(delete.IsEnabled);
        foreach(int index in new[] { 2, 0 }) {
            Control item = list.ContainerFromIndex(index);
            Point middle = item.TranslatePoint(new Point(40, 8), dialog).Value;
            dialog.MouseDown(middle, MouseButton.Left);
            dialog.MouseUp(middle, MouseButton.Left);
        }
        Dispatcher.UIThread.RunJobs();
        Click(delete);
        Assert.Equal(["B"], CheckpointNames(window));
        Assert.Equal("Deleted 2 checkpoints", window.FindControl<TextBlock>("Status").Text);
        // The steps are still there.
        Assert.Equal("C", window.Document.Title);
        PressControl(window, PhysicalKey.Z);
        Assert.Equal("B", window.Document.Title);
        return Task.CompletedTask;
    });

    // An entry can be brought back in two ways, but there must only ever be one of it.
    [Fact]
    public Task RestoreLeavesOutWhatWasUndone() => Run(window => {
        MenuItem restore = window.FindControl<MenuItem>("RestoreItem");
        Enter(window, 0);
        Click(InPanel<Button>(window, b => b.Content as string == "✕ Delete")[0]);
        Assert.True(restore.IsEnabled);
        PressControl(window, PhysicalKey.Z);
        Assert.False(restore.IsEnabled);
        ClickMenu(window, "Restore _Deleted Entry");
        Assert.Equal(3, window.Document.Entries.Count);
        PressControl(window, PhysicalKey.Y);
        Assert.True(restore.IsEnabled);
        ClickMenu(window, "Restore _Deleted Entry");
        Assert.Equal(3, window.Document.Entries.Count);
        return Task.CompletedTask;
    });

    // The figures beside the voices and the sounds. The lines of options have none.
    static TextBlock[] LoudnessBlocks(MainWindow window) {
        return Find<TextBlock>(window, text => text.Classes.Contains("loudness") &&
                                               text.IsVisible && text.Text is not null);
    }

    static string[] LoudnessTexts(MainWindow window) {
        return [.. LoudnessBlocks(window).Select(text => text.Text)];
    }

    [Fact]
    public Task ShowsHowLoudTheVoicesAndSoundsAre() => Run(window => {
        Assert.Equal(["–", "–", "–", "–"], LoudnessTexts(window));
        server.Audio = Tones.Mp3(1000, 1, level: 0.1);
        Generate(window); // with silent sounds
        WriteSound(window, "bell.mp3", server.Audio);
        WriteSound(window, "door.mp3", server.Audio);
        string[] same = ["100%", "100%", "100%", "100%"];
        WaitFor(() => LoudnessTexts(window).SequenceEqual(same));
        Assert.Equal(same, LoudnessTexts(window));

        window.Document.Sounds[0].Volume = "50";
        Assert.Equal(["100%", "100%", "50%", "100%"], LoudnessTexts(window));
        string[] tips = [.. LoudnessBlocks(window).Select(text => (string)ToolTip.GetTip(text))];
        Assert.StartsWith("This character speaks the most", tips[0]);
        Assert.StartsWith("This sounds 50% as loud as Mara, who speaks the most.", tips[2]);

        // One that has some speech is fainter, and one that has none has no figure.
        window.Document.Entries[2].Words = "You.";
        window.Document.Entries.Add(new ScriptEntry(window.Document, "Mara: Oh."));
        Assert.Equal(["100%", "–", "50%", "100%"], LoudnessTexts(window));
        TextBlock mara = LoudnessBlocks(window)[0];
        Assert.InRange(mara.Opacity, 0.1, 0.9);
        Assert.EndsWith("1 dialog without speech is left out.", (string)ToolTip.GetTip(mara));
        return Task.CompletedTask;
    });

    // The entries with the mark of the limiter, and what it says.
    static (object, string)[] Limits(MainWindow window) {
        return [.. Find<Panel>(window, panel => panel.Classes.Contains("limit") && panel.IsVisible)
                       .Select(panel => (panel.DataContext, (string)ToolTip.GetTip(panel)))];
    }

    [Fact]
    public Task ShowsWhereTheLimiterStepsIn() => Run(window => {
        server.Audio = Tones.Mp3(1000, 1, level: 0.6);
        Generate(window);
        WriteSound(window, "bell.mp3", Tones.Mp3(440, 0.5, level: 0.3));
        WriteSound(window, "door.mp3", Tones.Mp3(440, 0.5, level: 0.3));
        WaitForMix(window);
        Assert.Empty(Limits(window));

        // The bell plays under Tom, who is loud enough for it to have to make room.
        SoundEntry bell = window.Document.Sounds[1];
        (ScriptEntry cue, ScriptEntry tom) =
            (window.Document.Entries[1], window.Document.Entries[2]);
        bell.Volume = "150";
        WaitFor(() => Limits(window).Length == 5);
        (object, string)[] limits = Limits(window);
        ScriptDocument document = window.Document;
        Assert.Equal([document.Options, document.SoundOptions, bell, cue, tom],
                     limits.Select(limit => limit.Item1));
        Assert.Contains("that anything plays", limits[0].Item2);
        Assert.Contains("that any of them plays", limits[1].Item2);
        limits = limits[2..];
        Assert.Matches("^Too loud: the limiter turns this sound down for \\d+% of the time that " +
                       "it plays. A volume of 1\\d\\d% or less here would avoid that.$",
                       limits[0].Item2);
        Assert.Contains("turns the sounds down", limits[1].Item2);
        Assert.Contains("that this is spoken", limits[2].Item2);

        bell.Volume = "";
        WaitFor(() => Limits(window).Length == 0);
        Assert.Empty(Limits(window));
        return Task.CompletedTask;
    });

    // It goes with the entry, so undo makes it right again.
    [Fact]
    public Task UndoBringsBackTheYellowBars() => Run(window => {
        WriteSound(window, "bell.mp3", Tones.Mp3(440, 0.1));
        WriteSound(window, "door.mp3", Tones.Mp3(440, 0.1));
        Generate(window);
        string[] yellow = [YellowBar, YellowBar, YellowBar];
        Assert.Equal(yellow, Bars(window));
        Enter(window, 2);
        Click(InPanel<Button>(window, b => b.Content as string == "✕ Delete")[0]);
        Enter(window, 0, 31);
        Type(window, " No?");
        Assert.NotEqual(YellowBar, Bars(window)[0]);
        PressControl(window, PhysicalKey.Z);
        PressControl(window, PhysicalKey.Z);
        Assert.Equal(yellow, Bars(window));
        return Task.CompletedTask;
    });

    [Fact]
    public Task CtrlSSaves() => Run(window => {
        window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control);
        for(int i = 0; i < 100 && window.IsModified; i++) {
            System.Threading.Thread.Sleep(10);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.False(window.IsModified);
        Assert.Contains("Tom: Victor\n", File.ReadAllText(ScriptPath));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ClosingAsksAboutChanges() => Run(window => {
        window.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.IsVisible);
        var question = (MessageWindow)Assert.Single(window.OwnedWindows);
        Click(Find<Button>(question, b => b.Content as string == "Don't Save")[0]);
        Assert.False(window.IsVisible);
        Assert.DoesNotContain("Victor", File.ReadAllText(ScriptPath));
        return Task.CompletedTask;
    });

    [Fact]
    public Task WontSaveWhatWouldBeLost() => Run(window => {
        window.Document.Voices[0].Name = "Tom";
        Task<bool> save = window.SaveFileAsync(ScriptPath);
        Dispatcher.UIThread.RunJobs();
        Click(Find<Button>((MessageWindow)window.OwnedWindows.Single())[0]);
        Assert.False(save.Result);
        Assert.Contains("Mara: Nadia", File.ReadAllText(ScriptPath));
        return Task.CompletedTask;
    });

    // Presses Change for character number "index", from 0, and returns the dialog.
    static VoiceWindow OpenVoices(MainWindow window, int index) {
        Enter(LineBoxes<VoiceEntry>(window)[index]);
        Click(InPanel<Button>(window, b => b.Content as string == "Change…")[0]);
        return (VoiceWindow)window.OwnedWindows.Single();
    }

    static ListBox VoicesOf(VoiceWindow dialog) => dialog.FindControl<ListBox>("VoicesList");

    static string[] Names(VoiceWindow dialog) {
        return VoicesOf(dialog).Items.Cast<VoiceChoice>().Select(choice => choice.Name).ToArray();
    }

    static void SelectVoice(VoiceWindow dialog, string name) {
        VoicesOf(dialog).SelectedItem =
            VoicesOf(dialog).Items.Cast<VoiceChoice>().Single(choice => choice.Name == name);
        Dispatcher.UIThread.RunJobs();
    }

    // Chooses "option", as it is shown, in the list called "filter".
    static void SetFilter(VoiceWindow dialog, string filter, string option) {
        ComboBox list = dialog.FindControl<ComboBox>(filter);
        list.SelectedItem = list.Items.Single(item => item.ToString() == option);
        Dispatcher.UIThread.RunJobs();
    }

    static Button ButtonOf(VoiceWindow dialog, string content) {
        return Find<Button>(dialog, b => b.Content as string == content).Single();
    }

    [Fact]
    public Task ChangeChoosesAVoice() => Run(window => {
        // The voices are loaded at the start, and not again.
        Assert.Single(server.Requests, request => request.Url.EndsWith("/voices"));
        VoiceWindow dialog = OpenVoices(window, 0);
        Assert.Equal("Nadia", InPanel<TextBlock>(window, t => t.Name == "VoiceName")[0].Text);
        // The English ones, and the clone, which speaks any language.
        Assert.Equal(["Amina", "Dad", "Rupert"], Names(dialog));
        SetFilter(dialog, "LanguageFilter", "Any");
        Assert.Equal(["Amina", "Dad", "Nadia", "Rupert"], Names(dialog));
        Assert.Equal("Nadia", ((VoiceChoice)VoicesOf(dialog).SelectedItem).Name);

        SelectVoice(dialog, "Amina");
        string[] row = Find<TextBlock>(VoicesOf(dialog).ContainerFromIndex(0))
            .Select(text => text.Text).ToArray();
        Assert.Equal(["Standard", "Amina", "Female · Middle Aged · English",
                      "Warm, inviting West African female voice"], row);
        Assert.Contains("warm, inviting",
                        Find<TextBlock>(dialog).Select(text => text.Text));

        Click(ButtonOf(dialog, "Use This Voice"));
        Assert.Empty(window.OwnedWindows);
        Assert.Equal("Mara: Amina", LineBoxes<VoiceEntry>(window)[0].Text);
        Assert.Equal("Amina", InPanel<TextBlock>(window, t => t.Name == "VoiceName")[0].Text);

        // Cancelling changes nothing.
        dialog = OpenVoices(window, 1);
        SelectVoice(dialog, "Rupert");
        Click(ButtonOf(dialog, "Cancel"));
        Assert.Equal("Tom: Victor", LineBoxes<VoiceEntry>(window)[1].Text);
        Assert.Single(server.Requests, request => request.Url.EndsWith("/voices"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task SelectingAVoicePlaysItsSampleUntilTheDialogCloses() => Run(window => {
        VoiceWindow dialog = OpenVoices(window, 0);
        Assert.Null(player.Playing); // the voice the character has is only shown
        SetFilter(dialog, "LanguageFilter", "Any");
        SelectVoice(dialog, "Rupert");
        Assert.Equal(server.Audio, player.Playing);
        SelectVoice(dialog, "Nadia"); // who has no sample
        Assert.Null(player.Playing);
        Assert.False(PlayButton(dialog).IsEffectivelyEnabled);

        // A sample is only downloaded once.
        SelectVoice(dialog, "Rupert");
        Assert.Equal("❚❚ Pause", Shown(PlayButton(dialog)));
        Click(PlayButton(dialog));
        Assert.True(player.IsPaused);
        Assert.Equal("▶ Play", Shown(PlayButton(dialog)));
        Click(PlayButton(dialog));
        Assert.False(player.IsPaused);
        Click(SampleButton(dialog, "RewindSampleButton"));
        Assert.Equal(1, player.Rewinds);
        player.Finish();
        Assert.Equal("▶ Play", Shown(PlayButton(dialog)));
        Click(PlayButton(dialog));
        Assert.Equal(server.Audio, player.Playing);
        Toggle(SampleButton(dialog, "LoopSampleButton"));
        player.Finish();
        Assert.Equal(server.Audio, player.Playing);
        Assert.Equal("❚❚ Pause", Shown(PlayButton(dialog)));
        Assert.Single(server.Requests, request => request.Url.EndsWith("/Rupert.mp3"));

        Click(ButtonOf(dialog, "Cancel"));
        Assert.Null(player.Playing);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ArrowKeysSelectAndPlayVoicesWhereverTheFocusIs() => Run(window => {
        VoiceWindow dialog = OpenVoices(window, 0);
        string Press(PhysicalKey key) {
            player.Stop();
            dialog.KeyPressQwerty(key, RawInputModifiers.None);
            dialog.KeyReleaseQwerty(key, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            var voice = (VoiceChoice)VoicesOf(dialog).SelectedItem;
            Assert.Equal(voice.Sample is not null, player.Playing is not null);
            return voice.Name;
        }

        // Nadia, the voice at first, isn't listed, as the fake service doesn't say she is English.
        Assert.Equal("Rupert", Press(PhysicalKey.ArrowUp));
        SetFilter(dialog, "LanguageFilter", "Any");
        foreach(string name in new[] { "VoicesList", "SearchBox", "LanguageFilter" }) {
            dialog.FindControl<Control>(name).Focus();
            Assert.Equal("Amina", Press(PhysicalKey.ArrowLeft));
            Assert.Equal("Amina", Press(PhysicalKey.ArrowUp));
            Assert.Equal("Dad", Press(PhysicalKey.ArrowDown));
            Assert.Equal("Nadia", Press(PhysicalKey.ArrowDown));
            Assert.Equal("Dad", Press(PhysicalKey.ArrowUp));
            Assert.Equal("Rupert", Press(PhysicalKey.ArrowRight));
            Assert.Equal("Rupert", Press(PhysicalKey.ArrowDown));
        }
        Assert.Equal("Any", dialog.FindControl<ComboBox>("LanguageFilter").SelectedItem.ToString());

        // That includes a list of filters that is open.
        ComboBox filter = dialog.FindControl<ComboBox>("LanguageFilter");
        filter.Focus();
        filter.IsDropDownOpen = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Amina", Press(PhysicalKey.ArrowLeft));
        Assert.False(filter.IsDropDownOpen);
        Assert.Equal("Rupert", Press(PhysicalKey.ArrowRight));

        dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Mara: Rupert", LineBoxes<VoiceEntry>(window)[0].Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ThePanelDescribesTheVoice() => Run(window => {
        string[] Shown() => InPanel<TextBlock>(window,
            text => text.Name is "VoiceSummary" or "VoiceDescription")
            .Select(text => text.Text).ToArray();
        TextBox mara = Enter(LineBoxes<VoiceEntry>(window)[0]);
        // The voices come from TaskAGI in the background.
        WaitFor(() => Shown().Length > 0);
        Assert.Equal(["Directable"], Shown());
        mara.Text = "Mara: amina";
        Assert.Equal(["Standard · Female · Middle Aged · English",
                      "Warm, inviting West African female voice"], Shown());
        mara.Text = "Mara: Nobody";
        Assert.Empty(Shown());
        return Task.CompletedTask;
    });

    // The buttons that play what is in the panel, or the voice in the dialog for choosing one.
    static Button SampleButton(Window window, string name) {
        return Find<Button>(window, b => b.Name == name && b.IsEffectivelyVisible).Single();
    }

    static Button PlayButton(Window window) => SampleButton(window, "PlayButton");

    // What a button with more than one text says.
    static string Shown(Button button) {
        return Find<TextBlock>(button, text => text.Opacity > 0).Single().Text;
    }

    static void Toggle(Button button) {
        ((ToggleButton)button).IsChecked = !((ToggleButton)button).IsChecked;
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task PlayIsASpinnerWhileTheSpeechIsGenerated() => Run(window => {
        bool IsSpinner() => Find<Arc>(PlayButton(window)).Length == 1 &&
                            PlayButton(window).Opacity < 1 && !PlayButton(window).IsHitTestVisible;
        int Generated() => server.Requests.Count(request => request.Url.EndsWith("/tts"));
        Enter(LineBoxes<VoiceEntry>(window)[0]);
        Assert.False(IsSpinner());

        var ready = new TaskCompletionSource();
        server.Ready = ready.Task;
        PlayButton(window).Focus();
        Click(PlayButton(window));
        Assert.True(IsSpinner());
        Click(PlayButton(window)); // as Space would
        Assert.Equal(1, Generated());

        // Another character's button is ready to use, and the first one's speech isn't played.
        Enter(LineBoxes<VoiceEntry>(window)[1]);
        Assert.False(IsSpinner());
        PlayButton(window).Focus();
        Click(PlayButton(window));
        Assert.True(IsSpinner());
        ready.SetResult();
        WaitFor(() => player.Playing is not null);
        Assert.NotNull(player.Playing);
        Assert.False(IsSpinner());
        Assert.True(PlayButton(window).IsFocused);
        Assert.Equal(2, Generated());

        // A failure brings the button back too.
        server.FirstReplies.Enqueue(FakeTaskAgi.Reply(HttpStatusCode.Forbidden, "{}"));
        window.SampleDialog = "Hello.";
        Click(PlayButton(window));
        Assert.False(IsSpinner());
        Assert.StartsWith("Couldn't play", window.FindControl<TextBlock>("Status").Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task PlayGeneratesTheSampleDialogOnce() => Run(window => {
        int Generated() => server.Requests.Count(request => request.Url.EndsWith("/tts"));
        void Play() => Click(PlayButton(window));
        TextBox Words() => InPanel<TextBox>(window, b => b.Name == "SampleBox")[0];
        string before = Text(window);

        Enter(LineBoxes<VoiceEntry>(window)[0]);
        Assert.Equal("The quick brown fox jumps over the lazy dog.", Words().Text);
        Assert.Equal(0, Generated());
        Play();
        Assert.Equal(server.Audio, player.Playing);
        player.Finish();
        Play();
        Assert.Equal(server.Audio, player.Playing);
        Assert.Equal(1, Generated());

        Words().Text = "Hello.";
        Assert.Null(player.Playing);
        Play();
        Assert.Equal(2, Generated());
        Assert.Contains("\"Hello.\"", server.Requests.Last(r => r.Url.EndsWith("/tts")).Body);
        Assert.Equal(before, Text(window)); // it isn't part of the script

        // Another character has the same words, and leaving this one stops the sound.
        Enter(LineBoxes<VoiceEntry>(window)[1]);
        Assert.Null(player.Playing);
        Assert.Equal("Hello.", Words().Text);

        // A mistake is explained, and isn't sent.
        window.Document.Voices[1].Speed = "9";
        Play();
        Assert.Null(player.Playing);
        Assert.Contains("speed must be", window.FindControl<TextBlock>("Status").Text);
        Assert.Equal(2, Generated());
        return Task.CompletedTask;
    });

    [Fact]
    public Task PlayGeneratesAnEntryAndMarksIt() => Run(window => {
        int Generated() => server.Requests.Count(request => request.Url.EndsWith("/tts"));
        object[] Marked() => Find<TextBlock>(window, text => text.Classes.Contains("mark"))
            .Select(text => text.DataContext).ToArray();
        bool PanelSaysSo() => InPanel<TextBlock>(window, t => t.Name == "GeneratedText").Length > 0;
        ScriptEntry mara = window.Document.Entries[0], tom = window.Document.Entries[2];
        string before = Text(window);

        Enter(window, 0);
        Assert.Empty(Marked());
        Assert.False(PanelSaysSo());
        Click(PlayButton(window));
        Assert.Equal(server.Audio, player.Playing);
        Assert.Contains("[sad] Who's there? Hello?",
                        System.Text.RegularExpressions.Regex.Unescape(
                            server.Requests.Last(r => r.Url.EndsWith("/tts")).Body));
        Assert.Equal([mara], Marked());
        Assert.True(PanelSaysSo());
        Assert.Equal(before, Text(window));

        // It can be paused, repeated and played again for nothing.
        Click(PlayButton(window));
        Assert.True(player.IsPaused);
        Click(SampleButton(window, "RewindSampleButton"));
        Assert.Equal((true, 1), (player.IsPaused, player.Rewinds));
        Click(PlayButton(window));
        Assert.Equal("❚❚ Pause", Shown(PlayButton(window)));
        Toggle(SampleButton(window, "LoopSampleButton"));
        player.Finish();
        Assert.Equal("❚❚ Pause", Shown(PlayButton(window)));
        Assert.Equal(2, player.Rewinds);
        Toggle(SampleButton(window, "LoopSampleButton"));
        player.Finish();
        Assert.Equal("▶ Play", Shown(PlayButton(window)));
        Click(SampleButton(window, "RewindSampleButton")); // which has nothing to do
        Assert.Null(player.Playing);
        Click(PlayButton(window));
        Assert.Equal(1, Generated());

        // A change that can't be heard leaves it playing.
        mara.Speaker.Name = "Maria";
        Assert.Equal("❚❚ Pause", Shown(PlayButton(window)));
        mara.Volume = "50";
        Assert.Equal("▶ Play", Shown(PlayButton(window)));
        Assert.Null(player.Playing);
        mara.Volume = "";
        mara.Speaker.Name = "Mara";

        // The mark goes when the speech is out of date, and comes back if the change is undone.
        mara.Mood = "happy";
        Assert.Empty(Marked());
        Assert.False(PanelSaysSo());
        mara.Mood = "sad";
        Assert.Equal([mara], Marked());
        mara.Speaker.Voice = "Rupert";
        Assert.Empty(Marked());
        mara.Speaker.Voice = "Nadia";

        // It stays with its entry, and leaving an entry stops its sound.
        Click(InPanel<Button>(window, b => b.Content as string == "↓ Move down")[0]);
        Assert.Equal([mara], Marked());
        Enter(window, 2);
        Assert.Null(player.Playing);
        Assert.False(PanelSaysSo());
        Click(PlayButton(window));
        Assert.Equal([mara, tom], Marked());
        Assert.Equal(2, Generated());

        return Task.CompletedTask;
    });

    void PlaySound(MainWindow window) {
        Click(PlayButton(window));
        WaitFor(() => player.Playing is not null);
    }

    [Fact]
    public Task ASoundPlaysAndPauses() => Run(window => {
        WriteSound(window, "door.mp3", FakeMp3.Clip(2));
        Enter(LineBoxes<SoundEntry>(window)[0]);
        Assert.Equal("▶ Play", Shown(PlayButton(window)));
        PlaySound(window);
        Assert.True(SoundSampler.IsWav(player.Playing));
        Assert.False(player.Loops);
        Assert.Equal("❚❚ Pause", Shown(PlayButton(window)));
        Click(PlayButton(window));
        Assert.True(player.IsPaused);
        Assert.Equal("▶ Play", Shown(PlayButton(window)));
        Click(PlayButton(window));
        Assert.False(player.IsPaused);
        Assert.Equal("❚❚ Pause", Shown(PlayButton(window)));
        Click(SampleButton(window, "RewindSampleButton"));
        Assert.Equal((false, 1), (player.IsPaused, player.Rewinds));
        player.Finish();
        Assert.Null(player.Playing);
        Assert.Equal("▶ Play", Shown(PlayButton(window)));

        // A new name makes no difference to it, but a new volume does, and so does leaving it.
        PlaySound(window);
        window.Document.Sounds[0].Name = "gate";
        Assert.Equal("❚❚ Pause", Shown(PlayButton(window)));
        window.Document.Sounds[0].Volume = "50";
        Assert.Equal("▶ Play", Shown(PlayButton(window)));
        Assert.Null(player.Playing);
        PlaySound(window);
        Enter(LineBoxes<SoundEntry>(window)[1]);
        Assert.Null(player.Playing);
        Assert.Equal("▶ Play", Shown(PlayButton(window)));

        // This one's file isn't a sound.
        WriteSound(window, "bell.mp3", "no sound"u8.ToArray());
        Click(PlayButton(window));
        TextBlock status = window.FindControl<TextBlock>("Status");
        WaitFor(() => status.Text.StartsWith("Couldn't play the sound."));
        Assert.Equal("▶ Play", Shown(PlayButton(window)));
        Assert.DoesNotContain(PlayButton(window).Classes, name => name == "busy");
        Assert.DoesNotContain(server.Requests, request => request.Url.EndsWith("/tts"));
        return Task.CompletedTask;
    });

    // The same goes for a cue that plays the sound.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ASoundWithoutAFileCantBePlayed(bool isCue) => Run(window => {
        SoundEntry bell = window.Document.Sounds[1];
        if(isCue) {
            Enter(window, 1);
        } else {
            Enter(LineBoxes<SoundEntry>(window)[1]);
        }
        void AssertCantPlay(string why) {
            Dispatcher.UIThread.RunJobs();
            Assert.False(PlayButton(window).IsEnabled);
            Assert.Contains(why, (string)ToolTip.GetTip(PlayButton(window)));
        }
        AssertCantPlay("There is no file");
        WriteSound(window, "bell.mp3", FakeMp3.Clip(2));
        Assert.True(PlayButton(window).IsEnabled);
        Assert.StartsWith("Hear this", (string)ToolTip.GetTip(PlayButton(window)));
        bell.Volume = "loud";
        AssertCantPlay("volume");
        bell.Volume = "";
        bell.Path = "";
        AssertCantPlay("No file is chosen");
        bell.Path = "bell.mp3";
        Dispatcher.UIThread.RunJobs();
        PlaySound(window);
        return Task.CompletedTask;
    });

    // A long sound takes a while to read, and nothing is heard until then.
    [Fact]
    public Task PlayShowsThatASoundIsBeingReadAndStopsThat() => Run(window => {
        WriteSound(window, "door.mp3", Tones.Wav(400, 20));
        Enter(LineBoxes<SoundEntry>(window)[0]);
        Button play = PlayButton(window);
        Click(play);
        Assert.Contains("busy", play.Classes);
        Click(play);
        Assert.DoesNotContain("busy", play.Classes);
        System.Threading.Thread.Sleep(1000);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(player.Playing);
        PlaySound(window);
        Assert.DoesNotContain("busy", play.Classes);
        Click(play);
        Assert.True(player.IsPaused);

        TrimWindow dialog = OpenTrim(window);
        PlayButtons buttons = dialog.FindControl<PlayButtons>("PlayButtons");
        WaitFor(() => buttons.IsEnabled);
        play = Find<Button>(buttons, b => b.Name == "PlayButton")[0];
        play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.True(buttons.IsBusy);
        play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.False(buttons.IsBusy);
        Assert.Null(player.Playing);
        Click(play);
        WaitFor(() => player.Playing is not null);
        Assert.False(buttons.IsBusy);
        dialog.Close();
        return Task.CompletedTask;
    });

    // Opens the dialog that trims the sound in the panel.
    static TrimWindow OpenTrim(MainWindow window) {
        Click(InPanel<Button>(window, b => b.Name == "TrimButton")[0]);
        return window.OwnedWindows.OfType<TrimWindow>().Single();
    }

    [Fact]
    public Task DraggingTheHandlesTrimsASound() => Run(window => {
        // 125 frames of 24 ms are 3 seconds.
        WriteSound(window, "door.mp3", FakeMp3.Clip(125));
        TextBox door = Enter(LineBoxes<SoundEntry>(window)[0]);
        TrimWindow dialog = OpenTrim(window);
        TrimBar bar = dialog.FindControl<TrimBar>("TrimBar");
        Assert.False(bar.IsEnabled);
        WaitFor(() => bar.IsEnabled);
        Border[] grips = Find<Border>(bar, part => part.Classes.Contains("grip"));
        TextBlock kept = dialog.FindControl<TextBlock>("KeptText");
        Assert.Equal("3.00s of 3.00s is kept", kept.Text);

        // Moves the pointer from the middle of "grip" by this part of the waveform's whole length.
        void Drag(Border grip, double part) {
            Dispatcher.UIThread.RunJobs();
            double track = bar.Bounds.Width - grip.Bounds.Width;
            Point from = grip.TranslatePoint(grip.Bounds.WithX(0).Center, dialog).Value;
            dialog.MouseDown(from, MouseButton.Left);
            dialog.MouseMove(from + new Point(part * track / 2, 0));
            dialog.MouseMove(from + new Point(part * track, 0));
            dialog.MouseUp(from + new Point(part * track, 0), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }
        Drag(grips[0], 0.25);
        Drag(grips[1], -0.5);
        Assert.Equal(("0.75", "1.5"), (dialog.TrimStart, dialog.TrimEnd));
        Assert.Equal("0.75s of 3.00s is kept", kept.Text);

        // Neither end can pass the other, or the end of the waveform.
        Drag(grips[1], -0.9);
        Assert.Equal("2.24", dialog.TrimEnd);
        Drag(grips[1], 2);
        Assert.Equal(("0.75", ""), (dialog.TrimStart, dialog.TrimEnd));

        grips[0].Focus();
        Press(dialog, PhysicalKey.ArrowRight);
        Assert.Equal("0.76", dialog.TrimStart);
        Press(dialog, PhysicalKey.ArrowLeft);
        Press(dialog, PhysicalKey.ArrowLeft);
        Assert.Equal("0.74", dialog.TrimStart);
        Drag(grips[1], -0.5);

        // Nothing changes until it is accepted, and then both trims are one step.
        Assert.Equal("door: door.mp3", door.Text);
        Click(dialog.FindControl<Button>("OkButton"));
        Assert.Equal("door: door.mp3; trim-start=0.74; trim-end=1.5", door.Text);
        window.FindControl<MenuItem>("UndoItem").RaiseEvent(
            new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("door: door.mp3", door.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheTrimDialogResetsAndCancels() => Run(window => {
        WriteSound(window, "door.mp3", FakeMp3.Clip(125));
        TextBox door = Enter(LineBoxes<SoundEntry>(window)[0]);
        string text = "door: door.mp3; volume=80; trim-start=0.5; trim-end=1.5";
        door.Text = text;
        TrimWindow dialog = OpenTrim(window);
        TrimBar bar = dialog.FindControl<TrimBar>("TrimBar");
        WaitFor(() => bar.IsEnabled);
        Border[] grips = Find<Border>(bar, part => part.Classes.Contains("grip"));
        double track = bar.Bounds.Width - grips[0].Bounds.Width;
        Assert.Equal(track / 6, grips[0].Bounds.X, 1.0);
        Assert.Equal(track / 2, grips[1].Bounds.X, 1.0);

        // Reset goes back to what the sound has, and not to nothing.
        ComboBox volume = dialog.FindControl<ComboBox>("VolumeBox");
        Assert.Equal(("80", Loudness.ToGain(80)), (volume.Text, bar.Level));
        (bar.TrimStart, bar.TrimEnd, volume.Text) = ("1", "", "150");
        Assert.Equal(Loudness.ToGain(150), bar.Level);
        Click(dialog.FindControl<Button>("ResetButton"));
        Assert.Equal(("0.5", "1.5", "80"), (dialog.TrimStart, dialog.TrimEnd, dialog.Volume));
        Assert.Equal(Loudness.ToGain(80), bar.Level);

        (bar.TrimStart, volume.Text) = ("1", "150");
        dialog.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(text, door.Text);

        // Accepting it changes everything in one step, and the panel shows the same.
        dialog = OpenTrim(window);
        dialog.FindControl<TrimBar>("TrimBar").TrimStart = "1";
        dialog.FindControl<ComboBox>("VolumeBox").Text = "150";
        Click(dialog.FindControl<Button>("OkButton"));
        Assert.Equal("door: door.mp3; volume=150; trim-start=1; trim-end=1.5", door.Text);
        Assert.Equal("150", InPanel<ComboBox>(window)[1].Text);
        window.FindControl<MenuItem>("UndoItem").RaiseEvent(
            new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(text, door.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheTrimDialogZooms() => Run(window => {
        WriteSound(window, "door.mp3", FakeMp3.Clip(125));
        Enter(LineBoxes<SoundEntry>(window)[0]);
        TrimWindow dialog = OpenTrim(window);
        TrimBar bar = dialog.FindControl<TrimBar>("TrimBar");
        WaitFor(() => bar.IsEnabled);
        var scroller = dialog.FindControl<ScrollViewer>("Scroller");
        Button zoomOut = dialog.FindControl<Button>("ZoomOutButton");
        double room = scroller.Bounds.Width;
        Assert.Equal(room, bar.Bounds.Width, 0.01);
        Assert.False(zoomOut.IsEnabled);

        // What is under the pointer stays there.
        var pointer = new Point(room / 4, 50);
        dialog.MouseWheel(scroller.TranslatePoint(pointer, dialog).Value, new Vector(0, 1));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(room * 1.5, bar.Bounds.Width, 0.01);
        Assert.Equal(0.25, (scroller.Offset.X + pointer.X) / bar.Bounds.Width, 0.01);

        // Pressing somewhere brings the nearer handle there, without scrolling.
        double offset = scroller.Offset.X;
        Point press = scroller.TranslatePoint(pointer, dialog).Value;
        dialog.MouseDown(press, MouseButton.Left);
        dialog.MouseUp(press, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(offset, scroller.Offset.X);
        Assert.Equal(0.75, bar.StartSeconds, 0.02);

        Click(zoomOut);
        Assert.Equal(room, bar.Bounds.Width, 0.01);
        Assert.False(zoomOut.IsEnabled);
        dialog.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheTrimDialogPlaysWhatIsKept() => Run(window => {
        WriteSound(window, "door.mp3", FakeMp3.Clip(125));
        TextBox door = Enter(LineBoxes<SoundEntry>(window)[0]);
        TrimWindow dialog = OpenTrim(window);
        TrimBar bar = dialog.FindControl<TrimBar>("TrimBar");
        PlayButtons buttons = dialog.FindControl<PlayButtons>("PlayButtons");
        Assert.False(buttons.IsEnabled);
        WaitFor(() => buttons.IsEnabled);
        Button play = Find<Button>(buttons, b => b.Name == "PlayButton")[0];
        Button rewind = Find<Button>(buttons, b => b.Name == "RewindSampleButton")[0];
        void Play() {
            Click(play);
            WaitFor(() => player.Playing is not null);
        }

        // It is the trims in the dialog that count, which the script doesn't have yet.
        bar.TrimStart = "0.5";
        bar.TrimEnd = "1.5";
        Play();
        using(var wav = new NAudio.Wave.WaveFileReader(new MemoryStream(player.Playing))) {
            Assert.Equal(1, wav.TotalTime.TotalSeconds, 0.001);
        }
        Assert.Equal("door: door.mp3", door.Text);
        Assert.Equal("❚❚ Pause", Shown(play));
        Click(play);
        Assert.True(player.IsPaused);
        Assert.Equal("▶ Play", Shown(play));
        Click(play);
        Assert.False(player.IsPaused);
        Click(rewind);
        Assert.Equal(1, player.Rewinds);

        // With Loop down it starts again at its end, and otherwise it stops.
        buttons.IsLooping = true;
        player.Finish();
        Assert.Equal(2, player.Rewinds);
        Assert.Equal("❚❚ Pause", Shown(play));
        buttons.IsLooping = false;
        player.Finish();
        Assert.Null(player.Playing);
        Assert.Equal("▶ Play", Shown(play));

        // Moving a handle stops it, and so does closing the dialog.
        Play();
        bar.TrimEnd = "1";
        Assert.Null(player.Playing);
        Assert.Equal("▶ Play", Shown(play));

        // So does a new volume, which the next Play uses.
        Play();
        dialog.FindControl<ComboBox>("VolumeBox").Text = "50";
        Assert.Null(player.Playing);
        Assert.Equal("door: door.mp3", door.Text);

        TextBlock status = dialog.FindControl<TextBlock>("Status");
        bar.TrimStart = "5";
        Click(play);
        WaitFor(() => status.Text.StartsWith("Couldn't play the sound."));
        bar.TrimStart = "";
        Assert.Equal("", status.Text);

        Play();
        dialog.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.Null(player.Playing);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheTrimDialogShowsWhereTheSoundIs() => Run(async window => {
        WriteSound(window, "door.mp3", FakeMp3.Clip(125));
        TextBox door = Enter(LineBoxes<SoundEntry>(window)[0]);
        door.Text = "door: door.mp3; trim-start=0.5; trim-end=0.5";
        TrimWindow dialog = OpenTrim(window);
        TrimBar bar = dialog.FindControl<TrimBar>("TrimBar");
        WaitFor(() => bar.IsEnabled);
        Border line = bar.GetVisualDescendants().OfType<Border>()
                         .Single(part => part.Classes.Contains("now"));
        Assert.False(line.IsVisible);
        Button play = Find<Button>(dialog, b => b.Name == "PlayButton")[0];

        async Task WaitForPosition(double seconds) {
            await WaitForTimer(() => Math.Abs(bar.PlayPosition.Value - seconds) < 1e-6);
            Assert.Equal(seconds, bar.PlayPosition.Value, 1e-6);
        }
        player.Played = 0;
        Click(play);
        WaitFor(() => line.IsVisible);
        Assert.Equal(0.5, bar.PlayPosition);
        player.Played = 1;
        await WaitForPosition(1.5);
        dialog.UpdateLayout();
        Assert.Equal(bar.Bounds.Width / 2, line.Bounds.Center.X, 1.0);

        // It stays at the end through the silence that follows.
        player.Played = 2.1;
        await WaitForPosition(2.5);

        // When it is zoomed in, this follows the line, unless the user scrolls away from it.
        player.Played = 0;
        await WaitForPosition(0.5);
        Button zoomIn = dialog.FindControl<Button>("ZoomInButton");
        while(zoomIn.IsEnabled && bar.Bounds.Width < 2000) Click(zoomIn);
        var scroller = dialog.FindControl<ScrollViewer>("Scroller");
        double X() => bar.FindX(bar.PlayPosition.Value) - scroller.Offset.X;
        scroller.Offset = default;
        Dispatcher.UIThread.RunJobs();
        player.Played = 1.5;
        await WaitForPosition(2);
        Assert.InRange(X(), 0, scroller.Bounds.Width);
        Assert.NotEqual(0, scroller.Offset.X);
        scroller.Offset = default;
        player.Played = 1.6;
        await WaitForPosition(2.1);
        Assert.Equal(0, scroller.Offset.X);

        player.Finish();
        Assert.Null(bar.PlayPosition);
        Assert.False(line.IsVisible);
        dialog.Close();
    });

    // The panel plays the sound as the script does, and the dialog as it is in the file.
    // Each line of options has a volume of its own, in the text and in the panel.
    [Fact]
    public Task TheOptionsHaveVolumes() => Run(window => {
        foreach(TextBox line in new[] {
            LineBoxes<OptionsEntry>(window)[0], LineBoxes<VoiceOptionsEntry>(window)[0],
            LineBoxes<SoundOptionsEntry>(window)[0],
        }) {
            Enter(line);
            InPanel<ComboBox>(window)[^1].Text = "50";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("[volume=50]", line.Text);
        }
        WriteSound(window, "door.mp3", Tones.Wav(400, 1, level: 0.8, rate: 48000));
        Enter(LineBoxes<SoundEntry>(window)[0]);
        Click(PlayButton(window));
        WaitFor(() => player.Playing is not null);
        double level = Tones.Level(Tones.DecodeWav(player.Playing).Samples, 400, 0.5);
        Assert.Equal(0.8 * Loudness.ToGain(25), level, 0.01);
        return Task.CompletedTask;
    });

    [Fact]
    public Task OnlyTheTrimDialogIgnoresTheTempo() => Run(window => {
        WriteSound(window, "door.mp3", Tones.Wav(400, 1, rate: 48000));
        Enter(LineBoxes<SoundOptionsEntry>(window)[0]);
        Type(window, "[tempo=1.25]");
        TextBox door = Enter(LineBoxes<SoundEntry>(window)[0]);
        InPanel<ComboBox>(window)[0].Text = "1.6";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("door: door.mp3; tempo=1.6", door.Text);
        Assert.Contains("Sounds\n[tempo=1.25]\n\ndoor: door.mp3; tempo=1.6\n", Text(window));
        Click(PlayButton(window));
        WaitFor(() => player.Playing is not null);
        Assert.Equal(0.5, Tones.Length(Tones.DecodeWav(player.Playing).Samples), 0.02);

        TrimWindow dialog = OpenTrim(window);
        WaitFor(() => dialog.FindControl<TrimBar>("TrimBar").IsEnabled);
        Click(Find<Button>(dialog, b => b.Name == "PlayButton")[0]);
        WaitFor(() => player.Playing is not null);
        Assert.Equal(1, Tones.Length(Tones.DecodeWav(player.Playing).Samples), 0.02);
        dialog.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheTrimDialogSaysWhatVolumeIsTooLoud() => Run(window => {
        WriteSound(window, "door.mp3", Tones.Wav(400, 1, level: 0.8));
        Enter(LineBoxes<SoundEntry>(window)[0]);
        TrimWindow dialog = OpenTrim(window);
        WaitFor(() => dialog.FindControl<TrimBar>("TrimBar").IsEnabled);
        ComboBox volume = dialog.FindControl<ComboBox>("VolumeBox");
        TextBlock limit = dialog.FindControl<TextBlock>("LimitText");
        Assert.Equal("", limit.Text);

        // The volume of all the sounds multiplies it.
        dialog.Close();
        window.Document.SoundOptions.Volume = "50";
        dialog = OpenTrim(window);
        TrimBar bar = dialog.FindControl<TrimBar>("TrimBar");
        WaitFor(() => bar.IsEnabled);
        dialog.FindControl<ComboBox>("VolumeBox").Text = "200";
        Assert.Equal(1, bar.Level, 1e-9);
        Assert.Equal("", dialog.FindControl<TextBlock>("LimitText").Text);
        dialog.Close();
        window.Document.SoundOptions.Volume = "";
        dialog = OpenTrim(window);
        WaitFor(() => dialog.FindControl<TrimBar>("TrimBar").IsEnabled);
        volume = dialog.FindControl<ComboBox>("VolumeBox");
        limit = dialog.FindControl<TextBlock>("LimitText");

        // At 110.9% it would be exactly as loud as the limiter allows.
        volume.Text = "200";
        Assert.EndsWith("use a volume of 110% or less.", limit.Text);
        volume.Text = "111";
        Assert.EndsWith("use a volume of 110% or less.", limit.Text);
        volume.Text = "110";
        Assert.Equal("", limit.Text);
        dialog.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheTrimDialogSaysWhatIsWrongWithAFile() => Run(window => {
        Enter(LineBoxes<SoundEntry>(window)[1]);
        TrimWindow dialog = OpenTrim(window);
        TextBlock status = dialog.FindControl<TextBlock>("Status");
        WaitFor(() => status.Text.StartsWith("Couldn't read the sound."));
        Assert.Contains("bell.mp3", status.Text);
        Assert.False(dialog.FindControl<TrimBar>("TrimBar").IsEnabled);
        dialog.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task ACuePlaysItsLoop() => Run(window => {
        WriteSound(window, "bell.mp3", FakeMp3.Clip(2));
        SoundCue cue = window.Document.Entries[1].Cue;
        Enter(window, 1);
        PlaySound(window);
        Assert.False(player.Loops);

        cue.Loop = true;
        Assert.Equal("▶ Play", Shown(PlayButton(window)));
        PlaySound(window);
        Assert.Equal((true, null), (player.Loops, player.Seconds));
        cue.LoopSeconds = "5";
        Assert.Equal("▶ Play", Shown(PlayButton(window)));
        PlaySound(window);
        Assert.Equal((true, 5), (player.Loops, player.Seconds));
        InPanel<ComboBox>(window, b => b.Name == "RampStart")[0].Text = "2";
        InPanel<ComboBox>(window, b => b.Name == "RampEnd")[0].Text = "1";
        Assert.EndsWith("ramp-start=2; ramp-end=1}", window.Document.Entries[1].Text);
        Assert.Equal("▶ Play", Shown(PlayButton(window)));
        PlaySound(window);
        Assert.Equal((2, 1), player.Ramps);

        // A cue that stops a sound has nothing to play.
        cue.Stop = true;
        Assert.Empty(InPanel<Button>(window, b => b.Name == "PlayButton"));
        Assert.Null(player.Playing);
        cue.Stop = false;
        Assert.Equal("▶ Play", Shown(PlayButton(window)));
        return Task.CompletedTask;
    });

    [Fact]
    public Task WaitsAndPausesHaveSettings() => Run(window => {
        TextBox cue = Enter(window, 1);
        InPanel<CheckBox>(window, b => b.Content as string == "Play it under the script")[0]
            .IsChecked = false;
        InPanel<CheckBox>(window, b => (b.Content as string).StartsWith("Wait"))[0]
            .IsChecked = true;
        Assert.Equal("{bell; wait}", cue.Text);
        Assert.Empty(InPanel<Button>(window, b => b.Name == "PlayButton"));

        Click(Find<Button>(window, b => b.Content as string == "Add pause")[0]);
        ScriptEntry pause = window.Document.Entries[^1];
        Assert.Equal("{pause 1}", pause.Text);
        ComboBox seconds = InPanel<ComboBox>(window, b => b.Name == "PauseSeconds")[0];
        Assert.Equal("1", seconds.Text);
        seconds.Text = "12.38";
        Assert.Equal("{pause 12.38}", pause.Text);
        Assert.Empty(InPanel<Button>(window, b => b.Name == "PlayButton"));
        Assert.Equal(YellowBar, Bars(window)[^1]);

        // Leaving it doesn't list it as a sound.
        Enter(window, 0);
        Assert.Equal(["door", "bell"], window.Document.Sounds.Select(sound => sound.Name));
        return Task.CompletedTask;
    });

    // The colors of the bars beside the entries of the script, or of another section.
    static string[] Bars(MainWindow window) => Bars<ScriptEntry>(window);

    static string[] Bars<T>(MainWindow window) where T: TextEntry {
        WaitForMix(window);
        return BarsNow<T>(window);
    }

    // The same, without waiting for anything that is being prepared.
    static string[] BarsNow<T>(MainWindow window) where T: TextEntry {
        return Find<Border>(window, bar => bar.Classes.Contains("bar") && bar.DataContext is T)
            .Select(bar => ((ISolidColorBrush)bar.Background)?.Color.ToString()).ToArray();
    }

    [Fact]
    public Task BarsShowWhatNeedsGenerating() => Run(async window => {
        const string Blank = "Transparent", Yellow = YellowBar, Red = "#ffd93a3a";
        // The cue is always red here, because its file isn't there.
        Enter(window, 0);
        Assert.Equal([Blank, Red, Blank], Bars(window));
        Click(PlayButton(window));
        Assert.Equal([Yellow, Red, Blank], Bars(window));

        // It is red while it is out of date, whether or not it is the current entry.
        ScriptEntry mara = window.Document.Entries[0];
        mara.Words = "Who is it?";
        Assert.Equal([Red, Red, Blank], Bars(window));
        Enter(window, 2);
        Assert.Equal([Red, Red, Blank], Bars(window));
        mara.Words = "Who's there? Hello?";
        Assert.Equal([Yellow, Red, Blank], Bars(window));
        mara.Speaker.Voice = "Rupert";
        Assert.Equal([Red, Red, Blank], Bars(window));

        // That is still known when the script is opened again.
        Assert.True(await window.SaveFileAsync(ScriptPath));
        Assert.True(await window.OpenFileAsync(ScriptPath));
        Assert.Equal([Red, Red, Blank], Bars(window));
        Enter(window, 0);
        Click(PlayButton(window));
        Assert.Equal([Yellow, Red, Blank], Bars(window));

        // Words that match other speech on the way to something longer never had their own.
        Enter(window, 2);
        ScriptEntry tom = window.Document.Entries[2];
        tom.Text = mara.Text;
        Assert.Equal([Yellow, Red, Yellow], Bars(window));
        tom.Text += " You?";
        Assert.Equal([Yellow, Red, Blank], Bars(window));
    });

    const string BlueBar = "#ff2f7de1", RedBar = "#ffd93a3a", YellowBar = "#ffffd600";

    // Two minutes of sound take far longer to decode than to show that.
    [Fact]
    public Task BarsAreBlueWhileSomethingIsPrepared() => Run(window => {
        WriteSound(window, "bell.mp3", FakeMp3.Clip(5000));
        Assert.Equal(BlueBar, BarsNow<ScriptEntry>(window)[1]);
        Assert.Equal(YellowBar, Bars(window)[1]);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheBarOfACueShowsWhetherItIsReady() => Run(window => {
        string CueBar() => Bars(window)[1];
        Assert.Equal(RedBar, CueBar()); // the file isn't there

        // That is looked at again when the user comes back from another app.
        File.WriteAllBytes(Path.Combine(folder, "bell.mp3"), FakeMp3.Clip(2));
        var other = new Window();
        other.Show();
        window.Activate();
        Assert.Equal(YellowBar, CueBar());
        other.Close();

        // It isn't speech, so it doesn't have the mark for that.
        Assert.Empty(Find<TextBlock>(window, text => text.Classes.Contains("mark")));

        SoundCue cue = window.Document.Entries[1].Cue;
        cue.Volume = "loud";
        Assert.Equal(RedBar, CueBar());
        cue.Volume = "50";
        Assert.Equal(YellowBar, CueBar());
        window.Document.Sounds[1].TrimEnd = "-1";
        Assert.Equal(RedBar, CueBar());
        return Task.CompletedTask;
    });

    [Fact]
    public Task ACueThatStopsASoundHasTheBarOfTheOneThatStartedIt() => Run(window => {
        WriteSound(window, "bell.mp3", FakeMp3.Clip(2));
        ScriptDocument document = window.Document;
        document.Entries.Add(new ScriptEntry(document, "{bell; stop}"));
        document.Entries.Add(new ScriptEntry(document, "{bell; under}"));
        (string, string) StartAndStop() => (Bars(window)[1], Bars(window)[3]);
        Assert.Equal((YellowBar, YellowBar), StartAndStop());
        document.Entries[1].Cue.Volume = "loud";
        Assert.Equal((RedBar, RedBar), StartAndStop());
        Assert.Equal(YellowBar, Bars(window)[4]);
        document.Entries[1].Cue.Volume = "";
        document.Sounds[1].Path = "other.mp3";
        Assert.Equal((RedBar, RedBar), StartAndStop());

        // Without a start, only the sound matters.
        document.Entries.RemoveAt(1);
        Assert.Equal(RedBar, Bars(window)[2]);
        document.Sounds[1].Path = "bell.mp3";
        Assert.Equal(YellowBar, Bars(window)[2]);
        return Task.CompletedTask;
    });

    [Fact]
    public Task RedBarsShowMistakesInEverySection() => Run(window => {
        WriteSound(window, "door.mp3", FakeMp3.Clip(2));
        window.Document.Sounds[1].Volume = "50";
        Assert.NotEqual(RedBar, Bars<SoundEntry>(window)[0]);
        Assert.Equal(RedBar, Bars<SoundEntry>(window)[1]);
        // The current line has a bar of its own, but a mistake matters more.
        Enter(LineBoxes<SoundEntry>(window)[1]);
        Assert.Equal(RedBar, Bars<SoundEntry>(window)[1]);

        // A character's mistake shows on what they say, even if its speech was generated.
        Enter(window, 0);
        Click(PlayButton(window));
        Assert.Equal(YellowBar, Bars(window)[0]);
        window.Document.Entries[0].Pause = "-1";
        Assert.Equal(RedBar, Bars(window)[0]);
        window.Document.Entries[0].Pause = "";
        window.Document.Voices[1].Speed = "9";
        Assert.Equal(RedBar, Bars<VoiceEntry>(window)[1]);
        string[] bars = Bars(window);
        Assert.Equal((YellowBar, RedBar), (bars[0], bars[2]));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheTitleShowsTheMinutes() => Run(window => {
        int Read() => server.Requests.Count(request => request.Url.EndsWith("/account"));
        // The reset is compared without its days, which depend on when the test runs.
        void AssertTitle(string minutes) {
            WaitFor(() => window.Title.Contains(minutes));
            Assert.StartsWith($"*a.s2a - script2audio - {minutes}, resets ", window.Title);
        }
        AssertTitle("0.00 min used this session, 17.25 this month, 282.75 left");

        Enter(LineBoxes<VoiceEntry>(window)[0]);
        server.MinutesUsed = 17.5;
        Click(PlayButton(window));
        AssertTitle("0.25 min used this session, 17.50 this month, 282.50 left");

        // Playing it again uses nothing, so there is nothing to ask.
        Click(PlayButton(window));
        Assert.Equal(2, Read());

        // If the minutes can't be read, the last ones stay.
        server.FirstReplies.Enqueue(FakeTaskAgi.Reply(HttpStatusCode.Forbidden, "{}"));
        server.FirstReplies.Enqueue(FakeTaskAgi.Reply(HttpStatusCode.Forbidden, "{}"));
        window.SampleDialog = "Hello.";
        Click(PlayButton(window));
        WaitFor(() => Read() == 3);
        AssertTitle("0.25 min used this session, 17.50 this month, 282.50 left");
        return Task.CompletedTask;
    });

    // Gives the script's sounds files and Tom a voice that TaskAGI has, and opens the dialog that
    // generates the audio. If there is nothing to ask, that may have closed already, and then this
    // returns null.
    GenerateWindow OpenGenerate(MainWindow window) {
        foreach(string name in new[] { "door.mp3", "bell.mp3" }) {
            WriteSound(window, name, FakeMp3.Clip(2));
        }
        window.Document.Voices[1].Voice = "Rupert";
        ClickMenu(window, "_Generate Speech…");
        return window.OwnedWindows.OfType<GenerateWindow>().SingleOrDefault();
    }

    // Writes "contents" to the sound file "name", as another app would, and comes back to
    // "window", which is when it looks at the files of sounds again.
    void WriteSound(MainWindow window, string name, byte[] contents) {
        OnceUnused(() => File.WriteAllBytes(Path.Combine(folder, name), contents));
        var other = new Window();
        other.Show();
        window.Activate();
        other.Close();
        Dispatcher.UIThread.RunJobs();
    }

    static string TextOf(Window dialog, string name) {
        return dialog.FindControl<TextBlock>(name).Text;
    }

    static Button ButtonOf(GenerateWindow dialog, string name) {
        return dialog.FindControl<Button>(name);
    }

    static string[] ProblemsOf(GenerateWindow dialog) {
        return Find<ItemsControl>(dialog, list => list.Name == "ProblemsList")
            .SelectMany(list => list.Items.Cast<string>()).ToArray();
    }

    string[] SpeechRequests => server.Requests.Where(request => request.Method == "POST")
                                              .Select(request => request.Body).ToArray();

    string AudioPath => Path.Combine(folder, "a.mp3");

    // Waits until everything that has speech can be heard.
    static void WaitForMix(MainWindow window) {
        Dispatcher.UIThread.RunJobs();
        WaitFor(() => !window.IsPreparing);
        Assert.False(window.IsPreparing);
    }

    // Generates the speech of the whole script, as it is now, and waits until it can be heard.
    void Generate(MainWindow window) {
        GenerateWindow dialog = OpenGenerate(window);
        if(dialog is not null && ButtonOf(dialog, "ProceedButton").IsEnabled) {
            Click(ButtonOf(dialog, "ProceedButton"));
        }
        WaitFor(() => dialog?.IsVisible != true);
        WaitForMix(window);
    }

    [Fact]
    public Task GeneratesTheWholeScript() => Run(window => {
        GenerateWindow dialog = OpenGenerate(window);
        // The moods count too, so this is "[sad] Who's there? Hello?" and "Me."
        Assert.Equal("2 dialogs must be generated, with 28 characters. That will use about 0.04 " +
                     "minutes of your TaskAGI quota. You have 282.75 minutes left this month.",
                     TextOf(dialog, "Summary"));
        Assert.Equal(["door: door.mp3\n'door' is never used in the script."], ProblemsOf(dialog));
        Assert.Empty(SpeechRequests);

        Click(ButtonOf(dialog, "ProceedButton"));
        WaitFor(() => !dialog.IsVisible);
        Assert.False(dialog.IsVisible);
        Assert.Equal(2, SpeechRequests.Length);
        Assert.StartsWith("All the speech has been generated.",
                          window.FindControl<TextBlock>("Status").Text);
        Assert.False(File.Exists(AudioPath)); // that is only for when it is exported
        WaitForMix(window);
        Assert.Equal([YellowBar, YellowBar, YellowBar], Bars(window));
        Assert.Equal([YellowBar, YellowBar], Bars<VoiceEntry>(window));
        // Nothing plays the door.
        Assert.Equal(YellowBar, Bars<SoundEntry>(window)[1]);
        Assert.NotEqual(YellowBar, Bars<SoundEntry>(window)[0]);

        // Only what has changed is generated the next time.
        window.Document.Entries[2].Words = "Only me.";
        Assert.Equal(RedBar, Bars(window)[2]);
        dialog = OpenGenerate(window);
        Assert.StartsWith("1 dialog must be generated, with 8 characters.",
                          TextOf(dialog, "Summary"));
        Click(ButtonOf(dialog, "ProceedButton"));
        WaitFor(() => !dialog.IsVisible);
        Assert.Equal(3, SpeechRequests.Length);
        WaitForMix(window);
        Assert.Equal([YellowBar, YellowBar, YellowBar], Bars(window));

        // What costs nothing is there at once, and then there is nothing to ask.
        window.Document.Entries[2].Pause = "1";
        Assert.Equal([YellowBar, YellowBar, YellowBar], Bars(window));
        dialog = OpenGenerate(window);
        WaitFor(() => dialog?.IsVisible != true);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(3, SpeechRequests.Length);
        Assert.Equal([YellowBar, YellowBar, YellowBar], Bars(window));
        return Task.CompletedTask;
    });

    // The bar goes by how much text there is: the first dialog has 25 of the 38 characters. The
    // request that has been sent when it is cancelled is paid for, so its speech is kept.
    [Fact]
    public Task CancellingKeepsWhatWasGenerated() => Run(window => {
        window.Document.Entries.Add(new ScriptEntry(window.Document, "Tom: Let me in."));
        GenerateWindow dialog = OpenGenerate(window);
        ProgressBar bar = dialog.FindControl<ProgressBar>("Bar");

        var first = new TaskCompletionSource();
        var second = new TaskCompletionSource();
        server.Ready = first.Task;
        Click(ButtonOf(dialog, "ProceedButton"));
        Assert.Equal("Generating the speech, 1 of 3 (Mara)",
                     TextOf(dialog, "StageText"));
        Assert.Equal(0, bar.Value);
        Assert.NotEqual(YellowBar, Bars(window)[0]);

        // The second request is held back too, from when it is sent.
        server.Sent = request => {
            if(request.Body.Contains("Me.")) server.Ready = second.Task;
        };
        first.SetResult();
        WaitFor(() => bar.Value > 0);
        Assert.Equal("Generating the speech, 2 of 3 (Tom)",
                     TextOf(dialog, "StageText"));
        Assert.Equal(25 / 38.0, bar.Value, 6);
        Assert.Equal("65%", TextOf(dialog, "PercentText"));
        WaitForMix(window);
        string[] bars = Bars(window);
        Assert.Equal(YellowBar, bars[0]);
        Assert.NotEqual(YellowBar, bars[2]);

        Click(ButtonOf(dialog, "CancelButton"));
        Assert.False(dialog.IsVisible);
        Assert.Contains("cancelled", window.FindControl<TextBlock>("Status").Text);
        second.SetResult();
        WaitFor(() => Bars(window)[2] == YellowBar);
        bars = Bars(window);
        Assert.Equal([YellowBar, YellowBar, YellowBar], bars[..3]);
        Assert.NotEqual(YellowBar, bars[3]);
        Assert.Equal(2, SpeechRequests.Length);
        Assert.True(window.HasMix);
        Assert.True(window.CanGenerate);
        return Task.CompletedTask;
    });

    // The title doesn't wait for the whole script. Only the second dialog is held back here.
    [Fact]
    public Task TheTitleShowsTheMinutesWhileGenerating() => Run(window => {
        GenerateWindow dialog = OpenGenerate(window);
        WaitFor(() => window.Title.Contains("0.00 min used this session, 17.25 this month"));
        var second = new TaskCompletionSource();
        server.Sent = request => {
            server.Ready = request.Body.Contains("Me.") ? second.Task : Task.CompletedTask;
        };
        server.MinutesUsed = 17.5;
        Click(ButtonOf(dialog, "ProceedButton"));
        WaitFor(() => window.Title.Contains("0.25 min used this session, 17.50 this month"));
        Assert.True(dialog.IsVisible);

        server.MinutesUsed = 17.75;
        second.SetResult();
        WaitFor(() => window.Title.Contains("0.50 min used this session, 17.75 this month"));
        WaitFor(() => !dialog.IsVisible);
        return Task.CompletedTask;
    });

    [Fact]
    public Task CanTryAgainWhenGeneratingFails() => Run(window => {
        GenerateWindow dialog = OpenGenerate(window);
        server.FirstReplies.Enqueue(
            FakeTaskAgi.Reply(HttpStatusCode.Forbidden, """{ "message": "No minutes." }"""));
        Click(ButtonOf(dialog, "ProceedButton"));
        WaitFor(() => ButtonOf(dialog, "ProceedButton").IsEnabled);
        string problem = Assert.Single(ProblemsOf(dialog));
        Assert.StartsWith("Mara: [sad] Who's there? Hello?\n", problem);
        Assert.Contains("No minutes.", problem);

        Click(ButtonOf(dialog, "ProceedButton"));
        WaitFor(() => !dialog.IsVisible);
        Assert.True(window.HasMix);
        return Task.CompletedTask;
    });

    // The first of these is found by the main window, and the others only by reading the script as
    // the command line app does.
    [Fact]
    public Task WontGenerateAScriptWithMistakes() => Run(window => {
        window.Document.Voices[0].Speed = "9";
        ClickMenu(window, "_Generate Speech…");
        MessageWindow message = window.OwnedWindows.OfType<MessageWindow>().Single();
        Click(Find<Button>(message)[0]);
        Assert.Empty(window.OwnedWindows);
        window.Document.Voices[0].Speed = "";

        void AssertMistake(string expected) {
            GenerateWindow dialog = OpenGenerate(window);
            Assert.Contains("until these are put right", TextOf(dialog, "Summary"));
            Assert.Contains(expected, Assert.Single(ProblemsOf(dialog)));
            Assert.False(ButtonOf(dialog, "ProceedButton").IsEnabled);
            Click(ButtonOf(dialog, "CancelButton"));
        }
        window.Document.Entries[0].Delay = "-1";
        AssertMistake("Mara: [sad; delay=-1] Who's there? Hello?\nThe delay can't be negative");
        window.Document.Entries[0].Delay = "";
        window.Document.Voices[0].Voice = "Nobody";
        AssertMistake("Mara: Nobody\nTaskAGI has no library voice");
        Assert.Empty(SpeechRequests);
        return Task.CompletedTask;
    });

    // The whole of one dialog's speech is there, and nothing else is needed from TaskAGI.
    [Fact]
    public async Task MixesWithoutAKeyIfAllTheSpeechIsThere() {
        await Run(window => {
            Generate(window);
            return Task.CompletedTask;
        });
        apiKey = null;
        await Run(window => {
            Generate(window);
            Assert.True(window.HasMix);

            window.Document.Entries[2].Words = "Only me.";
            GenerateWindow dialog = OpenGenerate(window);
            Assert.Contains(ApiKey.Missing, TextOf(dialog, "Summary"));
            Assert.False(ButtonOf(dialog, "ProceedButton").IsEnabled);
            Click(ButtonOf(dialog, "CancelButton"));
            return Task.CompletedTask;
        });
    }

    static readonly ExportOptions Mp3 = new ExportOptions(AudioFormat.Mp3);

    [Fact]
    public Task ExportsTheWholeScript() => Run(async window => {
        // It isn't made until everything is there, so this asks about the speech first.
        foreach(string name in new[] { "door.mp3", "bell.mp3" }) {
            WriteSound(window, name, FakeMp3.Clip(2));
        }
        window.Document.Voices[1].Voice = "Rupert";
        ClickMenu(window, "_Export Audio…");
        GenerateWindow dialog = window.OwnedWindows.OfType<GenerateWindow>().Single();
        Click(ButtonOf(dialog, "CancelButton"));
        Assert.Empty(window.OwnedWindows);
        Assert.Empty(SpeechRequests);

        Generate(window);
        Assert.True(await window.ExportFileAsync(AudioPath, Mp3));
        Assert.StartsWith($"Exported {AudioPath}\nThe ", TextOf(window, "Status"));
        Assert.Equal(4 * 0.024, Tones.Length(Tones.Decode(File.ReadAllBytes(AudioPath)).Samples),
                     0.01);

        // A free change is in it without generating anything, and it replaces what was there.
        window.Document.Entries[2].Delay = "1";
        Dispatcher.UIThread.RunJobs();
        Assert.True(await window.ExportFileAsync(AudioPath, Mp3));
        Assert.Equal(1 + 4 * 0.024,
                     Tones.Length(Tones.Decode(File.ReadAllBytes(AudioPath)).Samples), 0.01);
        Assert.Empty(Directory.GetFiles(folder, "*.tmp"));

        // Neither the script, a file of another kind nor one of its sounds is replaced.
        File.WriteAllText(Path.Combine(folder, "a.wav"), "another kind");
        foreach(string name in new[] { "a.s2a", "a.wav", "bell.mp3" }) {
            byte[] before = File.ReadAllBytes(Path.Combine(folder, name));
            Task<bool> exporting = window.ExportFileAsync(Path.Combine(folder, name), Mp3);
            Dispatcher.UIThread.RunJobs();
            Click(Find<Button>(window.OwnedWindows.OfType<MessageWindow>().Single())[0]);
            Assert.False(await exporting);
            Assert.Equal(before, File.ReadAllBytes(Path.Combine(folder, name)));
        }

        // Cancelling leaves what is there as it is.
        byte[] last = File.ReadAllBytes(AudioPath);
        window.Document.Entries[2].Delay = "600";
        Dispatcher.UIThread.RunJobs();
        Task<bool> cancelled = window.ExportFileAsync(AudioPath, Mp3);
        Click(Find<Button>(window.OwnedWindows.OfType<ExportWindow>().Single())[0]);
        Assert.False(await cancelled);
        Assert.Equal(last, File.ReadAllBytes(AudioPath));
    });

    [Fact]
    public Task AsksHowToExport() => Run(window => {
        ExportOptionsWindow Open() {
            ClickMenu(window, "_Export Audio…");
            return window.OwnedWindows.OfType<ExportOptionsWindow>().Single();
        }
        static ComboBox Box(ExportOptionsWindow dialog, string name) {
            return dialog.FindControl<ComboBox>(name);
        }
        int wav = ExportOptions.Formats.Count - 1;
        Generate(window);
        window.Document.Entries[2].Delay = "600";
        WaitForMix(window);

        ExportOptionsWindow dialog = Open();
        Assert.Equal((0, 0, 1), (Box(dialog, "FormatBox").SelectedIndex,
                                 Box(dialog, "ChannelsBox").SelectedIndex,
                                 Box(dialog, "QualityBox").SelectedIndex));
        Assert.True(dialog.FindControl<Control>("QualityPanel").IsVisible);

        // A WAV has no quality to choose, and is as big as its samples.
        Box(dialog, "FormatBox").SelectedIndex = wav;
        Box(dialog, "ChannelsBox").SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.False(dialog.FindControl<Control>("QualityPanel").IsVisible);
        Assert.Equal("10:00 long, about 58 MB", dialog.FindControl<TextBlock>("SizeText").Text);
        Click(dialog.FindControl<Button>("CancelButton"));
        Assert.Empty(window.OwnedWindows);
        Assert.Equal(ExportOptions.Default, window.ExportSettings.Read());

        // What is chosen is suggested the next time, also after the app has been closed.
        dialog = Open();
        Assert.Equal(0, Box(dialog, "FormatBox").SelectedIndex);
        Box(dialog, "FormatBox").SelectedIndex = wav;
        Click(dialog.FindControl<Button>("ExportButton"));
        Assert.Equal(new ExportOptions(AudioFormat.Wav), window.ExportSettings.Read());
        dialog = Open();
        Assert.Equal(wav, Box(dialog, "FormatBox").SelectedIndex);
        Click(dialog.FindControl<Button>("CancelButton"));
        return Task.CompletedTask;
    }, window => window.ExportSettings = new ExportSettings(Path.Combine(folder, "settings")));

    // An M4B has all the chapters in one file, so it isn't there for a file of each, even if it is
    // what was chosen last. What is chosen has to be what the list says.
    [Fact]
    public Task ChaptersCantBeExportedAsM4bs() => Run(async window => {
        if(!ExportOptions.Formats.Contains(AudioFormat.M4b)) return;
        foreach((bool isByChapter, AudioFormat chosen, AudioFormat expected) in new[] {
            (false, AudioFormat.M4b, AudioFormat.M4b), (true, AudioFormat.M4b, AudioFormat.Mp3),
            (true, AudioFormat.Ogg, AudioFormat.Ogg),
        }) {
            var dialog = new ExportOptionsWindow(null, new(chosen), true, isByChapter);
            Task<ExportOptions> asking = dialog.ShowDialog<ExportOptions>(window);
            var box = dialog.FindControl<ComboBox>("FormatBox");
            Assert.Equal(!isByChapter, box.Items.Contains("M4B audiobook"));
            Assert.Equal(ExportOptionsWindow.NameOf(expected), box.SelectedItem);
            Click(dialog.FindControl<Button>("ExportButton"));
            Assert.Equal(expected, (await asking).Format);
        }
    });

    [Fact]
    public Task AsksHowLoudToExport() => Run(window => {
        ExportOptionsWindow Open(string header = "_Export Audio…") {
            ClickMenu(window, header);
            return window.OwnedWindows.OfType<ExportOptionsWindow>().Single();
        }
        server.Audio = Tones.Mp3(1000, 1);
        Generate(window);
        window.Document.Entries.Insert(1, new ScriptEntry(window.Document, "## One"));
        WaitForMix(window);

        // Even without a target, it says how loud the script is now.
        ExportOptionsWindow dialog = Open();
        var box = dialog.FindControl<ComboBox>("LoudnessBox");
        var level = dialog.FindControl<TextBox>("LevelBox");
        var export = dialog.FindControl<Button>("ExportButton");
        Assert.Equal((int)LoudnessChoice.Off, box.SelectedIndex);
        Assert.False(level.IsEffectivelyVisible);
        WaitFor(() => TextOf(dialog, "LevelsText").StartsWith("The script is at -"));
        Assert.Matches(@"-\d+\.\d LUFS \(-\d+\.\d dB RMS\), with peaks at -\d+\.\d dBFS",
                       TextOf(dialog, "LevelsText"));

        // It can't be exported while the level isn't valid, unless that isn't used.
        void Choose(LoudnessChoice choice) {
            box.SelectedIndex = (int)choice;
            Dispatcher.UIThread.RunJobs();
        }
        Choose(LoudnessChoice.Custom);
        Assert.True(level.IsEffectivelyVisible);
        Assert.Equal("-16", level.Text);
        foreach(string wrong in new[] { "", "-9.9", "-31", "loud" }) {
            level.Text = wrong;
            Dispatcher.UIThread.RunJobs();
            Assert.False(export.IsEnabled);
            Assert.Contains("from -30 to -10", TextOf(dialog, "LoudnessText"));
        }
        Choose(LoudnessChoice.YouTube);
        Assert.False(level.IsEffectivelyVisible);
        Assert.True(export.IsEnabled);
        Choose(LoudnessChoice.Custom);
        level.Text = "-18,5";
        Dispatcher.UIThread.RunJobs();
        Assert.True(export.IsEnabled);
        Choose(LoudnessChoice.Audiobook);
        Click(export);
        Assert.Equal(ExportOptions.Default with { Loudness = LoudnessChoice.Audiobook,
                                                  CustomLevel = -18.5 },
                     window.ExportSettings.Read());

        // The files of the chapters have the same choice.
        dialog = Open("Export _Chapters…");
        box = dialog.FindControl<ComboBox>("LoudnessBox");
        Assert.True(box.IsEffectivelyVisible);
        Assert.Equal((int)LoudnessChoice.Audiobook, box.SelectedIndex);
        Choose(LoudnessChoice.Custom);
        Assert.Equal("-18.5", dialog.FindControl<TextBox>("LevelBox").Text);
        Click(dialog.FindControl<Button>("CancelButton"));
        return Task.CompletedTask;
    }, window => window.ExportSettings = new ExportSettings(Path.Combine(folder, "settings")));

    // The user has to see that a chapter isn't as loud as it has to be.
    [Fact]
    public Task SaysIfAChapterIsTooQuiet() => Run(async window => {
        server.Audio = Tones.Mp3(1000, 1);
        window.Document.Entries.Insert(1, new ScriptEntry(window.Document, "## One"));
        window.Document.Entries.Insert(3, new ScriptEntry(window.Document, "## Two"));
        window.Document.Entries.Insert(4, new ScriptEntry(window.Document, "Mara: [volume=20] Psst."));
        window.Document.Entries.Insert(5, new ScriptEntry(window.Document, "## Three"));
        Generate(window);
        WaitForMix(window);
        var options = new ExportOptions(AudioFormat.Wav, Loudness: LoudnessChoice.Audiobook);
        Task<bool> exporting = window.ExportChaptersToAsync(Path.Combine(folder, "c"), options);
        WaitFor(() => window.OwnedWindows.OfType<MessageWindow>().Any());
        MessageWindow message = window.OwnedWindows.OfType<MessageWindow>().Single();
        Assert.Contains(Find<TextBlock>(message), text => text.Text?.Contains("Two (-") == true);
        Click(Find<Button>(message)[0]);
        Assert.True(await exporting);
        Assert.Contains("Two (-", TextOf(window, "Status"));
    });

    [Fact]
    public Task ChapterMarksNeedChapters() => Run(window => {
        var item = window.FindControl<MenuItem>("ExportChaptersItem");
        (ExportOptionsWindow, CheckBox) Open(string header) {
            ClickMenu(window, header);
            var dialog = window.OwnedWindows.OfType<ExportOptionsWindow>().Single();
            return (dialog, dialog.FindControl<CheckBox>("MarksBox"));
        }
        Generate(window);
        WaitForMix(window);
        Assert.False(item.IsEnabled);
        (ExportOptionsWindow dialog, CheckBox marks) = Open("_Export Audio…");
        Assert.Equal((false, false), (marks.IsEnabled, marks.IsChecked));
        Click(dialog.FindControl<Button>("ExportButton"));
        // Being dimmed didn't turn it off for other scripts.
        Assert.True(window.ExportSettings.Read().ChapterMarks);

        ScriptEntry chapter = new(window.Document, "## One");
        window.Document.Entries.Insert(1, chapter);
        WaitForMix(window);
        Assert.True(item.IsEnabled);
        (dialog, marks) = Open("_Export Audio…");
        Assert.Equal((true, true), (marks.IsEnabled, marks.IsChecked));
        // A WAV can't have them, but that doesn't lose the choice either.
        var format = dialog.FindControl<ComboBox>("FormatBox");
        format.SelectedIndex = ExportOptions.Formats.Count - 1;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((false, false), (marks.IsEnabled, marks.IsChecked));
        format.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((true, true), (marks.IsEnabled, marks.IsChecked));
        marks.IsChecked = false;
        Click(dialog.FindControl<Button>("ExportButton"));
        Assert.False(window.ExportSettings.Read().ChapterMarks);

        // The files of the chapters have no marks to ask about.
        (dialog, marks) = Open("Export _Chapters…");
        Assert.Equal("Export Chapters", dialog.Title);
        Assert.False(marks.IsEffectivelyVisible);
        Assert.StartsWith("2 files, together ", TextOf(dialog, "SizeText"));
        Click(dialog.FindControl<Button>("CancelButton"));

        chapter.Level = DivisionLevel.Section;
        Dispatcher.UIThread.RunJobs();
        Assert.False(item.IsEnabled);
        return Task.CompletedTask;
    }, window => window.ExportSettings = new ExportSettings(Path.Combine(folder, "settings")));

    [Fact]
    public Task ExportsAFileForEachChapter() => Run(async window => {
        foreach(string name in new[] { "door.mp3", "bell.mp3" }) {
            WriteSound(window, name, FakeMp3.Clip(2));
        }
        window.Document.Voices[1].Voice = "Rupert";
        window.Document.Entries.Insert(1, new ScriptEntry(window.Document, "## The Storm"));
        Generate(window);
        WaitForMix(window);
        string chapters = Path.Combine(folder, "a-Chapters");
        var options = new ExportOptions(AudioFormat.Flac);
        Assert.True(await window.ExportChaptersToAsync(chapters, options));
        Assert.StartsWith($"Exported {chapters}\nThe ", TextOf(window, "Status"));
        Assert.Equal(["00-Opening.flac", "01-The_Storm.flac", "The_Visitor.m3u8"],
                     Directory.GetFiles(chapters).Select(Path.GetFileName).Order());

        // It asks before it replaces any of them.
        Task<bool> exporting = window.ExportChaptersToAsync(chapters, options);
        Dispatcher.UIThread.RunJobs();
        MessageWindow question = window.OwnedWindows.OfType<MessageWindow>().Single();
        Assert.Contains(Find<TextBlock>(question), text => text.Text?.Contains("chapters") == true);
        Click(Find<Button>(question, button => (string)button.Content == "Cancel")[0]);
        Assert.False(await exporting);
    });

    [Fact]
    public Task AsksHowToExportTheTracks() => Run(window => {
        TrackOptionsWindow Open() {
            ClickMenu(window, "_Multi-Track Export…");
            var dialog = window.OwnedWindows.OfType<TrackOptionsWindow>().Single();
            WaitFor(() => !TextOf(dialog, "LimitText").StartsWith("Working"));
            return dialog;
        }
        foreach(string name in new[] { "door.mp3", "bell.mp3" }) {
            WriteSound(window, name, Tones.Mp3(1000, 1, level: 0.2));
        }
        window.Document.Voices[1].Voice = "Rupert";
        Generate(window);
        WaitForMix(window);

        // At first nothing is too loud. The choice is on, and is kept even if it does nothing.
        TrackOptionsWindow dialog = Open();
        var avoid = dialog.FindControl<CheckBox>("AvoidBox");
        Assert.True(avoid.IsChecked);
        Assert.Contains("Nothing in this script is limited", TextOf(dialog, "LimitText"));
        Assert.DoesNotContain("%", TextOf(dialog, "AvoidText"));
        Assert.Contains(" tracks, each 0:0", TextOf(dialog, "SizeText"));
        Click(dialog.FindControl<Button>("CancelButton"));

        // Both volumes are for the whole script, so the second one can be typed there.
        foreach(string name in new[] { "door.mp3", "bell.mp3" }) {
            WriteSound(window, name, Tones.Mp3(1000, 1, level: 0.9));
        }
        window.Document.Sounds[0].Volume = "200";
        window.Document.Sounds[1].Volume = "200";
        window.Document.Options.Volume = "90";
        WaitForMix(window);
        dialog = Open();
        Match match = Regex.Match(
            TextOf(dialog, "AvoidText"),
            @"^Temporarily set the script's volume from 90% to (\d+)% to avoid all limiting$");
        Assert.True(match.Success, TextOf(dialog, "AvoidText"));
        Assert.InRange(int.Parse(match.Groups[1].Value), 10, 80);
        Assert.Contains("quieter than the mix", TextOf(dialog, "LimitText"));
        dialog.FindControl<CheckBox>("AvoidBox").IsChecked = false;
        dialog.FindControl<ComboBox>("FormatBox").SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("sound just like it", TextOf(dialog, "LimitText"));
        Click(dialog.FindControl<Button>("ExportButton"));
        Assert.Equal("90", window.Document.Options.Volume);

        // It is remembered apart from the options of the normal export.
        Assert.Equal(new TrackOptions(AudioFormat.Wav, AvoidLimiting: false),
                     window.ExportSettings.ReadTracks());
        Assert.Equal(ExportOptions.Default, window.ExportSettings.Read());
        dialog = Open();
        Assert.False(dialog.FindControl<CheckBox>("AvoidBox").IsChecked);
        Click(dialog.FindControl<Button>("CancelButton"));

        // Typing the volume under the title does what it says.
        window.Document.Options.Volume = match.Groups[1].Value;
        WaitForMix(window);
        dialog = Open();
        Assert.Contains("Nothing in this script is limited", TextOf(dialog, "LimitText"));
        Click(dialog.FindControl<Button>("CancelButton"));
        return Task.CompletedTask;
    }, window => window.ExportSettings = new ExportSettings(Path.Combine(folder, "settings")));

    [Fact]
    public Task ExportsATrackForEachCharacterAndSound() => Run(async window => {
        foreach(string name in new[] { "door.mp3", "bell.mp3" }) {
            WriteSound(window, name, FakeMp3.Clip(2));
        }
        window.Document.Voices[1].Voice = "Rupert";
        Generate(window);
        WaitForMix(window);
        string tracks = Path.Combine(folder, "a-Tracks");
        var options = new TrackOptions();
        Assert.True(await window.ExportTracksToAsync(tracks, options));
        Assert.Equal($"Exported {tracks}", TextOf(window, "Status"));
        string[] names = Directory.GetFiles(tracks).Select(Path.GetFileName).Order().ToArray();
        Assert.Equal(["Sound-bell.flac", "Voice-Mara.flac", "Voice-Tom.flac"], names);

        // It asks before it replaces any of them.
        string first = Path.Combine(tracks, names[0]);
        foreach(string answer in new[] { "Cancel", "Replace" }) {
            bool isReplaced = answer == "Replace";
            File.WriteAllText(first, "before");
            Task<bool> exporting = window.ExportTracksToAsync(tracks, options);
            Dispatcher.UIThread.RunJobs();
            MessageWindow question = window.OwnedWindows.OfType<MessageWindow>().Single();
            Click(Find<Button>(question, button => button.Content as string == answer).Single());
            Assert.Equal(isReplaced, await exporting);
            Assert.Equal(!isReplaced, File.ReadAllBytes(first).Length == 6);
        }
    });

    // Writes a script of "count" dialogs, and returns its path.
    string WriteLongScript(int count) {
        string longPath = Path.Combine(folder, "long.s2a");
        File.WriteAllText(longPath, "Long\n\nVoices\n\nTom: Victor\n\nScript\n\n" + string.Concat(
            Enumerable.Range(0, count).Select(i => $"Tom: This is line {i}.\n\n")));
        return longPath;
    }

    // How many entries have a row. This doesn't let the window add any more first.
    static int CountRows(MainWindow window) {
        return window.FindControl<ItemsControl>("EntriesList").GetRealizedContainers().Count();
    }

    [Fact]
    public Task ALongScriptAppearsBitByBit() => Run(async window => {
        TextBlock status = window.FindControl<TextBlock>("Status");
        ProgressBar bar = window.FindControl<ProgressBar>("OpeningBar");
        var scroller = window.FindControl<ScrollViewer>("ScriptScroller");
        string longPath = WriteLongScript(300);
        Assert.True(await window.OpenFileAsync(longPath));

        // There is enough to fill the window, and nothing of the last script.
        Assert.InRange(CountRows(window), 5, 100);
        Assert.True(scroller.Extent.Height > scroller.Viewport.Height);
        Assert.Equal(1, scroller.Opacity);
        Assert.True(bar.IsVisible);
        Assert.Equal("Opening long.s2a…", status.Text);

        // The window does other things in between.
        int rows = CountRows(window);
        await Dispatcher.UIThread.InvokeAsync(() => {}, DispatcherPriority.Background);
        await Dispatcher.UIThread.InvokeAsync(() => {}, DispatcherPriority.Input);
        Assert.InRange(CountRows(window), rows + 1, 299);

        Dispatcher.UIThread.RunJobs();
        Assert.Equal(300, CountRows(window));
        Assert.Equal(window.Document.Entries, EntryBoxes(window).Select(box => box.DataContext));
        Assert.False(bar.IsVisible);
        Assert.Equal($"Opened {longPath}", status.Text);
        Assert.False(window.IsModified);
    });

    // The last script is hidden while another is read, and has to come back.
    [Fact]
    public Task AScriptThatCannotBeOpenedLeavesTheLastOne() => Run(async window => {
        string bad = Path.Combine(folder, "bad.s2a");
        File.WriteAllBytes(bad, [0xff, 0xfe, 0xff]);
        Task<bool> opening = window.OpenFileAsync(bad);
        await WaitForTimer(() => window.OwnedWindows.Count > 0);
        Assert.Equal(1, window.FindControl<ScrollViewer>("ScriptScroller").Opacity);
        Assert.StartsWith($"Opened {ScriptPath}",
                          window.FindControl<TextBlock>("Status").Text);
        Click(Find<Button>(window.OwnedWindows.OfType<MessageWindow>().Single())[0]);
        Assert.False(await opening);
        Assert.Equal(3, CountRows(window));
    });

    // What is done before all the rows are there must work as it does afterwards.
    [Fact]
    public Task ALongScriptCanBeUsedWhileItOpens() => Run(async window => {
        Assert.True(await window.OpenFileAsync(WriteLongScript(300)));
        Assert.InRange(CountRows(window), 5, 100);
        window.Document.Entries.RemoveAt(250);
        window.Document.Entries.RemoveAt(1);
        Click(Find<Button>(window, b => b.Content as string == "Add dialog")[0]);
        Assert.Equal(298, FocusedEntry(window));
        Assert.Equal(window.Document.Entries, EntryBoxes(window).Select(box => box.DataContext));

        // Going to a row that isn't there yet makes it at once, with all of those before it.
        Assert.True(await window.OpenFileAsync(Path.Combine(folder, "long.s2a")));
        Assert.InRange(CountRows(window), 5, 100);
        window.FindControl<Button>("ForwardToEndButton").RaiseEvent(
            new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(300, CountRows(window));
        Assert.Equal(299, SelectedEntry(window));

        // Another script takes its place, and gets none of its rows.
        Assert.True(await window.OpenFileAsync(Path.Combine(folder, "long.s2a")));
        Assert.True(await window.OpenFileAsync(ScriptPath));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(3, CountRows(window));
        Assert.False(window.FindControl<ProgressBar>("OpeningBar").IsVisible);
        Assert.StartsWith($"Opened {ScriptPath}",
                          window.FindControl<TextBlock>("Status").Text);
    });

    // The speech that is kept is enough to play a script that has just been opened.
    [Fact]
    public Task PlaysWithoutGeneratingAgain() => Run(async window => {
        Generate(window);
        Assert.True(await window.SaveFileAsync(ScriptPath));
        int requests = SpeechRequests.Length;
        Assert.True(await window.OpenFileAsync(ScriptPath));
        WaitForMix(window);
        Assert.True(window.HasMix);
        Assert.False(window.CanGenerate);
        Assert.Equal([YellowBar, YellowBar, YellowBar], Bars(window));
        Click(Transport(window)[0]);
        Assert.False(mixPlayer.IsPaused);

        // A change is heard while it plays.
        window.Document.Entries[2].Volume = "50";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, mixPlayer.Replacements);
        Assert.True(window.IsMixPlaying);
        Assert.Equal(requests, SpeechRequests.Length);
    });

    // The button that plays the whole script, or pauses it.
    static Button[] Transport(MainWindow window) {
        return Find<Button>(window, b => b.Name == "PlayMixButton");
    }

    // The numbers of the entries that have "style".
    static int[] WithStyle(MainWindow window, string style) {
        Dispatcher.UIThread.RunJobs();
        ItemsControl list = window.FindControl<ItemsControl>("EntriesList");
        return Enumerable.Range(0, window.Document.Entries.Count)
            .Where(i => list.ContainerFromIndex(i).Classes.Contains(style)).ToArray();
    }

    // Returns the number of the entry whose box has the focus, or -1.
    static int FocusedEntry(MainWindow window) {
        Dispatcher.UIThread.RunJobs();
        return window.FocusManager.GetFocusedElement() is TextBox { DataContext: ScriptEntry entry }
            ? window.Document.Entries.IndexOf(entry) : -1;
    }

    // Returns the number of the entry that is selected without the cursor in its text, or -1.
    static int SelectedEntry(MainWindow window) {
        Dispatcher.UIThread.RunJobs();
        return window.FocusManager.GetFocusedElement() is
            ContentPresenter { DataContext: ScriptEntry entry }
                ? window.Document.Entries.IndexOf(entry) : -1;
    }

    // Does the same as WaitFor for something that a timer does. Timers only run when nothing else
    // is.
    static async Task WaitForTimer(Func<bool> condition) {
        for(int i = 0; i < 500 && !condition(); i++) await Task.Delay(10);
    }

    [Fact]
    public Task TheNavigationPaneFollowsThePlayback() => Run(async window => {
        window.IsNavigationOpen = true;
        window.Document.Entries.Insert(1, new ScriptEntry(window.Document, "## One"));
        Generate(window);
        Enter(window, 0);
        Click(Transport(window)[0]);
        Assert.Equal("The Visitor", PaneItem(window));

        // Going somewhere takes the audio along. For the title, that is the first entry.
        ClickAt(window, Pane(window).ContainerFromIndex(1), new Point(20, 8));
        Assert.Equal("One", PaneItem(window));
        Assert.Equal(0.048, mixPlayer.Position, 0.001);
        ClickMenu(window, "_Title");
        Assert.Equal("The Visitor", PaneItem(window));
        Assert.Equal(0, SelectedEntry(window));
        Assert.Equal((false, 0), (mixPlayer.IsPaused, mixPlayer.Position));

        // The real menu pauses it while it is open, and gives the focus back to where it was.
        ChooseLastPlace(window);
        Assert.Equal("One", PaneItem(window));
        Assert.Equal(0.048, mixPlayer.Position, 0.001);
        Assert.False(mixPlayer.IsPaused);

        // The pane also follows when the user moves in another way.
        Enter(window, 0);
        Assert.Equal("The Visitor", PaneItem(window));
        Assert.Equal((false, 0), (mixPlayer.IsPaused, mixPlayer.Position));
        mixPlayer.Position = 0.06;
        await WaitForTimer(() => PaneItem(window) == "One");
        Assert.Equal("One", PaneItem(window));
    });

    // The bell starts after 0.048 seconds, with Tom, and lasts as long as he does.
    [Fact]
    public Task ThePlaybackIsShownInTheScript() => Run(async window => {
        Assert.All(Transport(window), button => Assert.False(button.IsEnabled));
        Generate(window);
        ScriptEntry mara = window.Document.Entries[0], tom = window.Document.Entries[2];
        Click(Transport(window)[0]);
        Assert.Equal(0, mixPlayer.Position);
        Assert.Equal([0], WithStyle(window, "playing"));
        Assert.True(window.IsMixPlaying);
        mixPlayer.Position = 0.06;
        await WaitForTimer(() => WithStyle(window, "playing") is [2]);
        Assert.Equal([2], WithStyle(window, "playing"));
        Assert.Equal([1], WithStyle(window, "sounding"));

        // Pausing goes to what is playing. Going on is from the same place if nobody moves.
        Click(Transport(window)[0]);
        Assert.True(mixPlayer.IsPaused);
        Assert.Equal(2, SelectedEntry(window));
        Click(Transport(window)[0]);
        Assert.Equal((false, 0.06), (mixPlayer.IsPaused, mixPlayer.Position));
        Click(Transport(window)[0]);
        Enter(window, 0);
        Click(Transport(window)[0]);
        Assert.Equal(0, mixPlayer.Position);

        // During a pause, the place is only marked while Play would go on from there.
        mixPlayer.Position = 0.06;
        Click(Transport(window)[0]);
        Assert.Equal([2], WithStyle(window, "playing"));
        Assert.Equal([1], WithStyle(window, "sounding"));
        Enter(window, 0);
        Assert.Empty(WithStyle(window, "playing"));
        Assert.Empty(WithStyle(window, "sounding"));
        Enter(LineBoxes<VoiceEntry>(window)[0]);
        Assert.Equal([2], WithStyle(window, "playing"));
        Enter(window, 2);
        Assert.Equal([2], WithStyle(window, "playing"));
        Enter(window, 0);
        Click(Transport(window)[0]);
        Assert.Equal([0], WithStyle(window, "playing"));

        // The cursor stays in the text of what is playing, and then the selection goes with it.
        Assert.Equal(0, FocusedEntry(window));
        Transport(window)[0].Focus();
        mixPlayer.Position = 0.06;
        await WaitForTimer(() => WithStyle(window, "playing") is [2]);
        Assert.Equal(2, SelectedEntry(window));
        Assert.Equal([2], WithStyle(window, "current"));
        Assert.Equal(tom, window.FindControl<ContentControl>("EntryPanel").Content);

        // If someone moves the cursor, it goes there instead.
        Enter(window, 0, position: 4);
        Assert.Equal((false, 0), (mixPlayer.IsPaused, mixPlayer.Position));
        Assert.Equal([0], WithStyle(window, "playing"));
        Assert.Equal(4, EntryBoxes(window)[0].CaretIndex);

        // This is with a real mouse. A button can be held down while it gets to another entry.
        Point At(Control control) {
            return control.TranslatePoint(new Point(20, 12), window).Value;
        }
        void Hold(Control control) => window.MouseDown(At(control), MouseButton.Left);
        void Release(Control control) => window.MouseUp(At(control), MouseButton.Left);
        Hold(EntryBoxes(window)[2]);
        Release(EntryBoxes(window)[2]);
        Assert.Equal([2], WithStyle(window, "playing"));
        Enter(window, 0);
        Hold(Transport(window)[0]);
        mixPlayer.Position = 0.06;
        await Task.Delay(150);
        Release(Transport(window)[0]);
        Assert.True(mixPlayer.IsPaused);
        Assert.Equal(2, SelectedEntry(window));
        Enter(window, 0);
        Click(Transport(window)[0]);

        // It pauses when it gets to a change, or if someone goes to one.
        tom.Words = "Only me.";
        Assert.Equal([YellowBar, YellowBar, RedBar], Bars(window));
        mixPlayer.Position = 0.06;
        await WaitForTimer(() => mixPlayer.IsPaused);
        Assert.Equal(2, SelectedEntry(window));
        Assert.Contains("Paused", window.FindControl<TextBlock>("Status").Text);
        Click(Transport(window)[0]);
        Assert.True(mixPlayer.IsPaused);
        Assert.Contains("can be played yet", window.FindControl<TextBlock>("Status").Text);
        Enter(window, 0);
        Click(Transport(window)[0]);
        Assert.False(mixPlayer.IsPaused);
        Enter(window, 2);
        Assert.True(mixPlayer.IsPaused);
        Assert.Equal(2, FocusedEntry(window));
        Assert.Contains("Paused", window.FindControl<TextBlock>("Status").Text);

        // Typing in what is playing is a change too, and doesn't move the cursor.
        Enter(window, 0);
        Click(Transport(window)[0]);
        EntryBoxes(window)[0].CaretIndex = 6;
        Type(window, "x");
        await WaitForTimer(() => mixPlayer.IsPaused);
        Assert.Equal(0, FocusedEntry(window));
        Assert.Equal(7, EntryBoxes(window)[0].CaretIndex);
        mara.Text = "Mara: [sad] Who's there? Hello?";
        WaitForMix(window);

        // So that nobody loses their place, it pauses when they go to anything else.
        TextBox[] others = [
            LineBoxes<VoiceEntry>(window)[0], window.FindControl<TextBox>("TitleBox"),
        ];
        foreach(TextBox other in others) {
            Enter(window, 0);
            Click(Transport(window)[0]);
            Assert.False(mixPlayer.IsPaused);
            other.Focus();
            Dispatcher.UIThread.RunJobs();
            Assert.True(mixPlayer.IsPaused);
            Assert.True(other.IsFocused);
        }
        Enter(window, 0);
        Click(Transport(window)[0]);
        InPanel<TextBox>(window, box => box.Name == "MoodBox")[0].Focus();
        Assert.True(mixPlayer.IsPaused);

        // Just after it is generated again too, it plays from where the cursor is.
        Enter(window, 2);
        Generate(window);
        Click(Transport(window)[0]);
        Assert.Equal([2], WithStyle(window, "playing"));
        mixPlayer.HasEnded = true;
        await WaitForTimer(() => !window.IsMixPlaying);
        Assert.Empty(WithStyle(window, "playing"));
        Assert.Empty(WithStyle(window, "sounding"));

        // Only one thing plays at a time.
        Click(Transport(window)[0]);
        Enter(window, 0);
        Click(PlayButton(window));
        Assert.NotNull(player.Playing);
        Assert.True(mixPlayer.IsPaused);
        Click(Transport(window)[0]);
        Assert.Null(player.Playing);
        Assert.False(mixPlayer.IsPaused);
    });

    // Clicks one of the buttons that go to another part of the script.
    static void Skip(MainWindow window, string button) {
        Click(Find<Button>(window, b => b.Name == button && b.IsEnabled).Single());
    }

    [Fact]
    public Task SkipsWithNothingToPlay() => Run(window => {
        window.Document.Entries.Add(new ScriptEntry(window.Document, ""));
        Skip(window, "ForwardButton");
        Assert.Equal(0, SelectedEntry(window));
        Skip(window, "ForwardButton");
        Assert.Equal(1, SelectedEntry(window));
        Skip(window, "ForwardToEndButton");
        Assert.Equal(2, SelectedEntry(window)); // the one after it is blank
        Skip(window, "ForwardButton");
        Assert.Equal(2, SelectedEntry(window));
        EntryBoxes(window)[2].CaretIndex = 3;
        Skip(window, "RewindButton");
        Assert.Equal((2, 0), (SelectedEntry(window), EntryBoxes(window)[2].CaretIndex));
        Skip(window, "RewindToStartButton");
        Assert.Equal(0, SelectedEntry(window));
        window.Document.Entries.Clear();
        Skip(window, "RewindToStartButton");
        Skip(window, "ForwardToEndButton");
        return Task.CompletedTask;
    });

    // Nothing is typed in an entry that is only selected, so it has no list of what it can start
    // with. Tab puts the cursor in it, and Enter puts it at the end.
    [Fact]
    public Task SelectingAnEntryDoesntOpenTheCompletions() => Run(async window => {
        // A character's name could go before a cue.
        window.Document.Entries[0].Text = "{door}";
        window.Document.Entries[2].Text = "{door}";
        Generate(window);
        Skip(window, "RewindToStartButton");
        Assert.Equal(0, SelectedEntry(window));
        Assert.Null(Completions(window));
        Type(window, "x");
        Assert.Equal("{door}", window.Document.Entries[0].Text);

        Click(Transport(window)[0]);
        Skip(window, "ForwardToEndButton");
        Assert.Equal(2, SelectedEntry(window));
        Click(Transport(window)[0]);
        Assert.True(mixPlayer.IsPaused);
        Assert.Equal(2, SelectedEntry(window));
        Assert.Null(Completions(window));

        Press(window, PhysicalKey.Enter);
        Assert.Equal(2, FocusedEntry(window));
        Assert.Equal(6, EntryBoxes(window)[2].CaretIndex);
        Assert.Equal("{door}", EntryBoxes(window)[2].Text);
        Skip(window, "RewindButton");
        Assert.Equal(2, SelectedEntry(window));
        Press(window, PhysicalKey.Tab);
        Assert.Equal(2, FocusedEntry(window));
        await Task.CompletedTask;
    });

    [Fact]
    public Task ArrowKeysSelectEntries() => Run(window => {
        Skip(window, "RewindToStartButton");
        Press(window, PhysicalKey.ArrowDown);
        Assert.Equal(1, SelectedEntry(window));
        Assert.Equal([1], WithStyle(window, "current"));
        Assert.Same(window.Document.Entries[1],
                    window.FindControl<ContentControl>("EntryPanel").Content);
        Press(window, PhysicalKey.ArrowDown);
        Press(window, PhysicalKey.ArrowDown);
        Assert.Equal(2, SelectedEntry(window)); // the last one
        for(int i = 0; i < 3; i++) Press(window, PhysicalKey.ArrowUp);
        Assert.True(window.FindControl<Border>("ScriptSection").IsFocused);
        Assert.Empty(WithStyle(window, "current"));
        Press(window, PhysicalKey.ArrowUp);
        Assert.Same(window.Document.Sounds[^1],
                    window.FindControl<ContentControl>("EntryPanel").Content);
        Assert.IsType<ContentPresenter>(window.FocusManager.GetFocusedElement());

        // The first place is the title, where Enter puts the cursor in it.
        for(int i = 0; i < 10; i++) Press(window, PhysicalKey.ArrowUp);
        Assert.Same(TitleRow(window), window.FocusManager.GetFocusedElement());
        Press(window, PhysicalKey.Enter);
        Assert.True(window.FindControl<TextBox>("TitleBox").IsFocused);
        Skip(window, "RewindToStartButton");
        Press(window, PhysicalKey.ArrowUp);

        // They also work from the buttons, which Loop leaves with the focus.
        Find<ToggleButton>(window, b => b.Name == "LoopButton").Single().Focus();
        Press(window, PhysicalKey.ArrowDown);
        Assert.Equal(0, SelectedEntry(window));
        return Task.CompletedTask;
    });

    // While it plays, they stay in the script, and leave out what is blank or takes no time, such
    // as the bell under Tom. Playback goes straight on from that, so Up would never get past it.
    [Fact]
    public Task ArrowKeysTakeTheAudioAlong() => Run(window => {
        Generate(window);
        window.Document.Entries.Insert(2, new ScriptEntry(window.Document, ""));
        Dispatcher.UIThread.RunJobs();
        WaitForMix(window);
        Enter(window, 0);
        Transport(window)[0].Focus(); // as a real click does
        Click(Transport(window)[0]);
        Assert.Equal(0, SelectedEntry(window));
        Press(window, PhysicalKey.ArrowUp);
        Assert.Equal(0, SelectedEntry(window));
        Assert.False(mixPlayer.IsPaused);
        Press(window, PhysicalKey.ArrowDown);
        Assert.Equal(3, SelectedEntry(window));
        Assert.Equal([3], WithStyle(window, "playing"));
        Assert.False(mixPlayer.IsPaused);
        Assert.Equal(0.048, mixPlayer.Position, 0.001);
        Press(window, PhysicalKey.ArrowUp);
        Assert.Equal(0, SelectedEntry(window));
        Assert.Equal((false, 0), (mixPlayer.IsPaused, mixPlayer.Position));
        return Task.CompletedTask;
    });

    // Mara speaks first, for 0.048 seconds.
    [Fact]
    public Task SkippingTakesTheAudioAlong() => Run(async window => {
        Generate(window);
        Click(Transport(window)[0]);
        mixPlayer.Position = 0.03;
        Skip(window, "RewindButton");
        Assert.Equal((false, 0), (mixPlayer.IsPaused, mixPlayer.Position));
        Skip(window, "ForwardToEndButton");
        Assert.Equal(0.048, mixPlayer.Position, 0.001);
        Assert.Equal([2], WithStyle(window, "playing"));
        Skip(window, "RewindToStartButton");
        Assert.Equal((false, 0), (mixPlayer.IsPaused, mixPlayer.Position));

        // During a pause, it is Play that starts there.
        mixPlayer.Position = 0.03;
        Click(Transport(window)[0]);
        Skip(window, "RewindButton");
        Assert.True(mixPlayer.IsPaused);
        Click(Transport(window)[0]);
        Assert.Equal((false, 0), (mixPlayer.IsPaused, mixPlayer.Position));

        // It pauses if it can't play what it goes to.
        window.Document.Entries[2].Words = "Only me.";
        Dispatcher.UIThread.RunJobs();
        Skip(window, "ForwardToEndButton");
        await WaitForTimer(() => mixPlayer.IsPaused);
        Assert.True(mixPlayer.IsPaused);
        Assert.Equal(2, SelectedEntry(window));
    });

    [Fact]
    public Task RepeatsWhatIsPlaying() => Run(async window => {
        ToggleButton loop = Find<ToggleButton>(window, b => b.Name == "LoopButton").Single();
        window.MouseDown(loop.TranslatePoint(new Point(8, 8), window).Value, MouseButton.Left);
        window.MouseUp(loop.TranslatePoint(new Point(8, 8), window).Value, MouseButton.Left);
        Assert.True(loop.IsChecked);
        Generate(window);
        Click(Transport(window)[0]);
        mixPlayer.Position = 0.06;
        await WaitForTimer(() => mixPlayer.Position == 0);
        Assert.Equal(0, mixPlayer.Position);
        Assert.Equal([0], WithStyle(window, "playing"));
        Skip(window, "ForwardToEndButton");
        mixPlayer.HasEnded = true;
        await WaitForTimer(() => !mixPlayer.HasEnded);
        Assert.Equal([2], WithStyle(window, "playing"));
        Assert.Equal(0.048, mixPlayer.Position, 0.001);
    });

    [Fact]
    public Task TheGenerateButtonIsDimmedWhenThereIsNothingToGenerate() => Run(window => {
        bool CanGenerate() {
            return Find<Button>(window, b => b.Name == "GenerateButton").Single().IsEnabled;
        }
        Assert.True(CanGenerate());
        Generate(window);
        Assert.False(CanGenerate());
        window.Document.Entries.RemoveAt(1);
        Assert.Equal([YellowBar, YellowBar], Bars(window));
        Assert.False(CanGenerate());
        window.Document.Entries[1].Words = "Only me.";
        Assert.Equal([YellowBar, RedBar], Bars(window));
        Assert.True(CanGenerate());
        return Task.CompletedTask;
    });

    [Fact]
    public Task ScrollsToWhatIsPlaying() => Run(async window => {
        for(int i = 0; i < 30; i++) {
            window.Document.Entries.Add(new ScriptEntry(window.Document, "Tom: Me."));
        }
        Generate(window);
        bool IsInView(int index) {
            TextBox box = EntryBoxes(window)[index];
            double top = box.TranslatePoint(default, window).Value.Y;
            return top >= 0 && top + box.Bounds.Height <= window.Bounds.Height;
        }
        Click(Transport(window)[0]);
        Assert.True(IsInView(0));
        Assert.False(IsInView(32));
        mixPlayer.Position = 32 * 0.048 - 0.02;
        await WaitForTimer(() => WithStyle(window, "playing") is [32]);
        Dispatcher.UIThread.RunJobs();
        Assert.True(IsInView(32));
        Skip(window, "RewindToStartButton");
        Assert.True(IsInView(0));
        Assert.Equal([0], WithStyle(window, "playing"));

        // Nothing scrolls while the scroll bar is held, and then it waits for the next entry.
        var scroller = window.FindControl<ScrollViewer>("ScriptScroller");
        async Task PlayTo(int index) {
            mixPlayer.Position = index * 0.048 - 0.02;
            await WaitForTimer(() => WithStyle(window, "playing") is [int at] && at == index);
            Dispatcher.UIThread.RunJobs();
        }
        await PlayTo(30);
        Assert.True(IsInView(30));
        Thumb thumb = Find<Thumb>(scroller, t => t.FindAncestorOfType<ScrollBar>() is
            { Orientation: Orientation.Vertical }).Single();
        Point middle = thumb.TranslatePoint(
            new Point(thumb.Bounds.Width / 2, thumb.Bounds.Height / 2), window).Value;
        window.MouseDown(middle, MouseButton.Left);
        window.MouseMove(middle.WithY(0));
        Dispatcher.UIThread.RunJobs();
        double held = scroller.Offset.Y;
        Assert.True(IsInView(0));
        await PlayTo(31);
        Assert.Equal(held, scroller.Offset.Y);
        Assert.Equal(31, SelectedEntry(window));
        window.MouseUp(middle.WithY(0), MouseButton.Left);
        await Task.Delay(100);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(held, scroller.Offset.Y);
        Assert.False(mixPlayer.IsPaused);
        await PlayTo(32);
        Assert.True(IsInView(32));
    });

    // Lets the window work until "condition" is true, or it has had long enough.
    static void WaitFor(Func<bool> condition) {
        for(int i = 0; i < 500 && !condition(); i++) {
            System.Threading.Thread.Sleep(10);
            Dispatcher.UIThread.RunJobs();
        }
    }

    [Fact]
    public Task PlayNeedsAKey() {
        apiKey = null;
        return Run(window => {
            Enter(LineBoxes<VoiceEntry>(window)[0]);
            Click(PlayButton(window));
            Assert.Contains(ApiKey.Missing, window.FindControl<TextBlock>("Status").Text);
            Assert.EndsWith("script2audio", window.Title);
            Assert.Empty(server.Requests);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task AnyVoiceCanHaveAnyMood() => Run(window => {
        TextBox mara = Enter(LineBoxes<VoiceEntry>(window)[0]);
        mara.Text = "Mara: Amina"; // who isn't directable
        Dispatcher.UIThread.RunJobs();
        TextBox mood = InPanel<TextBox>(window, b => b.Name == "MoodBox")[0];
        Assert.True(mood.IsEffectivelyEnabled);
        mood.Text = "wry";
        Assert.Equal("Mara: Amina [wry]", mara.Text);
        ToggleButton[] buttons = InPanel<ToggleButton>(window, b => b.DataContext is string);
        Assert.Equal(["happy", "sad", "angry", "fearful", "disgusted", "surprised", "whispering",
                      "awe"], buttons.Select(b => b.Content));
        Click(buttons[1]);
        Assert.Equal("Mara: Amina [sad]", mara.Text);

        // The same goes for what she says, though that can have the other tags too.
        TextBox line = Enter(window, 0);
        mood = InPanel<TextBox>(window, b => b.Name == "MoodBox")[0];
        Assert.True(mood.IsEffectivelyEnabled);
        mood.Text = "slowly, with menace";
        Assert.StartsWith("Mara: [slowly, with menace] Who's", line.Text);
        Click(InPanel<ToggleButton>(window, b => b.Content as string == "laugh")[0]);
        Assert.StartsWith("Mara: [laugh] Who's", line.Text);

        // Any other moods are among the words, so the panel only has the one it starts with.
        line.Text = "Mara: [sad] [sigh] Hi. [happy] Bye.";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("sad", mood.Text);
        Click(InPanel<ToggleButton>(window, b => b.Content as string == "sad")[0]);
        Assert.Equal("Mara: [sigh] Hi. [happy] Bye.", line.Text);
        Assert.Equal("sigh", mood.Text);
        return Task.CompletedTask;
    });

    // A clone reads out what is in square brackets, so its moods are dimmed and are mistakes.
    [Fact]
    public Task AClonesMoodsAreDimmed() => Run(window => {
        TextBox mara = Enter(LineBoxes<VoiceEntry>(window)[0]);
        mara.Text = "Mara: Nadia [wry]";
        Dispatcher.UIThread.RunJobs();
        // Only what can be seen is found, so the note is either there or not.
        bool HasNote() => InPanel<TextBlock>(window, t => t.Name == "CloneMoodNote").Length == 1;
        TextBox Mood() => InPanel<TextBox>(window, b => b.Name == "MoodBox")[0];
        Assert.False(HasNote());

        // Choosing the clone drops the default mood, which it would read out.
        VoiceWindow dialog = OpenVoices(window, 0);
        SelectVoice(dialog, "Dad");
        Assert.Contains("Read out, not followed", Find<TextBlock>(dialog).Select(t => t.Text));
        Click(ButtonOf(dialog, "Use This Voice"));
        Assert.Equal("Mara: clone_Dad", mara.Text);
        Assert.False(Mood().IsEffectivelyEnabled);
        Assert.True(HasNote());

        // Her dialog's mood can still be taken away, and then it is dimmed too.
        Enter(window, 0);
        Assert.True(Mood().IsEffectivelyEnabled);
        Assert.Contains(window.FindControl<ItemsControl>("ProblemsList").Items
                              .Cast<DocumentProblem>(),
                        problem => problem.Message.Contains("'Mara' has a cloned voice"));
        Mood().Text = "";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Mara: Who's there? Hello?", EntryBoxes(window)[0].Text);
        Assert.False(Mood().IsEffectivelyEnabled);
        Assert.True(HasNote());
        Assert.DoesNotContain(window.FindControl<ItemsControl>("ProblemsList").Items
                                    .Cast<DocumentProblem>(),
                              problem => problem.Message.Contains("cloned voice"));

        // With another voice, she can have moods again.
        mara.Text = "Mara: Amina";
        Dispatcher.UIThread.RunJobs();
        Assert.True(Mood().IsEffectivelyEnabled);
        Assert.False(HasNote());
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheFiltersComeFromTheVoices() => Run(window => {
        VoiceWindow dialog = OpenVoices(window, 0);
        string[] Options(string filter) => dialog.FindControl<ComboBox>(filter).Items
            .Select(item => item.ToString()).ToArray();
        // Each list counts the voices that pass the other filters, and English is the default.
        // The clone is counted in every language, as it can speak any.
        Assert.Equal(["Any", "Clone (1)", "Directable (1)", "Standard (1)"],
                     Options("TypeFilter"));
        Assert.Equal(["Any", "Female (1)", "Male (1)"], Options("GenderFilter"));
        Assert.Equal(["Any", "Elderly (1)", "Middle Aged (1)"], Options("AgeFilter"));
        Assert.Equal(["Any", "English (3)"], Options("LanguageFilter"));

        Assert.Equal(["Amina", "Dad", "Rupert"], Names(dialog));
        SetFilter(dialog, "TypeFilter", "Clone (1)");
        Assert.Equal(["Dad"], Names(dialog));
        Assert.Equal(["Any", "English (1)"], Options("LanguageFilter"));
        SetFilter(dialog, "TypeFilter", "Directable (1)");
        Assert.Equal(["Rupert"], Names(dialog));
        Assert.Equal(["Any", "Clone (1)", "Directable (1)", "Standard (1)"],
                     Options("TypeFilter"));
        Assert.Equal(["Any", "Female (0)", "Male (1)"], Options("GenderFilter"));
        Assert.Equal(["Any", "English (1)"], Options("LanguageFilter"));
        SetFilter(dialog, "LanguageFilter", "Any");
        Assert.Equal(["Any", "Clone (1)", "Directable (2)", "Standard (1)"],
                     Options("TypeFilter"));
        Assert.Equal(["Any", "Female (0)", "Male (1)"], Options("GenderFilter"));
        Assert.Equal(["Any", "English (1)"], Options("LanguageFilter"));
        SetFilter(dialog, "TypeFilter", "Any");

        // The search is of the tags and the description, by the starts of words.
        TextBox search = dialog.FindControl<TextBox>("SearchBox");
        void Search(string text) {
            search.Text = text;
            Dispatcher.UIThread.RunJobs();
        }
        SetFilter(dialog, "LanguageFilter", "Any");
        Search("INVIT african");
        Assert.Equal(["Amina"], Names(dialog));
        search.Focus();
        dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Assert.True(dialog.IsVisible);
        Search("male");
        Assert.Empty(Names(dialog));

        // What was selected still is, though it isn't listed.
        Assert.True(ButtonOf(dialog, "Use This Voice").IsEnabled);
        Click(ButtonOf(dialog, "Clear"));
        Assert.Equal(["Amina", "Dad", "Rupert"], Names(dialog));
        Assert.Equal("", search.Text);
        Assert.Null(player.Playing);
        Click(ButtonOf(dialog, "Cancel"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TriesAgainIfTheVoicesDidntLoadAtTheStart() {
        server.FirstReplies.Enqueue(FakeTaskAgi.Reply(HttpStatusCode.Forbidden, "{}"));
        return Run(window => {
            VoiceWindow dialog = OpenVoices(window, 0);
            Assert.Contains("Amina", Names(dialog));
            Assert.Equal(2, server.Requests.Count(request => request.Url.EndsWith("/voices")));
            Click(ButtonOf(dialog, "Cancel"));
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task WithoutAKeyOnlyTheKnownVoicesAreListed() {
        apiKey = null;
        return Run(window => {
            VoiceWindow dialog = OpenVoices(window, 0);
            SetFilter(dialog, "LanguageFilter", "Any");
            Assert.Equal(28, Names(dialog).Length);
            SetFilter(dialog, "LanguageFilter", "French (1)");
            SelectVoice(dialog, "Hélène");
            Assert.StartsWith(ApiKey.Missing, dialog.FindControl<TextBlock>("Status").Text);
            Click(ButtonOf(dialog, "Use This Voice"));
            Assert.Equal("Mara: Hélène", LineBoxes<VoiceEntry>(window)[0].Text);
            Assert.Empty(server.Requests);
            return Task.CompletedTask;
        });
    }

    static SetKeyWindow OpenSetKey(MainWindow window) {
        ClickMenu(window, "Set TaskAGI _Key…");
        return window.OwnedWindows.OfType<SetKeyWindow>().Single();
    }

    static void SetKey(MainWindow window, string key) {
        SetKeyWindow dialog = OpenSetKey(window);
        dialog.FindControl<TextBox>("KeyBox").Text = key;
        Dispatcher.UIThread.RunJobs();
        Click(dialog.FindControl<Button>("SaveButton"));
        WaitFor(() => window.OwnedWindows.Count == 0); // once the key is checked
        Assert.Empty(window.OwnedWindows);
    }

    [Fact]
    public Task AKeyThatDoesntWorkIsNotSaved() {
        const string message = "doesn't accept this key";
        apiKey = null;
        return Run(window => {
            Keys.Save("old", 1);
            server.FirstReplies.Enqueue(FakeTaskAgi.Reply(HttpStatusCode.Unauthorized, "{}"));
            SetKeyWindow dialog = OpenSetKey(window);
            var box = dialog.FindControl<TextBox>("KeyBox");
            var save = dialog.FindControl<Button>("SaveButton");
            var keyStatus = dialog.FindControl<TextBlock>("KeyStatus");
            box.Text = "bad";
            Dispatcher.UIThread.RunJobs();
            Click(save);
            WaitFor(() => keyStatus.Text.Contains(message));
            Assert.Contains(message, keyStatus.Text);
            Assert.True(dialog.IsVisible);
            Assert.Equal("Bearer bad", server.Requests.Last().Authorization);
            Assert.Equal("old", Keys.FindSaved());

            // Another one can be tried in the same window.
            box.Text = "good";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(" ", keyStatus.Text);
            Click(save);
            WaitFor(() => window.OwnedWindows.Count == 0);
            Assert.Equal("good", Keys.FindSaved());
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task CancellingWhileAKeyIsCheckedDoesntSaveIt() {
        apiKey = null;
        return Run(window => {
            var reply = new TaskCompletionSource();
            server.Ready = reply.Task;
            SetKeyWindow dialog = OpenSetKey(window);
            dialog.FindControl<TextBox>("KeyBox").Text = "new";
            Dispatcher.UIThread.RunJobs();
            var save = dialog.FindControl<Button>("SaveButton");
            Click(save);
            Assert.False(save.IsEnabled);
            Click(Find<Button>(dialog).Single(b => "Cancel".Equals(b.Content)));
            reply.SetResult();
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(window.OwnedWindows);
            Assert.Null(Keys.FindSaved());
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task TheKeyCanBeSetAndRemoved() {
        apiKey = null;
        return Run(window => {
            var undo = window.FindControl<MenuItem>("UndoItem");
            Assert.False(undo.IsEnabled);
            bool wasModified = window.Title.StartsWith('*');
            string text = Text(window);
            SetKey(window, " secret\n");
            Assert.Equal("Saved the TaskAGI key", window.FindControl<TextBlock>("Status").Text);
            Assert.Equal("secret", Keys.Find());
            Assert.False(undo.IsEnabled);
            Assert.Equal(wasModified, window.Title.StartsWith('*'));
            Assert.Equal(text, Text(window));

            // It is used at once, for the voices, the minutes and the speech.
            WaitFor(() => server.Requests.Count == 3); // with the one that checked it
            Assert.Equal(3, server.Requests.Count);
            Enter(LineBoxes<VoiceEntry>(window)[0]);
            Click(PlayButton(window));
            WaitFor(() => player.Playing is not null);
            Assert.NotNull(player.Playing);

            SetKeyWindow dialog = OpenSetKey(window);
            var box = dialog.FindControl<TextBox>("KeyBox");
            Assert.Equal("secret", box.Text);
            Assert.NotEqual('\0', box.PasswordChar);
            Assert.False(dialog.FindControl<TextBlock>("EnvironmentText").IsVisible);
            box.Text = "two words";
            Dispatcher.UIThread.RunJobs();
            Assert.False(dialog.FindControl<Button>("SaveButton").IsEnabled);
            dialog.Close(false);
            Assert.Equal("secret", Keys.Find());

            SetKey(window, "");
            Assert.Null(Keys.Find());
            Assert.EndsWith("script2audio", window.Title);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task SaysWhenTheEnvironmentVariableIsUsedInstead() => Run(window => {
        SetKeyWindow dialog = OpenSetKey(window);
        Assert.True(dialog.FindControl<TextBlock>("EnvironmentText").IsVisible);
        Assert.Equal("", dialog.FindControl<TextBox>("KeyBox").Text ?? "");
        dialog.Close(false);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheRolloverDayCanBeSet() => Run(window => {
        string Reset(int day) => " on " + UsageMeter.NextReset(DateTime.Now, day)
            .ToString("MMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture);
        WaitFor(() => window.Title.Contains("resets"));
        Assert.EndsWith(Reset(1), window.Title);
        int requests = server.Requests.Count;

        SetKeyWindow dialog = OpenSetKey(window);
        var days = dialog.FindControl<ComboBox>("DayBox");
        Assert.Equal(31, days.ItemCount);
        Assert.Equal(1, days.SelectedItem);
        days.SelectedItem = 16;
        Click(dialog.FindControl<Button>("SaveButton"));
        Assert.EndsWith(Reset(16), window.Title);
        Assert.Equal("Saved the rollover day", window.FindControl<TextBlock>("Status").Text);
        Assert.Equal(16, Keys.FindRolloverDay());
        Assert.Equal(requests, server.Requests.Count); // it is still the same account

        dialog = OpenSetKey(window);
        Assert.Equal(16, dialog.FindControl<ComboBox>("DayBox").SelectedItem);
        dialog.Close(false);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheHelpMenuOpensThePages() => Run(window => {
        var opened = new List<string>();
        bool canOpen = true;
        window.OpenPage = page => {
            Assert.True(File.Exists(page));
            opened.Add(Path.GetFileName(page));
            return Task.FromResult(canOpen);
        };
        ClickMenu(window, "script2audio _Help");
        ClickMenu(window, "Script _File Format");
        Press(window, PhysicalKey.F1);
        Assert.Equal(["HELP.html", "SCRIPT_FORMAT.html", "HELP.html"], opened);
        Assert.Empty(window.OwnedWindows);

        // Without a browser, it says where the page is.
        canOpen = false;
        Press(window, PhysicalKey.F1);
        var message = (MessageWindow)window.OwnedWindows.Single();
        Assert.Contains(Find<TextBlock>(message), text => text.Text.Contains("HELP.html"));
        Click(Find<Button>(message)[0]);
        return Task.CompletedTask;
    });

    readonly FakeGitHub gitHub = new();

    // Looks for updates on the fake GitHub, as version "current" would.
    UpdateCheck Updates(string current = "9.0.0") {
        return new UpdateCheck(new HttpClient(gitHub), Version.Parse(current),
                               Path.Combine(folder, "settings"));
    }

    static UpdateWindow WaitForUpdateWindow(MainWindow window) {
        WaitFor(() => window.OwnedWindows.Count > 0);
        return Assert.IsType<UpdateWindow>(Assert.Single(window.OwnedWindows));
    }

    static string Message(MainWindow window) {
        WaitFor(() => window.OwnedWindows.Count > 0);
        var message = (MessageWindow)Assert.Single(window.OwnedWindows);
        string text = Find<TextBlock>(message)[0].Text;
        Click(Find<Button>(message)[0]);
        return text;
    }

    [Fact]
    public Task CheckForUpdatesSaysWhatItFound() => Run(window => {
        window.Updates = Updates("9.1.0");
        ClickMenu(window, "Check for _Updates…");
        Assert.Equal("You have the latest version of script2audio, 9.1.0.", Message(window));

        gitHub.Status = HttpStatusCode.ServiceUnavailable;
        ClickMenu(window, "Check for _Updates…");
        Assert.StartsWith("Couldn't check for a newer version.\n\nGitHub answered 503",
                          Message(window));
        return Task.CompletedTask;
    });

    [Fact]
    public Task AnUpdateIsOfferedWhenTheWindowOpens() {
        var opened = new List<string>();
        return Run(window => {
            UpdateWindow offer = WaitForUpdateWindow(window);
            Assert.Equal("script2audio 9.1.0 is available.",
                         offer.FindControl<TextBlock>("HeadingText").Text);
            Assert.Equal("You have version 9.0.0.",
                         offer.FindControl<TextBlock>("CurrentText").Text);
            var notes = offer.FindControl<MarkdownView>("NotesView");
            Assert.Equal("Plays faster.", notes.Markdown);
            SelectableTextBlock shown = Assert.Single(Find<SelectableTextBlock>(notes));
            Assert.Equal("Plays faster.", Assert.IsType<Run>(Assert.Single(shown.Inlines)).Text);
            // This copy wasn't installed, so the setup wouldn't replace it.
            Button install = offer.FindControl<Button>("InstallButton");
            Assert.Equal("Open Release Page", install.Content);
            Click(install);
            Assert.Empty(window.OwnedWindows);
            WaitFor(() => opened.Count > 0);
            Assert.Equal(["https://github.com/Modsoftman/Script2Audio/releases/tag/v9.1.0"],
                         opened);
            Assert.Single(gitHub.Requests);
            return Task.CompletedTask;
        }, window => {
            window.Updates = Updates();
            window.OpenLink = url => {
                opened.Add(url);
                return Task.FromResult(true);
            };
        });
    }

    // Starts the app as with no script named, and returns its splash screen, or null if there is
    // none. "starting" is the task of StartAsync, and "checkTime" is how long it says that it
    // checks, at least. "showsWelcome" is whether it was started with --welcome.
    WelcomeWindow Start(MainWindow window, out Task starting, TimeSpan checkTime = default,
                        bool     showsWelcome = false) {
        window.Updates = Updates();
        window.WelcomeCheckTime = checkTime;
        starting = window.StartAsync(null, showsWelcome);
        Dispatcher.UIThread.RunJobs();
        return window.OwnedWindows.OfType<WelcomeWindow>().SingleOrDefault();
    }

    [Fact]
    public Task TheSplashScreenWaitsUntilAnUpdateIsDealtWith() => Run(async window => {
        var answer = new TaskCompletionSource();
        gitHub.Delay = answer.Task;
        // The offer doesn't wait for this.
        WelcomeWindow splash = Start(window, out Task starting, TimeSpan.FromHours(1));
        Button later = splash.FindControl<Button>("LaterButton");
        Assert.False(splash.IsReady);
        Assert.False(later.IsEffectivelyEnabled);

        answer.SetResult();
        WaitFor(() => splash.OwnedWindows.Count > 0);
        Assert.False(later.IsEffectivelyEnabled);
        var offer = Assert.IsType<UpdateWindow>(Assert.Single(splash.OwnedWindows));
        Click(offer.FindControl<Button>("LaterButton"));
        WaitFor(() => splash.IsReady);
        Assert.True(later.IsEffectivelyEnabled);
        Click(later);
        await starting;
        Assert.Empty(window.OwnedWindows);
    });

    [Theory]
    [InlineData("v9.0.0", null, "You have the latest version.")]
    [InlineData("v9.1.0", null, "Version 9.1.0 is available.")]
    [InlineData("v9.1.0", HttpStatusCode.ServiceUnavailable, "Couldn't check for a new version.")]
    public Task TheSplashScreenSaysWhatItFoundButNotTooSoon(
        string tag, HttpStatusCode? status, string expected) => Run(async window => {
        (gitHub.Tag, gitHub.Status) = (tag, status);
        // It isn't offered, as with a version that was put off.
        Updates().MarkOffered(new Update(Version.Parse(tag[1..]), "", "", null, null),
                              DateTime.UtcNow);
        var time = System.Diagnostics.Stopwatch.StartNew();
        WelcomeWindow splash = Start(window, out Task starting, TimeSpan.FromSeconds(1));
        var text = splash.FindControl<TextBlock>("CheckText");
        Assert.Equal("Checking for a new version", text.Text);
        var dots = splash.FindControl<TextBlock>("DotsText");
        var shown = new HashSet<string>();
        await WaitForTimer(() => {
            if(!splash.HasResult) shown.Add(dots.Text);
            return splash.IsReady;
        });
        Assert.True(time.Elapsed >= TimeSpan.FromSeconds(0.9));
        Assert.Equal(expected, text.Text);
        Assert.True(shown.Count > 1);
        Assert.False(dots.IsVisible);
        splash.Close();
        await starting;
    });

    [Fact]
    public Task ABadConnectionDoesNotHoldUpTheSplashScreen() => Run(async window => {
        gitHub.Delay = new TaskCompletionSource().Task;
        window.WelcomeCheckLimit = TimeSpan.FromMilliseconds(50);
        WelcomeWindow splash = Start(window, out Task starting);
        WaitFor(() => splash.IsReady);
        Assert.True(splash.IsReady);
        Click(splash.FindControl<Button>("LaterButton"));
        await starting;

        // It looks again at the next start.
        gitHub.Delay = Task.CompletedTask;
        splash = Start(window, out starting);
        WaitFor(() => splash.OwnedWindows.Count > 0);
        Click(((UpdateWindow)splash.OwnedWindows[0]).FindControl<Button>("SkipButton"));
        WaitFor(() => splash.IsReady);
        splash.Close();
        await starting;
    });

    // The app can go on being used if the splash screen is closed while it checks.
    [Fact]
    public Task AnUnwantedSplashScreenStaysAwayButUpdatesAreStillOffered() => Run(async window => {
        var answer = new TaskCompletionSource();
        gitHub.Delay = answer.Task;
        WelcomeWindow splash = Start(window, out Task starting);
        splash.FindControl<CheckBox>("HideBox").IsChecked = true;
        splash.Close();
        Assert.False(window.WindowSettings.ReadShowsWelcome());
        answer.SetResult();
        Click(WaitForUpdateWindow(window).FindControl<Button>("LaterButton"));
        await starting;

        gitHub.Tag = "v9.2.0";
        Assert.Null(Start(window, out starting));
        Click(WaitForUpdateWindow(window).FindControl<Button>("LaterButton"));
        await starting;

        // --welcome shows it anyway, and leaves it unwanted.
        splash = Start(window, out starting, showsWelcome: true);
        Assert.NotNull(splash);
        WaitFor(() => splash.IsReady);
        splash.Close();
        await starting;
        Assert.False(window.WindowSettings.ReadShowsWelcome());
    }, window => window.WindowSettings = new WindowSettings(Path.Combine(folder, "settings")));

    [Fact]
    public Task RecoveryComesBeforeTheUpdateAndTheSplashScreen() => Run(async window => {
        using(var store = new RecoveryStore(RecoveryFolder)) {
            store.Keep(null, File.ReadAllBytes(ScriptPath));
        }
        Assert.Null(Start(window, out Task starting));
        Assert.Empty(gitHub.Requests);
        var question = (MessageWindow)Assert.Single(window.OwnedWindows);
        Click(Find<Button>(question, b => b.Content as string == "Discard")[0]);
        WaitFor(() => window.OwnedWindows.OfType<WelcomeWindow>().Any());
        var splash = (WelcomeWindow)Assert.Single(window.OwnedWindows);
        WaitFor(() => splash.OwnedWindows.Count > 0);
        Click(((UpdateWindow)splash.OwnedWindows[0]).FindControl<Button>("LaterButton"));
        WaitFor(() => splash.IsReady);
        splash.Close();
        await starting;
    }, UseRecovery);

    // The answer comes when there is no window left to offer it over.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task TheAppCanBeClosedWhileItChecks(bool hasSplash) => Session.Dispatch(async () => {
        var answer = new TaskCompletionSource();
        gitHub.Delay = answer.Task;
        var settings = new WindowSettings(Path.Combine(folder, "settings"));
        if(!hasSplash) settings.HideWelcome();
        var window = new MainWindow(new HttpClient(server), Keys, player, mixPlayer,
                                    Path.Combine(folder, "speech")) { WindowSettings = settings };
        window.Show();
        Assert.Equal(hasSplash, Start(window, out Task starting) is not null);
        window.Close();
        answer.SetResult();
        WaitFor(() => starting.IsCompleted);
        await starting;
        Assert.True(Updates().ShouldOffer(new Update(new Version(9, 1, 0), "", "", null, null),
                                          DateTime.UtcNow));
        return true;
    }, default);

    [Fact]
    public Task AnUpdateCanBeInstalledFromTheSplashScreen() => Session.Dispatch(async () => {
        bool canStart = false;
        var window = new MainWindow(new HttpClient(server), Keys, player, mixPlayer,
                                    Path.Combine(folder, "speech")) {
            IsInstalled = true,
            StartSetup  = _ => canStart,
        };
        window.Show();
        WelcomeWindow splash = Start(window, out Task starting);
        void Install() {
            WaitFor(() => splash.OwnedWindows.Count > 0);
            Click(((UpdateWindow)splash.OwnedWindows[0]).FindControl<Button>("InstallButton"));
        }
        Install();
        WaitFor(() => splash.OwnedWindows.OfType<MessageWindow>().Any());
        Click(Find<Button>((MessageWindow)splash.OwnedWindows[0])[0]);
        WaitFor(() => splash.IsReady);
        splash.Close();
        await starting;

        canStart = true;
        gitHub.Tag = "v9.2.0";
        splash = Start(window, out starting);
        Install();
        WaitFor(() => starting.IsCompleted);
        await starting;
        Assert.False(window.IsVisible);
        return true;
    }, default);

    // Opens the tutorial in "window", as Help > Open Example Tutorial does.
    static void OpenTutorial(MainWindow window) {
        ClickMenu(window, "Open _Example Tutorial");
        DropChanges(window);
        WaitFor(() => window.IsTutorial);
        // The whole script has its rows, and can be heard.
        WaitFor(() => EntryBoxes(window).Length == window.Document.Entries.Count &&
                      !window.IsPreparing);
        Dispatcher.UIThread.RunJobs();
    }

    // Answers the question about saving changes, if there is one. Opening Script makes some.
    static void DropChanges(MainWindow window) {
        if(window.OwnedWindows.OfType<MessageWindow>().SingleOrDefault() is MessageWindow
               question) {
            Click(Find<Button>(question, b => b.Content as string == "Don't Save")[0]);
        }
    }

    // Selects the row that "box" is in, as clicking it in the tutorial does.
    static void SelectRow(TextBox box) {
        box.GetVisualAncestors().OfType<Control>().First(control => control.Focusable).Focus();
        Dispatcher.UIThread.RunJobs();
    }

    static Balloon BalloonOf(MainWindow window) => window.FindControl<Balloon>("TutorialBalloon");

    static string BalloonText(MainWindow window) {
        return BalloonOf(window).FindControl<TextBlock>("TipText").Text;
    }

    // Clicks the middle of "phrase" in "box", after scrolling to it.
    static void ClickPhrase(MainWindow window, TextBox box, string phrase) {
        box.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        TextPresenter words = box.GetVisualDescendants().OfType<TextPresenter>().First();
        Rect place = words.TextLayout.HitTestTextRange(box.Text.IndexOf(phrase), phrase.Length)
                          .First();
        Point point = words.TranslatePoint(place.Center, window).Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task TheSplashScreenOpensTheTutorialWithoutAFolder() {
        apiKey = null;
        return Run(async window => {
            gitHub.Tag = "v9.0.0";
            WelcomeWindow splash = Start(window, out Task starting);
            WaitFor(() => splash.IsReady);
            Click(splash.FindControl<Button>("OpenButton"));
            DropChanges(window);
            WaitFor(() => window.IsTutorial);
            await starting;
            Assert.True(window.IsTutorial);
            Assert.Equal("Example Tutorial - script2audio", window.Title);
            WaitFor(() => !window.FindControl<TextBlock>("Status").Text.StartsWith("Opening"));
            Assert.Equal("Opened the example tutorial",
                         window.FindControl<TextBlock>("Status").Text);
            Assert.Empty(window.FindControl<ItemsControl>("ProblemsList").Items);
            Assert.StartsWith("Welcome!", BalloonText(window));
        });
    }

    [Fact]
    public Task TheTourGoesThroughEveryStop() => Run(window => {
        OpenTutorial(window);
        Balloon balloon = BalloonOf(window);
        int count = new Tutorial(window.Document).Stops.Count;
        for(int i = 1; i <= count; i++) {
            Assert.Equal($"{i} of {count}", balloon.FindControl<TextBlock>("CountText").Text);
            Assert.True(balloon.IsVisible, BalloonText(window));
            var all = new Rect(balloon.TranslatePoint(default, window).Value, balloon.Bounds.Size);
            Assert.True(new Rect(window.ClientSize).Contains(all), $"{i}: {all}");
            Assert.True(balloon.Next.IsFocused);
            // It is only as big as what it says, wherever its tail goes.
            Size content = ((Control)balloon.FindControl<TextBlock>("TipText").Parent).Bounds.Size;
            Assert.InRange(balloon.Bounds.Height, content.Height, content.Height + 80);
            if(i < count) Press(window, PhysicalKey.Enter);
        }
        Click(balloon.Previous);
        Assert.Equal($"{count - 1} of {count}",
                     balloon.FindControl<TextBlock>("CountText").Text);
        Click(balloon.Next);
        Click(balloon.Next);
        var question = (MessageWindow)Assert.Single(window.OwnedWindows);
        Click(Find<Button>(question, b => b.Content as string == "Cancel")[0]);
        Assert.True(window.IsTutorial);
        return Task.CompletedTask;
    });

    // They are about the dialog of the tip, so the balloon goes while the panel has another.
    [Fact]
    public Task TheTourShowsTheTakes() => Run(window => {
        OpenTutorial(window);
        while(!BalloonText(window).StartsWith("The take that is used")) {
            Assert.NotEqual("Finish", BalloonOf(window).Next.Content);
            Press(window, PhysicalKey.Enter);
        }
        Assert.Equal("2 takes generated", window.TakesNote);
        StackPanel field = InPanel<StackPanel>(window, panel => panel.Name == "TakeField")[0];
        var outline = window.FindControl<Border>("TutorialOutline");
        Rect AreaOf(Control part) =>
            new(part.TranslatePoint(default, window).Value, part.Bounds.Size);
        Assert.True(outline.IsVisible);
        Assert.True(AreaOf(outline).Inflate(1).Contains(AreaOf(field)));
        Assert.False(AreaOf(BalloonOf(window)).Intersects(AreaOf(field)));

        SelectRow(EntryBoxes(window).First(box => box.Text.StartsWith("Old Tom: [slowly")));
        Assert.False(BalloonOf(window).IsVisible);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ClickingAPhraseShowsItsBalloonUntilTheScriptPlays() => Run(window => {
        OpenTutorial(window);
        TextBox cue = EntryBoxes(window).First(box => box.Text.StartsWith("{storm"));
        ClickPhrase(window, cue, "loop");
        Assert.StartsWith("Repeats the sound until", BalloonText(window));
        Assert.Equal("", BalloonOf(window).FindControl<TextBlock>("CountText").Text);
        Assert.Equal(cue.DataContext, window.FindControl<ContentControl>("EntryPanel").Content);

        // The braces and semicolons explain nothing.
        Press(window, PhysicalKey.Escape);
        Assert.False(BalloonOf(window).IsVisible);
        ClickPhrase(window, cue, ";");
        Assert.False(BalloonOf(window).IsVisible);

        var resume = window.FindControl<Button>("ContinueTourButton");
        Click(resume);
        Assert.True(BalloonOf(window).IsVisible);
        Click(window.FindControl<Button>("PlayMixButton"));
        Assert.True(window.IsMixPlaying);
        Assert.False(BalloonOf(window).IsVisible);
        Click(resume);
        Assert.False(window.IsMixPlaying);
        Assert.StartsWith("Repeats the sound until", BalloonText(window));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheTutorialIsHiddenWhileTheScriptPlays() => Run(async window => {
        OpenTutorial(window);
        Balloon balloon = BalloonOf(window);
        var play = window.FindControl<Button>("PlayMixButton");
        var scroller = window.FindControl<ScrollViewer>("ScriptScroller");
        Click(balloon.Next);
        Assert.StartsWith("These play the script", BalloonText(window));
        Click(balloon.Next);
        Assert.StartsWith("This opens the navigation pane", BalloonText(window));
        Click(balloon.Next);
        Assert.Equal("4 of 32", balloon.FindControl<TextBlock>("CountText").Text);
        string text = BalloonText(window);
        double offset = scroller.Offset.Y;

        Click(play);
        Assert.True(window.IsMixPlaying);
        Assert.False(balloon.IsVisible);
        // Only the balloon goes.
        Assert.True(window.FindControl<Border>("TutorialBar").IsEffectivelyVisible);
        Assert.NotEmpty(window.FindControl<TipMarks>("TutorialMarks").FindPhrases());
        // It starts at a heading, which takes no time, and scrolls when it leaves that. A click has
        // to come after that, or it would miss.
        Control first = window.RowOf(
            window.Document.Entries.First(entry => entry.Cue?.IsPause == true));
        await WaitForTimer(() => first.Classes.Contains("playing"));
        // Clicking a phrase now only moves the audio, a long way from the balloon.
        TextBox cue = EntryBoxes(window).Last(box => box.Text == "{pounding; wait}");
        ClickPhrase(window, cue, "wait");
        Assert.True(window.IsMixPlaying);
        Assert.False(balloon.IsVisible);
        Assert.NotEqual(offset, scroller.Offset.Y);

        Click(play);
        Assert.False(window.IsMixPlaying);
        Assert.True(balloon.IsVisible);
        Assert.Equal(text, BalloonText(window));
        Assert.Equal(offset, scroller.Offset.Y);
        // Play still goes on from where it was paused.
        Assert.Equal(cue.DataContext, window.FindControl<ContentControl>("EntryPanel").Content);

        // One that the user has closed stays closed.
        Press(window, PhysicalKey.Escape);
        Click(play);
        Click(play);
        Assert.False(window.IsMixPlaying);
        Assert.False(balloon.IsVisible);
    });

    [Fact]
    public Task NothingInTheTutorialCanBeChanged() => Run(window => {
        OpenTutorial(window);
        byte[] before = ScriptDocumentFile.Write(window.Document);
        string installed = ExampleScript.PathIn(
            Path.Combine(AppContext.BaseDirectory, "docs", "example"));
        byte[] file = File.ReadAllBytes(installed);
        void AssertSame(string after) {
            Dispatcher.UIThread.RunJobs();
            Assert.True(before.AsSpan().SequenceEqual(ScriptDocumentFile.Write(window.Document)),
                        after);
        }

        TextBox[] boxes = Find<TextBox>(window, box => box.Classes.Contains("page"));
        Assert.True(boxes.Length > window.Document.Entries.Count + 10);
        foreach(TextBox box in boxes) {
            Assert.False(box.Focus());
            SelectRow(box);
            Type(window, "{ x");
            foreach(PhysicalKey key in new[] { PhysicalKey.Backspace, PhysicalKey.Delete,
                                               PhysicalKey.Enter, PhysicalKey.Tab }) {
                SelectRow(box);
                Press(window, key);
                Assert.False(window.FocusManager.GetFocusedElement() is TextBox, $"{key}");
            }
            SelectRow(box);
            AssertSame(box.Text);
            // Whatever could change it in the panel is off, and the rest works.
            Assert.All(InPanel<TextBox>(window, b => b.IsEffectivelyEnabled),
                       b => Assert.True(b.IsReadOnly));
            Assert.All(InPanel<ComboBox>(window), list => {
                Assert.False(list.IsHitTestVisible);
                Assert.DoesNotContain(list.GetSelfAndVisualDescendants().OfType<InputElement>(),
                                      part => part.Focusable);
            });
            Assert.All(InPanel<Button>(window, b => b.IsEffectivelyEnabled),
                       b => Assert.True(b.Content as string == "Edit" ||
                                        b.FindAncestorOfType<PlayButtons>() is not null ||
                                        b.FindAncestorOfType<TextBox>() is not null ||
                                        b.FindAncestorOfType<ComboBox>() is not null, $"{b}"));
        }

        SelectRow(EntryBoxes(window)[3]);
        EntryBoxes(window)[3].SelectAll();
        foreach(PhysicalKey key in new[] { PhysicalKey.X, PhysicalKey.V, PhysicalKey.Z,
                                           PhysicalKey.Y, PhysicalKey.S, PhysicalKey.G,
                                           PhysicalKey.H, PhysicalKey.F, PhysicalKey.R,
                                           PhysicalKey.Slash }) {
            window.KeyPressQwerty(key, RawInputModifiers.Control);
            window.KeyReleaseQwerty(key, RawInputModifiers.Control);
            AssertSame(key.ToString());
            Assert.Empty(window.OwnedWindows);
        }
        Assert.Contains("can't be changed", window.FindControl<TextBlock>("Status").Text);
        Press(window, PhysicalKey.F3);
        Assert.False(window.FindControl<FindBar>("FindBar").IsVisible);

        TextBox last = EntryBoxes(window)[^2];
        last.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        Point margin = last.TranslatePoint(new Point(last.Bounds.Width - 12, 20), window).Value;
        window.MouseDown(margin, MouseButton.Left);
        window.MouseUp(margin, MouseButton.Left);
        AssertSame("the margin");

        foreach(Button add in Find<Button>(window, b => (b.Content as string)?.StartsWith("Add ")
                                                        == true)) {
            Assert.False(add.IsEffectivelyEnabled);
        }
        Assert.False(window.GetVisualDescendants().OfType<Menu>().Single().Items
                           .OfType<MenuItem>().Single(i => (string)i.Header == "_Append")
                           .IsEnabled);
        Assert.Equal(file, File.ReadAllBytes(installed));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheTutorialPlaysButNeverAsksForSpeech() => Run(window => {
        OpenTutorial(window);
        int CountSpeech() => server.Requests.Count(request => request.Method == "POST");
        int before = CountSpeech();
        Button Play() => InPanel<PlayButtons>(window)[0].FindControl<Button>("PlayButton");

        SelectRow(EntryBoxes(window).First(box => box.Text.StartsWith("Narrator")));
        Click(Play());
        WaitFor(() => player.Playing is not null);
        SelectRow(EntryBoxes(window).First(box => box.Text == "{knock}"));
        Assert.Null(player.Playing);
        Click(Play());
        WaitFor(() => player.Playing is not null);

        SelectRow(LineBoxes<VoiceEntry>(window)[0]);
        Assert.False(Play().IsEffectivelyEnabled);
        Click(Play());
        Assert.Null(player.Playing);
        Assert.False(window.FindControl<Button>("GenerateButton").IsEffectivelyEnabled);
        Assert.Equal(before, CountSpeech());
        return Task.CompletedTask;
    });

    [Fact]
    public Task LeavingTheTutorialMakesItAnOrdinaryScript() => Run(async window => {
        OpenTutorial(window);
        Click(window.FindControl<Button>("EndTutorialButton"));
        var question = (MessageWindow)Assert.Single(window.OwnedWindows);
        Click(Find<Button>(question, b => b.Content as string == "Close the Example")[0]);
        Assert.False(window.IsTutorial);
        Assert.False(BalloonOf(window).IsVisible);
        Assert.StartsWith("Untitled", window.Title);

        // This is what choosing a folder for the copy does.
        OpenTutorial(window);
        Assert.True(await window.OpenExampleInAsync(Path.Combine(folder, "copy")));
        Assert.False(window.IsTutorial);
        Assert.False(BalloonOf(window).IsVisible);
        Assert.StartsWith("example_script.s2a", window.Title);
        TextBox box = EntryBoxes(window).First(b => b.Text.StartsWith("Narrator"));
        Enter(box, box.Text.Length);
        Type(window, "!");
        Assert.EndsWith("!", box.Text);
        Assert.True(InPanel<CheckBox>(window, b => b.Name == "BookmarkBox")[0]
                    .IsEffectivelyEnabled);
    });

    [Fact]
    public Task TheExampleCanBePlayedWithoutAKey() {
        apiKey = null;
        return Run(async window => {
            string parent = Path.Combine(folder, "example");
            Assert.True(await window.OpenExampleInAsync(parent));
            // Everything goes in a folder of its own there.
            string target = Path.Combine(parent, "script2audio-Example");
            Assert.Equal([target], Directory.GetFileSystemEntries(parent));
            Assert.True(Directory.Exists(Path.Combine(target, "sounds")));
            Assert.Equal("The Keeper of Gull Rock", window.Document.CleanTitle);
            Assert.Empty(window.FindControl<ItemsControl>("ProblemsList").Items);
            Assert.All(window.Document.Entries.Where(entry => entry.IsDialog),
                       entry => Assert.True(entry.WasGenerated));

            // It asks before it replaces the user's version of it.
            string path = Path.Combine(target, "example_script.s2a");
            foreach(string answer in new[] { "Cancel", "Replace" }) {
                File.WriteAllText(path, "mine");
                Task<bool> opening = window.OpenExampleInAsync(parent);
                Dispatcher.UIThread.RunJobs();
                MessageWindow question = window.OwnedWindows.OfType<MessageWindow>().Single();
                Click(Find<Button>(question, b => b.Content as string == answer).Single());
                Assert.Equal(answer == "Replace", await opening);
                Assert.Equal(answer == "Cancel", File.ReadAllText(path) == "mine");
            }
        });
    }

    [Fact]
    public async Task EveryStartLooksButOffersTheSameUpdateOnceADay() {
        void UseUpdates(MainWindow window) => window.Updates = Updates();

        // Starts the app, and checks that it looks but offers nothing.
        Task StartQuietly(int requests) => Run(window => {
            WaitFor(() => gitHub.Requests.Count == requests);
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(window.OwnedWindows);
            return Task.CompletedTask;
        }, UseUpdates);

        // Starts the app, and checks that it offers an update.
        Task StartWithOffer(string version) => Run(window => {
            UpdateWindow offer = WaitForUpdateWindow(window);
            Assert.Equal($"script2audio {version} is available.",
                         offer.FindControl<TextBlock>("HeadingText").Text);
            Click(offer.FindControl<Button>("LaterButton"));
            return Task.CompletedTask;
        }, UseUpdates);

        gitHub.Tag = "v9.0.0";
        await StartQuietly(1);
        gitHub.Tag = "v9.1.0";
        await StartWithOffer("9.1.0");
        await StartQuietly(3);
        gitHub.Tag = "v9.2.0";
        await StartWithOffer("9.2.0");
        await StartQuietly(5);
    }

    [Fact]
    public Task TheNotesOfAnUpdateAreFormatted() => Run(window => {
        const string notes = "For Windows.\n\n## New\n\n- **Pitch** makes a voice *higher*.\n" +
                             "- Exports `FLAC`.\n\n<!-- Hidden. -->\n" +
                             "**Full Changelog**: https://github.com/o/r/compare/v1.1.0...v1.2.0" +
                             "\n\n[A file](file:///C:/x.txt)";
        var update = new Update(new Version(9, 1, 0), notes, "", null, null);
        var offer = new UpdateWindow(update, Updates(), isInstalled: true);
        offer.Show(window);
        var view = offer.FindControl<MarkdownView>("NotesView");
        SelectableTextBlock[] blocks = Find<SelectableTextBlock>(view);
        string shown = string.Join("\n", blocks.Select(block => Words(block.Inlines)));
        foreach(string words in new[] { "For Windows.", "New", "Pitch", "higher", "FLAC",
                                        "Full Changelog", "v1.1.0...v1.2.0", "A file" }) {
            Assert.Contains(words, shown);
        }
        foreach(string mark in new[] { "##", "**", "- ", "`", "Hidden", "[" }) {
            Assert.DoesNotContain(mark, shown);
        }

        SelectableTextBlock heading = blocks.Single(block => Words(block.Inlines) == "New");
        Assert.True(heading.FontSize > blocks[0].FontSize);
        Assert.Contains(blocks.SelectMany(block => block.Inlines),
                        inline => inline is Bold bold && Words(bold.Inlines) == "Pitch");
        // The address of a file is never a link.
        HyperlinkButton link = Assert.Single(Find<HyperlinkButton>(view));
        Assert.Equal("https://github.com/o/r/compare/v1.1.0...v1.2.0", link.NavigateUri.ToString());
        offer.Close();
        return Task.CompletedTask;

        // What "inlines" say, with the words of links.
        static string Words(InlineCollection inlines) => string.Concat(inlines.Select(inline =>
            inline switch {
                Run run                                        => run.Text,
                Span span                                      => Words(span.Inlines),
                LineBreak                                      => "\n",
                InlineUIContainer { Child: HyperlinkButton b } => ((TextBlock)b.Content).Text,
                _                                              => "",
            }));
    });

    [Fact]
    public Task TheReleaseNotesOfEveryVersionCanBeRead() => Run(async window => {
        // 9.1.0 is offered first, as the window opens.
        Click(WaitForUpdateWindow(window).FindControl<Button>("LaterButton"));
        ClickMenu(window, "_Release Notes…");
        var notes = Assert.IsType<ReleaseNotesWindow>(Assert.Single(window.OwnedWindows));
        await notes.Listing;
        Dispatcher.UIThread.RunJobs();
        Assert.False(notes.FindControl<TextBlock>("StatusText").IsVisible);
        string[] headings = Find<SelectableTextBlock>(notes, text => text.FontSize == 20)
            .Select(text => text.Text).ToArray();
        Assert.Equal(["script2audio 9.1.0", "script2audio 9.0.0 (you have this one)",
                      "script2audio 8.0.0"], headings);
        MarkdownView[] views = Find<MarkdownView>(notes);
        Assert.Equal(["Plays faster.", "## New\n\n- **Loops** play.", "(No notes were given.)"],
                     views.Select(view => view.Markdown));
        Click(notes.FindControl<Button>("CloseButton"));
        Assert.Empty(window.OwnedWindows);

        // Without GitHub, it says why.
        gitHub.Status = HttpStatusCode.ServiceUnavailable;
        ClickMenu(window, "_Release Notes…");
        notes = Assert.IsType<ReleaseNotesWindow>(Assert.Single(window.OwnedWindows));
        await notes.Listing;
        Assert.StartsWith("Couldn't get the release notes from GitHub.",
                          notes.FindControl<TextBlock>("StatusText").Text);
        Assert.Empty(Find<MarkdownView>(notes));
        notes.Close();
    }, window => window.Updates = Updates());

    [Fact]
    public Task ASkippedUpdateIsOfferedOnlyWhenAskedFor() => Run(window => {
        Click(WaitForUpdateWindow(window).FindControl<Button>("SkipButton"));
        Assert.Empty(window.OwnedWindows);
        Assert.True(Updates().IsSkipped(new Update(new Version(9, 1, 0), "", "", null, null)));

        ClickMenu(window, "Check for _Updates…");
        Click(WaitForUpdateWindow(window).FindControl<Button>("LaterButton"));
        Assert.Empty(window.OwnedWindows);
        return Task.CompletedTask;
    }, window => window.Updates = Updates());

    [Fact]
    public Task InstallNowDownloadsAndRunsTheSetup() {
        var started = new List<string>();
        bool canStart = false;
        return Run(window => {
            UpdateWindow offer = WaitForUpdateWindow(window);
            Button install = offer.FindControl<Button>("InstallButton");
            Assert.Equal("Install Now", install.Content);
            Click(install);
            // Opening the script chose a voice for Tom, so it asks about that first.
            WaitFor(() => window.OwnedWindows.OfType<MessageWindow>().Any());
            var question = window.OwnedWindows.OfType<MessageWindow>().Single();
            Click(Find<Button>(question, b => b.Content as string == "Cancel")[0]);
            Assert.Empty(started);

            ClickMenu(window, "Check for _Updates…");
            Click(WaitForUpdateWindow(window).FindControl<Button>("InstallButton"));
            WaitFor(() => window.OwnedWindows.OfType<MessageWindow>().Any());
            question = window.OwnedWindows.OfType<MessageWindow>().Single();
            Click(Find<Button>(question, b => b.Content as string == "Don't Save")[0]);
            string setup = Assert.Single(started);
            Assert.Equal("Script2Audio-Setup-9.1.0-win-x64.exe", Path.GetFileName(setup));
            Assert.Equal(gitHub.Setup, File.ReadAllBytes(setup));
            // The setup couldn't be started here, so the window stays open.
            Assert.StartsWith("The setup couldn't be started.", Message(window));
            Assert.True(window.IsVisible);
            return Task.CompletedTask;
        }, window => {
            window.Updates = Updates();
            window.IsInstalled = true;
            window.StartSetup = setup => {
                started.Add(setup);
                return canStart;
            };
        });
    }

    string RecoveryFolder => Path.Combine(folder, "recovery");

    string[] RecoveryFiles => Directory.Exists(RecoveryFolder)
        ? Directory.GetFiles(RecoveryFolder, "*.s2a") : [];

    // Leaves a copy of unsaved changes behind, as an app that crashes does.
    void LeaveBehind(string scriptPath, string script) {
        using var store = new RecoveryStore(RecoveryFolder);
        Assert.True(store.Keep(scriptPath, System.Text.Encoding.UTF8.GetBytes(script)));
    }

    // Answers the question about what was left behind.
    static bool Answer(MainWindow window, string button) {
        Task<bool> offer = window.OfferRecoveryAsync();
        Dispatcher.UIThread.RunJobs();
        var question = (MessageWindow)Assert.Single(window.OwnedWindows);
        Click(Find<Button>(question, b => b.Content as string == button)[0]);
        Assert.Empty(window.OwnedWindows);
        return offer.Result;
    }

    void UseRecovery(MainWindow window) {
        window.Recovery = new RecoveryStore(RecoveryFolder);
        window.RecoveryDelay = TimeSpan.FromMilliseconds(50);
    }

    [Fact]
    public Task UnsavedChangesAreKeptUntilTheyAreSaved() => Run(async window => {
        Task<bool> save = window.SaveFileAsync(ScriptPath);
        WaitFor(() => save.IsCompleted);
        Assert.Empty(RecoveryFiles);

        Enter(window, 2, 8);
        Type(window, " Yes.");
        // Timers only go off while the GUI's thread isn't held up, so WaitFor won't do.
        for(int i = 0; i < 500 && RecoveryFiles.Length == 0; i++) await Task.Delay(10);
        Assert.Contains("Yes.", File.ReadAllText(RecoveryFiles.Single()));
        Assert.DoesNotContain("Yes.", File.ReadAllText(ScriptPath));

        Assert.True(await window.SaveFileAsync(ScriptPath));
        Assert.Empty(RecoveryFiles);
    }, UseRecovery);

    [Fact]
    public async Task ChangesThatAreNotWantedAreNotKept() {
        await Run(window => {
            // Opening the script chose a voice for Tom, which is a change.
            Assert.Single(RecoveryFiles);
            return Task.CompletedTask;
        }, UseRecovery);
        // Run closed the window with Don't Save.
        Assert.Empty(RecoveryFiles);
    }

    [Fact]
    public Task RecoveredChangesAreNotSavedYet() => Run(window => {
        string script = Text(window).Replace("Me.", "Recovered.");
        LeaveBehind(ScriptPath, script);
        Assert.True(Answer(window, "Recover"));
        Assert.Equal(script, Text(window));
        Assert.True(window.IsModified);
        Assert.StartsWith("*a.s2a", window.Title);
        Assert.DoesNotContain("Recovered.", File.ReadAllText(ScriptPath));
        // The window now has the only copy.
        Assert.Equal(script, File.ReadAllText(Assert.Single(RecoveryFiles)));
        return Task.CompletedTask;
    }, UseRecovery);

    [Fact]
    public Task ANewScriptIsRecoveredWithItsMistakes() => Run(window => {
        LeaveBehind(null, "T\n\nVoices\n\nA: Amina; speed=fast\n\nScript\n\nB: {Hi\n");
        Assert.True(Answer(window, "Recover"));
        Assert.Contains("speed=fast", Text(window));
        Assert.StartsWith("*Untitled", window.Title);
        Assert.Null(window.Folder);
        return Task.CompletedTask;
    }, UseRecovery);

    [Fact]
    public Task DiscardDeletesTheCopyAndLaterKeepsIt() => Run(window => {
        string before = Text(window);
        LeaveBehind(ScriptPath, "T\n");
        Assert.Equal(2, RecoveryFiles.Length);
        Assert.False(Answer(window, "Later"));
        Assert.Equal(2, RecoveryFiles.Length);
        Assert.False(Answer(window, "Discard"));
        Assert.Single(RecoveryFiles);
        Assert.False(window.OfferRecoveryAsync().Result);
        Assert.Equal(before, Text(window));
        return Task.CompletedTask;
    }, UseRecovery);

    [Fact]
    public Task ADamagedCopyIsReportedAndKept() => Run(window => {
        using(var store = new RecoveryStore(RecoveryFolder)) store.Keep(null, [0xFF, 0xFE, 0xFF]);
        Task<bool> offer = window.OfferRecoveryAsync();
        Dispatcher.UIThread.RunJobs();
        Click(Find<Button>((MessageWindow)window.OwnedWindows.Single())[0]);
        Assert.StartsWith("The changes couldn't be recovered.", Message(window));
        Assert.False(offer.Result);
        Assert.Equal(2, RecoveryFiles.Length);
        return Task.CompletedTask;
    }, UseRecovery);

    [Fact]
    public Task ACrashKeepsTheChangesAndSaysSo() => Run(async window => {
        var messages = new List<string>();
        int exits = 0;
        CrashHandler crashes = null;
        crashes = new CrashHandler(Path.Combine(folder, "crashes"), message => {
            messages.Add(message);
            // What goes wrong while the message is shown doesn't show another.
            crashes.Handle(new InvalidOperationException("again"));
        }, () => exits++) { KeepChanges = window.KeepChanges };
        window.Document.Title = "Changed just now";
        // An error on another thread is reported by this one.
        await Task.Run(() => crashes.Handle(new InvalidOperationException("boom")));
        string message = Assert.Single(messages);
        Assert.Contains("Your unsaved changes were kept.", message);
        Assert.Contains("boom", message);
        Assert.Contains(Assert.Single(Directory.GetFiles(Path.Combine(folder, "crashes"))),
                        message);
        Assert.Equal(1, exits);
        Assert.StartsWith("Changed just now", File.ReadAllText(Assert.Single(RecoveryFiles)));
    }, UseRecovery);

    [Fact]
    public Task AnErrorWhileClosingDoesNotLoseTheChanges() => Run(_ => {
        // Run couldn't close its own window a second time.
        var window = new MainWindow(new HttpClient(server), Keys, player, mixPlayer,
                                    Path.Combine(folder, "speech"));
        UseRecovery(window);
        window.Show();
        window.Document.Title = "Changed just now";
        // It has to come out of Close, for Main to catch, rather than be put off until later.
        window.Closing += (_, _) => throw new Exception("boom");
        Assert.Throws<Exception>(window.Close);
        // Then the crash handler does this, even though the window may have closed by now.
        Assert.True(window.KeepChanges());
        Assert.StartsWith("Changed just now", File.ReadAllText(Assert.Single(RecoveryFiles)));
        window.Recovery.Remove();
        // The app would end now. Here the window is still there, and mustn't make another copy.
        window.Recovery = null;
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(false, "Your latest changes couldn't be kept.")]
    [InlineData(null, "You had no unsaved changes.")]
    public Task ACrashSaysWhatHappenedToTheChanges(bool? isKept, string expected) =>
        Run(window => {
            string shown = null;
            new CrashHandler(folder, message => shown = message, () => { }) {
                KeepChanges = () => isKept,
            }.Handle(new Exception("boom"));
            Assert.Contains(expected, shown);

            // Keeping them can go wrong as well.
            new CrashHandler(folder, message => shown = message, () => { }) {
                KeepChanges = () => throw new Exception("too"),
            }.Handle(new Exception("boom"));
            Assert.Contains("Your latest changes couldn't be kept.", shown);
            return Task.CompletedTask;
        });

    // Script with comments: alone under the title and in the script, and as parts of a character
    // and a dialog.
    const string Commented = """
        The Visitor

        // About the script

        Voices

        Mara: Nadia
        // Tom is new.
        Tom: Victor

        Sounds

        door: door.mp3
        bell: bell.mp3

        Script

        // Act one

        // Mara is alone.
        Mara: [sad] Who's there?
        // Louder:
        Hello?

        {bell; under}

        Tom: Me.

        """;

    async Task OpenCommented(MainWindow window) {
        File.WriteAllText(ScriptPath, Commented.ReplaceLineEndings("\n"));
        Assert.True(await window.OpenFileAsync(ScriptPath));
        Dispatcher.UIThread.RunJobs();
    }

    // The boxes of the entries that are only comments.
    static TextBox[] CommentBoxes(MainWindow window) {
        return Find<TextBox>(window, box => box.Classes.Contains("line") &&
                                            box.DataContext is TextEntry { IsComment: true });
    }

    // Presses Ctrl+/ as a keyboard does that has "/" where "physical" is, or Ctrl+Shift+/ if
    // "isShifted" is true, for one that needs Shift for it.
    static void PressComment(MainWindow window, Key key = Key.Oem2,
                             PhysicalKey physical = PhysicalKey.Slash, string symbol = "/",
                             bool isShifted = false) {
        RawInputModifiers modifiers = RawInputModifiers.Control |
                                      (isShifted ? RawInputModifiers.Shift : 0);
        window.KeyPress(key, modifiers, physical, symbol);
        window.KeyRelease(key, modifiers, physical, symbol);
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task ACommentHasARowAndAPanelOfItsOwn() => Run(async window => {
        await OpenCommented(window);
        TextBox[] comments = CommentBoxes(window);
        Assert.Equal(["// About the script", "// Act one"], comments.Select(box => box.Text));
        Assert.All(comments, box => {
            Assert.Contains("comment", box.FindAncestorOfType<ContentPresenter>().Classes);
            Assert.Equal(FontStyle.Italic, box.FontStyle);
        });
        // A dialog with comments isn't dimmed, and has everything in the panel.
        TextBox dialog = EntryBoxes(window).Single(box => box.Text.Contains("Mara"));
        Assert.Equal(FontStyle.Normal, dialog.FontStyle);
        SelectRow(dialog);
        Assert.NotEmpty(InPanel<PlayButtons>(window));

        SelectRow(comments[1]);
        Assert.Empty(InPanel<PlayButtons>(window));
        Assert.Contains(InPanel<TextBlock>(window), text => text.Text == "Comment");
        Click(InPanel<Button>(window, button => button.Name == "UncommentButton").Single());
        Assert.Equal("Act one", window.Document.Entries[0].Text);
        Assert.Empty(InPanel<Button>(window, button => button.Name == "UncommentButton"));
        PressControl(window, PhysicalKey.Z);
        Assert.Equal(Commented, Text(window));
    });

    // However a keyboard makes a /, Ctrl and it comments out the entry, and does it again. Each is
    // one step to undo.
    [Theory]
    [InlineData(Key.Oem2, PhysicalKey.Slash, "/", false)]
    [InlineData(Key.Oem2, PhysicalKey.Slash, null, false)]
    [InlineData(Key.D7, PhysicalKey.Digit7, "/", true)]
    [InlineData(Key.Divide, PhysicalKey.NumPadDivide, "/", false)]
    public Task CtrlSlashCommentsOutAndBack(Key key, PhysicalKey physical, string symbol,
                                            bool isShifted) => Run(async window => {
        await OpenCommented(window);
        ScriptEntry dialog = window.Document.Entries[1];
        string before = dialog.Text;
        Enter(EntryBoxes(window).Single(box => box.DataContext == dialog), 3);
        PressComment(window, key, physical, symbol, isShifted);
        Assert.Equal("// // Mara is alone.\n// Mara: [sad] Who's there?\n// // Louder:\n// Hello?",
                     dialog.Text);
        Assert.True(dialog.IsComment);
        Assert.Contains("isn't spoken", window.FindControl<TextBlock>("Status").Text);
        PressComment(window, key, physical, symbol, isShifted);
        Assert.Equal(before, dialog.Text);
        PressControl(window, PhysicalKey.Z);
        Assert.True(dialog.IsComment);
        PressControl(window, PhysicalKey.Z);
        Assert.Equal(Commented, Text(window));
    });

    // Where the / key has something else, as ! on a French keyboard, it is only that.
    [Fact]
    public Task CtrlAndAnotherSignDoesNothing() => Run(async window => {
        await OpenCommented(window);
        Enter(window, 1);
        PressComment(window, Key.Oem2, PhysicalKey.Slash, "!");
        Assert.Equal(Commented, Text(window));
    });

    [Fact]
    public Task WhatTheScriptUsesCantBeCommentedOut() => Run(async window => {
        await OpenCommented(window);
        Enter(LineBoxes<VoiceEntry>(window)[0]);
        PressComment(window);
        Assert.Equal(Commented, Text(window));
        Assert.Contains("can't be commented out", window.FindControl<TextBlock>("Status").Text);
        // A sound that it doesn't use can be.
        Enter(LineBoxes<SoundEntry>(window)[0]);
        PressComment(window);
        Assert.Equal("// door: door.mp3", window.Document.Sounds[0].Text);
        Assert.Contains("\n\n// door: door.mp3\n\nbell: bell.mp3\n", Text(window));
    });

    // The Edit menu says which it does, and has the shortcut.
    [Fact]
    public Task TheEditMenuCommentsOutAndBack() => Run(async window => {
        await OpenCommented(window);
        MenuItem edit = window.GetVisualDescendants().OfType<Menu>().Single().Items
            .OfType<MenuItem>().Single(item => (string)item.Header == "_Edit");
        var item = window.FindControl<MenuItem>("CommentItem");
        string HeaderShown() {
            edit.IsSubMenuOpen = true;
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(item.GetVisualDescendants().OfType<TextBlock>(),
                            text => text.Text == "Ctrl+/");
            edit.IsSubMenuOpen = false;
            Dispatcher.UIThread.RunJobs();
            return (string)item.Header;
        }
        SelectRow(CommentBoxes(window)[1]);
        Assert.Equal("Unco_mment", HeaderShown());
        Enter(window, 2);
        Assert.Equal("Co_mment Out", HeaderShown());
        ClickMenu(window, "Co_mment Out");
        Assert.True(window.Document.Entries[2].IsComment);
    });

    // Typing in a script with many comments is as fast as in one without.
    [Fact]
    public Task CommentsDontSlowDownTyping() => Run(async window => {
        string longPath = Path.Combine(folder, "long.s2a");
        async Task<double> TimeTyping(Func<int, string> entry) {
            File.WriteAllText(longPath, "Long\n\nVoices\n\nTom: Victor\n\nScript\n\n" +
                                        string.Concat(Enumerable.Range(0, 300).Select(entry)));
            Assert.True(await window.OpenFileAsync(longPath));
            Dispatcher.UIThread.RunJobs();
            Enter(window, 0, 5);
            var time = System.Diagnostics.Stopwatch.StartNew();
            Type(window, "Hello there, how are you today?");
            return time.Elapsed.TotalSeconds;
        }
        await TimeTyping(i => $"Tom: This is line {i}.\n\n");
        double without = await TimeTyping(i => $"Tom: This is line {i}.\n\n");
        double with = await TimeTyping(i => $"// A note\nTom: This is line {i}.\n// More\n\n" +
                                            $"/* Tom: Not {i}. */\n\n");
        Assert.True(with < without * 2 + 0.5, $"{with} seconds with comments, {without} without");
    });

    static string Text(MainWindow window) {
        return System.Text.Encoding.UTF8.GetString(ScriptDocumentFile.Write(window.Document));
    }
}
