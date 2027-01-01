// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Divides the parts of a tune among staves, then writes each word at its exact place.

using System;
using System.Collections.Generic;
using System.Linq;

class ScoreWriter {
    public List<ScoreStaff> Staves { get; } = [];
    public List<ScoreSign> Signs { get; } = [];
    public List<ScoreBar> Bars { get; } = [];
    public List<ScoreKey> Keys { get; } = [];

    const double SameTime = 1e-9;
    int nextBeam;
    // Bound the extra signs a huge multiplier can produce. A sign covering several bars
    // carries the written duration too, and still takes the full time.
    int remainingCuts = 4096;
    readonly Dictionary<double, Fraction> ends = [];

    // A piece of a word between two bar lines. "Beat" names a beaming group in this bar.
    record Piece(SynthWord Word, Fraction Length, double Start, double End,
                 int Number, int Beat, NoteSign Sign) {
        public int Voice, Beam;
        public bool StartsBar { get; init; }
        public IReadOnlyList<SynthTone> Heads = Word.Tones;
        public bool IsRest => Word.Tones.Count == 0;
        public int? Hand => Word.Settings.GetValueOrDefault('h')?.Text switch {
            "h=r" => 0,
            "h=l" => 1,
            _     => null,
        };
    }

    record Position(double Time, Fraction Place, SynthWord Word, int Bar);

    readonly List<Position> lines = [];

    public ScoreWriter(SynthTune tune, bool inferKeys) {
        foreach(SynthWord word in tune.Words) ends.TryAdd(word.End, word.Place + word.Length);
        var pieces = tune.Words.SelectMany(Divide).ToList();
        WriteKeys(pieces, inferKeys);
        lines.Sort((a, b) => a.Time.CompareTo(b.Time));
        var instruments = tune.Words.Where(word => word.Instrument is not null)
                              .Select(word => word.Instrument).Distinct().ToList();
        // A rest before the first i= has no instrument. Keep it with what follows it.
        string first = instruments.FirstOrDefault() ?? SynthRecipe.MusicName;
        var groups = pieces.GroupBy(piece => (piece.Word.IsFree, Name: piece.Word.Instrument ??
            tune.Words.FirstOrDefault(word => word.Instrument is not null &&
                                      word.Start >= piece.End)?.Instrument ?? first));
        foreach(var group in groups.OrderBy(g => g.Key.IsFree)
                                    .ThenBy(g => instruments.IndexOf(g.Key.Name))) {
            WriteGroup(group.OrderBy(piece => piece.Start).ToList(), group.Key.Name,
                       group.Key.IsFree);
        }
        foreach(ScoreStaff staff in Staves.Where(s => !s.IsFree)) Fill(staff, tune.Seconds);
    }


    // WRITE KEYS
    // A key change belongs even on staves that are silent here. Consider all parts together
    // before dividing hands or hiding staves. For a written minor key only the form is open.
    //
    void WriteKeys(List<Piece> pieces, bool infer) {
        var bars = new Dictionary<int, ScoreKeys.Bar>();
        KeySignature signature = default;
        foreach(Piece piece in pieces.OrderBy(piece => piece.Start)) {
            SynthWord word = piece.Word;
            if(word.Signature != signature) {
                Finish();
                signature = word.Signature;
                Keys.Add(new ScoreKey(piece.Start, signature, word.SetBy('k')));
            }
            if(!infer || word.IsFree || piece.Number <= 0) continue;
            if(signature.Name is not null && !signature.Name.EndsWith('-')) continue;
            if(!bars.TryGetValue(piece.Number, out ScoreKeys.Bar bar)) {
                bar = new ScoreKeys.Bar(piece.Start, writtenKey: signature.Name is not null);
                bars.Add(piece.Number, bar);
            }
            if(word.Instrument == "drums") continue;
            foreach(SynthTone tone in piece.Heads) {
                bar.Add(tone, piece.Length.ToDouble(), piece.Start);
            }
        }
        Finish();

        void Finish() {
            if(bars.Count == 0) return;
            var passage = bars.Values.OrderBy(b => b.Start).ToList();
            if(signature.Name is not null) {
                Keys[^1] = Keys[^1] with { MinorForm = ScoreKeys.MinorForm(signature, passage) };
                bars.Clear();
                return;
            }
            foreach(ScoreKey key in ScoreKeys.Suggest(passage)) {
                if(Keys.Count > 0 && Keys[^1].Start == key.Start) Keys.RemoveAt(Keys.Count - 1);
                // A pickup doesn't count as evidence for a key, but it is played in
                // the opening key. Leave later changes and written keys where they are.
                bool opening = Keys.Count == 0 && bars.TryGetValue(1, out var first) &&
                               key.Start == first.Start;
                Keys.Add(opening ? key with { Start = 0 } : key);
            }
            bars.Clear();
        }
    }


