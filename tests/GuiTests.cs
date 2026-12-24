// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for the GUI, which run its real windows without a screen. They are only about what would do
// lasting harm: losing work, paying for speech that nobody asked for, or a broken update.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.CompilerServices;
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

        public override void Play(byte[] audio, bool loop = false, double? seconds = null,
                                  double rampStart = 0, double rampEnd = 0) {
            Playing = audio;
        }

        public override void Pause() {}

        public override void Resume() {}

        public override void Rewind() {}

        public override void Stop() => Playing = null;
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
        }, LongestWait));
    }

    // The key comes from the environment variable, except in tests that set apiKey to null.
    ApiKey Keys => new ApiKey(apiKey, Path.Combine(folder, "settings"), folder);

    string ScriptPath => Path.Combine(folder, "a.s2a");

    string UpdateFolder => Path.Combine(folder, "update");

    // Runs "test" in the GUI's thread, with a window showing Script. "prepare", if it isn't null,
    // is given the window before it opens.
    Task Run(Func<MainWindow, Task> test, Action<MainWindow> prepare = null) {
        return Session.Dispatch(async () => {
            File.WriteAllText(ScriptPath, Script.ReplaceLineEndings("\n"));
            var window = new MainWindow(new HttpClient(server), Keys, player, mixPlayer,
                                        Path.Combine(folder, "speech"));
            // A slow computer mustn't look like a bad connection.
            window.WelcomeCheckLimit = LongestWait;
            window.UpdateFolder = UpdateFolder;
            prepare?.Invoke(window);
            window.Show();
            // As StartAsync does, which only the tests about it call.
            _ = window.CheckForUpdatesQuietlyAsync();
            Assert.True(await window.OpenFileAsync(ScriptPath));
            Dispatcher.UIThread.RunJobs();
            await test(window);
            // This stops it watching for changes to the files of sounds, which would otherwise be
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

    static void Type(MainWindow window, string text) {
        foreach(char letter in text) {
            window.KeyTextInput(letter.ToString());
            Dispatcher.UIThread.RunJobs();
        }
    }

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

    // Another app's changes to a chapter must not be lost without asking, nor the user's own.
    [Fact]
    public Task SavingAsksBeforeItLosesWhatAnotherAppWrote() => Run(async window => {
        string chapter = Path.Combine(folder, "b.s2b");
        const string text = "## Storm\n[a.s2a]\n\nMara: Hi.\n";
        File.WriteAllText(chapter, text);
        File.AppendAllText(ScriptPath, "\n## [b.s2b]\n");
        Assert.True(await window.OpenFileAsync(chapter));
        Assert.Equal(ScriptPath, window.Files.ScriptPath);
        window.Document.Entries[^1].Words = "Mine.";
        File.WriteAllText(chapter, text.Replace("Hi.", "Theirs."));

        void Answer(string answer) {
            MessageWindow question = window.OwnedWindows.OfType<MessageWindow>().Single();
            Click(Find<Button>(question, b => b.Content as string == answer)[0]);
            Dispatcher.UIThread.RunJobs();
        }
        Task<bool> saving = window.SaveFileAsync(ScriptPath);
        Answer("Cancel");
        Assert.False(await saving);
        // Coming back to the window offers to reload the chapter.
        Answer("Keep Mine");
        Assert.Contains("Theirs.", File.ReadAllText(chapter));
        Assert.True(window.IsModified);

        saving = window.SaveFileAsync(ScriptPath);
        Answer("Save Anyway");
        Assert.True(await saving);
        Assert.Equal(text.Replace("Hi.", "Mine."), File.ReadAllText(chapter));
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

    static void PressControl(TopLevel window, PhysicalKey key,
                             RawInputModifiers more = RawInputModifiers.None) {
        window.KeyPressQwerty(key, RawInputModifiers.Control | more);
        window.KeyReleaseQwerty(key, RawInputModifiers.Control | more);
        Dispatcher.UIThread.RunJobs();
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

    // The buttons that play what is in the panel, or the voice in the dialog for choosing one.
    static Button SampleButton(Window window, string name) {
        return Find<Button>(window, b => b.Name == name && b.IsEffectivelyVisible).Single();
    }

    static Button PlayButton(Window window) => SampleButton(window, "PlayButton");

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

    // The colors of the bars beside the entries of the script, or of another section.
    static string[] Bars(MainWindow window) => Bars<ScriptEntry>(window);

    static string[] Bars<T>(MainWindow window) where T: TextEntry {
        WaitForMix(window);
        return Find<Border>(window, bar => bar.Classes.Contains("bar") && bar.DataContext is T)
            .Select(bar => ((ISolidColorBrush)bar.Background)?.Color.ToString()).ToArray();
    }

    const string RedBar = "#ffd93a3a", YellowBar = "#ffffd600";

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

    // Returns the number of the entry that is selected without the cursor in its text, or -1.
    static int SelectedEntry(MainWindow window) {
        Dispatcher.UIThread.RunJobs();
        return window.FocusManager.GetFocusedElement() is
            ContentPresenter { DataContext: ScriptEntry entry }
                ? window.Document.Entries.IndexOf(entry) : -1;
    }

    // Does the same as WaitFor for something that a timer does. Timers only run when nothing else
    // is.
    static async Task WaitForTimer(
        Func<bool> condition, [CallerArgumentExpression(nameof(condition))] string what = null) {
        var time = Stopwatch.StartNew();
        while(!condition()) {
            Assert.True(time.Elapsed < LongestWait, $"Waited too long for {what}");
            await Task.Delay(10);
            Dispatcher.UIThread.RunJobs();
        }
    }

    // Clicks one of the buttons that go to another part of the script.
    // Only something that will never happen takes this long, even on a slow computer.
    static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(2);

    // Lets the window work until "condition" is true, and fails if that never happens. "what" is
    // the condition as it is written, to say which one it was.
    static void WaitFor(Func<bool> condition,
                        [CallerArgumentExpression(nameof(condition))] string what = null) {
        var time = Stopwatch.StartNew();
        while(!condition()) {
            Assert.True(time.Elapsed < LongestWait, $"Waited too long for {what}");
            System.Threading.Thread.Sleep(1);
            Dispatcher.UIThread.RunJobs();
        }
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

    [Fact]
    public Task AnUpdateCanBeInstalledFromTheSplashScreen() => Session.Dispatch(async () => {
        bool canStart = false;
        var window = new MainWindow(new HttpClient(server), Keys, player, mixPlayer,
                                    Path.Combine(folder, "speech")) {
            IsInstalled  = true,
            StartSetup   = _ => canStart,
            UpdateFolder = UpdateFolder,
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
        // The whole script has its rows.
        WaitFor(() => EntryBoxes(window).Length == window.Document.Entries.Count);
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
    public Task TheNotesOfAnUpdateAreFormatted() => Run(window => {
        const string notes = "For Windows.\n\n## New\n\n- **Pitch** makes a voice *higher*.\n" +
                             "- Exports `FLAC`.\n\n<!-- Hidden. -->\n" +
                             "**Full Changelog**: https://github.com/o/r/compare/v1.1.0...v1.2.0" +
                             "\n\n[A file](file:///C:/x.txt)";
        var update = new Update(new Version(9, 1, 0), notes, "", null, null);
        var offer = new UpdateWindow(update, Updates(), isInstalled: true, UpdateFolder);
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
        // Part of it runs in the background and then needs this thread, which Result would hold up.
        WaitFor(() => offer.IsCompleted);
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
        // The first copy may be from before all of it was typed.
        await WaitForTimer(() => RecoveryFiles.Any(
            file => File.ReadAllText(file).Contains("Yes.")));
        Assert.Single(RecoveryFiles);
        Assert.DoesNotContain("Yes.", File.ReadAllText(ScriptPath));

        Assert.True(await window.SaveFileAsync(ScriptPath));
        Assert.Empty(RecoveryFiles);
    }, UseRecovery);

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

    static string Text(MainWindow window) {
        return System.Text.Encoding.UTF8.GetString(ScriptDocumentFile.Write(window.Document));
    }
}
