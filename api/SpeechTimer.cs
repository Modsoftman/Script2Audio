// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Finds out when each word of a dialog is spoken, for the subtitles. The words are known already,
// so nothing has to recognize them: it is enough to find which pause in the speech is which place
// in the text. TaskAGI's speech is almost silent in its pauses, so those are easy to find.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;


// WORD END
// What the punctuation after a word says about the pause there.
//
public enum WordEnd { None, Clause, Sentence }


// TIMED WORD
// A word of a dialog, with the punctuation that touches it. In Chinese and Japanese, which have no
// spaces, it is one character. HasSpace is whether there is a space in front of it. Start and End
// are when it is spoken, in seconds from the start of the speech, and IsBeforePause is whether
// there is a pause after it that can be heard. IsBeforeDivision is whether the user divided the
// dialog after it, which they mostly do where they heard a pause.
//
public class TimedWord {
    public string Text { get; init; }
    public bool HasSpace { get; init; }
    public WordEnd Ending { get; init; }
    public bool IsBeforeDivision { get; set; }

    // About how long it takes to say, compared with the others.
    public double Weight { get; init; }

    public double Start { get; set; }
    public double End { get; set; }
    public bool IsBeforePause { get; set; }
}


// SPEECH TIMER
// Divides the text of a dialog into words, and finds their times. The pauses and the text are
// matched so that together they fit best: each stretch between two pauses should have about as many
// words as there is time for, and a long pause should be at the end of a sentence or a clause. The
// words in a stretch are then spread over it, so a slow part doesn't put the rest out of step.
//
public static class SpeechTimer {
    // Pauses are looked for in steps of a hundredth of a second. Anything this many decibels below
    // the loud parts of the speech is one, if it is long enough not to be the start of a "p".
    const int StepsPerSecond = 100;
    const double QuietBelow = 32;
    const int ShortestPause = 8;

    // How many pauses in a row can be somewhere other than between two words.
    const int MostSkipped = 12;

    // What it costs if there is no pause at some punctuation. This and the other numbers for what
    // things cost, and for how long words are, were tried out on 100 long dialogs, with the times
    // that a speech recognizer found in them. Then 1 in 100 words was more than half a second off.
    const double NoPause = 3;

    // How much less a pause costs where the user divided the dialog. That settles it when the pause
    // could as well be a word away. Places that are clearly wrong cost at least twice as much more.
    const double AtDivision = 1.5;

    const double Impossible = 1e18;

    // Titles whose full stop doesn't end a sentence.
    static readonly HashSet<string> Titles =
        new(["mr", "mrs", "ms", "dr", "st", "prof"], StringComparer.OrdinalIgnoreCase);

    static readonly Regex Vowels = new("[aeiouy]+"), SilentEnding = new("(?<=[^aeiouy])e[ds]?$");

    record struct Pause(double Start, double End) {
        public readonly double Length => End - Start;
    }


    // SPLIT
    // The text has no directions in it. A dash between two words stays with the first, and
    // punctuation by itself goes with the word before it, or if there is none, the one after.
    //
    public static List<TimedWord> Split(string text) {
        var parts = new List<(string Text, bool HasSpace)>();
        var part = new StringBuilder();
        bool hasSpace = false;
        void Finish() {
            if(part.Length == 0) return;
            parts.Add((part.ToString(), hasSpace));
            part.Clear();
            hasSpace = false;
        }
        Rune before = default;
        foreach(Rune rune in text.EnumerateRunes()) {
            if(Rune.IsWhiteSpace(rune)) {
                Finish();
                hasSpace = true;
            } else {
                bool isLetter = Rune.IsLetterOrDigit(rune);
                bool startsWord = before.Value is '—' or '–' && isLetter ||
                                  isLetter && (IsWide(rune) || IsWide(before)) ||
                                  IsWide(before) && IsOpening(rune);
                // What opens a quotation waits for the word that it is in front of.
                if(startsWord && part.ToString().Any(char.IsLetterOrDigit)) Finish();
                part.Append(rune);
            }
            // A wide character's punctuation shouldn't make it look as if it had ended.
            if(Rune.IsWhiteSpace(rune) || Rune.IsLetterOrDigit(rune) || IsOpening(rune) ||
               rune.Value is '—' or '–') {
                before = rune;
            }
        }
        Finish();

        var joined = new List<(string Text, bool HasSpace)>();
        string opening = "";
        foreach((string piece, bool isApart) in parts) {
            string space = isApart ? " " : "";
            if(piece.Any(char.IsLetterOrDigit)) {
                joined.Add(opening == "" ? (piece, isApart) : (opening + space + piece, true));
                opening = "";
            } else if(joined.Count > 0) {
                joined[^1] = (joined[^1].Text + space + piece, joined[^1].HasSpace);
            } else {
                opening += (opening == "" ? "" : space) + piece;
            }
        }
        return joined.Select(word => new TimedWord {
            Text     = word.Text,
            HasSpace = word.HasSpace,
            Ending   = FindEnding(word.Text),
            Weight   = Weigh(word.Text),
        }).ToList();
    }


