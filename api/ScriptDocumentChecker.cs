// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Finds mistakes in a ScriptDocument while it is being edited. ScriptParser has the last word on
// whether a file can be turned into audio. This is for what is easy to get wrong in the GUI.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;


// DOCUMENT PROBLEM
// A mistake in a document. Item is the entry, of any section, that it is in, or the
// document itself for the title. BlocksSaving is true if the file would be read back as
// something else, so that saving it would lose work.
//
public record DocumentProblem(Editable Item, string Message, bool BlocksSaving);


// READINESS
// Whether an entry is ready to be turned into audio. Ready is only for cues and pauses. A dialog
// without mistakes is Unknown, because it depends on its speech, which DialogSampler knows about,
// and so is a heading, as it has no audio.
//
public enum Readiness {
    Unknown,
    Ready,
    Mistake,
}


// SCRIPT DOCUMENT CHECKER
// Checks the values that the user can type.
//
public class ScriptDocumentChecker {
    readonly List<DocumentProblem> problems = new();

    // The headings so far.
    DivisionCounter divisions;

    // What the next messages are about, and how they start.
    Editable item;
    string label;


    // CHECK
    // Returns the mistakes, in order. Paths are relative to "folder", where the script is; if that
    // is null, because it hasn't been saved yet, relative paths aren't checked. "files" is what is
    // known about the files of sounds, or null to look at them all.
    //
    public static IReadOnlyList<DocumentProblem> Check(ScriptDocument document, string folder,
                                                       FileStates files = null) {
        var checker = new ScriptDocumentChecker {
            divisions = new DivisionCounter(document.Title),
            IsUsed    = document.IsUsed,
        };
        checker.CheckTitle(document);
        OptionsEntry[] options = [document.Options, document.VoiceOptions, document.SoundOptions];
        foreach(OptionsEntry other in document.OptionsList.Concat(document.VoiceOptionsList)
                                              .Concat(document.SoundOptionsList)
                                              .Where(entry => !options.Contains(entry))) {
            // These are comments that stand alone, unless one has been uncommented.
            if(checker.CheckComments(other, "Options") || other.Text.Trim() == "") continue;
            checker.Report("there can only be one line of them. Comment this out again, or " +
                           "delete it.", blocksSaving: true);
        }
        checker.CheckOptions(document.Options, "Script options");
        checker.CheckMetadata(document, folder);
        checker.CheckOptions(document.VoiceOptions, "Options of all the voices");
        checker.CheckOptions(document.SoundOptions, "Options of all the sounds");
        checker.CheckVoices(document);
        files ??= new FileStates();
        checker.CheckSounds(document, folder, files);
        checker.CheckPronunciations(document);
        for(int i = 0; i < document.Entries.Count; i++) {
            checker.CheckEntry(document.Entries[i], i + 1, document, folder, files);
        }
        return checker.problems;
    }


    // GET READINESS
    // Returns whether the entry is ready to be turned into audio. "problems" is what Check returned
    // for the document, and "folder" and "files" are as for Check. A mistake in a character or
    // sound counts for every entry that uses it. A cue that stops a sound or waits for it is the
    // same as the one that started it, so that they can be seen to belong together.
    //
    public static Readiness GetReadiness(TextEntry                      entry,
                                         ScriptDocument                 document,
                                         IReadOnlyList<DocumentProblem> problems,
                                         string                         folder,
                                         FileStates                     files = null) {
        if(HasMistake(entry)) return Readiness.Mistake;
        if(entry is not ScriptEntry used) return Readiness.Unknown;
        if(used.Cue is not SoundCue cue) {
            return HasMistake(used.Speaker) ? Readiness.Mistake : Readiness.Unknown;
        }
        if(cue.IsPause) return Readiness.Ready;
        if(cue.Stop || cue.Wait || !cue.IsInline && document.FindInline(cue.Sound) is not null) {
            ScriptEntry start = FindStart(used, document);
            if(start is not null) return GetReadiness(start, document, problems, folder, files);
        }
        if(HasMistake(cue.Sound)) return Readiness.Mistake;
        string path = cue.Sound.Path.Trim();
        if(!SoundSampler.IsFile(path)) return Readiness.Ready;
        bool isThere = path != "" && (folder is not null || Path.IsPathRooted(path)) &&
                       (files ?? new FileStates()).Exists(Path.Combine(folder ?? "", path));
        return isThere ? Readiness.Ready : Readiness.Unknown;

        bool HasMistake(Editable item) {
            return item is not null && problems.Any(problem => problem.Item == item);
        }
    }


