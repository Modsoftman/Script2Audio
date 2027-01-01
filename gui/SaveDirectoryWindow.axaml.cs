// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog that asks which directory to save a script in, with the files that it uses, and which
// subdirectory each kind goes in. It closes with the AssetFolders, or null if the user cancels.

using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;

public class SaveDirectoryWindow: Window {
    readonly string scriptPath;
    readonly ComboBox soundsBox, coverBox, chaptersBox, speechBox;
    readonly TextBlock directoryText, explanationText, mistakeText;
    readonly Button saveButton;

    // The full path of what the user has chosen, or null before that.
    public string Directory { get; private set; }

    // The XAML loader needs a constructor without parameters.
    public SaveDirectoryWindow(): this("Untitled.s2a") {
    }

    // "scriptPath" is where the script is now.
    public SaveDirectoryWindow(string scriptPath) {
        this.scriptPath = Path.GetFullPath(scriptPath);
        AvaloniaXamlLoader.Load(this);
        soundsBox = this.FindControl<ComboBox>("SoundsBox");
        coverBox = this.FindControl<ComboBox>("CoverBox");
        chaptersBox = this.FindControl<ComboBox>("ChaptersBox");
        speechBox = this.FindControl<ComboBox>("SpeechBox");
        directoryText = this.FindControl<TextBlock>("DirectoryText");
        explanationText = this.FindControl<TextBlock>("ExplanationText");
        mistakeText = this.FindControl<TextBlock>("MistakeText");
        saveButton = this.FindControl<Button>("SaveButton");

        var usual = new AssetFolders();
        Fill(soundsBox, "sounds", usual.Sounds);
        Fill(coverBox, "art", usual.Cover);
        Fill(chaptersBox, "chapters", usual.Chapters);
        speechBox.ItemsSource = new[] { "Don't copy", SpeechCache.PortableFolder };
        speechBox.SelectedIndex = usual.Speech ? 1 : 0;
        ShowChoice();
        Opened += (_, _) => this.FindControl<Button>("ChooseButton").Focus();
    }

    void Fill(ComboBox box, string name, string chosen) {
        box.ItemsSource = new[] { "", name };
        box.Text = chosen;
        box.PropertyChanged += (_, e) => {
            if(e.Property == ComboBox.TextProperty) ShowChoice();
        };
    }

    AssetFolders Folders => new AssetFolders(NameIn(soundsBox), NameIn(coverBox),
                                             NameIn(chaptersBox), speechBox.SelectedIndex == 1);

    static string NameIn(ComboBox box) => (box.Text ?? "").Trim();

    // Uses a directory, whose path is a full one, as what the user has chosen.
    public void Choose(string directory) {
        Directory = Path.GetFullPath(directory);
        ShowChoice();
    }

    void ShowChoice() {
        string name = Path.GetFileName(scriptPath);
        directoryText.Text = Directory ?? "No directory is chosen yet.";
        explanationText.Text = Directory is null
            ? $"{name} and the files that it uses will be put directly in the one that you choose."
            : $"{name} and the subdirectories below will be put directly in this directory. No " +
              "other directory is made around them.";
        AssetFolders folders = Folders;
        bool isThere = Directory is not null &&
                       ChapterLinks.IsSameFile(Path.Combine(Directory, name), scriptPath);
        explanationText.IsVisible = !isThere;
        this.FindControl<Border>("DirectoryMistake").IsVisible = isThere;
        string mistake = new[] { folders.Sounds, folders.Cover, folders.Chapters }
            .Select(AssetFolders.DescribeMistake).FirstOrDefault(m => m is not null);
        mistakeText.Text = mistake;
        this.FindControl<Border>("NameMistake").IsVisible = mistake is not null;
        saveButton.IsEnabled = Directory is not null && !isThere && mistake is null;
    }

    async void OnChoose(object sender, RoutedEventArgs e) {
        string start = Directory ?? Path.GetDirectoryName(scriptPath);
        var chosen = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions {
            Title                  = "Choose Directory",
            SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(start),
        });
        if(chosen.FirstOrDefault()?.TryGetLocalPath() is string directory) Choose(directory);
    }

    void OnSave(object sender, RoutedEventArgs e) => Close(Folders);

    void OnCancel(object sender, RoutedEventArgs e) => Close(null);
}
