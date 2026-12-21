// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Works out how to bring a mix to a loudness, before it is encoded: one gain for all of it, and
// then a limiter for its peaks. It finds how loud each chapter ends up too, but never gives them
// gains of their own, as their files have to join into the whole mix.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;


// MIX LEVELS
// How loud some audio is in each unit, and how far its samples go, all in decibels. They are minus
// infinity for silence.
//
public record MixLevels(double Lufs, double Rms, double Peak) {
    public bool IsSilent => double.IsNegativeInfinity(Lufs);

    public double In(LoudnessUnit unit) => unit == LoudnessUnit.Lufs ? Lufs : Rms;
}


// CHAPTER LEVELS
// How loud one chapter is by itself.
//
public record ChapterLevels(MixChapter Chapter, MixLevels Levels);


// LOUDNESS PLAN
// What to do to a mix so that it reaches Target, which is null to leave it as it is: multiply it by
// Gain, and then limit it to Ceiling, unless that is null. Levels is how loud it will be then, and
// Chapters is the same for each chapter. IsReached is false if it can't be brought close enough to
// the target.
//
public record LoudnessPlan(LoudnessTarget               Target,
                           double                       Gain,
                           double?                      Ceiling,
                           MixLevels                    Levels,
                           IReadOnlyList<ChapterLevels> Chapters,
                           bool                         IsReached) {
    // The chapters that wouldn't be accepted as files of their own, because of how loud they are.
    public IReadOnlyList<ChapterLevels> ChaptersOutside => Target is null ? [] : Chapters.Where(
        chapter => chapter.Levels.In(Target.Unit) < Target.Lowest ||
                   chapter.Levels.In(Target.Unit) > Target.Highest).ToList();


    // DESCRIBE
    // Returns what to tell the user about how loud the audio is.
    //
    public string Describe() {
        if(Levels.IsSilent) return "The audio is silent, so its loudness wasn't changed.";
        if(Target is null) return $"The loudness is {DescribeLevels(Levels)}.";
        string level = DescribeLevel(Levels.In(Target.Unit), Target.Unit);
        return IsReached
            ? $"The loudness is {level}. The target was {DescribeTarget(Target)}."
            : $"The target, {DescribeTarget(Target)}, wasn't reached. The loudness is {level}, " +
              "because going further would take so much limiting that it would sound bad.";
    }


    // DESCRIBE CHAPTERS
    // Returns what to tell the user about the chapters that wouldn't be accepted, when each of them
    // is a file, or null if there are none.
    //
    public string DescribeChapters() {
        IReadOnlyList<ChapterLevels> outside = ChaptersOutside;
        if(outside.Count == 0) return null;
        IEnumerable<string> chapters = outside.Select(chapter => {
            string level = chapter.Levels.IsSilent
                ? "silent" : DescribeLevel(chapter.Levels.In(Target.Unit), Target.Unit);
            return $"{chapter.Chapter.Title} ({level})";
        });
        return $"These chapters aren't between {Number(Target.Lowest.Value)} and " +
               $"{Number(Target.Highest.Value)} {NameOf(Target.Unit)}, where each file of an " +
               $"audiobook has to be: {string.Join(", ", chapters)}.";
    }


    // DESCRIBE LEVELS
    // Returns "levels", which aren't silent, in both units and with the peak.
    //
    public static string DescribeLevels(MixLevels levels) {
        return $"{DescribeLevel(levels.Lufs, LoudnessUnit.Lufs)} " +
               $"({DescribeLevel(levels.Rms, LoudnessUnit.Rms)}), with peaks at " +
               string.Create(CultureInfo.InvariantCulture, $"{levels.Peak:0.0} dBFS");
    }


    // DESCRIBE TARGET
    // Returns the name and the level of "target".
    //
    public static string DescribeTarget(LoudnessTarget target) {
        return $"{target.Name}: {Number(target.Level)} {NameOf(target.Unit)}";
    }


    // DESCRIBE LEVEL
    // Returns "level" with its "unit", such as "-16.0 LUFS".
    //
    static string DescribeLevel(double level, LoudnessUnit unit) {
        return level.ToString("0.0", CultureInfo.InvariantCulture) + " " + NameOf(unit);
    }

    static string NameOf(LoudnessUnit unit) => unit == LoudnessUnit.Lufs ? "LUFS" : "dB RMS";

    static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}