    // IS WIDE
    // Returns whether this is a Chinese or Japanese letter, or is as wide as one. Korean has spaces
    // between its words, so its letters aren't words of their own.
    //
    public static bool IsWide(Rune rune) {
        return rune.Value is >= 0x3000 and <= 0x30FF or >= 0x3400 and <= 0x4DBF
                          or >= 0x4E00 and <= 0x9FFF or >= 0xF900 and <= 0xFAFF
                          or >= 0xFF01 and <= 0xFF60 or >= 0x20000 and <= 0x3FFFF;
    }

    static bool IsOpening(Rune rune) {
        return Rune.GetUnicodeCategory(rune) is UnicodeCategory.OpenPunctuation
                                             or UnicodeCategory.InitialQuotePunctuation;
    }


    // FIND ENDING
    // Returns what the punctuation at the end of the word says.
    //
    static WordEnd FindEnding(string word) {
        string end = word.TrimEnd('"', '\'', '”', '’', '»', ')', ']', '」', '』', '）', ' ');
        if(end == "") return WordEnd.None;
        if(end[^1] == '.' && Titles.Contains(end[..^1].TrimStart('"', '“', '(', '\'', '‘'))) {
            return WordEnd.None;
        }
        return ".!?…。！？؟।".Contains(end[^1]) ? WordEnd.Sentence
             : ",;:—–、，；：،".Contains(end[^1]) ? WordEnd.Clause : WordEnd.None;
    }


    // WEIGH
    // Returns about how long the word takes to say, where a vowel is 1. This only has to be right
    // on average, as the pauses put it right every few words.
    //
    static double Weigh(string word) {
        double weight = 0;
        var latin = new StringBuilder();
        foreach(Rune rune in word.EnumerateRunes()) {
            if(Rune.IsDigit(rune)) {
                weight += 1.5;
            } else if(Rune.IsLetter(rune)) {
                bool isSyllable = IsWide(rune) || rune.Value is >= 0xAC00 and <= 0xD7A3;
                if(isSyllable) {
                    weight += 1.3;
                } else if(rune.Value < 0x250) {
                    // Without its accent, it is one of the letters that Vowels knows.
                    latin.Append(rune.ToString().Normalize(NormalizationForm.FormD)[0]);
                } else {
                    weight += 0.6;
                }
            }
        }
        if(latin.Length > 0) {
            string letters = latin.ToString().ToLowerInvariant();
            int syllables = Vowels.Count(SilentEnding.Replace(letters, ""));
            int consonants = letters.Count(c => !"aeiouy".Contains(c));
            weight += Math.Max(1, syllables) + 1.1 * consonants;
        }
        return Math.Max(weight, 0.5);
    }


    // SET TIMES
    // Finds the times of the words, from Split, in the samples of the speech. "rate" is in samples
    // of each channel a second.
    //
    public static void SetTimes(IReadOnlyList<TimedWord> words, ReadOnlySpan<short> samples,
                                int channels, int rate) {
        if(words.Count == 0) return;
        (double start, double end, List<Pause> pauses) = FindPauses(samples, channels, rate);
        if(!Match(words, start, end, pauses)) Match(words, start, end, []);
    }


    // FIND PAUSES
    // Returns when the speech starts and ends, and the pauses in between. "rate" is as for
    // SetTimes. If all of it is silent, it is as if all of it were speech.
    //
    static (double Start, double End, List<Pause> Pauses) FindPauses(ReadOnlySpan<short> samples,
                                                                     int channels, int rate) {
        int step = Math.Max(1, rate / StepsPerSecond) * channels;
        double seconds = (double)step / channels / rate;
        var levels = new double[samples.Length / step];
        for(int i = 0; i < levels.Length; i++) {
            double sum = 0;
            foreach(short sample in samples.Slice(i * step, step)) sum += (double)sample * sample;
            levels[i] = 10 * Math.Log10(sum / step + 1e-3);
        }
        var pauses = new List<Pause>();
        double whole = (double)samples.Length / channels / rate;
        if(levels.Length == 0) return (0, whole, pauses);

        double loud = levels.Order().ElementAt(levels.Length * 9 / 10), quiet = loud - QuietBelow;
        int first = Array.FindIndex(levels, level => level >= quiet);
        int last = Array.FindLastIndex(levels, level => level >= quiet);
        int from = -1;
        for(int i = first; i <= last; i++) {
            if(levels[i] < quiet) {
                if(from < 0) from = i;
                continue;
            }
            if(from >= 0 && i - from >= ShortestPause) {
                pauses.Add(new Pause(from * seconds, i * seconds));
            }
            from = -1;
        }
        return (first * seconds, (last + 1) * seconds, pauses);
    }


