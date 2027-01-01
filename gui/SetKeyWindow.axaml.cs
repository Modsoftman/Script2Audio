// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog that sets the TaskAGI key, and the day of the month that the account's minutes start
// again. A new key is checked with TaskAGI first, and the window stays open if it doesn't work. It
// closes with true if the user saves them, and false if they cancel.

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

public class SetKeyWindow: Window {
    readonly TextBox keyBox;
    readonly ComboBox dayBox;
    readonly Button saveButton;
    readonly TextBlock keyStatus, checkingText;
    readonly Border keyProblem;
    readonly string saved;
    readonly Func<string, CancellationToken, Task> checkKey;
    readonly CancellationTokenSource closing = new();

    // The XAML loader needs a constructor without parameters.
    public SetKeyWindow(): this("", 1, false, null) {
    }

    // Starts with "saved", the key that is saved now, or null, and "rolloverDay". "isOverridden" is
    // whether the environment variable is used instead of the key. "checkKey" throws a
    // TaskAgiException if a key doesn't work.
    public SetKeyWindow(string                                saved,
                        int                                   rolloverDay,
                        bool                                  isOverridden,
                        Func<string, CancellationToken, Task> checkKey) {
        this.saved = saved;
        this.checkKey = checkKey;
        AvaloniaXamlLoader.Load(this);
        keyBox = this.FindControl<TextBox>("KeyBox");
        dayBox = this.FindControl<ComboBox>("DayBox");
        dayBox.ItemsSource = Enumerable.Range(1, 31).ToArray();
        dayBox.SelectedItem = rolloverDay;
        saveButton = this.FindControl<Button>("SaveButton");
        keyStatus = this.FindControl<TextBlock>("KeyStatus");
        checkingText = this.FindControl<TextBlock>("CheckingText");
        keyProblem = this.FindControl<Border>("KeyProblem");
        var environmentText = this.FindControl<TextBlock>("EnvironmentText");
        environmentText.Text = $"The environment variable {ApiKey.Variable} is set, and is used " +
                               "instead of this key.";
        this.FindControl<Border>("EnvironmentPanel").IsVisible = isOverridden;
        keyBox.TextChanged += (_, _) => Check();
        keyBox.Text = saved;
        Check();
        Opened += (_, _) => {
            keyBox.Focus();
            keyBox.SelectAll();
        };
        Closing += (_, _) => closing.Cancel();

        void Check() {
            bool isValid = Key == "" || ApiKey.IsValid(Key);
            ShowProblem(isValid ? null : "A key can't have spaces or special characters in it.");
            saveButton.IsEnabled = isValid;
        }
    }

    // The key to save, which is empty to remove the one that is saved. Copying a key can easily
    // take in a space or a line break.
    public string Key => (keyBox.Text ?? "").Trim();

    public int RolloverDay => (int)dayBox.SelectedItem;

    // Says what is wrong with the key, or nothing if that is null. The room for it stays.
    void ShowProblem(string problem) {
        keyStatus.Text = problem ?? " ";
        keyProblem.Opacity = problem is null ? 0 : 1;
    }

    // The key that is already saved isn't checked again, so that the day can be changed without a
    // connection.
    async void OnSave(object sender, RoutedEventArgs e) {
        if(Key != "" && Key != saved) {
            keyBox.IsEnabled = dayBox.IsEnabled = saveButton.IsEnabled = false;
            ShowProblem(null);
            checkingText.IsVisible = true;
            try {
                await checkKey(Key, closing.Token);
            } catch(TaskAgiException ex) {
                if(closing.IsCancellationRequested) return;
                keyBox.IsEnabled = dayBox.IsEnabled = saveButton.IsEnabled = true;
                checkingText.IsVisible = false;
                ShowProblem(ex.Message);
                keyBox.Focus();
                return;
            } catch(OperationCanceledException) {
                return; // the window was closed
            }
            if(closing.IsCancellationRequested) return;
        }
        Close(true);
    }

    void OnCancel(object sender, RoutedEventArgs e) => Close(false);
}
