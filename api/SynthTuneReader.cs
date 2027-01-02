// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Reads the notation for the notes of synthesized sounds, such as "t=90 d=8 C4 (E4 G4):2~",
// keeping what is heard and, for music, how to write it in a score.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;


// SYNTH TUNE READER
// Reads one tune. This is the only thing that decides what is wrong with the notes of a recipe. Its
// methods return a sentence that says what that is, or null if nothing is. "instrument" is the name
// of the one that plays, up to the first i=, or SynthRecipe.MusicName if none does until then. In
// them, "hits" are the names that the instrument has in place of notes, of drums, foley or the
// weather, which can't be tied or glide, or null if it has notes. "seed" changes what is left to
// chance, unless it is null.
//
class SynthTuneReader(string instrument, int? seed) {
    internal const int DefaultTempo = 120, MostLevel = 100;

    // The most that a volume for single sounds can be, and a percentage of the usual volume or
    // force.
    const int MostOwn = 200;

    // For foley and weather, so that a tick is a second.
    internal const int DefaultTicks = 60;

    // Not the most, so that one can be harder than the others.
    internal const int DefaultForce = 70;

    // The spread of a force that is left to chance without a range, such as f=50?.
    const int DefaultForceSpread = 10;

    // The most that a hit can be early or late, as a percentage of its length. With more, one could
    // land after the next.
    const int MostUneven = 50;

    // The most that a voice can be higher or lower, in semitones, and the spread of that if it is
    // left to chance without a range, such as s=0?.
    const int MostShift = 12, DefaultShiftSpread = 1;

    // What tells the random number for the pitch of a voice from the one for its force, or a hard
    // hit would always be a high one too.
    const ulong ShiftChance = 's';

    // How much longer the beat is at the end of a phrase with a rubato of 100, which is about as
    // far as a player would go, and the most that the rubato can be.
    const double FullRubato = 0.35;
    const int MostRubato = 200;

    // The most beats that a bar can have, and the most that the accents can be.
    const int MostBeats = 32, MostAccent = 100;

    // Each tone takes some milliseconds to make.
    const int MostTones = 1000;

    // How many words there can be once everything that repeats is written out, as a few letters can
    // stand for more than there is time for.
    const int MostItems = 20000;

    // A loop that is shorter than this would only be a buzz.
    const double LeastSeconds = 0.025;

    // Two parts that end this close to each other, in seconds, end together.
    const double SameTime = 1e-9;

    static readonly Regex Event = new(@"^(\([^()]*\)|[^:~!()]+)(?::([^~!]*))?(~|!!?|!0)?$");
    static readonly Regex Length =
        new(@"^([1-9][0-9]*)(?:(\.+)|(t)|\*([1-9][0-9]*)(?:/([1-9][0-9]*))?)?$");
    static readonly Regex Ticks = new(@"^([0-9]+)(?:\.([0-9]+))?$");
    static readonly Fraction Tick = new(1, 1);
    static readonly Regex MixedLength =
        new(@"^[1-9][0-9]*(\.+[t*]|t[.t*]|\*[0-9]+(?:/[0-9]+)?[.t*])");
    static readonly Regex RubatoValue = new("^(?:0|([0-9]+)/([1-9][0-9]*))$");
    static readonly Regex MeterValue = new("^([1-9][0-9]*)/(2|4|8|16)$");
    static readonly Regex AccentValue =
        new("^([0-9]+)(?:/((?:[1-9][0-9]*&?|&)(?:,(?:[1-9][0-9]*&?|&))*))?$");
    static readonly Regex Positive = new("^[1-9][0-9]*$");

    // What tells that a length or a force is left to chance, as in 1..4 and 20..40..90?10?50, and
    // what is between the numbers of its range. The first of three dots belongs to a dotted length.
    static readonly Regex Chance = new(@"\?|\.\.[-+]?[0-9]");
    static readonly Regex Between = new(@"\.\.(?=[-+]?[0-9])");
    static readonly Regex ShiftValue = new(@"^[-+]?[0-9]+(?:\.[0-9]+)?$");
    static readonly Regex Skewness = new("^[-+]?[0-9]+$");
    const int MostSkew = 100;

    // How many steps there are from one end of a range to the other, for one that is exact.
    const int RangeSteps = 1000;

    // ODDS
    // How likely each place in a range is, where 0 is its start and 1 its end: a bell with its peak
    // at "Middle", which is cut off at both ends. "Spread" is its standard deviation if "Skew" is
    // 0. If that is above 0, up to 1, the bell is a lognormal one, with its longer tail towards the
    // end, and if it is below, towards the start.
    //
    record Odds(double Middle, double Spread, double Skew) {
        // The spread if none is given, which leaves 2.5 of them on each side of the middle.
        public const double DefaultSpread = 0.2;

        // How far out the bell is followed, in standard deviations, and in how many steps.
        const double Farthest = 5;
        const int Steps = 1000;


        // PICK
        // Returns the place for "chance", which is from 0 to 1. All of them are as likely as the
        // bell says if every chance is.
        //
        public double Pick(double chance) {
            // The places are those of a normal distribution, z, once it is stretched.
            double from = Math.Clamp(Unstretch(Skew < 0 ? 1 : 0), -Farthest, Farthest);
            double to = Math.Clamp(Unstretch(Skew < 0 ? 0 : 1), -Farthest, Farthest);
            double step = (to - from) / Steps;
            double[] weights = Enumerable.Range(0, Steps).Select(i => {
                double z = from + (i + 0.5) * step;
                return Math.Exp(-z * z / 2);
            }).ToArray();
            double left = chance * weights.Sum();
            int at = 0;
            while(at < Steps - 1 && left >= weights[at]) left -= weights[at++];
            return Math.Clamp(Stretch(from + (at + left / weights[at]) * step), 0, 1);
        }

        double Stretch(double z) {
            double s = Math.Abs(Skew);
            return s == 0 ? Middle + Spread * z
                : Middle + Math.Sign(Skew) * Spread * (Math.Exp(s * z) - Math.Exp(-s * s)) / s;
        }

        // Does the opposite. Nothing is before the start of a lognormal bell.
        double Unstretch(double place) {
            double s = Math.Abs(Skew), away = (place - Middle) / Spread;
            if(s == 0) return away;
            double power = Math.Sign(Skew) * away * s + Math.Exp(-s * s);
            return power > 0 ? Math.Log(power) / s : double.NegativeInfinity;
        }
    }

    // ITEM
    // A word of the notation or, if "Parts" isn't null, everything from a { to its }, with a | in
    // it. What repeats isn't one of these, but is written out, each time with its { and } around it
    // if anything is set in it. "Number" is the place of its word in the text, and
    // "Copy" tells the copies apart that repeats with a ? make, or is 0. What is left to chance
    // comes only from those, so the copies of any other repeat are all the same.
    //
    record Item(SynthToken Token, List<List<Item>> Parts = null) {
        public string Text => Token.Text;

        // Whether it is no word, but the place that Probe is about.
        public bool IsProbe => Text == "";
        public int Number { get; init; }
        public ulong Copy { get; init; }
        public List<SynthToken> Ends { get; } = Parts is null ? null : [];
        public IReadOnlyList<SynthRepeat> Repeats { get; init; } = [];
    }

    // SCALE
    // What there is to know about the volume, the pan or the force, which are read in the same way.
    // "What" is its name, "Ramp" what starts a ramp of it, "Example" one that ends it, and "Value"
    // its values, from "Least" up. "Spans" gets what is read.
    //
    record Scale(string What, string Ramp, string Example, int Least, Regex Value) {
        public List<List<SynthSpan>> Spans { get; } = [];
    }

    // LEVEL
    // The volume, the pan or the force where a part has been read up to: its value, since when it
    // has been that or has been ramping from it, and which of the lists of spans it is written to.
    // "IsFixed" is whether a ramp of it started outside this part, which then can't set its own.
    //
    class Level {
        public double Value, Start;

        // Where the last ramp started, also if that was outside this part.
        public double RampStart;
        public bool IsRamping, IsFixed;
        public int Index;

        // What started the ramp, if there is one.
        public SynthToken Ramp;

        public Level Copy() => (Level)MemberwiseClone();
    }

    // SHIFTS
    // What is picked from for how many semitones higher the voice in each hit is: from "Least" to
    // "Most", or from all that the voice can do if "HasRange" is false. The others are as for Odds,
    // but in semitones. Without a "Spread", all of them are as likely, and if that is 0, it is the
    // usual one. "Token" is the word that sets this.
    //
    record Shifts(SynthToken Token, bool HasRange, double Least, double Most, double Middle,
                  double? Spread, double Skew);

    // OWN
    // What only one sound has in place of the volume, the pan or the force of the others: "Value",
    // or a percentage of theirs if "IsPercent" is true. Forces that are left to chance are picked
    // from "Forces" instead, and voices always from "Shifts", which are as in State.
    //
    record Own(double Value, bool IsPercent = false,
               (long Least, long Most, Odds Odds)? Forces = null, Shifts Shifts = null);

    // STATE
    // What is in effect where a part has been read up to. Each part starts with a copy of what is
    // in effect around it, and whatever it changes is only for itself. So is what is set each time
    // that something repeats.
    //
    class State {
        // The name of the one that plays, or null if none has been set.
        public string Instrument;
        public IReadOnlyList<string> Hits => SynthRecipe.FindHits(Instrument);

        public SynthClock Clock = new(Fraction.Zero, 0, DefaultTempo);
        public Fraction Place = Fraction.Zero;
        public Fraction Length = new(1, 1);

        // Whether the tempo is ramping, and whether that started outside this part, which then
        // can't set its own.
        public bool IsTempoRamping, IsTempoFixed;

        public Meter Meter = Meter.Common;
        public KeySignature Signature;

        // The pedal setting is inherited. Each parallel part holds only its own strikes.
        public string Pedal = "off";
        public int Articulation;
        public readonly HashSet<int> Sustained = [];

        // Only for the score. The words of a part share these until a setting changes.
        public IReadOnlyList<SynthPart> Parts = [];
        public IReadOnlyList<SynthRepeat> Repeats = [];
        public Dictionary<char, SynthToken> Settings = [];
        public Dictionary<char, SynthToken> Restored = [];
        public int FirstBar = 1, FirstWord;
        public bool IsFree;

        // How many bars there are in a phrase, if there is any rubato.
        public long PhraseBars = 1;

        public SynthAccent Accent = new(0, null);

        // Whether this is one of several parts that are played together.
        public bool IsInside;

        public Level Volume = new() { Value = MostLevel }, Pan = new(),
                     Force = new() { Value = DefaultForce }, Shift = new();

        // What the force of each hit is picked from, or null if it isn't left to chance.
        // Without any Odds, all of them are as likely.
        public (long Least, long Most, Odds Odds)? Forces;

        // The same for how much higher the voice in each hit is.
        public Shifts Shifts;

        // What single sounds have of their own, by the letter of the setting and the key.
        public Dictionary<(char Setting, int Key), Own> Owns = [];

        // The Copy of all that is around this part, or 0 if no repeat with a ? is.
        public ulong Copy;

        // How early or late a hit can be, as a percentage of its length.
        public long Uneven;

        // The last note or chord, as it is written, if something has to be tied to it, and the keys
        // that are held in it, each with the index of its note.
        public SynthToken Tied;
        public bool IsTiedGlide;
        public List<(int Key, int Note)> Held = [];

        public double Seconds => Clock.SecondsAt(Place);

        // What has been set since the last { of something that repeats, or the start of the
        // part, by SynthToken.Setting.
        public HashSet<char> Changed = [];

        // A closing brace can be the source of a setting, even when it goes back to the
        // default and there is no corresponding word. Earlier words keep their own sources.
        public void Restore(IEnumerable<char> settings, SynthToken close) {
            Restored = new(Restored);
            foreach(char setting in settings) Restored[setting] = close;
        }


