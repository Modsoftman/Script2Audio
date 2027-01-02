// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Sheet music in spaces between staff lines. Y is down from the middle line of a staff.

using System;
using System.Collections.Generic;
using System.Linq;

public record PlacedHead(ScoreHead Head, double X, double Y, double Alter, double? Glide);


// PLACED NOTE
// One chord or rest. X is the column, with a small shift for heads that would touch.
// Each head's X and Alter (the place of its accidental) are relative to that.
//
public class PlacedNote(ScoreSign sign) {
    public ScoreSign Sign { get; } = sign;
    public List<PlacedHead> Heads { get; } = [];
    public double X { get; internal set; }
    public double End { get; internal set; }
    public double? ArticulationY { get; internal set; }
    public double Rest { get; internal set; }
    public bool WholeBar { get; internal set; }
    public int Direction { get; internal set; }
    public double Stem => X + 0.53 * Direction;
    public double Tip { get; internal set; }
    public bool Beamed { get; internal set; }
    public double Top { get; internal set; }
    public double Bottom { get; internal set; }
    public double Left { get; internal set; }
    public double Right { get; internal set; }
    public double Dots { get; internal set; }
}

public record ScoreStroke(double X, double End, double Y);
public record ScoreTie(double X, double Y, double End, double To, int Direction);
public record ScoreTuplet(double X, double End, double Y, int Count, int Direction, bool Bracket);
public record ScoreOctave(double X, double End, double Y, int Shift);
public record PlacedBar(double X, ScoreBar Bar, bool Changed, double KeyWidth);
public record PlacedClef(double BarX, ScoreClef Clef) {
    public double X => BarX - 1.6;
}
public record PlacedKey(double X, ScoreKey Key, int Cancel, int Skip) {
    int Naturals => Math.Abs(Cancel) - Skip;
    int Signs => Math.Abs(Key.Signature.Fifths);
    public string Label => Key.Signature.Name is null ? "" :
        (Key.Inferred ? "" : "k=") + Key.Signature.Name +
        (Key.MinorForm is null ? "" : $" [{Key.MinorForm}]");
    double LabelWidth => 0.8 * Label.Length + 0.6;
    public double Gap => Naturals > 0 && Signs > 0 ? 0.6 : 0;
    public double HeaderWidth => Math.Max(LabelWidth, Math.Max(2, Signs) * ScoreLayout.KeySpacing);
    public double SignsWidth(bool change) => (Signs + (change ? Naturals : 0)) *
        ScoreLayout.KeySpacing + (change ? Gap : 0);
    public double Width => Key.Start == 0 ? 0 : Math.Max(HeaderWidth, SignsWidth(true)) + 1;
}
public record PlacedSetting(double X, double End, double Y, ScoreSetting Setting);
public record PlacedRepeat(double X, double End, double Y, ScoreRepeat Repeat);
public record PlacedPedal(double X, double End, double Y, ScorePedal Pedal,
                          IReadOnlyList<double> Changes);


// SCORE ROW
// Only the staves that are shown have rows. Centre is relative to the top of the score.
//
public class ScoreRow(ScoreStaff staff) {
    public ScoreStaff Staff { get; } = staff;
    public double Centre { get; internal set; }
    public double Numbers { get; internal set; }
    public List<PlacedNote> Notes { get; } = [];
    public List<PlacedBar> Bars { get; } = [];
    public List<PlacedClef> Clefs { get; } = [];
    public List<ScoreStroke> Beams { get; } = [];
    public List<ScoreTuplet> Tuplets { get; } = [];
    public List<ScoreOctave> Octaves { get; } = [];
    public List<PlacedSetting> Settings { get; } = [];
    public List<PlacedRepeat> Repeats { get; } = [];
    public List<PlacedPedal> Pedals { get; } = [];
}


// SCORE LAYOUT
// Columns go by seconds, as parts can count beats at different speeds. A change of which
// staves are shown takes away all the extra room that only the hidden notes needed.
//
public class ScoreLayout {
    const double SameTime = 1e-9;
    public const double KeySpacing = 1.25;

    sealed class Column(double time) {
        public double Time { get; } = time;
        public double X, Left, Right, Bar, Clef, Key;
        public double BarX => X - Left - Bar - Key + 0.3;
    }

    readonly List<Column> columns = [];
    readonly Dictionary<double, Column> at = [];

