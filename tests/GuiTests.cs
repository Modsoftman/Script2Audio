// SPDX-License-Identifier: MIT
//
// Tests for the GUI, which run its real windows without a screen.

using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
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

        Mara: Nadia; directable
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

        public override bool CanControl => true;

        public override void Play(byte[] audio, bool loop = false, double? seconds = null) {
            (Playing, IsPaused, Loops, Seconds) = (audio, false, loop, seconds);
        }

        public override void Pause() => IsPaused = true;

        public override void Resume() => IsPaused = false;

        public override void Stop() => Playing = null;

        // Does what reaching the end of the audio does.
        public void Finish() {
            Stop();
            RaiseFinished();
        }
    }

    readonly FakeTaskAgi server = new();
    readonly SilentPlayer player = new();
    string apiKey = "key";

    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;

    // The session finds this by name.
    public static AppBuilder BuildAvaloniaApp() {
        return AppBuilder.Configure<GuiApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
    }

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    string ScriptPath => Path.Combine(folder, "a.s2a");

    // Runs "test" in the GUI's thread, with a window showing Script.
    Task Run(Func<MainWindow, Task> test) {
        return Session.Dispatch(async () => {
            File.WriteAllText(ScriptPath, Script.ReplaceLineEndings("\n"));
            var window = new MainWindow(new HttpClient(server), apiKey, player,
                                        Path.Combine(folder, "speech"));
            window.Show();
            Assert.True(await window.OpenFileAsync(ScriptPath));
            Dispatcher.UIThread.RunJobs();
            await test(window);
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

    static void Press(MainWindow window, PhysicalKey key) {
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
    public Task ShowsTheScriptAsText() => Run(window => {
        Assert.Equal(["Mara: [sad] Who's there? Hello?", "{bell; under}", "Tom: Me."],
                     EntryBoxes(window).Select(box => box.Text));
        Assert.False(window.FindControl<ContentControl>("EntryPanel").IsVisible);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ClickingAnEntryShowsItInThePanel() => Run(window => {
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
        Type(window, "[Sad; speed=1.25; pause=1] ");
        Assert.Equal("Tom: [Sad; speed=1.25; pause=1] Me.", box.Text);
        Assert.Equal("Sad", InPanel<TextBox>(window, b => b.Name == "MoodBox")[0].Text);
        Assert.Equal(["1.25", "", "", "1"], InPanel<ComboBox>(window, list => list.IsEditable)
                                                .Select(list => list.Text ?? ""));
        return Task.CompletedTask;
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
        Assert.Equal(["Mara: Nadia; directable", "Tom: Victor; directable"],
                     LineBoxes<VoiceEntry>(window).Select(b => b.Text));
        TextBox mara = Enter(LineBoxes<VoiceEntry>(window)[0], 4);
        Type(window, "h");
        Assert.Equal("Marah", InPanel<TextBox>(window, b => b.Name == "NameBox")[0].Text);
        Assert.StartsWith("Marah: [sad]", EntryBoxes(window)[0].Text);
        Click(InPanel<ToggleButton>(window, b => b.Content as string == "awe")[0]);
        InPanel<ComboBox>(window)[0].SelectedItem = "0.8";
        Assert.Equal("Marah: Nadia; directable; speed=0.8 [awe]", mara.Text);

        TextBox door = Enter(LineBoxes<SoundEntry>(window)[0]);
        InPanel<ComboBox>(window)[0].SelectedItem = "50";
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
        Assert.True(LineBoxes<SoundEntry>(window)[0].IsFocused);
        Assert.Equal("Mrs Gale: Sarah; directable", LineBoxes<VoiceEntry>(window)[2].Text);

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
        Enter(window, 1);
        Click(InPanel<Button>(window, b => b.Content as string == "Edit")[0]);
        Assert.True(LineBoxes<SoundEntry>(window)[1].IsFocused);
        Enter(window, 2);
        Click(InPanel<Button>(window, b => b.Content as string == "Edit")[0]);
        Assert.True(LineBoxes<VoiceEntry>(window)[1].IsFocused);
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
    public Task ChoosesDefaultVoicesAndCountsThatAsAChange() => Run(window => {
        Assert.Equal("Victor", window.Document.Voices[1].Voice);
        Assert.True(window.IsModified);
        Assert.StartsWith("*a.s2a", window.Title);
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

            Mara: Nadia; directable
            Old Tom: Victor; directable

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
        Assert.True(EntryBoxes(window)[0].IsFocused);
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
        window.KeyTextInput("Yes. ");
        Assert.StartsWith("Yes. ", words.Text);
        window.GetVisualDescendants().OfType<Button>().First().Focus();
        ClickMenu(window, "_Undo Typing");
        Assert.Equal("Tom: Me.", words.Text);
        ClickMenu(window, "Select _All");
        Assert.Equal("Tom: Me.", words.SelectedText);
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
        Assert.Contains("Tom: Victor; directable\n", File.ReadAllText(ScriptPath));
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
        Assert.Equal(["Amina", "Rupert"], Names(dialog)); // the English ones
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
        Assert.Equal("Tom: Victor; directable", LineBoxes<VoiceEntry>(window)[1].Text);
        Assert.Single(server.Requests, request => request.Url.EndsWith("/voices"));
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("Use This Voice")]
    [InlineData("Cancel")]
    public Task SelectingAVoicePlaysItsSampleUntilTheDialogCloses(string button) => Run(window => {
        VoiceWindow dialog = OpenVoices(window, 0);
        Assert.Null(player.Playing); // the voice the character has is only shown
        SetFilter(dialog, "LanguageFilter", "Any");
        SelectVoice(dialog, "Rupert");
        Assert.Equal(server.Audio, player.Playing);
        SelectVoice(dialog, "Nadia"); // who has no sample
        Assert.Null(player.Playing);
        Assert.False(ButtonOf(dialog, "▶ Play again").IsEffectivelyEnabled);

        // A sample is only downloaded once.
        SelectVoice(dialog, "Rupert");
        Click(ButtonOf(dialog, "▶ Play again"));
        Assert.Equal(server.Audio, player.Playing);
        Assert.Single(server.Requests, request => request.Url.EndsWith("/Rupert.mp3"));

        Click(ButtonOf(dialog, button));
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
        Assert.Equal("Mara: Rupert; directable", LineBoxes<VoiceEntry>(window)[0].Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ThePanelDescribesTheVoice() => Run(window => {
        string[] Shown() => InPanel<TextBlock>(window,
            text => text.Name is "VoiceSummary" or "VoiceDescription")
            .Select(text => text.Text).ToArray();
        TextBox mara = Enter(LineBoxes<VoiceEntry>(window)[0]);
        Assert.Equal(["Directable"], Shown());
        mara.Text = "Mara: amina";
        Assert.Equal(["Standard · Female · Middle Aged · English",
                      "Warm, inviting West African female voice"], Shown());
        mara.Text = "Mara: Nobody";
        Assert.Empty(Shown());
        return Task.CompletedTask;
    });

    static Button PlayButton(MainWindow window) {
        return InPanel<Button>(window, b => b.Name == "PlayButton")[0];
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
        player.Stop();
        Play();
        Assert.Equal(server.Audio, player.Playing);
        Assert.Equal(1, Generated());

        Words().Text = "Hello.";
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
        Click(PlayButton(window));
        Assert.Equal(1, Generated());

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

        // A sound has nothing to generate.
        Enter(window, 0);
        Assert.Empty(InPanel<Button>(window, b => b.Name == "PlayButton"));
        return Task.CompletedTask;
    });

    // The Play and Stop buttons of a sound or a cue.
    static Button[] SoundButtons(MainWindow window) {
        return InPanel<Button>(window, b => b.Name is "PlaySoundButton" or "StopSoundButton");
    }

    // What the first of those says, and whether the second can be used.
    static (string, bool) SoundState(MainWindow window) {
        Button[] buttons = SoundButtons(window);
        return (Find<TextBlock>(buttons[0], text => text.Opacity > 0).Single().Text,
                buttons[1].IsEnabled);
    }

    static readonly (string, bool) Stopped = ("▶ Play", false), Playing = ("❚❚ Pause", true),
                                   Paused = ("▶ Play", true);

    void PlaySound(MainWindow window) {
        Click(SoundButtons(window)[0]);
        WaitFor(() => player.Playing is not null);
    }

    [Fact]
    public Task ASoundPlaysPausesAndStops() => Run(window => {
        File.WriteAllBytes(Path.Combine(folder, "door.mp3"), FakeMp3.Clip(2));
        Enter(LineBoxes<SoundEntry>(window)[0]);
        Assert.Equal(Stopped, SoundState(window));
        PlaySound(window);
        Assert.True(SoundSampler.IsWav(player.Playing));
        Assert.False(player.Loops);
        Assert.Equal(Playing, SoundState(window));
        Click(SoundButtons(window)[0]);
        Assert.True(player.IsPaused);
        Assert.Equal(Paused, SoundState(window));
        Click(SoundButtons(window)[0]);
        Assert.False(player.IsPaused);
        Assert.Equal(Playing, SoundState(window));
        Click(SoundButtons(window)[1]);
        Assert.Null(player.Playing);
        Assert.Equal(Stopped, SoundState(window));

        PlaySound(window);
        player.Finish();
        Assert.Equal(Stopped, SoundState(window));

        // A new name makes no difference to it, but a new volume does, and so does leaving it.
        PlaySound(window);
        window.Document.Sounds[0].Name = "gate";
        Assert.Equal(Playing, SoundState(window));
        window.Document.Sounds[0].Volume = "50";
        Assert.Equal(Stopped, SoundState(window));
        Assert.Null(player.Playing);
        PlaySound(window);
        Enter(LineBoxes<SoundEntry>(window)[1]);
        Assert.Null(player.Playing);
        Assert.Equal(Stopped, SoundState(window));

        // This one's file doesn't exist.
        Click(SoundButtons(window)[0]);
        TextBlock status = window.FindControl<TextBlock>("Status");
        WaitFor(() => status.Text.StartsWith("Couldn't play the sound."));
        Assert.Contains("bell.mp3", status.Text);
        Assert.Equal(Stopped, SoundState(window));
        Assert.DoesNotContain(server.Requests, request => request.Url.EndsWith("/tts"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task DraggingTheBarTrimsASound() => Run(window => {
        // 125 frames of 24 ms are 3 seconds.
        File.WriteAllBytes(Path.Combine(folder, "door.mp3"), FakeMp3.Clip(125));
        TextBox door = Enter(LineBoxes<SoundEntry>(window)[0]);
        WaitFor(() => window.SoundLength is not null);
        Assert.Equal("3.00s", InPanel<TextBlock>(window, t => t.Name == "SoundLengthText")[0].Text);
        TrimBar bar = InPanel<TrimBar>(window)[0];
        Border[] grips = Find<Border>(bar, part => part.Classes.Contains("grip"));
        TextBox startBox = InPanel<TextBox>(window, b => b.Name == "TrimStartBox")[0];
        TextBox endBox = InPanel<TextBox>(window, b => b.Name == "TrimEndBox")[0];

        // Moves the pointer from the middle of "grip" by this part of the bar's whole length.
        void Drag(Border grip, double part) {
            Dispatcher.UIThread.RunJobs();
            double track = bar.Bounds.Width - 2 * grip.Bounds.Width;
            Point from = grip.TranslatePoint(grip.Bounds.WithX(0).Center, window).Value;
            window.MouseDown(from, MouseButton.Left);
            window.MouseMove(from + new Point(part * track / 2, 0));
            window.MouseMove(from + new Point(part * track, 0));
            window.MouseUp(from + new Point(part * track, 0), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }
        Drag(grips[0], 0.25);
        Assert.Equal("door: door.mp3; trim-start=0.75", door.Text);
        Assert.Equal("0.75", startBox.Text);
        Drag(grips[1], -0.5);
        Assert.Equal("door: door.mp3; trim-start=0.75; trim-end=1.5", door.Text);
        Assert.Equal("1.5", endBox.Text);

        // Neither end can pass the other, or the end of the bar.
        Drag(grips[1], -0.9);
        Assert.Equal("2.24", endBox.Text);
        Drag(grips[1], 2);
        Assert.Equal("door: door.mp3; trim-start=0.75", door.Text);

        grips[0].Focus();
        Press(window, PhysicalKey.ArrowRight);
        Assert.Equal("0.76", startBox.Text);
        Press(window, PhysicalKey.ArrowLeft);
        Press(window, PhysicalKey.ArrowLeft);
        Assert.Equal("0.74", startBox.Text);

        // Typing moves the grip, and a new trim stops the sound.
        PlaySound(window);
        Assert.True(SoundSampler.IsWav(player.Playing));
        startBox.Text = "1.5";
        Dispatcher.UIThread.RunJobs();
        Assert.Null(player.Playing);
        Assert.Equal((bar.Bounds.Width - 2 * grips[0].Bounds.Width) / 2, grips[0].Bounds.X, 1.0);

        // This one's file doesn't exist, so its length isn't known.
        Enter(LineBoxes<SoundEntry>(window)[1]);
        Assert.Equal("?", InPanel<TextBlock>(window, t => t.Name == "SoundLengthText")[0].Text);
        Assert.False(InPanel<TrimBar>(window)[0].IsEnabled);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ACuePlaysItsLoop() => Run(window => {
        File.WriteAllBytes(Path.Combine(folder, "bell.mp3"), FakeMp3.Clip(2));
        SoundCue cue = window.Document.Entries[1].Cue;
        Enter(window, 1);
        PlaySound(window);
        Assert.False(player.Loops);

        cue.Loop = true;
        Assert.Equal(Stopped, SoundState(window));
        PlaySound(window);
        Assert.Equal((true, null), (player.Loops, player.Seconds));
        cue.LoopSeconds = "5";
        Assert.Equal(Stopped, SoundState(window));
        PlaySound(window);
        Assert.Equal((true, 5), (player.Loops, player.Seconds));

        // A cue that stops a sound has nothing to play.
        cue.Stop = true;
        Assert.Empty(SoundButtons(window));
        Assert.Null(player.Playing);
        cue.Stop = false;
        Assert.Equal(Stopped, SoundState(window));
        Enter(window, 0);
        Assert.Empty(SoundButtons(window));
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
        Assert.Empty(SoundButtons(window));

        Click(Find<Button>(window, b => b.Content as string == "Add pause")[0]);
        ScriptEntry pause = window.Document.Entries[^1];
        Assert.Equal("{pause; seconds=1}", pause.Text);
        ComboBox seconds = InPanel<ComboBox>(window, b => b.Name == "PauseSeconds")[0];
        Assert.Equal("1", seconds.Text);
        seconds.Text = "12.38";
        Assert.Equal("{pause; seconds=12.38}", pause.Text);
        Assert.Empty(SoundButtons(window));
        Assert.Equal(BlueBar, Bars(window)[^1]);

        // Leaving it doesn't list it as a sound.
        Enter(window, 0);
        Assert.Equal(["door", "bell"], window.Document.Sounds.Select(sound => sound.Name));
        return Task.CompletedTask;
    });

    // The colors of the bars beside the entries of the script, or of another section.
    static string[] Bars(MainWindow window) => Bars<ScriptEntry>(window);

    static string[] Bars<T>(MainWindow window) where T: TextEntry {
        return Find<Border>(window, bar => bar.Classes.Contains("bar") && bar.DataContext is T)
            .Select(bar => ((ISolidColorBrush)bar.Background)?.Color.ToString()).ToArray();
    }

    [Fact]
    public Task BarsShowWhatNeedsGenerating() => Run(async window => {
        const string Blank = "Transparent", Blue = "#ff2f7de1", Red = "#ffd93a3a";
        // The cue is always red here, because its file isn't there.
        Enter(window, 0);
        Assert.Equal([Blank, Red, Blank], Bars(window));
        Click(PlayButton(window));
        Assert.Equal([Blue, Red, Blank], Bars(window));

        // It is red while it is out of date, whether or not it is the current entry.
        ScriptEntry mara = window.Document.Entries[0];
        mara.Words = "Who is it?";
        Assert.Equal([Red, Red, Blank], Bars(window));
        Enter(window, 2);
        Assert.Equal([Red, Red, Blank], Bars(window));
        mara.Words = "Who's there? Hello?";
        Assert.Equal([Blue, Red, Blank], Bars(window));
        mara.Speaker.Voice = "Rupert";
        Assert.Equal([Red, Red, Blank], Bars(window));

        // That is still known when the script is opened again.
        Assert.True(await window.SaveFileAsync(ScriptPath));
        Assert.True(await window.OpenFileAsync(ScriptPath));
        Assert.Equal([Red, Red, Blank], Bars(window));
        Enter(window, 0);
        Click(PlayButton(window));
        Assert.Equal([Blue, Red, Blank], Bars(window));

        // Words that match other speech on the way to something longer never had their own.
        Enter(window, 2);
        ScriptEntry tom = window.Document.Entries[2];
        tom.Text = mara.Text;
        Assert.Equal([Blue, Red, Blue], Bars(window));
        tom.Text += " You?";
        Assert.Equal([Blue, Red, Blank], Bars(window));
    });

    const string BlueBar = "#ff2f7de1", RedBar = "#ffd93a3a";

    [Fact]
    public Task TheBarOfACueShowsWhetherItIsReady() => Run(window => {
        string CueBar() => Bars(window)[1];
        Assert.Equal(RedBar, CueBar()); // the file isn't there

        // That is looked at again when the user comes back from another app.
        File.WriteAllBytes(Path.Combine(folder, "bell.mp3"), FakeMp3.Clip(2));
        var other = new Window();
        other.Show();
        window.Activate();
        Assert.Equal(BlueBar, CueBar());
        other.Close();

        // It isn't speech, so it doesn't have the mark for that.
        Assert.Empty(Find<TextBlock>(window, text => text.Classes.Contains("mark")));

        SoundCue cue = window.Document.Entries[1].Cue;
        cue.Volume = "loud";
        Assert.Equal(RedBar, CueBar());
        cue.Volume = "50";
        Assert.Equal(BlueBar, CueBar());
        window.Document.Sounds[1].TrimEnd = "-1";
        Assert.Equal(RedBar, CueBar());
        return Task.CompletedTask;
    });

    [Fact]
    public Task ACueThatStopsASoundHasTheBarOfTheOneThatStartedIt() => Run(window => {
        File.WriteAllBytes(Path.Combine(folder, "bell.mp3"), FakeMp3.Clip(2));
        ScriptDocument document = window.Document;
        document.Entries.Add(new ScriptEntry(document, "{bell; stop}"));
        document.Entries.Add(new ScriptEntry(document, "{bell; under}"));
        (string, string) StartAndStop() => (Bars(window)[1], Bars(window)[3]);
        Assert.Equal((BlueBar, BlueBar), StartAndStop());
        document.Entries[1].Cue.Volume = "loud";
        Assert.Equal((RedBar, RedBar), StartAndStop());
        Assert.Equal(BlueBar, Bars(window)[4]);
        document.Entries[1].Cue.Volume = "";
        document.Sounds[1].Path = "other.mp3";
        Assert.Equal((RedBar, RedBar), StartAndStop());

        // Without a start, only the sound matters.
        document.Entries.RemoveAt(1);
        Assert.Equal(RedBar, Bars(window)[2]);
        document.Sounds[1].Path = "bell.mp3";
        Assert.Equal(BlueBar, Bars(window)[2]);
        return Task.CompletedTask;
    });

    [Fact]
    public Task RedBarsShowMistakesInEverySection() => Run(window => {
        File.WriteAllBytes(Path.Combine(folder, "door.mp3"), FakeMp3.Clip(2));
        window.Document.Sounds[1].Volume = "50";
        Assert.NotEqual(RedBar, Bars<SoundEntry>(window)[0]);
        Assert.Equal(RedBar, Bars<SoundEntry>(window)[1]);
        // The current line has a bar of its own, but a mistake matters more.
        Enter(LineBoxes<SoundEntry>(window)[1]);
        Assert.Equal(RedBar, Bars<SoundEntry>(window)[1]);

        // A character's mistake shows on what they say, even if its speech was generated.
        Enter(window, 0);
        Click(PlayButton(window));
        Assert.Equal(BlueBar, Bars(window)[0]);
        window.Document.Entries[0].Pause = "-1";
        Assert.Equal(RedBar, Bars(window)[0]);
        window.Document.Entries[0].Pause = "";
        window.Document.Voices[1].Speed = "9";
        Assert.Equal(RedBar, Bars<VoiceEntry>(window)[1]);
        string[] bars = Bars(window);
        Assert.Equal((BlueBar, RedBar), (bars[0], bars[2]));
        return Task.CompletedTask;
    });

    [Fact]
    public Task MarksWhatWasGeneratedBefore() => Run(async window => {
        Enter(window, 2);
        Click(PlayButton(window));
        Assert.True(await window.OpenFileAsync(ScriptPath));
        Assert.Equal([window.Document.Entries[2]],
                     Find<TextBlock>(window, text => text.Classes.Contains("mark"))
                         .Select(text => text.DataContext));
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
    // generates the audio.
    GenerateWindow OpenGenerate(MainWindow window) {
        foreach(string name in new[] { "door.mp3", "bell.mp3" }) {
            File.WriteAllBytes(Path.Combine(folder, name), FakeMp3.Clip(2));
        }
        window.Document.Voices[1].Voice = "Rupert";
        ClickMenu(window, "_Generate Audio…");
        return window.OwnedWindows.OfType<GenerateWindow>().Single();
    }

    static string TextOf(GenerateWindow dialog, string name) {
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

    [Fact]
    public Task GeneratesTheWholeScript() => Run(window => {
        GenerateWindow dialog = OpenGenerate(window);
        // The moods count too, so this is "[sad] Who's there? Hello?" and "Me."
        Assert.Equal("2 dialogs must be generated, with 28 characters. That will use about 0.04 " +
                     "minutes of your TaskAGI quota. You have 282.75 minutes left this month.",
                     TextOf(dialog, "Summary"));
        Assert.Equal(["door: door.mp3\n'door' is never used in the script."], ProblemsOf(dialog));
        Assert.Equal(("Save as", AudioPath),
                     (TextOf(dialog, "FileLabel"), TextOf(dialog, "FileText")));
        Assert.Empty(SpeechRequests);

        Click(ButtonOf(dialog, "ProceedButton"));
        WaitFor(() => !ButtonOf(dialog, "ProceedButton").IsVisible);
        Assert.Equal("The audio is finished.", TextOf(dialog, "Summary"));
        Assert.Equal(2, SpeechRequests.Length);
        Assert.Equal([BlueBar, BlueBar, BlueBar], Bars(window));
        Assert.Equal(4 * 0.024, Tones.Length(Tones.Decode(File.ReadAllBytes(AudioPath)).Samples),
                     0.01);
        Click(ButtonOf(dialog, "CancelButton"));
        Assert.False(dialog.IsVisible);
        Assert.Equal($"Saved {AudioPath}", window.FindControl<TextBlock>("Status").Text);

        // Only what has changed is generated the next time.
        window.Document.Entries[2].Words = "Only me.";
        Assert.Equal(RedBar, Bars(window)[2]);
        dialog = OpenGenerate(window);
        Assert.StartsWith("1 dialog must be generated, with 8 characters.",
                          TextOf(dialog, "Summary"));
        Assert.Contains("replaces", TextOf(dialog, "FileLabel"));
        Click(ButtonOf(dialog, "ProceedButton"));
        WaitFor(() => !ButtonOf(dialog, "ProceedButton").IsVisible);
        Assert.Equal(3, SpeechRequests.Length);
        Click(ButtonOf(dialog, "CancelButton"));
        dialog = OpenGenerate(window);
        Assert.Contains("won't use any", TextOf(dialog, "Summary"));
        Click(ButtonOf(dialog, "CancelButton"));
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
        Assert.Equal("Step 1 of 2: generating the speech, 1 of 3 (Mara)",
                     TextOf(dialog, "StageText"));
        Assert.Equal(0, bar.Value);
        Assert.NotEqual(BlueBar, Bars(window)[0]);

        // The second request is held back too, from when it is sent.
        server.Sent = request => {
            if(request.Body.Contains("Me.")) server.Ready = second.Task;
        };
        first.SetResult();
        WaitFor(() => bar.Value > 0);
        Assert.Equal("Step 1 of 2: generating the speech, 2 of 3 (Tom)",
                     TextOf(dialog, "StageText"));
        Assert.Equal(25 / 38.0, bar.Value, 6);
        Assert.Equal("65%", TextOf(dialog, "PercentText"));
        string[] bars = Bars(window);
        Assert.Equal(BlueBar, bars[0]);
        Assert.NotEqual(BlueBar, bars[2]);

        Click(ButtonOf(dialog, "CancelButton"));
        Assert.False(dialog.IsVisible);
        Assert.Contains("cancelled", window.FindControl<TextBlock>("Status").Text);
        second.SetResult();
        WaitFor(() => Bars(window)[2] == BlueBar);
        bars = Bars(window);
        Assert.Equal([BlueBar, BlueBar, BlueBar], bars[..3]);
        Assert.NotEqual(BlueBar, bars[3]);
        Assert.Equal(2, SpeechRequests.Length);
        Assert.False(File.Exists(AudioPath));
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
        WaitFor(() => !ButtonOf(dialog, "ProceedButton").IsVisible);
        Assert.Empty(ProblemsOf(dialog));
        Assert.True(File.Exists(AudioPath));
        Click(ButtonOf(dialog, "CancelButton"));
        return Task.CompletedTask;
    });

    // The first of these is found by the main window, and the others only by reading the script as
    // the command line app does.
    [Fact]
    public Task WontGenerateAScriptWithMistakes() => Run(window => {
        window.Document.Voices[0].Speed = "9";
        ClickMenu(window, "_Generate Audio…");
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
        AssertMistake("Mara: Nobody; directable\nTaskAGI has no library voice");
        Assert.Empty(SpeechRequests);
        return Task.CompletedTask;
    });

    // The whole of one dialog's speech is there, and nothing else is needed from TaskAGI.
    [Fact]
    public async Task MixesWithoutAKeyIfAllTheSpeechIsThere() {
        await Run(window => {
            GenerateWindow dialog = OpenGenerate(window);
            Click(ButtonOf(dialog, "ProceedButton"));
            WaitFor(() => !ButtonOf(dialog, "ProceedButton").IsVisible);
            Click(ButtonOf(dialog, "CancelButton"));
            return Task.CompletedTask;
        });
        File.Delete(AudioPath);
        apiKey = null;
        await Run(window => {
            GenerateWindow dialog = OpenGenerate(window);
            Click(ButtonOf(dialog, "ProceedButton"));
            WaitFor(() => !ButtonOf(dialog, "ProceedButton").IsVisible);
            Assert.True(File.Exists(AudioPath));
            Click(ButtonOf(dialog, "CancelButton"));

            window.Document.Entries[2].Words = "Only me.";
            dialog = OpenGenerate(window);
            Assert.Contains(ApiKey.Missing, TextOf(dialog, "Summary"));
            Assert.False(ButtonOf(dialog, "ProceedButton").IsEnabled);
            Click(ButtonOf(dialog, "CancelButton"));
            return Task.CompletedTask;
        });
    }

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
    public Task StandardVoicesOnlyHaveTheMoodsOfTheButtons() => Run(window => {
        TextBox mara = Enter(LineBoxes<VoiceEntry>(window)[0]);
        TextBox mood = InPanel<TextBox>(window, b => b.Name == "MoodBox")[0];
        Assert.True(mood.IsEnabled);
        mara.Text = "Mara: Nobody [wry]";
        Dispatcher.UIThread.RunJobs();
        Assert.True(mood.IsEnabled); // it may be a voice that isn't known about

        mara.Text = "Mara: Amina [wry]";
        Dispatcher.UIThread.RunJobs();
        Assert.False(mood.IsEnabled);
        Assert.Equal("wry", mood.Text); // it isn't lost until another is chosen
        ToggleButton[] buttons = InPanel<ToggleButton>(window, b => b.DataContext is string);
        Assert.Equal(["happy", "sad", "angry", "fearful", "disgusted", "surprised", "whispering",
                      "awe"], buttons.Select(b => b.Content));
        Click(buttons[1]);
        Assert.Equal("Mara: Amina [sad]", mara.Text);

        // The same goes for what she says, though that can have the other tags too.
        TextBox line = Enter(window, 0);
        mood = InPanel<TextBox>(window, b => b.Name == "MoodBox")[0];
        Assert.False(mood.IsEnabled);
        Click(InPanel<ToggleButton>(window, b => b.Content as string == "laugh")[0]);
        Assert.StartsWith("Mara: [laugh] Who's", line.Text);

        // It follows the speaker, and the voice they have.
        window.Document.Voices[1].Voice = "Rupert";
        InPanel<ComboBox>(window, list => !list.IsEditable)[0].SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.StartsWith("Tom: [laugh]", line.Text);
        Assert.True(mood.IsEnabled);
        window.Document.Voices[1].Voice = "Amina";
        Dispatcher.UIThread.RunJobs();
        Assert.False(mood.IsEnabled);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheFiltersComeFromTheVoices() => Run(window => {
        VoiceWindow dialog = OpenVoices(window, 0);
        string[] Options(string filter) => dialog.FindControl<ComboBox>(filter).Items
            .Select(item => item.ToString()).ToArray();
        Assert.Equal(["Any", "Directable (2)", "Standard (2)"], Options("TypeFilter"));
        Assert.Equal(["Any", "Female (1)", "Male (1)"], Options("GenderFilter"));
        Assert.Equal(["Any", "Elderly (1)", "Middle Aged (1)"], Options("AgeFilter"));
        Assert.Equal(["Any", "English (2)"], Options("LanguageFilter"));

        Assert.Equal(["Amina", "Rupert"], Names(dialog)); // English is the default
        SetFilter(dialog, "TypeFilter", "Directable (2)");
        Assert.Equal(["Rupert"], Names(dialog));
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
        Assert.Equal(["Amina", "Rupert"], Names(dialog));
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
            Assert.Equal("Mara: Hélène; directable", LineBoxes<VoiceEntry>(window)[0].Text);
            Assert.Empty(server.Requests);
            return Task.CompletedTask;
        });
    }

    static string Text(MainWindow window) {
        return System.Text.Encoding.UTF8.GetString(ScriptDocumentFile.Write(window.Document));
    }
}
