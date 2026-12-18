// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog that says what the app is and who made it.

using System.Reflection;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

public class AboutWindow: Window {
    public AboutWindow() {
        AvaloniaXamlLoader.Load(this);
        // The build sets the version from the file VERSION at the top of the repository.
        var version = typeof(AboutWindow).Assembly.GetName().Version;
        this.FindControl<TextBlock>("VersionText").Text = $"Version {version.ToString(3)}";
    }

    void OnOk(object sender, RoutedEventArgs e) => Close();
}
