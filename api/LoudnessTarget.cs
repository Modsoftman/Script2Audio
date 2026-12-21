// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// How loud the audio of an export should be. This knows nothing about the kinds of file, so that
// any of them can have any target.

using System.Globalization;


// LOUDNESS UNIT
// How a level is measured. Lufs is how loud it is to listen to, as LoudnessMeter finds it. Rms is
// the plain average of the whole of it, pauses and all, in decibels below full scale.
//
public enum LoudnessUnit { Lufs, Rms }


// LOUDNESS CHOICE
// What the user can choose for an export. Off leaves it as it is.
//
public enum LoudnessChoice { Off, Podcast, YouTube, Audiobook, Custom }


// LOUDNESS TARGET
// The level to bring some audio to, in "Unit", with no peak above HighestPeak, in decibels from
// full scale. If Lowest and Highest aren't null, a file is only accepted if it is between them.
//
public record LoudnessTarget(string       Name,
                             LoudnessUnit Unit,
                             double       Level,
                             double       HighestPeak,
                             double?      Lowest = null,
                             double?      Highest = null) {
    // The levels that the user can type, in LUFS, and the one to start with.
    public const double LeastCustom = -30, MostCustom = -10, FirstCustom = -16;

    // What Apple asks for, which other podcast services accept.
    public static LoudnessTarget Podcast { get; } =
        new LoudnessTarget("Podcast", LoudnessUnit.Lufs, -16, -1);

    // YouTube turns down what is louder than this.
    public static LoudnessTarget YouTube { get; } =
        new LoudnessTarget("YouTube", LoudnessUnit.Lufs, -14, -1);

    // What ACX asks for, which is for each file.
    public static LoudnessTarget Audiobook { get; } =
        new LoudnessTarget("Audiobook", LoudnessUnit.Rms, -20, -3, Lowest: -23, Highest: -18);


    // FIND
    // Returns the target that "choice" stands for, or null if it is Off. "customLevel" is the level
    // of Custom.
    //
    public static LoudnessTarget Find(LoudnessChoice choice, double customLevel) {
        return choice switch {
            LoudnessChoice.Podcast   => Podcast,
            LoudnessChoice.YouTube   => YouTube,
            LoudnessChoice.Audiobook => Audiobook,
            LoudnessChoice.Custom    => new LoudnessTarget("Custom", LoudnessUnit.Lufs,
                                                           customLevel, -1),
            _                        => null,
        };
    }


    // READ CUSTOM
    // Returns the level that "text" says, or null if it isn't a number that the user can choose.
    // The decimals can come after a point or a comma, whatever the system's language is.
    //
    public static double? ReadCustom(string text) {
        const NumberStyles style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint |
                                   NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;
        return double.TryParse(text?.Replace(',', '.'), style, CultureInfo.InvariantCulture,
                               out double level) && level is >= LeastCustom and <= MostCustom
            ? level : null;
    }


    // WRITE CUSTOM
    // Returns "level" as text that ReadCustom gives the same number for.
    //
    public static string WriteCustom(double level) => level.ToString(CultureInfo.InvariantCulture);
}
