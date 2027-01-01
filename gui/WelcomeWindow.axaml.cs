// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The splash screen, which offers the tutorial when the app opens. It closes with true if the
// user wants it, and false if they don't.

using System;
using System.IO;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Threading;

public class WelcomeWindow: Window {
    // How many dots there are after the text while it checks, and how long each number stays.
    const int MostDots = 3;
    static readonly TimeSpan DotTime = TimeSpan.FromMilliseconds(400);

    readonly TextBlock checkText, dotsText;
    readonly DispatcherTimer dotTimer;
    int dots;

    // It opens saying that it checks for a new version, and can't be answered until IsReady is set.
    public WelcomeWindow() {
        AvaloniaXamlLoader.Load(this);
        checkText = this.FindControl<TextBlock>("CheckText");
        dotsText = this.FindControl<TextBlock>("DotsText");
        dotTimer = new DispatcherTimer { Interval = DotTime };
        dotTimer.Tick += (_, _) => ShowNextDot();
        ShowNextDot();
        // This reads it in the background, as the window has to open at once.
        this.FindControl<CoverHeader>("Cover").Path =
            Path.Combine(MainWindow.ExampleFolder, "art", "cover.jpg");
        Opened += (_, _) => {
            if(!HasResult) dotTimer.Start();
        };
        Closed += (_, _) => dotTimer.Stop();
    }

    void ShowNextDot() {
        dots = dots % MostDots + 1;
        dotsText.Text = new string('.', dots);
    }

    // Whether the user asked not to be shown this again, however they closed it.
    public bool IsUnwanted => this.FindControl<CheckBox>("HideBox").IsChecked == true;

    // Whether ShowResult has been called.
    public bool HasResult { get; private set; }

    // Says what the check found instead of that it checks. "isLatest" is whether there is nothing
    // newer.
    public void ShowResult(string result, bool isLatest = false) {
        HasResult = true;
        dotTimer.Stop();
        checkText.Text = isLatest ? $"✓  {result}" : result;
        if(isLatest) {
            checkText[!TextBlock.ForegroundProperty] = new DynamicResourceExtension("AudioBrush");
        }
        dotsText.IsVisible = false;
    }

    // Whether the window can be answered. That has to wait until any newer version has been dealt
    // with, because installing one closes the app. The window can be closed before that, so that
    // nobody is stuck in it.
    public bool IsReady {
        get => this.FindControl<StackPanel>("Buttons").IsEnabled;
        set => this.FindControl<StackPanel>("Buttons").IsEnabled = value;
    }

    void OnOpen(object sender, RoutedEventArgs e) => Close(true);

    void OnLater(object sender, RoutedEventArgs e) => Close(false);
}