    // FIND START
    // Returns the entry that starts the sound that a cue stops or waits for, or null if there is
    // none.
    //
    internal static ScriptEntry FindStart(ScriptEntry entry, ScriptDocument document) {
        return document.Entries.TakeWhile(e => e != entry).LastOrDefault(
            e => e.Cue is { PlaysSound: true } earlier && earlier.Sound == entry.Cue.Sound);
    }

    void CheckTitle(ScriptDocument document) {
        (item, label) = (document, "Title");
        if(ScriptParser.CleanTitle(document.Title) == "") Report("it is missing.");
        if(ScriptParser.IsAnyHeading(document.Title.Trim())) {
            Report("it can't be the name of a section.", blocksSaving: true);
        }
    }


    // The cues of the script so far whose sounds can still be playing under it, for those that are
    // in cues, and those that were, but have been stopped or waited for.
    readonly Dictionary<SoundEntry, SoundCue> playing = new();
    readonly HashSet<SoundEntry> ended = new();

    // The names of all the sounds so far.
    readonly HashSet<string> soundNames = new(StringComparer.OrdinalIgnoreCase);


    // Whether the script uses an entry, which is looked up in the document that is being checked.
    Func<TextEntry, bool> IsUsed = _ => false;


    // CHECK COMMENTS
    // Makes the messages about the comments start with "name", or with "Comment" if the entry is
    // only a comment. Returns whether it is, as it then has nothing else to check.
    //
    bool CheckComments(TextEntry entry, string name) {
        (item, label) = (entry, entry.IsComment ? "Comment" : name);
        if(entry.AttachedComments.Count == 0) return false;
        string[] lines = entry.Text.Split('\n');
        List<CommentSpan> spans = ScriptComments.Find(lines, 0, isEntry: true);
        foreach(CommentProblem problem in ScriptComments.FindProblems(spans)) {
            Report(Lower(problem.Message));
        }
        if(entry.IsComment && entry is VoiceEntry or SoundEntry && IsUsed(entry)) {
            Report("the script uses it, so it can't be a comment.", blocksSaving: true);
        }
        return entry.IsComment;

        static string Lower(string message) => char.ToLowerInvariant(message[0]) + message[1..];
    }


    // CHECK OPTIONS
    // "name" is what to call the options, which are for the whole script or for a section.
    //
    void CheckOptions(OptionsEntry options, string name) {
        if(CheckComments(options, name)) return;
        (item, label) = (options, name);
        CheckNumber("tempo", options.Tempo, ScriptParser.MinTempo, ScriptParser.MaxTempo);
        if(options is SectionOptionsEntry section) {
            CheckNumber("pitch", section.Pitch, ScriptParser.MinPitch, ScriptParser.MaxPitch);
        }
        CheckNumber("volume", options.Volume, 0, ScriptParser.MaxVolume);
        CheckUnrecognized(options.Unrecognized);
    }

