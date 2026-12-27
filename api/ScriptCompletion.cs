// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// What a block of the script can start with, for the list that the GUI shows as its name is typed:
// the characters, the sounds, one with its own recipe, a pause and a heading. And what a line of the Metadata section can
// start with: the fields.

using System;
using System.Collections.Generic;
using System.Linq;


// SCRIPT COMPLETION
// One thing that a block can start with. "Name" is what the list shows, which is how the block
// starts, signs and all, and "Kind" what it is. "Word" finds it too, without the signs.
// Choosing it makes "Text" the whole text of the block, with the cursor at "Position" and the
// "Selected" characters before it selected, ready to be typed over.
//
public record ScriptCompletion(string Name, string Kind, string Text, int Position,
                               int Selected) {
    public string Word { get; init; } = Name;


    // FIND
    // Returns what a block of the script with this text can start with, when the cursor is at
    // "position" in it, in the order of the file: the characters, the sounds, one to synthesize, a
    // pause, a chapter and a section. Each one starts with what comes before the cursor, with or
    // without its signs, in upper or lower case. After an opening brace, that leaves only the
    // sounds and the pause, and the options of a cue are kept. Only the characters are offered while the name of a dialog is being changed,
    // which is when the block has a colon or anything else after the name, and that is kept.
    // Nothing is offered once the cursor is past the name, nor for the name of a character or sound
    // that is listed, as it is already right, nor when nothing fits. If "isAsked" is true, the user
    // has asked for the list, so a name that is listed is offered too, to be changed for another.
    // "entry" is the one that the text is of, or null if it isn't in the document.
    //
    public static IReadOnlyList<ScriptCompletion> Find(ScriptDocument document, string text,
                                                       int position, bool isAsked = false,
                                                       ScriptEntry entry = null) {
        // Nothing is offered in an entry with a comment, as a comment is no name.
        if(ScriptComments.HasAny(text)) return [];
        string start = text[..position].TrimStart(), after = text[position..];
        if(start.StartsWith('{')) return FindSounds(document, start[1..], after, isAsked, entry);
        if(start.IndexOfAny(Stops) >= 0) return [];

        // The name goes on to a colon, if there is one before any directions. Without one, what
        // comes after the cursor is what the name is to go in front of.
        int colon = after.IndexOf(':'), stop = after.IndexOfAny(Stops[1..]);
        bool hasColon = colon >= 0 && (stop < 0 || colon < stop);
        int end = hasColon ? colon + 1 : 0;
        string name = (start + after[..end]).TrimEnd(':').Trim();
        string rest = after[end..].TrimStart();
        bool isListed = hasColon && name != "" && document.FindVoice(name) is not null;
        if(isListed && !isAsked) return [];

        IEnumerable<ScriptCompletion> characters = document.Voices
            .Select(voice => voice.Name.Trim())
            .Select(n => new ScriptCompletion(n + ":", "character", n + ": " + rest,
                                              n.Length + 2, 0) { Word = n });
        if(hasColon || rest != "") return Matching(characters, start);
        return Matching([.. characters, .. Sounds(document), Recipe, Pause,
                         Heading(DivisionLevel.Chapter),
                         Heading(DivisionLevel.Section)], start);
    }

    // FIND FIELD
    // Returns the fields that a line of the Metadata section can start with, when the cursor is at
    // "position" in it: those whose names start with what comes before the cursor, in upper or
    // lower case, apart from those that other lines give already. The value is kept. Nothing is
    // offered once the cursor is past the colon, nor for a field that is already right, unless
    // "isAsked" is true, as for Find.
    //
    public static IReadOnlyList<ScriptCompletion> FindField(ScriptDocument document,
                                                            MetadataEntry entry, int position,
                                                            bool isAsked = false) {
        string text = entry.Text, start = text[..position].TrimStart();
        if(start.Contains(':')) return [];
        int colon = text.IndexOf(':', position);
        string field = colon < 0 ? text.Trim() : text[..colon].Trim();
        string value = colon < 0 ? "" : text[(colon + 1)..].Trim();
        if(colon >= 0 && BookMetadata.FindField(field) is not null && !isAsked) return [];

        var given = document.Metadata.Where(other => other != entry)
                                     .Select(other => BookMetadata.FindField(other.Field))
                                     .ToHashSet();
        string Line(string name) => $"{name}: {value}";
        return Matching(BookMetadata.Fields.Where(name => !given.Contains(name))
            .Select(name => new ScriptCompletion(name, "metadata", Line(name), name.Length + 2,
                                                 0)),
            start);
    }

    // FIND LINE
    // Returns what an empty line can start with in the section with this name, which is "" for what
    // is under the title. "canBeOptions" is whether it can be the options of that.
    //
    public static IReadOnlyList<ScriptCompletion> FindLine(ScriptDocument document,
                                                           string section, bool canBeOptions) {
        List<ScriptCompletion> found = section switch {
            "Metadata" => [.. FindField(document, new MetadataEntry(), 0, true)],
            "Voices"   => [Named(document.SuggestVoiceName(), "", "character")],
            "Sounds"   => [Named(NewName("sound", document.Sounds.Select(s => s.Name)), "",
                                 "sound file"),
                           Named(NewName("sound", document.Sounds.Select(s => s.Name)), "[]",
                                 "synthesized sound")],
            "Pronunciations" => [Named(NewName("word", document.Pronunciations.Select(p => p.Word)),
                                       "", "pronunciation")],
            "Script" => [.. Find(document, "", 0, isAsked: true)],
            _        => [],
        };
        if(!canBeOptions) return found;
        string all = section switch {
            "Voices" => "for all the voices",
            "Sounds" => "for all the sounds",
            _        => "for the whole script",
        };
        found.Add(Option("tempo", "1"));
        if(section != "") found.Add(Option("pitch", "0"));
        found.Add(Option("volume", "100"));
        return found;

        static string NewName(string start, IEnumerable<string> taken) {
            return ScriptDocument.UnusedName(start, taken);
        }

        // An entry with its name selected, to be typed over.
        static ScriptCompletion Named(string name, string rest, string kind) {
            return new($"{name}: {rest.TrimEnd(']')}".TrimEnd(), kind, $"{name}: {rest}",
                       name.Length, name.Length);
        }

        // The same for the number of an option.
        ScriptCompletion Option(string name, string value) {
            string start = $"[{name}=";
            return new(start, all, $"{start}{value}]", start.Length + value.Length, value.Length);
        }
    }

    // FIND SOUNDS
    // Returns the sounds that a cue can be. "start" is what comes between its opening brace and the
    // cursor, and "after" is the rest of the block. A pause and a sound to synthesize are only
    // offered when the cue has nothing else in it, as a pause can't have options. The options are kept. A sound that is
    // listed is only offered if "isAsked" is true.
    //
    static List<ScriptCompletion> FindSounds(ScriptDocument document, string start,
                                             string after, bool isAsked, ScriptEntry entry) {
        if(start.IndexOfAny(Stops) >= 0) return [];
        int end = after.IndexOfAny([';', '}']);
        if(end < 0) end = after.Length;
        if(after[..end].IndexOfAny(Stops) >= 0) return [];
        string name = (start + after[..end]).Trim();
        string rest = after[end..];
        bool isWhole = rest.Trim() == "" || rest.Trim() == "}";
        bool isListed = document.FindSound(name) is not null || ScriptParser.IsPause(name);
        if(rest != "" && name != "" && isListed && !isAsked) return [];

        IEnumerable<ScriptCompletion> sounds = Sounds(document).Concat(Inline(document, entry));
        if(!isWhole) {
            sounds = sounds.Select(c => c with {
                Text = "{" + c.Word + rest, Position = c.Word.Length + 1,
            });
        }
        return Matching(isWhole ? [.. sounds, Recipe, Pause] : sounds, start);
    }

    // What ends a name, the colon first, or comes before the end of one.
    static readonly char[] Stops = [':', '\n', '[', ']', '{', '}', ';'];

    // A pause, with the number of seconds selected, to be typed over.
    static readonly ScriptCompletion Pause =
        new("{pause", "pause", "{pause 1}", 8, 1) { Word = "pause" };

    // A cue with its own recipe, which is typed between the brackets.
    static readonly ScriptCompletion Recipe =
        new("{[", "synthesized sound", "{[]}", 2, 0) { Word = "[" };


    // HEADING
    // Returns a heading with its title selected.
    //
    static ScriptCompletion Heading(DivisionLevel level) {
        string title = ScriptDocument.MakeTitle(level), signs = ScriptParser.SignsOf(level);
        string text = $"{signs} {title}", kind = level.ToString().ToLowerInvariant();
        return new ScriptCompletion(signs, kind, text, text.Length, title.Length) { Word = kind };
    }

    static IEnumerable<ScriptCompletion> Sounds(ScriptDocument document) {
        return document.Sounds.Select(sound => sound.Name.Trim())
            .Where(name => !ScriptParser.IsPause(name))
            .Select(name => new ScriptCompletion("{" + name + "}", "sound", "{" + name + "}",
                                                 name.Length + 2, 0) { Word = name });
    }


    // INLINE
    // Returns a cue that stops each of the sounds that are in a cue with a name and that can still
    // be playing at "entry", or none if that is null, as the name is only for that.
    //
    static IEnumerable<ScriptCompletion> Inline(ScriptDocument document, ScriptEntry entry) {
        if(entry is null) return [];
        var playing = new List<SoundEntry>();
        foreach(SoundCue cue in document.Entries.TakeWhile(other => other != entry)
                                                .Select(other => other.Cue)) {
            if(cue is null) continue;
            if(cue.IsInline && cue.Under) {
                playing.Add(cue.Sound);
            } else if(cue.Stop || cue.Wait) {
                playing.Remove(cue.Sound);
            }
        }
        return playing.Select(sound => sound.Name.Trim()).Where(name => name != "")
            .Select(name => new ScriptCompletion("{" + name + "; stop}", "sound",
                                                 "{" + name + "; stop}", name.Length + 8, 0) {
                Word = name,
            });
    }


    // MATCHING
    // Returns the completions that start with "start", with or without their signs, in upper or
    // lower case, once each.
    //
    static List<ScriptCompletion> Matching(IEnumerable<ScriptCompletion> completions,
                                           string start) {
        bool Fits(string name) => name.StartsWith(start, StringComparison.OrdinalIgnoreCase);
        return completions.Where(c => c.Word != "" && (Fits(c.Word) || Fits(c.Name)))
                          .DistinctBy(c => (c.Word.ToUpperInvariant(), c.Kind))
                          .ToList();
    }
}