    public IReadOnlyList<ScoreRow> Rows { get; }
    public IReadOnlyList<ScoreSign> Selectable { get; }
    public List<ScoreTie> Ties { get; } = [];
    public List<PlacedKey> Keys { get; } = [];
    public double KeyWidth { get; }
    public double Width { get; }
    public double Height { get; }
    public double FreeHeading { get; }

    public ScoreLayout(Score score, IReadOnlySet<int> hidden) {
        var rows = score.Staves.Where(staff => !hidden.Contains(staff.Id))
                               .Select(staff => new ScoreRow(staff)).ToList();
        Rows = rows;
        var signs = score.Signs.Where(sign => !hidden.Contains(sign.Staff)).ToList();
        SimplifyRests(signs);
        Selectable = signs.Where(sign => sign.Word is not null).ToList();
        var bars = score.Bars.Where(bar => !hidden.Contains(bar.Staff)).ToList();
        var keys = rows.Any(row => row.Staff.Clef != ScoreClef.Drums) ? score.Keys : [];
        var times = signs.SelectMany(sign => new[] { sign.Start, sign.End })
                         .Concat(keys.Select(key => key.Start))
                         .Concat(bars.Select(bar => bar.Start)).Append(0).Append(score.Seconds);
        foreach(double time in times.Distinct().Order()) {
            if(columns.Count == 0 || time - columns[^1].Time > SameTime) {
                columns.Add(new Column(time));
            }
            at.Add(time, columns[^1]);
        }
        var byStaff = rows.ToDictionary(row => row.Staff.Id);
        foreach(ScoreSign sign in signs) byStaff[sign.Staff].Notes.Add(new PlacedNote(sign));
        var meters = new Dictionary<int, Meter>();
        var changed = new HashSet<ScoreBar>();
        foreach(ScoreBar bar in bars) {
            bool change = meters.TryGetValue(bar.Staff, out Meter old) && old != bar.Meter;
            meters[bar.Staff] = bar.Meter;
            if(change) changed.Add(bar);
            Column column = at[bar.Start];
            if(bar.Start > SameTime) column.Bar = Math.Max(column.Bar, change ? 5 : 1);
        }
        foreach(ScoreRow row in rows) {
            PlaceHeads(row);
            foreach(ClefChange change in row.Staff.Changes) at[change.Start].Clef = 3.2;
        }

        // Keep the left margin still as keys scroll past. At a change, cancel only the
        // accidentals that go away, then write the new signature in full.
        int before = 0;
        foreach(ScoreKey key in keys) {
            int after = key.Signature.Fifths;
            int skip = Math.Sign(before) == Math.Sign(after)
                ? Math.Min(Math.Abs(before), Math.Abs(after)) : 0;
            var placed = new PlacedKey(0, key, before, skip);
            KeyWidth = Math.Max(KeyWidth, placed.HeaderWidth);
            at[key.Start].Key = placed.Width;
            Keys.Add(placed);
            before = after;
        }

        Column previous = null;
        foreach(Column column in columns) {
            double gap = previous is null ? 0.8 :
                previous.X + previous.Right + Math.Clamp(3.5 * Math.Sqrt(
                    column.Time - previous.Time), 1.4, 8);
            column.X = gap + column.Clef + column.Bar + column.Key + column.Left;
            previous = column;
        }
        foreach(ScoreBar bar in bars) {
            double x = bar.Start <= SameTime ? 0 : at[bar.Start].BarX;
            byStaff[bar.Staff].Bars.Add(new PlacedBar(x, bar, changed.Contains(bar),
                                                       at[bar.Start].Key));
        }
        for(int i = 0; i < Keys.Count; i++) {
            PlacedKey key = Keys[i];
            if(key.Width > 0) Keys[i] = key with { X = at[key.Key.Start].BarX + 1 };
        }

        var settings = score.Settings.Where(s => s.Global || byStaff.ContainsKey(s.Staff));
        var repeats = VisibleRepeats(score, byStaff, Selectable);
        double y = 0;
        bool free = false;
        foreach(ScoreRow row in rows) {
            if(row.Staff.IsFree && !free) {
                FreeHeading = y + 1.5;
                y += 3;
                free = true;
            }
            int id = row.Staff.Id;
            // A smaller clef goes just before the bar line. The key and meter go after it.
            foreach(ClefChange change in row.Staff.Changes) {
                row.Clefs.Add(new PlacedClef(at[change.Start].BarX, change.Clef));
            }
            foreach(PlacedNote note in row.Notes) {
                note.X += at[note.Sign.Start].X;
                note.End = at[note.Sign.End].X;
            }
            CentreRests(row);
            JoinBeams(row);
            JoinTuplets(row);
            var pedals = score.Pedals.Where(p => p.Staff == id ||
                p.Shared && hidden.Contains(p.Staff) && score.Staves[p.Staff].Group ==
                    row.Staff.Group);
            y = PlaceRow(row, y, row == rows[0], pedals,
                settings.Where(s => s.Global ? row == rows[0] : s.Staff == id),
                repeats.Where(r => r.Staff == id));
        }
        Height = y;
        Width = rows.SelectMany(row => row.Settings).Select(s => s.End)
                    .Append(columns[^1].X + columns[^1].Right).Max();
        JoinTies();
    }


