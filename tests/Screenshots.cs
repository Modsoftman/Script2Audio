// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Takes the screenshots of the online help, docs/help/screenshots/*.png, from the GUI's real windows without a
// screen. The numbers on them are explained in docs/help/HELP.md. This isn't really a test, so it does
// nothing unless the environment variable SCREENSHOTS has the folder to put them in. It must run
// alone, because the other tests run the GUI without drawing anything:
//
//   $env:SCREENSHOTS = "$pwd/docs/help/screenshots"; dotnet test --filter Screenshots; $env:SCREENSHOTS = $null

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

public sealed class Screenshots: IDisposable {
    const string Script = """
        The Visitor

        Voices

        Narrator: Rupert; speed=0.95 [calm, like a bedtime story]
        Mara: Nadia [wry and a little tired]
        Old Tom: Victor; speed=0.9

        Sounds

        storm: sounds/storm.wav; volume=60
        knock: sounds/knock.wav; trim-start=0.4; trim-end=0.6

        Pronunciations

        Inis Mór: Inish More

        Script

        {storm; under; loop; volume=50}

        Narrator: Nobody had visited Inis Mór since October.

        {knock; volume=150}

        Mara: [calling out, cautious; #mark] Who's there?

        Old Tom: [angry; volume=130; delay=-0.5] It's Tom! Let me in!

        {storm; stop}

        Mara: [happy] You're soaked. [sigh] Come in, then.

        """;

    // How many pixels there are to each of the window's.
    const double Scale = 1.5;

    const double BadgeSize = 21;

    // The space for numbers beside a window, where there is no room for them in it.
    const double Margin = 30;

    static readonly IBrush Highlight = new SolidColorBrush(Color.Parse("#B5179E"));

    // Where a number goes: in the top right corner of a control, where its label doesn't reach, or
    // on one side of it.
    enum Side { Corner, Left, Right, Above }

    // A control of the panel to put a number on.
    record Part(Func<Control, bool> Matches, Side Side);

    // Where in a window the middle of a number goes, and the area to put a line around, if any.
    record Callout(Point Badge, Rect? Outline = null);

    // Makes no sound, but can be paused like the real one, so that its buttons look the same.
    sealed class SilentPlayer: SamplePlayer {
        public override TapClock OpenTaps() => new();

        // This is the middle of a knock.
        public override double? Position => 0.9;

        public override void Play(byte[] audio, bool loop = false, double? seconds = null,
                                  double rampStart = 0, double rampEnd = 0, double from = 0) { }

        public override void PlayHeld(HeldNotes notes) { }

        public override void Pause() { }

        public override void Resume() { }

        public override void Rewind() { }

        public override void Stop() { }
    }

    readonly string target = Environment.GetEnvironmentVariable("SCREENSHOTS");
    readonly string folder = Directory.CreateTempSubdirectory("script2audio-help-").FullName;

