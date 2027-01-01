// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The dialog for generating the speech of the whole script. It says what that will cost, unless
// that is nothing, and then generates what is missing. It closes when that is done, with a message
// about it, or null if nothing was generated.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

// Something that is wrong, with the start of the line of the script that it is about, or an empty
// text if it isn't about one.
public record ShownProblem(string Excerpt, string Message);

public class GenerateWindow: Window {
    readonly byte[] file;
    readonly string folder;
    readonly ScriptConverter converter;
    readonly SpeechCache speeches;
    readonly UsageMeter usage;
    readonly TextBlock summary, charactersText, detailText, leftFigure, problemsHeading, keptText,
                       percentText, stageText;
    readonly Run costText, leftText;
    readonly Control costPanel, leftPanel, shortPanel, problemsPanel, progressPanel;
    readonly ItemsControl problemsList;
    readonly ProgressBar bar;
    readonly Button generateButton;
    readonly CancellationTokenSource closing = new();

    // The script, once it has been checked, or null if it has mistakes.
    Script script;

    // What to say in the main window.
    string result;

    // Whether generating was interrupted, and hasn't been tried again since.
    bool isInterrupted;

    // Whether Enter has been down since it was last let go.
    bool isEnterHeld;

    // The XAML loader needs a constructor without parameters.
    public GenerateWindow(): this([], null, null, null, null) {
    }

