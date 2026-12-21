// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The bar for find and replace. It only says what the user wants: the main window searches the
// script, and says how many matches there are.

using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;

public class FindBar: UserControl {
    readonly TextBox findBox, replaceBox;
    readonly ComboBox scopeBox;
    readonly CheckBox caseBox, wordsBox;
    readonly TextBlock countText;
    readonly WrapPanel replaceRow;

    // Whether the text is being changed by Open, which its caller knows about.
    bool isOpening;

    // Raised when what to find changes.
    public event Action Edited;

    // Raised with true for the next match, or false for the one before.
    public event Action<bool> MoveRequested;

    public event Action ReplaceRequested, ReplaceAllRequested, CloseRequested;

    public FindBar() {
        AvaloniaXamlLoader.Load(this);
        findBox = this.FindControl<TextBox>("FindBox");
        replaceBox = this.FindControl<TextBox>("ReplaceBox");
        scopeBox = this.FindControl<ComboBox>("ScopeBox");
        caseBox = this.FindControl<CheckBox>("CaseBox");
        wordsBox = this.FindControl<CheckBox>("WordsBox");
        countText = this.FindControl<TextBlock>("CountText");
        replaceRow = this.FindControl<WrapPanel>("ReplaceRow");
        findBox.PropertyChanged += (_, e) => {
            if(e.Property == TextBox.TextProperty) RaiseEdited();
        };
        scopeBox.SelectionChanged += (_, _) => RaiseEdited();
        caseBox.IsCheckedChanged += (_, _) => RaiseEdited();
        wordsBox.IsCheckedChanged += (_, _) => RaiseEdited();
        this.FindControl<Button>("PreviousButton").Click += (_, _) => MoveRequested?.Invoke(false);
        this.FindControl<Button>("NextButton").Click += (_, _) => MoveRequested?.Invoke(true);
        this.FindControl<Button>("ReplaceButton").Click += (_, _) => ReplaceRequested?.Invoke();
        this.FindControl<Button>("ReplaceAllButton").Click +=
            (_, _) => ReplaceAllRequested?.Invoke();
        this.FindControl<Button>("CloseButton").Click += (_, _) => CloseRequested?.Invoke();
    }

    public SearchOptions Options => new SearchOptions(
        findBox.Text ?? "", (SearchScope)scopeBox.SelectedIndex, caseBox.IsChecked == true,
        wordsBox.IsChecked == true);

    public string Replacement => replaceBox.Text ?? "";

    // Shows the bar, with the second row if "replaces" is true, and puts the cursor in it. "text"
    // is what to find, or null to leave that as it was.
    public void Open(bool replaces, string text) {
        isOpening = true;
        if(text is not null) findBox.Text = text;
        isOpening = false;
        replaceRow.IsVisible = replaces;
        IsVisible = true;
        // Until this has been laid out for the first time, the box can't have the focus.
        UpdateLayout();
        findBox.Focus();
        findBox.SelectAll();
    }

    // Shows that the window is at match number "index" of "count", or at none if that is 0.
    public void ShowCount(int index, int count) {
        countText.Text = Options.Text == "" ? ""
            : count == 0 ? "No matches"
            : index > 0 ? $"{index} of {count}"
            : count == 1 ? "1 match" : $"{count} matches";
    }

    void RaiseEdited() {
        if(!isOpening) Edited?.Invoke();
    }

    protected override void OnKeyDown(KeyEventArgs e) {
        base.OnKeyDown(e);
        // The buttons have their own use for Enter.
        if(e.Handled || e.Key != Key.Enter) return;
        if(e.Source == findBox) {
            MoveRequested?.Invoke(!e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        } else if(e.Source == replaceBox) {
            ReplaceRequested?.Invoke();
        } else {
            return;
        }
        e.Handled = true;
    }
}