// LOUDNESS ANALYSIS
// Makes the plans.
//
public static class LoudnessAnalysis {
    // The most that the limiter may take away from the loudness, in decibels. With more, it would
    // hardly ever let go, which can be heard as pumping.
    const double MostLost = 4;

    // How close to the target to get, how close still counts as reaching it, and how many times to
    // measure the limited mix at most, to get there.
    const double Close = 0.1, CloseEnough = 0.5;
    const int MostPasses = 4;

    // The mix is measured in parts side by side, on half of the processors, as the rest of the app
    // needs some too.
    internal static readonly int Workers = Math.Clamp(Environment.ProcessorCount / 2, 1, 16);

    // How many samples of each channel a part has, which are ten seconds. That has to be a whole
    // number of the steps of LoudnessMeter, whose filters forget everything in less than LeadIn.
    const int PartLength = 10 * MixLayout.Rate, LeadIn = MixLayout.Rate / 2;


    // FIND PLAN
    // Returns how to bring the mix in "layout", with "channels" channels, to "target", which can be
    // null to only measure it. The peaks are kept "margin" decibels further down than the target
    // says, to allow for what encoding does to them. "progress" follows the work, and is told that
    // "after" times as much as one pass through the mix still has to be done after this; it may be
    // null. Throws if "cancellation" is cancelled.
    //
    public static LoudnessPlan FindPlan(MixLayout         layout,
                                        int               channels,
                                        LoudnessTarget    target,
                                        double            margin = 0,
                                        StagedProgress    progress = null,
                                        double            after = 0,
                                        CancellationToken cancellation = default) {
        const int usualPasses = 2;
        LoudnessPlan Measure(double decibels, double? ceiling, int passesLeft) {
            double gain = FromDecibels(decibels);
            (MixLevels levels, List<ChapterLevels> chapters) = MeasureAll(
                layout, channels, gain, ceiling, progress?.Stage(1, passesLeft + after),
                cancellation);
            return new LoudnessPlan(target, gain, ceiling, levels, chapters, IsReached: true);
        }

        LoudnessPlan before = Measure(0, null, target is null ? 0 : usualPasses);
        if(target is null) return before;
        if(before.Levels.IsSilent) return before with { IsReached = false };

        // Up to "unlimited", the limiter has nothing to do.
        double highest = target.HighestPeak - margin, ceiling = FromDecibels(highest);
        double level = before.Levels.In(target.Unit), unlimited = highest - before.Levels.Peak;
        double decibels = target.Level - level;
        double lastDecibels = Math.Min(decibels, unlimited), lastReached = level + lastDecibels;
        double least = lastDecibels;

        LoudnessPlan best = null;
        double Miss(LoudnessPlan plan) => target.Level - plan.Levels.In(target.Unit);
        for(int pass = 0; pass < MostPasses; pass++) {
            LoudnessPlan plan = Measure(decibels, ceiling, pass == 0 ? usualPasses - 1 : 0);
            double missing = Miss(plan), reached = target.Level - missing;
            double lost = level + decibels - reached;
            // Going a little over the most is no reason to start again.
            if(lost <= MostLost + Close) {
                if(best is null || Math.Abs(missing) < Math.Abs(Miss(best))) best = plan;
                if(Math.Abs(missing) <= Close || missing > 0 && lost >= MostLost - Close) break;
            }

            // The more is limited already, the less of any further gain is left.
            double rate = decibels == lastDecibels
                ? 1 : Math.Clamp((reached - lastReached) / (decibels - lastDecibels), 0.1, 1);
            double step = missing / rate;
            if(rate < 1) step = Math.Min(step, (MostLost - lost) / (1 - rate));
            (lastDecibels, lastReached) = (decibels, reached);
            decibels += step;
        }
        best ??= Measure(least, ceiling, 0);
        return best with { IsReached = Math.Abs(Miss(best)) <= CloseEnough };
    }


