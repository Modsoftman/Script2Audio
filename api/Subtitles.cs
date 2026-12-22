// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Makes the subtitles of a script, as an SRT file to go beside its audio. SpeechTimer finds when
// the words are spoken, and this divides them into subtitles that are easy to read.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;


// SUBTITLE
// The lines to show from Start to End, in milliseconds from the start of the audio.
//
public record Subtitle(long Start, long End, IReadOnlyList<string> Lines);


// SUBTITLES
// Makes them from a mix. They have the words as they are written in the script, without any
// directions or pronunciations.
//
public static class Subtitles {
    public const string Extension = ".srt";

    // The usual limits for subtitles: how wide a line can be, where most letters are 1, and how
    // many seconds one should last. A Chinese or Japanese letter counts as more, so that there are
    // about 16 in a line, which also makes the reading speed about right for them.
    const double LineWidth = 42, WideLetter = 2.6;
    const double LongestTime = 7, ShortestTime = 1.2;

    // More than this much to read in a second is too fast for some.
    const double ReadingSpeed = 17;

    // How long a subtitle stays after its words, if there is time, and at least how long it is
    // there, in milliseconds. When two people speak at once, changes that are closer together than
    // Flicker are made at the same time.
    const long Linger = 300, ShortestShown = 1000, Flicker = 500;

    // English words that are good to start a subtitle or a line with, and bad to end one with.
    static readonly HashSet<string> Openers = MakeSet(
        "and but or so because when while as that which who where if then with from into for to " +
        "of in on at by like until before after than through over under");
    static readonly HashSet<string> Leaders = MakeSet(
        "a an the his her their its my your our this that and but or to of in on at by for with " +
        "from into as was were is are had has have not very she he they it i you we");

    // One subtitle, while it can still change.
    class Cue {
        public long Start, End;
        public List<string> Lines;
    }

    static HashSet<string> MakeSet(string words) =>
        new(words.Split(' '), StringComparer.OrdinalIgnoreCase);


    // MAKE
    // Returns the subtitles for the mix in "layout", in order, with the names of the speakers if
    // "options" say so. If "chapter" isn't null, they are only for that, and their times are from
    // its start. No two are there at once: people who speak at the same time share one, with a
    // dash in front of each. Throws if "cancellation" is cancelled.
    //
    public static IReadOnlyList<Subtitle> Make(MixLayout         layout,
                                               ExportOptions     options,
                                               MixChapter        chapter = null,
                                               CancellationToken cancellation = default) {
        long from = chapter?.Start ?? 0, until = chapter?.End ?? layout.Length;
        var cues = new List<Cue>();
        string speaker = null;
        foreach((Dialog dialog, MixClip clip) in layout.Speech) {
            cancellation.ThrowIfCancellationRequested();
            if(clip.Start >= until || clip.End <= from) continue;
            string text = ScriptParser.Direction.Replace(dialog.Written ?? dialog.Text, " ");
            List<TimedWord> words = SpeechTimer.Split(text);
            SpeechTimer.SetTimes(words, MemoryMarshal.Cast<byte, short>(clip.Pieces[0].Samples),
                                 clip.Channels, MixLayout.Rate);
            string name = dialog.Character.Name;
            bool isNamed = options.SpeakerNames && name != speaker &&
                           !name.Equals(options.Unnamed, StringComparison.OrdinalIgnoreCase);
            speaker = name;
            cues.AddRange(Divide(words, isNamed ? name + ": " : "",
                                 MixLayout.ToSeconds(clip.Start - from)));
        }
        return Combine(cues, ToMilliseconds(MixLayout.ToSeconds(until - from)));
    }


    // SUGGEST UNNAMED
    // Returns the ExportOptions.Unnamed to suggest for "script", when "last" was chosen before. A
    // choice stays if it was nobody or if the character is in this script too. If not, it is the
    // narrator or, without one, whoever has the most to say.
    //
    public static string SuggestUnnamed(ScriptDocument script, string last) {
        if(last == ExportOptions.Nobody) return last;
        List<string> names = script.Voices.Select(voice => voice.Name.Trim())
                                          .Where(name => name != "").ToList();
        return names.Find(name => name.Equals(last, StringComparison.OrdinalIgnoreCase))
            ?? names.Find(name => name.Equals("Narrator", StringComparison.OrdinalIgnoreCase))
            ?? names.Find(name => name.Contains("Narrator", StringComparison.OrdinalIgnoreCase))
            ?? names.MaxBy(name => script.Entries
                .Where(entry => entry.IsDialog && entry.Speaker?.Name.Trim() == name)
                .Sum(entry => ScriptParser.Direction.Replace(entry.Words, "").Length))
            ?? "";
    }


