// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Suggests missing keys and the form of a written or suggested minor key.

using System;
using System.Collections.Generic;
using System.Linq;


static class ScoreKeys {
    const int LeastBars = 3;
    const int MostBars = 8;
    const double Outside = -1.35;

    // Fit the sounding pitch first. The spelling distinguishes, for example, G flat from
    // F sharp. The tonic, third and fifth distinguish a key from its relative major or minor.
    sealed class Candidate(string name) {
        public readonly KeySignature Signature = KeySignature.Read(name).Value;
        readonly int tonic = SynthRecipe.ReadKey(name.TrimEnd('-') + "4").Value % 12;
        readonly bool minor = name.EndsWith('-');

        public bool IsTonic(int pitch) => pitch % 12 == tonic;

        // A handful of pitches can suggest several keys. For such a fragment look
        // for the complete tonic triad before putting a name on it.
        public bool HasEvidence(HashSet<int> pitches) =>
            pitches.Contains(tonic) && pitches.Contains((tonic + (minor ? 3 : 4)) % 12) &&
            (pitches.Count >= 5 || pitches.Contains((tonic + 7) % 12));

        // A dominant seventh chord can point to a different key. But in a blues the home
        // chord itself often has a flat seventh. Allow that only if the bass comes home
        // and all three notes of the major triad are here in the bar.
        public bool AllowsFlatSeventh(int home, HashSet<int> pitches) =>
            !minor && tonic == home && pitches.Contains(tonic) &&
            pitches.Contains((tonic + 4) % 12) && pitches.Contains((tonic + 7) % 12);

        // Name the form only when both the sixth and the seventh are heard, and agree
        // throughout this stretch. The three forms have the same written signature.
        public string MinorForm(IEnumerable<Bar> bars) {
            if(!minor) return null;
            var notes = bars.SelectMany(bar => bar.Pitches)
                            .Select(pitch => (pitch + 12 - tonic) % 12).ToHashSet();
            if(notes.Overlaps([1, 4, 6])) return null;
            return (notes.Contains(8), notes.Contains(9),
                    notes.Contains(10), notes.Contains(11)) switch {
                (true, false, true, false)                    => "nat.",
                (true, false, false, true)                    => "harm.",
                (false, true, false, true)                    => "mel.",
                (true, true, true, true) when IsMelodic(bars) => "mel.",
                _                                             => null,
            };
        }


        // IS MELODIC
        // Accept both forms of the sixth and seventh together only in a single line that
        // raises them going up to the tonic and lowers them coming down. A held or repeated
        // note can cross a bar line at any step of that turn.
        //
        bool IsMelodic(IEnumerable<Bar> bars) {
            ReadOnlySpan<int> turn = [-3, -1, 0, -2, -4];
            int step = 0, top = 0, previous = -1;
            foreach(Bar bar in bars) {
                if(bar.Line is null) return false;
                foreach(int pitch in bar.Line) {
                    if(pitch == previous) continue;
                    previous = pitch;
                    if(step == 0) {
                        if((pitch + 12 - tonic) % 12 < 8) continue;
                        top = pitch + 3;
                        if(!IsTonic(top)) return false;
                    }
                    if(pitch != top + turn[step]) return false;
                    if(++step == turn.Length) step = 0;
                }
            }
            return step == 0;
        }

        public double Fit(SynthTone tone) {
            int interval = (tone.Key + 12 - tonic) % 12;
            double fit = interval switch {
                0  => 1.25,
                7  => 0.92,
                2 or 5 => 0.55,
                3 when minor  => 0.75,
                4 when !minor => 0.75,
                8 or 10 when minor => 0.48,
                9 or 11 when !minor => 0.48,
                9 or 11 when minor => 0.04, // raised sixth and seventh
                _ => Outside,
            };
            char sign = tone.Name.Length == 3 ? tone.Name[1] : ' ';
            return fit + (sign == (Signature.Accidental(tone.Name[0])?[0] ?? ' ') ? 0.15 : 0);
        }
    }

    static readonly Candidate[] choices = KeySignature.Names.Select(name => new Candidate(name))
                                                             .ToArray();

