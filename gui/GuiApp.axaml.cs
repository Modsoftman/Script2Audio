// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Starts the GUI: shows the main window, and tells it which script was named on the command line.
// "--welcome" shows the splash screen even if the user asked not to see it, to try it out.

using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

public class GuiApp: Application {
    static string SettingsFolder => Path.GetDirectoryName(SpeechCache.DefaultFolder);

    public override void Initialize() {
        AvaloniaXamlLoader.Load(this);
        TextSizes.Show(TextSize.Default);
        DialogSizes.FollowAll();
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
                RecentFiles    = RecentFiles.Default,
            };
            CrashHandler.Default.KeepChanges = window.KeepChanges;
            desktop.MainWindow = window;
            const string Welcome = "--welcome";
            string path = desktop.Args?.FirstOrDefault(arg => arg != Welcome);
            bool showsWelcome = desktop.Args?.Contains(Welcome) == true;
            _ = AudioOutput.PrepareAsync();
            _ = Task.Run(() => new SynthStore(SpeechCache.DefaultFolder)
                .DeleteOutOfDate(SettingsFolder));
            window.Opened += async (_, _) => await window.StartAsync(path, showsWelcome);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
