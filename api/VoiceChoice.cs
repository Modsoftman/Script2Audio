// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The voices that a character can be given, for a front end to list: what to show about each
// one, what to filter them by, and what choosing one changes.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;


// VOICE DETAIL
// One thing that is known about a voice, such as the label "Age" and the value "Elderly".
//
public record VoiceDetail(string Label, string Value);


// VOICE CHOICE
// A voice that scripts can use. Voice is what a script calls it, which for a clone isn't its
// Name. Type is "Clone" for one of the user's own voices, and otherwise whether TaskAGI calls it
// directable, in a word. That only describes it, as every voice follows directions. Gender, Age
// and Language are null if they aren't known, as is Sample, the address of a recording.
//
public record VoiceChoice(string                     Voice,
                          string                     Name,
                          string                     Type,
                          string                     Gender,
                          string                     Age,
                          string                     Language,
                          IReadOnlyList<string>      Tags,
                          string                     Description,
                          string                     Sample,
                          IReadOnlyList<VoiceDetail> Details) {
    public const string CloneType = "Clone";

    // A clone can speak whatever it is given, unless TaskAGI names its languages, so it is
    // listed whichever language is chosen.
    public bool SpeaksAnyLanguage => Type == CloneType && Language is null;

    // What to show on a line under the name, without the type and with it.
    public string Summary => string.Join(" · ", new[] { Gender, Age, Language }.Where(IsKnown));
    public string TypeAndSummary => Summary == "" ? Type : $"{Type} · {Summary}";


    // FROM LIST
    // Returns the voices in "list" that scripts can use, which are the library and the clones,
    // in order of name.
    //
    public static IReadOnlyList<VoiceChoice> FromList(VoiceList list) {
        return list.Voices.Select(FromLibrary)
                   .Concat((list.Clones ?? []).Select(FromClone))
                   .OrderBy(choice => choice.Name, StringComparer.InvariantCultureIgnoreCase)
                   .ToList();
    }


    // KNOWN VOICES
    // Returns the voices that are known without asking TaskAGI, in order of name. They are all
    // directable, and have no samples.
    //
    public static IReadOnlyList<VoiceChoice> KnownVoices() {
        return FromList(new VoiceList(
            VoiceDefaults.Voices.Select(voice => new LibraryVoice(
                voice.Name, true, voice.IsFemale ? "Female" : "Male", voice.Language)).ToList(),
            null, null));
    }


    // MATCHES
    // Returns true if every word of "search" starts a word of the tags or the description. Only
    // starts count, so that "male" doesn't find "female".
    //
    public bool Matches(string search) {
        string[] known = Words(string.Join(' ', Tags.Append(Description)));
        return Words(search).All(word => known.Any(
            k => k.StartsWith(word, StringComparison.OrdinalIgnoreCase)));
    }


    // WORDS
    // Returns the words in "text", without the punctuation between them.
    //
    static string[] Words(string text) {
        return (text ?? "").Split([' ', ',', '.', '-', '&', '(', ')', ';', '/'],
                                  StringSplitOptions.RemoveEmptyEntries);
    }


    // IS VOICE OF
    // Returns true if "character" has this voice already.
    //
    public bool IsVoiceOf(VoiceEntry character) {
        return Voice.Equals(character.Voice.Trim(), StringComparison.OrdinalIgnoreCase);
    }


    // APPLY TO
    // Gives this voice to "character". If they have it already, it stays as it was typed. A
    // clone would read a default mood out, so the character loses theirs. The moods of their
    // dialogs are left for the user to see as mistakes, as they may be worth keeping.
    //
    public void ApplyTo(VoiceEntry character) {
        if(!IsVoiceOf(character)) character.Voice = Voice;
        if(!character.TakesMoods) character.Mood = "";
    }


    // FROM LIBRARY
    // Returns the choice of "voice", a library voice.
    //
    static VoiceChoice FromLibrary(LibraryVoice voice) {
        string language = LanguageName(voice.Language);
        return new VoiceChoice(
            voice.Name, voice.Name, TypeOf(voice.Directable),
            voice.Gender, voice.Age, language, voice.Tags ?? [], voice.Description ?? "",
            voice.Sample,
            Known(("Type", TypeOf(voice.Directable)),
                  ("Gender", voice.Gender),
                  ("Age", voice.Age),
                  ("Language", language),
                  ("Category", voice.Category),
                  ("Tags", string.Join(", ", voice.Tags ?? []))));
    }


    // FROM CLONE
    // Returns the choice of "clone", one of the user's own voices. TaskAGI says little about one.
    // Whatever it says about directions, a clone reads moods out, so that is what is shown.
    //
    static VoiceChoice FromClone(ClonedVoice clone) {
        string voice = clone.Voice;
        string language = clone.Languages is { Count: > 0 }
            ? string.Join(", ", clone.Languages.Select(LanguageName)) : null;
        return new VoiceChoice(voice, clone.Name ?? voice, CloneType,
                               null, null, language, [], "", clone.Sample,
                               Known(("Type", CloneType),
                                     ("Moods", "Read out, not followed"),
                                     ("Language", language ?? "Any"),
                                     ("Tier", clone.Tier),
                                     ("In scripts", voice)));
    }


    // TYPE OF
    // Returns the word for whether a voice "isDirectable". It isn't if TaskAGI doesn't say.
    //
    static string TypeOf(bool? isDirectable) => isDirectable == true ? "Directable" : "Standard";


    // KNOWN
    // Returns the "details" that have a value.
    //
    static IReadOnlyList<VoiceDetail> Known(params (string Label, string Value)[] details) {
        return details.Where(detail => IsKnown(detail.Value))
                      .Select(detail => new VoiceDetail(detail.Label, detail.Value)).ToList();
    }

    static bool IsKnown(string value) => !string.IsNullOrWhiteSpace(value);


    // LANGUAGE NAME
    // Returns the English name of the language with "code", such as "fr", or the code itself if
    // it isn't one that .NET knows.
    //
    static string LanguageName(string code) {
        if(!IsKnown(code)) return null;
        try {
            return CultureInfo.GetCultureInfo(code, predefinedOnly: true).EnglishName;
        } catch(CultureNotFoundException) {
            return code;
        }
    }
}


