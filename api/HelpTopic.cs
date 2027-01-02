// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Finds the part of the help that is about what the cursor is in, for F1.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;


// HELP TOPIC
// A place in the online help. "Document" is one of those of HelpPages, and "Heading" the address of
// a heading in it, or null for its start. HelpPagesTests checks that the headings are there.
//
public record HelpTopic(string Document, string Heading) {
    const string Notation = "MUSIC_NOTATION.md", Instruments = "INSTRUMENTS.md",
                 Format = HelpPages.ScriptFormat;

    // The headings that are for several instruments together.
    static readonly string[] SharedHeadings =
        ["clarinet-oboe-and-bassoon", "trumpet-horn-trombone-and-tuba", "choir-and-choir-ooh"];

    // What the options in a script are about. Those without a value are here too.
    static readonly Dictionary<string, HelpTopic> Options = new(StringComparer.OrdinalIgnoreCase) {
        ["speed"]      = Parse("speed-and-tempo"),
        ["tempo"]      = Parse("speed-and-tempo"),
        ["pitch"]      = Parse("pitch"),
        ["pan"]        = Parse("pan"),
        ["effect"]     = Parse("effects"),
        ["volume"]     = new(Format, "volumes"),
        ["language"]   = new(Format, "directions"),
        ["take"]       = Parse("try-another-take"),
        ["delay"]      = new(Format, "interruptions"),
        ["pause"]      = new(Format, "directions"),
        ["trim-start"] = Parse("trim-and-level-a-sound"),
        ["trim-end"]   = Parse("trim-and-level-a-sound"),
        ["ramp-start"] = new(Format, "ramps"),
        ["ramp-end"]   = new(Format, "ramps"),
        ["under"]      = Parse("cue-a-sound"),
        ["loop"]       = Parse("cue-a-sound"),
        ["stop"]       = Parse("cue-a-sound"),
        ["wait"]       = Parse("cue-a-sound"),
    };

    static readonly Regex Option = new(@"^\s*([a-z-]+)\s*(=|$)", RegexOptions.IgnoreCase);


    // PARSE
    // Reads a topic as the XAML has them: a document, a # and a heading, as in
    // "MUSIC_NOTATION.md#rubato", or only the heading for one in the help itself.
    //
    public static HelpTopic Parse(string text) {
        string[] parts = text.Split('#', 2);
        return parts.Length == 1 ? new HelpTopic(HelpPages.Help, text)
                                 : new HelpTopic(parts[0], parts[1]);
    }


    // FOR INSTRUMENT
    // Returns what describes the sound of that name, one of SynthRecipe.Names, or all of them if it
    // is something else.
    //
    public static HelpTopic ForInstrument(string name) {
        if(name == SynthRecipe.TbdName) return Parse("add-a-sound-before-you-have-its-file");
        if(name == SynthRecipe.MusicName) return new HelpTopic(Notation, "several-instruments");
        if(!SynthRecipe.Names.Contains(name)) {
            return new HelpTopic(Instruments, "the-instruments-at-a-glance");
        }
        if(!SynthRecipe.Instruments.Contains(name)) {
            return new HelpTopic(Instruments, "sounds-without-notes");
        }
        string heading = name.Replace(' ', '-');
        return new HelpTopic(Instruments, SharedHeadings.FirstOrDefault(
            shared => shared.Split("-and-").SelectMany(part => part == "choir-ooh" ? [part]
                                                               : part.Split('-'))
                            .Contains(heading)) ?? heading);
    }


