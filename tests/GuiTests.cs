// SPDX-License-Identifier: MIT
//
// Tests for the GUI, which run its real windows without a screen.

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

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
            var window = new MainWindow();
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
        InPanel<ComboBox>(window)[0].SelectedItem = "Zoe";
        Assert.Equal("Marah: Zoe; directable [awe]", mara.Text);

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

    static string Text(MainWindow window) {
        return System.Text.Encoding.UTF8.GetString(ScriptDocumentFile.Write(window.Document));
    }
}
