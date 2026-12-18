// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// What happens when something goes wrong that nothing else handles: the user's changes and the
// details of the error are kept, the user is told, and the app closes. It doesn't carry on, because
// the script may no longer be right, and saving it could then spoil a good file.

using System;
using System.Runtime.InteropServices;
using System.Threading;
using Avalonia.Threading;

public class CrashHandler {
    // MB_ICONERROR, MB_TASKMODAL, MB_SETFOREGROUND and MB_TOPMOST
    const uint BoxStyle = 0x10 | 0x2000 | 0x10000 | 0x40000;

    // How long the GUI's thread has to answer when another thread fails.
    static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(2);

    readonly string logFolder;
    readonly Action<string> show;
    readonly Action exit;
    int isHandling, isReporting;

    // Writes about the error in "logFolder", tells the user with "show", and ends the app with
    // "exit". The tests replace all three.
    public CrashHandler(string logFolder, Action<string> show, Action exit) {
        this.logFolder = logFolder;
        this.show = show;
        this.exit = exit;
    }

    public static CrashHandler Default { get; } = new CrashHandler(
        CrashLog.DefaultFolder, ShowBox, () => Environment.Exit(1));

    // Keeps the user's changes. Returns whether it could, or null if there are none. It is null
    // until there is a window.
    public Func<bool?> KeepChanges { get; set; }

    // Catches what no other code does. Errors in what the GUI's thread is asked to do, which is
    // most of them, reach its dispatcher. Those on other threads, and some that happen while
    // Windows is calling the window, as when it is resized, only come here. Main has to catch the
    // rest, such as those when the window is closed.
    public void Attach() {
        AppDomain.CurrentDomain.UnhandledException +=
            (_, e) => Handle(e.ExceptionObject as Exception);
    }

    // Does the same for the GUI's thread, once Avalonia is ready.
    public void AttachToDispatcher() {
        Dispatcher.UIThread.UnhandledException += (_, e) => {
            e.Handled = true;
            Handle(e.Exception);
        };
    }

    // Reports "error" and ends the app. Any more errors while it does that are ignored, as the
    // window is still drawn behind the message, and that may be what fails.
    public void Handle(Exception error) {
        bool isGuiThread = Dispatcher.UIThread.CheckAccess();
        if(Interlocked.Exchange(ref isHandling, 1) == 1) {
            // Returning from here on another thread would end the app before the user has read the
            // message about the first one.
            if(!isGuiThread) Thread.Sleep(Timeout.Infinite);
            return;
        }
        if(isGuiThread) {
            Report(error);
            return;
        }

        // The script belongs to the GUI's thread, and a message there stops the user from going on
        // with it. If that thread is stuck, this one has to do.
        using var started = new ManualResetEventSlim();
        DispatcherOperation report = Dispatcher.UIThread.InvokeAsync(() => {
            started.Set();
            Report(error);
        }, DispatcherPriority.Send);
        if(started.Wait(LongestWait)) {
            report.GetTask().Wait();
        } else {
            Report(error);
        }
    }

    void Report(Exception error) {
        if(Interlocked.Exchange(ref isReporting, 1) == 1) return;
        try {
            string changes = KeepChangesNow();
            string log = error is null ? null : CrashLog.Write(logFolder, error, DateTime.Now);
            string message = "Something went wrong in script2audio, and it has to close.\n\n" +
                             changes;
            if(error is not null) message += $"\n\nThe error was: {error.Message}";
            if(log is not null) message += $"\n\nThe details are in this file:\n{log}";
            show(message);
        } finally {
            exit();
        }
    }

    // Returns what to tell the user about their changes.
    string KeepChangesNow() {
        bool? isKept = false;
        try {
            isKept = KeepChanges?.Invoke();
        } catch {
            // Whatever went wrong may have spoiled the script too.
        }
        return isKept switch {
            null  => "You had no unsaved changes.",
            true  => "Your unsaved changes were kept. You can recover them when you next open it.",
            false => "Your latest changes couldn't be kept. If there is an earlier copy of them, " +
                     "you can recover it when you next open it.",
        };
    }

    // This is Windows' own message box, because it may be Avalonia that has failed.
    static void ShowBox(string message) {
        if(OperatingSystem.IsWindows()) {
            MessageBox(0, message, "script2audio", BoxStyle);
        } else {
            Console.Error.WriteLine(message);
        }
    }

    [DllImport("user32.dll", EntryPoint = "MessageBoxW", CharSet = CharSet.Unicode)]
    static extern int MessageBox(nint owner, string text, string caption, uint style);
}
