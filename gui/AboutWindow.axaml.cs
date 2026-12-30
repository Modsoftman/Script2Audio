// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog that says what the app is and who made it, and links to the licenses of what it is
// built with. Whoever has the key of Foley Experimental can also turn that on and off here.

using System;
using System.IO;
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
        if(FoleyExperimental.IsAvailable) {
            this.FindControl<CheckBox>("ExperimentalBox").IsChecked =
                FoleyExperimental.IsOn(FoleyExperimental.DefaultFolder);
            this.FindControl<TextBlock>("ExperimentalText").Text = FoleyExperimental.IsLoaded
                ? "When off, scripts can still play them until the app is restarted."
                : "Turning this on takes effect when the app is restarted.";
            this.FindControl<StackPanel>("ExperimentalPanel").IsVisible = true;
        }
    }

    void OnLicenses(object sender, RoutedEventArgs e) => showLicenses?.Invoke();

    void OnExperimental(object sender, RoutedEventArgs e) {
        var box = (CheckBox)sender;
        try {
            FoleyExperimental.TurnOn(FoleyExperimental.DefaultFolder, box.IsChecked == true);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            box.IsChecked = !box.IsChecked;
            this.FindControl<TextBlock>("ExperimentalText").Text =
                $"This couldn't be saved. {ex.Message}";
        }
    }

    void OnOk(object sender, RoutedEventArgs e) => Close();
}
