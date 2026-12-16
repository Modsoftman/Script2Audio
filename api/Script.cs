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
// against TaskAGI's list.
//
public record Character(string Name, string Voice, int Line);


// DIALOG
// One block of speech, which becomes one request to TaskAGI.
//
public record Dialog(Character Character, string Text, int Line);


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