    // FIND X
    // Interpolate even when the columns on the page aren't evenly spaced.
    //
    public double FindX(double seconds) {
        if(seconds <= 0) return columns[0].X;
        if(seconds >= columns[^1].Time) return columns[^1].X;
        int first = 0, last = columns.Count - 1;
        while(first + 1 < last) {
            int middle = (first + last) / 2;
            if(columns[middle].Time < seconds) first = middle; else last = middle;
        }
        Column a = columns[first], b = columns[last];
        return a.X + (b.X - a.X) * (seconds - a.Time) / (b.Time - a.Time);
    }


    // CENTRE RESTS
    // A rest alone for the entire bar hangs from the fourth line even in 3/4. Keep the
    // actual length and onset in the sign for playback, marking and editing.
    //
    void CentreRests(ScoreRow row) {
        if(row.Staff.IsFree) return;
        foreach(PlacedNote note in row.Notes) {
            ScoreSign sign = note.Sign;
            if(sign.Heads.Count != 0 || sign.Stem != 0 || sign.Wait is not null) continue;
            PlacedBar bar = row.Bars.FirstOrDefault(b =>
                Math.Abs(b.Bar.Start - sign.Start) < SameTime);
            if(bar is null) continue;
            Meter meter = bar.Bar.Meter;
            if(sign.Length != new Fraction(4L * meter.Beats, meter.Unit)) continue;
            double left = bar.X + bar.KeyWidth + (bar.Changed ? 4 : 0);
            double right = sign.End == columns[^1].Time ? note.End : at[sign.End].BarX;
            note.X = (left + right) / 2;
            note.WholeBar = true;
        }
    }


    // SIMPLIFY RESTS
    // Parallel parts can start with rests just to let an earlier note ring over a later
    // one. Leave the words in the score, but don't draw those rests or a silent voice's
    // whole bar where another voice already accounts for the time. Keep breaks within a
    // phrase, waits, tuplets and the rests of a staff on its own.
    //
    static void SimplifyRests(List<ScoreSign> signs) {
        var omitted = new HashSet<ScoreSign>(ReferenceEqualityComparer.Instance);
        var parts = signs.Where(s => s.Word is { IsFree: false, Parts.Count: > 0 });
        foreach(var bar in parts.GroupBy(s => (s.Staff, s.Bar))) {
            if(!bar.Any(s => s.Heads.Count == 0)) continue;
            var voices = bar.GroupBy(s => s.Voice).Select(group => group.ToList()).ToList();
            if(voices.Count == 1) continue;
            foreach(var voice in voices) {
                ScoreSign rest = voice[0];
                if(rest.Heads.Count != 0 || rest.Word.IsWait || rest.Sign.Tuplet != 0) continue;
                // An assigned part has its own rests, such as the first beat of a waltz
                // accompaniment above the bass. Inner voices may still just delay a note.
                if(rest.FixedHand &&
                   rest.Word.Settings['h'].Start > rest.Word.Parts[^1].Open.Start) {
                    continue;
                }
                bool leading = rest.Word.Parts[^1].Start == rest.Start;
                if(!leading && voice.Any(s => s.Heads.Count != 0)) continue;
                if(voices.Any(other => other != voice && Covers(other, rest))) {
                    omitted.Add(rest);
                }
            }
        }
        if(omitted.Count > 0) signs.RemoveAll(omitted.Contains);

        static bool Covers(List<ScoreSign> voice, ScoreSign rest) {
            double end = rest.Start;
            bool heard = false;
            foreach(ScoreSign sign in voice) {
                if(sign.Start > end + SameTime || sign.Start >= rest.End - SameTime) break;
                if(sign.End <= rest.Start + SameTime) continue;
                heard |= sign.Heads.Count > 0;
                end = sign.End;
            }
            return heard && end >= rest.End - SameTime;
        }
    }

