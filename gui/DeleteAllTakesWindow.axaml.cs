// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The last warning before all the takes of a script, or of every script, are deleted. It closes
// with whether to do it.

using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

public class DeleteAllTakesWindow: Window {
    // Whether to keep the takes of the script that is open, when this is about every script.
    public bool KeepsScript => keepBox.IsVisible && keepBox.IsChecked == true;

    readonly CheckBox keepBox;

    // The XAML loader needs a constructor without parameters.
    public DeleteAllTakesWindow(): this(new TakeTotals(0, 0, 0), new TakeTotals(0, 0, 0), 0) {
    }

    // Says what deleting all the takes of one script would cost.
    public DeleteAllTakesWindow(ScriptTakes takes) {
        AvaloniaXamlLoader.Load(this);
        keepBox = this.FindControl<CheckBox>("KeepScriptBox");
        Show(takes.Used + takes.Unused, "including every one that the script uses", "about");
        DeleteTakesWindow.ShowMistakes(this.FindControl<TextBlock>("MistakesText"), takes);
    }

    // Says the same for "all", those of every script, which can't be brought back. "others" is
    // without those of the script that is open. The user chooses between them if they differ.
    // "mistakenCount" is how many of its dialogs have mistakes in them, so that their takes can't
    // be told from the others. The totals of the synthesized sounds, which are deleted too, can be
    // null.
    public DeleteAllTakesWindow(TakeTotals all, TakeTotals others, int mistakenCount,
                                TakeTotals allSounds = null, TakeTotals otherSounds = null) {
        AvaloniaXamlLoader.Load(this);
        keepBox = this.FindControl<CheckBox>("KeepScriptBox");
        HelpLink.SetTopic(this, "delete-the-takes-of-all-scripts");
        keepBox.IsVisible = others.Count < all.Count || otherSounds?.Count < allSounds?.Count;
        this.FindControl<TextBlock>("WarningText").Text =
            "⚠ WARNING: SPEECH WILL BE LOST FOREVER ⚠";
        this.FindControl<TextBlock>("UndoText").Text =
            "⚠ THIS CAN'T BE UNDONE. Edit > Undo won't bring any of it back, and neither will " +
            "anything else.";
        this.FindControl<TextBlock>("MistakesText").Text =
            $"⚠ {(mistakenCount == 1 ? "1 dialog has a mistake" :
                  $"{mistakenCount} dialogs have mistakes")} in the script that is open, so any " +
            "takes of those can't be recognized, and will be deleted.";
        keepBox.IsCheckedChanged += (_, _) => ShowChoice();
        ShowChoice();

        void ShowChoice() {
            TakeTotals chosen = KeepsScript ? others : all;
            TakeTotals sounds = KeepsScript ? otherSounds : allSounds;
            var soundsText = this.FindControl<TextBlock>("SoundsText");
            soundsText.IsVisible = sounds?.Count > 0;
            if(sounds is not null) {
                soundsText.Text = $"This also deletes {DescribeSounds(sounds)}. Making them " +
                                  "again is free.";
            }
            Show(chosen, KeepsScript
                ? "for every OTHER script that you have ever generated speech for on this computer"
                : "for EVERY script that you have ever generated speech for on this computer",
                "very roughly");
            this.FindControl<TextBlock>("OthersText").Text = KeepsScript
                ? "⚠ All your other scripts lose their speech. Only what the script that is open " +
                  "says now is kept, and not speech from before you changed it."
                : "⚠ This isn't only about the script that is open. All your other scripts lose " +
                  "their speech too.";
            this.FindControl<TextBlock>("MistakesText").IsVisible =
                KeepsScript && mistakenCount > 0;
            this.FindControl<Button>("DeleteAllButton").IsEnabled =
                chosen.Count > 0 || sounds?.Count > 0;
        }
    }

    public static string DescribeSounds(TakeTotals sounds) =>
        $"{sounds.Count} synthesized sound{(sounds.Count == 1 ? "" : "s")}, " +
        DeleteTakesWindow.DescribeSize(sounds);

    // "which" says which takes the totals are of. "precision" is how good the estimate of the
    // minutes is.
    void Show(TakeTotals all, string which, string precision) {
        this.FindControl<TextBlock>("TotalsText").Text =
            $"You are about to delete {DeleteTakesWindow.Count(all.Count, true)}, " +
            $"{DeleteTakesWindow.DescribeSize(all)} on disk, {which}.";
        this.FindControl<TextBlock>("CostText").Text =
            $"⚠ Generating {(all.Count == 1 ? "it" : "them all")} again would use " +
            $"{DeleteTakesWindow.DescribeMinutes(all).Replace("about", precision)} minutes of " +
            "your TaskAGI plan.";
    }

    // Nobody should delete anything by pressing Enter or the space bar twice.
    protected override void OnOpened(EventArgs e) {
        base.OnOpened(e);
        this.FindControl<Button>("KeepButton").Focus();
    }

    void OnDelete(object sender, RoutedEventArgs e) => Close(true);

    void OnCancel(object sender, RoutedEventArgs e) => Close(false);
}