// FILTER OPTION
// A value that voices can be filtered by, and how many of them have it. The one that allows
// any voice has no Value.
//
public record FilterOption(string Value, int Count) {
    public static readonly FilterOption Any = new FilterOption(null, 0);

    // What to show for it in a list.
    public override string ToString() => Value is null ? "Any" : $"{Value} ({Count})";


    // FROM VALUES
    // Returns an option for each different one of "values", in alphabetical order. They come
    // from the voices themselves, so whatever TaskAGI returns can be filtered by. Values that
    // are missing are left out.
    //
    public static IReadOnlyList<FilterOption> FromValues(IEnumerable<string> values) {
        return FromValues(values, values);
    }


    // FROM VALUES
    // Returns an option for each different one of "values", in alphabetical order, with how many
    // of "counted" have it, plus "inEvery", the number that any option would list. A front end
    // counts the voices that pass its other filters, so that each number says how many choosing
    // that option would list. An option that none of them has is still offered, with 0, so that
    // one that is chosen doesn't go from its list.
    //
    public static IReadOnlyList<FilterOption> FromValues(IEnumerable<string> values,
                                                         IEnumerable<string> counted,
                                                         int                 inEvery = 0) {
        Dictionary<string, int> counts = counted
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .GroupBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Count(),
                          StringComparer.OrdinalIgnoreCase);
        return values.Where(value => !string.IsNullOrWhiteSpace(value))
                     .Distinct(StringComparer.OrdinalIgnoreCase)
                     .Select(value => new FilterOption(value,
                                                       counts.GetValueOrDefault(value) + inEvery))
                     .OrderBy(option => option.Value, StringComparer.InvariantCultureIgnoreCase)
                     .ToList();
    }


    // ALLOWS
    // Returns true if a voice passes this filter: if "value", what the voice has, is the one
    // wanted, or any voice will do.
    //
    public bool Allows(string value) {
        return Value is null || Value.Equals(value, StringComparison.OrdinalIgnoreCase);
    }
}