    void CheckVoices(ScriptDocument document) {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(VoiceEntry voice in document.Voices) {
            // An empty line isn't saved, so it only matters if the script needs it.
            if(voice.Text.Trim() == "" && !document.IsUsed(voice)) continue;
            if(CheckComments(voice, $"Voice '{voice.Name}'")) continue;
            (item, label) = (voice, $"Voice '{voice.Name}'");
            CheckName(voice.Name, ":[]{}", names);
            if(ScriptParser.StartsLikeDivision(voice.Name)) {
                Report($"it {ScriptParser.NameOfDivision}", blocksSaving: document.IsUsed(voice));
            }
            CheckCharacters("voice", voice.Voice, ";[]");
            if(voice.Voice.Trim() == "") Report("no voice is chosen.");
            if(voice.Voice.Contains('=')) {
                Report("the voice can't contain '='. Use the other boxes for its options.");
            }
            CheckNumber("speed", voice.Speed, 0.5, 1.5);
            CheckNumber("tempo", voice.Tempo, ScriptParser.MinTempo, ScriptParser.MaxTempo);
            CheckNumber("pitch", voice.Pitch, ScriptParser.MinPitch, ScriptParser.MaxPitch);
            CheckNumber("pan", voice.Pan, ScriptParser.MinPan, ScriptParser.MaxPan);
            CheckEffect(voice.Effect);
            CheckNumber("volume", voice.Volume, 0, ScriptParser.MaxVolume);
            CheckLanguage(voice.Language);
            if(voice.Mood.AsSpan().IndexOfAny(";[]{}=") >= 0) {
                Report("only a mood can go in the default mood, without brackets, semicolons or " +
                       "'='.");
            }
            if(ScriptParser.IsMark(voice.Mood)) Report(ScriptParser.DefaultMark);
            if(!voice.TakesMoods && voice.Mood.Trim() != "" &&
               !ScriptParser.IsNoMood(voice.Mood)) {
                Report($"the voice is a clone, so it can't have a default mood. " +
                       ScriptParser.CloneMoodReason);
            }
            CheckUnrecognized(voice.Unrecognized);
        }
    }

    void CheckSounds(ScriptDocument document, string folder, FileStates files) {
        foreach(SoundEntry sound in document.Sounds) {
            if(sound.Text.Trim() == "" && !document.IsUsed(sound)) continue;
            if(CheckComments(sound, $"Sound '{sound.Name}'")) continue;
            (item, label) = (sound, $"Sound '{sound.Name}'");
            CheckSoundName(sound, document);
            // What is wrong with a recipe is reported below.
            if(SoundSampler.IsFile(sound.Path)) CheckCharacters("path", sound.Path, ";");
            CheckNumber("tempo", sound.Tempo, ScriptParser.MinTempo, ScriptParser.MaxTempo);
            CheckProduct(ScriptParser.SoundTempos,
                         document.Options.Tempo, document.SoundOptions.Tempo, sound.Tempo);
            CheckNumber("pitch", sound.Pitch, ScriptParser.MinPitch, ScriptParser.MaxPitch);
            CheckNumber("pan", sound.Pan, ScriptParser.MinPan, ScriptParser.MaxPan);
            CheckEffect(sound.Effect);
            CheckSum(ScriptParser.SoundPitches, document.SoundOptions.Pitch, sound.Pitch);
            CheckNumber("volume", sound.Volume, 0, ScriptParser.MaxVolume);
            CheckNumber("trim-start", sound.TrimStart, 0, double.MaxValue);
            CheckNumber("trim-end", sound.TrimEnd, 0, double.MaxValue);
            CheckUnrecognized(sound.Unrecognized);

            string path = sound.Path.Trim();
            if(SynthRecipe.IsRecipe(path) &&
               SynthRecipe.TryParse(path, out string mistake) is null) {
                Report(char.ToLowerInvariant(mistake[0]) + mistake[1..]);
            }
            if(!SoundSampler.IsFile(path)) continue;
            bool canCheck = Path.IsPathRooted(path) || folder is not null;
            if(path == "") {
                Report("no file is chosen.");
            } else if(canCheck && !files.Exists(Path.Combine(folder ?? "", path))) {
                Report($"there is no file '{path}'.");
            }
        }
    }

    void CheckSoundName(SoundEntry sound, ScriptDocument document) {
        CheckName(sound.Name, ":;[]{}", soundNames);
        if(ScriptParser.IsPause(sound.Name.Trim())) {
            // Its cues would be read back as pauses.
            Report("a name that starts with 'pause' is for pauses.",
                   blocksSaving: document.IsUsed(sound));
        }
    }


    // DESCRIBE NAME MISTAKE
    // Returns why a sound that is in a cue can't have this name, as a sentence, or null if it can.
    //
    public static string DescribeNameMistake(ScriptDocument document, SoundEntry sound,
                                             string name) {
        var checker = new ScriptDocumentChecker { item = document, label = "" };
        checker.soundNames.UnionWith(document.Sounds.Concat(document.InlineSounds)
                                             .Where(other => other != sound)
                                             .Select(other => other.Name.Trim()));
        if(checker.soundNames.Contains(name.Trim())) {
            return "There is already a sound with this name.";
        }
        checker.CheckSoundName(new SoundEntry { Name = name }, document);
        string mistake = checker.problems.FirstOrDefault()?.Message[": ".Length..];
        return mistake is null ? null : char.ToUpperInvariant(mistake[0]) + mistake[1..];
    }