    // MEASURE ALL
    // Goes through "layout" with "channels" channels, multiplied by "gain" and limited to "ceiling"
    // as FinishedMix does it, and returns its levels and those of each chapter. "onProgress" is
    // called often, with how much is done, from 0 to 1; it may be null. Throws if "cancellation" is
    // cancelled.
    //
    static (MixLevels, List<ChapterLevels>) MeasureAll(MixLayout         layout,
                                                       int               channels,
                                                       double            gain,
                                                       double?           ceiling,
                                                       Action<double>    onProgress,
                                                       CancellationToken cancellation) {
        // A chapter is measured as a file of its own, which starts in the middle of a step. So it
        // can't share what is found for the whole mix, which comes first here.
        List<(long Start, long End)> ranges = [(0, layout.Length)];
        ranges.AddRange(layout.Chapters.Select(chapter => (chapter.Start, chapter.End)));
        var meters = new List<LevelMeter>[ranges.Count];
        var parts = new List<(int Range, int Index, long Start, long End)>();
        for(int i = 0; i < ranges.Count; i++) {
            (long start, long end) = ranges[i];
            meters[i] = new List<LevelMeter>();
            for(long from = start; from < end; from += PartLength) {
                parts.Add((i, meters[i].Count, from, Math.Min(from + PartLength, end)));
                meters[i].Add(null);
            }
        }

        long all = Math.Max(1, ranges.Sum(range => range.End - range.Start)), done = 0;
        var reporting = new Lock();
        var workers = new ParallelOptions {
            MaxDegreeOfParallelism = Workers,
            CancellationToken      = cancellation,
        };
        Parallel.ForEach(parts, workers, part => {
            // The filters of the meter have to know what comes before the part.
            long before = Math.Min(LeadIn, part.Start - ranges[part.Range].Start);
            var meter = new LevelMeter(channels);
            var mix = new FinishedMix(layout, channels, gain, ceiling, part.Start - before,
                                      part.Start);
            for(ReadOnlySpan<float> samples; !(samples = mix.Read()).IsEmpty;) meter.Add(samples);
            meter.Restart();
            mix = new FinishedMix(layout, channels, gain, ceiling, part.Start, part.End);
            for(ReadOnlySpan<float> samples; !(samples = mix.Read()).IsEmpty;) {
                cancellation.ThrowIfCancellationRequested();
                meter.Add(samples);
            }
            meters[part.Range][part.Index] = meter;
            lock(reporting) {
                done += part.End - part.Start;
                onProgress?.Invoke((double)done / all);
            }
        });

        List<MixLevels> levels = meters.Select(list => {
            var total = new LevelMeter(channels);
            foreach(LevelMeter meter in list) total.Join(meter);
            return total.Measure();
        }).ToList();
        return (levels[0], layout.Chapters.Zip(levels.Skip(1)).Select(
            pair => new ChapterLevels(pair.First, pair.Second)).ToList());
    }


    // FROM DECIBELS
    // Returns what to multiply samples by for them to be "decibels" louder.
    //
    static double FromDecibels(double decibels) => Math.Pow(10, decibels / 20);


    // LEVEL METER
    // Measures one piece of audio with "channels" channels, which is given to it in parts.
    //
    class LevelMeter(int channels) {
        readonly LoudnessMeter meter = new(channels);
        double sum;
        long count;
        float peak;


        // ADD
        // Goes on with "samples", which must have as many for each channel.
        //
        public void Add(ReadOnlySpan<float> samples) {
            meter.Add(samples);
            foreach(float sample in samples) {
                sum += (double)sample * sample;
                peak = Math.Max(peak, Math.Abs(sample));
            }
            count += samples.Length;
        }


        // RESTART
        // Forgets what was added, except for what the filters need to go on from there.
        //
        public void Restart() {
            meter.Restart();
            (sum, count, peak) = (0, 0, 0);
        }


        // JOIN
        // Adds everything that was added to "next", as if it had been added here.
        //
        public void Join(LevelMeter next) {
            meter.Join(next.meter);
            sum += next.sum;
            count += next.count;
            peak = Math.Max(peak, next.peak);
        }


        // MEASURE
        // Returns the levels of everything that was added. What is too quiet for the standard to
        // count as heard is silent.
        //
        public MixLevels Measure() {
            double power = meter.Measure().Power;
            const double silence = double.NegativeInfinity;
            return power == 0 ? new MixLevels(silence, silence, silence)
                              : new MixLevels(10 * Math.Log10(power), 10 * Math.Log10(sum / count),
                                              20 * Math.Log10(peak));
        }
    }
}
