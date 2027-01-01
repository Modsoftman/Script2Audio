// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog for choosing checkpoints to delete. It closes with an array of their names, or null if
// the user cancels.

using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

public class DeleteCheckpointWindow: Window {
    readonly ListBox list;

    // The XAML loader needs a constructor without parameters.
    public DeleteCheckpointWindow(): this(new ScriptHistory(new ScriptDocument(), "")) {
    }

    // Lists the checkpoints in their order in the history.
    public DeleteCheckpointWindow(ScriptHistory history) {
        AvaloniaXamlLoader.Load(this);
        list = this.FindControl<ListBox>("CheckpointList");
        var deleteButton = this.FindControl<Button>("DeleteButton");
        list.ItemsSource = history.Checkpoints.Select(checkpoint => checkpoint.Name).ToArray();
        var countText = this.FindControl<TextBlock>("CountText");
        list.SelectionChanged += (_, _) => {
            deleteButton.IsEnabled = list.SelectedItems.Count > 0;
            countText.Text = $"{list.SelectedItems.Count} selected";
        };
    }

    void OnDelete(object sender, RoutedEventArgs e) {
        Close(list.SelectedItems.Cast<string>().ToArray());
    }

    void OnCancel(object sender, RoutedEventArgs e) => Close(null);
}
