// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The window that shows the notes of every release of script2audio, newest first, as GitHub has
// them. It asks GitHub once it is open, and says so if it can't.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;

public class ReleaseNotesWindow: Window {
    readonly UpdateCheck check;
    readonly TextBlock statusText;
    readonly StackPanel releaseList;
    readonly CancellationTokenSource closing = new();

    // The XAML loader needs a constructor without parameters.
    public ReleaseNotesWindow(): this(null) {
    }

    // Shows the releases, and marks the one that is running.
    public ReleaseNotesWindow(UpdateCheck check) {
        this.check = check;
        AvaloniaXamlLoader.Load(this);
        statusText = this.FindControl<TextBlock>("StatusText");
        releaseList = this.FindControl<StackPanel>("ReleaseList");
        this.FindControl<HyperlinkButton>("PageLink").NavigateUri =
            new Uri(UpdateCheck.ReleasesPage);
        Closing += (_, _) => closing.Cancel();
        if(check is not null) Listing = LoadAsync();
    }

    // Ends once the releases are shown, or it is known why they can't be.
    public Task Listing { get; } = Task.CompletedTask;


    // LOAD ASYNC
    // Asks GitHub for the releases and shows them, or says why it couldn't.
    //
    async Task LoadAsync() {
        List<Release> releases;
        try {
            releases = await check.ListAsync(closing.Token);
        } catch(Exception ex) when(UpdateCheck.IsFailure(ex) || ex is OperationCanceledException) {
            if(!closing.IsCancellationRequested) {
                statusText.Text = $"Couldn't get the release notes from GitHub.\n\n{ex.Message}";
            }
            return;
        }
        if(releases.Count == 0) {
            statusText.Text = "There are no releases yet.";
            return;
        }
        // Each heading says which is the user's.
        statusText.IsVisible = false;
        foreach(Release release in releases) AddRelease(release);
    }

    void AddRelease(Release release) {
        if(releaseList.Children.Count > 0) {
            releaseList.Children.Add(new Border {
                Height     = 1,
                Margin     = new Thickness(0, 10),
                [!Border.BackgroundProperty] = new DynamicResourceExtension("RuleBrush"),
            });
        }
        string heading = $"script2audio {release.Version.ToString(3)}";
        if(release.Version == check.Current) heading += " (you have this one)";
        releaseList.Children.Add(new SelectableTextBlock {
            Text         = heading,
            FontWeight   = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            [!TextBlock.FontSizeProperty] = new DynamicResourceExtension("ChapterTextSize"),
        });
        if(release.Date is DateTime date) {
            releaseList.Children.Add(new TextBlock {
                Text    = date.ToLocalTime().ToString("D", CultureInfo.CurrentCulture),
                [!TextBlock.ForegroundProperty] = new DynamicResourceExtension("QuietBrush"),
                [!TextBlock.FontSizeProperty] = new DynamicResourceExtension("NoteTextSize"),
            });
        }
        releaseList.Children.Add(new MarkdownView {
            Markdown = release.Notes.Trim() == "" ? "(No notes were given.)" : release.Notes,
            Margin   = new Thickness(0, 4, 0, 0),
        });
    }

    void OnClose(object sender, RoutedEventArgs e) => Close();
}
