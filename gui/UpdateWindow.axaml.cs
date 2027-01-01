// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog that offers a newer version of script2audio. An installed copy downloads the new
// setup here, and closes with Install and its path, for the main window to run it. A copy that
// wasn't installed by the setup offers the release page instead.

using System;
using System.IO;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

public enum UpdateAction { Later, Skip, Install, OpenPage }

public class UpdateWindow: Window {
    // How high the notes can be, and how high they always are while something has taken room from
    // them, for text of the default size.
    const double MostNotes = 284, LeastNotes = 28;

    readonly Update update;
    readonly UpdateCheck check;
    readonly bool canInstall;
    readonly string folder;
    readonly Button installButton, skipButton, laterButton;
    readonly ProgressBar downloadBar;
    readonly TextBlock percentText;
    readonly StackPanel body, downloadPanel;
    readonly ScrollViewer notes;
    readonly Border errorPanel;

    // How high the notes are while nothing is downloaded.
    double notesHeight;

    CancellationTokenSource downloading;

    // The XAML loader needs a constructor without parameters.
    public UpdateWindow(): this(new Update(new Version(1, 0, 0), "", "", null, null), null,
                                false, null) {
    }

    // Offers "update", which "check" downloads. "isInstalled" is whether the running copy was put
    // there by the setup, so that the new setup would replace it. "folder" is where to put that.
    public UpdateWindow(Update update, UpdateCheck check, bool isInstalled, string folder) {
        this.update = update;
        this.check = check;
        this.folder = folder;
        canInstall = isInstalled && update.SetupUrl is not null;
        AvaloniaXamlLoader.Load(this);
        installButton = this.FindControl<Button>("InstallButton");
        skipButton = this.FindControl<Button>("SkipButton");
        laterButton = this.FindControl<Button>("LaterButton");
        downloadBar = this.FindControl<ProgressBar>("DownloadBar");
        percentText = this.FindControl<TextBlock>("PercentText");
        body = this.FindControl<StackPanel>("Body");
        downloadPanel = this.FindControl<StackPanel>("DownloadPanel");
        notes = this.FindControl<ScrollViewer>("NotesScroller");
        errorPanel = this.FindControl<Border>("ErrorPanel");

        this.FindControl<TextBlock>("HeadingText").Text =
            $"script2audio {update.Version.ToString(3)} is available";
        this.FindControl<TextBlock>("CurrentText").Text =
            $"You have version {check?.Current.ToString(3)}.";
        this.FindControl<MarkdownView>("NotesView").Markdown =
            update.Notes.Trim() == "" ? "(No notes were given.)" : update.Notes.Trim();
        this.FindControl<TextBlock>("ExplanationText").Text = canInstall
            ? "Install Now downloads the setup, closes script2audio and installs the new " +
              "version, then opens it again. Your scripts, TaskAGI key and speech are kept."
            : isInstalled
            ? "This release has no setup to download, so get it from its page on GitHub."
            : "This copy of script2audio wasn't installed with the setup, so get the new " +
              "version from its page on GitHub.";
        installButton.Content = canInstall ? "Install Now" : "Open Release Page";
        notes.MaxHeight = MostNotes * TextSizes.Growth;
        // By now, DialogSizes has said how high the window can be.
        Opened += (_, _) => {
            UpdateLayout();
            double rest = body.DesiredSize.Height - notes.DesiredSize.Height +
                          this.FindControl<Border>("Footer").Bounds.Height;
            SetNotesHeight(Math.Min(notes.MaxHeight, MaxHeight - rest));
            UpdateLayout();
            notesHeight = notes.Bounds.Height;
        };
        Closing += (_, _) => downloading?.Cancel();
    }

    void SetNotesHeight(double height) {
        notes.MaxHeight = Math.Max(height, LeastNotes * TextSizes.Growth);
    }

    // Shows how far the download has got, or why it ended, or neither if both are null. The notes
    // get smaller by as much, so that the buttons stay where they are.
    void ShowBelow(Control part) {
        downloadPanel.IsVisible = part == downloadPanel;
        errorPanel.IsVisible = part == errorPanel;
        part.Measure(new Size(body.Bounds.Width, double.PositiveInfinity));
        SetNotesHeight(notesHeight - part.DesiredSize.Height);
    }

    void ShowError(string heading, string problem) {
        this.FindControl<TextBlock>("ErrorHeading").Text = heading;
        this.FindControl<TextBlock>("ErrorText").Text = problem;
        ShowBelow(errorPanel);
    }

    // The setup that was downloaded, when the window closes with Install.
    public string SetupPath { get; private set; }

    async void OnInstall(object sender, RoutedEventArgs e) {
        if(!canInstall) {
            Close(UpdateAction.OpenPage);
            return;
        }
        downloading = new CancellationTokenSource();
        installButton.IsEnabled = skipButton.IsEnabled = false;
        laterButton.Content = "Cancel";
        downloadBar.Value = 0;
        downloadBar.IsIndeterminate = true;
        percentText.Text = "";
        ShowBelow(downloadPanel);
        var progress = new Progress<double>(part => {
            downloadBar.IsIndeterminate = false;
            downloadBar.Value = part;
            percentText.Text = $"{Math.Floor(part * 100)}%";
        });
        try {
            SetupPath = await check.DownloadAsync(update, folder, progress, downloading.Token);
            Close(UpdateAction.Install);
        } catch(Exception ex) when(UpdateCheck.IsFailure(ex) || ex is OperationCanceledException) {
            if(!IsVisible) return;
            bool isCancelled = downloading.IsCancellationRequested;
            errorPanel.Classes.Set("mild", isCancelled);
            ShowError(isCancelled ? "The download was cancelled."
                                  : "The setup couldn't be downloaded.",
                      isCancelled ? null : ex.Message);
            installButton.IsEnabled = skipButton.IsEnabled = true;
            laterButton.Content = "Later";
        } finally {
            downloading = null;
        }
    }

    void OnSkip(object sender, RoutedEventArgs e) => Close(UpdateAction.Skip);

    // While the setup downloads, this is Cancel, which stops that and leaves the window open.
    void OnLater(object sender, RoutedEventArgs e) {
        if(downloading is not null) {
            downloading.Cancel();
            return;
        }
        Close(UpdateAction.Later);
    }
}