    // FOR RECIPE
    // Returns what is about the word of a recipe that "place" is in, or that it touches. "text" is
    // what is between the square brackets, and can have mistakes in it.
    //
    public static HelpTopic ForRecipe(string text, int place) {
        int comma = text.IndexOf(',');
        string name = Regex.Replace(text.Split(',')[0].Trim(), @"\s+", " ").ToLowerInvariant();
        if(comma < 0 || place <= comma || !SynthRecipe.HasTune(name)) {
            return text[..Math.Min(place, text.Length)].Contains(SynthRecipe.SeedStart)
                ? new HelpTopic(Notation, "other-choices-with-a-seed") : ForInstrument(name);
        }
        // A bracket can touch a word, which is then what is meant.
        SynthToken token = SynthTune.FindTokens(text, comma + 1)
            .Where(token => token.Start <= place && place <= token.End)
            .OrderBy(token => token.IsBracket).FirstOrDefault();
        return new HelpTopic(Notation, token is null ? "in-brief"
                                                     : HeadingOf(token, place, name));
    }

    static string HeadingOf(SynthToken token, int place, string instrument) {
        string text = token.Text;
        if(text.StartsWith(SynthRecipe.SeedStart)) return "other-choices-with-a-seed";
        if(token.IsRepeat) return text.Contains('?') ? "left-to-chance" : "repeats";
        if(token.IsBracket) return "parts-that-are-played-together";
        if(token.IsOwn) return "settings-for-single-sounds";

        bool isChance = text.Contains("..") && (token.IsControl || text.StartsWith("T:"));
        if(text.Contains('?')) return "mostly-near-a-middle";
        int mark = text.IndexOf('!');
        if(mark >= 0 && place >= token.Start + mark) return "staccato";
        if(token.IsControl) {
            if(text is [_, '~', ..]) return "ramps";
            return text[..(text.IndexOf('=') + 1)] switch {
                SynthEditor.Key        => "key-signatures",
                SynthEditor.Hand or SynthEditor.Pedal => "hands-and-sustain-pedal",
                SynthEditor.Meter      => "time-signatures",
                SynthEditor.Rubato     => "rubato",
                SynthEditor.Accent     => "accents",
                SynthEditor.Instrument => "several-instruments",
                SynthEditor.Duration   => SynthRecipe.HasTicks(instrument) ? "ticks" : "durations",
                SynthEditor.Force or SynthEditor.Voice when isChance => "left-to-chance",
                SynthEditor.Force when instrument == SynthRecipe.WeatherName => "weather",
                SynthEditor.Voice => "voices",
                SynthEditor.Force or SynthEditor.Uneven => "foley",
                _ => "settings",
            };
        }
        if(isChance) return "left-to-chance";

        // A note, a chord, a hit or a rest: which part of it the cursor is at.
        if(mark >= 0) text = text[..mark];
        int colon = text.IndexOf(':'), at = place - token.Start;
        string tone = (colon < 0 ? text : text[..colon]).Trim('(', ')', '~').Split(' ')[0];
        if(tone == SynthTune.Wait) return "ticks";
        if(text.EndsWith(SynthTune.Tie) && at >= text.Length - 1) return "ties";
        if(colon >= 0 && at > colon) {
            return SynthRecipe.HasTicks(instrument) ? "ticks" : "durations";
        }
        return tone.Contains(SynthTune.Glide)        ? "glides"
             : SynthRecipe.Foley.Contains(tone)       ? "foley"
             : SynthRecipe.Weather.Contains(tone)     ? "weather"
             : SynthRecipe.Drums.Contains(tone)       ? "drums"
             : "notes-chords-and-rests";
    }