    // DIVIDE
    // Cut in quarter notes and ask the clock at each cut. Interpolating seconds instead would
    // move the bar lines during a tempo ramp or rubato.
    //
    IEnumerable<Piece> Divide(SynthWord word) {
        Fraction place = word.Place, end = place + word.Length;
        Meter meter = word.Meter;
        Fraction bar = new(4L * meter.Beats, meter.Unit);
        Fraction count = meter.BarsTo(place);
        var index = count.Top / count.Bottom;
        Fraction barStart = meter.Start + new Fraction(index * bar.Top, bar.Bottom);
        int number = word.Bar;
        double time = word.Start;
        do {
            bool free = word.IsFree;
            if(place == barStart && !free) lines.Add(new Position(time, place, word, number));
            Fraction stop = barStart + bar;
            bool single = free || remainingCuts == 0;
            Fraction next = single || end < stop ? end : stop;
            NoteSign sign = NoteSign.Find(next - place, out _);
            if(!single) next = place + FirstLength(next - place, sign);
            if(next < end) remainingCuts--;
            Fraction inBar = place - barStart;
            double beat = inBar.ToDouble() * meter.Unit / (meter.IsInThrees ? 12 : 4);
            double until = next == end ? word.End : word.Clock.SecondsAt(next);
            yield return new Piece(word, next - place, time, until, number,
                                   (int)Math.Floor(beat + SameTime), sign) {
                StartsBar = !free && place == barStart,
            };
            if(next == stop) {
                barStart = next;
                if(number < int.MaxValue) number++;
            }
            place = next;
            time = until;
        } while(place < end);
    }

    // NoteSign.Find gives a plain, undotted sign when the whole duration needs several.
    static Fraction FirstLength(Fraction length, NoteSign sign) {
        if(sign.Dots > 0 || sign.Tuplet > 0) return length;
        int unit = !sign.HasStem ? 1 : sign.IsHollow ? 2 : 4 << sign.Flags;
        Fraction cut = new(4, unit);
        return cut < length ? cut : length;
    }


    // NUMBER VOICES
    // Parallel branches need the sum of their widths, successive groups only the largest
    // width. Rank whole branches by pitch, so crossing melodies keep their directions.
    //
    static int NumberVoices(List<Piece> pieces, int depth = 0) {
        int width = 1;
        var parallel = pieces.Where(p => p.Word.Parts.Count > depth);
        foreach(var group in parallel.GroupBy(p => p.Word.Parts[depth].Group)) {
            int offset = 0;
            var branches = group.GroupBy(p => p.Word.Parts[depth].Index);
            foreach(var branch in branches.OrderByDescending(b =>
                b.SelectMany(p => p.Word.Tones).Select(t => t.Key).DefaultIfEmpty().Average())) {
                int count = NumberVoices(branch.ToList(), depth + 1);
                foreach(Piece piece in branch) piece.Voice += offset;
                offset += count;
            }
            width = Math.Max(width, offset);
        }
        return width;
    }

    void WriteGroup(List<Piece> pieces, string name, bool free) {
        int voices = NumberVoices(pieces);
        var tones = pieces.SelectMany(p => p.Word.Tones).ToList();
        ScoreClef best = BestClef(name, tones);
        bool canDivide = name is "marimba" or "music box" or "pad" or "strings" or "choir" or
                              "choir ooh" or "bell" or "chime";
        bool grand = name is "piano" or "organ" or "harp" || canDivide &&
                     (tones.Any(t => Ledgers(t, best) > 3) || pieces.Any(p => p.Hand.HasValue));
        if(!free) Beam(pieces, grand);
        bool shared = grand || canDivide || name is "drums" or "guitar" or "timpani";
        int count = grand ? 2 : shared ? 1 : voices;
        var parts = Enumerable.Range(0, count).Select(_ => new List<Piece>()).ToArray();
        if(grand) {
            DivideHands(pieces, parts);
        } else {
            foreach(Piece p in pieces) parts[shared ? 0 : p.Voice].Add(p);
        }
        int group = Staves.Count;
        for(int i = 0; i < count; i++) {
            var notes = parts[i].SelectMany(p => p.Heads).ToList();
            ScoreClef clef = grand ? i == 0 ? ScoreClef.Treble : ScoreClef.Bass
                                   : BestClef(name, notes);
            if(grand && i == 1 && notes.Count > 0 && notes.All(t => t.Key >= 48)) {
                clef = BestClef(name, notes);
            }
            string label = char.ToUpperInvariant(name[0]) + name[1..];
            if(grand) label += i == 0 ? ", upper" : ", lower";
            if(!shared && count > 1) label += $" {i + 1}";
            if(free) label += " (free)";
            var staff = new ScoreStaff(Staves.Count, label, name, clef, free, group);
            if(name == "cello" && parts[i].Count > 0) staff = CelloClefs(staff, parts[i]);
            Staves.Add(staff);
            WriteStaff(staff, parts[i], shared, grand);
        }
    }


