// SPDX-License-Identifier: MIT
//
// The whole job, from a script file to its audio. This is what the front ends use: they call
// CheckAsync, show the problems, and if there is a script, pass it to GenerateAsync.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;


// SCRIPT CONVERTER
// Checks scripts and turns them into audio. Checking is separate from generating, so that
// mistakes are found before any speech is paid for.
//
public class ScriptConverter {
    readonly TaskAgiClient client;


    // CONSTRUCTOR
    // Uses "client" to reach TaskAGI.
    //
    public ScriptConverter(TaskAgiClient client) {
        this.client = client;
    }


    // CHECK ASYNC
    // Checks "file", the bytes of a script file, without generating any speech. The voices are
    // looked up only if there are no other errors. "cancellation" stops the request. Returns
    // the script and its problems. Throws if TaskAGI can't list its voices.
    //
    public async Task<CheckResult> CheckAsync(byte[]            file,
                                              CancellationToken cancellation = default) {
        CheckResult result = ScriptParser.Parse(file);
        if(result.Script is null) return result;

        VoiceList available = await client.GetVoicesAsync(cancellation);
        List<Problem> voiceProblems = result.Script.Characters
            .Select(character => CheckVoice(character, available))
            .Where(problem => problem is not null)
            .ToList();
        if(voiceProblems.Count == 0) return result;
        return new CheckResult(
            null, result.Problems.Concat(voiceProblems).OrderBy(p => p.Line).ToList());
    }


    // GENERATE ASYNC
    // Generates the speech for every dialog in "script", which must have passed CheckAsync.
    // "onDialogStarting" is called before each one, with its number, from 1, so that a front
    // end can show progress; it may be null. "cancellation" stops the requests. Returns the
    // contents of one MP3 file. Throws if the speech for any dialog can't be generated or
    // joined to the rest, and the message starts with the dialog's line number.
    //
    public async Task<byte[]> GenerateAsync(Script              script,
                                            Action<int, Dialog> onDialogStarting = null,
                                            CancellationToken   cancellation = default) {
        var audio = new Mp3Joiner();
        for(int i = 0; i < script.Dialogs.Count; i++) {
            Dialog dialog = script.Dialogs[i];
            onDialogStarting?.Invoke(i + 1, dialog);
            try {
                Character character = dialog.Character;
                byte[] speech = await client.GenerateSpeechAsync(
                    dialog.RequestText, character.Voice, character.Speed, character.Language,
                    cancellation);
                audio.Add(speech, character.Volume);
            } catch(Exception ex) when(ex is TaskAgiException || ex is InvalidDataException) {
                throw new TaskAgiException($"line {dialog.Line}: {ex.Message}", ex);
            }
        }
        return audio.ToArray();
    }


    // CHECK VOICE
    // Returns an error if the voice of "character" isn't a library voice or a clone in
    // "available", or if the character is descriptive and the voice isn't directable. Returns
    // null if all is well. TaskAGI takes library names in upper or lower case.
    //
    static Problem CheckVoice(Character character, VoiceList available) {
        string voice = character.Voice;
        LibraryVoice library = available.Voices.FirstOrDefault(v => SameName(v.Name, voice));
        ClonedVoice clone = available.Clones?.FirstOrDefault(
            c => voice == $"clone_{c.Id}" || voice == $"clone_{c.Name}");
        if(library is not null || clone is not null) {
            bool directable = (library is not null ? library.Directable : clone.Directable) == true;
            if(!character.Descriptive || directable) return null;
            return new Problem(Severity.Error, character.Line,
                $"'{voice}' can't be descriptive, because TaskAGI doesn't list it as directable.");
        }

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
