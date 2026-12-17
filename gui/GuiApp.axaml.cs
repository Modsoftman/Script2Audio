// SPDX-License-Identifier: MIT
//
// Starts the GUI: shows the main window, with the script named on the command line if there is
// one.

using System.Net.Http;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

public class GuiApp: Application {
    public override void Initialize() {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted() {
        if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) {
            var window = new MainWindow(new HttpClient(), ApiKey.Default, new SamplePlayer(),
                                        new MixPlayer(), SpeechCache.DefaultFolder);
            desktop.MainWindow = window;
            if(desktop.Args is [string path, ..]) {
                window.Opened += async (_, _) => await window.OpenFileAsync(path);
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
