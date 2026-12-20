// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Lets a writer hear one dialog before the whole script is turned into audio: one from the
// script, or a sample of how a character sounds.

using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;


// SPEECH STATE
// Whether an entry of the script has speech. OutOfDate means that it had some, but has changed
// since, so it has to be generated again.
//
public enum SpeechState { None, Generated, OutOfDate }


// DIALOG SAMPLER
// Gets the audio of single dialogs. Each is read as a script with nothing else in it, so that it
// follows the same rules as the real thing and sends the same request. That is what lets the
// whole script use the same speech.
//
public class DialogSampler {
    const string Name = "Character";

    readonly SpeechCache speeches;

    // What IsGenerated last read each entry as, and the texts that it was read from. Everything
    // that is sent is in those, but a tempo or a pitch that can't be used is a mistake too, so
    // Shared has the ones of the script and of all the voices. The GUI asks about every entry after
    // each letter that is typed, and reading all of a long script again each time would be slow.
    readonly ConditionalWeakTable<ScriptEntry, ReadEntry> read = new();

    record ReadEntry(string Text, VoiceEntry Speaker, string SpeakerText,
                     (string, string, string) Shared, Dialog Dialog);


    // CONSTRUCTOR
    // Uses "speeches" to get the speech, and to keep it.
    //
    public DialogSampler(SpeechCache speeches) {
        this.speeches = speeches;
    }


    // GET ASYNC
    // Has "character" say "words" in their default mood, at their speed, tempo, pitch and volume.
    // "document" has the options of the script and of all the voices, or is null. Returns an MP3
    // file, or a WAV if the tempo or the pitch changes it. Throws if there is a mistake in the
    // settings or the words, or if the speech can't be generated.
    //
    public Task<byte[]> GetAsync(VoiceEntry character, string words,
                                 ScriptDocument document = null) {
        return GetAsync(Read(character, words, document));
    }


    // GET ASYNC
    // Returns the audio of "entry", a dialog of the script, as an MP3 file, or a WAV if the tempo
    // or the pitch changes it. Its delay and pause are left out, because they are about what comes
    // before and after it. Throws if it isn't a dialog, if there is a mistake in it or its
    // character, or if the speech can't be generated.
    //
    public async Task<byte[]> GetAsync(ScriptEntry entry) {
        if(entry.Speaker is null) {
            throw new TaskAgiException("It doesn't start with a character's name and a colon.");
        }
        byte[] audio = await GetAsync(Read(entry));
        // The entry may have been changed while it waited, and is then out of date already.
        entry.WasGenerated = true;
        return audio;
    }


    // IS GENERATED
    // Returns true if the speech for "entry" is kept as the entry is now, so that neither playing
    // it nor generating the script pays for it. A sound cue never has any.
    //
    public bool IsGenerated(ScriptEntry entry) {
        (string text, VoiceEntry speaker) = (entry.Text, entry.Speaker);
        if(!entry.IsDialog || speaker is null) return false;
        VoiceOptionsEntry voices = entry.Document.VoiceOptions;
        var shared = (entry.Document.Options.Tempo, voices.Tempo, voices.Pitch);
        // What it says about its headings changes when they do.
        if(DivisionCounter.HasReference(entry.Words)) text += "\n" + Expand(entry).Words;
        if(!read.TryGetValue(entry, out ReadEntry last) || last.Text != text ||
           last.Speaker != speaker || last.SpeakerText != speaker.Text ||
           last.Shared != shared) {
            last = new ReadEntry(text, speaker, speaker.Text, shared, ReadDialog(entry));
            read.AddOrUpdate(entry, last);
        }
        return last.Dialog is not null && speeches.Contains(last.Dialog);
    }


    // GET STATE
    // Returns whether "entry" has speech. A sound cue never has any.
    //
    public SpeechState GetState(ScriptEntry entry) {
        if(IsGenerated(entry)) return SpeechState.Generated;
        return entry.IsDialog && entry.WasGenerated ? SpeechState.OutOfDate : SpeechState.None;
    }


    // KEEP STATES
    // Remembers which entries of "document" are out of date, for when its file is opened again.
    // One with a mistake in it can't be remembered, because there is nothing to send for it.
    //
    public void KeepStates(ScriptDocument document) {
        foreach(ScriptEntry entry in document.Entries) {
            if(GetState(entry) == SpeechState.OutOfDate && ReadDialog(entry) is Dialog dialog) {
                speeches.MarkOutOfDate(dialog);
            }
        }
    }


    // RESTORE STATES
    // Sets WasGenerated for the entries of "document", which has just been opened, that have
    // speech or that KeepStates remembered.
    //
    public void RestoreStates(ScriptDocument document) {
        foreach(ScriptEntry entry in document.Entries) {
            entry.WasGenerated = ReadDialog(entry) is Dialog dialog &&
                                 (speeches.Contains(dialog) || speeches.IsOutOfDate(dialog));
        }
    }


