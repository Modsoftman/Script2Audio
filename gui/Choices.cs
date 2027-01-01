// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The values that the main window's panel offers, and how it shows some others. They are only
// suggestions, and any other value can be typed.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;

public static class Choices {
    const string NotForClones = "not for a cloned voice";

    // Each list has the lowest and the highest value that can be used, if there is one. Delays can
    // be anything, and pauses, loops and ramps have no longest.
    public static readonly string[] Speeds =
        ["0.5", "0.6", "0.7", "0.8", "0.9", "1", "1.1", "1.2", "1.3", "1.4", "1.5"];

    public static readonly string[] Tempos =
        ["0.5", "0.6", "0.7", "0.8", "0.9", "1", "1.1", "1.2", "1.3", "1.4", "1.5", "1.75", "2"];

    // In semitones.
    public static readonly string[] Pitches =
        ["-12", "-9", "-6", "-5", "-4", "-3", "-2", "-1", "0", "1", "2", "3", "4", "5", "6", "9",
         "12"];

    // From the left to the right.
    public static readonly string[] Pans =
        ["-100", "-75", "-50", "-40", "-30", "-20", "-10", "0", "10", "20", "30", "40", "50", "75",
         "100"];

    public static readonly string[] Volumes =
        ["0", "25", "50", "75", "100", "125", "150", "175", "200", "250", "300",
         "400"];

    public static readonly string[] Delays = ["-1", "-0.5", "0.5", "1", "1.5", "2", "3"];

    public static readonly string[] Pauses = ["0", "0.25", "0.5", "1", "1.5", "2", "3"];

    public static readonly string[] PauseSeconds = ["0", "0.5", "1", "1.5", "2", "3", "5", "10"];

    public static readonly string[] LoopSeconds = ["5", "10", "15", "20", "30", "60"];

    public static readonly string[] Ramps = ["0", "0.5", "1", "2", "3", "4", "5", "10"];

    // For the notes of synthesized sounds.
    public static readonly string[] NoteLengths =
        ["1", "2.", "2", "4.", "4", "4t", "8.", "8", "8t", "8*4/5", "16"];

    // For foley and weather.
    public static readonly string[] Ticks =
        ["0.25", "0.5", "1", "1.5", "2", "3", "4", "6", "8", "10", "20", "30"];

    public static readonly string[] NoteTempos =
        ["60", "80", "90", "100", "120", "140", "160", "200"];

    public static readonly string[] Keys = [..KeySignature.Names];
    public static readonly string[] Hands = [..SynthTune.Hands];
    public static readonly string[] Pedals = [..SynthTune.PedalValues];

    public static readonly string[] Meters =
        ["4/4", "3/4", "2/4", "2/2", "6/8", "9/8", "12/8", "5/4", "7/8"];

    // How many bars of a rhythm are tapped. The first goes on until the user stops.
    public static readonly string[] TapBars = ["As I tap", "1", "2", "4", "8"];

    // The steps that a tapped rhythm is rounded to.
    public static readonly string[] TapSteps = ["1/4", "1/8", "1/16", "1/8 triplets"];

    // How much, and which beats, if they aren't the usual ones.
    public static readonly string[] Accents =
        ["0", "25", "50", "75", "100", "50/1", "50/2,4", "50/&"];

    // How much, and how many bars there are in a phrase.
    public static readonly string[] Rubatos =
        ["0", "30/4", "60/4", "100/4", "60/2", "60/3", "60/8"];

    public static readonly string[] NoteVolumes =
        ["0", "10", "20", "30", "40", "50", "60", "70", "80", "90", "100"];

    public static readonly string[] Forces = [..NoteVolumes, "20..60", "40..90", "50?"];

    public static readonly string[] Unevenness = ["0", "5", "10", "15", "20", "30", "50"];

    // In semitones.
    public static readonly string[] Voices =
        ["-6", "-3", "0", "3", "6", "9", "12", "-1..1", "0?"];

    public static readonly string[] NotePans =
        ["-100", "-75", "-50", "-25", "0", "25", "50", "75", "100"];

    // Whether two moods are the same, so that the button of the current one can be shown pressed.
    public static readonly IMultiValueConverter AreSame = new FuncMultiValueConverter<string, bool>(
        values => values.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1);

    // The name of a cue's sound if it isn't in the list yet, or what to do if it has none.
    public static readonly IValueConverter NameOrHint = new FuncValueConverter<string, string>(
        name => string.IsNullOrEmpty(name) ? "Choose a sound" : name);

    // What to type in a metadata field.
    public static readonly IValueConverter MetadataTip = new FuncValueConverter<string, string>(
        field => field switch {
            "Author"      => "Who wrote it",
            "Narrator"    => "Who reads it",
            "Cover"       => "A JPEG or PNG picture, relative to the script's folder",
            "Year"        => "A year, such as 2026, or a date, such as 2026-12-21",
            "Genre"       => "Such as Audiobook or Drama",
            "Description" => "What it is about, in a sentence or two. It is one line in the " +
                             "file, so Enter does nothing here.",
            "Copyright"   => "Such as © 2026 Jane Doe",
            _             => "Who publishes it",
        });

