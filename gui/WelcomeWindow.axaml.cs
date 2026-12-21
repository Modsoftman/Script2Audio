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

    void OnOpen(object sender, RoutedEventArgs e) => Close(true);

    void OnLater(object sender, RoutedEventArgs e) => Close(false);
}