        // ENTER
        // Is for the { of something that repeats. Returns what is in effect, for Leave. As in
        // parts, a ramp that is going on can't be ended in there.
        //
        public State Enter() {
            State around = Fork();
            foreach(Level level in new[] { Volume, Pan, Force, Shift }) {
                level.IsFixed |= level.IsRamping;
            }
            IsTempoFixed |= IsTempoRamping;
            Owns = new(Owns);
            Changed = [];
            return around;
        }

        // Returns one whose levels can be changed apart from the ones here.
        public State Fork() {
            var copy = (State)MemberwiseClone();
            (copy.Volume, copy.Pan) = (Volume.Copy(), Pan.Copy());
            (copy.Force, copy.Shift) = (Force.Copy(), Shift.Copy());
            return copy;
        }
    }

    readonly List<SynthNote> notes = [];
    readonly Scale volume = new("volume", SynthTune.VolumeRamp, "v=100", 0, new("^()([0-9]+)$"));
    readonly Scale pan =
        new("pan", SynthTune.PanRamp, "p=100", -MostLevel, new("^([-+]?)([0-9]+)$"));
    readonly Scale force = new("force", SynthTune.ForceRamp, "f=100", 0, new("^()([0-9]+)$"));
    // Only ReadLevel uses the values of this one, for its ramps. ReadShift reads the rest.
    readonly Scale shift = new("voice", SynthTune.ShiftRamp, "s=2", -MostShift, null);

    // The notes with a voice, each with its hit, its word and which of the spans of "shift" it has,
    // unless it has a value of its own.
    readonly List<(int Note, string Hit, SynthToken Token, int Spans, double? Own)> voices = [];

    // Which spans of each scale never change, by their value.
    readonly Dictionary<(Scale Scale, double Value), int> flats = new();

    // The first word that is about voices, or null if there is none.
    SynthToken firstShift;

    readonly Dictionary<int, double> lengths = new();
    readonly List<SynthWord> words = [];

    // Each copy of a repeat can have repeats of its own. Give these different numbers even
    // though they have the same place in the text.
    readonly Dictionary<(int Group, int Time, int Start), int> repeatGroups = [];
    int partGroups;
    readonly List<SynthRamp> scoreRamps = [];
    readonly List<SynthPedal> pedals = [];
    bool KeepNotation => probe is null && !HasTicks;

    // The word that is being read or, once there is a mistake, the one to blame for it. It is null
    // if no word is.
    SynthToken blamed;

    // How many bars there are up to the last time signature, if there has been any, and whether
    // that can be told.
    double? bars;
    bool areBarsKnown = true;

    // How many items have been gone through.
    int itemCount;

    // What the item that is being read picks by, if it leaves something to chance.
    ulong chance;

    // Whether anything has been.
    bool hasChance;

    // The place in the text that Probe is about, or null, and what is in effect there the first
    // time that it is played, once that has been read.
    int? probe;
    State probed;

    // For each setting that is in a ramp there, by its first letter, how far that has got, and
    // whether it has an end.
    readonly Dictionary<char, (double Value, bool HasEnd)> ramps = [];


    // PROBE
    // Reads the text from the index "from" on, to tell what is in effect at "place", which can't be
    // inside a word. It passes over most mistakes, as the text may not be finished yet. Returns
    // false if there is one that it can't pass over. Afterwards, FindRamp and DescribeSetting are
    // about that place.
    //
    public bool Probe(string text, int from, int place) {
        probe = place;
        List<SynthToken> tokens = SynthTune.FindTokens(text, from);
        int open = tokens.Count(token => token.IsOpen) -
                   tokens.Count(token => token.Text == SynthTune.Close);
        while(open-- > 0) tokens.Add(new SynthToken(text.Length, text.Length, SynthTune.Close));
        State state = Start();
        if(ReadItems(tokens, out List<Item> items) is not null) return false;
        ReadPart(items, state);
        if(probed is null) return false;
        AddRamp(volume, probed.Volume);
        AddRamp(pan, probed.Pan);
        AddRamp(force, probed.Force);
        AddRamp(shift, probed.Shift);
        if(probed.IsTempoRamping || probed.IsTempoFixed) {
            SynthClock clock = probed.Clock;
            bool hasEnd = clock.RampBeats > 0;
            double part = hasEnd ? clock.BeatsTo(probed.Place) / clock.RampBeats : 0;
            ramps['t'] = (hasEnd ? clock.Tempo + part * (clock.EndTempo - clock.Tempo)
                                 : clock.Tempo, hasEnd);
        }
        return true;

        void AddRamp(Scale scale, Level level) {
            if(!level.IsRamping && !level.IsFixed) return;
            SynthSpan span = scale.Spans[level.Index].Find(own => own.Start == level.RampStart);
            bool hasEnd = span is not null && span.End < double.PositiveInfinity;
            double part = hasEnd ? (probed.Seconds - span.Start) / (span.End - span.Start) : 0;
            ramps[scale.Ramp[0]] = (hasEnd ? span.From + part * (span.To - span.From)
                                           : level.Value, hasEnd);
        }
    }

    // Returns how far the ramp of the setting with this first letter has got, and whether it has an
    // end, or null if there is none.
    public (double Value, bool HasEnd)? FindRamp(char setting) {
        return ramps.TryGetValue(setting, out (double, bool) ramp) ? ramp : null;
    }

    // Returns why "word", which sets something, can't be there, or null if it can.
    public string DescribeSetting(string word) {
        return ReadControl(new SynthToken(0, 0, word), probed.Fork());
    }

    // FIND BAR
    // Returns the time signature and the accents at the place that Probe was about, once "words"
    // have set something there too.
    //
    public (Meter Meter, SynthAccent Accent) FindBar(IEnumerable<string> words) {
        State state = probed.Fork();
        foreach(string word in words) ReadControl(new SynthToken(0, 0, word), state);
        return (state.Meter, state.Accent);
    }

    // Returns what is in effect at the start.
    State Start() {
        var state = new State { Instrument = IsMusic ? null : instrument };
        if(HasTicks) state.Clock = new SynthClock(Fraction.Zero, 0, DefaultTicks);
        foreach(Scale scale in new[] { volume, pan, force, shift }) scale.Spans.Add([]);
        return state;
    }


    // READ
    // Reads the text from the index "from" on, as SynthTune.TryParse does. "mistaken" is where the
    // mistake is.
    //
    public SynthTune Read(string text, int from, out string mistake, out SynthToken mistaken) {
        State state = Start();
        mistake = ReadItems(SynthTune.FindTokens(text, from), out List<Item> items);
        if(mistake is null) {
            blamed = null;
            mistake = ReadPart(items, state);
        }
        if(mistake is null) {
            AddSpan(shift, state.Shift, double.PositiveInfinity, state.Shift.Value);
            mistake = ShiftVoices();
        }
        mistaken = mistake is null ? null : blamed;
        if(mistake is null && notes.Sum(note => note.Pitches.Count) > MostTones) {
            mistake = $"There can be at most {MostTones} notes.";
        }
        if(mistake is null && state.Seconds < LeastSeconds) {
            mistake = "The notes are too short to hear.";
        }
        if(mistake is not null) return null;
        AddSpan(volume, state.Volume, double.PositiveInfinity, state.Volume.Value);
        AddSpan(pan, state.Pan, double.PositiveInfinity, state.Pan.Value);
        AddSpan(force, state.Force, double.PositiveInfinity, state.Force.Value);
        return new SynthTune(notes, volume.Spans, pan.Spans, force.Spans, state.Seconds, lengths,
                             words) {
            HasChance = hasChance,
            Bars      = areBarsKnown ? bars + state.Meter.BarsTo(state.Place).ToDouble() : null,
            Ramps     = scoreRamps,
            Pedals    = pedals,
            Seed      = seed,
        };
    }


    // READ ITEMS
    // Puts the parts between brackets together, and writes out what repeats. So everything after
    // this reads a repeat as if the user had copied it.
    //
    string ReadItems(List<SynthToken> tokens, out List<Item> items) {
        items = [];
        // What is around the part that is being read: the items, and those of the { it is in.
        var outer = new Stack<(List<Item> Items, Item Group)>();
        SynthToken last = null;
        int number = 0;
        bool isPassed = false;
        foreach(SynthToken token in tokens) {
            blamed = token;
            if(!isPassed && token.Start >= probe) {
                items.Add(new Item(new SynthToken(0, 0, "")));
                isPassed = true;
            }
            // What is for single sounds doesn't count, so that adding it doesn't change anything
            // that others leave to chance. Nor does an instrument, so that "music, i=piano" is the
            // same as "piano,". A key signature, hand or pedal must leave the picks alone too.
            if(!token.IsOwn &&
               !(token.IsControl && token.Setting is 'i' or 'k' or 'h' or 'P' or '!')) {
                number++;
            }
            switch(token.Text) {
                case SynthTune.Open when last is not null && IsCount(last.Text):
                    return $"There can't be a blank between '{last.Text}' and the {{, as in " +
                           "4{ C4 E4 }.";
                case [.., '{']:
                    if(token.Text != SynthTune.Open && !Positive.IsMatch(CountOf(token.Text))) {
                        return $"The count in '{token.Text}' must be a whole number above 0, as " +
                               "in 4{ C4 E4 }, or 4?{ C4 E4 }.";
                    }
                    var group = new Item(token, [[]]);
                    outer.Push((items, group));
                    items = group.Parts[0];
                    break;
                case SynthTune.Next:
                    if(outer.Count == 0) return "A | can only be between a { and its }.";
                    Item around = outer.Peek().Group;
                    if(around.Token.IsRepeat) {
                        return $"Parts that repeat need a {{ and a }} of their own, as in " +
                               $"{around.Text} {{ C3:1 | E4 G4 }} }}.";
                    }
                    items = [];
                    around.Ends.Add(token);
                    around.Parts.Add(items);
                    break;
                case SynthTune.Close:
                    if(outer.Count == 0) return "There is a } without a { in front of it.";
                    (items, Item closed) = outer.Pop();
                    closed.Ends.Add(token);
                    blamed = closed.Token;
                    if(closed.Parts.Count > 1) {
                        items.Add(closed);
                    } else if(Repeat(closed, items) is string mistake) {
                        return mistake;
                    }
                    break;
                case not null when token.Text.StartsWith(SynthRecipe.SeedStart):
                    return $"The seed in '{token.Text}' must be a whole number of up to 9 " +
                           $"digits, right after the comma, as in [{instrument}, " +
                           $"{SynthRecipe.SeedStart}42 …].";
                case [':' or '~', ..] when last?.Text == SynthTune.Close:
                    return "A length or a tie can't come after a }. Put it after the notes inside.";
                default:
                    items.Add(new Item(token) { Number = number });
                    break;
            }
            last = token;
        }
        if(probe is not null && !isPassed) items.Add(new Item(new SynthToken(0, 0, "")));
        if(outer.Count == 0) return null;
        blamed = outer.Peek().Group.Token;
        return "There is a { without a } after it.";
    }

    static bool HasNotes(List<Item> items) {
        return items.Exists(item => item.Parts is not null || item.Token.IsEvent);
    }

    // Returns the count of a repeat such as 4{ or 4?{, which is 1 for a { without any.
    static string CountOf(string text) {
        return text == SynthTune.Open ? "1" : text[..^(IsVaried(text) ? 2 : 1)];
    }

    static bool IsVaried(string text) => text.EndsWith("?{");

    // Whether it would be a count if a { came right after it.
    static bool IsCount(string text) {
        return text[^1] == '?' ? text.Length > 1 && text[..^1].All(char.IsAsciiDigit)
                               : text.All(char.IsAsciiDigit);
    }

    // Adds what is in "group" to "items", as many times as the count in front of its { says. If
    // anything is set in it, each time is between a { and a }, where ReadPart starts and ends that.
    string Repeat(Item group, List<Item> items) {
        List<Item> part = group.Parts[0];
        if(probe is not null && part.Count == 0) return null;
        if(!HasNotes(part)) return $"There are no notes between '{group.Text}' and its }}.";
        if(part.Exists(item => item.Token.IsControl || item.IsProbe)) {
            part = [new Item(group.Token), ..part, new Item(group.Ends[0])];
        }
        if(!TryReadNumber(CountOf(group.Text), out long count) ||
           count > (MostItems - items.Count) / part.Count) {
            return DescribeTooLong();
        }
        bool varied = IsVaried(group.Text);
        for(int time = 1; time <= count; time++) {
            var repeat = KeepNotation && group.Token.IsRepeat
                ? new SynthRepeat(group.Token, (int)count, time, varied, 0) : null;
            foreach(Item item in part) {
                Item copy = varied ? item with { Copy = Mix(item.Copy, (ulong)time) } : item;
                if(repeat is not null) copy = copy with { Repeats = [repeat, ..item.Repeats] };
                items.Add(copy);
            }
        }
        return null;
    }