    // Whether the path of a sound is something to synthesize.
    public static readonly IValueConverter IsRecipe = new FuncValueConverter<string, bool>(
        path => !SoundSampler.IsFile(path ?? "") && !SoundSampler.IsTbd(path));

    public static readonly IValueConverter HasScore = new FuncValueConverter<string, bool>(
        path => Score.DescribeProblem(path) is null);

    public static readonly IValueConverter ScoreTip = new FuncValueConverter<string, string>(
        path => Score.DescribeProblem(path) ?? "Read and play this music");

    // What kind of source a sound has, for the panel.
    public static readonly IValueConverter SourceKind = new FuncValueConverter<string, string>(
        path => SoundSampler.IsTbd(path ?? "") ? "still to be found"
                : !SoundSampler.IsFile(path ?? "") ? "synthesized"
                : string.IsNullOrWhiteSpace(path) ? "" : "a file");

    // What a dialog has if its character says nothing about that either, which is the parameter.
    public static readonly IValueConverter OrElse =
        new FuncValueConverter<string, string, string>(
            (value, otherwise) => string.IsNullOrWhiteSpace(value) ? otherwise : value);

    // The gray text of an empty mood, from whether the voice takes moods and what the character's
    // own is. A clone reads moods out, so it can't have one.
    public static readonly IMultiValueConverter EmptyMood =
        new FuncMultiValueConverter<object, string>(values => values.ToArray() switch {
            [false, ..]                                             => NotForClones,
            [_, string mood] when !string.IsNullOrWhiteSpace(mood) => mood,
            _                                                       => "none",
        });

    // The same for the default mood of a character.
    public static readonly IValueConverter EmptyDefaultMood = new FuncValueConverter<bool, string>(
        takesMoods => takesMoods ? "none" : NotForClones);

    // What the panel says about a voice. TaskAGI has nothing about the user's own clones, so for
    // those it is what is special about them.
    public static readonly IValueConverter VoiceDescription =
        new FuncValueConverter<VoiceChoice, string>(voice =>
            voice is { Type: VoiceChoice.CloneType } && string.IsNullOrWhiteSpace(voice.Description)
                ? "A cloned voice reads moods aloud, so it can't have one."
                : voice?.Description);

    // The title of the script without the # that it can start with.
    public static readonly IValueConverter CleanTitle =
        new FuncValueConverter<string, string>(title => ScriptParser.CleanTitle(title ?? ""));

    // What a # in the title of a heading does, from whether it is a chapter or a section.
    public static readonly IValueConverter HeadingHint =
        new FuncValueConverter<DivisionLevel?, string>(level => level == DivisionLevel.Section
            ? "A # in the title becomes the section's number. The heading isn't spoken, and only " +
              "helps you find your way within a chapter."
            : "A # in the title becomes the chapter's number. The heading isn't spoken.");

    // Why the mood is dimmed, or null if it isn't.
    public static readonly IValueConverter CloneTip = new FuncValueConverter<bool, string>(
        takesMoods => takesMoods ? null : "A cloned voice reads out whatever is in square " +
                                          "brackets, so it can't have a mood.");

    // Which height the box for the path of a sound has, for SizeHandle. A recipe can be long, and
    // its notes light up in it as they are played, but one that is still to be found has none.
    public static readonly IValueConverter SourceBox = new FuncValueConverter<string, string>(
        path => SoundSampler.IsFile(path ?? "") || SoundSampler.IsTbd(path) ? "File" : "Recipe");

    // The same for a field of the metadata, from whether it is the description. No other has a
    // handle.
    public static readonly IValueConverter ValueBox = new FuncValueConverter<bool, string>(
        isDescription => isDescription ? "Description" : null);

    // The icon of one of the parts of the page in the navigation pane, by its name, or null. The
    // first two points of each are the corners of its square, so that they are all to the same
    // scale.
    public static readonly IValueConverter SectionIcon =
        new FuncValueConverter<string, Geometry>(section => section switch {
            "Metadata"       => Icon("M4,3 H20 V21 H4 Z M8,8 H16 M8,12 H16 M8,16 H12"),
            "Voices"         => Icon("M8,11 A4,4 0 1 0 8,3 A4,4 0 1 0 8,11 M2,21 V19 " +
                                     "A6,5 0 0 1 14,19 V21 M16,4 Q23,8 16,11 M17,14 Q23,15 22,21"),
            "Sounds"         => Icon("M2,10 V14 M7,6 V18 M12,2 V22 M17,7 V17 M22,10 V14"),
            "Pronunciations" => Icon("M3,16 V4 H21 V17 H12 L6,21 V17 H3 Z M7,10 H17"),
            "Script"         => Icon("M4,4 H20 M4,9 H16 M4,14 H20 M4,19 H13"),
            _                => null,
        });

    static Geometry Icon(string lines) => Geometry.Parse("M0,0 M24,24 " + lines);

    // The margin of something in the navigation pane that is this deep.
    public static readonly IValueConverter Indent = new FuncValueConverter<int, Thickness>(
        depth => new Thickness(14 * depth, 0, 0, 0));
}
