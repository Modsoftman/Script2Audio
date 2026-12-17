// SPDX-License-Identifier: MIT
//
// Lets a writer hear a character say something before the script is turned into audio. Speech is
// paid for, so it is kept, and only generated again if something that TaskAGI is sent changes.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;


// DIALOG SAMPLER
// Generates sample dialogs with the settings of a character, and remembers them for as long as
// it exists. It must only be used from one thread, such as a GUI's.
//
public class DialogSampler {
    const string Name = "Character";

    readonly TaskAgiClient client;

    // The speech for each different request, before its volume is changed. They are kept as tasks
    // so that asking again while one is on its way doesn't pay for another.
    readonly Dictionary<(string Text, string Voice, double? Speed, string Language),
                        Task<byte[]>> speeches = new();


    // CONSTRUCTOR
    // Uses "client" to reach TaskAGI.
    //
    public DialogSampler(TaskAgiClient client) {
        this.client = client;
    }


    // GET ASYNC
    // Has "character" say "words" in their default mood, at their speed and volume. Nothing is
    // sent if the same speech has been generated before, even if the volume was different.
    // Returns an MP3 file. Throws if there is a mistake in the settings or the words, or if the
    // speech can't be generated.
    //
    public async Task<byte[]> GetAsync(VoiceEntry character, string words) {
        Dialog dialog = ReadDialog(character, words);
        Character settings = dialog.Character;
        var request = (dialog.RequestText, settings.Voice, settings.Speed, settings.Language);
        if(!speeches.TryGetValue(request, out Task<byte[]> speech) ||
           speech.IsFaulted || speech.IsCanceled) {
            speech = client.GenerateSpeechAsync(dialog.RequestText, settings.Voice,
                                                settings.Speed, settings.Language);
            speeches[request] = speech;
        }

        var audio = new Mp3Joiner();
        try {
            audio.Add(await speech, settings.Volume);
        } catch(InvalidDataException ex) {
            throw new TaskAgiException(ex.Message, ex);
        }
        return audio.ToArray();
    }


    // READ DIALOG
    // Returns "words" as a dialog of "character". They are read as a script with nothing else in
    // it, so that a sample follows the same rules as the real thing, and sends the same request.
    // Throws if there are any mistakes, which would otherwise be paid for.
    //
    static Dialog ReadDialog(VoiceEntry character, string words) {
        // The character's own name doesn't matter here, so a mistake in it shouldn't either.
        var document = new ScriptDocument { Title = "Sample" };
        document.Voices.Add(new VoiceEntry { Text = character.Text, Name = Name });
        string line = string.Join(' ', (words ?? "").Split(
            (char[])null, StringSplitOptions.RemoveEmptyEntries));
        document.Entries.Add(new ScriptEntry(document, $"{Name}: {line}"));

        CheckResult result = ScriptParser.Parse(ScriptDocumentFile.Write(document));
        if(result.Script is null) {
            throw new TaskAgiException(
                result.Problems.First(problem => problem.Severity == Severity.Error).Message);
        }
        return result.Script.Dialogs.Single();
    }
}
