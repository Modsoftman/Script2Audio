// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tapping a rhythm in the Synthesize dialog: what that has to know about the recipe, and writing
// the rhythm in it.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

// Where a rhythm is going to be in a recipe: its time signature, or null if none is set there, its
// tempo, and the accents that apply, or null.
public record RhythmPlace(Meter? Meter, double Tempo, SynthAccent Accent, bool AreDrums);

public partial class SynthEditor {
    // The drum of a rhythm that has no others before it, and the key of a note, which is C4.
    const string UsualDrum = "snare";
    const int UsualKey = 48;

    // Whether a rhythm can go where the cursor is.
    public bool CanInsertRhythm =>
        fill is null && Kind is { IsMusic: true } && NextInstrument is not null && !IsGliding;


    // FIND RHYTHM PLACE
    // Returns where the next rhythm goes, with what was chosen for the next note. "meter" is
    // another time signature to try there, such as 3/4, or null. CanInsertRhythm has to be true.
    //
    public RhythmPlace FindRhythmPlace(string meter = null) {
        double tempo = double.Parse(NextValue(Tempo), CultureInfo.InvariantCulture);
        bool areDrums = Hits is not null;
        if(ProbeAt(NextPlace) is not SynthTuneReader reader) {
            return new RhythmPlace(null, tempo, null, areDrums);
        }
        var words = new List<string>();
        if(meter is not null || IsChanged(Meter)) words.Add(Meter + (meter ?? NextValue(Meter)));
        if(IsChanged(Accent)) words.Add(Accent + NextValue(Accent));
        (Meter own, SynthAccent accent) = reader.FindBar(words);
        bool hasMeter = words.Exists(word => word.StartsWith(Meter)) ||
                        FindSetting(NextPlace, Meter) is not null;
        return new RhythmPlace(hasMeter ? own : null, tempo, accent, areDrums);
    }

    // Returns why there can't be another time signature where the rhythm goes, or null.
    public string DescribeMeterWait() {
        // Any one that isn't there already will do.
        string other = ValueAt(Meter, NextPlace) == "4/4" ? "3/4" : "4/4";
        return ProbeAt(NextPlace)?.DescribeSetting(Meter + other);
    }


    // INSERT RHYTHM
    // Writes the rhythm at the cursor, or in place of the notes that are selected, with all of its
    // notes the same, and has the next keys fill them in. "meter" is the time signature to set in
    // front of it, or null, and what was chosen for the next note goes there too. The rhythm needs
    // at least one note, and CanInsertRhythm has to be true.
    //
    public void InsertRhythm(Rhythm rhythm, string meter = null) {
        EndChord();
        if(meter is not null) ChooseNext(Meter, meter);
        (int from, int count) = (0, 0);
        // As for a key, a setting that would make a mistake later on waits.
        WriteWaiting(waiting => {
            string player = CursorInstrument;
            FinishName();
            int place = FindEnd();
            if(SelectionStart < SelectionEnd && Selected is [Note first, ..] selected) {
                place = first.Start;
                DeleteWord(place, selected[^1].End);
            }
            string tone = FindTone(place);
            // Even one that is there already starts a new bar here.
            if(meter is not null && !waiting.Contains((Meter, null))) {
                place = WriteMeter(place, meter);
            }
            int rests = rhythm.Parts.TakeWhile(part => part.IsRest).Count();
            if(rests > 0) {
                // The rest only takes what changes the bar and the tempo, and can't be tied to.
                place = WriteChosen(CutTie(place), [SynthTune.Rest], waiting);
                place = WriteParts(rhythm.Parts.Take(rests), place, tone);
                if(place < Text.Length && Text[place] == ' ') place++;
            }
            from = place = WriteChosen(place, [tone], waiting);
            place = WriteParts(rhythm.Parts.Skip(rests), place, tone);
            count = rhythm.Notes.Count;
            Set(Text, place, place);
            KeepInstrument(player, place);
            return true;
        });
        StartFill(Notes.Where(note => note.Start >= from && !note.IsRest).Take(count)
                       .Select(note => note.Start).ToList());
    }

    // Writes the time signature at the place, if there can be one, and returns where that is then.
    int WriteMeter(int place, string meter) {
        (int start, int end) = FindRoom(Meter, null, place);
        if(ProbeAt(start)?.DescribeSetting(Meter + meter) is not null) return place;
        chosen.Remove((Meter, null));
        string word = Meter + meter;
        if(start == end) word = (char.IsWhiteSpace(Text[start - 1]) ? "" : " ") + word + " ";
        Replace(start, end, word);
        return place + word.Length - (end - start);
    }

    // Writes these at the place, and returns where they end.
    int WriteParts(IEnumerable<RhythmPart> parts, int place, string tone) {
        SynthTuneReader.ReadNoteLength(DefaultLengthAt(place), "", out Fraction standard);
        string words = string.Join(' ', parts.Select(part => WriteNote(
            [part.IsRest ? SynthTune.Rest : tone],
            part.Length == standard ? "" : Rhythm.WriteLength(part.Length), isTied: false)));
        InsertWord(place, words);
        // It can have a blank on each side.
        return Text.IndexOf(words, place, StringComparison.Ordinal) + words.Length;
    }


    // FIND TONE
    // Returns what all the notes of a rhythm are at first: the last one before "place" that the
    // instrument can play or, if there is none, one in the middle.
    //
    string FindTone(int place) {
        IReadOnlyList<string> hits = Hits;
        SynthRange range = Range;
        string last = Notes.Where(note => note.End <= place && !note.IsRest)
            .SelectMany(note => note.Tones).SelectMany(tone => tone.Split(SynthTune.Glide))
            .LastOrDefault(tone => SynthRecipe.ReadKey(tone, hits) is int key &&
                                   (hits is not null || range.Contains(key)));
        if(last is not null) return last;
        return hits is not null ? UsualDrum
             : SynthRecipe.NameKey(Math.Clamp(UsualKey, range.Lowest, range.Highest));
    }
}
