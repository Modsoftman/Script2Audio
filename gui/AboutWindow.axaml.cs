// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog that says what the app is and who made it, and links to the licenses of what it is
// built with.

using System;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

public class AboutWindow: Window {
    readonly Action showLicenses;

    // The XAML loader needs a constructor without parameters.
    public AboutWindow(): this(null) {
    }

    // "showLicenses" opens the page of third-party licenses.
    public AboutWindow(Action showLicenses) {
        this.showLicenses = showLicenses;
        AvaloniaXamlLoader.Load(this);
        // The build sets the version from the file VERSION at the top of the repository.
        var version = typeof(AboutWindow).Assembly.GetName().Version;
        this.FindControl<TextBlock>("VersionText").Text = $"Version {version.ToString(3)}";
    }

    void OnLicenses(object sender, RoutedEventArgs e) => showLicenses?.Invoke();

    void OnOk(object sender, RoutedEventArgs e) => Close();
}