    // Generates the speech of "file", the contents of a script, with "converter". The paths of its
    // sounds are relative to "folder", which can be null. "speeches" is where the converter gets
    // the speech, and "usage" knows how much is left of the TaskAGI plan. It has to be told after
    // each request.
    public GenerateWindow(byte[] file, string folder, ScriptConverter converter,
                          SpeechCache speeches, UsageMeter usage) {
        this.file = file;
        this.converter = converter;
        this.speeches = speeches;
        this.usage = usage;
        this.folder = folder;

        AvaloniaXamlLoader.Load(this);
        summary = this.FindControl<TextBlock>("Summary");
        charactersText = this.FindControl<TextBlock>("CharactersText");
        detailText = this.FindControl<TextBlock>("DetailText");
        leftFigure = this.FindControl<TextBlock>("LeftFigure");
        costText = this.FindNameScope().Find<Run>("CostText");
        leftText = this.FindNameScope().Find<Run>("LeftText");
        costPanel = this.FindControl<Control>("CostPanel");
        leftPanel = this.FindControl<Control>("LeftPanel");
        shortPanel = this.FindControl<Control>("ShortPanel");
        problemsHeading = this.FindControl<TextBlock>("ProblemsHeading");
        keptText = this.FindControl<TextBlock>("KeptText");
        percentText = this.FindControl<TextBlock>("PercentText");
        stageText = this.FindControl<TextBlock>("StageText");
        problemsPanel = this.FindControl<Control>("ProblemsPanel");
        progressPanel = this.FindControl<Control>("ProgressPanel");
        problemsList = this.FindControl<ItemsControl>("ProblemsList");
        bar = this.FindControl<ProgressBar>("Bar");
        generateButton = this.FindControl<Button>("GenerateButton");

        // A key that is held down is sent again and again. After a failure, each would try again, and
        // that could be paid for.
        AddHandler(KeyDownEvent, (_, e) => {
            if(e.Key != Key.Enter) return;
            e.Handled = isEnterHeld;
            isEnterHeld = true;
        }, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, (_, e) => {
            if(e.Key == Key.Enter) isEnterHeld = false;
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        Opened += async (_, _) => await CheckAsync();
        // This is also how Cancel stops whatever is being done.
        Closed += (_, _) => closing.Cancel();
        if(usage is not null) {
            usage.Changed += OnUsageChanged;
            Closed += (_, _) => usage.Changed -= OnUsageChanged;
        }
    }

    // Finds the mistakes that the main window can't, and then shows the cost. If there is none,
    // there is nothing to ask, so this goes straight on, which makes speech again that can't be
    // read, and then says that all of it is there.
    async Task CheckAsync() {
        summary.Text = "Checking the script…";
        try {
            CheckResult check = await converter.CheckAsync(file, folder, closing.Token);
            script = check.Script;
            ShowFound(check.Problems);
            if(script is null) {
                summary.Text = "Fix these problems before generating speech";
                return;
            }
            ShowCost();
            if(speeches.FindMissing(script.Dialogs).Count == 0) {
                await ProceedAsync(wasComplete: true);
                if(result is not null) ShowFound(check.Problems);
                return;
            }
            generateButton.IsEnabled = true;
            generateButton.Focus();
        } catch(TaskAgiException ex) {
            summary.Text = "The script couldn't be checked";
            ShowProblems(ex.Message, []);
        } catch(OperationCanceledException) {
            // The dialog was closed.
        }
    }

    // Shows the errors, or the warnings if there are none.
    void ShowFound(IReadOnlyList<Problem> problems) {
        List<ShownProblem> shown = problems
            .Where(problem => problem.Severity == Severity.Error || script is not null)
            .Select(problem => Describe(problem.Line, problem.Message)).ToList();
        string heading = shown.Count == 0 ? ""
            : Count(shown.Count, script is null ? "problem" : "warning");
        ShowProblems(heading, shown, isMild: script is not null);
    }

    // Shows nothing at all if the heading is empty. "kept" is what to say under them about the
    // speech that is there already, if anything.
    void ShowProblems(string heading, IReadOnlyList<ShownProblem> problems, bool isMild = false,
                      string kept = "") {
        problemsHeading.Text = heading;
        problemsList.ItemsSource = problems;
        keptText.Text = kept;
        problemsPanel.Classes.Set("mild", isMild);
        problemsPanel.IsVisible = heading != "";
    }

    // Shows the start of that line of the script, because the GUI doesn't show the numbers.
    ShownProblem Describe(int line, string message) {
        const int longest = 60;
        string text = Encoding.UTF8.GetString(file).Split('\n').ElementAtOrDefault(line - 1) ?? "";
        text = text.Trim();
        if(text.Length > longest) text = text[..longest].TrimEnd() + "…";
        return new ShownProblem(text, message);
    }

    // Shows how much of the script has no speech, and about how much of the plan that will use.
    void ShowCost() {
        IReadOnlyList<Dialog> missing = speeches.FindMissing(script.Dialogs);
        int characters = missing.Sum(dialog => dialog.RequestLength);
        bool isMissing = missing.Count > 0;
        costPanel.IsVisible = isMissing;
        summary.Text = isMissing
            ? $"{Count(missing.Count, "dialog")} {(missing.Count == 1 ? "needs" : "need")} speech"
            : "All the speech has been generated already";
        charactersText.Text = isMissing ? Count(characters, "character") : "";
        detailText.Text = isMissing ? "" : "This won't use any of your TaskAGI quota.";

        double minutes = UsageMeter.EstimateMinutes(characters);
        double? minutesLeft = usage?.MinutesRemaining;
        bool isShort = isMissing && minutes > minutesLeft;
        costText.Text = Minutes(minutes);
        leftPanel.IsVisible = minutesLeft is not null;
        if(minutesLeft is double left) leftText.Text = Minutes(left);
        leftFigure.Classes.Set("short", isShort);
        shortPanel.IsVisible = isShort;
    }

    // The balance after the last request comes a moment after an interruption. While speech is being
    // generated, the balance stays as it was, to go with the estimate, which is for all of it.
    void OnUsageChanged() {
        if(isInterrupted) ShowCost();
    }

    static string Minutes(double minutes) {
        return minutes.ToString("0.00", CultureInfo.InvariantCulture);
    }

    static string Count(int number, string noun) {
        return string.Create(CultureInfo.InvariantCulture,
                             $"{number:N0} {noun}{(number == 1 ? "" : "s")}");
    }

    async void OnGenerate(object sender, RoutedEventArgs e) => await ProceedAsync();

    // "wasComplete" is whether all the speech was there already. The window then stays open to say
    // so.
    async Task ProceedAsync(bool wasComplete = false) {
        SetWorking(true);
        isInterrupted = false;
        ShowProblems("", []);
        shortPanel.IsVisible = false;
        int before = speeches.FindMissing(script.Dialogs).Count;
        result = "Generating the speech was cancelled. Any that was generated is kept.";
        try {
            await converter.GenerateAsync(script, ShowProgress, closing.Token);
            result = "All the speech has been generated. Play the script at the bottom right, or " +
                     "use File > Export Audio to save it.";
            if(wasComplete) {
                ShowComplete();
            } else {
                Close(result);
            }
        } catch(OperationCanceledException) {
            // The dialog was closed.
        } catch(Exception ex) when(IsExpected(ex)) {
            // What was generated is kept, so trying again costs less.
            result = null;
            SetWorking(false);
            isInterrupted = true;
            ShowCost();
            int made = before - speeches.FindMissing(script.Dialogs).Count;
            ShowProblems("Generating the speech was interrupted",
                [ex is ScriptException failure ? Describe(failure.Line, failure.Reason)
                                               : new ShownProblem("", ex.Message)],
                kept: made == 0 ? ""
                    : $"The speech of {Count(made, "dialog")} was generated and is kept. Trying " +
                      "again only generates the rest.");
            generateButton.Content = "Try Again";
        }
    }

    void ShowComplete() {
        SetWorking(false);
        bool hasDialogs = script.Dialogs.Count > 0;
        if(!hasDialogs) result = "The script has no dialogs, so it needs no speech.";
        summary.Text = hasDialogs ? "All the speech has been generated"
                                  : "There is no speech to generate";
        detailText.Text = hasDialogs
            ? "There is nothing left to generate. Play the script at the bottom right, or use " +
              "File > Export Audio to save it."
            : "The script has no dialogs yet.";
        generateButton.IsVisible = generateButton.IsEnabled = false;
        var ok = this.FindControl<Button>("CancelButton");
        ok.Content = "OK";
        ok.IsDefault = true;
        ok.Focus();
    }

    void SetWorking(bool isWorking) {
        progressPanel.IsVisible = isWorking;
        generateButton.IsEnabled = !isWorking;
    }

    static bool IsExpected(Exception ex) {
        return ex is ScriptException or TaskAgiException or IOException or InvalidDataException
                     or UnauthorizedAccessException;
    }

    void ShowProgress(SpeechProgress progress) {
        string stage = "Generating the speech";
        if(progress.Next is not null) {
            stage += $", {progress.Number} of {progress.Count} ({progress.Next.Character.Name})";
        }
        stageText.Text = stage;
        percentText.Text = string.Create(CultureInfo.InvariantCulture,
                                         $"{(int)(progress.Done * 100)}%");
        bar.Value = progress.Done;
    }

    void OnCancel(object sender, RoutedEventArgs e) => Close(result);
}