    // WRITE
    // Writes "subtitles" to "output" as an SRT file.
    //
    public static void Write(IReadOnlyList<Subtitle> subtitles, Stream output) {
        var text = new StringBuilder();
        for(int i = 0; i < subtitles.Count; i++) {
            Subtitle subtitle = subtitles[i];
            text.Append(CultureInfo.InvariantCulture, $"{i + 1}\r\n");
            text.Append($"{WriteTime(subtitle.Start)} --> {WriteTime(subtitle.End)}\r\n");
            foreach(string line in subtitle.Lines) text.Append(line).Append("\r\n");
            text.Append("\r\n");
        }
        output.Write(Encoding.UTF8.GetBytes(text.ToString()));
    }


    // WRITE FILE
    // Writes the file of subtitles for the audio of "layout" at "audioPath", if "options" ask for
    // one. A file that is there already stays as it was if this throws, which it does if
    // "cancellation" is cancelled or the file can't be written.
    //
    public static void WriteFile(MixLayout         layout,
                                 ExportOptions     options,
                                 string            audioPath,
                                 CancellationToken cancellation = default) {
        if(!options.Subtitles) return;
        IReadOnlyList<Subtitle> subtitles = Make(layout, options, cancellation: cancellation);
        Mixer.WriteFile(PathFor(audioPath), output => Write(subtitles, output));
    }


    // PATH FOR
    // Returns where the subtitles of the audio at "audioPath" go. Players look for them there.
    //
    public static string PathFor(string audioPath) => Path.ChangeExtension(audioPath, Extension);

    static string WriteTime(long milliseconds) {
        TimeSpan time = TimeSpan.FromMilliseconds(milliseconds);
        return string.Create(CultureInfo.InvariantCulture,
            $"{(int)time.TotalHours:00}:{time:mm\\:ss\\,fff}");
    }

    static long ToMilliseconds(double seconds) => (long)Math.Round(seconds * 1000);


    // DIVIDE
    // Returns the subtitles for one dialog, whose words are "words", and which starts at "offset",
    // in seconds. "name" goes in front of the first word, and is empty if there is none. Each way
    // to divide them has a cost, and this finds the one that costs the least altogether.
    //
    static List<Cue> Divide(List<TimedWord> words, string name, double offset) {
        int count = words.Count;
        var costs = new double[count + 1];
        var starts = new int[count + 1];
        for(int end = 1; end <= count; end++) {
            costs[end] = double.MaxValue;
            for(int start = end - 1; start >= 0; start--) {
                double width = Width(words, start, end, name);
                bool isAlone = start == end - 1;
                if(!isAlone && width > 2 * LineWidth) break;
                // A word that is too wide for a line has to go somewhere.
                if(!isAlone && FindLineBreak(words, start, end, name) is null) continue;
                double cost = costs[start] + CostOf(words, start, end, width);
                if(cost >= costs[end]) continue;
                costs[end] = cost;
                starts[end] = start;
            }
        }

        var cues = new List<Cue>();
        for(int end = count; end > 0; end = starts[end]) {
            int start = starts[end];
            int middle = FindLineBreak(words, start, end, name) ?? start;
            List<string> lines = [Join(words, middle, end, name)];
            if(middle > start) lines.Insert(0, Join(words, start, middle, name));
            cues.Add(new Cue {
                Start = ToMilliseconds(offset + words[start].Start),
                End   = ToMilliseconds(offset + words[end - 1].End),
                Lines = lines,
            });
        }
        cues.Reverse();
        return cues;
    }


    // COST OF
    // Returns how bad a subtitle of "words" from "start" to before "end" would be, which is "width"
    // wide. It is best if it ends with a sentence or a clause, where there is a pause, and is there
    // for long enough to read, but not for too long.
    //
    static double CostOf(List<TimedWord> words, int start, int end, double width) {
        bool isLast = end == words.Count;
        TimedWord last = words[end - 1];
        double time = last.End - words[start].Start;
        double shown = (isLast ? last.End + 0.5 : Math.Min(words[end].Start, last.End + 0.5)) -
                       words[start].Start;
        // Each one costs something, so that there aren't more than there have to be.
        double cost = 1.5 + 8 * Math.Max(0, time - LongestTime) +
                      8 * Math.Max(0, ShortestTime - time) +
                      0.6 * Math.Max(0, width / Math.Max(shown, 0.1) - ReadingSpeed) +
                      0.06 * Math.Max(0, 25 - width);
        for(int i = start; i < end - 1; i++) {
            if(words[i].Ending == WordEnd.Sentence) cost += 1;
            // What comes after a long pause shouldn't be read before it.
            if(words[i].IsBeforePause) {
                cost += 6 * Math.Max(0, words[i + 1].Start - words[i].End - 0.35);
            }
        }
        if(isLast) return cost;

        cost += last.Ending switch {
            WordEnd.Sentence => 0,
            WordEnd.Clause   => 1,
            _ => (Openers.Contains(Bare(words[end])) ? 3.5 : 5) +
                 (Leaders.Contains(Bare(last)) ? 4 : 0),
        };
        return cost + (last.IsBeforePause ? -Math.Min(1, 1.5 * (words[end].Start - last.End)) : 2);
    }