    void CheckMetadata(ScriptDocument document, string folder) {
        var given = new HashSet<string>();
        foreach(MetadataEntry entry in document.Metadata) {
            string field = BookMetadata.FindField(entry.Field);
            if(CheckComments(entry, field ?? "Metadata") || entry.Content.Trim() == "") continue;
            if(BookMetadata.DescribeMistake(entry.Field, entry.Value, folder) is string mistake) {
                Report(mistake);
            } else if(!given.Add(field)) {
                Report("it is given already.");
            }
        }
    }

    void CheckPronunciations(ScriptDocument document) {
        var keys = new HashSet<object>();
        foreach(PronunciationEntry entry in document.Pronunciations) {
            if(entry.Text.Trim() == "") continue;
            if(CheckComments(entry, $"Pronunciation of '{entry.Word}'")) continue;
            (item, label) = (entry, $"Pronunciation of '{entry.Word}'");
            CheckStart(entry.Word);
            CheckUnrecognized(entry.Unrecognized);
            Pronunciation line = entry.Pronunciation;
            if(Pronouncer.DescribeMistake(line) is string mistake) {
                // Any of these would be read back as something else.
                bool isSplit = line.Word.Contains(':') || line.Replacement.Contains(';') ||
                               line.Language.Contains(';');
                Report(mistake, blocksSaving: isSplit);
            } else if(entry.Unrecognized.Trim() == "" && !keys.Add(Pronouncer.KeyOf(line))) {
                Report("it is listed already.");
            }
        }
    }


    // CHECK PRODUCT
    // Checks what the tempos multiply to, leaving out those that are empty or have a mistake of
    // their own. "whose" says whose they are.
    //
    void CheckProduct(string whose, params string[] tempos) {
        double tempo = tempos.Aggregate(
            1.0, (product, text) => product * (ScriptParser.ReadTempo(text) ?? 1));
        if(!ScriptParser.IsTempo(tempo)) Report(ScriptParser.DescribeTempo(whose, tempo));
    }


    // CHECK SUM
    // Checks what the pitches add up to, as CheckProduct does for tempos.
    //
    void CheckSum(string whose, params string[] pitches) {
        double pitch = pitches.Sum(text => ScriptParser.ReadPitch(text) ?? 0);
        if(!ScriptParser.IsPitch(pitch)) Report(ScriptParser.DescribePitch(whose, pitch));
    }


    // CHECK LINK
    // Checks the heading of a chapter, if it is a link to a file, or if the chapter is in one.
    //
    void CheckLink(ScriptEntry entry, string folder, FileStates files) {
        if(entry.IsLinked) {
            if(ChapterLinks.Split(entry.Title) is not null) {
                Report("the title of a chapter in a file can't be a link to another.",
                       blocksSaving: true);
            }
            return;
        }
        if(ChapterLinks.IsMiswritten(entry.Title)) {
            Report(char.ToLowerInvariant(ChapterLinks.Miswritten[0]) +
                   ChapterLinks.Miswritten[1..]);
        }
        if(entry.UnfollowedLink is not string link) return;
        string path = folder is null ? null : ChapterLinks.Resolve(folder, link);
        if(folder is null) {
            Report("save the script first, as the link is relative to its folder.");
        } else if(path is not null && !files.Exists(path)) {
            Report($"the chapter's file '{link}' doesn't exist.");
        } else if(entry.LinkMistake is (string last, string mistake) && last == link) {
            Report($"the chapter's file '{link}' can't be used. {mistake}");
        } else {
            Report($"the chapter's file '{link}' isn't in the script yet. Choose Load Chapter.");
        }
    }


