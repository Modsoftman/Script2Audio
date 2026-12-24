// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The scripts that were opened or saved last, for File > Open Recent.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;


// RECENT FILES
// Remembers their paths, the last one first, in a file next to the saved TaskAGI key. One that
// isn't there now is only left out of what is shown, and not forgotten, as it may be on a drive
// that comes back.
//
public class RecentFiles {
    public const int Limit = 10;

    const string Script = "Script";

    readonly string path;


    // CONSTRUCTOR
    // Keeps the file in "settingsFolder".
    //
    public RecentFiles(string settingsFolder) {
        path = Path.Combine(settingsFolder, "recent.txt");
    }

    public static RecentFiles Default => new RecentFiles(SettingsFile.DefaultFolder);


    // READ
    // Returns the full paths of the scripts, whether or not they are still there. The file is read
    // each time, as another window of the app may have changed it.
    //
    public IReadOnlyList<string> Read() {
        return SettingsFile.Read(path).Where(setting => setting.Name == Script)
            .Select(setting => setting.Value).Take(Limit).ToList();
    }


    // ADD
    // Puts the script at "scriptPath", a full path, first, or does nothing if the file can't be
    // written.
    //
    public void Add(string scriptPath) {
        IEnumerable<string> others =
            Read().Where(other => !ChapterLinks.IsSameFile(other, scriptPath));
        SettingsFile.Write(path, others.Prepend(scriptPath).Take(Limit)
            .Select(script => (Script, (object)script)).ToArray());
    }


    // FIND
    // Returns the paths of the scripts that are there now. One that takes longer than "limit" to
    // look for is left out, as a network drive that is gone can take many seconds.
    //
    public async Task<IReadOnlyList<string>> FindAsync(TimeSpan limit) {
        Task timeout = Task.Delay(limit);
        var searches = Read().Select(script => (Path: script,
                                                Exists: Task.Run(() => File.Exists(script))))
            .ToList();
        await Task.WhenAny(Task.WhenAll(searches.Select(search => search.Exists)), timeout);
        return searches.Where(search => search.Exists.IsCompletedSuccessfully &&
                                        search.Exists.Result)
            .Select(search => search.Path).ToList();
    }
}