    static List<ScoreRepeat> VisibleRepeats(Score score, Dictionary<int, ScoreRow> rows,
                                            IReadOnlyList<ScoreSign> signs) {
        var visible = new List<ScoreRepeat>();
        foreach(ScoreRepeat repeat in score.Repeats) {
            if(rows.ContainsKey(repeat.Staff)) {
                visible.Add(repeat);
                continue;
            }
            // A hidden staff might have carried the bracket for several others.
            ScoreSign first = signs.Where(s => s.Start >= repeat.Start && s.Start < repeat.End &&
                s.Word.Repeats.Any(r => r.Group == repeat.Group)).MinBy(s => s.Staff);
            if(first is not null) visible.Add(repeat with { Staff = first.Staff });
        }
        return visible;
    }


    // PLACE HEADS
    // All the notes under a beam have to agree on the direction of their stems. For several
    // parts at once the writer already knows which is the higher one.
    //
    void PlaceHeads(ScoreRow row) {
        foreach(var group in row.Notes.GroupBy(n => n.Sign.Beam)) {
            int direction = group.Key == 0 ? 0 : ChooseDirection(group);
            foreach(PlacedNote note in group) {
                note.Direction = direction == 0 ? ChooseDirection([note]) : direction;
            }
        }
        foreach(var group in row.Notes.GroupBy(n => at[n.Sign.Start])) {
            var notes = group.ToList();
            Column column = group.Key;
            int octave = row.Staff.Clef == ScoreClef.Drums ? 0 : Octave(notes);
            if(octave != 0) {
                double start = column.Time;
                if(row.Octaves.LastOrDefault() is ScoreOctave last && last.Shift == octave &&
                   Math.Abs(last.End - start) < SameTime) {
                    start = last.X;
                    row.Octaves.RemoveAt(row.Octaves.Count - 1);
                }
                row.Octaves.Add(new ScoreOctave(start, notes.Max(n => n.Sign.End), 0, octave));
            }
            var placed = new List<PlacedNote>();
            var altered = new List<(double X, double Y)>();
            foreach(PlacedNote note in notes.OrderByDescending(n => n.Sign.Heads.Count)) {
                ScoreSign sign = note.Sign;
                if(sign.Wait is not null) {
                    note.Left = -0.6;
                    note.Right = sign.Wait.Split('\n').Max(line => line.Length) * 0.85;
                    note.Top = -1.9;
                    note.Bottom = 1.9;
                } else if(sign.Heads.Count == 0) {
                    PlaceRest(note, placed);
                } else {
                    PlaceChord(note, octave, placed, altered);
                }
                column.Left = Math.Max(column.Left, -note.Left - note.X);
                column.Right = Math.Max(column.Right, note.Right + note.X);
                placed.Add(note);
            }
        }

        static int ChooseDirection(IEnumerable<PlacedNote> notes) {
            int forced = notes.Select(n => n.Sign.Stem).FirstOrDefault(d => d != 0);
            if(forced != 0) return forced;
            var steps = notes.SelectMany(n => n.Sign.Heads).Select(h => h.Step);
            return steps.DefaultIfEmpty().Average() < 4 ? 1 : -1;
        }
    }

    // Don't gain a ledger line on one head at the expense of another.
    static int Octave(List<PlacedNote> notes) {
        var steps = notes.SelectMany(n => n.Sign.Heads).Select(h => h.Step).ToList();
        if(steps.Count == 0) return 0;
        int shift = steps.Max() >= 25 ? 14 : steps.Max() >= 18 ? 7 : steps.Min() <= -10 ? -7 : 0;
        while(shift != 0 && steps.Any(step => Cost(step - shift) > Cost(step))) {
            shift -= Math.Sign(shift) * 7;
        }
        return shift;

        static int Cost(int step) => Math.Max(0, Math.Abs(step - 4) - 4) / 2;
    }

