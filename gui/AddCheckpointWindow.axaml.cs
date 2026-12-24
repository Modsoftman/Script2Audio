// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog that asks for the name of a new checkpoint. It closes with the name, or null if the
// user cancels.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

public class AddCheckpointWindow: Window {
    readonly TextBox nameBox;

    // The XAML loader needs a constructor without parameters.
    public AddCheckpointWindow(): this(new ScriptHistory(new ScriptDocument(), "")) {
    }

    // Asks for a name that isn't in the history yet, and suggests one.
    public AddCheckpointWindow(ScriptHistory history) {
        AvaloniaXamlLoader.Load(this);
        nameBox = this.FindControl<TextBox>("NameBox");
        var addButton = this.FindControl<Button>("AddButton");
        var takenText = this.FindControl<TextBlock>("TakenText");
        nameBox.TextChanged += (_, _) => Check();

        int number = 1;
        while(history.FindCheckpoint($"Checkpoint {number}") is not null) number++;
        nameBox.Text = $"Checkpoint {number}";
        Check();
        Opened += (_, _) => {
            nameBox.Focus();
            nameBox.SelectAll();
        };

        void Check() {
            string name = nameBox.Text ?? "";
            bool isTaken = history.FindCheckpoint(name) is not null;
            takenText.Opacity = isTaken ? 1 : 0;
            addButton.IsEnabled = !isTaken && name.Trim() != "";
        }
    }

    void OnAdd(object sender, RoutedEventArgs e) => Close(nameBox.Text.Trim());

    void OnCancel(object sender, RoutedEventArgs e) => Close(null);
}
