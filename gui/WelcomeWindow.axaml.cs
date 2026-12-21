// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The splash screen, which offers the example script when the app opens. It closes with true if the
// user wants it, and false if they don't.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

public class WelcomeWindow: Window {
    public WelcomeWindow() {
        AvaloniaXamlLoader.Load(this);
    }

    // Whether the user asked not to be shown this again, however they closed it.
    public bool IsUnwanted => this.FindControl<CheckBox>("HideBox").IsChecked == true;

    // Whether a newer version is being looked for or offered. That has to be dealt with before the
    // example, because installing one closes the app. The window can still be closed, so that
    // nobody is stuck in it.
    public bool IsChecking {
        get => this.FindControl<TextBlock>("CheckingText").IsVisible;
        set {
            this.FindControl<TextBlock>("CheckingText").IsVisible = value;
            this.FindControl<StackPanel>("Buttons").IsEnabled = !value;
        }
    }

    void OnOpen(object sender, RoutedEventArgs e) => Close(true);

    void OnLater(object sender, RoutedEventArgs e) => Close(false);
}
