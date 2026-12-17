// SPDX-License-Identifier: MIT
//
// The dialog that says what the app is and who made it.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

public class AboutWindow: Window {
    public AboutWindow() {
        AvaloniaXamlLoader.Load(this);
    }

    void OnOk(object sender, RoutedEventArgs e) => Close();
}