    // CHECK ENTRY
    // "number" is that of the entry in the document, counting from 1. An empty entry isn't a
    // mistake, as it isn't saved.
    //
    void CheckEntry(ScriptEntry entry, int number, ScriptDocument document, string folder,
                    FileStates files) {
        (item, label) = (entry, $"Entry {number}");
        if(entry.HasFile && !entry.StartsChapter) {
            Report("it has to stay a chapter, with '##' and a title, as it is in " +
                   $"'{entry.File.Path}'. To change that, make it one again, and choose Bring " +
                   "Back into Script.",
                   blocksSaving: true);
        }
        if(entry.Text.Trim() == "") return;
        if(CheckComments(entry, $"Entry {number}")) return;
        (item, label) = (entry, $"Entry {number}");
        string[] lines = entry.Content.Split('\n', StringSplitOptions.TrimEntries);
        if(ScriptParser.IsAnyHeading(lines.First(line => line != ""))) {
            Report("it can't start with the name of a section.", blocksSaving: true);
        }
        (DivisionLevel Level, string Title)? division =
            ScriptParser.SplitDivision(lines.First(line => line != ""));
        if(division is (DivisionLevel level, string title)) {
            // While it is typed, it can have more lines, which become part of the title.
            string mistake = ScriptParser.DescribeDivisionMistake(level, entry.Title);
            if(mistake is not null) Report(mistake, blocksSaving: entry.IsLinked);
            if(level == DivisionLevel.Chapter) CheckLink(entry, folder, files);
            divisions.Add(level, title);
            return;
        }
        if(ChapterLinks.SplitBack(lines.First(line => line != "")) is not null) {
            Report(char.ToLowerInvariant(ChapterLinks.Misplaced[0]) +
                   ChapterLinks.Misplaced[1..]);
            return;
        }
        foreach(string line in lines.Skip(1)) {
            (string name, string words) = ScriptParser.SplitAtColon(line);
            if(words is not null && document.FindVoice(name) is not null) {
                Report($"a new dialog for '{name}' needs a blank line before it.");
            }
        }
        CheckCharacters("bookmark's name", entry.BookmarkName, entry.IsDialog ? "[]{}" : "{}");
        if(entry.BookmarkName.TrimStart().StartsWith(';')) {
            Report("the bookmark's name can't start with ';'.", blocksSaving: true);
        }
        if(entry.Cue is not null) {
            CheckCue(entry, document);
            return;
        }

        if(entry.Words.IndexOfAny(['{', '}']) >= 0) {
            Report("a sound must be on a line of its own.");
            // Without a speaker, this is more likely to be a sound than a dialog.
            if(entry.Speaker is null) return;
        }
        if(entry.Speaker is null && IsNameCommented(entry, document)) {
            Report(char.ToLowerInvariant(ScriptComments.NameCommented[0]) +
                   ScriptComments.NameCommented[1..]);
        } else if(entry.Speaker is null) {
            Report("it doesn't start with a character's name and a colon.");
        }
        if(lines.Any(ScriptComments.IsInDialog)) {
            string message = ScriptComments.InDialog;
            Report(char.ToLowerInvariant(message[0]) + message[1..]);
        }
        CheckCharacters("mood", entry.Mood, ";[]{}=");
        if(ScriptParser.IsMark(entry.Mood)) {
            // It would be read back as a bookmark.
            Report("'#mark' makes a bookmark, so it can't be a mood.", blocksSaving: true);
        }
        CheckNumber("speed", entry.Speed, 0.5, 1.5);
        CheckNumber("tempo", entry.Tempo, ScriptParser.MinTempo, ScriptParser.MaxTempo);
        CheckProduct(ScriptParser.DialogTempos, document.Options.Tempo,
                     document.VoiceOptions.Tempo, entry.Speaker?.Tempo ?? "", entry.Tempo);
        CheckNumber("pitch", entry.Pitch, ScriptParser.MinPitch, ScriptParser.MaxPitch);
        CheckSum(ScriptParser.DialogPitches, document.VoiceOptions.Pitch,
                 entry.Speaker?.Pitch ?? "", entry.Pitch);
        CheckNumber("pan", entry.Pan, ScriptParser.MinPan, ScriptParser.MaxPan);
        CheckEffect(entry.Effect);
        CheckNumber("volume", entry.Volume, 0, ScriptParser.MaxVolume);
        CheckLanguage(entry.Language);
        CheckNumber("delay", entry.Delay, double.MinValue, double.MaxValue);
        CheckNumber("pause", entry.Pause, 0, double.MaxValue);
        CheckCharacters("take", entry.Take, ";[]{}");
        if(entry.Take.Trim() != "" && ScriptParser.ReadTake(entry.Take) is null) {
            Report($"the {ScriptParser.TakeRange}.");
        }
        CheckUnrecognized(entry.Unrecognized);

        string said = divisions.Expand(entry.Words, (_, message) => Report(message));
        if(!entry.TakesMoods &&
           (entry.Mood.Trim() != "" && !ScriptParser.IsNoMood(entry.Mood) ||
            ScriptParser.Direction.IsMatch(entry.Words))) {
            Report($"'{entry.Speaker.Name}' has a cloned voice, so this dialog can't have a " +
                   $"mood. {ScriptParser.CloneMoodReason}");
        }
        if(!ScriptParser.HasWords(said) && !ScriptParser.HasWords(
               document.Pronouncer.Apply(said, entry.SpokenLanguage))) {
            Report("it has no words to speak.");
        }
        if(ScriptParser.Direction.Replace(said, "").IndexOfAny(['[', ']']) >= 0) {
            Report("it has a square bracket without another to match it.");
        }
        foreach(Match match in ScriptParser.Direction.Matches(said)) {
            string mood = match.Groups["text"].Value;
            if(mood.Trim() == "") {
                Report("it has square brackets with no mood in them.");
            } else if(ScriptParser.IsMark(mood)) {
                Report(ScriptParser.MisplacedMark);
            } else if(ScriptParser.IsNoMood(mood)) {
                Report(ScriptParser.MisplacedNone);
            } else if(!ScriptParser.IsOnlyMood(mood)) {
                Report($"'{match.Value}' can only have a mood in it. The first square brackets " +
                       "can also have a speed, tempo, pitch, pan, effect, volume, language, " +
                       "delay, pause and take.");
            }
        }
    }