    // The session finds this by name.
    public static AppBuilder BuildAvaloniaApp() {
        return AppBuilder.Configure<GuiApp>().UseSkia().UseHarfBuzz()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    [Fact]
    public async Task TakeScreenshots() {
        if(string.IsNullOrEmpty(target)) return;
        Directory.CreateDirectory(target);
        using HeadlessUnitTestSession session =
            HeadlessUnitTestSession.StartNew(typeof(Screenshots));
        await session.Dispatch(async () => {
            Application.Current.RequestedThemeVariant = ThemeVariant.Light;
            MainWindow window = await OpenAsync();
            TakeMainWindow(window);
            // The longest panel has to be there down to its last buttons.
            double height = window.Height;
            window.Height = 940;
            TakePanels(window);
            window.Height = height;
            await TakeFullWindowAsync();
            await TakeTrimAsync(window);
            TakeSynthesize(window);
            TakeVoices(window);
            TakeBars(window);
            TakeHistory(window);
            TakeFolded(window);
            TakeProblems(window);
            TakeKey(window);
            TakeUpdate(window);
            await TakeReleaseNotesAsync(window);
            TakeWelcome(window);
            await TakeTutorialAsync();
            TakeCompletions(window);
            await window.OpenFileAsync(Path.Combine(folder, "visitor.s2a"));
            TakeNavigation(window);
            await TakeExportAsync(window);
            await TakeTracksAsync(window);
            TakeComments(window);
            TakeBlankLines(window);
            CloseWithoutSaving(window);
            return true;
        }, CancellationToken.None);
    }

    async Task<MainWindow> OpenAsync() {
        Directory.CreateDirectory(Path.Combine(folder, "sounds"));
        File.WriteAllBytes(Path.Combine(folder, "sounds/storm.wav"), Tones.Wav(200, 6));
        // The waveform of a steady tone would be a solid block, so this has three knocks.
        File.WriteAllBytes(Path.Combine(folder, "sounds/knock.wav"), Tones.Wav(
            400, 3.2, time => time is < 0.6 or > 2.4
                ? 0.002 : 0.8 * Math.Exp(-9 * ((time - 0.6) % 0.6))));
        string path = Path.Combine(folder, "visitor.s2a");
        File.WriteAllText(path, Script.ReplaceLineEndings("\n"));

        var server = new FakeTaskAgi { Audio = Tones.Mp3(300, 2), Voices = MakeVoices() };
        // The voices aren't equally loud, as with the real ones.
        server.Sent = request => {
            if(request.Method != "POST") return;
            double level = request.Body.Contains("Rupert") ? 0.17
                         : request.Body.Contains("Nadia")  ? 0.25 : 0.32;
            server.Audio = Tones.Mp3(300, 2, level: level);
        };
        var window = new MainWindow(
            new HttpClient(server), new ApiKey("key", Path.Combine(folder, "settings"), folder),
            new SilentPlayer(), new FakeMixPlayer(), Path.Combine(folder, "speech"));
        window.Show();
        Assert.True(await window.OpenFileAsync(path));
        Settle();
        return window;
    }

    // Returns the voices that are known without asking TaskAGI, and the one that
    // docs/TASKAGI_API.md describes, as TaskAGI's reply.
    static string MakeVoices() {
        const string sample = "https://taskagi.net/samples/Amina.mp3";
        IEnumerable<object> voices = VoiceDefaults.Voices.Select(voice => new {
            name       = voice.Name,
            gender     = voice.IsFemale ? "Female" : "Male",
            language   = voice.Language,
            directable = true,
            sample,
        });
        var amina = new {
            name        = "Amina",
            gender      = "Female",
            language    = "en",
            age         = "Middle Aged",
            category    = "library",
            description = "Warm, inviting West African female voice",
            tags        = new[] { "warm", "inviting" },
            directable  = false,
            sample,
        };
        return JsonSerializer.Serialize(new { voices = voices.Append(amina) });
    }


    // The screenshots

    void TakeMainWindow(MainWindow window) {
        GenerateWindow dialog = OpenGenerate(window);
        Take(dialog, "generate");
        Generate(dialog);
        WaitForMix(window);
        // The first dialogs have more takes than they use, only for this one.
        Dialog[] dialogs = window.Document.Entries.Where(entry => entry.IsDialog).Take(2)
                                 .Select(DialogSampler.ReadDialog).ToArray();
        string PathOf(Dialog dialog, int take) => Path.Combine(
            folder, "speech", SpeechCache.FileName(dialog with { Take = take }));
        (Dialog Dialog, int Take)[] others = [(dialogs[0], 2), (dialogs[0], 3), (dialogs[1], 2)];
        foreach((Dialog other, int take) in others) {
            File.Copy(PathOf(other, 1), PathOf(other, take));
        }
        ClickMenu(window, "_Delete Takes…");
        DeleteTakesWindow takes = window.OwnedWindows.OfType<DeleteTakesWindow>().Single();
        Settle();
        Take(takes, "delete-takes");
        takes.Close();
        foreach((Dialog other, int take) in others) File.Delete(PathOf(other, take));
        Settle();
        // The mark of the limiter comes a moment later.
        bool IsLimitShown() => Find<Panel>(window).Any(
            panel => panel.Classes.Contains("limit") && panel.IsVisible);
        for(int i = 0; i < 3000 && !IsLimitShown(); i++) {
            Thread.Sleep(10);
            Settle();
        }
        Assert.True(IsLimitShown());
        // This is as high as all of the numbered parts need.
        double height = window.Height;
        window.Height = 880;
        Enter(window, window.Document.Entries[3]);
        window.FindControl<ScrollViewer>("ScriptScroller").Offset = default;
        Settle();
        Rect menu = AreaOf(window, Find<MenuItem>(window).Last(item => item.Parent is Menu));
        Rect title = AreaOf(window, Named(window, "TitleBox"));
        Rect status = AreaOf(window, Named(window, "Status"));
        Take(window, "main-window",
             new Callout(new Point(menu.Right + BadgeSize, menu.Center.Y)),
             new Callout(new Point(title.Right - 40, title.Center.Y)),
             Outline(window, "VoicesList"), Outline(window, "SoundsList"),
             Outline(window, "PronunciationsList"), Outline(window, "EntriesList"),
             Outline(window, "PanelFrame", 175, 7), Outline(window, "Transport", 85),
             new Callout(new Point(status.X + 640, status.Center.Y)));
        window.Height = height;
        Settle();
        TakePronunciation(window);

        // The numbers of the upper row are above it, and those of the lower row below.
        Rect bar = AreaOf(window, Named(window, "Transport"));
        string[] parts = ["MixTime", "LoopButton", "RewindToStartButton", "RewindButton",
                          "SkipBackMixButton", "PlayMixButton", "SkipOnMixButton", "ForwardButton",
                          "ForwardToEndButton"];
        Save(window, "transport", bar, new Thickness(0, Margin),
             parts.Select((name, i) => new Callout(new Point(
                 AreaOf(window, Named(window, name)).Center.X,
                 i < 2 ? bar.Y - Margin / 2 : bar.Bottom + Margin / 2))).ToArray());

        Enter(window, window.Document.Entries[1]);
        Click(Named(window, "PlayMixButton"));
        TakeEntries(window, "playing", window.Document.Entries[0], window.Document.Entries[1]);
        Click(Named(window, "PlayMixButton"));
    }

    void TakePanels(MainWindow window) {
        Enter(window, window.Document.Voices[1]);
        TakePanel(window, "character", Row("Name"), Row("Voice"), Row("Default mood"),
                  Row("Speed"), Row("Language"), Row("Volume"), Row("Tempo"), Row("Pitch"),
                  Row("Pan"), Row("Effect"),
                  new Part(control => control.Name == "SampleBox", Side.Corner));
        Enter(window, window.Document.Sounds[1]);
        TakePanel(window, "sound", Row("Name"),
                  new Part(control => control.Name == "SourceBox", Side.Corner),
                  Labeled("Score…", Side.Above), Row("Volume"), Row("Tempo"),
                  Row("Pitch"), Row("Pan"), Row("Effect"), Row("Start"), Labeled("Trim & Level…"));
        Enter(window, window.Document.Entries[4]);
        TakePanel(window, "dialog", Row("Character"), Row("Mood"), Row("Vocal sound"),
                  Row("Speed"), Row("Language"), Row("Volume"), Row("Tempo"), Row("Pitch"),
                  Row("Pan"), Row("Effect"), Row("Delay before"), Row("Pause after"));
        TakePanelTop(window);
        TakeBookmark(window);
        Enter(window, window.Document.Entries[0]);
        TakePanel(window, "cue", Labeled("Edit", Side.Above), Labeled("Wait for its end"),
                  Labeled("Under the script"),
                  new Part(control => control is ComboBox && control.Parent is { Name: "LoopRow" },
                           Side.Corner),
                  Row("Volume"), Row("Tempo"), Row("Pitch"), Row("Pan"), Row("Effect"),
                  Row("Delay"), Row("Pause"), Row("Start ramp"),
                  Row("End ramp"));
        TakeMetadata(window);
    }

    // The form for the metadata. This leaves the script without any.
    void TakeMetadata(MainWindow window) {
        ScriptDocument document = window.Document;
        foreach(string line in new[] {
            "Author: Jane Doe", "Year: 2026", "Genre: Audiobook",
            "Description: A storm, a knock at midnight, and a guest nobody invited.",
        }) {
            document.Metadata.Add(new MetadataEntry { Text = line });
        }
        Settle();
        Enter(window, document.Metadata[0]);
        TakePanel(window, "metadata");
        // Undone and not removed, so that the picture of the history doesn't have it.
        Click(window.FindControl<MenuItem>("UndoItem"));
        Settle();
        Assert.Empty(document.Metadata);
    }

    // The top of the panel for a dialog, which never scrolls.
    void TakePanelTop(MainWindow window) {
        Rect area = AreaOf(window, Named(window, "PanelTop"))
            .Union(AreaOf(window, Named(window, "PlayStripBorder")));
        Point Above(string name) => new(AreaOf(window, Named(window, name)).Center.X,
                                        area.Y - Margin / 2);
        Point Below(string name) => new(AreaOf(window, Named(window, name)).Center.X,
                                        area.Bottom + Margin / 2);
        Point Beside(string name) => AreaOf(window, Named(window, name)).Center;
        Save(window, "panel", area, new Thickness(0, Margin, Margin, Margin),
             new Callout(Above("BookmarkButton")),
             new Callout(Above("MoveUpButton") + new Point(12, 0)),
             new Callout(Above("DeleteButton")),
             new Callout(Beside("LoopSampleButton") + new Point(BadgeSize + 6, 0)),
             new Callout(new Point(area.Right + Margin / 2, Beside("PlayCostText").Y)),
             new Callout(Below("DialogTake")), new Callout(Below("NewTakeButton")),
             new Callout(Below("DeleteTakeButton")));
    }

    // The box for the name of a bookmark. This leaves the entry as it was.
    void TakeBookmark(MainWindow window) {
        Click(Named(window, "BookmarkButton"));
        Settle();
        Save(window, "bookmark", AreaOf(window, Named(window, "PanelTop"))
            .Union(AreaOf(window, Named(window, "BookmarkFlyout")).Inflate(10))
            .Intersect(new Rect(window.ClientSize)), default);
        window.FindControl<Popup>("BookmarkPopup").IsOpen = false;
        // Undone and not removed, so that the picture of the history doesn't have it.
        Click(window.FindControl<MenuItem>("UndoItem"));
    }

    // Has the panel for a pronunciation, beside the script with the word that it is for.
    void TakePronunciation(MainWindow window) {
        Enter(window, window.Document.Pronunciations[0]);
        var scroller = window.FindControl<ScrollViewer>("ScriptScroller");
        Control heading = Named(window, "PronunciationsSection");
        scroller.Offset = new Vector(
            0, heading.TranslatePoint(default, (Visual)scroller.Content).Value.Y);
        Settle();
        Control panel = Named(window, "PanelFrame");
        Rect section = AreaOf(window, Named(window, "PronunciationsSection"));
        Rect dialog = AreaOf(window, Container(window, window.Document.Entries[1]));
        Rect area = section.Union(dialog).Union(PanelArea(window));
        Part[] parts = [
            Row("Word"), Row("Say it as"), Row("Language"), Labeled("Match case"),
            new Part(control => control is Button { Name: "PlayButton" }, Side.Right),
        ];
        Save(window, "pronunciation", area, default,
             parts.Select(part => Place(window, panel, part)).ToArray());
    }

    // Has the example script, with a mood that is the same in the text and in the panel, and a line
    // around each.
    async Task TakeFullWindowAsync() {
        var window = new MainWindow(
            new HttpClient(new FakeTaskAgi()),
            new ApiKey("key", Path.Combine(folder, "none"), folder), new SilentPlayer(),
            new FakeMixPlayer(), Path.Combine(folder, "example-speech"));
        window.Show();
        Assert.True(await window.OpenExampleAsync(ExampleScript.TutorialIn(
            Path.Combine(AppContext.BaseDirectory, "docs", "example"))));
        Assert.True(await window.SaveExampleAsync(Path.Combine(folder, "example_script.s2a")));
        ScriptEntry dialog = window.Document.Entries.First(
            entry => entry.Text.StartsWith("Caoimhe: [pan=-50] The wind"));
        dialog.Mood = "sad";
        Assert.StartsWith("Caoimhe: [sad; pan=-50]", dialog.Text);
        Enter(window, dialog);
        WaitForMix(window);
        // The real path would have the name of whoever takes this.
        window.FindControl<TextBlock>("Status").Text =
            @"Opened C:\Users\Me\Documents\Lighthouse\example_script.s2a";
        Settle();

        Rect text = AreaOf(window, Container(window, dialog)).Deflate(1.5);
        Control panel = Named(window, "EntryPanel");
        Rect mood = Find<ToggleButton>(panel, button => button.Classes.Contains("chip"))
            .Append(Find(panel, Row("Mood").Matches).First())
            .Select(control => AreaOf(window, control)).Aggregate((a, b) => a.Union(b)).Inflate(6);
        Take(window, "full-window", new Callout(text.TopRight + new Point(-40, 0), text),
             new Callout(mood.BottomRight + new Point(-BadgeSize, 0), mood));
        CloseWithoutSaving(window);
    }

    async Task TakeTrimAsync(MainWindow window) {
        Enter(window, window.Document.Sounds[1]);
        Click(Named(window, "TrimButton"));
        TrimWindow dialog = window.OwnedWindows.OfType<TrimWindow>().Single();
        var bar = (TrimBar)Named(dialog, "TrimBar");
        for(int i = 0; i < 1000 && bar.Waveform is null; i++) {
            await Task.Delay(10);
            Settle();
        }
        // This is loud enough for the limiter.
        ((ComboBox)Named(dialog, "VolumeBox")).Text = "175";
        Click(Find<Button>(dialog, button => button.Name == "PlayButton").Single());
        for(int i = 0; i < 1000 && bar.PlayPosition is null; i++) {
            await Task.Delay(10);
            Settle();
        }
        Control handle = Find<Avalonia.Controls.Shapes.Path>(bar).First();
        Take(dialog, "trim", Place(dialog, handle, Side.Right),
             Place(dialog, Named(dialog, "KeptText"), Side.Right),
             Place(dialog, Named(dialog, "VolumeBox"), Side.Above),
             Place(dialog, Named(dialog, "LimitText"), Side.Right),
             Place(dialog, Named(dialog, "ResetButton"), Side.Above),
             Place(dialog, Named(dialog, "ZoomInButton"), Side.Right),
             Place(dialog, dialog, LoopButton),
             Place(dialog, Named(dialog, "OkButton"), Side.Above));
        dialog.Close();
    }

    // A harp, a cello and a flute that play together. This leaves the sound as it was.
    void TakeSynthesize(MainWindow window) {
        Enter(window, window.Document.Sounds[1]);
        Click(Named(window, "SynthesizeButton"));
        SynthWindow dialog = window.OwnedWindows.OfType<SynthWindow>().Single();
        var recipe = (TextBox)Named(dialog, "RecipeBox");
        recipe.Text = "harp, k=C- t=100 d=8\n  { 2{ C3 G3 C4 G3 }\n" +
                      "  | i=cello v=60 v~ (C3 Eb3 G3):2~ G3/C4:2 v=100\n" +
                      "  | i=flute v=80 Eb5:2 G5:2 }";
        recipe.CaretIndex = recipe.Text.IndexOf(" G3):2");
        Settle();
        // One that isn't in the recipe yet.
        ((RadioButton)Named(dialog, "PanChoice")).IsChecked = true;
        ((ComboBox)Named(dialog, "PanBox")).Text = "-40";
        Settle();
        Take(dialog, "synthesize", Place(dialog, Named(dialog, "KindBox"), Side.Right),
             Place(dialog, Named(dialog, "DefaultBox"), Side.Right),
             Place(dialog, recipe, Side.Corner),
             Place(dialog, Named(dialog, "LengthBox"), Side.Corner),
             Place(dialog, Named(dialog, "ChordButton"), Side.Above),
             Place(dialog, Named(dialog, "TieButton"), Side.Above),
             Place(dialog, dialog, Labeled("Rest", Side.Above)),
             Place(dialog, Named(dialog, "NextPanel"), Side.Left),
             Place(dialog, ((Panel)Named(dialog, "PlayersPanel")).Children[^1], Side.Right),
             Place(dialog, Named(dialog, "Piano"), Side.Corner),
             Place(dialog, Named(dialog, "AuditionBox"), Side.Left),
             Place(dialog, Named(dialog, "VolumeChoice"), Side.Above),
             Place(dialog, dialog, LoopButton),
             Place(dialog, Named(dialog, "UseButton"), Side.Above));
        Click(Named(dialog, "ScoreButton"));
        ScoreWindow score = window.MusicScore;
        score.Width = 800;
        score.Height = 610;
        var view = score.FindControl<ScoreView>("Music");
        view.ShowTime(0.9, true, false);
        score.FindControl<PlayButtons>("Transport").IsPlaying = true;
        Settle();
        Take(score, "score");
        score.Close();
        recipe.Text = "piano, m=4/4 ";
        recipe.CaretIndex = recipe.Text.Length;
        Settle();
        Click(Named(dialog, "TapButton"));
        TapWindow tapping = dialog.OwnedWindows.OfType<TapWindow>().Single();
        ((TextBox)Named(tapping, "LengthsBox")).Text = "4 8 8 R:4 4 4. 8 2";
        var line = (RhythmLine)Named(tapping, "Line");
        line.Focus();
        line.Selected = 3;
        Settle();
        Take(tapping, "tap-rhythm");
        tapping.Close();
        // Another dialog doesn't have the buttons of those instruments.
        dialog.Close();
        Click(Named(window, "SynthesizeButton"));
        dialog = window.OwnedWindows.OfType<SynthWindow>().Single();
        recipe = (TextBox)Named(dialog, "RecipeBox");
        recipe.Text = "drums, t=112 d=8\n  4{ (kick hat) hat (snare hat) hat " +
                      "(kick hat) kick (snare hat) open }";
        recipe.CaretIndex = recipe.Text.IndexOf(" hat) hat (kick");
        Settle();
        Take(dialog, "synthesize-drums");
        recipe.Text = "foley, u=6 t=90 f=50%/knock f=30 t~ f~\n  12{ woodstep } 3{ knock }\n" +
                      "  t=170 f=90 woodstep doorshut";
        recipe.CaretIndex = recipe.Text.IndexOf(" }");
        Settle();
        Take(dialog, "synthesize-foley");
        recipe.Text = "weather, t=60\n  { f=65 rain:24\n  | f=30..60 6?{ wind:4 }\n" +
                      "  | f=15..95 3?{ T:2..4 thunder } }";
        recipe.CaretIndex = recipe.Text.IndexOf(" } }");
        Settle();
        Take(dialog, "synthesize-weather");
        recipe.Text = "morse, SOS";
        Settle();
        Take(dialog, "synthesize-simple");
        dialog.Close();
        Settle();
    }

    void TakeVoices(MainWindow window) {
        Enter(window, window.Document.Voices[1]);
        Click(Find<Button>(window, button => button.Content as string == "Change…").Single());
        VoiceWindow dialog = window.OwnedWindows.OfType<VoiceWindow>().Single();
        var list = (ListBox)Named(dialog, "VoicesList");
        list.SelectedItem = list.Items.Cast<VoiceChoice>().Single(v => v.Name == "Amina");
        Settle();
        Take(dialog, "voices", Place(dialog, dialog, Field("Type")),
             Place(dialog, dialog, Field("Search")), Outline(dialog, "VoicesList"),
             Place(dialog, dialog, LoopButton),
             Place(dialog, dialog, Labeled("Use This Voice", Side.Above)));
        dialog.Close();
    }

    // The navigation pane, beside the start of the script. This leaves the script with chapters.
    void TakeNavigation(MainWindow window) {
        ScriptDocument document = window.Document;
        foreach((int index, string text) in new[] {
            (7, "### Out of the rain"), (5, "## Old Tom"), (2, "### A knock"), (0, "## The Storm"),
        }) {
            document.Entries.Insert(Math.Min(index, document.Entries.Count),
                                    new ScriptEntry(document, text));
        }
        window.IsNavigationOpen = true;
        Enter(window, document.Entries[2]);
        Click((MenuItem)Named(window, "NavigateMenu").GetLogicalDescendants()
            .OfType<MenuItem>().Single(item => (item.Header as string)?.Contains("The Storm") ==
                                               true));
        Settle();
        Rect list = AreaOf(window, Named(window, "OutlineList"));
        Rect splitter = AreaOf(window, Named(window, "NavigationSplitter"));
        Rect button = AreaOf(window, Named(window, "NavigationButton"));
        var area = new Rect(0, button.Y, 640, 420);
        Save(window, "navigation", area, new Thickness(0, Margin, 0, 0),
             new Callout(new Point(button.Center.X, button.Y - Margin / 2)),
             new Callout(new Point(list.Center.X, area.Bottom - 60)),
             // Over the grip, which it mustn't hide.
             new Callout(new Point(splitter.Center.X, area.Bottom - 95)));
        window.IsNavigationOpen = false;
        Settle();
    }

    // A comment by itself, which is selected, and one that is part of a dialog.
    void TakeComments(MainWindow window) {
        ScriptDocument document = window.Document;
        document.Entries.Insert(0, new ScriptEntry(document,
            "// Act one: the storm\n// Leave a moment for the wind to build."));
        ScriptEntry mara = document.Entries.First(entry => entry.Words.Contains("there?"));
        mara.Text = "// Louder each time she says it.\n" + mara.Text;
        double height = window.Height;
        window.Height = 510;
        Enter(window, document.Entries[0]);
        var scroller = window.FindControl<ScrollViewer>("ScriptScroller");
        Control heading = Named(window, "ScriptSection");
        scroller.Offset = new Vector(
            0, heading.TranslatePoint(default, (Visual)scroller.Content).Value.Y);
        Settle();
        Rect alone = AreaOf(window, Container(window, document.Entries[0]));
        Rect part = AreaOf(window, Container(window, mara));
        Rect panel = AreaOf(window, Named(window, "PanelFrame"));
        Rect editor = AreaOf(window, Named(window, "CommentTextBox"));
        Rect button = AreaOf(window, Named(window, "UncommentButton"));
        var area = new Rect(alone.X, panel.Y, panel.Right - alone.X,
                            Math.Max(part.Bottom, button.Bottom + 16) - panel.Y);
        Save(window, "comments", area, default,
             new Callout(new Point(alone.Right - 60, alone.Center.Y)),
             new Callout(new Point(part.Right - 60, part.Y + 20)),
             new Callout(new Point(editor.Right - BadgeSize, editor.Top + 12)));
        window.Height = height;
        Settle();
    }

    // The start of the script with its blank lines, and the cursor in one of them.
    void TakeBlankLines(MainWindow window) {
        ScriptDocument document = window.Document;
        window.IsShowingBlanks = true;
        Settle();
        window.RowOf(document.Entries[1]).GetVisualDescendants().OfType<BlankRows>().First()
              .Focus();
        Settle();
        Rect area = AreaOf(window, window.RowOf(document.Entries[0]))
            .Union(AreaOf(window, window.RowOf(document.Entries[3])));
        Save(window, "blank-lines", area.WithWidth(640), default);
        window.IsShowingBlanks = false;
        Settle();
    }

    // What kind of file to export the audio as.
    async Task TakeExportAsync(MainWindow window) {
        WaitForMix(window);
        ClickMenu(window, "_Export Audio…");
        ExportOptionsWindow dialog = window.OwnedWindows.OfType<ExportOptionsWindow>().Single();
        dialog.FindControl<ComboBox>("LoudnessBox").SelectedIndex = (int)LoudnessChoice.Podcast;
        Settle();
        var levels = (TextBlock)Named(dialog, "LevelsText");
        for(int i = 0; i < 1000 && !levels.Text.Contains("LUFS"); i++) {
            await Task.Delay(10);
            Settle();
        }
        string[] names = ["FormatBox", "ChannelsBox", "QualityBox", "LoudnessBox",
                          "MarksBox", "SubtitlesBox", "TagsText", "SizeText"];
        ((CheckBox)Named(dialog, "SubtitlesBox")).IsChecked = true;
        ((CheckBox)Named(dialog, "NamesBox")).IsChecked = true;
        Settle();
        Save(dialog, "export", new Rect(dialog.ClientSize), new Thickness(Margin, 0, 0, 0),
             names.Select(name => AtLeft(dialog, Named(dialog, name))).ToArray());
        dialog.Close();
    }

    // How to export a track for each character and sound, of a script that is loud enough for the
    // limiter.
    async Task TakeTracksAsync(MainWindow window) {
        window.Document.Options.Volume = "150";
        WaitForMix(window);
        ClickMenu(window, "_Multi-Track Export…");
        TrackOptionsWindow dialog = window.OwnedWindows.OfType<TrackOptionsWindow>().Single();
        var avoid = (TextBlock)Named(dialog, "AvoidText");
        for(int i = 0; i < 1000 && !avoid.Text.Contains('%'); i++) {
            await Task.Delay(10);
            Settle();
        }
        Assert.Contains("from 150% to", avoid.Text);
        string[] names = ["FormatBox", "AvoidBox", "SizeText"];
        Save(dialog, "tracks", new Rect(dialog.ClientSize), new Thickness(Margin, 0, 0, 0),
             names.Select(name => AtLeft(dialog, Named(dialog, name))).ToArray());
        dialog.Close();
    }

    // Has an entry with a bar of each color.
    void TakeBars(MainWindow window) {
        ScriptDocument document = window.Document;
        // The kept speech of this is so long that it is still being prepared for the screenshot.
        document.Entries[3].Words = "Who is out there?";
        File.WriteAllBytes(
            Path.Combine(folder, "speech",
                         SpeechCache.FileName(DialogSampler.ReadDialog(document.Entries[3]))),
            Tones.Mp3(300, 600));
        Settle();
        document.Entries[4].Words = "It's Tom! Open the door!";
        Settle();
        document.Entries.Add(new ScriptEntry(document, "Old Tom: Much obliged."));
        Enter(window, document.Entries[^1]);
        TakeEntries(window, "bars", document.Entries[2], document.Entries[3], document.Entries[4],
                    document.Entries[^1]);
        Assert.True(window.IsPreparing);
        WaitForMix(window);
    }

    void TakeHistory(MainWindow window) {
        Click(window.FindControl<MenuItem>("CheckpointsItem").Items.OfType<MenuItem>().First());
        var add = window.OwnedWindows.OfType<AddCheckpointWindow>().Single();
        add.FindControl<TextBox>("NameBox").Text = "Before the new ending";
        Settle();
        Click(add.FindControl<Button>("AddButton"));
        window.Document.Entries[^1].Mood = "happy";
        Settle();
        window.Document.Voices[2].Speed = "0.8";
        Settle();
        Click(window.FindControl<MenuItem>("UndoItem"));
        ClickMenu(window, "_History…");
        HistoryWindow history = window.OwnedWindows.OfType<HistoryWindow>().Single();
        history.Height = 470;
        Settle();
        var steps = history.FindControl<ListBox>("StepList");
        Control checkpoint =
            Find<TextBlock>(history, text => text.Classes.Contains("checkpoint")).Single();
        Control[] rows = [checkpoint, steps.ContainerFromIndex(steps.SelectedIndex),
                          steps.ContainerFromIndex(steps.SelectedIndex + 1)];
        Save(history, "history", new Rect(history.ClientSize), new Thickness(Margin, 0, 0, 0),
             rows.Select(row => AtLeft(history, row)).ToArray());
        history.Close();
    }

    // The headings of the sections with two of them folded, and the menu of an entry. This leaves
    // the window as it was.
    void TakeFolded(MainWindow window) {
        string[] folded = ["Voices", "Sounds"];
        foreach(string section in folded) Click(Named(window, $"{section}Fold"));
        window.FindControl<ScrollViewer>("ScriptScroller").Offset = default;
        Settle();
        Rect first = AreaOf(window, Named(window, "VoicesSection"));
        Save(window, "folded", first.Union(AreaOf(window, Named(window, "PronunciationsSection"))),
             default);
        foreach(string section in folded) Click(Named(window, $"{section}Fold"));

        ScriptEntry entry = window.Document.Entries[3];
        Enter(window, entry);
        var menu = (MenuFlyout)window.FindResource("EntryMenu");
        menu.ShowAt(window.RowOf(entry), showAtPointer: false);
        Settle();
        Rect row = AreaOf(window, window.RowOf(entry));
        Rect items = menu.Items.OfType<MenuItem>().Select(item => AreaOf(window, item))
                         .Aggregate((all, item) => all.Union(item));
        Rect area = row.Union(items).Inflate(8).Intersect(new Rect(window.ClientSize));
        Save(window, "entry-menu", area, default);
        menu.Hide();
        Settle();
    }

    // Waits until the list of problems has slid up or down.
    static void SettleSlide(MainWindow window) {
        var slide = window.FindControl<SlidePanel>("ProblemsSlide");
        for(int i = 0; i < 1000 && !slide.IsStill; i++) {
            Thread.Sleep(5);
            Settle();
        }
        Assert.True(slide.IsStill);
        Settle();
    }

    void TakeProblems(MainWindow window) {
        window.Document.Sounds[1].Path = "sounds/knocking.wav";
        window.Document.Entries[3].Speed = "3";
        Settle();
        window.AreProblemsOpen = true;
        SettleSlide(window);
        Rect list = AreaOf(window, Named(window, "ProblemsPanel"));
        Rect bar = AreaOf(window, Named(window, "StatusBar"));
        Save(window, "problems", list.Union(bar), default);
    }

    void TakeKey(MainWindow window) {
        var dialog = new SetKeyWindow("not-a-real-key", false, null);
        dialog.Show(window);
        Settle();
        Take(dialog, "key",
             Place(dialog, Named(dialog, "KeyBox"), Side.Corner),
             Place(dialog, Named(dialog, "SignUpLink"), Side.Right));
        dialog.Close();
    }

    // The check is never made: the window only shows what it is given.
    void TakeUpdate(MainWindow window) {
        const string notes = """
            ## New

            - **Loops** play a sound under several dialogs.
            - **Pitch** makes a voice higher or lower, without using minutes.

            ## Changed

            - Scripts open faster.

            **Full Changelog**: https://github.com/Modsoftman/Script2Audio/compare/v1.0.0...v1.1.0
            """;
        var update = new Update(new Version(1, 1, 0), notes, "", "https://example.com/setup.exe",
                                "Script2Audio-Setup-1.1.0-win-x64.exe");
        var check = new UpdateCheck(null, new Version(1, 0, 0), Path.GetTempPath());
        var dialog = new UpdateWindow(update, check, isInstalled: true, folder);
        dialog.Show(window);
        Settle();
        Take(dialog, "update");
        dialog.Close();
    }

    // GitHub is a fake one, with notes like the real ones.
    async Task TakeReleaseNotesAsync(MainWindow window) {
        string notes = "## New\n\n- **Loops** play a sound under several dialogs.\n" +
                       "- **Pitch** makes a voice higher or lower, without using minutes.\n\n" +
                       "## Changed\n\n- Scripts open faster.";
        var gitHub = new FakeGitHub {
            ReleasesJson = JsonSerializer.Serialize(new[] {
                new { tag_name = "v1.1.0", published_at = "2026-12-20T12:00:00Z", body = notes },
                new { tag_name = "v1.0.0", published_at = "2026-12-18T12:00:00Z",
                      body = "The first release." },
            }),
        };
        var check = new UpdateCheck(new HttpClient(gitHub), new Version(1, 0, 0),
                                    Path.GetTempPath());
        var dialog = new ReleaseNotesWindow(check) { Height = 480 };
        dialog.Show(window);
        await dialog.Listing;
        Settle();
        Take(dialog, "release-notes");
        dialog.Close();
    }

    void TakeWelcome(MainWindow window) {
        var dialog = new WelcomeWindow { IsReady = true };
        dialog.ShowResult("You have the latest version.");
        dialog.Show(window);
        Settle();
        Take(dialog, "welcome");
        dialog.Close();
    }

    // Has the balloon of a stop in the middle of the tour. The window is another one, as the
    // example takes the place of the script.
    async Task TakeTutorialAsync() {
        var window = new MainWindow(
            new HttpClient(new FakeTaskAgi()),
            new ApiKey(null, Path.Combine(folder, "none"), folder), new SilentPlayer(),
            new FakeMixPlayer(), Path.Combine(folder, "tutorial-speech"));
        window.Show();
        Assert.True(await window.OpenTutorialAsync());
        Settle();
        var balloon = window.FindControl<Balloon>("TutorialBalloon");
        for(int i = 1; i < 14; i++) Click(balloon.Next);
        WaitForMix(window);
        // The script can be played before the slowest sounds are ready, and those have no figure
        // for how loud they are until then.
        bool IsMeasuring() => Find<TextBlock>(window, text => text.Text == "–").Any();
        for(int i = 0; i < 6000 && IsMeasuring(); i++) {
            Thread.Sleep(10);
            Settle();
        }
        Assert.False(IsMeasuring());
        Take(window, "tutorial");
        window.Close();
    }

    // Has the list of what a new block of the script can start with.
    void TakeCompletions(MainWindow window) {
        ScriptDocument document = window.Document;
        // This puts right the problems that were made for their screenshot.
        document.Sounds[1].Path = "sounds/knock.wav";
        document.Entries[3].Speed = "";
        window.AreProblemsOpen = false;
        SettleSlide(window);
        document.Entries.Insert(1, new ScriptEntry(document, ""));
        // A popup is a window of its own, which isn't drawn with this one unless it is put in it.
        var popup = window.FindControl<Popup>("CompletionPopup");
        popup.ShouldUseOverlayLayer = true;
        // The list is long, and opens above the entry if there is no room for it below.
        double height = window.Height;
        window.Height = 1200;
        Settle();
        Enter(window, document.Entries[1]);
        Assert.True(popup.IsOpen);
        WaitForMix(window);
        Rect area = AreaOf(window, Container(window, document.Entries[0]))
            .Union(AreaOf(window, window.FindControl<ListBox>("CompletionList")).Inflate(12))
            .Intersect(AreaOf(window, Named(window, "ScriptScroller")));
        Save(window, "completions", area, default);
        window.Height = height;
        Settle();
    }


    // Finding and using the controls

    static void Settle() {
        for(int i = 0; i < 5; i++) {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    static T[] Find<T>(Visual root, Func<T, bool> matches = null) where T: Control {
        return root.GetVisualDescendants().OfType<T>()
                   .Where(control => control.IsEffectivelyVisible)
                   .Where(matches ?? (_ => true)).ToArray();
    }

    static Control Named(Window window, string name) {
        return Find<Control>(window, control => control.Name == name).First();
    }

    static void Click(Control control) {
        control.RaiseEvent(new RoutedEventArgs(control is MenuItem ? MenuItem.ClickEvent
                                                                   : Button.ClickEvent));
        Settle();
    }

    static void ClickMenu(MainWindow window, string header) {
        Click(Find<Menu>(window).Single().Items.OfType<MenuItem>()
            .SelectMany(menu => menu.Items.OfType<MenuItem>())
            .Single(item => item.Header as string == header));
    }

    static GenerateWindow OpenGenerate(MainWindow window) {
        ClickMenu(window, "_Generate Speech…");
        GenerateWindow dialog = window.OwnedWindows.OfType<GenerateWindow>().Single();
        Settle();
        return dialog;
    }

    static void Generate(GenerateWindow dialog) {
        Click(dialog.FindControl<Button>("GenerateButton"));
        for(int i = 0; i < 1000 && dialog.IsVisible; i++) {
            Thread.Sleep(10);
            Settle();
        }
        Assert.False(dialog.IsVisible);
    }

    // Closing it also stops it watching for changes to the files of sounds, as for GuiTests.
    static void CloseWithoutSaving(MainWindow window) {
        window.Close();
        Dispatcher.UIThread.RunJobs();
        if(window.OwnedWindows.OfType<MessageWindow>().SingleOrDefault() is MessageWindow
               question) {
            Click(Find<Button>(question, b => b.Content as string == "Don't Save")[0]);
        }
        Assert.False(window.IsVisible);
    }

    // Waits until nothing is being prepared, so that the bars don't depend on how long it takes.
    static void WaitForMix(MainWindow window) {
        for(int i = 0; i < 3000 && window.IsPreparing; i++) {
            Thread.Sleep(10);
            Settle();
        }
        Assert.False(window.IsPreparing);
    }

    // The part of the page that shows the entry.
    static Control Container(MainWindow window, TextEntry entry) {
        return Find<Border>(window, border => border.Classes.Contains("entry") &&
                                              border.DataContext == entry).Single();
    }

    static void Enter(MainWindow window, TextEntry entry) {
        Settle();
        TextBox box = Find<TextBox>(Container(window, entry)).Single();
        box.Focus();
        box.CaretIndex = box.Text.Length;
        Settle();
    }

    // These say which control to put a number on, and where.

    static Part Field(string label) => new Part(
        control => control is StackPanel field && field.Classes.Contains("field") &&
                   field.Children[0] is TextBlock text && text.Text == label, Side.Corner);

    // The number goes on the field of the setting, which is after its label.
    static Part Row(string label) => new Part(
        control => control.Parent is SettingRow row && row.Label == label &&
                   control == row.Children[1], Side.Corner);

    static Part Labeled(string label, Side side = Side.Right) => new Part(
        control => control is ContentControl { Content: string text } and Button && text == label,
        side);

    static readonly Part LoopButton =
        new Part(control => control.Name == "LoopSampleButton", Side.Right);

    // Where things are

    static Rect AreaOf(Window window, Control control) {
        return new Rect(control.TranslatePoint(default, window).Value, control.Bounds.Size);
    }

    static Callout Place(Window window, Control control, Side side) {
        Rect area = AreaOf(window, control);
        return new Callout(side switch {
            Side.Corner => new Point(area.Right - 5, area.Y + 6),
            Side.Left   => new Point(area.X - BadgeSize / 2 - 3, area.Center.Y),
            Side.Right  => new Point(area.Right + BadgeSize / 2 + 3, area.Center.Y),
            _           => new Point(area.Center.X, area.Y - 7),
        });
    }

    // Puts a number on the first control in "root" that the part is about.
    static Callout Place(Window window, Visual root, Part part) {
        return Place(window, Find(root, part.Matches).First(), part.Side);
    }

    // Puts a number in the margin, next to the control.
    static Callout AtLeft(Window window, Control control) {
        return new Callout(new Point(-Margin / 2, AreaOf(window, control).Center.Y));
    }

    // Puts a line around the part of the control that can be seen, and a number on it, which is
    // "left" further to the left if there is something in the corner. The line ends "below" higher,
    // where there is another line under it.
    static Callout Outline(Window window, string name, double left = 0, double below = 0) {
        Control control = Named(window, name);
        Rect area = AreaOf(window, control).Inflate(6);
        area = area.WithHeight(area.Height - below);
        if(control.FindAncestorOfType<ScrollViewer>() is ScrollViewer scroller) {
            area = area.Intersect(AreaOf(window, scroller));
        }
        area = area.Intersect(new Rect(window.ClientSize)).Deflate(1.5);
        return new Callout(area.TopRight + new Point(-BadgeSize - left, 0), area);
    }


    // Drawing

    // Saves what there is in the panel on the right, with numbers on "parts" of it.
    void TakePanel(MainWindow window, string name, params Part[] parts) {
        Control panel = Named(window, "EntryPanel");
        // The grip of the divider sticks out over its left edge.
        Save(window, name, PanelArea(window).Deflate(new Thickness(2, 0, 0, 0)), default,
             parts.Select(part => Place(window, panel, part)).ToArray());
    }

    // Where the panel is, from its top to the end of the settings.
    static Rect PanelArea(MainWindow window) {
        Rect area = AreaOf(window, Named(window, "PanelFrame"));
        // It is as high as the window, and the settings can end above that.
        Control panel = Named(window, "EntryPanel");
        double bottom = AreaOf(window, panel).Y + panel.DesiredSize.Height;
        return area.WithHeight(bottom + 10 - area.Y);
    }

    // Saves the part of the script that can be seen, with numbers next to "entries".
    void TakeEntries(MainWindow window, string name, params TextEntry[] entries) {
        Rect area = AreaOf(window, Named(window, "EntriesList"))
            .Intersect(AreaOf(window, Named(window, "ScriptScroller")));
        Save(window, name, area, new Thickness(Margin, 0, 0, 0),
             entries.Select(entry => AtLeft(window, Container(window, entry))).ToArray());
    }

    void Take(Window window, string name, params Callout[] callouts) {
        Save(window, name, new Rect(window.ClientSize), default, callouts);
    }

    // Returns a picture of the window. RenderTargetBitmap makes what is in a popup too large, so
    // while one is open, this is what the window itself has drawn.
    static Bitmap Draw(Window window, Vector dpi) {
        if(window.FindControl<Popup>("BookmarkPopup") is { IsOpen: true }) {
            window.SetRenderScaling(Scale);
            Settle();
            Bitmap drawn = window.CaptureRenderedFrame();
            window.SetRenderScaling(1);
            Settle();
            return drawn;
        }
        var frame = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, Scale), dpi);
        frame.Render(window);
        return frame;
    }

    // Saves what is in "area" of "window" as the screenshot "name", with a blank "margin" around
    // it. Each of "callouts" has its number drawn, starting with 1.
    void Save(Window window, string name, Rect area, Thickness margin, params Callout[] callouts) {
        Settle();
        Vector dpi = new Vector(96, 96) * Scale;
        using Bitmap frame = Draw(window, dpi);
        Rect all = area.Inflate(margin);
        using var image = new RenderTargetBitmap(PixelSize.FromSize(all.Size, Scale), dpi);
        using(DrawingContext drawing = image.CreateDrawingContext()) {
            using(drawing.PushTransform(Matrix.CreateTranslation(-all.X, -all.Y))) {
                drawing.FillRectangle(Brushes.White, all);
                // The part of the frame to draw is in its pixels, and not the window's.
                drawing.DrawImage(frame, area * Scale, area);
                foreach(Callout callout in callouts) {
                    if(callout.Outline is Rect outline) {
                        drawing.DrawRectangle(new Pen(Highlight, 2), outline, 4);
                    }
                }
                for(int i = 0; i < callouts.Length; i++) {
                    DrawBadge(drawing, i + 1, callouts[i].Badge);
                }
            }
        }
        image.Save(Path.Combine(target, name + ".png"), new PngBitmapEncoderOptions());
    }

    static void DrawBadge(DrawingContext drawing, int number, Point center) {
        drawing.DrawEllipse(Highlight, new Pen(Brushes.White, 1.5), center, BadgeSize / 2,
                            BadgeSize / 2);
        var text = new FormattedText(
            number.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, new Typeface(FontFamily.Default, weight: FontWeight.Bold),
            13, Brushes.White);
        drawing.DrawText(text, center - new Point(text.Width / 2, text.Height / 2));
    }
}
