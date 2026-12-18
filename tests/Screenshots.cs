// SPDX-License-Identifier: MIT
//
// Takes the screenshots of the online help, docs/help/*.png, from the GUI's real windows without a
// screen. The numbers on them are explained in docs/HELP.md. This isn't really a test, so it does
// nothing unless the environment variable SCREENSHOTS has the folder to put them in. It must run
// alone, because the other tests run the GUI without drawing anything:
//
//   $env:SCREENSHOTS = "$pwd/docs/help"; dotnet test --filter Screenshots; $env:SCREENSHOTS = $null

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
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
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

        Script

        {storm; under; loop; volume=50}

        Narrator: Nobody had visited the lighthouse since October.

        {knock}

        Mara: [calling out, cautious] Who's there?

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
    enum Side { Corner, Right, Above }

    // A control of the panel to put a number on.
    record Part(Func<Control, bool> Matches, Side Side);

    // Where in a window the middle of a number goes, and the area to put a line around, if any.
    record Callout(Point Badge, Rect? Outline = null);

    // Makes no sound, but can be paused like the real one, so that its buttons look the same.
    sealed class SilentPlayer: SamplePlayer {
        public override bool CanControl => true;

        // This is the middle of a knock.
        public override double? Position => 0.9;

        public override void Play(byte[] audio, bool loop = false, double? seconds = null) { }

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
            TakePanels(window);
            TakeSameThing(window);
            await TakeTrimAsync(window);
            TakeVoices(window);
            TakeBars(window);
            TakeHistory(window);
            TakeProblems(window);
            TakeKey(window);
            TakeCompletions(window);
            await window.OpenFileAsync(Path.Combine(folder, "visitor.s2a"));
            // That stops it watching for changes to the files of sounds, as for GuiTests.
            window.Close();
            Dispatcher.UIThread.RunJobs();
            if(window.OwnedWindows.OfType<MessageWindow>().SingleOrDefault() is MessageWindow
                   question) {
                Click(Find<Button>(question, b => b.Content as string == "Don't Save")[0]);
            }
            Assert.False(window.IsVisible);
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
        Enter(window, window.Document.Entries[3]);
        Rect menu = AreaOf(window, Find<MenuItem>(window).Last(item => item.Parent is Menu));
        Rect title = AreaOf(window, Named(window, "TitleBox"));
        Rect status = AreaOf(window, Named(window, "Status"));
        Take(window, "main-window",
             new Callout(new Point(menu.Right + BadgeSize, menu.Center.Y)),
             new Callout(new Point(title.Right - 40, title.Center.Y)),
             Outline(window, "VoicesList"), Outline(window, "SoundsList"),
             Outline(window, "EntriesList"), Outline(window, "EntryPanel"),
             Outline(window, "Transport"),
             new Callout(new Point(status.X + 640, status.Center.Y)));

        Control[] buttons = new[] {
            "GenerateButton", "RewindToStartButton", "RewindButton", "PlayMixButton", "LoopButton",
            "ForwardButton", "ForwardToEndButton",
        }.Select(name => Named(window, name)).ToArray();
        Rect row = buttons.Select(button => AreaOf(window, button)).Aggregate((a, b) => a.Union(b));
        Save(window, "transport", row.Inflate(5), new Thickness(0, Margin, 0, 0),
             buttons.Select(button => new Callout(
                 new Point(AreaOf(window, button).Center.X, row.Y - 5 - Margin / 2))).ToArray());

        Enter(window, window.Document.Entries[1]);
        Click(Named(window, "PlayMixButton"));
        TakeEntries(window, "playing", window.Document.Entries[0], window.Document.Entries[1]);
        Click(Named(window, "PlayMixButton"));
    }

    void TakePanels(MainWindow window) {
        Enter(window, window.Document.Voices[1]);
        TakePanel(window, "character", Field("Name"), Field("Voice"), Field("Default mood"),
                  Field("Speed"), Field("Volume %"), Field("Language"), Field("Sample dialog"),
                  Labeled("✕ Delete"));
        Enter(window, window.Document.Sounds[1]);
        TakePanel(window, "sound", Field("Name"), Field("File"),
                  Labeled("Trim & Level"), Field("Volume %"), LoopButton);
        Enter(window, window.Document.Entries[4]);
        TakePanel(window, "dialog", Field("Character"), Field("Mood"), Field("Speed"),
                  Field("Volume %"), Field("Delay before, in seconds"),
                  Field("Pause after, in seconds"),
                  new Part(control => control.Name == "GeneratedText", Side.Right));
        Enter(window, window.Document.Entries[0]);
        TakePanel(window, "cue", Labeled("Edit", Side.Above),
                  Labeled("Stop it, instead of playing it"),
                  Labeled("Wait for it to end, instead of playing it"),
                  Labeled("Play it under the script"), Labeled("Loop"),
                  Field("Loop for, in seconds"), Field("Volume %"));
    }

    // Has the whole window, with its frame, and a dialog's mood in the text and in the panel,
    // with a line around each.
    void TakeSameThing(MainWindow window) {
        Enter(window, window.Document.Entries[6]);
        Control panel = Named(window, "EntryPanel");
        Rect text = AreaOf(window, Container(window, window.Document.Entries[6])).Deflate(1.5);
        Rect mood = AreaOf(window, Find(panel, Field("Mood").Matches).Single()).Inflate(6);
        SaveFramed(window, "same-thing",
                   new Callout(text.TopRight + new Point(-40, 0), text),
                   new Callout(mood.BottomRight + new Point(-BadgeSize, 0), mood));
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

    // Has an entry with a bar of each color.
    void TakeBars(MainWindow window) {
        ScriptDocument document = window.Document;
        document.Entries[3].Volume = "80";
        Settle();
        document.Entries[4].Words = "It's Tom! Open the door!";
        Settle();
        document.Entries.Add(new ScriptEntry(document, "Old Tom: Much obliged."));
        Enter(window, document.Entries[^1]);
        TakeEntries(window, "bars", document.Entries[2], document.Entries[3], document.Entries[4],
                    document.Entries[^1]);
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
        history.Height = 330;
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

    void TakeProblems(MainWindow window) {
        window.Document.Sounds[1].Path = "sounds/knocking.wav";
        window.Document.Entries[3].Speed = "3";
        Settle();
        var panel = window.FindControl<Expander>("ProblemsPanel");
        panel.IsExpanded = true;
        Settle();
        Save(window, "problems", AreaOf(window, panel), default);
    }

    void TakeKey(MainWindow window) {
        var dialog = new SetKeyWindow("not-a-real-key", 1, false);
        dialog.Show(window);
        Settle();
        Take(dialog, "key",
             Place(dialog, Named(dialog, "KeyBox"), Side.Corner),
             Place(dialog, Named(dialog, "GetKeyLink"), Side.Right),
             Place(dialog, Named(dialog, "DayBox"), Side.Right));
        dialog.Close();
    }

    // Has the list of what a new block of the script can start with.
    void TakeCompletions(MainWindow window) {
        ScriptDocument document = window.Document;
        // This puts right the problems that were made for their screenshot.
        document.Sounds[1].Path = "sounds/knock.wav";
        document.Entries[3].Speed = "";
        window.FindControl<Expander>("ProblemsPanel").IsExpanded = false;
        document.Entries.Insert(1, new ScriptEntry(document, ""));
        // A popup is a window of its own, which isn't drawn with this one unless it is put in it.
        var popup = window.FindControl<Popup>("CompletionPopup");
        popup.ShouldUseOverlayLayer = true;
        Enter(window, document.Entries[1]);
        Assert.True(popup.IsOpen);
        Rect area = AreaOf(window, Container(window, document.Entries[0]))
            .Union(AreaOf(window, window.FindControl<ListBox>("CompletionList")).Inflate(12))
            .Intersect(AreaOf(window, Named(window, "ScriptScroller")));
        Save(window, "completions", area, default);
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
        ClickMenu(window, "_Generate Audio…");
        GenerateWindow dialog = window.OwnedWindows.OfType<GenerateWindow>().Single();
        Settle();
        return dialog;
    }

    static void Generate(GenerateWindow dialog) {
        Click(dialog.FindControl<Button>("ProceedButton"));
        for(int i = 0; i < 1000 && dialog.IsVisible; i++) {
            Thread.Sleep(10);
            Settle();
        }
        Assert.NotNull(dialog.AudioPath);
    }

    // The part of the page that shows "entry".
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
            Side.Right  => new Point(area.Right + BadgeSize / 2 + 3, area.Center.Y),
            _           => new Point(area.Center.X, area.Y - 7),
        });
    }

    // Puts a number on the first control in "root" that "part" is about.
    static Callout Place(Window window, Visual root, Part part) {
        return Place(window, Find(root, part.Matches).First(), part.Side);
    }

    // Puts a number in the margin, next to "control".
    static Callout AtLeft(Window window, Control control) {
        return new Callout(new Point(-Margin / 2, AreaOf(window, control).Center.Y));
    }

    // Puts a line around the part of the control called "name" that can be seen, and a number on
    // it.
    static Callout Outline(Window window, string name) {
        Control control = Named(window, name);
        Rect area = AreaOf(window, control).Inflate(6);
        if(control.FindAncestorOfType<ScrollViewer>() is ScrollViewer scroller) {
            area = area.Intersect(AreaOf(window, scroller));
        }
        area = area.Intersect(new Rect(window.ClientSize)).Deflate(1.5);
        return new Callout(area.TopRight + new Point(-BadgeSize, 0), area);
    }


    // Drawing

    // Saves what there is in the panel on the right, with numbers on "parts" of it.
    void TakePanel(MainWindow window, string name, params Part[] parts) {
        Control panel = Named(window, "EntryPanel");
        Rect area = AreaOf(window, panel);
        Rect last = AreaOf(window, Find(panel, Labeled("✕ Delete").Matches).Single());
        area = area.WithHeight(last.Bottom - area.Y).Inflate(10);
        Save(window, name, area, default,
             parts.Select(part => Place(window, panel, part)).ToArray());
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

    // Saves what is in "area" of "window" as the screenshot "name", with a blank "margin" around
    // it. Each of "callouts" has its number drawn, starting with 1.
    void Save(Window window, string name, Rect area, Thickness margin, params Callout[] callouts) {
        Settle();
        Vector dpi = new Vector(96, 96) * Scale;
        using var frame = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, Scale), dpi);
        frame.Render(window);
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

    // Saves the whole of "window" as the screenshot "name", in a frame like the one that Windows 11
    // gives it, which a window without a screen doesn't have. Each of "callouts" has its number
    // drawn, starting with 1.
    void SaveFramed(Window window, string name, params Callout[] callouts) {
        const double bar = 32, button = 46, corner = 8;
        Settle();
        Vector dpi = new Vector(96, 96) * Scale;
        Size client = window.ClientSize;
        using var frame = new RenderTargetBitmap(PixelSize.FromSize(client, Scale), dpi);
        frame.Render(window);
        var all = new Rect(0, 0, client.Width + 2, client.Height + bar + 2);
        using var icon =
            new Bitmap(AssetLoader.Open(new Uri("avares://script2audio-gui/logo.ico")));
        using var image = new RenderTargetBitmap(PixelSize.FromSize(all.Size, Scale), dpi);
        using(DrawingContext drawing = image.CreateDrawingContext()) {
            using(drawing.PushGeometryClip(new RectangleGeometry(all, corner, corner))) {
                drawing.FillRectangle(Brushes.White, all);
                drawing.DrawImage(icon, new Rect(12, (bar - 16) / 2 + 1, 16, 16));
                // The minutes that the title goes on to give depend on the day it was taken.
                string caption = window.Title[..(window.Title.IndexOf("script2audio") + 12)];
                var title = new FormattedText(
                    caption, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface(FontFamily.Default), 12, Brushes.Black);
                drawing.DrawText(title, new Point(40, 1 + (bar - title.Height) / 2));

                // The buttons to minimize, maximize and close it.
                var pen = new Pen(Brushes.Black, 1);
                Point middle(int i) => new Point(all.Width - 1 - button * (i + 0.5), 1 + bar / 2);
                drawing.DrawLine(pen, middle(2) + new Point(-5, 0), middle(2) + new Point(5, 0));
                drawing.DrawRectangle(null, pen, new Rect(middle(1) - new Point(5, 5),
                                                          new Size(10, 10)), 1.5, 1.5);
                drawing.DrawLine(pen, middle(0) + new Point(-5, -5), middle(0) + new Point(5, 5));
                drawing.DrawLine(pen, middle(0) + new Point(-5, 5), middle(0) + new Point(5, -5));

                using(drawing.PushTransform(Matrix.CreateTranslation(1, 1 + bar))) {
                    drawing.DrawImage(frame, new Rect(client * Scale), new Rect(client));
                    foreach(Callout callout in callouts) {
                        if(callout.Outline is Rect line) {
                            drawing.DrawRectangle(new Pen(Highlight, 2), line, 4);
                        }
                    }
                    for(int i = 0; i < callouts.Length; i++) {
                        DrawBadge(drawing, i + 1, callouts[i].Badge);
                    }
                }
            }
            drawing.DrawRectangle(null, new Pen(new SolidColorBrush(Color.Parse("#9A9A9A")), 1),
                                  all.Deflate(0.5), corner, corner);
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
