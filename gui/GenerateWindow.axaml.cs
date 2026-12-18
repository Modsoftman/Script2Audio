// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog for turning the whole script into audio. It says what that will cost, unless that is
// nothing, and then generates the speech that is missing and mixes everything, into a temporary
// file. It closes when that is done, with a message about it, or null if nothing was generated.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

public class GenerateWindow: Window {
    readonly byte[] file;
    readonly string folder;
    readonly ScriptConverter converter;
    readonly SpeechCache speeches;
    readonly double? minutesRemaining;
    readonly TextBlock summary, percentText, stageText;
    readonly Control problemsPanel, progressPanel;
    readonly ItemsControl problemsList;
    readonly ProgressBar bar;
    readonly Button proceedButton;
    readonly CancellationTokenSource closing = new();

    // The script, once it has been checked, or null if it has mistakes.
    Script script;

    // What to say in the main window.
    string result;

    // The file that the audio is in, which whoever opened the dialog has to delete, or null if none
    // was generated.
    public string AudioPath { get; private set; }

    // Where each block of the script is in it.
    public IReadOnlyList<MixPart> Parts { get; private set; }

    // The XAML loader needs a constructor without parameters.
    public GenerateWindow(): this([], null, null, null, null) {
    }

    // Generates the audio of "file", the contents of a script, with "converter". The paths of its
    // sounds are relative to "folder", which can be null. "speeches" is where the converter gets
    // the speech, and "minutesRemaining" is how much is left of the TaskAGI plan, or null if that
    // isn't known.
    public GenerateWindow(byte[] file, string folder, ScriptConverter converter,
                          SpeechCache speeches, double? minutesRemaining) {
        this.file = file;
        this.converter = converter;
        this.speeches = speeches;
        this.minutesRemaining = minutesRemaining;
        this.folder = folder;

        AvaloniaXamlLoader.Load(this);
        summary = this.FindControl<TextBlock>("Summary");
        percentText = this.FindControl<TextBlock>("PercentText");
        stageText = this.FindControl<TextBlock>("StageText");
        problemsPanel = this.FindControl<Control>("ProblemsPanel");
        progressPanel = this.FindControl<Control>("ProgressPanel");
        problemsList = this.FindControl<ItemsControl>("ProblemsList");
        bar = this.FindControl<ProgressBar>("Bar");
        proceedButton = this.FindControl<Button>("ProceedButton");

        Opened += async (_, _) => await CheckAsync();
        // This is also how Cancel stops whatever is being done.
        Closed += (_, _) => closing.Cancel();
    }

    // Finds the mistakes that the main window can't, and then shows the cost. If there is none,
    // there is nothing to ask, so this goes straight on.
    async Task CheckAsync() {
        summary.Text = "Checking the script…";
        try {
            CheckResult check = await converter.CheckAsync(file, folder, closing.Token);
            script = check.Script;
            ShowProblems(check.Problems);
            if(script is null) {
                summary.Text = "The audio can't be generated until these are put right:";
                return;
            }
            ShowCost();
            if(speeches.FindMissing(script.Dialogs).Count == 0) {
                await ProceedAsync();
                return;
            }
            proceedButton.IsEnabled = true;
            proceedButton.Focus();
        } catch(TaskAgiException ex) {
            summary.Text = $"The script couldn't be checked. {ex.Message}";
        } catch(OperationCanceledException) {
            // The dialog was closed.
        }
    }

    // Shows the errors in "problems", or the warnings if there are none.
    void ShowProblems(IReadOnlyList<Problem> problems) {
        List<string> shown = problems
            .Where(problem => problem.Severity == Severity.Error || script is not null)
            .Select(problem => Describe(problem.Line, problem.Message)).ToList();
        problemsList.ItemsSource = shown;
        problemsPanel.IsVisible = shown.Count > 0;
    }

    // Returns "message" after the start of line number "line" of the script, because the GUI
    // doesn't show the numbers.
    string Describe(int line, string message) {
        const int longest = 60;
        string text = Encoding.UTF8.GetString(file).Split('\n').ElementAtOrDefault(line - 1) ?? "";
        text = text.Trim();
        if(text.Length > longest) text = text[..longest].TrimEnd() + "…";
        return text == "" ? message : $"{text}\n{message}";
    }