    static void PlaceRest(PlacedNote note, List<PlacedNote> placed) {
        ScoreSign sign = note.Sign;
        var same = placed.FirstOrDefault(n => n.Sign.Heads.Count == 0 && n.Sign.Sign == sign.Sign
                                             && n.Sign.End == sign.End && n.Sign.Wait is null);
        double y = 0;
        if(same is not null) {
            note.X = same.X;
            y = same.Rest;
        } else if(placed.Count > 0) {
            int side = sign.Stem == 0 ? 1 : -sign.Stem;
            y = side * 2;
            bool Near(PlacedNote n) => n.Top < y + 1.5 && n.Bottom > y - 1.5;
            if(placed.Any(Near)) y += side;
            // Beside a long stem, shift sideways before the rest strays so far from
            // the staff that it could be read as belonging to the other hand.
            if(placed.Any(Near)) {
                y = side * 2;
                note.X = placed.Where(Near).Max(n => n.X + n.Right) + 0.9;
            }
        }
        note.Rest = y;
        note.Top = y - 1.7;
        note.Bottom = y + 1.7;
        note.Left = -0.9;
        note.Dots = 1;
        note.Right = 1 + sign.Sign.Dots * 0.6;
    }

    static void PlaceChord(PlacedNote note, int shift, List<PlacedNote> placed,
                           List<(double X, double Y)> altered) {
        ScoreSign sign = note.Sign;
        int direction = note.Direction;
        double last = double.NegativeInfinity;
        foreach(ScoreHead head in sign.Heads.OrderBy(h => direction * h.Step)) {
            double y = 2 - (head.Step - shift) / 2.0;
            double x = Math.Abs(y - last) < 1 ? direction * 1.08 : 0;
            if(x == 0) last = y;
            note.Heads.Add(new PlacedHead(head, x, y, 0, 2 - (head.Glide - shift) / 2.0));
        }
        // Equal heads can share the same space with a stem on either side.
        while(placed.Any(other => other.Heads.Any(a => note.Heads.Any(b =>
                  Math.Abs(a.X + other.X - b.X - note.X) < 1.06 && Math.Abs(a.Y - b.Y) < 1 &&
                  (a.Y != b.Y || other.Sign.Sign.IsHollow != sign.Sign.IsHollow ||
                   other.Sign.Sign.HasStem != sign.Sign.HasStem))))) {
            note.X += 1.2;
        }
        double left = note.Heads.Min(h => h.X) - 0.9;
        note.Left = left;
        for(int i = 0; i < note.Heads.Count; i++) {
            PlacedHead head = note.Heads[i];
            if(string.IsNullOrEmpty(head.Head.Accidental)) continue;
            double x = Math.Min(0, note.X) + left - 0.65;
            while(altered.Any(a => Math.Abs(a.X - x) < 1 && Math.Abs(a.Y - head.Y) < 3)) {
                x -= 1.2;
            }
            altered.Add((x, head.Y));
            note.Heads[i] = head with { Alter = x - note.X };
            note.Left = Math.Min(note.Left, x - note.X - 0.65);
        }
        note.Dots = note.Heads.Max(h => h.X) + 1;
        note.Right = note.Dots + 0.6 * sign.Sign.Dots;
        if(sign.Sign.Flags > 0 && sign.Beam == 0) note.Right += 0.7;
        if(note.Heads.Any(h => h.Glide.HasValue)) note.Right += 3;
        if(note.Heads.Any(h => h.Head.GlideAccidental is not null)) note.Right += 1;
        double top = note.Heads.Min(h => h.Y), bottom = note.Heads.Max(h => h.Y);
        note.Top = Math.Min(top, note.Heads.Min(h => h.Glide ?? h.Y)) - 1;
        note.Bottom = Math.Max(bottom, note.Heads.Max(h => h.Glide ?? h.Y)) + 1;
        foreach(PlacedHead head in note.Heads.Where(h => h.Head.Accidental is not null)) {
            note.Top = Math.Min(note.Top, head.Y - 1.8);
            note.Bottom = Math.Max(note.Bottom, head.Y + 1.5);
        }
        // Only the last piece of a split note lets go. Leave room for an open hi-hat
        // and put the mark in a space opposite the stem.
        if(!sign.IsTied && sign.Word is { Articulation: > 0 }) {
            double y = direction > 0 ? bottom + 1 : top - 1;
            if(direction < 0 && note.Heads.Any(h => h.Head.Name == "open")) y -= 1;
            if(Math.Abs(y) <= 2 && y == Math.Floor(y)) y += direction * 0.5;
            note.ArticulationY = y;
            note.Top = Math.Min(note.Top, y - 0.5);
            note.Bottom = Math.Max(note.Bottom, y + 0.5);
        }
        double stem = 3.5 + Math.Max(0, sign.Sign.Flags - 2) * 0.7;
        note.Tip = direction > 0 ? Math.Min(0, top - stem) : Math.Max(0, bottom + stem);
        if(sign.Sign.HasStem) {
            note.Top = Math.Min(note.Top, note.Tip - 0.3);
            note.Bottom = Math.Max(note.Bottom, note.Tip + 0.3);
        }
    }