    // IS NAME COMMENTED
    // Returns whether a dialog without a character has a comment before its first line that starts
    // with the name of a character and a colon, which was probably its first line.
    //
    static bool IsNameCommented(ScriptEntry entry, ScriptDocument document) {
        return entry.AttachedComments.Any(comment => comment.Before == 0 &&
            ScriptComments.IsLineComment(comment.Text) &&
            ScriptParser.SplitAtColon(ScriptComments.Uncomment(comment.Text)) is
                (string name, string _) && document.FindVoice(name) is not null);
    }

    void CheckCue(ScriptEntry entry, ScriptDocument document) {
        SoundCue cue = entry.Cue;
        string name = cue.Sound.Name;
        if(cue.IsPause) {
            if(cue.Seconds.Trim() == "") Report("the pause needs a number of seconds.");
            CheckNumber("seconds", cue.Seconds, 0, double.MaxValue);
            CheckUnrecognized(cue.Unrecognized);
            return;
        }
        if(cue.IsInline) {
            CheckInline(cue, document);
            name = cue.Label;
        } else if(name == "") {
            Report("no sound is chosen.");
        } else if(!document.Sounds.Contains(cue.Sound)) {
            CheckUse(cue, document);
        }
        double? rampStart = SoundSampler.ReadNumber(cue.RampStart);
        double? rampEnd = SoundSampler.ReadNumber(cue.RampEnd);
        bool hasTempo = cue.Tempo.Trim() != "" || cue.Pitch.Trim() != "" ||
                        cue.Pan.Trim() != "" || cue.Effect.Trim() != "";
        bool hasTiming = cue.Delay.Trim() != "" || cue.Pause.Trim() != "";
        bool hasPlayOptions = cue.Loop || cue.Volume.Trim() != "" || hasTempo || hasTiming;
        bool hasRamps = rampStart is not null || rampEnd is not null;
        if(cue.Stop && (hasPlayOptions || cue.Wait)) {
            Report($"the cue that stops '{name}' can't have other options, except ramp-start " +
                   "and under.");
        } else if(cue.Wait && (hasPlayOptions || cue.Under || hasRamps)) {
            Report($"the cue that waits for '{name}' can't have other options.");
        } else if(cue.Loop && (hasTempo || hasTiming) &&
                  SoundSampler.ReadNumber(cue.LoopSeconds) == 0) {
            Report(ScriptParser.MomentHasNone);
        } else if(ScriptParser.DescribeRampMistake(
                      cue.Stop, cue.Loop, SoundSampler.ReadNumber(cue.LoopSeconds), rampStart,
                      rampEnd) is string mistake) {
            Report(mistake);
        } else if(cue.Stop && cue.Under && rampStart is null) {
            Report($"to stop '{name}' under the script, {ScriptParser.UnderNeedsRamp}");
        } else if(cue.Under && cue.Pause.Trim() != "") {
            Report(ScriptParser.UnderHasNoPause);
        }
        if(cue.Wait && !cue.IsInline) {
            SoundCue last = document.Entries.TakeWhile(e => e != entry).Select(e => e.Cue)
                .LastOrDefault(e => e is { Wait: false } && e.Sound == cue.Sound);
            if(last is { Stop: false, Under: true, Loop: true } && last.LoopSeconds.Trim() == "") {
                Report($"this would wait forever, because '{name}' loops until it is stopped. " +
                       "Give its loop a number of seconds, or stop it here instead.");
            }
        }
        if(cue.Loop && cue.LoopSeconds.Trim() == "" && !cue.Under) {
            Report($"'{name}' would loop forever. Give it a number of seconds, or play it under " +
                   "the script.");
        }
        if(cue.Loop) CheckNumber("loop", cue.LoopSeconds, 0, double.MaxValue);
        CheckNumber("pan", cue.Pan, ScriptParser.MinPan, ScriptParser.MaxPan);
        CheckEffect(cue.Effect);
        CheckNumber("volume", cue.Volume, 0, ScriptParser.MaxVolume);
        CheckNumber("tempo", cue.Tempo, ScriptParser.MinTempo, ScriptParser.MaxTempo);
        CheckNumber("pitch", cue.Pitch, ScriptParser.MinPitch, ScriptParser.MaxPitch);
        // Without its own, any mistake is the sound's.
        if(cue.Tempo.Trim() != "") {
            CheckProduct(ScriptParser.CueTempos, document.Options.Tempo,
                         document.SoundOptions.Tempo, cue.Sound.Tempo, cue.Tempo);
        }
        if(cue.Pitch.Trim() != "") {
            CheckSum(ScriptParser.CuePitches, document.SoundOptions.Pitch, cue.Sound.Pitch,
                     cue.Pitch);
        }
        CheckNumber("ramp-start", cue.RampStart, 0, double.MaxValue);
        CheckNumber("ramp-end", cue.RampEnd, 0, double.MaxValue);
        CheckNumber("delay", cue.Delay, double.MinValue, double.MaxValue);
        CheckNumber("pause", cue.Pause, 0, double.MaxValue);
        CheckUnrecognized(cue.Unrecognized);
    }

