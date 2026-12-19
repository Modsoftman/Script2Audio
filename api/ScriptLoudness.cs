// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Compares how loud the characters and the sounds of a script are, so that their volumes can be
// set to suit each other. Only those volumes count, and not the ones of single dialogs and cues.

using System;
using System.Collections.Generic;
using System.Linq;


// ENTRY LOUDNESS
// How loud a character or a sound is, as a percentage of how loud Main is, as Loudness describes.
// Main is the character who speaks for the longest, who is at 100%. For a character, Quietest and
// Loudest are the same for single dialogs, and Missing is how many dialogs have no speech to
// measure. A sound has itself for both.
//
public record EntryLoudness(double Percent, double Quietest, double Loudest, int Missing,
                            TextEntry Main);


// MEASURED ENTRY
// A dialog of the character "Entry", or the sound "Entry", with the volume of that. Clip is how
// loud its audio is before that volume, or null if it has none that can be measured.
//
public record MeasuredEntry(TextEntry Entry, double Volume, ClipLoudness Clip) {
    public double Power => Math.Pow(Loudness.ToGain(Volume), 2) * Clip.Power;
}


// SCRIPT LOUDNESS
// Works out the percentages.
//
public static class ScriptLoudness {

    // COMPARE
    // Returns how loud each character in "dialogs" and each sound in "sounds" is. It leaves out
    // those that have nothing to measure, and everything if no voice can be heard, as there is
    // nothing to compare with then. Longer speech counts for more in the average of a character.
    // If two speak for as long, the first is the main one.
    //
    public static Dictionary<TextEntry, EntryLoudness> Compare(
            IReadOnlyList<MeasuredEntry> dialogs, IEnumerable<MeasuredEntry> sounds) {
        var result = new Dictionary<TextEntry, EntryLoudness>();
        var characters = dialogs.GroupBy(dialog => dialog.Entry).Select(group => {
            List<MeasuredEntry> heard = group.Where(IsHeard).ToList();
            return (Entry: group.Key, Heard: heard, Power: Average(heard),
                    Seconds: heard.Sum(dialog => dialog.Clip.Seconds),
                    Missing: group.Count(dialog => dialog.Clip is null));
        }).Where(character => character.Heard.Count > 0).ToList();

        // Nothing can be compared with someone whose volume is 0.
        var audible = characters.Where(character => character.Power > 0).ToList();
        if(audible.Count == 0) return result;
        var main = audible.MaxBy(character => character.Seconds);
        double ToPercent(double power) => Loudness.ToVolume(Math.Sqrt(power / main.Power));

        foreach(var character in characters) {
            result[character.Entry] = new EntryLoudness(
                ToPercent(character.Power), ToPercent(character.Heard.Min(dialog => dialog.Power)),
                ToPercent(character.Heard.Max(dialog => dialog.Power)), character.Missing,
                main.Entry);
        }
        foreach(MeasuredEntry sound in sounds.Where(sound => sound.Clip is not null)) {
            double percent = ToPercent(sound.Power);
            result[sound.Entry] = new EntryLoudness(percent, percent, percent, 0, main.Entry);
        }
        return result;
    }


    // IS HEARD
    // Returns whether "entry" has audio that isn't only silence.
    //
    static bool IsHeard(MeasuredEntry entry) => entry.Clip is { Seconds: > 0 };


    // AVERAGE
    // Returns the average power of those of "entries" that can be heard, or 0 if none can.
    //
    static double Average(IEnumerable<MeasuredEntry> entries) {
        double energy = 0, seconds = 0;
        foreach(MeasuredEntry entry in entries.Where(IsHeard)) {
            energy += entry.Power * entry.Clip.Seconds;
            seconds += entry.Clip.Seconds;
        }
        return seconds > 0 ? energy / seconds : 0;
    }
}