    // CELLO CLEFS
    // At each bar line keep the cheapest way of reaching each of the three clefs, then
    // trace the best of them back from the end. A change must save six ledger lines, so a
    // passing high note won't change the clef twice. Prefer bass if it costs only a little
    // more to read. Without bar lines the whole passage gets one choice.
    //
    static ScoreStaff CelloClefs(ScoreStaff staff, List<Piece> pieces) {
        const int ledger = 5, change = 6 * ledger;
        ScoreClef[] clefs = [ScoreClef.Bass, ScoreClef.Tenor, ScoreClef.Treble];
        var starts = new List<double>();
        var costs = new List<int[]>();
        foreach(Piece piece in pieces) {
            if(costs.Count == 0 || piece.StartsBar) {
                starts.Add(piece.Start);
                costs.Add(new int[clefs.Length]);
            }
            foreach(SynthTone tone in piece.Heads) {
                for(int i = 0; i < clefs.Length; i++) {
                    costs[^1][i] += ledger * Ledgers(tone, clefs[i]) + (i == 0 ? 0 : 3);
                }
            }
        }
        var from = new int[costs.Count, clefs.Length];
        for(int bar = 1; bar < costs.Count; bar++) {
            int[] previous = costs[bar - 1];
            int best = Array.IndexOf(previous, previous.Min());
            for(int i = 0; i < clefs.Length; i++) {
                int other = previous[best] + change;
                from[bar, i] = previous[i] <= other ? i : best;
                costs[bar][i] += Math.Min(previous[i], other);
            }
        }
        var changes = new List<ClefChange>();
        int current = Array.IndexOf(costs[^1], costs[^1].Min());
        for(int bar = costs.Count - 1; bar > 0; bar--) {
            int before = from[bar, current];
            if(before == current) continue;
            changes.Add(new ClefChange(starts[bar], clefs[current]));
            current = before;
        }
        changes.Reverse();
        return staff with { Clef = clefs[current], Changes = changes };
    }

    void Beam(List<Piece> pieces, bool grand) {
        foreach(var voice in pieces.GroupBy(p => p.Voice)) {
            Piece last = null;
            foreach(Piece p in voice) {
                if(p.IsRest || p.Sign.Flags == 0 || IsWide(p) && !(grand && p.Hand.HasValue)) {
                    last = null;
                    continue;
                }
                if(last is not null && Math.Abs(p.Start - last.End) < SameTime &&
                   (!grand || p.Hand == last.Hand) &&
                   p.Number == last.Number && p.Beat == last.Beat &&
                   p.Word.Meter == last.Word.Meter && p.Word.Signature == last.Word.Signature &&
                   p.Word.Parts.SequenceEqual(last.Word.Parts)) {
                    if(last.Beam == 0) last.Beam = ++nextBeam;
                    p.Beam = last.Beam;
                }
                last = p;
            }
        }
    }

    static bool IsWide(Piece p) => p.Word.Tones.Count > 1 &&
        p.Word.Tones.Max(t => t.Key) - p.Word.Tones.Min(t => t.Key) > 12;

    static void DivideHands(List<Piece> pieces, List<Piece>[] hands) {
        var beams = pieces.Where(p => p.Beam != 0).ToLookup(p => p.Beam);
        var last = new Dictionary<int, int>();
        // A voice can start with rests. Put them with its first attack instead of
        // assuming that every voice except the highest one starts in the bass.
        var first = pieces.Where(p => !p.IsRest).DistinctBy(p => p.Voice)
                          .ToDictionary(p => p.Voice);
        foreach(Piece p in pieces) {
            if(p.Hand is int chosen) {
                hands[chosen].Add(p);
                last[p.Voice] = chosen;
                continue;
            }
            if(IsWide(p)) {
                foreach(var chord in p.Word.Tones.GroupBy(t => t.Key >= 48 ? 0 : 1)) {
                    hands[chord.Key].Add(p with { Heads = chord.ToList() });
                }
                continue;
            }
            Piece guide = p.IsRest && !last.ContainsKey(p.Voice)
                ? first.GetValueOrDefault(p.Voice, p) : p;
            var notes = guide.Beam == 0 ? guide.Word.Tones
                                         : beams[guide.Beam].SelectMany(b => b.Word.Tones);
            int balance = notes.Sum(t => Ledgers(t, ScoreClef.Treble) - Ledgers(t, ScoreClef.Bass));
            int hand = guide.Hand ?? (balance == 0
                ? last.GetValueOrDefault(p.Voice, p.Voice == 0 ? 0 : 1)
                : balance > 0 ? 1 : 0);
            last[p.Voice] = hand;
            hands[hand].Add(p);
        }
        if(hands.Any(h => h.Count == 0) && pieces.Any(p => p.Voice > 0) &&
           !pieces.Any(p => p.Hand.HasValue || IsWide(p))) {
            foreach(var hand in hands) hand.Clear();
            foreach(Piece p in pieces) hands[p.Voice == 0 ? 0 : 1].Add(p);
        }
    }