    // FIND LINE BREAK
    // Returns which word the second line of a subtitle starts with, or "start" if it only needs one
    // line, or null if it doesn't fit in two. The parameters are as for Width.
    //
    static int? FindLineBreak(List<TimedWord> words, int start, int end, string name) {
        if(Width(words, start, end, name) <= LineWidth) return start;
        int? best = null;
        double least = double.MaxValue;
        for(int i = start + 1; i < end; i++) {
            double first = Width(words, start, i, name), second = Width(words, i, end, name);
            if(first > LineWidth) break;
            if(second > LineWidth) continue;
            double cost = Math.Abs(first - second) +
                          (words[i - 1].Ending != WordEnd.None ? -10 : 0) +
                          (Leaders.Contains(Bare(words[i - 1])) ? 6 : 0);
            if(cost >= least) continue;
            least = cost;
            best = i;
        }
        return best;
    }


    // WIDTH
    // Returns how wide "words" are from "start" to before "end", on one line, with "name" in front
    // of the first word of the dialog.
    //
    static double Width(List<TimedWord> words, int start, int end, string name) {
        double width = 0;
        foreach(Rune rune in Join(words, start, end, name).EnumerateRunes()) {
            width += SpeechTimer.IsWide(rune) ? WideLetter : 1;
        }
        return width;
    }


    // JOIN
    // Returns those words as text.
    //
    static string Join(List<TimedWord> words, int start, int end, string name) {
        var text = new StringBuilder(start == 0 ? name : "");
        for(int i = start; i < end; i++) {
            if(i > start && words[i].HasSpace) text.Append(' ');
            text.Append(words[i].Text);
        }
        return text.ToString();
    }

    static string Bare(TimedWord word) => string.Concat(word.Text.Where(char.IsLetter));


    // COMBINE
    // Returns "cues", which can overlap, as subtitles that don't, for audio that lasts "length"
    // milliseconds. Each stays a little longer than its words, if nothing comes next.
    //
    static List<Subtitle> Combine(List<Cue> cues, long length) {
        cues = cues.Where(cue => cue.Start < length && cue.End > 0)
                   .OrderBy(cue => cue.Start).ToList();
        for(int i = 0; i < cues.Count; i++) {
            Cue cue = cues[i];
            cue.Start = Math.Max(cue.Start, 0);
            // One that is interrupted is as short as it is.
            long next = i + 1 < cues.Count ? cues[i + 1].Start : length;
            if(next < cue.End) continue;
            cue.End = Math.Min(Math.Max(cue.End + Linger, cue.Start + ShortestShown), next);
        }
        for(int i = 0; i < cues.Count; i++) {
            foreach(Cue other in cues.Skip(i + 1).TakeWhile(cue => cue.Start < cues[i].End)) {
                Settle(cues[i], other);
            }
        }

        // Each time that one comes or goes, there is a new subtitle, with all that are there then.
        List<long> times = cues.SelectMany(cue => new[] { cue.Start, cue.End }).Distinct()
                               .Order().ToList();
        var subtitles = new List<Subtitle>();
        int first = 0;
        for(int i = 0; i + 1 < times.Count; i++) {
            long start = times[i], end = times[i + 1];
            while(first < cues.Count && cues[first].End <= start) first++;
            List<Cue> shown = cues.Skip(first).TakeWhile(cue => cue.Start <= start)
                                  .Where(cue => cue.End >= end).ToList();
            if(shown.Count == 0) continue;
            subtitles.Add(new Subtitle(start, end, shown.Count == 1 ? shown[0].Lines
                : shown.SelectMany(cue => cue.Lines.Select(
                    (line, number) => number == 0 ? "- " + line : line)).ToList()));
        }
        return subtitles;
    }


    // SETTLE
    // Changes "earlier" and "later", which overlap, so that nothing is only there for a moment.
    //
    static void Settle(Cue earlier, Cue later) {
        if(earlier.End - later.Start < Flicker && later.Start - earlier.Start >= Flicker) {
            earlier.End = later.Start;
            return;
        }
        if(later.Start - earlier.Start < Flicker) later.Start = earlier.Start;
        if(Math.Abs(later.End - earlier.End) < Flicker) {
            earlier.End = later.End = Math.Max(earlier.End, later.End);
        }
    }
}