    // FOR ENTRY
    // Returns what is about the part of the entry that the cursor is in, or that it touches.
    // "place" is where it is in the entry's Text, or null if it isn't in it.
    //
    public static HelpTopic ForEntry(TextEntry entry, int? place) {
        if(entry.IsComment || place is int at && ScriptComments.IsInComment(entry.Text, at)) {
            return Parse("comments");
        }
        if(place is int inText && ForText(entry, ScriptComments.Mask(entry.Text), inText)
               is HelpTopic topic) {
            return topic;
        }
        return entry switch {
            VoiceOptionsEntry  => new HelpTopic(Format, "options-for-all-the-voices"),
            SoundOptionsEntry  => new HelpTopic(Format, "options-for-all-the-sounds"),
            OptionsEntry       => new HelpTopic(Format, "options-for-the-whole-script"),
            MetadataEntry      => Parse("metadata"),
            VoiceEntry         => Parse("characters-and-voices"),
            SoundEntry sound when SoundSampler.IsTbd(sound.Path) =>
                ForInstrument(SynthRecipe.TbdName),
            // Also for a recipe: this describes the panel, and Synthesize has its own help.
            SoundEntry         => Parse("add-a-sound"),
            PronunciationEntry => Parse("pronunciations"),
            ScriptEntry { IsDivision: true } heading => Parse(
                heading.HasFile || heading.UnfollowedLink is not null
                    ? "keep-a-chapter-in-its-own-file" : "chapters-and-sections"),
            ScriptEntry { Cue.IsPause: true }  => Parse("pauses"),
            ScriptEntry { Cue.IsInline: true } => Parse("use-a-synthesized-sound-only-once"),
            ScriptEntry { Cue: not null }      => Parse("cue-a-sound"),
            ScriptEntry { Speaker: not null }  => Parse("dialogs"),
            _ => Parse("write-the-script"),
        };
    }

    // Returns what is about an option, a mood or a recipe at "place" in "text", which is without
    // comments, or null if there is none.
    static HelpTopic ForText(TextEntry entry, string text, int place) {
        if(entry is MetadataEntry or PronunciationEntry or ScriptEntry { IsDivision: true }) {
            return null;
        }
        place = Math.Clamp(place, 0, text.Length);
        // Right outside a bracket is as good as inside it.
        if(place > 0 && text[place - 1] == ']') {
            place--;
        } else if(place < text.Length && text[place] == '[') {
            place++;
        }
        int open = place == 0 ? -1 : text.LastIndexOf('[', place - 1);
        bool isInBrackets = open >= 0 && text.IndexOf(']', open, place - open) < 0;
        if(isInBrackets && (entry is SoundEntry || entry is ScriptEntry { Cue.IsInline: true })) {
            int close = text.IndexOf(']', open);
            return ForRecipe(text[(open + 1)..(close < 0 ? text.Length : close)], place - open - 1);
        }

        // Words that are spoken can look like options.
        bool isDialog = entry is ScriptEntry { Cue: null };
        if((isDialog || entry is OptionsEntry) && !isInBrackets) return null;

        const string Ends = "[]{};\n";
        int start = place, end = place;
        while(start > 0 && !Ends.Contains(text[start - 1])) start--;
        while(end < text.Length && !Ends.Contains(text[end])) end++;
        string part = text[start..end].Trim();
        // The name of a character or a sound can be the same as that of an option.
        bool isName = start == 0 || !isInBrackets && text[start - 1] is '{' or '\n';
        if(!isName && Option.Match(part) is { Success: true } match &&
           // A mood can be any word.
           (match.Groups[2].Value == "=" || entry is ScriptEntry { Cue: not null }) &&
           Options.TryGetValue(match.Groups[1].Value, out HelpTopic option)) {
            // Those of a dialog have other headings.
            bool isTiming = match.Groups[1].Value.ToLowerInvariant() is "delay" or "pause";
            return isTiming && !isDialog
                ? new HelpTopic(Format, "delays-and-pauses-of-sounds") : option;
        }
        if(part.StartsWith("#mark", StringComparison.OrdinalIgnoreCase)) return Parse("bookmarks");
        if(!isInBrackets || entry is not SpeechEntry) return null;
        if(part.StartsWith('#')) return Parse("refer-to-a-heading-in-a-dialog");
        return ScriptParser.SoundTags.Contains(part) ? Parse("add-a-laugh-or-a-sigh")
                                                     : new HelpTopic(Format, "moods");
    }
}
