// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// From a script file to its speech. This is what the front ends use: they call CheckAsync, show
// the problems, and if there is a script, pass it to GenerateAsync, and then to Mixer.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;


// SPEECH PROGRESS
// How far GenerateAsync has got: it is about to generate "Next", which is number "Number" of the
// "Count" dialogs that need it, or has finished if that is null. Done is the part of the work that
// is behind it, from 0 to 1, going by how much text there is.
//
public record SpeechProgress(Dialog Next, int Number, int Count, double Done);


// SCRIPT CONVERTER
// Checks scripts and gets their speech. Checking is separate from generating, so that
// mistakes are found before any speech is paid for.
//
public class ScriptConverter {
    readonly TaskAgiClient client;
    readonly SpeechCache speeches;


    // CONSTRUCTOR
    // Uses "client" to look up the voices, and "speeches" to get the speech. "client" is null if
    // there is no key, and then every dialog must have speech already.
    //
    public ScriptConverter(TaskAgiClient client, SpeechCache speeches) {
        this.client = client;
        this.speeches = speeches;
    }


    // CHECK ASYNC
    // Checks "file", the bytes of a script file, without generating any speech. The paths of its
    // sounds are relative to "folder". The voices are looked up only if there are no other errors,
    // and there is something to generate. "cancellation" stops the request. Returns the script and
    // its problems. Throws if TaskAGI can't list its voices.
    //
    public Task<CheckResult> CheckAsync(byte[]            file,
                                        string            folder,
                                        CancellationToken cancellation = default) {
        return CheckAsync(ScriptParser.Parse(file, folder), cancellation);
    }


    // CHECK ASYNC
    // Does the same for "source", a script with its chapters.
    //
    public Task<CheckResult> CheckAsync(ScriptSource      source,
                                        CancellationToken cancellation = default) {
        return CheckAsync(ScriptParser.Parse(source), cancellation);
    }


    // CHECK ASYNC
    // Does the rest of the work of both, which is to look up the voices. "result" is what the
    // parser found.
    //
    async Task<CheckResult> CheckAsync(CheckResult result, CancellationToken cancellation) {
        if(result.Script is null || speeches.FindMissing(result.Script.Dialogs).Count == 0) {
            return result;
        }

        if(client is null) throw new TaskAgiException(ApiKey.Missing);
        VoiceList available = await client.GetVoicesAsync(cancellation);
        List<Problem> voiceProblems = result.Script.Characters
            .Select(character => CheckVoice(character, available))
            .Where(problem => problem is not null)
            .ToList();
        if(voiceProblems.Count == 0) return result;
        // The voices are in the script's own file, whose problems come before the chapters'.
        return new CheckResult(null, result.Problems.Concat(voiceProblems)
            .OrderBy(p => p.File is not null).ThenBy(p => p.File is null ? p.Line : 0).ToList());
    }


    // GENERATE ASYNC
    // Gets the speech for every dialog in "script", which must have passed CheckAsync. Only speech
    // that hasn't been generated before, here or in the GUI, is paid for. "onProgress" is called
    // before each dialog that is, and at the end; it may be null. "cancellation" stops this at
    // once, but not a request that has been sent: that is already paid for, so its speech is still
    // kept when it arrives. Returns an MP3 for each dialog, in order, as Mixer needs. Throws if any
    // can't be generated, and the message starts with the dialog's line number.
    //
    public async Task<IReadOnlyList<byte[]>> GenerateAsync(
        Script                 script,
        Action<SpeechProgress> onProgress = null,
        CancellationToken      cancellation = default) {
        IReadOnlyList<Dialog> missing = speeches.FindMissing(script.Dialogs);
        double total = missing.Sum(dialog => dialog.RequestLength), done = 0;
        for(int i = 0; i < missing.Count; i++) {
            onProgress?.Invoke(new SpeechProgress(missing[i], i + 1, missing.Count, done / total));
            await GetSpeechAsync(missing[i], cancellation);
            done += missing[i].RequestLength;
        }
        onProgress?.Invoke(new SpeechProgress(null, missing.Count, missing.Count, 1));

        var speech = new List<byte[]>();
        foreach(Dialog dialog in script.Dialogs) {
            speech.Add(await GetSpeechAsync(dialog, cancellation));
        }
        return speech;
    }


    // GET SPEECH ASYNC
    // Returns the speech for "dialog". "cancellation" is as for GenerateAsync, and so is what it
    // throws.
    //
    async Task<byte[]> GetSpeechAsync(Dialog dialog, CancellationToken cancellation) {
        cancellation.ThrowIfCancellationRequested();
        try {
            return await speeches.GetAsync(dialog).WaitAsync(cancellation);
        } catch(TaskAgiException ex) {
            throw new ScriptException(dialog.Line, ex);
        }
    }


    // CHECK AUDIO PATH
    // Throws if "audioPath", where the audio is to go, is the file of one of "sounds", those of the
    // script, which would be lost. Their paths are relative to "folder", which can be null, and one
    // without a path is ignored.
    //
    public static void CheckAudioPath(IEnumerable<(string Name, string Path)> sounds,
                                      string folder, string audioPath) {
        audioPath = Path.GetFullPath(audioPath);
        foreach((string name, string path) in sounds) {
            if(path == "" ||
               !SameName(Path.GetFullPath(Path.Combine(folder ?? "", path)), audioPath)) {
                continue;
            }
            throw new IOException($"{audioPath} is the file of the sound '{name}'. Choose " +
                                  "another name for the audio.");
        }
    }


    // CHECK VOICE
    // Returns an error if the voice of "character" isn't a library voice or a clone in
    // "available", or null if it is. TaskAGI takes library names in upper or lower case.
    //
    static Problem CheckVoice(Character character, VoiceList available) {
        string voice = character.Voice;
        bool isLibrary = available.Voices.Any(v => SameName(v.Name, voice));
        bool isClone = available.Clones is not null &&
                       available.Clones.Any(clone => clone.IsCalled(voice));
        if(isLibrary || isClone) return null;

        bool isStandard = available.Standard is not null &&
                          available.Standard.Any(v => SameName(v.Id, voice));
        return new Problem(Severity.Error, character.Line, isStandard
            ? $"'{voice}' is one of TaskAGI's standard voices, which can't be used. Choose a " +
              "library voice or a clone."
            : $"TaskAGI has no library voice or clone called '{voice}'.");
    }


    // SAME NAME
    // Returns true if "a" and "b" are the same but for upper and lower case.
    //
    static bool SameName(string a, string b) {
        return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
