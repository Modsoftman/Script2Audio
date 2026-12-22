// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog that offers a newer version of script2audio. An installed copy downloads the new
// setup here, and closes with Install and its path, for the main window to run it. A copy that
// wasn't installed by the setup offers the release page instead.

using System;
using System.IO;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

// What the user chose to do about an update.
public enum UpdateAction { Later, Skip, Install, OpenPage }

public class UpdateWindow: Window {
    readonly Update update;
    readonly UpdateCheck check;
    readonly bool canInstall;
    readonly string folder;
    readonly Button installButton, skipButton, laterButton;
    readonly ProgressBar downloadBar;
    readonly TextBlock errorText;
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
        errorText = this.FindControl<TextBlock>("ErrorText");

        this.FindControl<TextBlock>("HeadingText").Text =
            $"script2audio {update.Version.ToString(3)} is available.";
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
        Closing += (_, _) => downloading?.Cancel();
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
        errorText.IsVisible = false;
        downloadBar.Value = 0;
        downloadBar.IsIndeterminate = true;
        downloadBar.IsVisible = true;
        var progress = new Progress<double>(part => {
            downloadBar.IsIndeterminate = false;
            downloadBar.Value = part;
        });
        try {
            SetupPath = await check.DownloadAsync(update, folder, progress, downloading.Token);
            Close(UpdateAction.Install);
        } catch(Exception ex) when(UpdateCheck.IsFailure(ex) || ex is OperationCanceledException) {
            if(!IsVisible) return;
            errorText.Text = downloading.IsCancellationRequested
                ? "The download was cancelled."
                : $"The setup couldn't be downloaded: {ex.Message}";
            errorText.IsVisible = true;
            downloadBar.IsVisible = false;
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
