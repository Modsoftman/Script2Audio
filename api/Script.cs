// SPDX-License-Identifier: MIT
//
// What a script file becomes once it is read: the script itself, and the mistakes found in it.
// Line numbers count from 1, as editors show them.

using System.Collections.Generic;


// SCRIPT
// A whole script, ready to turn into audio.
//
public record Script(string                   Title,
                     IReadOnlyList<Character> Characters,
                     IReadOnlyList<Dialog>    Dialogs);


// CHARACTER
// One line of the Voices section. Voice is written as in the file, and has not been checked
// against TaskAGI's list. A setting the line leaves out is null, so that it isn't sent and
// TaskAGI uses its own default.
//
public record Character(string Name, string Voice, int Line) {
    // Whether moods can be in the writer's own words, rather than only TaskAGI's tags.
    public bool Directable { get; init; }

    public double? Speed { get; init; }

    // A percentage. TaskAGI has no setting for it, so it is applied to the audio.
    public double Volume { get; init; } = 100;

    public string Language { get; init; }

    // The default mood, without its brackets.
    public string Mood { get; init; }
}


// DIALOG
// One block of speech, which becomes one request to TaskAGI. Text is only the words. The mood and
// speed are the character's, unless the dialog's directions replace them. The volume is the
// character's multiplied by the one in the directions, so it can be up to 400.
//
public record Dialog(Character Character, string Text, int Line) {
    public string Mood { get; init; } = Character.Mood;
    public double? Speed { get; init; } = Character.Speed;
    public double Volume { get; init; } = Character.Volume;

    // The text to send: the mood goes in front of the words, in square brackets.
    public string RequestText => Mood is null ? Text : $"[{Mood}] {Text}";
}


// SEVERITY
// Whether a problem stops the run (Error) or is only worth knowing (Warning).
//
public enum Severity { Warning, Error }


// PROBLEM
// A mistake found in a script file.
//
public record Problem(Severity Severity, int Line, string Message) {
    public override string ToString() {
        return $"line {Line}: {Severity.ToString().ToLowerInvariant()}: {Message}";
    }
}


// CHECK RESULT
// The outcome of checking a file: its problems, in line order, and the script, which is null
// if any of them is an error.
//
public record CheckResult(Script Script, IReadOnlyList<Problem> Problems);