    // Says how much of the script has no speech, and about how much of the plan that will use.
    void ShowCost() {
        IReadOnlyList<Dialog> missing = speeches.FindMissing(script.Dialogs);
        if(missing.Count == 0) {
            summary.Text = "All the speech has been generated already, so this won't use any of " +
                           "your TaskAGI quota.";
            return;
        }
        int characters = missing.Sum(dialog => dialog.RequestLength);
        double minutes = UsageMeter.EstimateMinutes(characters);
        string text = string.Create(CultureInfo.InvariantCulture,
            $"{Count(missing.Count, "dialog")} must be generated, with " +
            $"{Count(characters, "character")}. That will use about {minutes:0.00} minutes of " +
            $"your TaskAGI quota.");
        if(minutesRemaining is double left) {
            text += string.Create(CultureInfo.InvariantCulture,
                $" You have {left:0.00} minutes left this month" +
                $"{(minutes > left ? ", which may not be enough" : "")}.");
        }
        summary.Text = text;
    }

    static string Count(int number, string noun) {
        return string.Create(CultureInfo.InvariantCulture,
                             $"{number:N0} {noun}{(number == 1 ? "" : "s")}");
    }

    async void OnProceed(object sender, RoutedEventArgs e) => await ProceedAsync();

    async Task ProceedAsync() {
        SetWorking(true);
        ShowProblems([]);
        result = "Generating the audio was cancelled. Any speech that was generated is kept.";
        try {
            IReadOnlyList<byte[]> speech =
                await converter.GenerateAsync(script, ShowSpeechProgress, closing.Token);
            ShowProgress("Step 2 of 2: mixing", 0);
            string path = Path.Combine(Path.GetTempPath(),
                                       $"script2audio-{Guid.NewGuid():N}.mp3");
            (IReadOnlyList<MixPart> parts, Exception problem) =
                await Task.Run(() => Mix(speech, path));
            if(closing.IsCancellationRequested) File.Delete(path);
            if(problem is not null) throw problem;
            closing.Token.ThrowIfCancellationRequested();
            (AudioPath, Parts) = (path, parts);
            result = "The audio has been generated. Play it at the bottom right, or use File > " +
                     "Export Audio to save it.";
            Close(result);
        } catch(OperationCanceledException) {
            // The dialog was closed.
        } catch(Exception ex) when(IsExpected(ex)) {
            // What was generated is kept, so trying again costs less.
            result = null;
            SetWorking(false);
            ShowCost();
            problemsList.ItemsSource = new[] {
                ex is ScriptException failure ? Describe(failure.Line, failure.Reason) : ex.Message,
            };
            problemsPanel.IsVisible = true;
            proceedButton.Content = "Try Again";
        }
    }

    void SetWorking(bool isWorking) {
        progressPanel.IsVisible = isWorking;
        proceedButton.IsEnabled = !isWorking;
    }

    // Mixes the script and "speech" into a file at "path". Returns where its blocks are, or what
    // went wrong. This runs in the background. An exception that left it would stop the debugger,
    // even though ProceedAsync would catch it.
    (IReadOnlyList<MixPart> Parts, Exception Problem) Mix(IReadOnlyList<byte[]> speech,
                                                          string path) {
        // There are far more reports than the bar can show.
        int shown = 0;
        void OnProgress(double done) {
            int part = (int)(done * 1000);
            if(part == shown) return;
            shown = part;
            Dispatcher.UIThread.Post(() => ShowProgress("Step 2 of 2: mixing", done));
        }
        try {
            MixedScript mix = Mixer.Mix(script, speech, folder, OnProgress, closing.Token);
            File.WriteAllBytes(path, mix.Audio);
            return (mix.Parts, null);
        } catch(Exception ex) when(IsExpected(ex) || ex is OperationCanceledException) {
            return (null, ex);
        }
    }

    static bool IsExpected(Exception ex) {
        return ex is ScriptException or TaskAgiException or IOException or InvalidDataException
                     or UnauthorizedAccessException;
    }

    void ShowSpeechProgress(SpeechProgress progress) {
        string stage = "Step 1 of 2: generating the speech";
        if(progress.Next is not null) {
            stage += $", {progress.Number} of {progress.Count} ({progress.Next.Character.Name})";
        }
        ShowProgress(stage, progress.Done);
    }

    void ShowProgress(string stage, double done) {
        stageText.Text = stage;
        percentText.Text = string.Create(CultureInfo.InvariantCulture, $"{(int)(done * 100)}%");
        bar.Value = done;
    }

    void OnCancel(object sender, RoutedEventArgs e) => Close(result);
}
