// SPDX-License-Identifier: MIT
//
// Chooses voices for characters who don't have one. It works without asking TaskAGI, from the
// directable voices that docs/TASKAGI_API.md lists.

using System;
using System.Collections.Generic;
using System.Linq;


// KNOWN VOICE
// A directable voice, with the code of its language and whether it is female.
//
public record KnownVoice(string Name, string Language, bool IsFemale);


// VOICE DEFAULTS
// Picks a voice that suits the character, as far as their name shows.
//
public static class VoiceDefaults {
    public static readonly IReadOnlyList<KnownVoice> Voices = [
        .. Make("en", true, "Nadia Sarah Zoe Luna Maisie Mia Veronica Wendy Zadie Darlene"),
        .. Make("en", false, "Victor James Simon Alex Levi Nate Ronald Trevor Rupert"),
        .. Make("es", true, "Marta Ximena Xochitl"),
        .. Make("es", false, "Gonzalo Salvador"),
        .. Make("pt", true, "Larissa Patricia"),
        .. Make("fr", true, "Hélène"),
        .. Make("de", true, "Carina"),
    ];

    public static readonly IReadOnlyList<string> VoiceNames =
        Voices.Select(voice => voice.Name).Order().ToList();

    const string Narrator = "Rupert";

    // Titles, relations and common first names. The voices' own names are used too.
    static readonly HashSet<string> FemaleWords = Words(
        "Mrs Miss Ms Madam Lady Queen Princess Duchess Mother Mom Mum Mama Grandma Granny Aunt " +
        "Auntie Sister Daughter Wife Woman Girl Waitress Actress Witch Nun Alice Amy Ann Anna " +
        "Anne Barbara Beth Betty Carol Catherine Charlotte Claire Clara Diana Eleanor Elizabeth " +
        "Ella Ellen Emily Emma Eva Eve Fiona Grace Hannah Helen Isabel Isabella Jane Jennifer " +
        "Jessica Jill Joan Julia Julie Karen Kate Katherine Laura Linda Lisa Lucy Maggie Mara " +
        "Margaret Maria Marie Martha Mary Megan Michelle Molly Nancy Nora Olivia Rachel " +
        "Rebecca Rose Ruth Sally Sandra Sophia Sophie Susan Zoé");

    static readonly HashSet<string> MaleWords = Words(
        "Mr Mister Sir Lord King Prince Duke Father Dad Papa Grandpa Uncle Brother Son Husband " +
        "Man Boy Waiter Actor Wizard Monk Adam Albert Alan Andrew Anthony Arthur Ben Benjamin " +
        "Bill Bob Brian Charles Chris Daniel Dave David Edward Eric Frank Fred George Harry " +
        "Henry Hugh Ian Jack Jacob Jim Joe John Joseph Kevin Larry Liam Luke Mark Martin " +
        "Matthew Michael Mike Nick Noah Oliver Oscar Paul Peter Phil Philip Ralph Richard " +
        "Robert Roger Sam Samuel Scott Stephen Steve Steven Ted Thomas Tim Tom Tony Walter " +
        "Will William");


    // APPLY
    // Gives a voice to every character in "document" who has a name but no voice, different from
    // the others' for as long as there are enough. Returns the characters that were given one.
    //
    public static IReadOnlyList<VoiceEntry> Apply(ScriptDocument document) {
        List<VoiceEntry> missing = document.Voices
            .Where(v => v.Voice.Trim() == "" && v.Name.Trim() != "").ToList();
        foreach(VoiceEntry character in missing) {
            character.Voice = Choose(character, document.Voices.Select(v => v.Voice));
            // Every voice in the list is directable, and this lets any mood be used.
            character.Directable = true;
        }
        return missing;
    }


    // CHOOSE
    // Returns the name of the voice that best suits "character": in their language, or English
    // if it has no voices; then of the sex their name suggests; then least used in "used", the
    // voices the script already has.
    //
    static string Choose(VoiceEntry character, IEnumerable<string> used) {
        string language = character.Language.Trim().ToLowerInvariant();
        if(Voices.All(voice => voice.Language != language)) language = "en";
        bool? isFemale = GuessIsFemale(character.Name);
        bool isNarrator = character.Name.Contains("narrator", StringComparison.OrdinalIgnoreCase);

        ILookup<string, string> uses =
            used.ToLookup(voice => voice.Trim(), StringComparer.OrdinalIgnoreCase);
        return Voices
            .Where(voice => voice.Language == language)
            .OrderBy(voice => isFemale is not null && voice.IsFemale != isFemale)
            .ThenBy(voice => uses[voice.Name].Count())
            .ThenBy(voice => isNarrator != (voice.Name == Narrator))
            .First().Name;
    }


    // GUESS IS FEMALE
    // Returns whether "name", a character's, is usually a woman's or a man's, or null if it
    // doesn't say.
    //
    static bool? GuessIsFemale(string name) {
        foreach(string word in name.Split([' ', '.', '-'])) {
            if(FemaleWords.Contains(word)) return true;
            if(MaleWords.Contains(word)) return false;
            KnownVoice voice = Voices.FirstOrDefault(
                v => v.Name.Equals(word, StringComparison.OrdinalIgnoreCase));
            if(voice is not null) return voice.IsFemale;
        }
        return null;
    }


    // MAKE
    // Returns a voice for each of "names", which have spaces between them. "language" and
    // "isFemale" are the same for them all.
    //
    static IEnumerable<KnownVoice> Make(string language, bool isFemale, string names) {
        return names.Split(' ').Select(name => new KnownVoice(name, language, isFemale));
    }


    // WORDS
    // Returns the words in "text", to be matched in upper or lower case.
    //
    static HashSet<string> Words(string text) {
        return new HashSet<string>(text.Split(' '), StringComparer.OrdinalIgnoreCase);
    }
}
