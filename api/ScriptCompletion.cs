// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// What a block of the script can start with, for the list that the GUI shows as its name is typed:
// the characters, the sounds, a pause and a heading. And what a line of the Metadata section can
// start with: the fields.

using System;
using System.Collections.Generic;
using System.Linq;


// SCRIPT COMPLETION
// One thing that a block can start with. "Name" is what the list shows, and "Kind" what it is.
// Choosing it makes "Text" the whole text of the block, with the cursor at "Position" and the
// "Selected" characters before it selected, ready to be typed over.
//
public record ScriptCompletion(string Name, string Kind, string Text, int Position,
                               int Selected) {


    // FIND
    // Returns what the block of the script in "document" whose text is "text" can start with,
    // when the cursor is at "position" in it, in the order of the file: the characters, the
    // sounds, a pause, a chapter and a section. Each one's name starts with what comes before the cursor, in upper
    // or lower case. After an opening brace, that leaves only the sounds and the pause, and the
    // options of a cue are kept. Only the characters are offered while the name of a dialog is
    // being changed, which is when the block has a colon or anything else after the name, and
    // that is kept. Nothing is offered once the cursor is past the name, nor for the name of a
    // character or sound that is listed, as it is already right, nor when nothing fits. If
    // "isAsked" is true, the user has asked for the list, so a name that is listed is offered
    // too, to be changed for another. "entry" is the one that the text is of, or null if it isn't
    // in the document.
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
            .Select(n => new ScriptCompletion(n, "character", n + ": " + rest, n.Length + 2, 0));
        if(hasColon || rest != "") return Matching(characters, start);
        return Matching([.. characters, .. Sounds(document), Pause,
                         Heading(DivisionLevel.Chapter),
                         Heading(DivisionLevel.Section)], start);
    }

    // FIND FIELD
    // Returns the fields that the line of the Metadata section in "document" whose text is "text"
    // can start with, when the cursor is at "position" in it: those whose names start with what
    // comes before the cursor, in upper or lower case, apart from those that other lines give
    // already. The value is kept. Nothing is offered once the cursor is past the colon, nor for a
    // field that is already right, unless "isAsked" is true, as for Find.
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

    // FIND SOUNDS
    // Returns the sounds that a cue can be, from "start", which is what comes between its opening
    // brace and the cursor, and "after", which is the rest of the block. A pause is only offered
    // when the cue has nothing else in it, as a pause can't have options. The options are kept.
    // A sound that is listed is only offered if "isAsked" is true.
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
                Text = "{" + c.Name + rest, Position = c.Name.Length + 1,
            });
        }
        return Matching(isWhole ? [.. sounds, Pause] : sounds, start);
    }

    // What ends a name, the colon first, or comes before the end of one.
    static readonly char[] Stops = [':', '\n', '[', ']', '{', '}', ';'];

    // A pause, with the number of seconds selected, to be typed over.
    static readonly ScriptCompletion Pause = new("pause", "pause", "{pause 1}", 8, 1);


    // HEADING
    // Returns a heading of "level", with its title selected.
    //
    static ScriptCompletion Heading(DivisionLevel level) {
        string title = ScriptDocument.MakeTitle(level), text = $"{ScriptParser.SignsOf(level)} {title}";
        return new ScriptCompletion(level.ToString().ToLowerInvariant(), "heading", text,
                                    text.Length, title.Length);
    }


    // SOUNDS
    // Returns a cue for each of the sounds of "document".
    //
    static IEnumerable<ScriptCompletion> Sounds(ScriptDocument document) {
        return document.Sounds.Select(sound => sound.Name.Trim())
            .Where(name => !ScriptParser.IsPause(name))
            .Select(name => new ScriptCompletion(name, "sound", "{" + name + "}",
                                                 name.Length + 2, 0));
    }


    // INLINE
    // Returns a cue that stops each of the sounds that "document" has in a cue with a name and that
    // can still be playing at "entry", or none if that is null, as the name is only for that.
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
            .Select(name => new ScriptCompletion(name, "sound", "{" + name + "; stop}",
                                                 name.Length + 8, 0));
    }


    // MATCHING
    // Returns those of "completions" whose names start with "start", in upper or lower case, once
    // each.
    //
    static List<ScriptCompletion> Matching(IEnumerable<ScriptCompletion> completions,
                                           string start) {
        return completions.Where(c => c.Name != "")
                          .Where(c => c.Name.StartsWith(start, StringComparison.OrdinalIgnoreCase))
                          .DistinctBy(c => (c.Name.ToUpperInvariant(), c.Kind))
                          .ToList();
    }
}
