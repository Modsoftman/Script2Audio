// SPDX-License-Identifier: MIT
//
// Finds the TaskAGI key. It is kept in a file named env.dev, which Git ignores, as a line such
// as HYPERVOICE_KEY=abc123. An environment variable of the same name is used instead if it is
// set.

using System;
using System.IO;


// API KEY
// Looks up the key for a front end to pass to TaskAgiClient.
//
public static class ApiKey {
    public const string Variable = "HYPERVOICE_KEY";
    public const string FileName = "env.dev";

    // What to tell the user when there is no key.
    public const string Missing =
        $"No TaskAGI key was found. Put {Variable}=<your key> in a file named {FileName} in the " +
        "folder you run script2audio from.";


    // FIND
    // Returns the key: "fromEnvironment", the environment variable's value, if it has one, and
    // otherwise the one in the env.dev file in "folder". Returns null if neither has a key.
    // Throws if the file is there but can't be read.
    //
    public static string Find(string fromEnvironment, string folder) {
        if(!string.IsNullOrWhiteSpace(fromEnvironment)) return fromEnvironment.Trim();

        string path = Path.Combine(folder, FileName);
        if(!File.Exists(path)) return null;
        foreach(string line in File.ReadLines(path)) {
            int equals = line.IndexOf('=');
            if(equals < 0 || line[..equals].Trim() != Variable) continue;

            string key = line[(equals + 1)..].Trim().Trim('"', '\'');
            return key == "" ? null : key;
        }
        return null;
    }
}
