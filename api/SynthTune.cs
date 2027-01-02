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
    // 0 for ordinary playing, 1 for staccato and 2 for staccatissimo. Only the last word
    // of a tie can be shortened. Keep the clock and the score on the written durations.
    public int Articulation { get; init; }
    internal double Lead { get; init; }
    internal bool Fast { get; init; }
    internal double Last => (WrittenSeconds ?? Seconds) - Lead;
    internal double Played => Articulation == 0 ? WrittenSeconds ?? Seconds
                                                : Lead + Synthesizer.PlayedTime(this);

    // How long the key was down, if the piano pedal kept it sounding longer.
    public double? WrittenSeconds { get; init; }

    internal bool IsPianoRun => Instrument == SynthRecipe.PianoName &&
                                Pitches.Any(p => p.Frequency != p.EndFrequency);


    // PIANO RUN
    // The keyboard and the hammers follow the same hand. It gathers speed going up and
    // eases off coming down. "Weight" is the pressure on each key, strongest at the top.
    // Start the random numbers at the time of the sweep so repeats differ, but two runs
    // played together in thirds still move as one hand.
    // A tie onto another glide leaves the hand on that key, without a second strike.
    //
    internal IEnumerable<(double Start, int Key, double Weight)> PianoRun(int? seed) {
        int last = -1;
        foreach(SynthPitch pitch in Pitches) {
            int first = SynthTuneReader.ToKey(pitch.Frequency);
            int end = SynthTuneReader.ToKey(pitch.EndFrequency);
            if(first != last) yield return (pitch.Start, first, first > end ? 1.12 : 0.95);
            last = end;
            if(first == end) continue;

            int step = Math.Sign(end - first);
            var keys = new List<int>();
            for(int key = first + step; key != end; key += step) {
                if(key % 12 is 0 or 2 or 4 or 5 or 7 or 9 or 11) keys.Add(key);
            }
            keys.Add(end);
            ulong onset = 1 + (ulong)Math.Round(pitch.Start * Synthesizer.Rate);
            var hand = new SynthRandom(SynthTuneReader.Reseed(onset, seed));
            double curve = (step > 0 ? 0.28 : -0.16) + 0.06 * hand.Noise();
            double span = pitch.End - pitch.Start;
            // Move a strike by at most a fraction of a key, even in the fastest runs.
            double jitter = Math.Min(0.15, 0.012 * (keys.Count + 1) / span);
            for(int i = 0; i < keys.Count; i++) {
                double at = (i + 1 + jitter * hand.Noise()) / (keys.Count + 1);
                at += curve * at * (1 - at);
                double across = (i + 1.0) / keys.Count;
                double height = step > 0 ? across : 1 - across;
                double weight = 0.73 + 0.27 * height * height + 0.16 * hand.Noise();
                if(keys[i] == end) weight = step > 0 ? 1.14 : 0.94;
                yield return (pitch.Start + at * span, keys[i], weight);
            }
        }
    }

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
    public bool IsControl => Text is "!" or "!!" or "!0" or
                                     SynthTune.TempoRamp or SynthTune.VolumeRamp or
                                     SynthTune.PanRamp or SynthTune.ForceRamp or
                                     SynthTune.ShiftRamp or ['p', 'e', 'd', '=', ..] or
                                     ['t' or 'm' or 'r' or 'a' or 'd' or 'v' or 'p' or 'f' or
                                      's' or 'u' or 'i' or 'k' or 'h', '=', ..];

    // The pedal and pan start with the same letter. Only the pedal has a longer name.
    public char Setting => Text is ['p', 'e', 'd', '=', ..] ? 'P' : Text.FirstOrDefault();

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


// SYNTH TONE
// A pitch as written, its key, and the index in SynthTune.Notes of the strike that plays it.
// Tied pitches share a strike. "Glide" is the written target of a glide, or null.
//
public record SynthTone(string Name, int Key, int Note, string Glide, int EndKey);


// SYNTH PART
// Part "Index" (from 0) of several that start together. Each time the braces are played has its
// own "Group". "EndToken" is the | or } where more could be written. "End" is when this part
// ends in seconds, and "GroupEnd" when all its companions have ended too.
//
public class SynthPart(int group, int index, SynthToken open, SynthToken endToken,
                       double start, Fraction place) {
    public int Group { get; } = group;
    public int Index { get; } = index;
    public SynthToken Open { get; } = open;
    public SynthToken EndToken { get; } = endToken;
    public double Start { get; } = start;
    public double End { get; internal set; }
    public double GroupEnd { get; internal set; }
    public Fraction Place { get; } = place;
    public Fraction EndPlace { get; internal set; }
}


// SYNTH REPEAT
// "Time" of "Count", from 1. An inner repeat has a separate "Group" each time the outer one
// plays, but always the same opening "Token".
//
public record SynthRepeat(SynthToken Token, int Count, int Time, bool IsVaried, int Group);


// SYNTH RAMP
// The two words of a ramp, when they take effect in seconds, and the values at its ends.
//
public record SynthRamp(SynthToken Token, SynthToken Target, double Start, double End,
                        double From, double To, IReadOnlyList<SynthPart> Parts);


// SYNTH PEDAL
// One instruction for the piano pedal, or the closing brace that restores a previous setting.
// A change lifts the pedal and puts it down again at "Time", in seconds.
//
public record SynthPedal(SynthToken Token, string Value, double Time,
                         IReadOnlyList<SynthPart> Parts);