    static ScoreClef BestClef(string name, List<SynthTone> tones) => name switch {
        "violin" or "flute" or "oboe" or "clarinet" or "trumpet" => ScoreClef.Treble,
        "viola"             => ScoreClef.Alto,
        "double bass"       => ScoreClef.Bass8,
        "tuba" or "timpani" => ScoreClef.Bass,
        "guitar"            => ScoreClef.Treble8,
        "drums"             => ScoreClef.Drums,
        _ => tones.Sum(t => Ledgers(t, ScoreClef.Bass)) <
             tones.Sum(t => Ledgers(t, ScoreClef.Treble)) ? ScoreClef.Bass : ScoreClef.Treble,
    };

    static int Ledgers(SynthTone tone, ScoreClef clef) =>
        Math.Max(0, Math.Abs(Step(tone.Name, clef) - 4) - 4) / 2;

    static int Step(string name, ScoreClef clef) {
        if(clef == ScoreClef.Drums) {
            return name switch {
                "kick"          => 1,
                "low"           => 3,
                "mid"           => 6,
                "high"          => 7,
                "ride"          => 8,
                "hat" or "open" => 9,
                "crash"         => 10,
                _               => 5,
            };
        }
        int bottom = clef switch {
            ScoreClef.Bass    => 18,
            ScoreClef.Bass8   => 11,
            ScoreClef.Alto    => 24,
            ScoreClef.Tenor   => 22,
            ScoreClef.Treble8 => 23,
            _                 => 30,
        };
        return (name[^1] - '0') * 7 + "CDEFGAB".IndexOf(name[0]) - bottom;
    }

    void WriteStaff(ScoreStaff staff, List<Piece> pieces, bool shared, bool grand) {
        var altered = new Dictionary<(int Bar, int Step), string>();
        int next = 0;
        foreach(Piece p in pieces) {
            while(next < Keys.Count && Keys[next].Start <= p.Start) {
                altered.Clear();
                next++;
            }
            KeySignature signature = next == 0 ? default : Keys[next - 1].Signature;
            int stem = 0;
            if(shared && p.Word.Parts.Count > 0) {
                var together = pieces.Where(other => other.Start < p.End - SameTime &&
                    other.End > p.Start + SameTime && other.Voice != p.Voice);
                if(together.Any()) stem = together.Any(other => other.Voice < p.Voice) ? -1 : 1;
            }
            ScoreClef clef = staff.ClefAt(p.Start);
            var heads = new List<ScoreHead>();
            foreach(SynthTone tone in p.Heads) {
                int step = Step(tone.Name, clef);
                string accidental = null;
                if(clef != ScoreClef.Drums) {
                    var key = (p.Number, step);
                    string change = tone.Name.Length == 3 ? tone.Name[1].ToString() : null;
                    string usual = signature.Accidental(tone.Name[0]);
                    if(altered.GetValueOrDefault(key, usual) != change) accidental = change ?? "n";
                    altered[key] = change;
                }
                string target = p.End == p.Word.End ? tone.Glide : null;
                int? glide = target is null ? null : Step(target, clef);
                string changeAtEnd = target?.Length == 3 ? target[1].ToString() : null;
                if(glide is int to) {
                    string usual = signature.Accidental(target[0]);
                    string before = altered.GetValueOrDefault((p.Number, to), usual);
                    changeAtEnd = before == changeAtEnd ? null : changeAtEnd ?? "n";
                }
                heads.Add(new ScoreHead(tone.Name, step, accidental, tone.Note, glide) {
                    GlideAccidental = changeAtEnd,
                });
            }
            SynthWord word = p.Word;
            string wait = null;
            if(word.IsFree && word.IsWait) {
                wait = word.Token.Text;
                if(word.IsPicked) {
                    wait += FormattableString.Invariant($"\n= {word.Length.ToDouble():0.##}");
                }
            }
            Signs.Add(new ScoreSign(staff.Id, word, p.Start, p.End, p.Number, p.Voice, stem,
                p.Beam, p.Sign, !p.IsRest && (word.IsTied || p.End < word.End), heads, wait) {
                Length = p.Length,
                InsertAt = word.Token.Start,
                FixedHand = grand && p.Hand.HasValue,
            });
        }
    }