    // REPEATS OF
    // The repeats around "item", starting with those around its part. Only now, when the
    // outer repeats have been written out too, can we tell the copies of an inner one apart.
    //
    IReadOnlyList<SynthRepeat> RepeatsOf(Item item, State state) {
        if(item.Repeats.Count == 0) return state.Repeats;
        var path = new List<SynthRepeat>(state.Repeats);
        foreach(SynthRepeat repeat in item.Repeats) {
            SynthRepeat outer = path.LastOrDefault();
            var key = (outer?.Group ?? 0, outer?.Time ?? 0, repeat.Token.Start);
            repeatGroups.TryAdd(key, repeatGroups.Count + 1);
            path.Add(repeat with { Group = repeatGroups[key] });
        }
        return path;
    }

    static string DescribeTooLong() {
        return $"This is too long with everything that repeats. There can be at most {MostTones} " +
               "notes.";
    }


    // READ PART
    // Reads the whole tune or a part of it, with "state" as what is in effect.
    //
    string ReadPart(List<Item> items, State state, bool isInside = false) {
        if(!RuntimeHelpers.TryEnsureSufficientExecutionStack()) {
            return "There are too many { inside each other.";
        }
        if(!HasNotes(items) && probe is null) {
            return isInside ? "There are no notes in one of the parts between { and }."
                 : IsFoley ? "There is nothing to hit, such as woodstep T woodstep."
                 : IsWeather ? "There is no weather, such as rain:4 thunder."
                 : IsMusic ? "There are no notes, such as i=piano C4 E4 G4."
                 : state.Hits is not null ? "There are no drums, such as kick hat snare hat."
                                          : "There are no notes, such as C4 E4 G4.";
        }
        // What was in effect before each { of something that repeats.
        var around = new Stack<State>();
        for(int i = 0; i < items.Count; i++) {
            Item item = items[i];
            if(IsEnter(item)) {
                around.Push(state.Enter());
                continue;
            }
            if(IsLeave(item)) {
                if(KeepNotation) state.Restore(state.Changed, item.Token);
                if(Leave(state, around.Pop(), item.Token) is string wrong) return wrong;
                continue;
            }
            if(item.IsProbe) {
                probed ??= state.Fork();
                continue;
            }
            blamed = item.Token;
            if(++itemCount > MostItems) return DescribeTooLong();
            if(item.Token is { IsControl: true, IsOwn: false }) {
                state.Changed.Add(item.Token.Setting);
            }
            chance = Reseed(Mix(Mix(state.Copy, item.Copy), (ulong)item.Number), seed);
            string mistake =
                item.Parts is not null           ? ReadParts(item, state) :
                item.Text == SynthTune.TempoRamp ? StartTempoRamp(items, i, state) :
                item.Token.IsControl             ? SetControl(item.Token, state)
                                                 : ReadEvent(item, state);
            if(mistake is not null && probe is null) return mistake;
        }
        if(probe is not null) return null;
        if(state.Sustained.Count > 0) LiftPedal(state, state.Seconds);
        if(state.Tied is not null) {
            blamed = state.Tied;
            return $"'{state.Tied.Text}' is tied to nothing. Another note has to come after its ~.";
        }
        return DescribeOpenRamp(volume, state.Volume) ?? DescribeOpenRamp(pan, state.Pan) ??
               DescribeOpenRamp(force, state.Force) ?? DescribeOpenRamp(shift, state.Shift);
    }

    // Whether it is the start or the end of one time that something repeats.
    static bool IsEnter(Item item) => item.Parts is null && item.Token.IsOpen;
    static bool IsLeave(Item item) => item.Parts is null && item.Token.Text == SynthTune.Close;


    // LEAVE
    // Is for the } of something that repeats. Everything that was set in there is again as it was
    // "around" it, just as if it were set to that here. A tie goes on.
    //
    string Leave(State state, State around, SynthToken close) {
        string mistake = LeaveLevel(volume, state.Volume, around.Volume) ??
                         LeaveLevel(pan, state.Pan, around.Pan) ??
                         LeaveLevel(force, state.Force, around.Force) ??
                         LeaveLevel(shift, state.Shift, around.Shift);
        if(mistake is not null) return mistake;
        if(probe is null && state.Tied is not null && state.Instrument != around.Instrument) {
            blamed = state.Tied;
            return $"'{state.Tied.Text}' can't be tied to a note of another instrument, which " +
                   "plays again after the }.";
        }
        if(state.Changed.Contains('t')) {
            state.Clock = new SynthClock(state.Place, state.Seconds, around.Clock.Tempo,
                                         Rubato: state.Clock.Rubato);
        }
        if(state.Changed.Contains('m')) StartMeter(state, around.Meter.Beats, around.Meter.Unit);
        if(state.Changed.Contains('r')) {
            state.PhraseBars = around.PhraseBars;
            StartPhrase(state, around.Clock.Rubato.Amount);
        }
        (state.Instrument, state.Length) = (around.Instrument, around.Length);
        state.Signature = around.Signature;
        state.Articulation = around.Articulation;
        if(state.Pedal != around.Pedal) SetPedal(state, close, around.Pedal);
        (state.Accent, state.Uneven, state.Owns) = (around.Accent, around.Uneven, around.Owns);
        (state.Forces, state.Shifts) = (around.Forces, around.Shifts);
        (state.IsTempoFixed, state.Changed) = (around.IsTempoFixed, around.Changed);
        state.Settings = around.Settings;
        return null;

        string LeaveLevel(Scale scale, Level level, Level before) {
            if(!before.IsRamping &&
               DescribeOpenRamp(scale, level, " before the }") is string open) {
                if(probe is null) return open;
                // It has no end, so nothing after this can be one.
                (level.IsRamping, level.Start) = (false, state.Seconds);
            }
            if(state.Changed.Contains(scale.Ramp[0])) {
                AddSpan(scale, level, state.Seconds, level.Value);
                level.Value = before.Value;
            }
            level.IsFixed = before.IsFixed;
            return null;
        }
    }


    // Whether there is no instrument until an i=.
    bool IsMusic => instrument == SynthRecipe.MusicName;

    // These can't be mixed with anything else, so this is for all of the tune.
    bool IsFoley => instrument == SynthRecipe.FoleyName;
    bool IsWeather => instrument == SynthRecipe.WeatherName;
    bool HasForce => SynthRecipe.HasForce(instrument);
    bool HasTicks => SynthRecipe.HasTicks(instrument);

    // "where" is where it has to end, if that isn't anywhere after it.
    string DescribeOpenRamp(Scale scale, Level level, string where = "") {
        if(!level.IsRamping) return null;
        blamed = level.Ramp;
        return $"The {scale.What} ramp that starts at the last {scale.Ramp} needs an end{where}, " +
               $"such as {scale.Example}.";
    }


    // READ PARTS
    // Reads the parts of the group, which all start at once. What comes after them starts when the
    // longest ends.
    //
    string ReadParts(Item group, State state) {
        if(state.Tied is not null) {
            blamed = state.Tied;
            return $"'{state.Tied.Text}' is tied to a {{, and not to another note.";
        }
        var ends = new List<State>();
        int number = ++partGroups;
        IReadOnlyList<SynthRepeat> repeats = RepeatsOf(group, state);
        foreach(List<Item> part in group.Parts) {
            blamed = group.Token;
            var own = new State {
                Instrument   = state.Instrument,
                Clock        = state.Clock,
                Place        = state.Place,
                Length       = state.Length,
                Meter        = state.Meter,
                Signature    = state.Signature,
                Pedal        = state.Pedal,
                Articulation = state.Articulation,
                FirstBar     = state.FirstBar,
                FirstWord    = words.Count,
                IsFree       = state.IsFree,
                Settings     = state.Settings,
                Restored     = state.Restored,
                Repeats      = repeats,
                PhraseBars   = state.PhraseBars,
                Accent       = state.Accent,
                Volume       = EnterPart(volume, state.Volume, part, state.Seconds),
                Pan          = EnterPart(pan, state.Pan, part, state.Seconds),
                Force        = EnterPart(force, state.Force, part, state.Seconds,
                                         changes: state.Forces is not null),
                Shift        = EnterPart(shift, state.Shift, part, state.Seconds,
                                         changes: state.Shifts is not null),
                Forces       = state.Forces,
                Shifts       = state.Shifts,
                Owns         = new(state.Owns),
                Uneven       = state.Uneven,
                Copy         = group.Copy == 0 ? state.Copy : Mix(state.Copy, group.Copy),
                IsTempoFixed = state.IsTempoFixed || state.IsTempoRamping,
                IsInside     = true,
            };
            if(KeepNotation) {
                var branch = new SynthPart(number, ends.Count, group.Token, group.Ends[ends.Count],
                                           state.Seconds, state.Place);
                own.Parts = [..state.Parts, branch];
            }
            if(ReadPart(part, own, isInside: true) is string mistake) return mistake;
            LeavePart(volume, state.Volume, own.Volume);
            LeavePart(pan, state.Pan, own.Pan);
            LeavePart(force, state.Force, own.Force);
            LeavePart(shift, state.Shift, own.Shift);
            ends.Add(own);
        }

        // Where the longest part ends is exact if it has kept to the tempo around it.
        double end = ends.Max(own => own.Seconds);
        if(KeepNotation) {
            foreach(State own in ends) {
                SynthPart part = own.Parts[^1];
                part.End = own.Seconds;
                part.EndPlace = own.Place;
                part.GroupEnd = end;
                if(own.IsFree && own.Seconds > end - SameTime) state.IsFree = true;
            }
            // A setting may have changed only inside a nested group. Its closing brace is
            // then part of the branch too, and the outer one restores the shared setting.
            var before = state.Restored;
            var nested = ends.SelectMany(own => own.Restored)
                .Where(pair => pair.Value != before.GetValueOrDefault(pair.Key))
                .Select(pair => pair.Key);
            state.Restore(ends.SelectMany(own => own.Changed).Concat(nested), group.Ends[^1]);
        }
        State longest = ends.Where(own => own.Clock == state.Clock)
                            .MaxBy(own => own.Seconds);
        if(longest is not null && longest.Seconds > end - SameTime) {
            CrossBar(state, state.Place, longest.Place);
            state.Place = longest.Place;
        } else {
            // How far into its bar and its phrase this is can't be told, so others start here.
            if(state.Pedal == "bar" && state.Sustained.Count > 0) {
                double line = state.Clock.SecondsAt(NextBar(state, state.Place));
                LiftPedal(state, Math.Min(end, line));
            }
            if(KeepNotation) state.FirstBar = BarAt(ends.MaxBy(own => own.Seconds), true);
            state.Meter = state.Meter with { Start = state.Place };
            if(!state.IsInside) areBarsKnown = false;
            state.Clock = new SynthClock(state.Place, end, state.Clock.Tempo,
                                         Rubato: state.Clock.Rubato with { Start = state.Place });
        }
        return null;
    }


    // Returns what "level" is in "part", which starts at "now". If that sets its own, or "changes"
    // is true, it gets a list of spans for it.
    static Level EnterPart(Scale scale, Level level, List<Item> part, double now,
                           bool changes = false) {
        var own = new Level {
            Value     = level.Value,
            Start     = now,
            RampStart = level.RampStart,
            IsFixed   = level.IsFixed || level.IsRamping,
            Index     = level.Index,
        };
        if(changes ||
           part.Exists(item => item.Token is { IsControl: true, IsOwn: false } &&
                               item.Token.Setting == scale.Ramp[0])) {
            own.Index = scale.Spans.Count;
            scale.Spans.Add([]);
        }
        return own;
    }