    static void JoinBeams(ScoreRow row) {
        var groups = row.Notes.Where(n => n.Sign.Beam != 0 && n.Sign.Sign.Flags > 0 &&
                                          n.Heads.Count != 0).GroupBy(n => n.Sign.Beam);
        foreach(var group in groups) {
            var notes = group.ToList();
            if(notes.Count < 2) continue;
            int direction = notes[0].Direction;
            double tip = direction > 0 ? notes.Min(n => n.Tip) : notes.Max(n => n.Tip);
            for(int i = 0; i < notes.Count; i++) {
                PlacedNote note = notes[i];
                note.Tip = tip;
                note.Beamed = true;
                for(int j = 0; j < note.Sign.Sign.Flags; j++) {
                    double left = note.Stem, right = left;
                    if(i + 1 < notes.Count && notes[i + 1].Sign.Sign.Flags > j) {
                        right = notes[i + 1].Stem;
                    } else if(i == 0) {
                        right += 1;
                    } else if(notes[i - 1].Sign.Sign.Flags <= j) {
                        left -= 1;
                    } else {
                        continue;
                    }
                    row.Beams.Add(new ScoreStroke(left, right, tip + direction * j * 0.75));
                }
            }
        }
    }

    static void JoinTuplets(ScoreRow row) {
        foreach(var group in row.Notes.GroupBy(n => n.Sign.Voice)) {
            var notes = group.ToList();
            for(int i = 0; i < notes.Count; i++) {
                PlacedNote first = notes[i];
                int count = first.Sign.Sign.Tuplet;
                if(count == 0 || first.Sign.Wait is not null) continue;
                int direction = first.Direction;
                double edge = Math.Min(-2.2, Edge(first));
                int last = i;
                bool bracket = !first.Beamed;
                while(last + 1 < notes.Count && last + 1 - i < count) {
                    PlacedNote next = notes[last + 1];
                    if(next.Sign.Sign.Tuplet != count || next.Sign.Bar != first.Sign.Bar ||
                       Math.Abs(next.Sign.Start - notes[last].Sign.End) > SameTime) break;
                    last++;
                    bracket |= next.Sign.Beam != first.Sign.Beam;
                    edge = Math.Min(edge, Edge(next));
                }
                row.Tuplets.Add(new ScoreTuplet(first.X - 0.55, notes[last].X + 0.55,
                    direction * (edge - 1.1), count, direction, bracket && last > i));
                i = last;

                double Edge(PlacedNote n) => direction > 0
                    ? Math.Min(n.Top, n.Tip) : -Math.Max(n.Bottom, n.Tip);
            }
        }
    }


