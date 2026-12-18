// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Finds the TaskAGI key, and saves the one that is set in the GUI, along with the day of the month
// that the account's minutes start again, its rollover day. Keys are kept in files named
// env.dev, as a line such as HYPERVOICE_KEY=abc123. The saved one is in the user's own folder for
// application data. There can be another in the folder that script2audio is run from, which Git
// ignores.

using System;
using System.IO;
using System.Linq;


// API KEY
// Looks up the key for a front end to pass to TaskAgiClient, and changes the saved one. An
// environment variable comes first, then the saved key, and then the one in the folder that
// script2audio is run from. The saved key comes before that so that setting it always lasts.
//
public class ApiKey {
    public const string Variable = "HYPERVOICE_KEY";
    public const string FileName = "env.dev";

    const string RolloverVariable = "TASKAGI_ROLLOVER_DAY";
    const int DefaultRolloverDay = 1;

    // What to tell the user when there is no key.
    public const string Missing =
        "No TaskAGI key was found. Choose Set TaskAGI Key in the Help menu of the GUI, or put " +
        $"{Variable}=<your key> in a file named {FileName} in the folder you run script2audio " +
        "from.";

    readonly string fromEnvironment, savedPath, localPath;


    // CONSTRUCTOR
    // Looks in "fromEnvironment", which is the environment variable's value or null, and in the
    // env.dev files in "savedFolder", where Save puts the key, and "localFolder".
    //
    public ApiKey(string fromEnvironment, string savedFolder, string localFolder) {
        this.fromEnvironment = fromEnvironment;
        savedPath = Path.Combine(savedFolder, FileName);
        localPath = Path.Combine(localFolder, FileName);
    }

    // The real places, which the front ends share.
    public static ApiKey Default => new ApiKey(
        Environment.GetEnvironmentVariable(Variable),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                                               Environment.SpecialFolderOption.Create),
                     "script2audio"),
        Environment.CurrentDirectory);

    // Whether the environment variable is set, so that it is used whatever is saved.
    public bool IsFromEnvironment => !string.IsNullOrWhiteSpace(fromEnvironment);


    // FIND
    // Returns the key to use, or null if there isn't one. Throws if a file that it has to look
    // in is there but can't be read.
    //
    public string Find() {
        if(IsFromEnvironment) return fromEnvironment.Trim();
        return FindSaved() ?? Read(localPath, Variable);
    }


    // FIND SAVED
    // Returns the key that was last saved, whether or not it is the one to use, or null if there
    // isn't one. Throws if its file is there but can't be read.
    //
    public string FindSaved() => Read(savedPath, Variable);


    // FIND ROLLOVER DAY
    // Returns the day of the month, from 1 to 31, that was last saved as the one when the
    // account's minutes start again, or 1 if none was. Throws if its file is there but can't be
    // read.
    //
    public int FindRolloverDay() {
        return int.TryParse(Read(savedPath, RolloverVariable), out int day) && day is >= 1 and <= 31
            ? day : DefaultRolloverDay;
    }


    // IS VALID
    // Returns true if "key" could be a key: it has to go in a header of each request, which can't
    // have spaces or special characters in it.
    //
    public static bool IsValid(string key) {
        return key != "" && key.All(c => c > ' ' && c <= '~' && c != '"' && c != '\'');
    }


    // SAVE
    // Keeps "key" and "rolloverDay", the day of the month that the account's minutes start again,
    // for this and later runs. If "key" is empty, the saved one is forgotten. Throws if either
    // isn't valid, or the file can't be changed.
    //
    public void Save(string key, int rolloverDay) {
        if(key != "" && !IsValid(key)) {
            throw new ArgumentException("That isn't a key.", nameof(key));
        }
        ArgumentOutOfRangeException.ThrowIfLessThan(rolloverDay, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rolloverDay, 31);

        Directory.CreateDirectory(Path.GetDirectoryName(savedPath));
        File.WriteAllText(savedPath, (key == "" ? "" : $"{Variable}={key}\n") +
                                     $"{RolloverVariable}={rolloverDay}\n");
        // On Windows, the folder is already only for this user.
        if(!OperatingSystem.IsWindows()) {
            File.SetUnixFileMode(savedPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }


    // READ
    // Returns the value of "variable" in the file at "path", or null if the file isn't there or
    // doesn't have one. Throws if it is there but can't be read.
    //
    static string Read(string path, string variable) {
        if(!File.Exists(path)) return null;
        foreach(string line in File.ReadLines(path)) {
            int equals = line.IndexOf('=');
            if(equals < 0 || line[..equals].Trim() != variable) continue;

            string value = line[(equals + 1)..].Trim().Trim('"', '\'');
            return value == "" ? null : value;
        }
        return null;
    }
}
