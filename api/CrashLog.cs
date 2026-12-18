// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Writes down what went wrong when the app stops unexpectedly, to find out why later.

using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;


// CRASH LOG
// Writes a file for each crash. It has the kinds of errors and where in the code they happened, but
// not their messages, because those can quote the user's script, and the user may send the file to
// someone.
//
public static class CrashLog {
    // Where the GUI writes them.
    public static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                                  Environment.SpecialFolderOption.Create),
        "script2audio", "crashes");


    // WRITE
    // Writes a file in "folder" about "error", which happened at "now". Returns its path, or null
    // if it can't be written.
    //
    public static string Write(string folder, Exception error, DateTime now) {
        string stamp = now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        string path = Path.Combine(folder, $"crash-{stamp}.txt");
        try {
            Directory.CreateDirectory(folder);
            File.WriteAllText(path, Describe(error, now));
            return path;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return null;
        }
    }


    // DESCRIBE
    // Returns what goes in the file about "error", which happened at "now".
    //
    static string Describe(Exception error, DateTime now) {
        var text = new StringBuilder();
        text.Append($"script2audio {typeof(CrashLog).Assembly.GetName().Version?.ToString(3)}\n");
        text.Append($"{RuntimeInformation.OSDescription}, {RuntimeInformation.OSArchitecture}\n");
        text.Append($"{RuntimeInformation.FrameworkDescription}\n");
        text.Append(CultureInfo.InvariantCulture, $"{now:yyyy-MM-dd HH:mm:ss}\n");
        Append(text, error);
        return text.ToString();
    }


    // APPEND
    // Adds "error" to "text", and then those that caused it.
    //
    static void Append(StringBuilder text, Exception error) {
        text.Append($"\n{error.GetType().FullName} (0x{error.HResult:X8})\n{error.StackTrace}\n");
        if(error is AggregateException several) {
            foreach(Exception inner in several.InnerExceptions) Append(text, inner);
        } else if(error.InnerException is not null) {
            Append(text, error.InnerException);
        }
    }
}
