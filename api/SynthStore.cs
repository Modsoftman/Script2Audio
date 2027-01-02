// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Keeps synthesized sounds in files, next to the speech, so that a script with a lot of music is
// ready as soon as it is opened. Unlike speech, a sound that is lost is only made again.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;


// SYNTH STORE
// FLACs with exactly the samples that were made. Each says in a comment what SynthVersions.Find
// returned for its recipe, and isn't used once that is out of date. No problem with a file is an
// error. This can be used from any thread.
//
public class SynthStore {
    const string VersionsComment = "SYNTH_VERSIONS";

    // The comment is in the first part of a file, so this is enough to find it.
    const int StartLength = 1024;

    readonly string[] folders;

    // The names of the files that are only looked for in the first folder, because of Renew.
    readonly ConcurrentDictionary<string, bool> renewed = new();


    // CONSTRUCTOR
    // Sounds are looked for in all of the folders, in order, but only the first is ever changed.
    //
    public SynthStore(params string[] folders) {
        this.folders = folders;
    }


    // FILE NAME
    // The name is a hash, as in SpeechCache, of the words of the recipe, however they are laid out,
    // and of whether it is to be repeated, as that is other audio.
    //
    public static string FileName(string recipe, bool loop) {
        byte[] key = JsonSerializer.SerializeToUtf8Bytes(
            new object[] { "synth", SynthRecipe.JoinWords(recipe), loop });
        return Convert.ToHexStringLower(SHA256.HashData(key)) + ".flac";
    }

    // Returns the names of the files that there can be for the recipes.
    public static IEnumerable<string> FileNames(IEnumerable<string> recipes) =>
        recipes.SelectMany(recipe => new[] { FileName(recipe, false), FileName(recipe, true) });


    // CONTAINS
    // Returns whether the audio of the recipe is kept in the first folder, and is up to date.
    //
    public bool Contains(string recipe, bool loop) =>
        IsCurrent(Path.Combine(folders[0], FileName(recipe, loop)));


    // FIND PATHS
    // For Save As Directory, include the sounds installed with the app too. Take only
    // one current file per name, in the same order as playback.
    //
    public IEnumerable<string> FindPaths(IEnumerable<string> recipes) {
        foreach(string name in FileNames(recipes).Distinct()) {
            if(FindPath(name) is string path) yield return Path.GetFullPath(path);
        }
    }

    string FindPath(string name) =>
        FoldersFor(name).Select(folder => Path.Combine(folder, name)).FirstOrDefault(IsCurrent);


    // TRY READ
    // Returns the audio of the recipe as a WAV, or null if there is none that can be used.
    //
    public byte[] TryRead(string recipe, bool loop) {
        string name = FileName(recipe, loop);
        foreach(string folder in FoldersFor(name)) {
            string path = Path.Combine(folder, name);
            if(!IsCurrent(path)) continue;
            try {
                byte[] file = File.ReadAllBytes(path);
                return FlacDecoder.Decode(file, FlacDecoder.FindStart(file));
            } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or
                                       InvalidDataException) {
                // It is made again.
            }
        }
        return null;
    }


    // WRITE
    // Keeps 16-bit samples in stereo, unless that has been done already, in any of the folders.
    //
    public void Write(string recipe, bool loop, ReadOnlySpan<short> samples) {
        string name = FileName(recipe, loop);
        if(FindPath(name) is not null) return;
        const int channels = Synthesizer.Channels;
        using var output = new MemoryStream();
        using(var encoder = new FlacEncoder(
                  output, channels, samples.Length / channels, [], null,
                  [(VersionsComment, SynthVersions.Find(SynthRecipe.Parse(recipe)))])) {
            encoder.Write(samples);
            encoder.Finish();
        }
        SpeechCache.TryWrite(Path.Combine(folders[0], name), output.ToArray());
    }


    // MEASURE
    // Returns how many files are kept for the recipes, up to date or not, and their size. Making
    // them again costs no minutes. Throws if a file can't be looked at.
    //
    public TakeTotals Measure(IEnumerable<string> recipes) {
        List<FileInfo> files = FileNames(recipes).Distinct()
            .Select(name => new FileInfo(Path.Combine(folders[0], name)))
            .Where(file => file.Exists).ToList();
        return new TakeTotals(files.Count, files.Sum(file => file.Length), 0);
    }


    // DELETE
    // Deletes what is kept for the recipes.
    //
    public void Delete(IEnumerable<string> recipes) {
        foreach(string name in FileNames(recipes)) TryDelete(Path.Combine(folders[0], name));
    }


    // RENEW
    // Has the recipe made again, even if one of the other folders has it, which can't be changed.
    // Once it is kept in the first folder, that is what is found from then on.
    //
    public void Renew(string recipe) {
        foreach(string name in FileNames([recipe])) renewed[name] = true;
        Delete([recipe]);
    }

    IEnumerable<string> FoldersFor(string name) =>
        renewed.ContainsKey(name) ? folders.Take(1) : folders;


    // DELETE OUT OF DATE
    // Deletes every sound that this version of the app would make differently, whichever script it
    // is for. Nothing else in the folder is touched. "settings" is the folder that remembers for
    // which version this was last done, as there is no need to look again until that changes.
    //
    public void DeleteOutOfDate(string settings) {
        const string name = "versions";
        string file = Path.Combine(settings, "synth.txt");
        if(SettingsFile.Read(file).Contains((name, SynthVersions.All))) return;
        foreach(string path in FindFiles(folders[0])) {
            if(!IsCurrent(path)) TryDelete(path);
        }
        SettingsFile.Write(file, (name, SynthVersions.All));
    }


    // ADD
    // Keeps the sounds in the files of the folder "source" too, as SpeechCache.Add does with
    // speech, but only those for the recipes, unless that is null. Others may be for recipes that
    // the script had once, and would come back each time that it is opened.
    //
    public void Add(string source, IEnumerable<string> recipes = null) {
        // The examples keep their sounds beside the scripts too. We already read that
        // folder directly, so opening an example mustn't copy it into the user's cache.
        if(folders.Any(folder => ChapterLinks.IsSameFile(folder, source))) return;
        HashSet<string> wanted = recipes is null ? null : FileNames(recipes).ToHashSet();
        foreach(string path in FindFiles(source)) {
            string name = Path.GetFileName(path).ToLowerInvariant();
            string kept = Path.Combine(folders[0], name);
            if(wanted?.Contains(name) == false || !IsCurrent(path) || IsCurrent(kept)) continue;
            try {
                SpeechCache.TryWrite(kept, File.ReadAllBytes(path));
            } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
                // It is made again.
            }
        }
    }


    // FIND FILES
    // Returns the paths of the files that have a name from FileName.
    //
    static List<string> FindFiles(string folder) {
        try {
            if(!Directory.Exists(folder)) return [];
            return Directory.EnumerateFiles(folder, "*.flac").Where(SpeechCache.IsKeptName)
                            .ToList();
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return [];
        }
    }


    // IS CURRENT
    // Returns whether the file is there and this version of the app would make the same.
    //
    static bool IsCurrent(string path) {
        try {
            if(!File.Exists(path)) return false;
            using FileStream file = File.OpenRead(path);
            var start = new byte[Math.Min(StartLength, file.Length)];
            file.ReadExactly(start);
            return SynthVersions.AreCurrent(FlacDecoder.FindComment(start, VersionsComment));
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return false;
        }
    }

    static void TryDelete(string path) {
        try {
            File.Delete(path);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            // It only takes up room.
        }
    }
}
