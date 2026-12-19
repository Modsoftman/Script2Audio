// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog that shows how far exporting the audio has got and how long it still needs, and lets
// the user cancel it.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;

public class ExportWindow: Window {
    readonly LiveMix live;
    readonly string audioPath;
    readonly ExportOptions options;
    readonly ProgressBar bar = new() { Maximum = 1 };
    readonly ProgressEstimate estimate = new();
    readonly TextBlock progress = new();
    readonly CancellationTokenSource closing = new();

    // Writes the mix of "live" to a file at "audioPath", made as "options" says. ShowDialog returns
    // what went wrong, or null if it was cancelled, or else an empty string.
    public ExportWindow(LiveMix live, string audioPath, ExportOptions options) {
        this.live = live;
        this.audioPath = audioPath;
        this.options = options;
        Title = "Export Audio";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        CanResize = false;
        ShowInTaskbar = false;
        var cancel = new Button {
            Content             = "Cancel",
            IsCancel            = true,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        cancel.Click += (_, _) => Close();
        progress.Text = estimate.Text;
        Content = new StackPanel {
            Margin   = new Thickness(20),
            Spacing  = 16,
            Children = { new TextBlock { Text = "Making the audio…" }, bar, progress, cancel },
        };
        Opened += async (_, _) => await ExportAsync();
        // This is also how Cancel stops it.
        Closed += (_, _) => closing.Cancel();
    }

    async Task ExportAsync() {
        try {
            // The dialog keeps the script from being changed, so this doesn't take long.
            while(live.IsPreparing) await Task.Delay(20, closing.Token);
        } catch(OperationCanceledException) {
            return;
        }
        if(!live.IsComplete) {
            Close("Something in the script can't be played. It has a red bar, or no bar.");
            return;
        }
        MixLayout layout = live.Mix.Layout;
        string problem = await Task.Run(() => Write(layout));
        if(!closing.IsCancellationRequested) Close(problem);
    }

    // Makes the file, in the background. Returns what went wrong, or an empty string. An exception
    // that left it would stop the debugger, even if something caught it.
    string Write(MixLayout layout) {
        // There are far more reports than the bar can show.
        int shown = 0;
        void OnProgress(double done) {
            if(estimate.Report(done)) {
                string text = estimate.Text;
                Dispatcher.UIThread.Post(() => progress.Text = text);
            }
            int part = (int)(done * 200);
            if(part == shown) return;
            shown = part;
            Dispatcher.UIThread.Post(() => bar.Value = done);
        }

        try {
            Mixer.WriteFile(audioPath, output => {
                Mixer.Encode(layout, options, output, OnProgress, closing.Token);
                closing.Token.ThrowIfCancellationRequested();
            });
            return "";
        } catch(Exception ex) when(ex is IOException or InvalidDataException or
                                   UnauthorizedAccessException or OperationCanceledException) {
            return ex.Message;
        }
    }
}
