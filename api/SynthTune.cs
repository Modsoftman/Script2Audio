// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// What the notes of a synthesized sound come to: what is heard, when and how loud.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;


// SYNTH PITCH
// A frequency, in Hz, which a note has from "Start" on, in seconds of the tune. If "End" is after
// that, it glides from there to "EndFrequency" at the end, by as many half steps in each moment.
//
public readonly record struct SynthPitch(double Start, double Frequency, double End,
                                         double EndFrequency) {
    // Is for one that stays the same.
    public SynthPitch(double start, double frequency): this(start, frequency, start, frequency) {
    }

    // Returns the frequency at "time". It goes up or down by as many half steps in each moment.
    public double At(double time) {
        if(time >= End || EndFrequency == Frequency) return EndFrequency;
        return Frequency * Math.Pow(EndFrequency / Frequency,
                                    Math.Max(0, time - Start) / (End - Start));
    }
}


// SYNTH RANGE
// The notes from "Lowest" to "Highest", in half steps above C0, with both of those.
//
public readonly record struct SynthRange(int Lowest, int Highest) {
    public bool Contains(int key) => key >= Lowest && key <= Highest;

    // Returns the smallest range that has all of both.
    public SynthRange Join(SynthRange other) =>
        new(Math.Min(Lowest, other.Lowest), Math.Max(Highest, other.Highest));

    public override string ToString() =>
        $"{SynthRecipe.NameKey(Lowest)} to {SynthRecipe.NameKey(Highest)}";
}


// SYNTH NOTE
// A note that is struck once, "Start" seconds into the tune, and is held for "Seconds", with all
// that is tied to it. It has the first of "Pitches" when it starts, and the others are those of the
// different notes that it is tied to. "ChordSize" is how many notes start with it, and itself.
// "Volume", "Pan" and "Force" are which of the volumes, the pans and the forces of the tune it has.
// "Stray" is how many seconds too early or too late it can land, which "Start" leaves out.
// "Strength" is how loud it sounds apart from its volume: for where it is in its bar, up to 1, or
// for a volume that only its sound has, up to 2.
// "Instrument" is the name of the one that plays it, as in SynthRecipe.Instruments.
//
public record SynthNote(double Start, double Seconds, int ChordSize, int Volume, int Pan,
                        int Force, double Stray, double Strength,
                        string Instrument, IReadOnlyList<SynthPitch> Pitches) {
    // How many semitones higher a voice is than in its recording. Its "Pitches" say only which hit
    // it is, so this can't be in those. It is 0 for everything without a voice.
    public double Shift { get; init; }

    // How many times as hard as its force says it is hit, for a sound with a percentage of that.
    public double ForceShare { get; init; } = 1;
}


// SYNTH SPAN
// The volume, the pan or the force from "Start" to "End", in seconds, which goes evenly from "From"
// to "To".
// They are the same if it isn't a ramp. A volume is a percentage of how loud it sounds, a pan is
// from -100, the left, to 100, the right, and a force is from 0 to 100.
//
public record SynthSpan(double Start, double End, double From, double To);


// SYNTH TOKEN
// A word of the notation, or a whole chord, which has blanks in it. It is from the index "Start" of
// the text up to "End".
//
public record SynthToken(int Start, int End, string Text) {
    // Whether it sets something, and takes no time.
    public bool IsControl => Text is SynthTune.TempoRamp or SynthTune.VolumeRamp or
                                     SynthTune.PanRamp or SynthTune.ForceRamp or
                                     SynthTune.ShiftRamp or
                                     ['t' or 'm' or 'r' or 'a' or 'd' or 'v' or 'p' or 'f' or
                                      's' or 'u' or 'i', '=', ..];

    // Whether what it sets is only for the sounds that come after a /, as in f=50/slap.
    public bool IsOwn => Text is ['f' or 'v' or 's' or 'p', '=', ..] &&
                         Text.Contains(SynthTune.For);

    // The names of those sounds.
    public IReadOnlyList<string> Sounds =>
        IsOwn ? Text[(Text.IndexOf(SynthTune.For) + 1)..].Split(',') : [];

    // Whether it is a {, with or without the count of a repeat in front of it.
    public bool IsOpen => Text.EndsWith(SynthTune.Open);
    public bool IsRepeat => IsOpen && Text != SynthTune.Open;

    // Whether it is around parts that are played together or notes that repeat, or between parts.
    public bool IsBracket => IsOpen || Text is SynthTune.Next or SynthTune.Close;

    public bool IsEvent => !IsControl && !IsBracket;
}


// SYNTH WORD
// When a note, a chord or a rest, "Token", is played, from "Start" to "End", in seconds. What
// repeats has one of these for each time.
//
public record SynthWord(SynthToken Token, double Start, double End);


// SYNTH TUNE
// The notes of a recipe, in any order.
//
public class SynthTune {
    // A rest is as long as a note or, if it is a Wait, a number of ticks.
    public const string Rest = "R", Wait = "T", Tie = "~", Glide = "/";
    public const string TempoRamp = "t~", VolumeRamp = "v~", PanRamp = "p~", ForceRamp = "f~",
                        ShiftRamp = "s~";
    public const string Open = "{", Next = "|", Close = "}";
    // What comes between a setting and the only sounds that it is for, and after a percentage of
    // what the others have.
    public const char For = '/', Percent = '%';
    // The second one is in ticks.
    public const string DefaultLength = "4", DefaultTicks = "1";