    // PLACE ROW
    // Work outwards from each staff. Overlapping settings have a line apiece, with the
    // innermost repeat immediately outside them. The bar numbers go above the first staff.
    //
    double PlaceRow(ScoreRow row, double start, bool first, IEnumerable<ScorePedal> pedals,
                    IEnumerable<ScoreSetting> settings,
                    IEnumerable<ScoreRepeat> repeats) {
        double above = Side(-1), below = Side(1);
        var pedalEnds = new List<double>();
        foreach(ScorePedal pedal in pedals) {
            int line = pedalEnds.FindIndex(end => end <= pedal.Start);
            if(line == -1) {
                line = pedalEnds.Count;
                pedalEnds.Add(pedal.End);
            } else {
                pedalEnds[line] = pedal.End;
            }
            var changes = pedal.Changes.Select(time => row.Bars.FirstOrDefault(
                b => b.Bar.Start == time)?.X ?? FindX(time)).ToList();
            row.Pedals.Add(new PlacedPedal(FindX(pedal.Start) - 0.7, FindX(pedal.End) - 0.1,
                                          below + 2.2 + 2.5 * line, pedal, changes));
        }
        below += 2.5 * pedalEnds.Count;
        row.Numbers = -above - 0.8;
        if(first && !row.Staff.IsFree) above += 1.6;
        row.Centre = start + above + 0.7;
        return row.Centre + below + 0.7;

        double Side(int side) {
            bool lower = side > 0;
            double space = row.Notes.Select(n => lower ? n.Bottom : -n.Top)
                              .Concat(row.Tuplets.Select(t => side * t.Y + 0.9))
                              .Append(3.8).Max();
            if(!lower && Keys.Count > 0 && row.Staff.Clef != ScoreClef.Drums) {
                space = Math.Max(space, 5.7);
            }
            bool found = false;
            for(int i = 0; i < row.Octaves.Count; i++) {
                ScoreOctave line = row.Octaves[i];
                if((line.Shift < 0) != lower) continue;
                found = true;
                row.Octaves[i] = line with {
                    X   = FindX(line.X) - 0.7,
                    End = FindX(line.End) - 1.15,
                    Y   = side * (space + 0.9),
                };
            }
            if(found) space += 1.8;
            var ends = new List<double>();
            foreach(ScoreSetting setting in settings.Where(s => s.Below == lower)) {
                double x = FindX(setting.Start) - 0.65;
                double end = setting.Ramp == '\0'
                    ? x + setting.Text.Length * 0.86 + 0.8
                    : Math.Max(x + 1.8, FindX(setting.End) - 1);
                int line = ends.FindIndex(last => last <= x);
                if(line < 0) {
                    line = ends.Count;
                    ends.Add(end);
                } else {
                    ends[line] = end;
                }
                row.Settings.Add(new PlacedSetting(x, end, side * (space + 1 + line * 1.9),
                                                   setting));
            }
            space += ends.Count * 1.9;
            // Number the lines from the outside in. Keep each inner repeat closer to
            // the staff, and separate parallel parts even when they have the same depth.
            var lines = new List<ScoreRepeat>();
            var brackets = new List<(ScoreRepeat Repeat, int Line)>();
            foreach(ScoreRepeat r in repeats.Where(r => r.Below == lower)
                                            .OrderBy(r => r.Start).ThenBy(r => r.Depth)) {
                int line = lines.FindLastIndex(a => a.Depth < r.Depth && a.End >= r.End) + 1;
                while(line < lines.Count && lines[line].End > r.Start + SameTime) line++;
                if(line == lines.Count) lines.Add(r); else lines[line] = r;
                brackets.Add((r, line));
            }
            foreach(var (r, line) in brackets) {
                double y = side * (space + (lines.Count - line) * 2.1 - 0.9);
                row.Repeats.Add(new PlacedRepeat(FindX(r.Start) - 0.7, FindX(r.End) - 1, y, r));
            }
            return space + lines.Count * 2.1;
        }
    }


    // JOIN TIES
    // Use the strike, as even the pitch or the hand can change during a tie. Y is relative
    // to the top of the score here, so a curve can go to another staff.
    //
    void JoinTies() {
        var strikes = Rows.SelectMany(row => row.Notes.SelectMany(note =>
            note.Heads.Select(head => (row, note, head)))).GroupBy(p => p.head.Head.Note);
        foreach(var strike in strikes) {
            var heads = strike.OrderBy(p => p.note.Sign.Start).ToList();
            for(int i = 0; i + 1 < heads.Count; i++) {
                var (row, note, head) = heads[i];
                var (other, next, to) = heads[i + 1];
                if(!note.Sign.IsTied || Math.Abs(next.Sign.Start - note.Sign.End) > SameTime) {
                    continue;
                }
                int side = note.Direction;
                Ties.Add(new ScoreTie(note.X + head.X + 0.4, row.Centre + head.Y + side * 0.5,
                                      next.X + to.X - 0.4, other.Centre + to.Y + side * 0.5,
                                      side));
            }
        }
    }
}
