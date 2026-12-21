// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Starts the GUI: shows the main window, and tells it which script was named on the command line.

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
            var http = new HttpClient();
            var window = new MainWindow(http, ApiKey.Default, new SamplePlayer(),
                                        new MixPlayer(), SpeechCache.DefaultFolder) {
                Updates        = UpdateCheck.Default(http),
                Recovery       = new RecoveryStore(RecoveryStore.DefaultFolder),
                ExportSettings = ExportSettings.Default,
                WindowSettings = WindowSettings.Default,
            };
            CrashHandler.Default.KeepChanges = window.KeepChanges;
            desktop.MainWindow = window;
            window.Opened += async (_, _) => {
                await window.StartAsync(desktop.Args is [string path, ..] ? path : null);
            };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
