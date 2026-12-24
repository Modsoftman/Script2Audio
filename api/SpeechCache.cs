// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Keeps the speech that TaskAGI generates, because it is paid for. It is kept in files, so that
// what is heard in the GUI is also what goes in the audio of the whole script, which another
// program may make on another day. TaskAGI performs the same words differently each time, so
// this also means that the writer gets the performance they heard.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;


// SPEECH CACHE
// Gets the speech for dialogs, and only generates what it doesn't have. What is kept depends on
// everything that TaskAGI is sent, the number of the take and nothing else, so a change to the
// volume, which is applied afterwards, or to the character's name doesn't matter. It must only be
// used from one thread at a time.
//
public class SpeechCache {
    // The folder next to a script that can have a copy of its speech, for another computer.
    public const string PortableFolder = "genspeech";

    readonly string folder;

    // The speech used so far, by the name of its file. These are tasks so that asking again while
    // one is on its way doesn't pay for another.
    readonly Dictionary<string, Task<byte[]>> speeches = new();

    // How many times the speech in a file has become another take's, by the file's name.
    readonly Dictionary<string, int> changes = new();

    // The names of the files in the folder during LookOnce, and otherwise null.
    HashSet<string> listing;

    // Where the front ends keep speech, so that they share it.
    public static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                                  Environment.SpecialFolderOption.Create),
        "script2audio", "speech");

    // What reaches TaskAGI. It is replaced when the key changes. If it is null, because there is no
    // key, only speech that was kept before can be had.
    public TaskAgiClient Client { private get; set; }

    // Raised after each time that TaskAGI was asked for speech, even if it failed, because it may
    // still have used some of the account's minutes.
    public event Action Requested;

    // Raised when speech has been generated and kept, which can be after whoever asked for it has
    // stopped waiting.
    public event Action Generated;


    // CONSTRUCTOR
    // Uses "client" to reach TaskAGI, which is null if there is no key. "folder" is where the
    // speech is kept. It is made when there is something to put in it.
    //
    public SpeechCache(TaskAgiClient client, string folder) {
        Client = client;
        this.folder = folder;
    }


    // CONTAINS
    // Returns true if the speech for "dialog" is kept, so that getting it costs nothing.
    //
    public bool Contains(Dialog dialog) {
        string name = FileName(dialog);
        if(speeches.TryGetValue(name, out Task<byte[]> speech) && speech.IsCompletedSuccessfully) {
            return true;
        }
        return HasFile(name);
    }

    bool HasFile(string name) =>
        listing?.Contains(name) ?? File.Exists(Path.Combine(folder, name));


    // LOOK ONCE
    // Does "work", which looks for many takes, with one look at what is in the folder instead of
    // one for each take that there could be. Returns what "work" does. Throws if the folder can't
    // be read.
    //
    public T LookOnce<T>(Func<T> work) {
        listing = !Directory.Exists(folder) ? new HashSet<string>()
            : Directory.EnumerateFiles(folder).Select(Path.GetFileName).ToHashSet();
        try {
            return work();
        } finally {
            listing = null;
        }
    }


    // FIND TAKES
    // Returns the numbers of the takes of "dialog" that are kept, in order, whichever it uses. This
    // looks for every one that there could be, so it is too slow to do for a whole script without
    // LookOnce.
    //
    public IReadOnlyList<int> FindTakes(Dialog dialog) {
        return Enumerable.Range(1, ScriptParser.MaxTake)
                         .Where(take => Contains(dialog with { Take = take })).ToList();
    }


    // DELETE TAKE
    // Deletes the speech for "dialog", and gives each later take of it the number before, so that
    // nothing has to be generated again. Returns what was deleted, for RestoreTake. Throws if one
    // of those is still being generated or if a file can't be moved, and then everything stays as
    // it was.
    //
    public byte[] DeleteTake(Dialog dialog) {
        List<string> names = ListTakes(dialog);
        string path = Path.Combine(folder, names[0]);
        // This also works for a damaged file, which nothing else can use.
        byte[] deleted = File.Exists(path) ? File.ReadAllBytes(path) : Find(dialog)?.Invoke();

        // It is only put aside until all the others have moved.
        string aside = $"{path}.{Guid.NewGuid():N}.tmp";
        MoveFiles(names.Select((name, i) => (
            Path.Combine(folder, name),
            i == 0 ? aside : Path.Combine(folder, names[i - 1]))));

        // Speech that couldn't be kept in a file is only here.
        speeches.Remove(names[0]);
        for(int i = 1; i < names.Count; i++) {
            if(speeches.Remove(names[i], out Task<byte[]> speech)) speeches[names[i - 1]] = speech;
        }
        NoteChanged(names);
        try {
            File.Delete(aside);
        } catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException) {
            // It is only left over.
        }
        return deleted;
    }


    // RESTORE TAKE
    // Does the opposite: gives the take of "dialog" that has its number, and each later one, the
    // number after, and has "speech", from DeleteTake, for "dialog" again. Throws if that can't be
    // done, as DeleteTake does, or if there are as many takes as there can be.
    //
    public void RestoreTake(Dialog dialog, byte[] speech) {
        List<string> names = ListTakes(dialog);
        if(Contains(dialog with { Take = ScriptParser.MaxTake })) {
            throw new IOException($"There can't be more than {ScriptParser.MaxTake} takes.");
        }
        MoveFiles(names.Zip(names.Skip(1), (name, next) => (
            Path.Combine(folder, name), Path.Combine(folder, next))).Reverse());

        for(int i = names.Count - 1; i > 0; i--) {
            speeches.Remove(names[i]);
            if(speeches.Remove(names[i - 1], out Task<byte[]> moved)) speeches[names[i]] = moved;
        }
        NoteChanged(names);
        string path = Path.Combine(folder, names[0]);
        Write(path, speech);
        if(!File.Exists(path)) speeches[names[0]] = Task.FromResult(speech);
    }


    // ADD TAKE
    // Keeps "speech" as a take of "dialog", whichever that uses, without replacing any. Returns its
    // number, which is that of a take with exactly the same audio if there is one, or else the
    // first that is free, or null if there are as many as there can be.
    //
    public int? AddTake(Dialog dialog, byte[] speech) {
        int? free = null;
        for(int take = 1; take <= ScriptParser.MaxTake; take++) {
            Dialog other = dialog with { Take = take };
            string name = FileName(other);
            bool isComing = speeches.TryGetValue(name, out Task<byte[]> task) && !task.IsCompleted;
            if(!isComing && !Contains(other)) {
                free ??= take;
            } else if(!isComing && (task is { IsCompletedSuccessfully: true }
                                        ? task.Result : Read(Path.Combine(folder, name)))
                                   is byte[] kept && kept.AsSpan().SequenceEqual(speech)) {
                return take;
            }
        }
        if(free is null) return null;
        string added = FileName(dialog with { Take = free.Value });
        string path = Path.Combine(folder, added);
        speeches.Remove(added); // it can be a request that failed
        Write(path, speech);
        if(!File.Exists(path)) speeches[added] = Task.FromResult(speech);
        return free;
    }


    // CLOSE GAPS
    // Gives "takes", which are all those of "dialog" that are kept, in order, the numbers from 1
    // on. Throws as DeleteTake does.
    //
    public void CloseGaps(Dialog dialog, IReadOnlyList<int> takes) {
        List<string> names = ListTakes(dialog with { Take = 1 });
        MoveFiles(takes.Select((take, i) => (names[take - 1], names[i]))
                       .Where(move => move.Item1 != move.Item2)
                       .Select(move => (Path.Combine(folder, move.Item1),
                                        Path.Combine(folder, move.Item2))));
        for(int i = 0; i < takes.Count; i++) {
            string from = names[takes[i] - 1];
            if(speeches.Remove(from, out Task<byte[]> speech)) speeches[names[i]] = speech;
        }
        NoteChanged(names);
    }


    // SIZE OF
    // Returns the size of the speech for "dialog" in bytes, or 0 if there is none.
    //
    public long SizeOf(Dialog dialog) {
        var file = new FileInfo(Path.Combine(folder, FileName(dialog)));
        return file.Exists ? file.Length : Find(dialog)?.Invoke().Length ?? 0;
    }


    // MEASURE ALL
    // Returns the totals of all the speech that is kept, for every script there has been, apart
    // from "except", names from FileName, which can be null. The minutes are a rough estimate,
    // because the files don't say what they are of. Throws if the folder can't be read.
    //
    public TakeTotals MeasureAll(IReadOnlySet<string> except = null) {
        List<FileInfo> files = FindFiles("*.mp3", except);
        long bytes = files.Sum(file => file.Length);
        return new TakeTotals(files.Count, bytes, UsageMeter.EstimateMinutesOf(bytes));
    }


    // DELETE ALL
    // Deletes all of that for good, apart from "except" as well. Throws if some is still being
    // generated, and then nothing has changed, or if some files can't be deleted, after deleting
    // the rest.
    //
    public void DeleteAll(IReadOnlySet<string> except = null) {
        if(speeches.Values.Any(speech => !speech.IsCompleted)) throw StillGenerating();
        List<string> names = FindFiles("*.mp3", except).Select(file => file.Name)
            .Union(speeches.Keys.Where(name => except?.Contains(name) != true)).ToList();
        foreach(string name in names) speeches.Remove(name);
        NoteChanged(names);
        int failed = 0;
        foreach(FileInfo file in FindFiles("*.mp3", except)
                                      .Concat(FindFiles("*.old", except))) {
            try {
                file.Delete();
            } catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException) {
                failed++;
            }
        }
        if(failed > 0) {
            throw new IOException($"{failed} of the files couldn't be deleted. Another app may " +
                                  "be using them.");
        }
    }


    // FIND FILES
    // Returns the files in the folder that match "pattern" and have a name from FileName, apart
    // from the extension, that isn't in "except". Anything else there isn't ours to delete.
    //
    List<FileInfo> FindFiles(string pattern, IReadOnlySet<string> except) {
        var directory = new DirectoryInfo(folder);
        if(!directory.Exists) return [];
        return directory.EnumerateFiles(pattern).Where(
            file => IsSpeechName(file.Name) &&
                    except?.Contains(Path.ChangeExtension(file.Name, ".mp3")) != true).ToList();
    }

    // Whether "file" has a name from FileName, apart from the extension.
    static bool IsSpeechName(string file) {
        string name = Path.GetFileNameWithoutExtension(file);
        return name.Length == 2 * SHA256.HashSizeInBytes && name.All(char.IsAsciiHexDigit);
    }

    static IOException StillGenerating() =>
        new("A take is still being generated. Try again when it is done.");


    // LIST TAKES
    // Returns the names of the files for the take of "dialog" and those after it, up to one that
    // comes after all that are kept, if there can be another. Throws if one of them is still being
    // generated, because it would arrive under the number that it has now.
    //
    List<string> ListTakes(Dialog dialog) {
        List<string> names = Enumerable
            .Range(dialog.Take, ScriptParser.MaxTake - dialog.Take + 1)
            .Select(take => FileName(dialog with { Take = take })).ToList();
        if(names.Exists(name => speeches.TryGetValue(name, out Task<byte[]> speech) &&
                                !speech.IsCompleted)) {
            throw StillGenerating();
        }
        int last = names.FindLastIndex(
            name => speeches.ContainsKey(name) || HasFile(name));
        return names.Take(last + 2).ToList();
    }


    // MOVE FILES
    // Moves the first of each of "moves" to the second, in order, if it is there. Throws if one
    // can't be moved, after putting back those that were.
    //
    void MoveFiles(IEnumerable<(string From, string To)> moves) {
        var moved = new Stack<(string From, string To)>();
        try {
            foreach((string from, string to) in moves) {
                if(!HasFile(Path.GetFileName(from))) continue;
                Move(from, to);
                moved.Push((from, to));
            }
        } catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException) {
            foreach((string from, string to) in moved) Move(to, from);
            throw;
        }

        void Move(string from, string to) {
            File.Move(from, to);
            listing?.Remove(Path.GetFileName(from));
            listing?.Add(Path.GetFileName(to));
        }
    }


    // NOTE CHANGED
    // Has KeyOf return something new for the takes in the files "names", and forgets what
    // MarkOutOfDate said about them, as they were others then.
    //
    void NoteChanged(List<string> names) {
        foreach(string name in names) changes[name] = changes.GetValueOrDefault(name) + 1;
        try {
            foreach(string name in names) File.Delete(MarkerPath(name));
        } catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException) {
            // This only affects what the GUI shows.
        }
    }


    // KEY OF
    // Returns what the speech for "dialog" is known by. It is the name of its file, until
    // another take is put there, so that neither is used as the other.
    //
    public string KeyOf(Dialog dialog) {
        string name = FileName(dialog);
        return changes.TryGetValue(name, out int count) ? $"{name} {count}" : name;
    }


    // FIND MISSING
    // Returns those of "dialogs" that have to be generated, in order. Dialogs that send the same
    // request, for the same take, share their speech, so only the first of them is included.
    //
    public IReadOnlyList<Dialog> FindMissing(IEnumerable<Dialog> dialogs) {
        return dialogs.Where(dialog => !Contains(dialog)).DistinctBy(FileName).ToList();
    }


    // IS OUT OF DATE
    // Returns true if MarkOutOfDate was called for "dialog" and it still has no speech.
    //
    public bool IsOutOfDate(Dialog dialog) {
        return !Contains(dialog) && File.Exists(MarkerPath(FileName(dialog)));
    }


    // MARK OUT OF DATE
    // Remembers, in an empty file, that "dialog" had speech before it was changed to what it is
    // now. Failing to isn't an error, because it only affects what the GUI shows.
    //
    public void MarkOutOfDate(Dialog dialog) {
        try {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(MarkerPath(FileName(dialog)), []);
        } catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException) {
            // There is nothing more to do.
        }
    }

    string MarkerPath(string name) => Path.Combine(folder, Path.ChangeExtension(name, ".old"));


    // GET ASYNC
    // Returns the speech for "dialog" as an MP3 file, at the volume it was generated with.
    // Throws if it isn't kept and can't be generated. This can't be cancelled, because a request
    // may already have been paid for, but the caller can stop waiting.
    //
    public Task<byte[]> GetAsync(Dialog dialog) {
        string name = FileName(dialog);
        if(!speeches.TryGetValue(name, out Task<byte[]> speech) ||
           speech.IsFaulted || speech.IsCanceled) {
            speech = LoadAsync(dialog, Path.Combine(folder, name));
            speeches[name] = speech;
        }
        return speech;
    }


    // FIND
    // Returns what gets the speech for "dialog" if it is kept, or null if it isn't. Unlike
    // GetAsync, this never generates any. What it returns can be called on any thread, and throws
    // if the speech has gone or can't be used.
    //
    public Func<byte[]> Find(Dialog dialog) {
        string name = FileName(dialog);
        if(speeches.TryGetValue(name, out Task<byte[]> speech) && speech.IsCompletedSuccessfully) {
            return () => speech.Result;
        }
        string path = Path.Combine(folder, name);
        if(!File.Exists(path)) return null;
        return () => Read(path) ?? throw new InvalidDataException("The speech can't be used.");
    }


    // ADD
    // Keeps the speech in the files of "source" too, which has their names from FileName, such as
    // what comes with the example script. Speech that is kept already stays, because it may be a
    // performance that the user has paid for. What can't be read or kept is left out, and has to be
    // generated like any other. Unlike the rest, this can run in the background.
    //
    public void Add(string source) {
        try {
            if(!Directory.Exists(source)) return;
            foreach(FileInfo file in new DirectoryInfo(source).EnumerateFiles("*.mp3")) {
                // Anything else would only take up room, as nothing would ever look for it.
                if(!IsSpeechName(file.Name)) continue;
                var kept = new FileInfo(Path.Combine(folder, file.Name.ToLowerInvariant()));
                // This is what usually happens, each time that a script is opened, so it is quick.
                if(kept.Exists && kept.Length == file.Length) continue;
                if(Read(kept.FullName) is null && Read(file.FullName) is byte[] speech) {
                    TryWrite(kept.FullName, speech);
                }
            }
        } catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException) {
            // The rest has to be generated.
        }
    }


    // FIND PATHS
    // Returns the full paths of those of "names", from FileName, that there are files for.
    //
    public IReadOnlyList<string> FindPaths(IEnumerable<string> names) {
        return names.Where(HasFile).Select(name => Path.GetFullPath(Path.Combine(folder, name)))
                    .ToList();
    }


    // LOAD ASYNC
    // Returns the speech for "dialog" from the file at "path", or generates it and puts it there.
    // Throws if it can't be generated.
    //
    async Task<byte[]> LoadAsync(Dialog dialog, string path) {
        if(Read(path) is byte[] kept) return kept;
        if(Client is null) throw new TaskAgiException(ApiKey.Missing);

        byte[] speech;
        try {
            speech = await Client.GenerateSpeechAsync(dialog.RequestText, dialog.Character.Voice,
                                                      dialog.Speed, dialog.Language);
        } finally {
            Requested?.Invoke();
        }
        // Anything else would be kept for good, and would never play.
        if(!IsMp3(speech)) throw new TaskAgiException("The audio isn't an MP3.");
        Write(path, speech);
        Generated?.Invoke();
        return speech;
    }


    // READ
    // Returns the speech in the file at "path", or null if it isn't there or can't be used.
    //
    static byte[] Read(string path) {
        try {
            if(!File.Exists(path)) return null;
            byte[] speech = File.ReadAllBytes(path);
            return IsMp3(speech) ? speech : null;
        } catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException) {
            return null;
        }
    }


    // WRITE
    // Keeps "speech" in the file at "path". Failing to isn't an error, because the speech has
    // been paid for and can still be used; it is then only remembered until the program ends.
    //
    void Write(string path, byte[] speech) {
        if(TryWrite(path, speech)) listing?.Add(Path.GetFileName(path));
    }

    // Does that, and returns whether it could.
    static bool TryWrite(string path, byte[] speech) {
        // Moving it into place means that nobody ever sees half a file.
        string temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(temporary, speech);
            File.Move(temporary, path, overwrite: true);
            File.Delete(Path.ChangeExtension(path, ".old")); // it is up to date now
        } catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException) {
            // There is nothing more to do.
        }
        return File.Exists(path);
    }


    // IS MP3
    // Returns true if "audio" is something that can be joined into the audio of a script.
    //
    static bool IsMp3(byte[] audio) {
        try {
            new Mp3Joiner().Add(audio);
            return true;
        } catch(InvalidDataException) {
            return false;
        }
    }


    // FILE NAME
    // Returns the name of the file for the speech of "dialog". It is a hash of what TaskAGI is
    // sent, which can be too long for a name, and have characters that names can't. The number of
    // the take is in it too, but only from the second on, so that the first has the name that
    // speech had before there were takes, and what was paid for then is still found.
    //
    public static string FileName(Dialog dialog) {
        var key = new List<object> {
            dialog.RequestText, dialog.Character.Voice, dialog.Speed, dialog.Language,
        };
        if(dialog.Take > 1) key.Add(dialog.Take);
        byte[] request = JsonSerializer.SerializeToUtf8Bytes(key);
        return Convert.ToHexStringLower(SHA256.HashData(request)) + ".mp3";
    }
}
