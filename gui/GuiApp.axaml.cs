// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Starts the GUI: shows the main window, with the script named on the command line if there is
// one and nothing to recover, or else the splash screen, and has it look for a newer version.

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
                if(await window.OfferRecoveryAsync()) return;
                if(desktop.Args is [string path, ..]) {
                    await window.OpenFileAsync(path);
                } else {
                    await window.WelcomeAsync();
                }
            };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
