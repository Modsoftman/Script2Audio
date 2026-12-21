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
    readonly string folder;

    // The speech used so far, by the name of its file. These are tasks so that asking again while
    // one is on its way doesn't pay for another.
    readonly Dictionary<string, Task<byte[]>> speeches = new();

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
        return File.Exists(Path.Combine(folder, name));
    }


    // FIND TAKES
    // Returns the numbers of the takes of "dialog" that are kept, in order, whichever it uses. This
    // looks for every one that there could be, so it is too slow to do for a whole script.
    //
    public IReadOnlyList<int> FindTakes(Dialog dialog) {
        return Enumerable.Range(1, ScriptParser.MaxTake)
                         .Where(take => Contains(dialog with { Take = take })).ToList();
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
    // generated like any other.
    //
    public void Add(string source) {
        if(!Directory.Exists(source)) return;
        foreach(string file in Directory.GetFiles(source, "*.mp3")) {
            string path = Path.Combine(folder, Path.GetFileName(file));
            if(Read(path) is null && Read(file) is byte[] speech) Write(path, speech);
        }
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
    static void Write(string path, byte[] speech) {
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
