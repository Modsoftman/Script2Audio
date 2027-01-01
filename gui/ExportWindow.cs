// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog that shows how far exporting the audio has got and how long it still needs, and lets
// the user cancel it.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;

public class ExportWindow: Window {
    readonly LiveMix live;
    readonly Action<MixLayout, Action<double>, CancellationToken> write;
    readonly ProgressBar bar = new() { Maximum = 1, Classes = { "meter" } };
    readonly ProgressEstimate estimate = new();
    readonly TextBlock percentText = new() {
        Classes = { "meter" }, Margin = new Thickness(10, 0, 0, 0),
    };
    readonly TextBlock timeLeft = new() { Classes = { "aside" } };
    readonly CancellationTokenSource closing = new();

    // Calls "write" with the mix of "live", what to call with how much is done, from 0 to 1, and
    // what stops it, to write the files. "title" is the window's. ShowDialog returns what went
    // wrong, or null if it was cancelled, or else an empty string.
    public ExportWindow(LiveMix live, string title,
                        Action<MixLayout, Action<double>, CancellationToken> write) {
        this.live = live;
        this.write = write;
        Title = title;
        HelpLink.SetTopic(this, "export-the-audio");
        Width = 420;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        CanResize = false;
        ShowInTaskbar = false;
        ShowEstimate(estimate.Percent, estimate.TimeLeft);
        Content = MakeContent(title);
        Opened += async (_, _) => await ExportAsync();
        // This is also how Cancel stops it.
        Closed += (_, _) => closing.Cancel();
    }

    Control MakeContent(string title) {
        var cancel = new Button {
            Content             = "Cancel",
            IsCancel            = true,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment   = VerticalAlignment.Center,
        };
        cancel.Click += (_, _) => Close();
        DockPanel.SetDock(percentText, Dock.Right);
        AutomationProperties.SetName(bar, title);
        var done = new StackPanel {
            Margin   = new Thickness(20, 18),
            Spacing  = 10,
            Children = {
                new TextBlock { Text = "Making the audio…", Classes = { "headline" } },
                new DockPanel { Children = { percentText, new TextBlock { Text = title } } },
                bar,
                timeLeft,
            },
        };
        var footer = new Border { Classes = { "footer" }, Child = cancel };
        Grid.SetRow(footer, 1);
        return new Grid {
            RowDefinitions = new RowDefinitions("*,Auto"),
            Children       = { new ScrollViewer { Content = done }, footer },
        };
    }

    void ShowEstimate(string percent, string left) {
        percentText.Text = percent;
        // A blank keeps the room for it.
        timeLeft.Text = left == "" ? " " : left;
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

    // Makes the files, in the background. Returns what went wrong, or an empty string. An exception
    // that left it would stop the debugger, even if something caught it.
    string Write(MixLayout layout) {
        // There are far more reports than the bar can show.
        int shown = 0;
        void OnProgress(double done) {
            if(estimate.Report(done)) {
                (string percent, string left) = (estimate.Percent, estimate.TimeLeft);
                Dispatcher.UIThread.Post(() => ShowEstimate(percent, left));
            }
            int part = (int)(done * 200);
            if(part == shown) return;
            shown = part;
            Dispatcher.UIThread.Post(() => bar.Value = done);
        }

        try {
            write(layout, OnProgress, closing.Token);
            return "";
        } catch(Exception ex) when(ex is IOException or InvalidDataException or
                                   UnauthorizedAccessException or OperationCanceledException) {
            return ex.Message;
        }
    }
}
