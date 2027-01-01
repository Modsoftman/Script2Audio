// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog for deleting takes of the whole script, and its synthesized sounds. It closes with
// whether to delete what is chosen in it.

using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

public class DeleteTakesWindow: Window {
    // At most one of the first two is true. If neither is, the takes are kept.
    public bool DeletesUnused => unusedButton.IsChecked == true;
    public bool DeletesAll => allButton.IsChecked == true;
    public bool DeletesSounds => soundsBox.IsChecked == true;

    readonly ScriptTakes takes;
    readonly TakeTotals sounds;
    readonly RadioButton unusedButton, allButton;
    readonly CheckBox soundsBox;

    // The XAML loader needs a constructor without parameters.
    public DeleteTakesWindow(): this(new DialogSampler(new SpeechCache(null, ""))
                                         .FindAllTakes(new ScriptDocument()), null) {
    }

    // Shows how many takes there are of each kind. "sounds" has the totals of what is kept of the
    // synthesized sounds of the script, or is null if it has none.
    public DeleteTakesWindow(ScriptTakes takes, TakeTotals sounds) {
        AvaloniaXamlLoader.Load(this);
        (this.takes, this.sounds) = (takes, sounds);
        Show("Used", takes.Used);
        Show("Unused", takes.Unused);
        ShowMistakes(this.FindControl<TextBlock>("MistakesText"), takes);

        // Deleting everything is never chosen for the user.
        unusedButton = this.FindControl<RadioButton>("UnusedButton");
        allButton = this.FindControl<RadioButton>("AllButton");
        soundsBox = this.FindControl<CheckBox>("SoundsBox");
        unusedButton.IsEnabled = takes.Unused.Count > 0;
        allButton.IsEnabled = takes.Used.Count + takes.Unused.Count > 0;
        (takes.Unused.Count > 0 ? unusedButton : this.FindControl<RadioButton>("KeepButton"))
            .IsChecked = true;

        // There can be some in memory even if there are no files.
        soundsBox.IsEnabled = sounds is not null;
        this.FindControl<TextBlock>("SoundsText").Text =
            sounds is null ? "This script has none."
            : (sounds.Count == 0 ? "None are on disk yet. "
               : $"{sounds.Count} {(sounds.Count == 1 ? "is" : "are")} on disk, " +
                 $"{DescribeSize(sounds)}. ") +
              "They sound the same when they are made again, which is free but can take a while.";

        unusedButton.IsCheckedChanged += (_, _) => ShowChoice();
        allButton.IsCheckedChanged += (_, _) => ShowChoice();
        soundsBox.IsCheckedChanged += (_, _) => ShowChoice();
        ShowChoice();

        void ShowChoice() => this.FindControl<Button>("DeleteButton").IsEnabled =
            DeletesUnused || DeletesAll || DeletesSounds;
    }

    void Show(string name, TakeTotals totals) {
        this.FindControl<TextBlock>($"{name}Count").Text = $"{totals.Count}";
        this.FindControl<TextBlock>($"{name}Size").Text = DescribeSize(totals);
        this.FindControl<TextBlock>($"{name}Minutes").Text = DescribeMinutes(totals);
    }

    // Says how many dialogs were left out of the takes, if any were.
    public static void ShowMistakes(TextBlock text, ScriptTakes takes) {
        text.IsVisible = takes.MistakenCount > 0;
        text.Text = takes.MistakenCount == 1
            ? "1 dialog has a mistake in it, so its takes aren't counted and won't be deleted."
            : $"{takes.MistakenCount} dialogs have mistakes in them, so their takes aren't " +
              "counted and won't be deleted.";
    }

    // Returns the number of takes in words. Those that aren't "isAll" are the unused ones.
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
        if(DeletesAll) {
            var warning = new DeleteAllTakesWindow(takes, DeletesSounds ? sounds : null);
            if(!await warning.ShowDialog<bool>(this)) return;
        }
        Close(true);
    }

    void OnCancel(object sender, RoutedEventArgs e) => Close(false);
}