    // Finishes the spans of "own", which is what "level" is in a part, if it has its own.
    static void LeavePart(Scale scale, Level level, Level own) {
        if(own.Index != level.Index) AddSpan(scale, own, double.PositiveInfinity, own.Value);
    }


    // The instrument, the tempo, the bars, the rubato, the accents, the length, the volume, the pan,
    // the force and how uneven it is

    // SET CONTROL
    // Remember the word only after ReadControl has accepted it. If it ends a ramp, keep the
    // value from before the change too. A tempo ramp already knows its end when it starts.
    //
    string SetControl(SynthToken token, State state) {
        if(!KeepNotation) return ReadControl(token, state);
        char setting = token.Setting;
        Level level = setting == 'v' ? state.Volume : setting == 'p' ? state.Pan : null;
        bool ramp = level is { IsRamping: true };
        double from = level?.Value ?? 0;
        if(ReadControl(token, state) is string mistake) return mistake;
        if(ramp) {
            scoreRamps.Add(new SynthRamp(level.Ramp, token, level.RampStart, state.Seconds,
                                         from, level.Value, state.Parts));
        }
        if(setting is '!' or 'P' || token.Text[1] == '=') {
            state.Settings = new(state.Settings) { [setting] = token };
            if(state.Restored.ContainsKey(setting)) {
                state.Restored = new(state.Restored);
                state.Restored.Remove(setting);
            }
        }
        return null;
    }


    // READ CONTROL
    // Reads a token that sets something from here on.
    //
    string ReadControl(SynthToken token, State state) {
        string text = token.Text;
        if(token.IsOwn) return ReadOwn(token, state);
        if(IsFoley && text[0] is 't' or 'u' or 'd' && text.Contains(SynthTune.For)) {
            return $"'{text}' can't be for single sounds. Only f=, v=, s= and p= can, as in " +
                   "f=50/slap.";
        }
        if(IsFoley && text[0] is 'f' or 'v' && text.EndsWith(SynthTune.Percent)) {
            return $"'{text}' needs the sounds that it is for, as in {text}/slap, which then " +
                   "have that much of what the others have. For everything, leave out the %.";
        }
        if(text[0] == 'f' && !HasForce) {
            return $"'{text}' is only for {SynthRecipe.FoleyName} and {SynthRecipe.WeatherName}. " +
                   "How loud something is is set with v=, as in v=50.";
        }
        if(text[0] == 'u' && !IsFoley) {
            return $"'{text}' is only for {SynthRecipe.FoleyName}. When something starts is set " +
                   "with the rests and the lengths in front of it, as in T:0.5.";
        }
        if(text[0] == 's' && !IsFoley) {
            return $"'{text}' is only for the voices of {SynthRecipe.FoleyName}. How high a " +
                   "whole sound is can be set with a pitch after the ], as in pitch=2.";
        }
        if(text[0] == 'a' && HasForce) {
            string what = IsFoley ? "hard something is hit" : "strong the weather is";
            return $"'{text}' can't be used for {instrument}. How {what} is set with f=, as in " +
                   "f=50.";
        }
        if(token.Setting == '!') {
            if(HasTicks) return $"'{text}' is only for music and drums.";
            state.Articulation = ArticulationOf(text);
            return null;
        }
        if(token.Setting is 'h' or 'P') {
            if(HasTicks) return $"'{text}' is only for music.";
            if(token.Setting == 'h') {
                return SynthTune.Hands.Contains(text[2..]) ? null
                    : $"The hand in '{text}' must be h=l, h=r or h=auto.";
            }
            if(!SynthTune.PedalValues.Contains(text[4..])) {
                return $"The piano pedal in '{text}' must be ped=on, ped=off, ped=change or " +
                       "ped=bar.";
            }
            if(probe is null) SetPedal(state, token, text[4..]);
            return null;
        }
        return text[0] switch {
            'i' => SetInstrument(text, state),
            't' => SetTempo(text, state),
            'm' => SetMeter(text, state),
            'k' => SetKey(text, state),
            'r' => SetRubato(text, state),
            'a' => SetAccent(text, state),
            'd' => ReadLength(text[2..], text, out state.Length),
            'v' => ReadLevel(token, volume, state.Volume, state.Seconds),
            'f' => ReadForce(token, state),
            's' => ReadShift(token, state),
            'u' => ReadUneven(text, state),
            _   => ReadLevel(token, pan, state.Pan, state.Seconds),
        };
    }


    // SET INSTRUMENT
    // Reads something such as i=music-box, and has that play from here on, or i=default, which goes
    // back to the one in front of the comma.
    //
    string SetInstrument(string text, State state) {
        if(HasForce || SynthRecipe.HasForce(text[2..])) {
            string alone = HasForce ? instrument : text[2..];
            return $"'{text}' can't be used {(HasForce ? $"for {alone}" : "here")}, as {alone} " +
                   "can't be mixed with instruments in one sound. Use two sounds, and play the " +
                   "first with under.";
        }
        bool isDefault = text[2..] == SynthRecipe.DefaultName;
        if(isDefault && IsMusic) {
            return $"There is no default instrument for '{text}' to go back to. Put one in place " +
                   $"of '{instrument}', as in [{SynthRecipe.PianoName}, C4], or name one here.";
        }
        if((isDefault ? instrument : SynthRecipe.FindInstrument(text[2..])) is not string next) {
            return $"There is no instrument for '{text}'. The choices are " +
                   $"{string.Join(", ", SynthRecipe.Mixable)}, and {SynthRecipe.DefaultName} " +
                   "for the one in front of the comma.";
        }
        if(state.Tied is not null && next != state.Instrument) {
            blamed = state.Tied;
            return $"'{state.Tied.Text}' can't be tied to a note of another instrument, which " +
                   $"'{text}' starts.";
        }
        state.Instrument = next;
        return null;
    }


    // READ FORCE
    // Reads a token that sets the force, or starts a ramp of it, or has each hit from here on pick
    // its own, such as f=20..90 or f=50?.
    //
    string ReadForce(SynthToken token, State state) {
        string text = token.Text;
        if(!Chance.IsMatch(text)) {
            state.Forces = null;
            return ReadLevel(token, force, state.Force, state.Seconds);
        }
        if(ReadForces(text[2..], text, MostLevel, out var forces) is string mistake) return mistake;
        state.Forces = forces;
        // A ramp can end here or start next, so this picks one too.
        return ReadLevel(token with { Text = $"f={PickForce(forces)}" }, force, state.Force,
                         state.Seconds);
    }


    // READ FORCES
    // Reads what forces are picked from, "value", which is in "text", and is from 0 to "limit".
    //
    static string ReadForces(string value, string text, long limit,
                             out (long Least, long Most, Odds Odds) result) {
        result = default;
        string mistake = ReadRange(value, text, "f=20..90", false, out string[] range,
                                   out string spread, out double skew);
        if(mistake is not null) return mistake;
        var forces = new long[range.Length];
        for(int i = 0; i < range.Length; i++) {
            if(!TryReadNumber(range[i], out forces[i]) || forces[i] > limit) {
                return $"The forces in '{text}' must be whole numbers from 0 to {limit}, " +
                       "as in f=20..90.";
            }
        }
        long width = 0;
        if(!string.IsNullOrEmpty(spread) &&
           (!TryReadNumber(spread, out width) || width is < 1 or > MostLevel)) {
            return $"The spread in '{text}', after its ?, must be a whole number from 1 to " +
                   $"{MostLevel}, as in f=20..90?10.";
        }
        // With only a middle, it can be any force there is.
        long least = 0, most = limit;
        bool hasRange = forces.Length > 1;
        if(hasRange) {
            (least, most) = (Math.Min(forces[0], forces[^1]), Math.Max(forces[0], forces[^1]));
        }
        Odds odds = null;
        if(spread is not null) {
            // Each force has the numbers that are rounded to it.
            double count = most - least + 1, middle = (least + most) / 2.0;
            if(forces.Length != 2) middle = forces[forces.Length / 2];
            if(middle < least || middle > most) return DescribeOutside(text);
            if(width == 0 && !hasRange) width = DefaultForceSpread;
            odds = new Odds((middle - least + 0.5) / count,
                            width > 0 ? width / count : Odds.DefaultSpread, skew);
        }
        result = (least, most, odds);
        return null;
    }

    // Returns one of the forces. "purpose" is as for Pick.
    long PickForce((long Least, long Most, Odds Odds) forces, ulong purpose = 0) {
        (long least, long most, Odds odds) = forces;
        return Math.Min(most, least + (long)(Pick(odds, purpose) * (most - least + 1)));
    }


    // READ SHIFT
    // Reads a token that sets how many semitones higher the voices are, or starts a ramp of that,
    // or has each voice from here on pick its own, such as s=-1..1 or s=0?.
    //
    string ReadShift(SynthToken token, State state) {
        string text = token.Text;
        firstShift ??= token;
        if(text == SynthTune.ShiftRamp) {
            state.Shifts = null;
            return ReadLevel(token, shift, state.Shift, state.Seconds);
        }
        if(state.Shift.IsFixed) return DescribeFixed(text, shift.What);
        if(!Chance.IsMatch(text)) {
            state.Shifts = null;
            return TryReadShift(text[2..], out double value)
                ? SetLevel(text, shift, state.Shift, state.Seconds, value) : DescribeShift(text);
        }
        if(ReadShifts(text[2..], token, out Shifts shifts) is string mistake) return mistake;
        state.Shifts = shifts;
        // A ramp can end here or start next, so this picks one too.
        return SetLevel(text, shift, state.Shift, state.Seconds,
                        PickShift(shifts, shifts.Least, shifts.Most));
    }

    static string DescribeShift(string text) {
        return $"The voice in '{text}' must be a number of semitones from -{MostShift} to " +
               $"{MostShift}, such as 2 or -0.5.";
    }


    // READ SHIFTS
    // Reads what the semitones are picked from, "value", which is in "token".
    //
    static string ReadShifts(string value, SynthToken token, out Shifts result) {
        string text = token.Text;
        result = null;
        string mistake = ReadRange(value, text, "s=-1..1", false, out string[] range,
                                   out string spread, out double skew);
        if(mistake is not null) return mistake;
        var shifts = new double[range.Length];
        for(int i = 0; i < range.Length; i++) {
            if(!TryReadShift(range[i], out shifts[i])) {
                return $"The voices in '{text}' must be numbers of semitones from -{MostShift} " +
                       $"to {MostShift}, as in s=-1..1.";
            }
        }
        double width = 0;
        if(!string.IsNullOrEmpty(spread) &&
           (!TryReadShift(spread, out width) || width <= 0)) {
            return $"The spread in '{text}', after its ?, must be a number of semitones above 0, " +
                   $"up to {MostShift}, as in s=-3..3?1.";
        }
        bool hasRange = shifts.Length > 1;
        (double least, double most) = hasRange
            ? (Math.Min(shifts[0], shifts[^1]), Math.Max(shifts[0], shifts[^1]))
            : (-MostShift, MostShift);
        double middle = shifts.Length == 2 ? (least + most) / 2 : shifts[shifts.Length / 2];
        if(middle < least || middle > most) return DescribeOutside(text);
        if(width == 0 && !hasRange) width = DefaultShiftSpread;
        result = new Shifts(token, hasRange, least, most, middle, spread is null ? null : width,
                            skew);
        return null;
    }

