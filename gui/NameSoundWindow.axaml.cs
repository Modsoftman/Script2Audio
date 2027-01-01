// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog that asks for the name of a sound that is in a cue, to list it in Sounds. It closes
// with the name, or null if the user cancels.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

public class NameSoundWindow: Window {
    readonly TextBox nameBox;

    // The XAML loader needs a constructor without parameters.
    public NameSoundWindow(): this(new ScriptDocument(), new SoundEntry()) {
    }

    // Asks for a name for the sound that nothing in the document has yet, and suggests one.
    public NameSoundWindow(ScriptDocument document, SoundEntry sound) {
        AvaloniaXamlLoader.Load(this);
        nameBox = this.FindControl<TextBox>("NameBox");
        var nameButton = this.FindControl<Button>("NameButton");
        var mistakeText = this.FindControl<TextBlock>("MistakeText");
        var mistakePanel = this.FindControl<Border>("MistakePanel");
        nameBox.TextChanged += (_, _) => Check();
        nameBox.Text = document.SuggestSoundName(sound);
        Check();
        Opened += (_, _) => {
            nameBox.Focus();
            nameBox.SelectAll();
        };

        void Check() {
            string mistake = ScriptDocumentChecker.DescribeNameMistake(document, sound,
                                                                       nameBox.Text ?? "");
            mistakeText.Text = mistake ?? " ";
            mistakePanel.Opacity = mistake is null ? 0 : 1;
            nameButton.IsEnabled = mistake is null;
        }
    }

    void OnName(object sender, RoutedEventArgs e) => Close(nameBox.Text.Trim());

    void OnCancel(object sender, RoutedEventArgs e) => Close(null);
}
