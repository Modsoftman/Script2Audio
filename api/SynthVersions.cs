// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tells whether a sound that was synthesized before would still sound the same. The build makes a
// fingerprint of the source files and the recordings of each area of the synthesizer, so that
// nobody has to remember to change a number. The project file says which files are in which area.

using System.Collections.Generic;
using System.Linq;


// SYNTH VERSIONS
// The areas are broad, so that a change which can be heard is never missed. The build writes the
// other part of this class, with a constant for each fingerprint.
//
public static partial class SynthVersions {
    static readonly Dictionary<string, string> Areas = new() {
        ["shared"]      = Shared,
        ["instruments"] = Instruments,
        ["winds"]       = Winds,
        ["samples"]     = Samples,
        ["drums"]       = Drums,
        ["foley"]       = Foley,
        ["weather"]     = Weather,
    };

    // All of them, which is different if any part of the synthesizer is.
    public static string All { get; } = Write(Areas.Keys);


    // FIND
    // Returns the areas that make the recipe, with their fingerprints, to be kept with its audio.
    //
    internal static string Find(SynthRecipe recipe) {
        IEnumerable<string> instruments =
            recipe.Tune?.Notes.Select(note => note.Instrument).Append(recipe.Name) ?? [];
        return Write(instruments.SelectMany(FindAreas).Prepend("shared").Distinct());
    }


    // FIND AREAS
    // Some areas also use what is in the files of another.
    //
    static string[] FindAreas(string instrument) => instrument switch {
        SynthRecipe.PianoName or SynthRecipe.TimpaniName
                                                => ["instruments", "samples"],
        SynthRecipe.TrumpetName                 => ["instruments", "winds", "samples"],
        SynthRecipe.DrumsName                   => ["instruments", "drums"],
        SynthRecipe.FoleyName                   => ["foley"],
        SynthRecipe.WeatherName                 => ["foley", "weather"],
        _ when Synthesizer.IsWind(instrument)   => ["instruments", "winds"],
        _                                       => ["instruments"],
    };


    // ARE CURRENT
    // Returns whether what Find returned, maybe in another version of the app, is still right.
    //
    internal static bool AreCurrent(string versions) {
        return !string.IsNullOrEmpty(versions) && versions.Split(' ').All(
            version => version.Split('=') is [string area, string fingerprint] &&
                       Areas.GetValueOrDefault(area) == fingerprint);
    }

    static string Write(IEnumerable<string> areas) =>
        string.Join(' ', areas.Select(area => $"{area}={Areas[area]}"));
}