    static bool TryReadShift(string text, out double value) {
        value = 0;
        return ShiftValue.IsMatch(text) &&
               double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture,
                               out value) && Math.Abs(value) <= MostShift;
    }

    double PickShift(Shifts shifts, double least, double most, ulong purpose = ShiftChance) {
        double all = most - least;
        if(all == 0) return least;
        Odds odds = shifts.Spread is not double spread ? null
            : new Odds((shifts.Middle - least) / all,
                       spread > 0 ? spread / all : Odds.DefaultSpread, shifts.Skew);
        double picked = Math.Round(least + Pick(odds, purpose) * all, 2);
        return Math.Clamp(picked, least, most);
    }


    // PICK SHIFT
    // Has the hits that start at "start" pick how much higher their voices are, if that is left to
    // chance and any of them has one. Returns what is wrong, or null if nothing is. What could be
    // picked is checked and not what is, or only another seed would show the mistake. Sounds with
    // a value of their own don't count.
    //
    string PickShift(List<int> keys, double start, State state) {
        if(state.Shifts is not Shifts shifts) return null;
        (double least, double most) = (shifts.Least, shifts.Most);
        bool hasVoice = false;
        foreach(int key in keys) {
            string hit = SynthRecipe.Foley[key];
            if(SynthRecipe.FindVoice(hit) is not (double, double) limits) continue;
            if(state.Owns.ContainsKey(('s', key))) continue;
            hasVoice = true;
            (double lowest, double highest) = limits;
            if(!Fits(shifts, limits)) {
                blamed = shifts.Token;
                return DescribeVoice(hit, lowest, highest);
            }
            if(!shifts.HasRange) {
                (least, most) = (Math.Max(least, lowest), Math.Min(most, highest));
            }
        }
        if(!hasVoice) return null;
        AddSpan(shift, state.Shift, start, state.Shift.Value);
        state.Shift.Value = PickShift(shifts, least, most);
        return null;
    }

    // Whether a voice with these limits can have whatever is picked. Without a range, only the
    // middle counts, as the rest is cut off at the limits.
    static bool Fits(Shifts shifts, (double Least, double Most) limits) {
        return shifts.HasRange
            ? shifts.Least >= limits.Least && shifts.Most <= limits.Most
            : shifts.Middle >= limits.Least && shifts.Middle <= limits.Most;
    }

    static string DescribeVoice(string hit, double least, double most) {
        return string.Create(CultureInfo.InvariantCulture,
            $"The voice of {hit} can only be from {least} to {most} semitones higher.");
    }


    // SHIFT VOICES
    // Gives each note with a voice what s= says there. Returns what is wrong, or null if nothing
    // is. This has to wait until the end of every ramp is known.
    //
    string ShiftVoices() {
        if(firstShift is not null && voices.Count == 0) {
            blamed = firstShift;
            string[] names = SynthRecipe.Voices.Intersect(SynthRecipe.ShownFoley).ToArray();
            return $"'{firstShift.Text}' is only for what has a voice, and nothing here does." +
                   (names.Length == 0 ? "" : $" The choices are {string.Join(", ", names)}.");
        }
        foreach((int note, string hit, SynthToken token, int spans, double? own) in voices) {
            double value = own ?? Synthesizer.LevelAt(shift.Spans[spans], notes[note].Start);
            (double least, double most) = SynthRecipe.FindVoice(hit).Value;
            if(value < least || value > most) {
                blamed = token;
                return DescribeVoice(hit, least, most);
            }
            notes[note] = notes[note] with { Shift = value };
        }
        return null;
    }


    // READ OWN
    // Reads a token that sets something only for some sounds, such as f=50/slap or
    // v=80%/slap,knock, or has them follow the others again, such as f=/slap. A ramp from outside
    // doesn't matter to it, as it doesn't change what the others have.
    //
    string ReadOwn(SynthToken token, State state) {
        string text = token.Text, value = text[2..text.IndexOf(SynthTune.For)];
        char setting = text[0];
        if(!IsFoley) return $"'{text}' is only for the sounds of {SynthRecipe.FoleyName}.";
        var keys = new List<int>();
        foreach(string name in token.Sounds) {
            if(SynthRecipe.ReadKey(name, SynthRecipe.Foley) is not int key) {
                return $"'{text}' needs the names of sounds after the /, with commas and no " +
                       $"blanks, as in {text[..2]}{value}/slap,knock. The choices are " +
                       $"{string.Join(", ", SynthRecipe.ShownFoley)}.";
            }
            if(setting == 's' && SynthRecipe.FindVoice(name) is null) {
                return $"'{text}' is only for what has a voice, and {name} has none.";
            }
            keys.Add(key);
        }
        if(value == "") {
            foreach(int key in keys) state.Owns.Remove((setting, key));
            return null;
        }
        bool isPercent = value.EndsWith(SynthTune.Percent);
        if(isPercent && setting is 's' or 'p') {
            return $"'{text}' can't be a percentage. Only f= and v= can.";
        }
        if(isPercent) value = value[..^1];
        string mistake = setting switch {
            'f' => ReadOwnForce(value, isPercent, text, out Own force) ?? Set(force),
            's' => ReadOwnShift(value, token, out Own shift) ?? Set(shift),
            _   => ReadOwnLevel(value, isPercent, text, out Own level) ?? Set(level),
        };
        return mistake;

        string Set(Own own) {
            foreach(int key in keys) state.Owns[(setting, key)] = own;
            return null;
        }
    }

    static string ReadOwnForce(string value, bool isPercent, string text, out Own own) {
        own = null;
        long limit = isPercent ? MostOwn : MostLevel;
        if(!Chance.IsMatch(value)) return ReadOwnLevel(value, isPercent, text, out own);
        if(ReadForces(value, text, limit, out var forces) is string mistake) return mistake;
        own = new Own(0, isPercent, forces);
        return null;
    }

    // Reads a number, and which setting it is for from "text".
    static string ReadOwnLevel(string value, bool isPercent, string text, out Own own) {
        own = null;
        bool isPan = text[0] == 'p', isMinus = isPan && value.StartsWith('-');
        long limit = isPercent || text[0] == 'v' ? MostOwn : MostLevel;
        string digits = isPan && value.StartsWith('+') || isMinus ? value[1..] : value;
        if(!TryReadNumber(digits, out long number) || number > limit) {
            string what = text[0] switch { 'f' => "force", 'v' => "volume", _ => "pan" };
            return $"The {what} in '{text}' must be a whole number from " +
                   $"{(isPan ? -limit : 0)} to {limit}.";
        }
        own = new Own(isMinus ? -number : number, isPercent);
        return null;
    }

    static string ReadOwnShift(string value, SynthToken token, out Own own) {
        own = null;
        Shifts shifts = null;
        if(Chance.IsMatch(value)) {
            if(ReadShifts(value, token, out shifts) is string mistake) return mistake;
        } else if(TryReadShift(value, out double number)) {
            shifts = new Shifts(token, true, number, number, number, null, 0);
        } else {
            return DescribeShift(token.Text);
        }
        foreach(string name in token.Sounds) {
            (double least, double most) = SynthRecipe.FindVoice(name).Value;
            if(!Fits(shifts, (least, most))) return DescribeVoice(name, least, most);
        }
        own = new Own(0, Shifts: shifts);
        return null;
    }


    // GIVE OWN
    // Gives the note, which is a hit of "key", what only its sound has. Its voice is done by
    // ShiftVoices.
    //
    void GiveOwn(int note, int key, State state) {
        SynthNote hit = notes[note];
        if(state.Owns.TryGetValue(('f', key), out Own own)) {
            double value = own.Forces is var (least, most, odds)
                ? PickForce((least, most, odds), PurposeOf('f', key)) : own.Value;
            hit = own.IsPercent ? hit with { ForceShare = value / 100 }
                                : hit with { Force = FindFlat(force, value) };
        }
        if(state.Owns.TryGetValue(('v', key), out own)) {
            hit = hit with {
                Strength = own.Value / 100,
                Volume   = own.IsPercent ? hit.Volume : FindFlat(volume, MostLevel),
            };
        }
        if(state.Owns.TryGetValue(('p', key), out own)) {
            hit = hit with { Pan = FindFlat(pan, own.Value) };
        }
        notes[note] = hit;
    }

    // Returns how much higher the voice of "key" is, if it has its own, or else null.
    double? PickOwnShift(int key, State state) {
        if(!state.Owns.TryGetValue(('s', key), out Own own)) return null;
        (double lowest, double highest) = SynthRecipe.FindVoice(SynthRecipe.Foley[key]).Value;
        return PickShift(own.Shifts, Math.Max(own.Shifts.Least, lowest),
                         Math.Min(own.Shifts.Most, highest), PurposeOf('s', key));
    }

    // The sounds that are hit together each pick for themselves, whatever the others pick. This
    // goes by the name, as there can be more sounds one day.
    static ulong PurposeOf(char setting, int key) {
        return SynthRecipe.Foley[key].Aggregate((ulong)setting, (all, letter) => Mix(all, letter));
    }

    // Returns which of the spans of "scale" are always "value".
    int FindFlat(Scale scale, double value) {
        if(flats.TryGetValue((scale, value), out int index)) return index;
        scale.Spans.Add([new SynthSpan(0, double.PositiveInfinity, value, value)]);
        return flats[(scale, value)] = scale.Spans.Count - 1;
    }


    // READ RANGE
    // Divides "value", which is left to chance and is in "text", such as 20..40..90?10?50, into the
    // two or three numbers of its range, the spread and the skew, which is from -1 to 1. "spread"
    // is null if there is no ?, so that everything is as likely, and empty if only its number is
    // left out. "example" is a good range. Unless "needsRange" is true, the range can also be only
    // its middle, as in 40?10?50.
    //
    static string ReadRange(string value, string text, string example, bool needsRange,
                            out string[] range, out string spread, out double skew) {
        string[] parts = value.Split('?');
        range = Between.Split(parts[0]);
        spread = parts.Length > 1 ? parts[1] : null;
        skew = 0;
        if(range.Length < 2 && (needsRange || spread is null)) {
            return $"'{text}' is left to chance, so it needs the two ends of a range, as in " +
                   $"{example} or {example}?.";
        }
        if(range.Length > 3 || parts.Length > 3) {
            return $"'{text}' has too much in it. There can be two ends, with a middle between " +
                   "them, and then a ? with the spread and another with the skew, as in " +
                   $"{example}?.";
        }
        if(range.Length == 3 && spread is null) {
            return $"'{text}' has a middle, so it needs a ? at its end, which makes what is near " +
                   "the middle more likely.";
        }
        if(parts.Length < 3 || parts[2].Length == 0) return null;
        if(!Skewness.IsMatch(parts[2]) ||
           !TryReadNumber(parts[2].TrimStart('-', '+'), out long size) || size > MostSkew) {
            return $"The skew in '{text}', after its second ?, must be a whole number from " +
                   $"-{MostSkew} to {MostSkew}, such as 50.";
        }
        skew = (parts[2][0] == '-' ? -size : size) / (double)MostSkew;
        return null;
    }

    static string DescribeOutside(string text) {
        return $"The middle in '{text}' must be between the two ends.";
    }

    // Returns a number from 0 to 1, but never 1. An item always gets the same one, or a script
    // would sound different each time. If it needs several, each has another "purpose".
    double Pick(ulong purpose = 0) {
        hasChance = true;
        return ((purpose == 0 ? chance : Mix(chance, purpose)) >> 11) / 9007199254740992.0;
    }

    // Returns the place in a range that an item gets, from 0 to 1. Without "odds", all of them are
    // as likely.
    double Pick(Odds odds, ulong purpose = 0) => odds?.Pick(Pick(purpose)) ?? Pick(purpose);


    // MIX
    // Returns a number that is different for every two numbers, and looks random. This is the end
    // of SplitMix64, by Sebastiano Vigna, which is in the public domain.
    //
    static ulong Mix(ulong a, ulong b) {
        ulong mixed = (a ^ b) * 0x9E3779B97F4A7C15UL + (a >> 31) + 0x632BE59BD9B4E019UL;
        mixed = (mixed ^ (mixed >> 30)) * 0xBF58476D1CE4E5B9UL;
        mixed = (mixed ^ (mixed >> 27)) * 0x94D049BB133111EBUL;
        return mixed ^ (mixed >> 31);
    }


    // RESEED
    // Returns what to use in place of "usual", which random numbers come from, if the recipe has
    // the seed. Without one, that is "usual" itself, so that such a recipe always sounds the same.
    //
    internal static ulong Reseed(ulong usual, int? seed) {
        return seed is int own ? Mix(usual, (ulong)own + 1) : usual;
    }


    static string ReadUneven(string text, State state) {
        if(TryReadNumber(text[2..], out state.Uneven) && state.Uneven <= MostUneven) return null;
        return $"How uneven it is in '{text}' must be a whole number from 0 to {MostUneven}.";
    }

    string SetTempo(string text, State state) {
        if(state.IsTempoFixed) return DescribeFixed(text, "tempo");
        if(ReadTempo(text, out long tempo) is string mistake) return mistake;
        state.Clock = new SynthClock(state.Place, state.Seconds, tempo,
                                     Rubato: state.Clock.Rubato);
        state.IsTempoRamping = false;
        return null;
    }

    static string ReadTempo(string text, out long tempo) {
        tempo = 0;
        return Positive.IsMatch(text[2..]) && TryReadNumber(text[2..], out tempo) ? null
            : $"The tempo in '{text}' must be a whole number of quarter notes a minute, such as " +
              "t=120.";
    }


    // DESCRIBE SHARED
    // Returns what is wrong with setting the bars or the rubato here, or null if nothing is. Parts
    // that are played together can't have their own, or they would drift apart.
    //
    static string DescribeShared(string text, State state) {
        if(state.IsInside) {
            return $"'{text}' can't be between {{ and }}, as the parts would drift apart. Put it " +
                   "in front of the {.";
        }
        return state.IsTempoRamping
            ? $"'{text}' can't be in a tempo ramp. Put it in front of the {SynthTune.TempoRamp}."
            : null;
    }


    // SET KEY
    // All parts share a key. It can change between beats without starting a new bar.
    //
    string SetKey(string text, State state) {
        if(HasForce) return $"'{text}' is a key signature, only for music.";
        if(state.IsInside) {
            return $"'{text}' is for all the parts together. Put it in front of the {{.";
        }
        if(KeySignature.Read(text[2..]) is not KeySignature signature) {
            return $"The key in '{text}' must have at most seven sharps or flats. Write a " +
                   "major key as k=Ab or k=Ab+, and a minor one as k=Ab-.";
        }
        state.Signature = signature;
        return null;
    }


    // SET METER
    // Reads a time signature, such as m=3/4, and starts a bar here, and a phrase if there is
    // rubato.
    //
    string SetMeter(string text, State state) {
        if(DescribeShared(text, state) is string mistake) return mistake;
        Match match = MeterValue.Match(text[2..]);
        if(!match.Success || !TryReadNumber(match.Groups[1].Value, out long beats) ||
           beats > MostBeats) {
            return $"The time signature in '{text}' must be how many beats there are in a bar, " +
                   $"up to {MostBeats}, a / and 2, 4, 8 or 16 for how long each is, as in m=3/4.";
        }
        if(state.Accent.LastBeat > beats) {
            return $"With '{text}', there is no beat {state.Accent.LastBeat} for the accents to " +
                   "be on. Put another a= in front of it.";
        }
        StartMeter(state, (int)beats,
                   int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture));
        return null;
    }

    // Starts a bar of this time signature here, and a phrase if there is rubato.
    void StartMeter(State state, int beats, int unit) {
        if(state.Pedal == "bar") LiftPedal(state, state.Seconds);
        if(KeepNotation) {
            int next = BarAt(state, true);
            if(bars is null) {
                // Everything in front of the first time signature is a pickup.
                for(int i = 0; i < words.Count; i++) {
                    words[i] = words[i] with { Bar = words[i].Bar - next + 1 };
                }
                next = 1;
            }
            state.FirstBar = next;
            state.FirstWord = words.Count;
            state.IsFree = false;
        }
        bars = bars is null ? 0
                            : bars + Math.Ceiling(state.Meter.BarsTo(state.Place).ToDouble());
        state.Meter = new Meter(state.Place, beats, unit);
        // By itself, a time signature mustn't change anything, however little.
        if(state.Clock.Rubato.Amount > 0) StartPhrase(state, state.Clock.Rubato.Amount);
    }

    // A bar that is cut short counts as a whole one when "next" is true. Even a rest longer
    // than could ever be shown must be safe to read.
    static int BarAt(State state, bool next) {
        Fraction bars = state.Meter.BarsTo(state.Place);
        BigInteger count = BigInteger.DivRem(bars.Top, bars.Bottom, out BigInteger rest);
        if(next && !rest.IsZero) count++;
        return (int)BigInteger.Min(int.MaxValue, state.FirstBar + count);
    }

    static Fraction NextBar(State state, Fraction place) {
        Fraction bars = state.Meter.BarsTo(place);
        BigInteger next = bars.Top / bars.Bottom + 1;
        return state.Meter.Start + new Fraction(next * 4 * state.Meter.Beats, state.Meter.Unit);
    }

    // A single rest or chord can go past a bar line. Use the clock in effect at the
    // crossing, before a change of tempo or rubato can take its place.
    void CrossBar(State state, Fraction start, Fraction end) {
        if(state.Pedal != "bar" || state.Sustained.Count == 0) return;
        Fraction line = NextBar(state, start);
        if(!(end < line)) LiftPedal(state, state.Clock.SecondsAt(line));
    }

    void SetPedal(State state, SynthToken token, string value) {
        double time = state.Seconds;
        pedals.Add(new SynthPedal(token, value, time, state.Parts));
        if(value is "change" or "off") LiftPedal(state, time);
        state.Pedal = value == "change" ? "on" : value;
    }

    void LiftPedal(State state, double time) {
        foreach(int index in state.Sustained) Sustain(index, time);
        state.Sustained.Clear();
    }

    void Sustain(int index, double until) {
        SynthNote note = notes[index];
        double held = until - note.Start;
        if(held > note.Seconds || note.Articulation > 0 && held > note.Played) {
            notes[index] = note with { WrittenSeconds = note.WrittenSeconds ?? note.Seconds,
                                       Seconds = held };
        }
    }


    // FOLLOW PEDAL
    // A fresh strike stops the earlier one on the same key. A tied note already has its
    // written length through this word, so a change of pedal can't cut it short. If a key
    // comes up right on a bar line it doesn't carry into the next bar with ped=bar.
    //
    void FollowPedal(State state, Fraction place, double start, IReadOnlyList<SynthTone> tones) {
        bool piano = state.Instrument == SynthRecipe.PianoName && tones.Count > 0;
        if(piano) {
            state.Sustained.RemoveWhere(index => {
                int key = ToKey(notes[index].Pitches[^1].EndFrequency);
                if(!tones.Any(tone => tone.Key == key)) return false;
                Sustain(index, start);
                return true;
            });
        }
        CrossBar(state, place, state.Place);
        if(!piano) return;
        if(state.Pedal == "bar" && state.Meter.BarsTo(state.Place).Bottom.IsOne) {
            foreach(SynthTone tone in tones) Sustain(tone.Note, state.Seconds);
            return;
        }
        foreach(SynthTone tone in tones) state.Sustained.Add(tone.Note);
    }


    // SET RUBATO
    // Reads something such as r=60/4, and starts the first of its phrases here.
    //
    static string SetRubato(string text, State state) {
        if(DescribeShared(text, state) is string mistake) return mistake;
        if(Regex.IsMatch(text[2..], "^0*[1-9][0-9]*$")) {
            return $"The rubato in '{text}' needs the number of bars in a phrase, as in {text}/4.";
        }
        Match match = RubatoValue.Match(text[2..]);
        (long amount, long phrase) = (0, 1);
        if(!match.Success || match.Groups[1].Success &&
           (!TryReadNumber(match.Groups[1].Value, out amount) || amount > MostRubato ||
            !TryReadNumber(match.Groups[2].Value, out phrase))) {
            return $"The rubato in '{text}' must be a whole number from 0 to {MostRubato}, a / " +
                   "and how many bars there are in a phrase, as in r=60/4, or r=0 for none.";
        }
        state.PhraseBars = phrase;
        StartPhrase(state, amount / 100.0 * FullRubato);
        return null;
    }

    // Starts a phrase here, with "amount" as for Rubato.
    static void StartPhrase(State state, double amount) {
        state.Clock = new SynthClock(
            state.Place, state.Seconds, state.Clock.Tempo,
            Rubato: new Rubato(state.Place, amount,
                               state.PhraseBars * state.Meter.QuartersPerBar));
    }


    // SET ACCENT
    // Reads something such as a=50 or a=50/2,4&.
    //
    static string SetAccent(string text, State state) {
        Match match = AccentValue.Match(text[2..]);
        if(!match.Success || !TryReadNumber(match.Groups[1].Value, out long amount) ||
           amount > MostAccent) {
            return $"The accents in '{text}' must be a whole number from 0 to {MostAccent}. " +
                   "After a /, it can have the beats to stress, as in a=50/2,4, where & is " +
                   "halfway to the next one, as in a=50/& or a=50/1,2&.";
        }
        List<(int Beat, bool IsOff)> beats = null;
        if(match.Groups[2].Success) {
            beats = [];
            foreach(string part in match.Groups[2].Value.Split(',')) {
                string digits = part.TrimEnd('&');
                long beat = 0;
                if(digits != "" && (!TryReadNumber(digits, out beat) ||
                                    beat > state.Meter.Beats)) {
                    return $"There is no beat {digits} for '{text}', as a bar has " +
                           $"{state.Meter.Beats} here. The time signature is set in front of it, " +
                           "as in m=6/8.";
                }
                beats.Add(((int)beat, part.EndsWith('&')));
            }
        }
        state.Accent = new SynthAccent(amount / 100.0, beats);
        return null;
    }


    // START TEMPO RAMP
    // Starts the ramp whose t~ is the item with this index. How fast it goes depends on where it
    // ends, so this has to look ahead.
    //
    string StartTempoRamp(List<Item> items, int index, State state) {
        const string ramp = SynthTune.TempoRamp;
        if(state.IsTempoFixed) return DescribeFixed(ramp, "tempo");
        int end = FindTempo(items, index + 1);
        if(end < 0) {
            state.IsTempoRamping = true;
            return $"The tempo ramp that starts at the last {ramp} needs an end, such as t=90. " +
                   "If it starts between { and }, it has to end there too.";
        }
        if(items[end].Text == ramp) {
            blamed = items[end].Token;
            return $"There is a second {ramp} before the first tempo ramp has ended. End it with " +
                   "a tempo, such as t=90.";
        }
        if(ReadTempo(items[end].Text, out long tempo) is string mistake) {
            blamed = items[end].Token;
            return mistake;
        }
        if(FindChanceRest(items[(index + 1)..end]) is SynthToken rest) {
            blamed = rest;
            return $"'{rest.Text}' can't be in a tempo ramp, which needs to know how long it is. " +
                   "Give the rest one length, as in T:2.";
        }
        // If something in it can't be read, that is reported when it is its turn.
        if(!Measure(items[(index + 1)..end], state.Length, out Fraction beats)) return null;
        if(beats == Fraction.Zero) return DescribeEmptyRamp(ramp, items[end].Text);
        var steady = new SynthClock(state.Place, state.Seconds, state.Clock.Tempo,
                                    Rubato: state.Clock.Rubato);
        state.Clock = steady with {
            EndTempo  = tempo,
            RampBeats = steady.BeatsTo(state.Place + beats),
        };
        if(KeepNotation) {
            scoreRamps.Add(new SynthRamp(items[index].Token, items[end].Token, steady.Seconds,
                                         state.Clock.SecondsAt(state.Place + beats), steady.Tempo,
                                         tempo, state.Parts));
        }
        state.IsTempoRamping = true;
        return null;
    }


    // Returns the index of the next tempo from "index" on, or -1 if there is none. One that is set
    // in something that repeats is only for that, so it doesn't count from outside.
    static int FindTempo(List<Item> items, int index) {
        int depth = 0;
        for(; index < items.Count && depth >= 0; index++) {
            Item item = items[index];
            if(IsEnter(item)) depth++;
            if(IsLeave(item)) depth--;
            if(depth == 0 && item.Token.IsControl && item.Text[0] == 't') return index;
        }
        return -1;
    }


    // Returns the first rest whose length is left to chance, or null if there is none. ReadPart
    // reports it if there are too many { to look in.
    static SynthToken FindChanceRest(List<Item> items) {
        if(!RuntimeHelpers.TryEnsureSufficientExecutionStack()) return null;
        return items.Select(item => item.Parts is null
            ? item.Token.IsEvent && Event.Match(item.Text) is { Success: true } match &&
              Chance.IsMatch(match.Groups[2].Value) ? item.Token : null
            : item.Parts.Select(FindChanceRest).FirstOrDefault(token => token is not null))
            .FirstOrDefault(token => token is not null);
    }


    // MEASURE
    // Finds how many quarter notes the items take, if notes have "length" where they start. Returns
    // false if that can't be told.
    //
    bool Measure(List<Item> items, Fraction length, out Fraction beats) {
        beats = Fraction.Zero;
        if(!RuntimeHelpers.TryEnsureSufficientExecutionStack()) return false;
        // The length of the notes in front of each { of something that repeats.
        var around = new Stack<Fraction>();
        foreach(Item item in items) {
            if(item.IsProbe) continue;
            if(IsEnter(item)) {
                around.Push(length);
                continue;
            }
            if(IsLeave(item)) {
                length = around.Pop();
                continue;
            }
            if(++itemCount > MostItems) return false;
            if(item.Parts is not null) {
                Fraction longest = Fraction.Zero;
                foreach(List<Item> part in item.Parts) {
                    if(!Measure(part, length, out Fraction own)) return false;
                    if(own > longest) longest = own;
                }
                beats += longest;
            } else if(item.Token.IsEvent) {
                Match match = Event.Match(item.Text);
                bool isWait = match.Groups[1].Value == SynthTune.Wait;
                Fraction own = isWait ? Tick : length;
                if(!match.Success || match.Groups[2].Success &&
                   (isWait ? ReadTicks(match.Groups[2].Value, item.Text, true, out own)
                           : ReadLength(match.Groups[2].Value, item.Text, out own)) is not null) {
                    return false;
                }
                beats += own;
            } else if(item.Text[0] == 'd' &&
                      ReadLength(item.Text[2..], item.Text, out length) is not null) {
                return false;
            }
        }
        return true;
    }


    // READ LEVEL
    // Reads a token that sets the volume, the pan or the force, as "scale" says, or starts a ramp
    // of it, at "now". "level" is what it is until then.
    //
    static string ReadLevel(SynthToken token, Scale scale, Level level, double now) {
        string text = token.Text;
        if(level.IsFixed) return DescribeFixed(text, scale.What);
        if(text == scale.Ramp) {
            if(level.IsRamping) {
                return $"There is a second {scale.Ramp} before the first {scale.What} ramp has " +
                       $"ended. End it with a {scale.What}, such as {scale.Example}.";
            }
            AddSpan(scale, level, now, level.Value);
            level.IsRamping = true;
            level.RampStart = now;
            level.Ramp = token;
            return null;
        }
        Match match = scale.Value.Match(text[2..]);
        if(!match.Success || !TryReadNumber(match.Groups[2].Value, out long next) ||
           next > MostLevel) {
            return $"The {scale.What} in '{text}' must be a whole number from {scale.Least} to " +
                   $"{MostLevel}.";
        }
        return SetLevel(text, scale, level, now, match.Groups[1].Value == "-" ? -next : next);
    }

    // Sets the level to "next" from "now" on, which can be the end of a ramp. "text" is the word
    // that does.
    static string SetLevel(string text, Scale scale, Level level, double now, double next) {
        if(level.IsRamping && now <= level.Start) return DescribeEmptyRamp(scale.Ramp, text);
        AddSpan(scale, level, now, level.IsRamping ? next : level.Value);
        level.Value = next;
        level.IsRamping = false;
        return null;
    }

    // Has "level" go from what it is to "to" between where it was last set and "end".
    static void AddSpan(Scale scale, Level level, double end, double to) {
        if(end > level.Start) {
            scale.Spans[level.Index].Add(new SynthSpan(level.Start, end, level.Value, to));
        }
        level.Start = end;
    }

    static string DescribeEmptyRamp(string ramp, string end) {
        return $"There has to be a note or a rest between {ramp} and '{end}', for the ramp to " +
               "last.";
    }

    static string DescribeFixed(string text, string what) {
        return $"'{text}' can't be between {{ and }} while a {what} ramp from outside goes on.";
    }

    static bool TryReadNumber(string digits, out long number) {
        return long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }


    // READ LENGTH
    // Finds how many quarter notes "length" is, which is in "text". For foley and weather, it is in
    // ticks, which are as long as those.
    //
    string ReadLength(string length, string text, out Fraction beats) {
        return HasTicks ? ReadTicks(length, text, false, out beats)
                        : ReadNoteLength(length, text, out beats);
    }

    // The same for a length that isn't in ticks.
    public static string ReadNoteLength(string length, string text, out Fraction beats) {
        beats = Fraction.Zero;
        if(MixedLength.IsMatch(length)) {
            return $"The length in '{text}' can have dots, a t or a fraction, but only one of " +
                   "them.";
        }
        Match match = Length.Match(length);
        if(!match.Success && length.Contains('*')) {
            return $"The length in '{text}' must have a whole number above 0 after the *, as in " +
                   "1*2, or a fraction of two of them, as in 8*4/5.";
        }
        if(!match.Success || !TryReadNumber(match.Groups[1].Value, out long part) ||
           !BitOperations.IsPow2(part)) {
            return $"The length in '{text}' must be 1, 2, 4, 8, 16 and so on, for a whole note, " +
                   "a half, a quarter and shorter ones. Dots, a t or a fraction such as *4/5 can " +
                   "come after it.";
        }
        (BigInteger top, BigInteger bottom) = (1, 1);
        if(match.Groups[2].Success) {
            bottom = BigInteger.Pow(2, match.Groups[2].Length);
            top = 2 * bottom - 1;
        } else if(match.Groups[3].Success) {
            (top, bottom) = (2, 3);
        } else if(match.Groups[4].Success) {
            top = BigInteger.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture);
            if(match.Groups[5].Success) {
                bottom = BigInteger.Parse(match.Groups[5].Value, CultureInfo.InvariantCulture);
            }
        }
        beats = new Fraction(4 * top, part * bottom);
        return null;
    }


    static string ReadTicks(string length, string text, bool canBeZero, out Fraction ticks) {
        ticks = Fraction.Zero;
        Match match = Ticks.Match(length);
        if(!match.Success) {
            return $"The length in '{text}' must be a number of ticks, such as 4 or 0.5. A tick " +
                   "is a beat of the tempo, which is a second at t=60.";
        }
        string decimals = match.Groups[2].Value;
        BigInteger top = BigInteger.Parse(match.Groups[1].Value + decimals,
                                          CultureInfo.InvariantCulture);
        if(top.IsZero && !canBeZero) {
            return $"The length in '{text}' must be more than 0 ticks, such as 1 or 0.5.";
        }
        ticks = new Fraction(top, BigInteger.Pow(10, decimals.Length));
        return null;
    }


    // PICK LENGTH
    // Finds how many ticks a rest takes whose length is left to chance, such as T:1..4.
    //
    string PickLength(string length, string text, out Fraction beats) {
        beats = Fraction.Zero;
        string mistake = ReadRange(length, text, "T:1..4", true, out string[] range,
                                   out string spread, out double skew);
        if(mistake is not null) return mistake;
        var lengths = new Fraction[range.Length];
        for(int i = 0; i < range.Length; i++) {
            mistake = ReadTicks(range[i], text, true, out lengths[i]);
            if(mistake is not null) return mistake;
        }
        Fraction width = Fraction.Zero;
        if(!string.IsNullOrEmpty(spread)) {
            mistake = ReadTicks(spread, text, false, out width);
            if(mistake is not null) return mistake;
        }
        (Fraction least, Fraction most) = (lengths[0], lengths[^1]);
        if(least > most) (least, most) = (most, least);
        if(lengths.Length == 3 && (lengths[1] < least || lengths[1] > most)) {
            return DescribeOutside(text);
        }
        beats = least;
        if(least == most) return null;
        Fraction more = most - least;
        Odds odds = null;
        if(spread is not null) {
            double all = more.ToDouble();
            odds = new Odds(lengths.Length == 3 ? (lengths[1] - least).ToDouble() / all : 0.5,
                            width > Fraction.Zero ? width.ToDouble() / all : Odds.DefaultSpread,
                            skew);
        }
        int step = Math.Min(RangeSteps, (int)(Pick(odds) * (RangeSteps + 1)));
        var part = new Fraction(step, RangeSteps);
        beats = least + new Fraction(more.Top * part.Top, more.Bottom * part.Bottom);
        return null;
    }


    // The notes

    static int ArticulationOf(string mark) => mark == "!!" ? 2 : mark == "!" ? 1 : 0;


    // READ EVENT
    // Reads a note, a chord or a rest.
    //
    string ReadEvent(Item item, State state) {
        SynthToken token = item.Token;
        string text = token.Text;
        if(IsFoley && text is ['f' or 'v' or 's' or 'p', '~', SynthTune.For, ..]) {
            return $"'{text}' can't be for single sounds. Put them in a part of their own, with " +
                   $"{text[..2]} in it.";
        }
        if(text[0] == '(' && !text.Contains(')')) return $"The chord '{text}' has no ) at its end.";
        Match match = Event.Match(text);
        IReadOnlyList<string> hits = state.Hits;
        if(!match.Success && text.Contains('!')) {
            return $"In '{text}', put !, !! or !0 last, after any duration. " +
                   "Leave it off a note ending in ~.";
        }
        if(!match.Success) return DescribeUnknown(text, state.Instrument);
        string name = match.Groups[1].Value;
        string suffix = match.Groups[3].Value;
        bool isTied = suffix == SynthTune.Tie;
        if(state.Instrument is null && name is not (SynthTune.Rest or SynthTune.Wait)) {
            return DescribeMissing(name, text);
        }

        bool isWait = name == SynthTune.Wait, isRest = isWait || name == SynthTune.Rest;
        if(suffix.StartsWith('!') && (isRest || HasTicks)) {
            return $"'{text}' can't have {suffix}. Only notes, chords and drums can.";
        }
        int articulation = isRest || isTied ? 0
            : suffix == "" ? state.Articulation : ArticulationOf(suffix);
        if(isRest && !isWait && HasTicks) {
            return $"'{text}' is a rest for music, as long as a note. In {instrument}, write T " +
                   "and how many ticks it takes, as in T:2.";
        }

        var keys = new List<int>();
        List<string> names = KeepNotation && !isRest ? [] : null;
        if(isRest) {
            if(isTied) return $"'{text}' is a rest, which can't be tied.";
            if(state.Tied is not null) {
                blamed = state.Tied;
                return $"'{state.Tied.Text}' is tied to a rest, and not to another note.";
            }
        } else if(hits is not null && (isTied || IsGlide(name))) {
            return IsWeather
                ? $"'{text}' can't be tied or glide. Rain and wind go on without a gap by " +
                  "themselves if they are repeated, as in 4{ rain:2 }."
                : $"'{text}' can't be tied or glide, as {(IsFoley ? "it" : "a drum")} is only hit.";
        } else if((IsGlide(name)
                      ? ReadGlide(name, text, keys, names, state.Instrument)
                      : ReadKeys(name, text, keys, names, state.Instrument)) is string mistake) {
            return mistake;
        }
        // The two pitches of a glide, which are the same if it isn't one.
        (int from, int to) = keys.Count == 0 ? (0, 0) : (keys[0], keys[^1]);
        bool isGlide = IsGlide(name) && from != to;
        if(IsGlide(name)) keys.RemoveAt(1);
        if(state.Tied is not null && (isGlide || state.IsTiedGlide) &&
           !state.Held.Exists(tone => keys.Contains(tone.Key))) {
            blamed = state.Tied;
            return $"'{state.Tied.Text}' can't be tied to '{text}', as a glide has to go on from " +
                   "the pitch where the last note ends.";
        }

        Fraction beats = isWait ? Tick : state.Length;
        bool isPicked = false;
        if(match.Groups[2].Success) {
            string length = match.Groups[2].Value;
            isPicked = Chance.IsMatch(length);
            if(isPicked && !isWait) {
                return $"The length in '{text}' can't be left to chance. Only that of a rest in " +
                       "ticks can, as in T:1..4.";
            }
            // What follows it can be anywhere in a bar.
            if(isPicked) areBarsKnown = false;
            string problem = isPicked ? PickLength(length, text, out beats)
                           : isWait   ? ReadTicks(length, text, true, out beats)
                                      : ReadLength(length, text, out beats);
            if(problem is not null) return problem;
        }
        double start = state.Seconds;
        if(!isRest && state.Forces is not null) {
            AddSpan(force, state.Force, start, state.Force.Value);
            state.Force.Value = PickForce(state.Forces.Value);
        }
        if(IsFoley && !isRest && PickShift(keys, start, state) is string wrong) return wrong;
        double strength = state.Accent.StrengthAt(state.Place, state.Meter);
        Fraction place = state.Place;
        int bar = KeepNotation ? BarAt(state, false) : 0;
        state.Place += beats;
        lengths.TryAdd(token.Start, state.Seconds - start);
        if(isRest) {
            if(KeepNotation && isWait && (isPicked || !beats.Bottom.IsPowerOfTwo)) {
                StartFreeTiming(state, place);
            }
            AddWord([]);
            return null;
        }
        if(IsFoley) {
            // Nothing here is tied, so Hold adds a note for each key, in their order.
            for(int i = 0; i < keys.Count; i++) {
                string hit = SynthRecipe.Foley[keys[i]];
                if(SynthRecipe.FindVoice(hit) is not null) {
                    voices.Add((notes.Count + i, hit, token, state.Shift.Index,
                                PickOwnShift(keys[i], state)));
                }
            }
        }
        int first = notes.Count;
        // A quick run can end in longer notes. Keep its attack across those too.
        double seconds = state.Seconds - start;
        bool fast = seconds < 0.32 - SameTime ||
                    beats.ToDouble() * 60 >= 140 * (seconds - SameTime);
        Hold(keys, start, strength, state, articulation, fast);
        // Hold has matched up the new keys with the old strikes. Bend will change the key
        // of a glide to its target, so take the names and numbers before then.
        AddWord(names is null ? [] : keys.Select((key, i) => new SynthTone(
            names[i], key, state.Held.First(tone => tone.Key == key).Note,
            IsGlide(name) ? names[1] : null, isGlide ? to : key)).ToList());
        for(int i = first; IsFoley && i < notes.Count; i++) GiveOwn(i, keys[i - first], state);
        if(isGlide) Bend(state, from, to, start);
        (state.Tied, state.IsTiedGlide) = (isTied ? token : null, isGlide);
        return null;

        void AddWord(IReadOnlyList<SynthTone> tones) {
            if(!KeepNotation) {
                words.Add(new SynthWord(token, start, state.Seconds));
                return;
            }
            if(state.Pedal != "off") FollowPedal(state, place, start, tones);
            words.Add(new SynthWord(token, start, state.Seconds) {
                Place        = place,
                Length       = beats,
                Bar          = bar,
                Meter        = state.Meter,
                Signature    = state.Signature,
                Clock        = state.Clock,
                Instrument   = state.Instrument,
                IsFree       = state.IsFree,
                IsWait       = isWait,
                IsPicked     = isPicked,
                IsTied       = isTied,
                Articulation = articulation,
                Tones        = tones,
                Parts        = state.Parts,
                Repeats      = RepeatsOf(item, state),
                Settings     = state.Settings,
                Restored     = state.Restored,
            });
        }
    }


    // START FREE TIMING
    // A picked wait, or one that can't be written with ordinary rests, takes the part off
    // the beat. Keep a lead-in shorter than a bar on that same staff. The other parts keep
    // their own timing even if they started together.
    //
    void StartFreeTiming(State state, Fraction place) {
        if(state.IsFree) return;
        state.IsFree = true;
        if(state.FirstWord >= words.Count) return;
        Fraction before = place - words[state.FirstWord].Place;
        if(!(before < new Fraction(4 * state.Meter.Beats, state.Meter.Unit))) return;
        for(int i = state.FirstWord; i < words.Count; i++) {
            if(words[i].Parts == state.Parts) words[i] = words[i] with { IsFree = true };
        }
    }


    // HOLD
    // Adds notes from "start" until now, and strikes them with "strength". If the last ones are
    // tied to them, those that are in both go on, and the others change to the new ones, the
    // highest to the highest and so on down. If there are more new ones, the rest are struck, and
    // if there are fewer, the rest of the old ones end.
    //
    void Hold(List<int> keys, double start, double strength, State state, int articulation,
              bool fast) {
        List<(int Key, int Note)> held = state.Tied is null ? [] : state.Held;
        List<(int Key, int Note)> next = held.Where(tone => keys.Contains(tone.Key)).ToList();
        List<int> added = keys.Where(key => !held.Exists(tone => tone.Key == key)).ToList();
        var changes = held.Except(next).OrderByDescending(tone => tone.Key)
                          .Zip(added.OrderDescending()).ToList();
        foreach(((_, int note), int key) in changes) {
            notes[note] = notes[note] with {
                Pitches = [..notes[note].Pitches, new SynthPitch(start, ToPitch(key))],
            };
            next.Add((key, note));
            added.Remove(key);
        }
        foreach(int key in added) {
            next.Add((key, notes.Count));
            notes.Add(new SynthNote(start, 0, keys.Count, state.Volume.Index,
                                    state.Pan.Index, state.Force.Index,
                                    (state.Seconds - start) * state.Uneven / 100, strength,
                                    state.Instrument,
                                    [new SynthPitch(start, ToPitch(key))]));
        }
        foreach((_, int note) in next) {
            notes[note] = notes[note] with {
                Seconds = state.Seconds - notes[note].Start,
                Articulation = articulation,
                Lead = articulation == 0 ? 0 : start - notes[note].Start,
                Fast = articulation != 0 && fast,
            };
        }
        state.Held = next;
    }


    // BEND
    // Has the only note that is held now glide between two keys, from "start" until now.
    //
    void Bend(State state, int from, int to, double start) {
        int note = state.Held[0].Note;
        double end = notes[note].Articulation == 0 ? state.Seconds
            : notes[note].Start + notes[note].Played;
        var glide = new SynthPitch(start, ToPitch(from), end, ToPitch(to));
        // A note that has just been struck has only the pitch that it glides from.
        IEnumerable<SynthPitch> before = notes[note].Pitches;
        if(notes[note].Pitches[^1] == new SynthPitch(start, glide.Frequency)) {
            before = before.SkipLast(1);
        }
        notes[note] = notes[note] with { Pitches = [..before, glide] };
        state.Held = [(to, note)];
    }

    static bool IsGlide(string name) => name[0] != '(' && name.Contains(SynthTune.Glide);

    // Adds both keys of "name", a glide such as C4/G4, to "keys". The others are as for ReadKeys.
    string ReadGlide(string name, string text, List<int> keys, List<string> names, string player) {
        string[] ends = name.Split(SynthTune.Glide);
        if(ends.Length > 2) {
            return $"'{text}' can only glide once. For more, tie another glide to it, as in " +
                   "C4/E4~ E4/G4.";
        }
        foreach(string end in ends) {
            if(end is "" or SynthTune.Rest or SynthTune.Wait) {
                return $"The glide '{text}' needs a note on each side of the /, as in C4/G4:2.";
            }
            if(SynthRecipe.ReadKey(end) is not int key) return DescribeUnknown(end, player);
            if(DescribeOutside(end, key, player) is string outside) return outside;
            keys.Add(key);
            names?.Add(end);
        }
        return null;
    }


    // READ KEYS
    // Adds the keys of a note or a chord, as SynthRecipe.ReadKey numbers them. Those that sound the
    // same are only added once. "text" is the name with what comes after it, and "player" the
    // instrument.
    //
    string ReadKeys(string name, string text, List<int> keys, List<string> names, string player) {
        IReadOnlyList<string> hits = SynthRecipe.FindHits(player);
        bool isChord = name[0] == '(';
        string[] tones = isChord
            ? name[1..^1].Split((char[])null, StringSplitOptions.RemoveEmptyEntries) : [name];
        foreach(string tone in tones) {
            if(isChord && (tone.Contains(':') || tone.Contains(SynthTune.Tie))) {
                return $"'{tone}' is in a chord, whose length and tie go after it, as in " +
                       "(C4 E4 G4):2~.";
            }
            if(isChord && tone.Contains(SynthTune.Glide)) {
                return $"'{tone}' can't glide in a chord. Write parts that glide together, as in " +
                       "{ C4/D4 | E4/F#4 }.";
            }
            if(SynthRecipe.ReadKey(tone, hits) is not int key) return DescribeUnknown(tone, player);
            if(hits is null && DescribeOutside(tone, key, player) is string outside) return outside;
            if(keys.Contains(key)) continue;
            keys.Add(key);
            names?.Add(tone);
        }
        return isChord && tones.Length < 2
            ? $"The chord '{text}' needs at least two notes, as in " +
              (IsFoley          ? "(woodstep stonestep)." :
               IsWeather        ? "(rain wind):4." :
               hits is not null ? "(kick hat)." : "(C4 E4).")
            : null;
    }

    // Returns what is wrong if "player" can't play "key", which is written "tone", or else null.
    static string DescribeOutside(string tone, int key, string player) {
        SynthRange range = SynthRecipe.FindRange(player);
        return range.Contains(key) ? null
            : $"'{tone}' is too {(key < range.Lowest ? "low" : "high")} for {player}, which " +
              $"plays notes from {range}. The piano has the most notes, from " +
              $"{SynthRecipe.FindRange(SynthRecipe.PianoName)}.";
    }

    // Returns what is wrong with a note or a chord where there is no instrument.
    string DescribeMissing(string name, string text) {
        string wrong = name.Split([' ', '(', ')', '/', '\t', '\n', '\r'],
                                  StringSplitOptions.RemoveEmptyEntries)
                           .FirstOrDefault(tone => SynthRecipe.ReadKey(tone) is null);
        return wrong is not null ? DescribeUnknown(wrong, null)
            : $"'{text}' has no instrument to play it. Put one in front of it, as in " +
              $"i={SynthRecipe.PianoName} {text}, or in place of '{SynthRecipe.MusicName}', as " +
              $"in [{SynthRecipe.PianoName}, {text}].";
    }

    string DescribeUnknown(string text, string player) {
        IReadOnlyList<string> hits = SynthRecipe.FindHits(player);
        if(hits is not null) {
            (string what, string both) = IsFoley   ? ("something to hit", "(woodstep stonestep)")
                                       : IsWeather ? ("weather", "(rain wind)")
                                                   : ("a drum", "(kick hat)");
            string rest = HasTicks ? SynthTune.Wait : SynthTune.Rest;
            IEnumerable<string> shown = IsFoley ? SynthRecipe.ShownFoley : hits;
            return $"'{text}' isn't {what}. The choices are {string.Join(", ", shown)}, with " +
                   $"{rest} for a rest, and parentheses around those that start together, as in " +
                   $"{both}. A length goes after a colon, as in {hits[0]}:" +
                   (HasTicks ? "2." : "8.");
        }
        if(SynthRecipe.Drums.Contains(text)) {
            return $"'{text}' is a drum, and not a note. Put i={SynthRecipe.DrumsName} in front " +
                   "of it, for drums from there on.";
        }
        return $"'{text}' isn't a note. They are written like C4, F#4 or Bb3, from " +
               $"{SynthRecipe.FindRange(player)}, with chords like (C4 E4 G4), and R for a rest, " +
               "or T for one in ticks. A length goes after a colon, as in C4:2.";
    }

    // A4 is 440 Hz, and 9 half steps above C4.
    static double ToPitch(int key) => 440 * Math.Pow(2, (key - 12 * 4 - 9) / 12.0);

    // Returns the key that is the closest to "pitch", in Hz.
    internal static int ToKey(double pitch) {
        return (int)Math.Round(12 * Math.Log2(pitch / 440)) + 12 * 4 + 9;
    }
}