    void CheckInline(SoundCue cue, ScriptDocument document) {
        SoundEntry sound = cue.Sound;
        if(sound.Name.Trim() != "") CheckSoundName(sound, document);
        string path = sound.Path.Trim();
        if(!sound.IsRecipe) {
            // What ends the cue, or its recipe, would end it too soon.
            bool isSplit = path.AsSpan().IndexOfAny(";{}") >= 0;
            string message = InlineSound.NotARecipe;
            Report(char.ToLowerInvariant(message[0]) + message[1..], blocksSaving: isSplit);
        } else if(SynthRecipe.TryParse(path, out string mistake) is null) {
            Report(char.ToLowerInvariant(mistake[0]) + mistake[1..],
                   blocksSaving: path.Contains(';'));
        }
        CheckProduct(ScriptParser.SoundTempos, document.Options.Tempo,
                     document.SoundOptions.Tempo);
        if(cue.Stop || cue.Wait) {
            Report(char.ToLowerInvariant(InlineSound.StartsIt[0]) + InlineSound.StartsIt[1..]);
        }
        if(cue.Under) playing[sound] = cue;
    }


    // CHECK USE
    // Checks that a cue that uses the name of a sound that isn't listed does so while the cue that
    // has the sound is playing.
    //
    void CheckUse(SoundCue cue, ScriptDocument document) {
        SoundEntry sound = cue.Sound;
        if(document.FindInline(sound) is null) {
            // While its name is typed, it isn't listed yet.
            if(sound.IsRecipe) {
                Report($"the cue that had '{sound.Name}' in it has gone. Put it back, or list " +
                       "the sound in Sounds.");
            }
            return;
        }
        bool isPlaying = playing.Remove(sound, out SoundCue started);
        bool canCarryOn =
            started is { Stop: false, Loop: true } && started.LoopSeconds.Trim() == "";
        string misuse = InlineSound.DescribeUse(sound.Name, isPlaying, ended.Contains(sound),
                                                cue.Stop || cue.Wait, cue.Loop, canCarryOn);
        if(misuse is not null) {
            Report(misuse);
            if(isPlaying) playing.Add(sound, started);
            return;
        }
        if(cue.Under) {
            playing[sound] = cue;
        } else if(cue.Wait && canCarryOn || SoundSampler.ReadNumber(cue.LoopSeconds) == 0) {
            // The first is a mistake, and the second only sets the volume.
            playing[sound] = started;
        } else {
            ended.Add(sound);
        }
    }