    // How many seconds before the end of a note its key comes up, and the most of the note that
    // this can be. Without it, a key that is struck again would just seem to be held.
    const double KeyUp = 0.07, MostKeyUp = 0.3;

    static readonly Regex Token =
        new(@"[-+]?[0-9][^\s(){|}]*\{|[{|}]|\([^(){|}]*\)?[^\s{|}]*|[^\s{|}]+");

    public IReadOnlyList<SynthNote> Notes { get; }

    // The volumes of the whole tune, and then those of each part that sets its own. Each has them
    // one after the other, and the last one never ends.
    public IReadOnlyList<IReadOnlyList<SynthSpan>> Volumes { get; }

    // The pans, in the same way.
    public IReadOnlyList<IReadOnlyList<SynthSpan>> Pans { get; }

    // How hard things are hit or how strong the weather is, in the same way. Only those can set it.
    public IReadOnlyList<IReadOnlyList<SynthSpan>> Forces { get; }

    // How long the notes and the rests take.
    public double Seconds { get; }

    // How long each note, chord or rest takes, by where it is in the text. If it repeats, this is
    // for the first time.
    public IReadOnlyDictionary<int, double> Lengths { get; }

    // How many bars there are from the first time signature on, where those that are cut short by
    // another one count as whole. It is null if there is none, or it can't be told.
    public double? Bars { get; internal init; }

    // Whether it says that something is to be picked at random, as in T:1..4 or f=50?.
    public bool HasChance { get; internal init; }

    readonly IReadOnlyList<SynthWord> words;


    // CONSTRUCTOR
    // Is for SynthTuneReader, which knows all of these.
    //
    internal SynthTune(IReadOnlyList<SynthNote> notes,
                       IReadOnlyList<IReadOnlyList<SynthSpan>> volumes,
                       IReadOnlyList<IReadOnlyList<SynthSpan>> pans,
                       IReadOnlyList<IReadOnlyList<SynthSpan>> forces, double seconds,
                       IReadOnlyDictionary<int, double> lengths, IReadOnlyList<SynthWord> words) {
        (Notes, Volumes, Pans, Forces) = (notes, volumes, pans, forces);
        (Seconds, Lengths, this.words) = (seconds, lengths, words);
    }


    // TAKE PART
    // Returns only the notes that "instrument" plays, when they are played in the whole.
    //
    internal SynthTune TakePart(string instrument) {
        return new SynthTune(Notes.Where(note => note.Instrument == instrument).ToList(), Volumes,
                             Pans, Forces, Seconds, Lengths, words) { Bars = Bars };
    }


    // FIND KEYS
    // Returns the keys that are down on a piano that plays this, "time" seconds into it. A note
    // that glides goes from key to key. If "hits" isn't null, it is one of the lists of SynthRecipe,
    // and these are the ones of it that are hit then.
    //
    public IReadOnlyList<int> FindKeys(double time, IReadOnlyList<string> hits) {
        return Notes.Where(note => {
            if(SynthRecipe.FindHits(note.Instrument) != hits) return false;
            double end = note.Start + note.Seconds - Math.Min(KeyUp, note.Seconds * MostKeyUp);
            return time >= note.Start && time < end;
        }).Select(note => {
            SynthPitch pitch = note.Pitches.LastOrDefault(pitch => pitch.Start <= time,
                                                          note.Pitches[0]);
            return SynthTuneReader.ToKey(pitch.At(time));
        }).Distinct().Order().ToList();
    }


    // FIND INSTRUMENTS
    // Returns the names of the instruments that play "time" seconds into it. Notes that follow each
    // other leave no gap.
    //
    public IReadOnlyList<string> FindInstruments(double time) {
        return Notes.Where(note => time >= note.Start && time < note.Start + note.Seconds)
                    .Select(note => note.Instrument).Distinct().ToList();
    }


    // FIND WORDS
    // Returns the notes, the chords and the rests in the text that this has got to, "time" seconds
    // into it, from the first in the text to the last. Parts that are played together each have
    // one.
    //
    public IReadOnlyList<SynthToken> FindWords(double time) {
        return words.Where(word => time >= word.Start && time < word.End)
                    .Select(word => word.Token).OrderBy(token => token.Start).ToList();
    }


    // FIND TOKENS
    // Returns the words and the chords from the index "start" on, mistakes and all.
    //
    public static List<SynthToken> FindTokens(string text, int start = 0) {
        return Token.Matches(text, start).Select(match => new SynthToken(
            match.Index, match.Index + match.Length, match.Value)).ToList();
    }


    // TRY PARSE
    // Returns null if there is a mistake in the text, and sets "mistake" to a sentence that says
    // what it is, or to null if there is none. "instrument" is the name of the one that plays it, up
    // to any i= in it.
    //
    public static SynthTune TryParse(string text, out string mistake, string instrument = "harp") {
        return TryParse(text, 0, instrument, out mistake, out _);
    }

    // Does the same for the notes in "text" from the index "start" on, which can have a seed in
    // front of them. Also sets "mistaken" to the word to blame for the mistake, or to null if there
    // is none, or it isn't about a single word, such as one about how long it all is.
    public static SynthTune TryParse(string text, int start, string instrument,
                                     out string mistake, out SynthToken mistaken) {
        (int? seed, int end) = SynthRecipe.FindSeed(text, start, instrument);
        return new SynthTuneReader(instrument, seed).Read(text, end, out mistake, out mistaken);
    }
}
