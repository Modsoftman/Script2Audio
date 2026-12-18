// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The window that lists the history of the script. It stays open while the script is edited, and
// only says which step was chosen: the main window goes there.

using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

public class HistoryWindow: Window {
    readonly ListBox list;
    readonly Button undoButton, redoButton;

    ScriptHistory history;

    // Whether the list is being changed to show the history, rather than by the user.
    bool isShowing;

    // Raised with the number of the step that the user wants to go to.
    public event Action<int> StepChosen;

    public HistoryWindow() {
        AvaloniaXamlLoader.Load(this);
        list = this.FindControl<ListBox>("StepList");
        undoButton = this.FindControl<Button>("UndoButton");
        redoButton = this.FindControl<Button>("RedoButton");
        list.SelectionChanged += (_, _) => {
            if(!isShowing && list.SelectedIndex >= 0) Choose(list.SelectedIndex);
        };
        Opened += (_, _) => ShowSteps();
        Closed += (_, _) => Follow(null);
    }

    // Lists "newHistory" from now on.
    public void Follow(ScriptHistory newHistory) {
        if(history is not null) history.Changed -= ShowSteps;
        history = newHistory;
        if(history is null) return;
        history.Changed += ShowSteps;
        ShowSteps();
    }

    void ShowSteps() {
        isShowing = true;
        // Giving the list its items again takes the focus from it, which the arrow keys need.
        if(list.ItemsSource is not HistoryStep[] shown || !shown.SequenceEqual(history.Steps)) {
            list.ItemsSource = history.Steps.ToArray();
        }
        list.SelectedIndex = history.Index;
        isShowing = false;
        list.ScrollIntoView(history.Index);
        undoButton.IsEnabled = history.CanUndo;
        redoButton.IsEnabled = history.CanRedo;
    }

    void Choose(int index) {
        StepChosen?.Invoke(index);
        // The main window doesn't go there while it has a dialog open.
        ShowSteps();
    }

    void OnUndo(object sender, RoutedEventArgs e) => Undo();

    void OnRedo(object sender, RoutedEventArgs e) => Redo();

    void Undo() {
        if(history.CanUndo) Choose(history.Index - 1);
    }

    void Redo() {
        if(history.CanRedo) Choose(history.Index + 1);
    }

    protected override void OnKeyDown(KeyEventArgs e) {
        Action action = (e.KeyModifiers, e.Key) switch {
            (KeyModifiers.Control, Key.Z)                      => Undo,
            (KeyModifiers.Control, Key.Y)                      => Redo,
            (KeyModifiers.Control | KeyModifiers.Shift, Key.Z) => Redo,
            (KeyModifiers.None, Key.Escape)                    => Close,
            _                                                  => null,
        };
        e.Handled = action is not null;
        base.OnKeyDown(e);
        action?.Invoke();
    }
}
