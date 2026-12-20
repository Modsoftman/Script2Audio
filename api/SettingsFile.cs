// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Small files of settings, next to the saved TaskAGI key, with a name and a value on each line.
// Losing one only means choosing again, so it is never an error that one can't be read or written.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;


// SETTINGS FILE
// Reads and writes such files.
//
static class SettingsFile {
    // The real folder for them, which is the one that ApiKey.Default saves the key in.
    public static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                                  Environment.SpecialFolderOption.Create), "script2audio");


    // READ
    // Returns the names and values in the file at "path", which are none if it can't be read.
    //
    public static List<(string Name, string Value)> Read(string path) {
        var settings = new List<(string, string)>();
        try {
            if(!File.Exists(path)) return settings;
            foreach(string line in File.ReadLines(path)) {
                if(line.Split('=', 2) is [string name, string value]) settings.Add((name, value));
            }
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            // The user can choose again.
        }
        return settings;
    }


    // WRITE
    // Writes "settings" to the file at "path", or does nothing if that can't be done.
    //
    public static void Write(string path, params (string Name, object Value)[] settings) {
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, string.Concat(
                settings.Select(setting => $"{setting.Name}={setting.Value}\n")));
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            // The user can choose again.
        }
    }
}