    // FILL
    // Borrow bar lines from the other instruments while this one is silent. Where another
    // clock crosses music of this staff, only this staff's bar lines apply.
    //
    void Fill(ScoreStaff staff, double seconds) {
        var own = Signs.Where(s => s.Staff == staff.Id).ToList();
        var byWord = own.ToLookup(s => s.Word);
        var bars = new List<Position>();
        foreach(var group in lines.GroupBy(line => line.Time)) {
            var local = group.Where(line => byWord.Contains(line.Word)).ToList();
            bool crosses = own.Any(s => s.Start < group.Key - SameTime &&
                                        s.End > group.Key + SameTime);
            if(local.Count == 0 && (crosses ||
               own.Any(s => Math.Abs(s.Start - group.Key) < SameTime))) {
                continue;
            }
            Position line = local.FirstOrDefault() ?? group.First();
            if(bars.Count > 0 && bars[^1].Time > line.Time - SameTime) continue;
            bars.Add(line);
            int stem = local.Count == 1 && crosses ? byWord[line.Word].First().Stem : 0;
            SynthToken meter = line.Word.Settings.GetValueOrDefault('m');
            Bars.Add(new ScoreBar(staff.Id, line.Time, line.Bar, line.Word.Meter,
                                  meter is null, stem) { Token = line.Word.SetBy('m') });
            // The first m= marks the downbeat. Print it before the pickup instead of
            // showing a spurious change from the default 4/4 at bar 1.
            if(bars.Count == 2 && line.Bar == 1 && meter is not null &&
               Bars[^2] is { Number: 0, IsImplicit: true } pickup) {
                Bars[^2] = pickup with { Meter = line.Word.Meter, IsImplicit = false,
                                         Token = Bars[^1].Token };
            }
        }
        double start = 0;
        SynthWord before = null;
        foreach(ScoreSign sign in own) {
            if(sign.Start > start + SameTime) WriteGap(start, sign.Start, before, sign.Word);
            if(sign.End > start) (start, before) = (sign.End, sign.Word);
        }
        if(seconds > start + SameTime) WriteGap(start, seconds, before, null);

        void WriteGap(double left, double right, SynthWord previous, SynthWord next) {
            int insert = previous?.Parts.LastOrDefault()?.EndToken.Start ??
                         next?.Token.Start ?? previous?.Token.End ?? 0;
            var cuts = bars.Where(bar => bar.Time > left + SameTime &&
                                         bar.Time < right - SameTime)
                           .Select(bar => bar.Time).Append(right);
            foreach(double until in cuts) {
                Position bar = bars.LastOrDefault(b => b.Time <= left + SameTime);
                SynthWord reference = bar?.Word ?? previous ?? next;
                if(reference is null) return;
                Fraction from = left == previous?.End ? previous.Place + previous.Length
                                                      : bar?.Place ?? Fraction.Zero;
                Fraction to = until == next?.Start ? next.Place :
                    bars.FirstOrDefault(b => b.Time == until)?.Place ??
                    ends.GetValueOrDefault(until, from);
                Fraction length = to - from;
                if(length < Fraction.Zero || length == Fraction.Zero) {
                    length = new Fraction(4L * reference.Meter.Beats, reference.Meter.Unit);
                }
                // A gap may take several rests, for instance five beats of a 7/4 bar.
                double time = left;
                while(length > Fraction.Zero) {
                    NoteSign rest = NoteSign.For(length);
                    Fraction part = remainingCuts == 0 ? length : FirstLength(length, rest);
                    double end = until;
                    if(part < length) {
                        remainingCuts--;
                        end = reference.Clock.SecondsAt(from + part);
                        if(!(end > time && end < until)) {
                            end = time + (until - time) * part.ToDouble() / length.ToDouble();
                        }
                    }
                    Signs.Add(new ScoreSign(staff.Id, null, time, end, bar?.Bar ?? 0, 0, 0, 0,
                        rest, false, [], null) { Length = part, InsertAt = insert });
                    time = end;
                    from += part;
                    length -= part;
                }
                left = until;
            }
        }
    }
}
