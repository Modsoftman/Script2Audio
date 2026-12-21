// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog for deleting takes of the whole script. It closes with true to delete all of them,
// false to delete only those that aren't used, or null if the user cancels.

using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

public class DeleteTakesWindow: Window {
    readonly ScriptTakes takes;
    readonly RadioButton allButton;

    // The XAML loader needs a constructor without parameters.
    public DeleteTakesWindow(): this(new DialogSampler(new SpeechCache(null, ""))
                                         .FindAllTakes(new ScriptDocument())) {
    }

    // Shows how many of "takes" there are of each kind.
    public DeleteTakesWindow(ScriptTakes takes) {
        AvaloniaXamlLoader.Load(this);
        this.takes = takes;
        Show("Used", takes.Used);
        Show("Unused", takes.Unused);
        ShowMistakes(this.FindControl<TextBlock>("MistakesText"), takes);

        // Deleting everything is never chosen for the user.
        var unusedButton = this.FindControl<RadioButton>("UnusedButton");
        var deleteButton = this.FindControl<Button>("DeleteButton");
        allButton = this.FindControl<RadioButton>("AllButton");
        unusedButton.IsEnabled = takes.Unused.Count > 0;
        unusedButton.IsChecked = takes.Unused.Count > 0;
        allButton.IsEnabled = takes.Used.Count + takes.Unused.Count > 0;
        deleteButton.IsEnabled = takes.Unused.Count > 0;
        allButton.IsCheckedChanged += (_, _) => deleteButton.IsEnabled = true;
    }

    void Show(string name, TakeTotals totals) {
        this.FindControl<TextBlock>($"{name}Count").Text = $"{totals.Count}";
        this.FindControl<TextBlock>($"{name}Size").Text = DescribeSize(totals);
        this.FindControl<TextBlock>($"{name}Minutes").Text = DescribeMinutes(totals);
    }

    // Says in "text" how many dialogs were left out of "takes", if any were.
    public static void ShowMistakes(TextBlock text, ScriptTakes takes) {
        text.IsVisible = takes.MistakenCount > 0;
        text.Text = takes.MistakenCount == 1
            ? "1 dialog has a mistake in it, so its takes aren't counted and won't be deleted."
            : $"{takes.MistakenCount} dialogs have mistakes in them, so their takes aren't " +
              "counted and won't be deleted.";
    }

    // Returns "count" takes in words. Those that aren't "isAll" are the unused ones.
    public static string Count(int count, bool isAll) {
        return $"{count} {(isAll ? "" : "unused ")}take{(count == 1 ? "" : "s")}";
    }

    public static string DescribeSize(TakeTotals totals) {
        return totals.Bytes == 0 ? "0 MB" : ExportOptionsWindow.DescribeSize(totals.Bytes);
    }

    // The minutes can only be estimated, from the length of the text.
    public static string DescribeMinutes(TakeTotals totals) {
        return totals.Count == 0 ? "0"
            : totals.Minutes < 0.01 ? "less than 0.01"
            : string.Create(CultureInfo.InvariantCulture, $"about {totals.Minutes:0.00}");
    }

    async void OnDelete(object sender, RoutedEventArgs e) {
        if(allButton.IsChecked != true) {
            Close(false);
        } else if(await new DeleteAllTakesWindow(takes).ShowDialog<bool>(this)) {
            Close(true);
        }
    }

    void OnCancel(object sender, RoutedEventArgs e) => Close(null);
}