// SYNTH WORD
// When a note, a chord or a rest, "Token", is played, from "Start" to "End", in seconds. What
// repeats has one of these for each time. Music also keeps its notation. "Place" and "Length"
// are in quarter notes on this word's own clock, and "Bar" is 0 for a pickup. The parts and
// repeats start with the outermost. "Settings" has the words in effect by SynthToken.Setting,
// leaving out defaults.
//
public record SynthWord(SynthToken Token, double Start, double End) {
    public Fraction Place { get; internal init; }
    public Fraction Length { get; internal init; }
    public Meter Meter { get; internal init; }
    public KeySignature Signature { get; internal init; }
    public SynthClock Clock { get; internal init; }
    public int Bar { get; internal init; }
    public string Instrument { get; internal init; }
    public bool IsFree { get; internal init; }
    public bool IsWait { get; internal init; }
    public bool IsPicked { get; internal init; }
    public int Articulation { get; internal init; }
    public bool IsTied { get; internal init; }
    public IReadOnlyList<SynthTone> Tones { get; internal init; } = [];
    public IReadOnlyList<SynthPart> Parts { get; internal init; } = [];
    public IReadOnlyList<SynthRepeat> Repeats { get; internal init; } = [];
    public IReadOnlyDictionary<char, SynthToken> Settings { get; internal init; }
    internal IReadOnlyDictionary<char, SynthToken> Restored { get; init; }

    // The word to select for a setting, including a closing brace that brought it back.
    public SynthToken SetBy(char setting) =>
        Restored?.GetValueOrDefault(setting) ?? Settings?.GetValueOrDefault(setting);
}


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
    public static readonly IReadOnlyList<string> Hands = ["auto", "l", "r"];
    public static readonly IReadOnlyList<string> PedalValues = ["off", "on", "change", "bar"];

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

    public IReadOnlyList<SynthWord> Words { get; }
    public IReadOnlyList<SynthRamp> Ramps { get; internal init; } = [];
    public IReadOnlyList<SynthPedal> Pedals { get; internal init; } = [];
    public int? Seed { get; internal init; }


    // CONSTRUCTOR
    // Is for SynthTuneReader, which knows all of these.
    //
    internal SynthTune(IReadOnlyList<SynthNote> notes,
                       IReadOnlyList<IReadOnlyList<SynthSpan>> volumes,
                       IReadOnlyList<IReadOnlyList<SynthSpan>> pans,
                       IReadOnlyList<IReadOnlyList<SynthSpan>> forces, double seconds,
                       IReadOnlyDictionary<int, double> lengths, IReadOnlyList<SynthWord> words) {
        (Notes, Volumes, Pans, Forces) = (notes, volumes, pans, forces);
        (Seconds, Lengths, Words) = (seconds, lengths, words);
    }


    // TAKE PART
    // Returns only the notes that "instrument" plays, when they are played in the whole.
    //
    internal SynthTune TakePart(string instrument) {
        return new SynthTune(Notes.Where(note => note.Instrument == instrument).ToList(), Volumes,
                             Pans, Forces, Seconds, Lengths, Words) { Bars = Bars, Seed = Seed };
    }


    // FIND KEYS
    // Returns the keys that are down on a piano that plays this, "time" seconds into it. A note
    // that glides goes from key to key. If "hits" isn't null, it is a list from SynthRecipe,
    // and these are the ones of it that are hit then. For a selection of staves, "notes" has
    // the indices in Notes of the strikes that are heard.
    //
    public IReadOnlyList<int> FindKeys(double time, IReadOnlyList<string> hits,
                                       IReadOnlySet<int> notes = null) {
        return Notes.Where((note, index) => {
            if(SynthRecipe.FindHits(note.Instrument) != hits) return false;
            double held = note.Played;
            double end = note.Start + held -
                         (note.Articulation == 0 && !note.IsPianoRun
                             ? Math.Min(KeyUp, held * MostKeyUp) : 0);
            return time >= note.Start && time < end && (notes is null || notes.Contains(index));
        }).Select(note => {
            if(note.IsPianoRun) return note.PianoRun(Seed).Last(key => key.Start <= time).Key;
            SynthPitch pitch = note.Pitches.LastOrDefault(pitch => pitch.Start <= time,
                                                          note.Pitches[0]);
            return SynthTuneReader.ToKey(pitch.At(time));
        }).Distinct().Order().ToList();
    }


    // FIND INSTRUMENTS
    // Returns the names of the instruments that play "time" seconds into it. Notes that follow each
    // other leave no gap. "notes" is as for FindKeys.
    //
    public IReadOnlyList<string> FindInstruments(double time, IReadOnlySet<int> notes = null) {
        return Notes.Where((note, i) => time >= note.Start && time < note.Start + note.Seconds &&
                                        (notes is null || notes.Contains(i)))
                    .Select(note => note.Instrument).Distinct().ToList();
    }


    // FIND WORDS
    // Returns the notes, the chords and the rests in the text that this has got to, "time" seconds
    // into it, from the first in the text to the last. Parts that are played together each have
    // one. With a selection of "notes" as for FindKeys, only words with at least one of
    // those strikes count, including what is tied to it.
    //
    public IReadOnlyList<SynthToken> FindWords(double time, IReadOnlySet<int> notes = null) {
        return Words.Where(word => time >= word.Start && time < word.End)
                    .Where(word => notes is null || word.Tones.Any(t => notes.Contains(t.Note)))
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
