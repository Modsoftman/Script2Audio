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

    // Shows the totals and the warnings for whether the script's own takes are kept, or is null if
    // this is about one script.
    readonly Action<bool> showChoice;

    // The XAML loader needs a constructor without parameters.
    public DeleteAllTakesWindow(): this(new TakeTotals(0, 0, 0), new TakeTotals(0, 0, 0), 0) {
    }

    // Says what deleting all the takes of one script would cost. "sounds" has the totals of its
    // synthesized sounds if those go too, or is null.
    public DeleteAllTakesWindow(ScriptTakes takes, TakeTotals sounds = null) {
        AvaloniaXamlLoader.Load(this);
        keepBox = this.FindControl<CheckBox>("KeepScriptBox");
        Show(takes.Used + takes.Unused, "including every one that the script uses", "about");
        ShowSounds(sounds);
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
        this.FindControl<StackPanel>("KeepPanel").IsVisible = keepBox.IsVisible =
            others.Count < all.Count || otherSounds?.Count < allSounds?.Count;
        this.FindControl<TextBlock>("HeadingText").Text = "Delete the Takes of All Scripts";
        this.FindControl<TextBlock>("WarningText").Text =
            "SPEECH WILL BE LOST FOREVER";
        this.FindControl<TextBlock>("UndoText").Text =
            "THIS CAN'T BE UNDONE. Edit > Undo won't bring any of it back, and neither will " +
            "anything else.";
        this.FindControl<TextBlock>("LostText").Text =
            $"{(mistakenCount == 1 ? "1 dialog has a mistake" :
                  $"{mistakenCount} dialogs have mistakes")} in the script that is open, so any " +
            "takes of those can't be recognized, and will be deleted.";
        showChoice = ShowChoice;
        keepBox.IsCheckedChanged += (_, _) => ShowChoice(KeepsScript);
        ShowChoice(KeepsScript);

        void ShowChoice(bool isKept) {
            TakeTotals chosen = isKept ? others : all;
            TakeTotals sounds = isKept ? otherSounds : allSounds;
            ShowSounds(sounds);
            Show(chosen, isKept
                ? "for every OTHER script that you have ever generated speech for on this computer"
                : "for EVERY script that you have ever generated speech for on this computer",
                "very roughly");
            this.FindControl<TextBlock>("OthersText").Text = isKept
                ? "All your other scripts lose their speech. Only what the script that is open " +
                  "says now is kept, and not speech from before you changed it."
                : "This isn't only about the script that is open. All your other scripts lose " +
                  "their speech too.";
            this.FindControl<Border>("LostPanel").IsVisible = isKept && mistakenCount > 0;
            this.FindControl<Button>("DeleteAllButton").IsEnabled =
                chosen.Count > 0 || sounds?.Count > 0;
        }
    }

    void ShowSounds(TakeTotals sounds) {
        var text = this.FindControl<TextBlock>("SoundsText");
        text.IsVisible = sounds?.Count > 0;
        if(text.IsVisible) {
            text.Text = $"This also deletes {DescribeSounds(sounds)}. Making them again is free.";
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
            $"Generating {(all.Count == 1 ? "it" : "them all")} again would use " +
            $"{DeleteTakesWindow.DescribeMinutes(all).Replace("about", precision)} minutes of " +
            "your TaskAGI plan.";
    }

    // Nobody should delete anything by pressing Enter or the space bar twice.
    protected override void OnOpened(EventArgs e) {
        base.OnOpened(e);
        this.FindControl<Button>("KeepButton").Focus();
        if(KeepsScript) KeepRoom();
    }

    // Makes both parts as high as the longer of their texts, so that neither the check box nor the
    // buttons move when it is changed.
    void KeepRoom() {
        Control[] parts = [this.FindControl<Border>("WarningPanel"),
                           this.FindControl<StackPanel>("LossPanel")];
        foreach(bool isKept in new[] { false, true }) {
            showChoice(isKept);
            UpdateLayout();
            foreach(Control part in parts) {
                part.MinHeight = Math.Max(part.MinHeight, part.Bounds.Height);
            }
        }
    }

    void OnDelete(object sender, RoutedEventArgs e) => Close(true);

    void OnCancel(object sender, RoutedEventArgs e) => Close(false);
}