    // Give long notes and the first beat more say, but each bar the same weight. A busy
    // accompaniment or a single long chord mustn't decide the key of a whole passage.
    internal class Bar(double start, bool writtenKey) {
        public double Start => start;
        public int Bass => bass % 12;
        public readonly HashSet<int> Pitches = [];
        public List<int> Line { get; private set; } = [];
        readonly double[] fits = new double[choices.Length];
        readonly double[] weights = new double[12];
        double first = double.PositiveInfinity;
        double last = double.NegativeInfinity;
        int bass = int.MaxValue;
        double total;

        public void Add(SynthTone tone, double beats, double time) {
            // The order of the pitches in a chord says nothing about the melody.
            if(time <= last + 1e-9) Line = null;
            Line?.Add(tone.Key);
            last = time;
            Pitches.Add(tone.Key % 12);
            if(writtenKey) return;
            first = Math.Min(first, time);
            if(time == first) bass = Math.Min(bass, tone.Key);
            double weight = beats * (time == Start ? 1.5 : 1);
            weights[tone.Key % 12] += weight;
            total += weight;
            for(int i = 0; i < choices.Length; i++) fits[i] += weight * choices[i].Fit(tone);
        }

        // The lowest pitch at the first attack gives a clue to the root of the chord.
        // Give it extra weight at the start of a phrase.
        public double Fit(int choice, int home, bool opening = false) {
            if(total == 0) return 0;
            double weight = opening ? 0.6 : 0.2;
            double fit = fits[choice];
            if(choices[choice].AllowsFlatSeventh(home, Pitches)) {
                fit += (0.2 - Outside) * weights[(home + 10) % 12];
            }
            return fit / total + (choices[choice].IsTonic(bass) ? weight : 0);
        }
    }

    public static string MinorForm(KeySignature signature, IEnumerable<Bar> bars) {
        return choices.First(choice => choice.Signature == signature).MinorForm(bars);
    }


    // SUGGEST
    // Look ahead before putting a key at a bar line. Stay with it through rests, ambiguous
    // bars and brief excursions. A new key must win clearly against both the old key and
    // its own nearest rival, with support across several bars.
    //
    public static IEnumerable<ScoreKey> Suggest(List<Bar> bars) {
        Bar first = bars.Find(bar => bar.Pitches.Count > 0);
        if(first is null) yield break;
        Bar last = bars.FindLast(bar => bar.Pitches.Count > 0);
        int home = first.Bass == last.Bass ? first.Bass : -1;
        int current = -1, since = 0;
        for(int start = 0; start + LeastBars <= bars.Count; start++) {
            var totals = new double[choices.Length];
            var pitches = new HashSet<int>();
            int heard = 0;
            for(int i = start; i < bars.Count && i < start + MostBars; i++) {
                Bar bar = bars[i];
                if(bar.Pitches.Count == 0) continue;
                heard++;
                pitches.UnionWith(bar.Pitches);
                for(int k = 0; k < totals.Length; k++) {
                    totals[k] += bar.Fit(k, home, opening: heard == 1);
                }
                if(heard < LeastBars || pitches.Count < 3) continue;
                int best = Array.IndexOf(totals, totals.Max());
                if(best == current) continue;
                double lead = totals[best] - totals.Where((_, k) => k != best).Max();
                // Unless the lead is decisive, listen to the whole phrase. It takes more
                // evidence to change a key than to suggest one at the start.
                bool more = i + 1 < bars.Count && i < start + MostBars - 1;
                double margin = more ? 0.25 : current < 0 ? 0.025 : 0.065;
                if(totals[best] < 0.55 * heard || lead < margin * heard ||
                   !choices[best].HasEvidence(pitches)) {
                    continue;
                }
                if(current >= 0) {
                    int support = 0;
                    for(int j = start; j <= i; j++) {
                        if(bars[j].Fit(best, home) > bars[j].Fit(current, home) + 0.05) support++;
                    }
                    if(support < Math.Max(LeastBars, heard * 0.6) ||
                       bars[start].Fit(best, home) <= bars[start].Fit(current, home)) {
                        continue;
                    }
                }
                if(current >= 0) yield return Describe(start);
                current = best;
                since = start;
                start += LeastBars - 1;
                break;
            }
        }
        if(current >= 0) yield return Describe(bars.Count);

        ScoreKey Describe(int end) {
            Candidate key = choices[current];
            return new ScoreKey(bars[since].Start, key.Signature, null, true) {
                MinorForm = key.MinorForm(bars.Skip(since).Take(end - since)),
            };
        }
    }
}