    // MATCH
    // Finds which of the pauses are after which of the words, and sets the times of the words. The
    // speech goes from "start" to "end". Returns false, and changes nothing, if there is no way to
    // match them, which always works without any pauses.
    //
    static bool Match(IReadOnlyList<TimedWord> words, double start, double end,
                      List<Pause> pauses) {
        // The end of the speech is like one more pause, which has to be after the last word.
        List<Pause> stops = [new Pause(start, start), .. pauses, new Pause(end, end)];
        int count = words.Count, last = stops.Count - 1;

        // These are running totals: of the weights, of what it costs to pass over the punctuation,
        // and of the lengths of the pauses and what it costs to pass over them.
        var weights = new double[count + 1];
        var unpaused = new double[count + 1];
        for(int i = 0; i < count; i++) {
            weights[i + 1] = weights[i] + words[i].Weight;
            unpaused[i + 1] = unpaused[i] + (words[i].Ending == WordEnd.None ? 0 : NoPause);
        }
        var silence = new double[last + 1];
        var skipped = new double[last + 1];
        for(int i = 1; i <= last; i++) {
            double length = stops[i].Length;
            silence[i] = silence[i - 1] + length;
            skipped[i] = skipped[i - 1] + (length < 0.12 ? 0.5 : length * 12);
        }
        double rate = Math.Max(end - start - silence[last], 0.01) / weights[count];

        // costs[i, j] is the least that it costs for the pause i to be after the first j words, and
        // origins[i, j] is the pause before it, and how many words are before that.
        var costs = new double[last + 1, count + 1];
        var origins = new (int Stop, int Word)[last + 1, count + 1];
        for(int i = 0; i <= last; i++) {
            for(int j = 0; j <= count; j++) costs[i, j] = i + j == 0 ? 0 : Impossible;
        }
        for(int i = 1; i <= last; i++) {
            for(int j = i == last ? count : 1; j <= (i == last ? count : count - 1); j++) {
                double here = i == last ? 0 : CostOf(stops[i].Length, words[j - 1]);
                for(int h = Math.Max(0, i - 1 - MostSkipped); h < i; h++) {
                    double spoken = SpokenBetween(h, i);
                    double fixedCost = here + skipped[i - 1] - skipped[h] + unpaused[j - 1];
                    for(int k = j - 1; k >= 0; k--) {
                        double expected = (weights[j] - weights[k]) * rate;
                        // Without any pauses, all the words have to fit.
                        if(last > 1 && expected > spoken * 2.5 + 1.5) break;
                        if(costs[h, k] >= Impossible) continue;
                        double cost = costs[h, k] + fixedCost - unpaused[k] +
                                      CostOfMisfit(spoken, expected);
                        if(cost >= costs[i, j]) continue;
                        costs[i, j] = cost;
                        origins[i, j] = (h, k);
                    }
                }
            }
        }
        if(costs[last, count] >= Impossible) return false;

        for(int i = last, j = count; i > 0;) {
            (int h, int k) = origins[i, j];
            words[j - 1].IsBeforePause = i < last;
            double all = weights[j] - weights[k], spoken = SpokenBetween(h, i);
            for(int w = k; w < j; w++) {
                words[w].Start = TimeAt(h, i, spoken * (weights[w] - weights[k]) / all, false);
                words[w].End = TimeAt(h, i, spoken * (weights[w + 1] - weights[k]) / all, true);
            }
            (i, j) = (h, k);
        }
        return true;

        // How much is spoken between two of the stops.
        double SpokenBetween(int from, int to) =>
            stops[to].Start - stops[from].End - (silence[to - 1] - silence[from]);

        // When that much has been spoken after a stop, passing over the pauses before the next one.
        double TimeAt(int from, int to, double spoken, bool isEnd) {
            double time = stops[from].End + spoken;
            for(int i = from + 1; i < to; i++) {
                bool isAfter = isEnd ? time > stops[i].Start + 1e-6 : time >= stops[i].Start - 1e-6;
                if(isAfter) time += stops[i].Length;
            }
            return time;
        }
    }


    // COST OF MISFIT
    // Returns how unlikely it is that words take "spoken" seconds to say when "expected" is usual
    // for them. A big difference costs only in proportion, and not by its square, so that a part
    // that is much slower or faster than the rest is still matched to the pauses around it.
    //
    static double CostOfMisfit(double spoken, double expected) {
        double wrong = Math.Abs(spoken - expected) / Math.Sqrt(0.075 + 0.06 * expected);
        return wrong <= 1 ? wrong * wrong : 2 * wrong - 1;
    }


    // COST OF
    // Returns how unlikely a pause of "length" seconds is after the word.
    //
    static double CostOf(double length, TimedWord word) {
        double cost = word.Ending switch {
            WordEnd.Sentence => 8 * Math.Max(0, 0.3 - length),
            WordEnd.Clause   => 8 * Math.Max(0, 0.12 - length),
            _                => 1.5 + 6 * Math.Max(0, length - 0.3) + (length < 0.15 ? 1.5 : 0),
        };
        return word.IsBeforeDivision ? cost - AtDivision : cost;
    }
}