    // GET ASYNC
    // Returns the audio of the only dialog in "result", at its tempo, pitch and volume. Throws if
    // "result" has mistakes instead, which would otherwise be paid for, or if the speech can't be
    // generated.
    //
    async Task<byte[]> GetAsync(CheckResult result) {
        if(result.Script is null) {
            throw new TaskAgiException(
                result.Problems.First(problem => problem.Severity == Severity.Error).Message);
        }
        Dialog dialog = result.Script.Dialogs.Single();
        byte[] speech = await speeches.GetAsync(dialog);
        var audio = new Mp3Joiner();
        try {
            if(dialog.Tempo != 1 || dialog.Pitch != 0) {
                // An MP3 has to be decoded for this, which the GUI shouldn't wait for.
                return await Task.Run(() => SoundSampler.LoadToPlay(
                    speech, dialog.Tempo, dialog.Pitch, dialog.Volume));
            }
            audio.Add(speech, dialog.Volume);
        } catch(InvalidDataException ex) {
            throw new TaskAgiException(ex.Message, ex);
        }
        return audio.ToArray();
    }


    // READ CONTENTS
    // Returns everything that can be heard in what GetAsync gives for "entry", as something to
    // compare, or null if that would throw because of a mistake.
    //
    public static object ReadContents(ScriptEntry entry) {
        return ReadDialog(entry) is Dialog dialog ? ReadContents(dialog) : null;
    }


    // READ CONTENTS
    // Does the same for "character" saying "words", with "document" as for GetAsync.
    //
    public static object ReadContents(VoiceEntry character, string words,
                                      ScriptDocument document = null) {
        Script script = Read(character, words, document).Script;
        return script is null ? null : ReadContents(script.Dialogs.Single());
    }


    // READ CONTENTS
    // Returns everything about "dialog" that can be heard, apart from its delay and pause, as
    // something to compare.
    //
    internal static object ReadContents(Dialog dialog) {
        return (dialog.RequestText, dialog.Character.Voice, dialog.Speed,
                dialog.Character.Language, dialog.Tempo, dialog.Pitch, dialog.Volume);
    }


    // READ DIALOG
    // Returns "entry" as it would be generated, without its delay and pause, or null if it isn't a
    // dialog or there is a mistake in it or its character.
    //
    public static Dialog ReadDialog(ScriptEntry entry) {
        if(!entry.IsDialog || entry.Speaker is null) return null;
        return Read(entry).Script?.Dialogs.Single();
    }


    // READ
    // Reads "entry", which has a speaker, as a script of its own. Returns that script, with one
    // dialog, or the mistakes in it.
    //
    static CheckResult Read(ScriptEntry entry) {
        (string said, string mistake) = Expand(entry);
        if(mistake is not null) {
            return new CheckResult(null, [new Problem(
                Severity.Error, 1, char.ToUpperInvariant(mistake[0]) + mistake[1..])]);
        }
        // Line breaks make no difference to what is sent.
        string words = string.Join(' ', said.ReplaceLineEndings("\n").Split(
            '\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        return Read(entry.Speaker, entry.Document, document => new ScriptEntry(document, "") {
            Speaker      = document.Voices[0],
            Mood         = entry.Mood,
            Speed        = entry.Speed,
            Tempo        = entry.Tempo,
            Pitch        = entry.Pitch,
            Volume       = entry.Volume,
            Unrecognized = entry.Unrecognized,
            Words        = words,
        });
    }


    // EXPAND
    // Returns the words of "entry" with the numbers and titles of the headings that it refers to,
    // which the script that Read makes doesn't have, and the first mistake in those, or null.
    //
    static (string Words, string Mistake) Expand(ScriptEntry entry) {
        if(!DivisionCounter.HasReference(entry.Words)) return (entry.Words, null);
        string mistake = null;
        string words = entry.Document.CountDivisions(entry).Expand(
            entry.Words, (_, message) => mistake ??= message);
        return (words, mistake);
    }


    // READ
    // Reads a script in which "character" says "words". "source" has the options, as for GetAsync.
    // Returns it, or the mistakes in it.
    //
    static CheckResult Read(VoiceEntry character, string words, ScriptDocument source) {
        string line = string.Join(' ', (words ?? "").Split(
            (char[])null, StringSplitOptions.RemoveEmptyEntries));
        return Read(character, source,
                    document => new ScriptEntry(document, $"{Name}: {line}"));
    }


    // READ
    // Reads a script with only "character" in it, and the entry that "createEntry" returns for
    // its document. "source" has the options of the script and of all the voices, or is null. One
    // with a mistake is left out, as that isn't the dialog's. Returns the script, or the mistakes
    // in it.
    //
    static CheckResult Read(VoiceEntry                        character,
                            ScriptDocument                    source,
                            Func<ScriptDocument, ScriptEntry> createEntry) {
        // The character's own name doesn't matter here, so a mistake in it shouldn't either.
        var document = new ScriptDocument { Title = "Sample" };
        if(source is not null) {
            ScriptDocumentFile.CopyGood(source.Options, document.Options);
            ScriptDocumentFile.CopyGood(source.VoiceOptions, document.VoiceOptions);
        }
        document.Voices.Add(new VoiceEntry { Text = character.Text, Name = Name });
        document.Entries.Add(createEntry(document));
        return ScriptParser.Parse(ScriptDocumentFile.Write(document));
    }
}
