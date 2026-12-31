// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Lets a writer hear one dialog before the whole script is turned into audio: one from the
// script, or a sample of how a character sounds.

using System;
using System.Collections.Generic;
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

    // How long the silence is between a word and the same word again.
    const double RepeatSeconds = 1;

    readonly SpeechCache speeches;

    // What ReadAgain last read each entry as, and the texts that it was read from. Everything
    // that is sent is in those, but a tempo or a pitch that can't be used is a mistake too, so
    // Shared has the ones of the script and of all the voices. The GUI asks about every entry after
    // each letter that is typed, and reading all of a long script again each time would be slow.
    readonly ConditionalWeakTable<ScriptEntry, ReadEntry> read = new();

    // Said is its words with the pronunciations that Pronouncer has, so that a change to those only
    // reads the dialogs that it makes a difference to.
    record ReadEntry(string Text, VoiceEntry Speaker, string SpeakerText,
                     (string, string, string) Shared, Pronouncer Pronouncer, string Said,
                     Dialog Dialog);

    public DialogSampler(SpeechCache speeches) {
        this.speeches = speeches;
    }


    // GET ASYNC
    // Has the character speak in their default mood, at their speed, tempo, pitch, pan,
    // effect and volume. "document" has the options of the script and of all the voices, or is
    // null. Returns an MP3 file, or a WAV if anything but the volume changes it. Throws if there
    // is a mistake in the settings or the words, or if the speech can't be generated.
    //
    public Task<byte[]> GetAsync(VoiceEntry character, string words,
                                 ScriptDocument document = null) {
        return GetAsync(Read(character, words, document));
    }


    // GET ASYNC
    // Returns the audio of a dialog as an MP3 file, or a WAV if anything but the volume changes
    // it. Its delay and pause are left out, because they are about what comes before and after it.
    // Throws if it isn't a dialog, if there is a mistake in it or its character, or if the speech
    // can't be generated.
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


    // SPLIT
    // Divides the entry as ScriptDocument.Split does, and returns the same. If it is a dialog that
    // has speech, that is divided too, at the pauses there, so that nothing has to be generated
    // again. Only the take that it uses is, and none is deleted. "problem" is why the speech
    // couldn't be divided, or null if it was or there was none.
    //
    public IReadOnlyList<(TextEntry Entry, int Start, int Added)> Split(ScriptEntry entry,
                                                                        out string  problem) {
        problem = null;
        // The blank line that is being typed makes no difference to what this says.
        Dialog whole = ReadDialog(entry);
        Func<byte[]> find = whole is null ? null : speeches.Find(whole);
        var pieces = entry.Document.Split(entry);
        if(find is null) return pieces;

        List<ScriptEntry> parts = pieces.Select(piece => (ScriptEntry)piece.Entry)
            .Where(part => part.IsDialog && part.Content.Trim() != "").ToList();
        List<Dialog> dialogs = parts.Select(ReadDialog).ToList();
        if(parts.Count < 2 || dialogs.Contains(null)) return pieces;
        IReadOnlyList<byte[]> speech;
        try {
            speech = SpeechDivider.Divide(find(), whole, dialogs, out problem);
        } catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException ||
                                   ex is InvalidDataException) {
            problem = "the speech can't be read";
            return pieces;
        }
        if(speech is null) return pieces;

        List<int?> takes = dialogs.Zip(speech, speeches.AddTake).ToList();
        if(takes.Contains(null)) {
            problem = "there are too many takes of one of them";
            return pieces;
        }
        for(int i = 0; i < parts.Count; i++) {
            parts[i].Take = takes[i] == 1 ? "" : $"{takes[i]}";
            parts[i].WasGenerated = true;
        }
        return pieces;
    }


    // GET REPEATING ASYNC
    // Has the character that FindSpeaker returns say how the pronunciation is said, for a player to
    // repeat until it is stopped. Returns a WAV with a silence after it. Throws as GetAsync does.
    //
    public async Task<byte[]> GetRepeatingAsync(PronunciationEntry entry,
                                                ScriptDocument     document) {
        Dialog dialog = FindDialog(Read(entry, document));
        byte[] speech = await speeches.GetAsync(dialog);
        try {
            return await Task.Run(() => SoundSampler.AddSilence(SoundSampler.LoadToPlay(
                speech, dialog.Tempo, dialog.Pitch, dialog.Volume), RepeatSeconds));
        } catch(InvalidDataException ex) {
            throw new TaskAgiException(ex.Message, ex);
        }
    }


    // IS GENERATED
    // Returns true if the speech is kept as the entry is now, so that neither playing it nor
    // generating the script pays for it. A sound cue never has any.
    //
    public bool IsGenerated(ScriptEntry entry) {
        return ReadAgain(entry) is Dialog dialog && speeches.Contains(dialog);
    }


    // FIND MINUTES
    // Returns about how many minutes of the TaskAGI plan playing the entry uses now, which is 0 if
    // its speech is kept, or null if it isn't a dialog or has a mistake in it.
    //
    public double? FindMinutes(ScriptEntry entry) => FindMinutes(ReadAgain(entry));


    // FIND MINUTES
    // Does the same for a character saying words, with "document" as for GetAsync.
    //
    public double? FindMinutes(VoiceEntry character, string words, ScriptDocument document) {
        return FindMinutes(Read(character, words, document).Script?.Dialogs.Single());
    }


    // FIND MINUTES
    // Does the same for what GetRepeatingAsync plays.
    //
    public double? FindMinutes(PronunciationEntry entry, ScriptDocument document) {
        return FindMinutes(Read(entry, document).Script?.Dialogs.Single());
    }

    // FIND MISSING
    // Returns how many of the dialogs have to be generated, and about how many minutes that uses.
    // The same words said in the same way only count once, as they are only paid for once.
    //
    public (int Count, double Minutes) FindMissing(IEnumerable<ScriptEntry> entries) {
        IReadOnlyList<Dialog> missing = speeches.LookQuickly(() => speeches.FindMissing(
            entries.Select(ReadAgain).Where(dialog => dialog is not null).ToList()));
        return (missing.Count,
                UsageMeter.EstimateMinutes(missing.Sum(dialog => dialog.RequestLength)));
    }

    double? FindMinutes(Dialog dialog) {
        return dialog is null ? null
            : speeches.Contains(dialog) ? 0 : UsageMeter.EstimateMinutes(dialog.RequestLength);
    }


    // READ SAID
    // Returns what tells what the entry says, and how, from anything else, whichever take it uses.
    // This is null if it isn't a dialog or has a mistake in it.
    //
    public string ReadSaid(ScriptEntry entry) {
        return ReadAgain(entry) is Dialog dialog ? FirstName(dialog) : null;
    }

    // All the takes of a dialog have the same first one.
    static string FirstName(Dialog dialog) => SpeechCache.FileName(dialog with { Take = 1 });


    // READ AGAIN
    // Returns what ReadDialog does, but only reads the entry if something has changed.
    //
    Dialog ReadAgain(ScriptEntry entry) {
        (string text, VoiceEntry speaker) = (entry.Text, entry.Speaker);
        if(!entry.IsDialog || speaker is null) return null;
        VoiceOptionsEntry voices = entry.Document.VoiceOptions;
        var shared = (entry.Document.Options.Tempo, voices.Tempo, voices.Pitch);
        // What it says about its headings changes when they do.
        if(DivisionCounter.HasReference(entry.Words)) text += "\n" + Expand(entry).Words;
        Pronouncer pronouncer = entry.Document.Pronouncer;
        bool isSame = read.TryGetValue(entry, out ReadEntry last) && last.Text == text &&
                      last.Speaker == speaker && last.SpeakerText == speaker.Text &&
                      last.Shared == shared;
        if(!isSame || last.Pronouncer != pronouncer) {
            string said = Pronounce(Expand(entry).Words, entry.Document, entry.SpokenLanguage);
            last = isSame && last.Said == said
                ? last with { Pronouncer = pronouncer }
                : new ReadEntry(text, speaker, speaker.Text, shared, pronouncer, said,
                                ReadDialog(entry));
            read.AddOrUpdate(entry, last);
        }
        return last.Dialog;
    }


    // FIND TAKES
    // Returns the numbers of the takes that have speech for the entry as it is now, in order. There
    // are none if it isn't a dialog or has a mistake in it.
    //
    public IReadOnlyList<int> FindTakes(ScriptEntry entry) {
        return ReadDialog(entry) is Dialog dialog ? speeches.FindTakes(dialog) : [];
    }


    // DELETE TAKE
    // Deletes the speech for the take that the entry uses, and gives each later one the number
    // before. The dialogs of its document that share its takes go on using the same ones, under
    // their new numbers. Those that used the one that is deleted get the next, or the last if there
    // is none. Returns what undoes that for the speech, but not for the script. Throws if the entry
    // has a mistake in it or if the speech can't be deleted, and then nothing has changed.
    //
    public HistoryEffect DeleteTake(ScriptEntry entry) {
        Dialog dialog = FindDialog(Read(entry));
        List<(ScriptEntry Entry, int Take)> users = FindUsers(entry.Document, dialog);
        byte[] deleted = speeches.DeleteTake(dialog);

        IReadOnlyList<int> left = speeches.FindTakes(dialog);
        int next = left.FirstOrDefault(take => take >= dialog.Take, left.LastOrDefault(1));
        foreach((ScriptEntry user, int used) in users) {
            int take = used > dialog.Take ? used - 1 : used == dialog.Take ? next : used;
            if(take != used) user.Take = take == 1 ? "" : $"{take}";
            // It isn't out of date, as nothing in it has changed.
            if(!left.Contains(take)) user.WasGenerated = false;
        }
        return new HistoryEffect(entry, () => deleted = speeches.DeleteTake(dialog),
                                 () => speeches.RestoreTake(dialog, deleted));
    }


    // FIND ALL TAKES
    // Finds them for the dialogs as they are now.
    //
    public ScriptTakes FindAllTakes(ScriptDocument document) {
        return new ScriptTakes(document.Entries.Where(entry => entry.IsDialog)
                                       .Select(entry => (entry, ReadAgain(entry))), speeches);
    }


    // CLOSE GAPS
    // Returns what FindTakes does, but first gives the takes the numbers from 1 on, if any before
    // them have none. The dialogs of the entry's document go on using the same ones. If the speech
    // can't be moved now, the gaps stay.
    //
    public IReadOnlyList<int> CloseGaps(ScriptEntry entry) {
        IReadOnlyList<int> takes = FindTakes(entry);
        if(takes.Count == 0 || takes[^1] == takes.Count) return takes;
        Dialog dialog = ReadDialog(entry);
        List<(ScriptEntry Entry, int Take)> users = FindUsers(entry.Document, dialog);
        try {
            speeches.CloseGaps(dialog, takes);
        } catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException) {
            return takes;
        }
        for(int i = 0; i < takes.Count; i++) {
            foreach((ScriptEntry user, int used) in users) {
                if(used == takes[i] && used != i + 1) user.Take = i == 0 ? "" : $"{i + 1}";
            }
        }
        return Enumerable.Range(1, takes.Count).ToList();
    }


    // FIND USERS
    // Returns the dialogs that share the takes of "dialog", and which each uses.
    //
    static List<(ScriptEntry Entry, int Take)> FindUsers(ScriptDocument document, Dialog dialog) {
        string name = FirstName(dialog);
        return document.Entries
            .Select(user => (Entry: user, Dialog: ReadDialog(user)))
            .Where(user => user.Dialog is not null && FirstName(user.Dialog) == name)
            .Select(user => (user.Entry, user.Dialog.Take)).ToList();
    }


    // GET STATE
    // A sound cue never has any speech.
    //
    public SpeechState GetState(ScriptEntry entry) {
        if(IsGenerated(entry)) return SpeechState.Generated;
        return entry.IsDialog && entry.WasGenerated ? SpeechState.OutOfDate : SpeechState.None;
    }


    // KEEP STATES
    // Remembers which entries are out of date, for when the document's file is opened again. One
    // with a mistake in it can't be remembered, because there is nothing to send for it.
    //
    public void KeepStates(ScriptDocument document) {
        foreach(ScriptEntry entry in document.Entries) {
            if(GetState(entry) == SpeechState.OutOfDate && ReadDialog(entry) is Dialog dialog) {
                speeches.MarkOutOfDate(dialog);
            }
        }
    }


    // RESTORE STATES
    // Sets WasGenerated for the entries of a document that has just been opened, if they have
    // speech or KeepStates remembered them.
    //
    public void RestoreStates(ScriptDocument document) {
        foreach(ScriptEntry entry in document.Entries) {
            entry.WasGenerated = ReadDialog(entry) is Dialog dialog &&
                                 (speeches.Contains(dialog) || speeches.IsOutOfDate(dialog));
        }
    }


    // GET ASYNC
    // Returns the audio of the only dialog in "result", at its tempo, pitch, pan and volume, and
    // with its effect. Throws if there are mistakes instead, which would otherwise be paid for, or
    // if the speech can't be generated.
    //
    async Task<byte[]> GetAsync(CheckResult result) {
        Dialog dialog = FindDialog(result);
        byte[] speech = await speeches.GetAsync(dialog);
        var audio = new Mp3Joiner();
        try {
            if(dialog.Tempo != 1 || dialog.Pitch != 0 || dialog.Pan != 0 ||
               dialog.Effect is not null) {
                // An MP3 has to be decoded for this, which the GUI shouldn't wait for.
                return await Task.Run(() => SoundSampler.LoadToPlay(
                    speech, dialog.Tempo, dialog.Pitch, dialog.Volume, dialog.Pan,
                    dialog.Effect));
            }
            audio.Add(speech, dialog.Volume);
        } catch(InvalidDataException ex) {
            throw new TaskAgiException(ex.Message, ex);
        }
        return audio.ToArray();
    }


    // FIND DIALOG
    // Throws if there are mistakes instead of a dialog.
    //
    static Dialog FindDialog(CheckResult result) {
        if(result.Script is null) {
            throw new TaskAgiException(
                result.Problems.First(problem => problem.Severity == Severity.Error).Message);
        }
        return result.Script.Dialogs.Single();
    }


    // READ CONTENTS
    // Returns everything that can be heard in what GetAsync gives for the entry, as something to
    // compare, or null if that would throw because of a mistake.
    //
    public static object ReadContents(ScriptEntry entry) {
        return ReadDialog(entry) is Dialog dialog ? ReadContents(dialog) : null;
    }


    // READ CONTENTS
    // Does the same for a character saying words, with "document" as for GetAsync.
    //
    public static object ReadContents(VoiceEntry character, string words,
                                      ScriptDocument document = null) {
        Script script = Read(character, words, document).Script;
        return script is null ? null : ReadContents(script.Dialogs.Single());
    }


    // READ CONTENTS
    // Does the same for what GetRepeatingAsync gives. "problem" is what is wrong if this is null,
    // or else null.
    //
    public static object ReadContents(PronunciationEntry entry, ScriptDocument document,
                                      out string problem) {
        CheckResult result = Read(entry, document);
        problem = result.Problems.FirstOrDefault(p => p.Severity == Severity.Error)?.Message;
        if(result.Script is null) return null;
        return ReadContents(result.Script.Dialogs.Single() with { Pan = 0, Effect = null });
    }


    // READ CONTENTS
    // Returns everything that can be heard, apart from the delay and pause, as something to
    // compare.
    //
    internal static object ReadContents(Dialog dialog) {
        return (dialog.RequestText, dialog.Character.Voice, dialog.Speed,
                dialog.Language, dialog.Take, dialog.Tempo, dialog.Pitch, dialog.Pan,
                dialog.Effect, dialog.Volume);
    }


    // READ DIALOG
    // Returns the entry as it would be generated, without its delay and pause, or null if it isn't
    // a dialog or there is a mistake in it or its character.
    //
    public static Dialog ReadDialog(ScriptEntry entry) {
        if(!entry.IsDialog || entry.Speaker is null) return null;
        return Read(entry).Script?.Dialogs.Single();
    }


    // READ
    // Reads an entry that has a speaker as a script of its own. Returns that script, with one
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
            Pan          = entry.Pan,
            Effect       = entry.Effect,
            Volume       = entry.Volume,
            Language     = entry.Language,
            Take         = entry.Take,
            Unrecognized = entry.Unrecognized,
            Words        = Pronounce(words, entry.Document, entry.SpokenLanguage),
        });
    }


    // PRONOUNCE
    // Returns the words, which are said in "language", as the pronunciations of the document have
    // them, which the script that Read makes doesn't have. The document can be null.
    //
    static string Pronounce(string words, ScriptDocument document, string language) {
        return document is null ? words : document.Pronouncer.Apply(words, language);
    }


    // FIND PRONUNCIATIONS
    // Returns the pronunciations that change what the entry says. There are none if it isn't a
    // dialog.
    //
    public static IEnumerable<PronunciationEntry> FindPronunciations(ScriptEntry entry) {
        if(!entry.IsDialog || entry.Speaker is null) return [];
        return entry.Document.Pronouncer.Find(Expand(entry).Words, entry.SpokenLanguage)
                    .Select(word => word.Pronunciation.Entry).Distinct();
    }


    // EXPAND
    // Returns the words with the numbers and titles of the headings that they refer to, which the
    // script that Read makes doesn't have, and the first mistake in those, or null.
    //
    static (string Words, string Mistake) Expand(ScriptEntry entry) {
        if(!DivisionCounter.HasReference(entry.Words)) return (entry.Words, null);
        string mistake = null;
        string words = entry.Document.CountDivisions(entry).Expand(
            entry.Words, (_, message) => mistake ??= message);
        return (words, mistake);
    }


    // FIND SPEAKER
    // Returns who to try a pronunciation with: a copy of the character of the first dialog that
    // uses it, in the language of that dialog. If none does, it is the first character that it is
    // for, or else the first one, in its language. Returns null if there are no characters.
    //
    public static VoiceEntry FindSpeaker(PronunciationEntry entry, ScriptDocument document) {
        ScriptEntry user = document.Entries.FirstOrDefault(
            dialog => FindPronunciations(dialog).Contains(entry));
        string language = entry.Language.Trim();
        VoiceEntry speaker = user?.Speaker ??
            document.Voices.FirstOrDefault(voice => language == "" || language.Equals(
                voice.Language.Trim(), StringComparison.OrdinalIgnoreCase)) ??
            document.Voices.FirstOrDefault();
        if(speaker is null) return null;
        return new VoiceEntry {
            Text     = speaker.Text,
            Language = user?.SpokenLanguage ?? (language == "" ? speaker.Language : language),
        };
    }


    // READ
    // Reads a script that says the pronunciation, as GetRepeatingAsync does. Returns it, or the
    // mistakes in it.
    //
    static CheckResult Read(PronunciationEntry entry, ScriptDocument document) {
        VoiceEntry speaker = FindSpeaker(entry, document);
        string mistake = Pronouncer.DescribeMistake(entry.Pronunciation) ??
                         (speaker is null ? "there is no character to say it." : null);
        if(mistake is not null) {
            return new CheckResult(null, [new Problem(
                Severity.Error, 1, char.ToUpperInvariant(mistake[0]) + mistake[1..])]);
        }
        return ReadSaid(speaker, entry.Replacement.Trim(), document);
    }


    // READ
    // Reads a script in which the character says the words. "source" has the options, as for
    // GetAsync. Returns it, or the mistakes in it.
    //
    static CheckResult Read(VoiceEntry character, string words, ScriptDocument source) {
        string line = string.Join(' ', (words ?? "").Split(
            (char[])null, StringSplitOptions.RemoveEmptyEntries));
        return ReadSaid(character, Pronounce(line, source, character.Language), source);
    }


    // READ SAID
    // Does the same for "line", which has no line breaks, without changing how any of it is said.
    //
    static CheckResult ReadSaid(VoiceEntry character, string line, ScriptDocument source) {
        return Read(character, source,
                    document => new ScriptEntry(document, $"{Name}: {line}"));
    }


    // READ
    // Reads a script with only the character in it, and the entry that "createEntry" returns for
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
