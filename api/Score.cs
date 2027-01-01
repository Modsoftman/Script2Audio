// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The written music of a recipe. Times are in seconds at the recipe's own tempo.

using System;
using System.Collections.Generic;
using System.Linq;

public enum ScoreClef { Treble, Bass, Alto, Tenor, Treble8, Bass8, Drums }

public record ClefChange(double Start, ScoreClef Clef);

// The staves of an instrument have the same group. Free timing starts a new group.
public record ScoreStaff(int Id, string Name, string Instrument, ScoreClef Clef,
                         bool IsFree, int Group) {
    public IReadOnlyList<ClefChange> Changes { get; init; } = [];

    public ScoreClef ClefAt(double seconds) =>
        Changes.LastOrDefault(change => change.Start <= seconds)?.Clef ?? Clef;
}

// Steps are lines and spaces above the bottom line, starting at 0. "Note" is the index of
// the strike in SynthTune.Notes, even for a continuation on the other staff.
public record ScoreHead(string Name, int Step, string Accidental, int Note, int? Glide) {
    public string GlideAccidental { get; init; }
}


// SCORE SIGN
// One written duration. "Word" is null only for a rest that fills a gap. "InsertAt" is where
// a note in that gap would go. "Stem" is 1 for up, -1 for down or 0 for the usual direction.
// Only notes in the same beam have the same nonzero "Beam".
//
public record ScoreSign(int Staff, SynthWord Word, double Start, double End, int Bar,
                        int Voice, int Stem, int Beam, NoteSign Sign, bool IsTied,
                        IReadOnlyList<ScoreHead> Heads, string Wait) {
    public Fraction Length { get; init; }
    public int InsertAt { get; init; }
    public bool FixedHand { get; init; }
}

public record ScoreBar(int Staff, double Start, int Number, Meter Meter, bool IsImplicit,
                       int Stem) {
    public SynthToken Token { get; init; }
}

public record ScoreKey(double Start, KeySignature Signature, SynthToken Token,
                       bool Inferred = false) {
    // The form is a suggestion even when the key itself comes from the recipe.
    public string MinorForm { get; init; }
}

public record ScoreSetting(int Staff, double Start, double End, string Text, bool Below,
                           SynthToken Token, char Ramp, bool Opens) {
    public bool Global { get; init; }
}

public record ScoreRepeat(int Staff, double Start, double End, string Text, bool Below,
                          int Depth, IReadOnlyList<double> Times, SynthToken Token) {
    public int Group { get; init; }
}

// One held pedal. Each change briefly lifts it and catches the next chord.
public record ScorePedal(int Staff, bool Shared, double Start, double End, SynthToken Token,
                         IReadOnlyList<double> Changes);


// SCORE
// A score is made once for all staves. The layout can change without changing the music or
// which hand of a keyboard plays each note.
//
public class Score {
    public double Seconds { get; }
    public int? Seed { get; }
    public IReadOnlyList<ScoreStaff> Staves { get; }
    public IReadOnlyList<ScoreSign> Signs { get; }
    public IReadOnlyList<ScoreBar> Bars { get; }
    public IReadOnlyList<ScoreKey> Keys { get; }
    public IReadOnlyList<ScoreSetting> Settings { get; }
    public IReadOnlyList<ScoreRepeat> Repeats { get; }
    public IReadOnlyList<ScorePedal> Pedals { get; }

    readonly Dictionary<int, int> strikes = [];


    // DESCRIBE PROBLEM
    // Returns null when the recipe has a score. This runs while typing, so use the recipe
    // cache and leave writing the score until the user opens it.
    //
    public static string DescribeProblem(string recipe) {
        const string music = "Only music, including drums, has a score.";
        if(string.IsNullOrWhiteSpace(recipe) || !SynthRecipe.IsRecipe(recipe)) return music;
        SynthRecipe parsed = SynthRecipe.TryParse(recipe, out string mistake);
        if(mistake is not null) return mistake;
        return parsed?.Tune is null || SynthRecipe.HasForce(parsed.Name) ? music : null;
    }