    // CHECK NAME
    // The name can't contain any of "forbidden" or be in "names", those already listed. Adds it to
    // them.
    //
    void CheckName(string name, string forbidden, HashSet<string> names) {
        CheckCharacters("name", name, forbidden);
        CheckStart(name);
        if(name.Trim() == "") {
            Report("it needs a name.", blocksSaving: true);
        } else if(!names.Add(name.Trim())) {
            Report("the name is used twice.", blocksSaving: true);
        }
    }


    // CHECK START
    // Checks that a name that starts a line doesn't start a comment as well.
    //
    void CheckStart(string name) {
        string start = name.TrimStart();
        if(start.StartsWith(ScriptComments.LineStart) ||
           start.StartsWith(ScriptComments.BlockStart)) {
            Report($"it can't start with '{start[..2]}', which would make the line a comment.",
                   blocksSaving: true);
        }
    }


    // CHECK NUMBER
    // Checks the number given for "key". It can be left empty.
    //
    void CheckNumber(string key, string value, double min, double max) {
        value = value.Trim();
        CheckCharacters(key, value, ";[]{}");
        const NumberStyles style = NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign;
        bool isNumber = double.TryParse(value, style, CultureInfo.InvariantCulture,
                                        out double number);
        if(value == "" || (isNumber && number >= min && number <= max)) return;
        Report($"the {key} must be a number {ScriptParser.DescribeRange(min, max)}.");
    }


    // CHECK EFFECT
    // The name of the effect can be left empty.
    //
    void CheckEffect(string effect) {
        CheckCharacters("effect", effect, ";[]{}");
        if(!VoiceEffect.TryRead(effect, out _)) Report(ScriptParser.WrongEffect + ".");
    }


    // CHECK LANGUAGE
    // The code for the language can be left empty.
    //
    void CheckLanguage(string language) {
        language = language.Trim().ToLowerInvariant();
        CheckCharacters("language", language, ";[]");
        if(language != "" && !ScriptParser.Languages.Contains(language)) {
            Report($"the language must be one of {string.Join(", ", ScriptParser.Languages)}.");
        }
    }


    // CHECK CHARACTERS
    // Checks that the text given for "key" has none of the characters in "forbidden", which would
    // change its meaning when the file is read.
    //
    void CheckCharacters(string key, string value, string forbidden) {
        int index = value.AsSpan().IndexOfAny(forbidden);
        if(index >= 0) Report($"the {key} can't contain '{value[index]}'.", blocksSaving: true);
    }


    // CHECK UNRECOGNIZED
    // Reports the options that aren't in the format, if there are any.
    //
    void CheckUnrecognized(string options) {
        if(options.Trim() != "") Report($"'{options.Trim()}' isn't an option.");
    }


    // REPORT
    // Adds a problem with the current item. "blocksSaving" is as for DocumentProblem.
    //
    void Report(string message, bool blocksSaving = false) {
        problems.Add(new DocumentProblem(item, $"{label}: {message}", blocksSaving));
    }
}
