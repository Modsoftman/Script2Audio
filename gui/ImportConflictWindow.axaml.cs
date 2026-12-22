// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog that asks what to do about one thing that both scripts have, but not the same, when
// one is imported. It puts the answer in the conflict and closes with true, or with false if the
// user cancels the import.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

public class ImportConflictWindow: Window {
    readonly ScriptImporter importer;
    readonly ImportConflict conflict;
    readonly RadioButton useImported, renameImported, renameOwn;
    readonly TextBox nameBox;
    readonly TextBlock mistakeText;
    readonly Button nextButton;

    // The XAML loader needs a constructor without parameters.
    public ImportConflictWindow(): this(null, new ImportConflict(ImportKind.Option, "", "", ""),
                                        "", 1, 1) {
    }

    // Asks about "conflict", which is number "number" of "count" that "importer" found in the
    // script in the file called "fileName".
    public ImportConflictWindow(ScriptImporter importer, ImportConflict conflict, string fileName,
                                int number, int count) {
        AvaloniaXamlLoader.Load(this);
        this.importer = importer;
        this.conflict = conflict;
        useImported = this.FindControl<RadioButton>("UseImportedButton");
        renameImported = this.FindControl<RadioButton>("RenameImportedButton");
        renameOwn = this.FindControl<RadioButton>("RenameOwnButton");
        nameBox = this.FindControl<TextBox>("NameBox");
        mistakeText = this.FindControl<TextBlock>("MistakeText");
        nextButton = this.FindControl<Button>("NextButton");

        this.FindControl<TextBlock>("QuestionText").Text = conflict.Kind switch {
            ImportKind.Voice =>
                $"Both scripts have a character called {conflict.Name}, with different settings.",
            ImportKind.Sound =>
                $"Both scripts have a sound called {conflict.Name}, with different settings.",
            ImportKind.Pronunciation =>
                $"Both scripts say how to pronounce “{conflict.Name}”, but not the same way.",
            ImportKind.Metadata => $"The metadata of the two scripts has a different " +
                                   $"{conflict.Name.ToLowerInvariant()}.",
            _ => $"{conflict.Name} is different in the two scripts.",
        };
        this.FindControl<TextBlock>("OwnText").Text = Describe(conflict.OwnText);
        this.FindControl<TextBlock>("ImportedLabel").Text = $"In {fileName}";
        this.FindControl<TextBlock>("ImportedText").Text = Describe(conflict.ImportedText);
        this.FindControl<TextBlock>("NoteText").Text = conflict.Kind switch {
            ImportKind.Voice or ImportKind.Pronunciation =>
                "Dialogs that change because of this may need their speech generated again.",
            ImportKind.Option => "This applies to everything in the script, and not only to what " +
                                 "is imported. No speech has to be generated again.",
            _ => "",
        };
        this.FindControl<TextBlock>("NoteText").IsVisible =
            conflict.Kind is not (ImportKind.Sound or ImportKind.Metadata);
        this.FindControl<TextBlock>("CountText").Text = $"{number} of {count}";
        nextButton.Content = number == count ? "Import" : "Next";

        renameImported.IsVisible = renameOwn.IsVisible = conflict.CanRename;
        this.FindControl<StackPanel>("NamePanel").IsVisible = conflict.CanRename;
        if(conflict.CanRename) nameBox.Text = importer.SuggestName(conflict);
        renameImported.IsCheckedChanged += (_, _) => ShowMistake();
        renameOwn.IsCheckedChanged += (_, _) => ShowMistake();
        nameBox.TextChanged += (_, _) => ShowMistake();
        ShowMistake();
    }

    static string Describe(string text) => text.Trim() == "" ? "Not set" : text.Trim();

    bool IsRename => renameImported.IsChecked == true || renameOwn.IsChecked == true;

    void ShowMistake() {
        nameBox.IsEnabled = IsRename;
        string mistake = IsRename ? importer.DescribeMistake(conflict, nameBox.Text ?? "") : null;
        mistakeText.Text = mistake ?? "";
        nextButton.IsEnabled = mistake is null;
    }

    void OnNext(object sender, RoutedEventArgs e) {
        conflict.Choice = useImported.IsChecked == true ? ImportChoice.UseImported
            : renameImported.IsChecked == true ? ImportChoice.RenameImported
            : renameOwn.IsChecked == true ? ImportChoice.RenameOwn
            : ImportChoice.KeepOwn;
        conflict.NewName = (nameBox.Text ?? "").Trim();
        Close(true);
    }

    void OnCancel(object sender, RoutedEventArgs e) => Close(false);
}