    // The reader keeps exact notation for music, including drums, only.
    public Score(SynthTune tune, bool inferKeys = false) {
        Seconds = tune.Seconds;
        Seed = tune.Seed;
        var writer = new ScoreWriter(tune, inferKeys);
        Staves = writer.Staves;
        Keys = writer.Keys;
        Signs = writer.Signs.OrderBy(sign => sign.Start).ThenBy(sign => sign.Staff).ToList();
        Bars = writer.Bars.OrderBy(bar => bar.Start).ThenBy(bar => bar.Staff).ToList();
        Settings = WriteSettings(tune);
        Repeats = WriteRepeats();
        Pedals = WritePedals(tune);
        foreach(ScoreSign sign in Signs) {
            foreach(ScoreHead head in sign.Heads) strikes.TryAdd(head.Note, sign.Staff);
        }
    }


    // WRITE PEDALS
    // Count changes as notches in a single line. A pedal set before parallel parts is
    // shared unless a child sets its own. A pedal in just one part belongs to the staff
    // of that part and ends with it.
    //
    List<ScorePedal> WritePedals(SynthTune tune) {
        var pedals = new List<ScorePedal>();
        if(tune.Pedals.Count == 0) return pedals;
        var piano = Signs.Where(s => s.Word is not null &&
                                     Staves[s.Staff].Instrument == SynthRecipe.PianoName);
        foreach(var scope in tune.Pedals.GroupBy(p => p.Parts.LastOrDefault())) {
            SynthPart part = scope.Key;
            var instructions = scope.OrderBy(p => p.Time).ToList();
            for(int i = 0; i < instructions.Count; i++) {
                SynthPedal down = instructions[i];
                if(down.Value == "off") continue;
                int next = i + 1;
                while(next < instructions.Count && instructions[next].Value != "off") next++;
                double up = next < instructions.Count ? instructions[next].Time :
                            part?.End ?? Seconds;
                var passage = piano.Where(s => s.Start < up && s.End > down.Time &&
                                              (part is null || s.Word.Parts.Contains(part)));
                foreach(var (staff, shared, start, end) in Held(passage, part, down.Time, up)) {
                    var changes = new List<double>();
                    for(int j = i; j < next; j++) {
                        SynthPedal step = instructions[j];
                        if(step.Value == "change" && step.Time > start && step.Time < end) {
                            changes.Add(step.Time);
                        }
                        if(step.Value != "bar") continue;
                        double from = Math.Max(step.Time, start);
                        double until = j + 1 < next ? Math.Min(instructions[j + 1].Time, end) : end;
                        changes.AddRange(Bars.Where(b => b.Staff == staff && b.Start > from &&
                                                         b.Start < until).Select(b => b.Start));
                    }
                    pedals.Add(new ScorePedal(staff, shared, start, end, down.Token, changes));
                }
                i = next - 1;
            }
        }
        return pedals.OrderBy(p => p.Start).ToList();

        // Use the setting in force at each word. If a child lifts the pedal, showing
        // only that hand mustn't bring back its parent's mark.
        IEnumerable<(int, bool, double, double)> Held(IEnumerable<ScoreSign> passage,
                                                      SynthPart part, double start, double end) {
            foreach(var group in passage.GroupBy(s => Staves[s.Staff].Group)) {
                if(group.All(Inherits)) {
                    int first = group.First().Staff;
                    bool shared = part is null || group.Any(s => s.Staff != first);
                    int staff = shared ? Staves.Last(s => s.Group == group.Key).Id : first;
                    yield return (staff, shared, start, end);
                    continue;
                }
                foreach(var hand in group.Where(Inherits).GroupBy(s => s.Staff)) {
                    double from = hand.First().Start, to = hand.First().End;
                    foreach(ScoreSign sign in hand.Skip(1)) {
                        if(sign.Start > to + 1e-9) {
                            yield return (hand.Key, false, from, to);
                            from = sign.Start;
                        }
                        to = Math.Max(to, sign.End);
                    }
                    yield return (hand.Key, false, from, to);
                }
            }

            bool Inherits(ScoreSign sign) {
                SynthToken token = sign.Word.Settings.GetValueOrDefault('P');
                if(token is null || token.Text == "ped=off") return false;
                return sign.Word.Parts.LastOrDefault(p => p.Open.Start < token.Start) == part;
            }
        }
    }

    public IReadOnlySet<int> VisibleNotes(IReadOnlySet<int> hidden) =>
        strikes.Where(pair => !hidden.Contains(pair.Value)).Select(pair => pair.Key).ToHashSet();

