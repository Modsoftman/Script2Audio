// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog that sets the TaskAGI key, and the day of the month that the account's minutes start
// again. It closes with true if the user saves them, and false if they cancel.

using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

public class SetKeyWindow: Window {
    readonly TextBox keyBox;
    readonly ComboBox dayBox;

    // The XAML loader needs a constructor without parameters.
    public SetKeyWindow(): this("", 1, false) {
    }

    // Starts with "saved", the key that is saved now, or null, and "rolloverDay". "isOverridden" is
    // whether the environment variable is used instead of the key.
    public SetKeyWindow(string saved, int rolloverDay, bool isOverridden) {
        AvaloniaXamlLoader.Load(this);
        keyBox = this.FindControl<TextBox>("KeyBox");
        dayBox = this.FindControl<ComboBox>("DayBox");
        dayBox.ItemsSource = Enumerable.Range(1, 31).ToArray();
        dayBox.SelectedItem = rolloverDay;
        var saveButton = this.FindControl<Button>("SaveButton");
        var invalidText = this.FindControl<TextBlock>("InvalidText");
        var environmentText = this.FindControl<TextBlock>("EnvironmentText");
        environmentText.Text = $"The environment variable {ApiKey.Variable} is set, and is used " +
                               "instead of this key.";
        environmentText.IsVisible = isOverridden;
        keyBox.TextChanged += (_, _) => Check();
        keyBox.Text = saved;
        Check();
        Opened += (_, _) => {
            keyBox.Focus();
            keyBox.SelectAll();
        };

        void Check() {
            bool isValid = Key == "" || ApiKey.IsValid(Key);
            invalidText.Opacity = isValid ? 0 : 1;
            saveButton.IsEnabled = isValid;
        }
    }

    // The key to save, which is empty to remove the one that is saved. Copying a key can easily
    // take in a space or a line break.
    public string Key => (keyBox.Text ?? "").Trim();

    public int RolloverDay => (int)dayBox.SelectedItem;

    void OnSave(object sender, RoutedEventArgs e) => Close(true);

    void OnCancel(object sender, RoutedEventArgs e) => Close(false);
}