    List<ScoreRepeat> WriteRepeats() {
        var repeats = new List<ScoreRepeat>();
        var occurrences = Signs.Where(sign => sign.Word is not null)
            .SelectMany(sign => sign.Word.Repeats.Select((repeat, depth) => (sign, repeat, depth)));
        foreach(var group in occurrences.GroupBy(item => item.repeat.Group)) {
            (ScoreSign first, SynthRepeat repeat, int depth) = group.MinBy(item => item.sign.Staff);
            var times = group.GroupBy(item => item.repeat.Time)
                             .Select(time => time.Min(item => item.sign.Start)).Order().ToList();
            bool below = group.All(item => item.sign.Stem < 0);
            string count = repeat.Count + (repeat.IsVaried ? "?×" : "×");
            repeats.Add(new ScoreRepeat(first.Staff, times[0], group.Max(item => item.sign.End),
                                        count, below, depth, times, repeat.Token) {
                Group = repeat.Group,
            });
        }
        return repeats;
    }


    // WRITE SETTINGS
    // Look at the values in effect, so that leaving braces can put a previous value back in
    // sight even though there is no new word for it. Parts can differ on the same staff.
    //
    List<ScoreSetting> WriteSettings(SynthTune tune) {
        var settings = new List<ScoreSetting>();
        // A very short or long duration can be outside the range of the music font.
        // Leave the precise notation in sight beside its nearest sign.
        foreach(ScoreSign sign in Signs) {
            if(sign.Word is null || sign.Wait is not null) continue;
            NoteSign.Find(sign.Length, out bool exact);
            if(exact) continue;
            string text = sign.Word.Token.Text;
            if(!text.Contains(':') && sign.Word.Settings.TryGetValue('d', out SynthToken length)) {
                text += ":" + length.Text[2..];
            }
            settings.Add(new ScoreSetting(sign.Staff, sign.Start, sign.Start, text, sign.Stem < 0,
                                           sign.Word.Token, '\0', false));
        }
        var last = new Dictionary<(int Staff, int Voice, char Kind), string>();
        var starts = Signs.Where(sign => sign.Word is not null && sign.Word.Start == sign.Start)
                          .ToList();
        foreach(ScoreSign sign in starts) {
            SynthWord word = sign.Word;
            foreach(char kind in "travp") {
                SynthToken token = word.Settings.GetValueOrDefault(kind);
                string initial = kind switch {
                    't' => $"t={SynthTuneReader.DefaultTempo}",
                    'v' => "v=100",
                    _   => $"{kind}=0",
                };
                string value = token?.Text ?? initial;
                bool global = kind == 'r' || kind == 't' && !word.Parts.Any(part =>
                    token is not null && token.Start > part.Open.Start);
                var key = global ? (-1, 0, kind) : (sign.Staff, sign.Voice, kind);
                string before = last.GetValueOrDefault(key, initial);
                last[key] = value;
                if(before == value) continue;
                int staff = global ? 0 : sign.Staff;
                settings.Add(new ScoreSetting(staff, sign.Start, sign.Start, value,
                    !global && sign.Stem < 0, word.SetBy(kind), '\0', false) {
                    Global = global,
                });
            }
        }
        foreach(SynthRamp ramp in tune.Ramps) {
            char kind = ramp.Token.Text[0];
            var affected = starts.Where(sign => sign.Start >= ramp.Start &&
                sign.Start < ramp.End && ramp.Parts.SequenceEqual(
                    sign.Word.Parts.Take(ramp.Parts.Count)));
            foreach(var staff in affected.GroupBy(sign => sign.Staff)) {
                bool below = staff.All(sign => sign.Stem < 0);
                bool global = kind == 't' && ramp.Parts.Count == 0;
                int id = global ? 0 : staff.Key;
                settings.Add(new ScoreSetting(id, ramp.Start, ramp.End, ramp.Token.Text,
                    below, ramp.Token, kind, ramp.To > ramp.From) { Global = global });
                settings.Add(new ScoreSetting(id, ramp.End, ramp.End, ramp.Target.Text,
                    below, ramp.Target, '\0', false) { Global = global });
                if(global) break;
            }
        }
        return settings.OrderBy(setting => setting.Below)
            .DistinctBy(s => (s.Staff, s.Start, s.End, s.Text, s.Opens))
            .OrderBy(s => s.Start).ToList();
    }
}
