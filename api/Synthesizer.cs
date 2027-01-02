// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Makes the sounds of the recipes that SynthRecipe reads, nearly all of them without any
// recordings. A script has only the recipe, so any change here changes how the scripts that people
// have already made sound. The same recipe always gives the same samples.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;


// SYNTHESIZER
// Makes the audio of a recipe, in stereo and at the rate of the mix. A sound is either made of
// strikes, notes or beeps that die away, or is noise that goes on, such as wind.
//
static partial class Synthesizer {
    public const int Rate = MixLayout.Rate, Channels = 2;

    // How far from silence the loudest sample may be. The average level of what goes on for long is
    // set too, so that it can be behind speech.
    const double Peak = 0.7;

    // The same for one side of a tune that is panned, as all of it can be on that one.
    const double PannedPeak = 0.98;

    // Anything this much quieter than the loudest sample is the end of a sound that dies away.
    const double Quiet = 0.002;

    // The most that a tune is turned up because its volume isn't at its highest when it is loudest.
    // Only an echo may be left when the volume gets that high.
    const double MostBoost = 2;

    // How long before a note the volume starts to go to a new one, so that what still rings doesn't
    // click. The note itself has all of the new volume.
    const double VolumeSlideSeconds = 0.005;

    // How long it takes to come and go if it is noise that is played once.
    const double NoiseFadeSeconds = 1;

    // How long a note that is tied to a different one takes to change to that.
    const double SlurSeconds = 0.03;

    // STRIKE
    // Something that is heard from "Start", in seconds, with its samples, level and place. "Volume"
    // is which of the volumes of a tune it has, and "Path" how the tune pans it, if it does. A
    // hidden one counts towards the loudness of the whole tune but isn't heard in the score.
    //
    readonly record struct Strike(double Start, double[] Samples, double Level = 1, double Pan = 0,
                                  int Volume = 0, SynthPath Path = null, bool Hidden = false,
                                  double? Echo = null);

    // PARTIAL
    // One of the tones that something rings with: how many times higher it is than the note, how
    // loud, and how many seconds it takes to fall by 60 decibels.
    //
    readonly record struct Partial(double Ratio, double Level, double Seconds);


    // ROOM
    // The echoes of the room that a sound is heard in: how loud they are, how big the room is and
    // how much it dulls them, as for SynthTrack.AddReverb, and how many seconds the last ones get
    // to die away.
    //
    readonly record struct Room(double Echo, double Size, double Damping, double Seconds = 1.5);


    // TAKE
    // A sound that only has to be turned into samples: from its start until it has died away, and
    // as it is when it repeats. "Gain" is what to multiply it by, "Peak" its highest sample before
    // that, and "Highest" the highest volume that is set in it.
    //
    readonly record struct Take(SynthTrack Once, SynthTrack Repeated, double Gain, double Peak,
                                double Highest);


    // RENDER
    // Returns 16-bit samples. If "loop" is false, the recipe is to be played once, and has
    // everything until it has died away. Otherwise it is to be repeated, and is exactly as long as
    // its notes, with the end of the last note going on over the start. It then has "overlap" more
    // samples of each channel, which are those of its start again, to fade into it. Throws if
    // "cancel" is cancelled, which only stops the notes, as nothing else takes long.
    //
    public static short[] Render(SynthRecipe recipe, bool loop, int overlap = 0,
                                 CancellationToken cancel = default) {
        return recipe.Name switch {
            "wind"      => FinishNoise(MakeWind(Start(21)), -23, loop, overlap),
            "surf"      => FinishNoise(MakeSurf(Start(31)), -23, loop, overlap),
            "static"    => FinishNoise(MakeStatic(Start(41)), -26, loop, overlap),
            "drone"     => FinishNoise(MakeDrone(Start(51)), -23, loop, overlap),
            "heartbeat" => MakeHeartbeat(loop, overlap),
            "monitor"   => MakeMonitor(loop, overlap),
            "ringing"   => MakeRinging(loop, overlap),
            "phone"     => MakePhone(Start(11), loop, overlap),
            "morse"     => MakeMorse(recipe, loop, overlap),
            _           => MakeTune(recipe, loop, overlap, cancel),
        };

        SynthRandom Start(ulong usual) => StartRandom(recipe, usual);
    }


    // START RANDOM
    // Returns the random numbers for the recipe, which are those of "usual" if it has no seed.
    //
    static SynthRandom StartRandom(SynthRecipe recipe, ulong usual) {
        return new SynthRandom(SynthTuneReader.Reseed(usual, recipe.Seed));
    }


    // MAKE TUNE
    // Returns the notes, with the parameters and the samples as for Render. All the sounds below
    // that are made of strikes are like this. Each instrument is made just as it would be by itself,
    // in its own room, and as loud, so that a volume means the same for all of them. Only then are
    // they added together, and made as loud as can be.
    //
    static short[] MakeTune(SynthRecipe recipe, bool loop, int overlap, CancellationToken cancel) {
        List<(Take Take, Level Level)> all =
            SynthRecipe.HasTicks(recipe.Name) || measured.TryGetValue(recipe, out _) ? null : [];
        List<Take> takes = Instruments(recipe).Select(
            instrument => PlayInstrument(recipe.TakePart(instrument), cancel, all: all)).ToList();
        Take mix = Mix(recipe, takes);
        if(all is not null) Measure(recipe, mix, all);
        return ToSamples(mix, loop, overlap, isTune: true);
    }

    static List<string> Instruments(SynthRecipe recipe) {
        List<string> instruments =
            recipe.Tune.Notes.Select(note => note.Instrument).Distinct().ToList();
        if(instruments.Count == 0) instruments.Add(recipe.Name); // there are only rests
        return instruments;
    }

    static Take Mix(SynthRecipe recipe, List<Take> takes) {
        if(takes.Count == 1) return takes[0];
        var once = new SynthTrack(takes.Max(take => take.Once.Length));
        var repeated = new SynthTrack(takes[0].Repeated.Length);
        foreach(Take take in takes) {
            once.Add(take.Once, 0, take.Gain);
            repeated.Add(take.Repeated, 0, take.Gain);
        }
        double peak = Math.Max(once.FindPeak(), repeated.FindPeak()), gain = 1;
        if(peak > 0) {
            // As for a single instrument, panning mustn't make it quieter.
            double centered = IsPanned(recipe.Tune)
                ? Math.Max(once.FindCenteredPeak(), repeated.FindCenteredPeak()) : peak;
            double highest = takes.Max(take => take.Highest);
            gain = Math.Min(MostBoost, Peak * Loudness.ToGain(highest) / centered);
            gain = Math.Min(gain, PannedPeak / peak);
        }
        return new Take(once, repeated, gain, peak, 0);
    }


    // LEVELS
    // What a score keeps of the whole, for hearing any of its staves by themselves. Each
    // instrument has a gain of its own, and there is one more for the mix.
    //
    record Level(double Gain, double Peak, int Length, IReadOnlyDictionary<int, int> Ends);
    record Levels(Level[] Parts, double Gain, int Length, int Period);

    // Remember only measurements, and only while the parsed recipe is in use. Even playing
    // the whole tune outside Score can save having to make every instrument again for a solo.
    static readonly ConditionalWeakTable<SynthRecipe, Levels> measured = new();

    static Levels Measure(SynthRecipe recipe, Take mix, List<(Take Take, Level Level)> all) {
        var levels = new Levels(all.Select(part => part.Level).ToArray(),
                                all.Count == 1 ? 1 : mix.Gain,
                                FindLength(mix, isTune: true), mix.Repeated.Length);
        measured.AddOrUpdate(recipe, levels);
        return levels;
    }


    // RENDER SOME
    // Plays only the notes at "indices" in the tune, at their usual times and levels. If the
    // levels aren't known yet, the same strikes give both the whole and what is wanted.
    // Throws if "cancel" is cancelled.
    //
    internal static short[] RenderSome(SynthRecipe recipe, IReadOnlySet<int> indices, bool loop,
                                       int overlap, CancellationToken cancel) {
        var wanted = new HashSet<SynthNote>(ReferenceEqualityComparer.Instance);
        foreach(int i in indices) wanted.Add(recipe.Tune.Notes[i]);
        List<(Take Take, Level Level)> all = measured.TryGetValue(recipe, out Levels levels)
            ? null : [];
        var heard = new List<Take>();
        List<string> instruments = Instruments(recipe);
        for(int i = 0; i < instruments.Count; i++) {
            cancel.ThrowIfCancellationRequested();
            SynthRecipe part = recipe.TakePart(instruments[i]);
            if(all is null && !part.Tune.Notes.Any(wanted.Contains)) continue;
            Take take = PlayInstrument(part, cancel, wanted, all, levels?.Parts[i]);
            if(take.Once is not null) heard.Add(take);
        }
        if(all is not null) {
            Take mix = Mix(recipe, all.Select(part => part.Take).ToList());
            levels = Measure(recipe, mix, all);
        }

        // Keep the whole tail, even if the instrument that rings longest is hidden. Removing a
        // note that partly cancelled another can raise the peak enough to clip.
        var track = new SynthTrack(loop ? levels.Period : levels.Length);
        foreach(Take take in heard) track.Add(loop ? take.Repeated : take.Once, 0, take.Gain);
        double gain = Math.Min(levels.Gain, 1.0 / track.FindPeak());
        if(loop) return ToSamples(track, track.Length + overlap, gain);
        return ToSamples(track, track.Length, gain, fadeOut: Math.Min(track.Length, Rate / 20));
    }

    static bool IsPanned(SynthTune tune) {
        return tune.Pans.Any(pan => pan.Any(span => span is not { From: 0, To: 0 }));
    }


    static SynthPath FindPath(SynthTune tune, SynthNote note) {
        return new SynthPath(tune.Pans[note.Pan], note.Start, note.Start + note.Seconds);
    }


    // Returns what to multiply the note by for its strength.
    static double GainOf(SynthNote note) => Loudness.ToGain(100 * note.Strength);


    // PLAY INSTRUMENT
    // Returns the notes of a recipe that has only one instrument, the one that it is named for.
    // For a score, "wanted" says which notes to hear. "all" collects the takes with every note
    // until "level" is known, even for an instrument that is silent in the selection.
    //
    static Take PlayInstrument(SynthRecipe recipe, CancellationToken cancel,
                               IReadOnlySet<SynthNote> wanted = null,
                               List<(Take Take, Level Level)> all = null,
                               Level level = null) {
        Room room = recipe.Name switch {
            "harp"                 => new(0.5, 0.8, 0.35),
            "music box"            => new(0.35, 0.7, 0.35),
            "bell"                 => new(0.75, 0.87, 0.35),
            "chime"                => new(0.25, 0.5, 0.35),
            "pad"                  => new(0.6, 0.85, 0.35),
            SynthRecipe.PianoName  => new(0.08, 0.75, 0.45, 3),
            "guitar"               => new(0.35, 0.6, 0.5, 3),
            "marimba"              => new(0.3, 0.6, 0.5, 3),
            SynthRecipe.TimpaniName => new(0.5, 0.8, 0.4, 4),
            "flute"                => new(0.5, 0.75, 0.4, 4),
            "organ"                => new(1, 0.95, 0.2, 7),
            "choir" or "choir ooh" => new(0.7, 0.88, 0.35, 5),
            "strings"              => new(0.55, 0.8, 0.4, 4),
            // More of an echo makes a long, steady note waver, and one with wide vibrato get louder
            // and softer with it.
            SynthRecipe.ViolinName or SynthRecipe.ViolaName
                                   => new(0.04, 0.8, 0.4, 4),
            SynthRecipe.CelloName  => new(0.12, 0.8, 0.4, 4),
            SynthRecipe.BassName   => new(0.03, 0.8, 0.4, 4),
            _ when recipe.Name == SynthRecipe.TrumpetName || Winds.ContainsKey(recipe.Name)
                                   => new(0.08, 0.6, 0.4, 4),
            SynthRecipe.FoleyName  => FoleyRoom, // the recordings have a little too
            SynthRecipe.WeatherName => new(0, 0, 0, 0), // outdoors
            _                      => new(0.12, 0.35, 0.6), // the drums
        };
        SynthRandom random = StartRandom(recipe, 7);
        var strikes = new List<Strike>();
        bool isPanned = IsPanned(recipe.Tune);
        var whole = FindWhole(recipe, random, cancel, all is null ? wanted : null);
        if(whole is not null) {
            strikes.AddRange(whole.Select(part => part.Tone with {
                Level  = part.Tone.Level * GainOf(part.Note),
                Volume = part.Note.Volume,
                Path   = PathOf(part.Note),
                Echo   = EchoOf(part.Note),
                Hidden = wanted is not null && !wanted.Contains(part.Note),
            }));
            if(MakeRoomNoise(recipe) is Strike noise) strikes.Add(noise);
            return Finish();
        }
        // The random numbers are taken here, always in the same order, and what takes long is left
        // for later.
        var makers = new List<Func<Strike[]>>();
        Dictionary<SynthNote, TimpaniHit> hits =
            recipe.Name == SynthRecipe.TimpaniName ? PlanTimpani(recipe.Tune, random) : null;
        foreach(SynthNote note in recipe.Tune.Notes) {
            bool hidden = wanted is not null && !wanted.Contains(note);
            SynthPath path = PathOf(note);
            // Take one variation per written note, however many keys the hand brushes.
            double Share() => (0.9 + 0.1 * random.Next()) / Math.Sqrt(note.ChordSize);
            if(note.IsPianoRun) {
                double gain = Share() * GainOf(note);
                if(!hidden || all is not null) {
                    PlanPianoRun(makers, recipe.Tune, note, path, gain, hidden);
                }
                continue;
            }
            double share = 1;
            List<List<SynthPitch>> pieces = FindPieces(note);
            for(int k = 0; k < pieces.Count; k++) {
                // A note that changes its pitch is a part of each of several, as old as it would be
                // if it had always been that one, so that nothing is struck again.
                (double from, double to) = (0, double.PositiveInfinity);
                if(k > 0) {
                    from = Math.Max(0, pieces[k][0].Start - note.Start - SlurSeconds / 2);
                }
                bool isFirst = k == 0, isLast = k == pieces.Count - 1;
                if(!isLast) to = pieces[k + 1][0].Start - note.Start + SlurSeconds / 2;
                double pitch = pieces[k][0].Frequency;
                SynthGlide glide = pieces[k].Exists(part => part.EndFrequency != part.Frequency)
                    ? new SynthGlide(pieces[k], note.Start) : null;
                Func<Strike[]> make = recipe.Name switch {
                    "harp"      => PluckHarp(pitch, random, glide),
                    "music box" => PluckMusicBox(pitch, random, glide),
                    "bell"      => StrikeBell(pitch, glide),
                    "chime"     => StrikeChime(pitch, glide),
                    "piano"     => StrikePiano(pitch, TouchAt(recipe.Tune, note, note.Start),
                                               note.WrittenSeconds ?? note.Seconds,
                                               note.WrittenSeconds is null ? note.Played
                                                                           : note.Seconds,
                                               note.Articulation),
                    "guitar"    => PluckGuitar(pitch, note.Seconds, FindOrder(note),
                                               note.ChordSize, random, glide),
                    "marimba"   => StrikeMarimba(pitch, random, glide),
                    "timpani"   => StrikeTimpani(pitch, hits[note], glide),
                    _           => HoldPad(pitch, note, from, to, random, glide),
                };
                double[] End(double[] samples) =>
                    isLast ? Damp(samples, note, pitch, from) : samples;
                if(isFirst) share = Share();
                if(hidden && all is null) continue;
                double loud = share * GainOf(note);
                makers.Add(() => Array.ConvertAll(make(), part => part with {
                    Start   = part.Start + note.Start + from,
                    Echo    = EchoOf(note),
                    Samples = Slur(recipe.Name == "pad" ? part.Samples
                                                        : Cut(End(part.Samples), from, to),
                                   fadesIn: !isFirst, fadesOut: !isLast),
                    Level   = part.Level * loud,
                    Volume  = note.Volume,
                    Path    = path,
                    Hidden  = hidden,
                }));
            }
        }
        strikes.AddRange(MakeSeveral(makers, make => make(), cancel).SelectMany(tone => tone));
        return Finish();

        SynthPath PathOf(SynthNote note) => isPanned ? FindPath(recipe.Tune, note) : null;

        // Returns which note of its chord "note" is, from the lowest up.
        int FindOrder(SynthNote note) => note.ChordSize == 1 ? 0 : recipe.Tune.Notes.Count(
            other => other.Start == note.Start && other.ChordSize == note.ChordSize &&
                     other.Pitches[0].Frequency < note.Pitches[0].Frequency);

        // The strength of the timpani is in tones so low that it seems quiet for its peaks. Drums
        // are hardly more than peaks, and what is hit together has the highest.
        double FindSqueeze() => recipe.Name == SynthRecipe.TimpaniName ? 1.4
                              : recipe.Hits == SynthRecipe.Drums ? 2
                              : 0;

        Take Finish() {
            if(level is null) {
                Take take = MakeTake(strikes, recipe.Seconds, room, null, recipe.Tune.Volumes,
                                     squeeze: FindSqueeze(),
                                     hardest: recipe.Hits == SynthRecipe.Foley ? HardestSlap :
                                              recipe.Hits == SynthRecipe.Weather ? StrongestWeather
                                                                                 : 0,
                                     isLimited: recipe.Hits == SynthRecipe.Foley);
                if(all is null) return take;
                // The last strike of a volume decides how long its echoes can go on, even
                // those of an earlier note that may be all that is left to hear.
                var ends = strikes.GroupBy(strike => strike.Volume).ToDictionary(
                    group => group.Key, group => group.Max(EndOf));
                level = new Level(take.Gain, take.Peak, take.Once.Length, ends);
                all.Add((take, level));
                if(wanted is null || !strikes.Exists(strike => strike.Hidden)) return take;
            }
            strikes.RemoveAll(strike => strike.Hidden);
            if(strikes.Count == 0) return default;
            int shortest = level.Length - (int)(room.Seconds * Rate);
            SynthTrack track = MakeTrack(strikes, 0, shortest, room);
            track = SetVolumes(track, strikes, recipe.Tune.Volumes, room, level.Ends);
            SynthTrack repeated = track.Fold((int)Math.Round(recipe.Seconds * Rate));
            double squeeze = FindSqueeze();
            if(squeeze > 0 && level.Peak > 0) {
                track.Squeeze(squeeze, level.Peak);
                repeated.Squeeze(squeeze, level.Peak);
            }
            return new Take(track, repeated, level.Gain, level.Peak, 0);
        }
    }


    // FIND WHOLE
    // Returns the tones with the note that each is for, if the recipe is for one of the instruments
    // that make the whole of a note at once, with all its pitches, or for what is hit. Otherwise
    // returns null. They take long to make, so several are made at a time, each with its own random
    // numbers, which come from "random", so that the order doesn't matter. Throws if "cancel" is
    // cancelled.
    //
    static IEnumerable<(SynthNote Note, Strike Tone)> FindWhole(
            SynthRecipe recipe, SynthRandom random, CancellationToken cancel,
            IReadOnlySet<SynthNote> wanted) {
        IReadOnlyList<SynthNote> notes = recipe.Tune.Notes;
        if(recipe.Hits == SynthRecipe.Drums) return notes.Zip(MakeDrums(notes, random));
        if(recipe.Hits == SynthRecipe.Foley) {
            return notes.Zip(MakeSeveral(PlanFoley(recipe, random), MakeHit, cancel));
        }
        if(recipe.Hits == SynthRecipe.Weather) return MakeWeather(recipe, random, cancel);
        Func<SynthNote, SynthRandom, IEnumerable<Strike>> play = recipe.Name switch {
            "flute"     => BlowFlute,
            "organ"     => BlowOrgan,
            "choir"     => (note, own) => SingChoir(note, isOoh: false, own),
            "choir ooh" => (note, own) => SingChoir(note, isOoh: true, own),
            "strings"   => BowStrings,
            _ when Bowed.TryGetValue(recipe.Name, out BowedString bowed)
                        => (note, own) => Bow(
                note, bowed, TouchAt(recipe.Tune, note, note.Start + note.Seconds / 2), IsOdd(note),
                IsEnd(note), own),
            SynthRecipe.TrumpetName
                        => (note, own) => BlowTrumpet(note, recipe.Tune, IsOdd(note), IsEnd(note),
                                                      own),
            _ when Winds.TryGetValue(recipe.Name, out Wind wind)
                        => (note, own) => BlowWind(note, wind, IsEnd(note), own),
            _           => null,
        };
        if(play is null) return null;

        // Returns whether no other note starts as this one ends, so that the player can let it go.
        bool IsEnd(SynthNote note) => !notes.Any(
            other => other.Start > note.Start + 0.01 &&
                     Math.Abs(other.Start - note.Start - note.Seconds) < 0.1);

        // Returns whether an odd number of notes before this one start with its pitch.
        bool IsOdd(SynthNote note) =>
            notes.TakeWhile(other => !ReferenceEquals(other, note)).Count(
                other => other.Pitches[0].Frequency == note.Pitches[0].Frequency) % 2 == 1;

        var parts = notes.Select(note => (Note: note, Seed: 1 + (ulong)(random.Next() * 1e9),
                                          Level: (0.9 + 0.1 * random.Next()) /
                                                 Math.Sqrt(note.ChordSize)))
                         .Where(part => wanted is null || wanted.Contains(part.Note)).ToList();
        return MakeSeveral(parts, part => play(part.Note, new SynthRandom(part.Seed)).Select(
            tone => (part.Note, tone with {
                Start = part.Note.Start + tone.Start,
                Level = tone.Level * part.Level,
            })).ToList(), cancel).SelectMany(tones => tones);
    }


    // MAKE SEVERAL
    // Returns what "make" returns for each of the items, in their order. It works on several of
    // them at a time, on up to half of the processors, and in the background if that is where it
    // was called. Throws if "cancel" is cancelled.
    //
    static TResult[] MakeSeveral<T, TResult>(IReadOnlyList<T> items, Func<T, TResult> make,
                                             CancellationToken cancel) {
        var results = new TResult[items.Count];
        var options = new ParallelOptions {
            MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2),
            CancellationToken      = cancel,
            TaskScheduler          = TaskScheduler.Current,
        };
        Parallel.For(0, items.Count, options, i => results[i] = make(items[i]));
        return results;
    }


    // TOUCH AT
    // Returns how hard "note" is played, from 0 to 1, which is what its volume is at "time", in
    // seconds from the start of the tune, and its own strength.
    //
    static double TouchAt(SynthTune tune, SynthNote note, double time) {
        IReadOnlyList<SynthSpan> spans = tune.Volumes[note.Volume];
        SynthSpan span = spans.LastOrDefault(part => part.Start <= time + 1e-9, spans[0]);
        double done = span.From == span.To
            ? 0 : Math.Clamp((time - span.Start) / (span.End - span.Start), 0, 1);
        return (span.From + done * (span.To - span.From)) / 100 * note.Strength;
    }


    // FIND PIECES
    // Returns the pitches of the note, with those together that glide on from one to the next.
    // Where one piece ends and another starts, the pitch jumps.
    //
    static List<List<SynthPitch>> FindPieces(SynthNote note) {
        var pieces = new List<List<SynthPitch>>();
        foreach(SynthPitch pitch in note.Pitches) {
            if(pieces.Count == 0 || pieces[^1][^1].EndFrequency != pitch.Frequency) pieces.Add([]);
            pieces[^1].Add(pitch);
        }
        return pieces;
    }


    // CUT
    // Returns the samples between two times, in seconds, as far as they go.
    //
    static double[] Cut(double[] samples, double from, double to) {
        int first = (int)Math.Min(samples.Length, Math.Round(from * Rate));
        int last = (int)Math.Min(samples.Length, Math.Round(to * Rate));
        return samples[first..Math.Max(first, last)];
    }


    // SLUR
    // Fades the start or the end of the samples, or both, so that two different tones that overlap
    // there stay as loud. Returns the same samples.
    //
    static double[] Slur(double[] samples, bool fadesIn, bool fadesOut) {
        int count = (int)(SlurSeconds * Rate);
        for(int i = 0; i < Math.Min(count, samples.Length); i++) {
            double gain = Math.Sin(Math.PI / 2 * i / count);
            if(fadesIn) samples[i] *= gain;
            if(fadesOut) samples[^(i + 1)] *= gain;
        }
        return samples;
    }


    // PLUCK HARP
    // Returns what makes a string of "pitch" Hz. A burst of noise goes round a line that is as long
    // as one wave, and gets duller each time, as Karplus and Strong found. If "glide" isn't null,
    // that is how the pitch changes.
    //
    static Func<Strike[]> PluckHarp(double pitch, SynthRandom random, SynthGlide glide) {
        double soften = pitch < 500 ? 0.4 : 0.25;
        double gain = GainOfHarp(pitch, soften);

        // The line has whole samples, so a filter adds the rest, or high notes would be off.
        double wave = Rate / pitch - soften;
        int length = (int)(wave - 0.3);
        double rest = wave - length, delay = (1 - rest) / (1 + rest);

        var noise = new double[length];
        for(int i = 0; i < length; i++) noise[i] = random.Noise();
        return () => {
            double dull = 1 - Math.Exp(-2 * Math.PI * Math.Min(9 * pitch + 700, 9000) / Rate);
            double last = 0;
            // The second time round, the filter follows on from the end.
            for(int i = 0; i < 2 * length; i++) {
                last += dull * (noise[i % length] - last);
                noise[i % length] = last;
            }

            // It is plucked about a quarter of the way along, which takes out some of the
            // harmonics.
            int place = Math.Max(1, (int)(length * 0.28));
            double[] line = noise.Select((n, i) => n - noise[(i + length - place) % length])
                                 .ToArray();
            double middle = line.Average();
            double level = 4 * Math.Sqrt(line.Average(n => (n - middle) * (n - middle)));
            for(int i = 0; i < length; i++) line[i] = (line[i] - middle) / level;

            if(glide is not null) {
                double[] bent = BendHarp(line, soften, glide);
                Fade(bent, 0.0008, 0.1);
                return [new Strike(0, bent, Pan: PanOf(pitch, 350, 0.25))];
            }

            var samples = new double[(int)(Math.Min(SecondsOfHarp(pitch), 5) * Rate)];
            double before = 0, into = 0, outOf = 0;
            for(int i = 0; i < samples.Length; i++) {
                double sample = line[i % length];
                samples[i] = sample;
                double softened = gain * ((1 - soften) * sample + soften * before);
                before = sample;
                outOf = delay * softened + into - delay * outOf;
                into = softened;
                line[i % length] = outOf;
            }
            Fade(samples, 0.0008, 0.1);
            return [new Strike(0, samples, Pan: PanOf(pitch, 350, 0.25))];
        };
    }


    // How long a string takes to fall by 60 decibels.
    static double SecondsOfHarp(double pitch) => Math.Clamp(6 * Math.Sqrt(220 / pitch), 1.5, 7);

    // Returns what to multiply a string by, each time round. Softening takes something away from
    // the note itself, which this puts back.
    static double GainOfHarp(double pitch, double soften) {
        double turn = 2 * Math.PI * pitch / Rate;
        double kept = Math.Sqrt((1 - soften) * (1 - soften) + soften * soften +
                                2 * soften * (1 - soften) * Math.Cos(turn));
        return Math.Min(FallPerSample(SecondsOfHarp(pitch) * pitch / Rate) / kept, 0.99995);
    }


    // BEND HARP
    // Returns a string that starts with "line", one wave of it, and whose pitch changes as the line
    // gets shorter or longer. "soften" is how much duller it gets each time.
    //
    static double[] BendHarp(double[] line, double soften, SynthGlide glide) {
        int start = line.Length;
        int count = (int)(Math.Min(SecondsOfHarp(glide.Lowest), 5) * Rate);
        double[] pitches = glide.Follow(0, count);
        var samples = new double[count];
        Array.Copy(line, samples, start);
        double gain = 0;
        for(int i = start; i < count; i++) {
            // What comes round now has had, on average, the pitch of half a wave ago.
            double pitch = pitches[Math.Max(0, i - (int)(Rate / pitches[i] / 2))];
            if((i - start) % 32 == 0) gain = GainOfHarp(pitch, soften);
            double place = i - Rate / pitch + soften;
            samples[i] = gain * ((1 - soften) * ReadAt(place) + soften * ReadAt(place - 1));
        }
        return samples;

        // Returns the sample at "place", between two of them, from the two on each side of it.
        double ReadAt(double place) {
            int first = (int)Math.Floor(place);
            double part = place - first;
            double Get(int i) => i < 0 ? line[(i % start + start) % start] : samples[i];
            return -part * (part - 1) * (part - 2) / 6 * Get(first - 1) +
                   (part + 1) * (part - 1) * (part - 2) / 2 * Get(first) -
                   (part + 1) * part * (part - 2) / 2 * Get(first + 1) +
                   (part + 1) * part * (part - 1) / 6 * Get(first + 2);
        }
    }


    // PLUCK MUSIC BOX
    // Returns what makes a tooth of a music box of "pitch" Hz, with a click as the pin lets go.
    // "glide" is as for Ring.
    //
    static Func<Strike[]> PluckMusicBox(double pitch, SynthRandom random, SynthGlide glide) {
        const int click = 300;
        SynthRandom own = random.SplitOff(click);
        return () => {
            double longer = Math.Pow(800 / pitch, 0.4);
            double[] samples = Ring(pitch, 2.6 * longer, [
                new(1, 0.6, 2.6 * longer), new(1.0015, 0.2, 2.2 * longer),
                new(2, 0.1, 1.2 * longer),
                new(3.01, 0.05, 0.7 * longer), new(6.27, 0.14, 0.25), new(17.55, 0.05, 0.05),
            ], glide, 0.4);
            for(int i = 0; i < click; i++) samples[i] += own.Noise() * 0.05 * Math.Exp(-i / 50.0);
            return [new Strike(0, samples, Pan: PanOf(pitch, 900, 0.3))];
        };
    }


    // STRIKE BELL
    // Returns what makes a church bell whose note is "pitch" Hz. The pairs of tones that are almost
    // the same beat against each other, as those of a real bell do. "glide" is as for Ring.
    //
    static Func<Strike[]> StrikeBell(double pitch, SynthGlide glide) {
        double longer = Math.Sqrt(330 / pitch);
        return () => [new Strike(0, Ring(pitch, 7 * longer, [
            new(0.5, 0.22, 9 * longer),  new(0.5015, 0.1, 9 * longer), new(1, 0.3, 6 * longer),
            new(1.003, 0.12, 6 * longer), new(1.19, 0.25, 4.5 * longer), new(1.5, 0.08, 3 * longer),
            new(2, 0.35, 3.2 * longer),  new(2.006, 0.12, 3 * longer),
            new(2.51, 0.12, 1.8 * longer), new(3.01, 0.16, 1.5 * longer), new(4.1, 0.13, longer),
            new(5.4, 0.09, 0.6 * longer), new(6.8, 0.06, 0.35 * longer),
            new(8.2, 0.05, 0.2 * longer),
        ], glide, 0.5))];
    }


    // STRIKE CHIME
    // Returns what makes a metal bar of "pitch" Hz, like those of a doorbell. "glide" is as for
    // Ring.
    //
    static Func<Strike[]> StrikeChime(double pitch, SynthGlide glide) {
        return () => [new Strike(0, Ring(pitch, 3, [
            new(1, 0.6, 3), new(1.002, 0.15, 3), new(2.756, 0.2, 1), new(5.404, 0.1, 0.35),
            new(8.93, 0.05, 0.12),
        ], glide, 0))];
    }


    // How many cents each of the tones of a pad is out of tune, and where it is heard.
    static readonly (double Cents, double Pan)[] PadLayers =
        [(-7, -0.8), (0, 0), (6, 0.8), (-3, 0.4), (3.5, -0.4)];


    // HOLD PAD
    // Returns what makes a soft tone of "pitch" Hz, which swells, is held until "held" seconds and
    // fades. It is five that are slightly out of tune with each other, in different places, and
    // that start anywhere in their waves. Only what is heard from "from" to "to" seconds is made.
    // If "glide" isn't null, that is how the pitch changes.
    //
    static Func<Strike[]> HoldPad(double pitch, SynthNote note, double from, double to,
                                  SynthRandom random, SynthGlide glide) {
        double held = note.Played;
        double lowest = glide?.Lowest ?? pitch;
        double OwnPitch(double cents) => pitch * Math.Pow(2, cents / 1200);
        int CountTones(double own) {
            int count = 0;
            while(count < 14 && own * lowest / pitch * (count + 1) < 6000) count++;
            return count;
        }
        SynthRandom phases = random.SplitOff(PadLayers.Sum(
            layer => CountTones(OwnPitch(layer.Cents))));
        return () => {
            // A short note swells sooner, or it would end before it is there, and fades sooner, or
            // it would pile up on the next ones.
            double swell = Math.Min(0.5, 0.4 * held), release = Math.Min(1.4, 0.4 + held);
            if(note.Articulation > 0) {
                swell = Math.Min(held * 0.32, note.Articulation == 1 ? 0.08 : 0.018);
                release = note.Articulation == 1 ? 0.105 : 0.055;
            }
            var level = new double[(int)((Math.Min(held + release, to) - from) * Rate)];
            for(int i = 0; i < level.Length; i++) {
                double time = from + (double)i / Rate;
                level[i] = time < held ? Ease(time / swell)
                                       : Ease(held / swell) * (1 - Ease((time - held) / release));
            }
            double[] pitches = glide?.Follow(from, level.Length);
            var layers = new List<Strike>();
            foreach((double cents, double pan) in PadLayers) {
                double own = OwnPitch(cents);
                int tones = CountTones(own);
                var samples = new double[level.Length];
                for(int h = 1; h <= tones; h++) {
                    double phase = phases.Next() * 2 * Math.PI;
                    double slope = note.Articulation == 2 ? 1.05 : 1.35;
                    double loud = 0.12 / Math.Pow(h, slope) * Math.Exp(-own * h / 2200);
                    var tone = new Wave(own * h, phase);
                    var tremble = new Wave(0.1 + 0.07 * h % 0.3, phase);
                    if(pitches is not null) {
                        // As it glides, it gets as dull or as bright as a note of its own would be.
                        double detune = own / pitch, turns = phase / (2 * Math.PI);
                        for(int i = 0; i < samples.Length; i++) {
                            double now = pitches[i] * detune * h;
                            samples[i] += 0.12 / Math.Pow(h, 1.35) * Math.Exp(-now / 2200) *
                                          Math.Clamp((6500 - now) / 1000, 0, 1) *
                                          (1 + 0.3 * tremble.Next()) *
                                          Math.Sin(2 * Math.PI * turns);
                            turns += now / Rate;
                        }
                        continue;
                    }
                    for(int i = 0; i < samples.Length; i++) {
                        samples[i] += loud * (1 + 0.3 * tremble.Next()) * tone.Next();
                    }
                }
                for(int i = 0; i < samples.Length; i++) samples[i] *= level[i];
                layers.Add(new Strike(0, samples, Pan: pan));
            }

            // The layers can start by nearly cancelling each other out, which a short note has no
            // time to get over. So each note is made as strong as the others while it is held.
            const double strength = 0.17;
            var mix = new double[(int)Math.Min(level.Length, Math.Max(1, (held - from) * Rate))];
            foreach(Strike layer in layers) {
                for(int i = 0; i < mix.Length; i++) mix[i] += layer.Samples[i];
            }
            double power = level.Take(mix.Length).Sum(part => part * part);
            double average = Math.Sqrt(mix.Sum(sample => sample * sample) /
                                       Math.Max(1e-9, power));
            double gain = average > 0 ? strength / average : 1;
            return layers.Select(layer => layer with { Level = gain }).ToArray();
        };
    }

    static short[] MakeMonitor(bool loop, int overlap) {
        const double beat = 0.9;
        double[] beep = Beep(0.1, 988);
        IEnumerable<Strike> strikes =
            Enumerable.Range(0, 4).Select(i => new Strike(i * beat, beep));
        return FinishStrikes(strikes, 4 * beat, new(0.15, 0.4, 0.5), null, loop, overlap);
    }


    // MAKE RINGING
    // Returns what a caller hears while a phone rings, as in North America: 2 seconds of two tones,
    // and then, if it loops, 4 of silence.
    //
    static short[] MakeRinging(bool loop, int overlap) {
        return FinishStrikes([new Strike(0, Beep(2, 440, 480))], loop ? 6 : 2, default, null, loop,
                             overlap);
    }


    // MAKE PHONE
    // Returns two rings of an old telephone, whose hammer strikes two bells in turn, 20 times a
    // second.
    //
    static short[] MakePhone(SynthRandom random, bool loop, int overlap) {
        const double ring = 2.35;
        double[][] bells = new[] { 1180.0, 1490.0 }.Select(pitch => Ring(pitch, 0.9, [
            new(1, 0.4, 0.8), new(1.006, 0.2, 0.7), new(2.32, 0.35, 0.5), new(3.9, 0.25, 0.3),
            new(5.7, 0.12, 0.15),
        ])).ToArray();
        var strikes = new List<Strike>();
        for(int i = 0; i < 64; i++) {
            double start = i / 32 * ring + i % 32 / 20.0 + random.Next() * 0.002;
            strikes.Add(new Strike(start, bells[i % 2], 0.8 + 0.2 * random.Next(),
                                   i % 2 == 0 ? -0.15 : 0.15));
        }
        return FinishStrikes(strikes, 2 * ring, new(0.3, 0.6, 0.4), null, loop, overlap);
    }

    static short[] MakeMorse(SynthRecipe recipe, bool loop, int overlap) {
        const double dot = SynthRecipe.DotSeconds;
        double[] shortBeep = Beep(dot, 650), longBeep = Beep(3 * dot, 650);
        IEnumerable<Strike> strikes = recipe.Signals.Select(
            signal => new Strike(signal.Start * dot, signal.Length == 1 ? shortBeep : longBeep));
        return FinishStrikes(strikes, recipe.Dots * dot, new(0.05, 0.4, 0.5), null, loop,
                             overlap);
    }


    // MAKE HEARTBEAT
    // Returns six beats of a heart, each of which is two thumps that fall in pitch.
    //
    static short[] MakeHeartbeat(bool loop, int overlap) {
        const double beat = 60 / 68.0;
        double[] first = Thump(110, 48, 0.055, 1), second = Thump(130, 60, 0.035, 0.7);
        IEnumerable<Strike> strikes = Enumerable.Range(0, 6).SelectMany(i => new[] {
            new Strike(i * beat, first), new Strike(i * beat + 0.3, second),
        });
        return FinishStrikes(strikes, 6 * beat, new(0.15, 0.4, 0.8), -20, loop, overlap);

        // Returns a thump that falls from "high" to "low" Hz and dies away in about "seconds".
        static double[] Thump(double high, double low, double seconds, double level) {
            var samples = new double[(int)(0.3 * Rate)];
            double phase = 0;
            for(int i = 0; i < samples.Length; i++) {
                double time = (double)i / Rate;
                phase += 2 * Math.PI * (low + (high - low) * Math.Exp(-time / 0.025)) / Rate;
                // The tanh adds higher tones, which small speakers can play.
                samples[i] = level * Math.Tanh(2.2 * Math.Sin(phase) * Math.Min(1, time / 0.006) *
                                               Math.Exp(-time / seconds));
            }
            Fade(samples, 0, 0.05);
            return samples;
        }
    }


    // MAKE WIND
    // Returns a loop of wind: noise through filters that rise with its gusts, one of which is
    // narrow enough to whistle.
    //
    static SynthTrack MakeWind(SynthRandom random) {
        const double seconds = 24;
        SynthCurve gusts = SynthCurve.Drift(seconds, 1, 6, random);
        SynthCurve flutter = SynthCurve.Drift(seconds, 12, 40, random);
        SynthCurve whistle = SynthCurve.Drift(seconds, 2, 9, random);
        return MakeNoise(seconds, 2, side => {
            var body = new SynthFilter();
            var rumble = new SynthFilter().Tune(130, 0.7);
            var narrow = new SynthFilter();
            return i => {
                // A gust reaches one side a little before the other.
                double gust = gusts.At(i + side * Rate / 4), noise = random.Noise();
                if(i % SynthCurve.Step == 0) {
                    body.Tune(220 + 500 * gust, 1.6);
                    narrow.Tune(620 + 500 * whistle.At(i), 14);
                }
                body.Add(noise);
                rumble.Add(noise);
                narrow.Add(noise);
                return (0.15 + gust * gust * (0.75 + 0.5 * flutter.At(i))) *
                       (1.4 * body.Band + 1.2 * rumble.Low + 0.5 * gust * narrow.Band);
            };
        });
    }


    // MAKE SURF
    // Returns a loop of three waves that break on a beach: each gets louder and brighter, and
    // leaves some foam that hisses.
    //
    static SynthTrack MakeSurf(SynthRandom random) {
        const double seconds = 27;
        var breaking = new SynthCurve(seconds, time => WavesAt(time, 3, 1.4));
        var foam = new SynthCurve(seconds, time => WavesAt(time - 0.3, 3.4, 2.6));
        return MakeNoise(seconds, 1.5, side => {
            var water = new SynthFilter();
            var hiss = new SynthFilter().Tune(2600, 0.7);
            var rumble = new SynthFilter().Tune(110, 0.7);
            return i => {
                double wave = breaking.At(i + side * Rate / 7), noise = random.Noise();
                if(i % SynthCurve.Step == 0) water.Tune(250 + 1700 * Math.Min(1, wave), 0.6);
                water.Add(noise);
                hiss.Add(noise);
                rumble.Add(noise);
                return 0.9 * (0.12 + wave) * water.Low + 0.5 * rumble.Low +
                       0.22 * foam.At(i + (1 - side) * Rate / 5) * hiss.High;
            };
        });

        // Returns how high the waves are at "time", if they take "rise" seconds to rise, and fall
        // to about a third in "fall".
        static double WavesAt(double time, double rise, double fall) {
            double height = 0;
            foreach((double start, double size) in new[] { (1, 0.8), (9.5, 1.0), (19, 0.65) }) {
                double since = ((time - start) % seconds + seconds) % seconds;
                height += size * (since < rise ? Math.Pow(since / rise, 2)
                                               : Math.Exp(-(since - rise) / fall));
            }
            return height;
        }
    }


    // MAKE STATIC
    // Returns a loop of the noise of a radio that isn't tuned in, with some crackles.
    //
    static SynthTrack MakeStatic(SynthRandom random) {
        const double seconds = 12, cracklesPerSecond = 14;
        SynthCurve level = SynthCurve.Drift(seconds, 2, 14, random);
        return MakeNoise(seconds, 1, side => {
            var top = new SynthFilter().Tune(3800, 0.8);
            var bottom = new SynthFilter().Tune(450, 0.7);
            double crackle = 0;
            return i => {
                if(random.Next() < cracklesPerSecond / Rate) crackle = random.Noise() * 5;
                crackle *= 0.9;
                top.Add(random.Noise() * (0.6 + 0.4 * level.At(i)) + crackle);
                bottom.Add(top.Low);
                return bottom.High;
            };
        });
    }


    // MAKE DRONE
    // Returns a loop of low tones that come and go, two of which don't go together, in a big room.
    //
    static SynthTrack MakeDrone(SynthRandom random) {
        const double seconds = 20;
        var track = new SynthTrack((int)(seconds * Rate));
        foreach((double pitch, double level) in new[] {
            (55.0, 1.0), (82.4, 0.6), (110.0, 0.5), (116.5, 0.16),
        }) {
            for(int h = 1; h <= 9; h++) {
                foreach(int side in new[] { -1, 1 }) {
                    // Whole waves in the loop, so that the end leads into the start.
                    double own = Math.Round(pitch * h * (1 + side * 0.0025) * seconds) / seconds;
                    var wave = new Wave(own, random.Next() * 2 * Math.PI);
                    double[] samples = SynthCurve.Drift(seconds, 1, 4, random).ToSamples();
                    for(int i = 0; i < samples.Length; i++) samples[i] *= samples[i] * wave.Next();
                    track.Add(samples, 0, level / Math.Pow(h, 1.1), side * 0.6);
                }
            }
        }
        SynthCurve breath = SynthCurve.Drift(seconds, 1, 4, random);
        SynthTrack air = MakeNoise(seconds, 2, side => {
            var filter = new SynthFilter();
            return i => {
                if(i % SynthCurve.Step == 0) filter.Tune(300 + 500 * breath.At(i), 3);
                filter.Add(random.Noise());
                return 0.5 * filter.Band;
            };
        });
        for(int i = 0; i < track.Length; i++) {
            track.Left[i] += air.Left[i];
            track.Right[i] += air.Right[i];
        }
        track.AddReverb(0.7, 0.9, 0.5, isLoop: true);
        return track;
    }


    // MAKE NOISE
    // Returns a loop of "seconds", a whole number of them. "start" is called for the left side, 0,
    // and then the right, 1, and returns what gives each sample, by its place in the loop. That is
    // called for "overlap" seconds more, which then fade out over the start as it fades in, so that
    // the noise never stops where the loop repeats.
    //
    static SynthTrack MakeNoise(double seconds, double overlap,
                                Func<int, Func<int, double>> start) {
        var track = new SynthTrack((int)(seconds * Rate));
        int length = track.Length, extra = (int)(overlap * Rate);
        for(int side = 0; side < 2; side++) {
            float[] samples = side == 0 ? track.Left : track.Right;
            Func<int, double> next = start(side);
            // The filters take a moment to settle.
            for(int i = length - Rate / 2; i < length; i++) next(i);
            for(int i = 0; i < length; i++) samples[i] = (float)next(i);
            for(int i = 0; i < extra; i++) {
                // Noises that differ add up to the same loudness like this.
                double part = Math.PI / 2 * i / extra;
                samples[i] = (float)(samples[i] * Math.Sin(part) + next(i) * Math.Cos(part));
            }
        }
        return track;
    }


    // FINISH STRIKES
    // Returns the strikes of a sound that isn't a tune as samples, for Render. The parameters are as
    // for MakeTake.
    //
    static short[] FinishStrikes(IEnumerable<Strike> strikes, double seconds, Room room,
                                 double? decibels, bool loop, int overlap) {
        return ToSamples(MakeTake(strikes, seconds, room, decibels), loop, overlap, isTune: false);
    }


    // MAKE TAKE
    // Returns the strikes as they are heard together. "seconds" is how long they take before they
    // repeat. "decibels" is their average level, or null for as loud as the peaks can be. It is as
    // loud once as when it loops. "volumes" is for a tune, whose rests at the end count too. They
    // change everything that is heard at the time, with what still rings. The tune is then as loud
    // as it can be at its highest volume, so that a part that is turned down doesn't keep the
    // others from that. What is panned stays as strong as it would be in the middle, so one side of
    // it can be louder. If "squeeze" isn't 0, the highest peaks are pushed down, the more the
    // higher it is, and everything else is louder for it. If "hardest" isn't 0, that is the peak
    // that is made as loud as can be without the limiter, instead of the highest one here, so that
    // what is softer stays as much quieter. Only a higher peak still turns everything down, or if
    // "isLimited" is true, just the moment that it is in.
    //
    static Take MakeTake(IEnumerable<Strike> strikes, double seconds, Room room, double? decibels,
                         IReadOnlyList<IReadOnlyList<SynthSpan>> volumes = null,
                         double squeeze = 0, double hardest = 0, bool isLimited = false) {
        List<Strike> all = strikes.ToList();
        int period = (int)Math.Round(seconds * Rate);
        SynthTrack track = MakeTrack(all, 0, period, room);

        SynthTrack middle = track;
        bool isPanned = all.Exists(strike => strike.Path is not null);
        if(isPanned) {
            middle = MakeTrack(all.Select(strike => strike with { Path = null }).ToList(), 0,
                               period, room);
        }
        SynthTrack repeated = middle.Fold(period);
        double peak = Math.Max(middle.FindPeak(), repeated.FindPeak()), gain = 1;
        double highest = 100;
        if(peak > 0) gain = Peak / peak; // not if there are only rests
        if(hardest > 0) gain = Limiter.Ceiling / Math.Max(isLimited ? 0 : peak, hardest);
        if(decibels is double level) gain = Math.Min(gain, ToGain(level) / repeated.FindLevel());
        if(volumes is not null) {
            track = SetVolumes(track, all, volumes, room);
            repeated = track.Fold(period);
            peak = Math.Max(track.FindPeak(), repeated.FindPeak());
            highest = all.Select(strike => strike.Volume).Distinct()
                         .SelectMany(index => volumes[index])
                         .Where(part => part.Start < seconds)
                         .Select(part => Math.Max(part.From, part.To))
                         .DefaultIfEmpty().Max();
            if(peak > 0 && hardest == 0) {
                gain *= Math.Clamp(Peak * Loudness.ToGain(highest) / (peak * gain), 1,
                                   MostBoost);
            }
        }
        if(isLimited) {
            LimitTrack(track, gain, repeats: false);
            LimitTrack(repeated, gain, repeats: true);
        } else if(isPanned && peak * gain > PannedPeak) {
            gain = PannedPeak / peak;
        }
        if(squeeze > 0 && peak > 0) {
            track.Squeeze(squeeze, peak);
            repeated.Squeeze(squeeze, peak);
        }
        return new Take(track, repeated, gain, peak, highest);
    }


    // TO SAMPLES
    // Returns the samples of "take", for Render. If "isTune" is true, silence at its end counts too,
    // as those are rests.
    //
    static short[] ToSamples(Take take, bool loop, int overlap, bool isTune) {
        if(loop) return ToSamples(take.Repeated, take.Repeated.Length + overlap, take.Gain);
        int length = FindLength(take, isTune);
        return ToSamples(take.Once, length, take.Gain, fadeOut: Math.Min(length, Rate / 20));
    }

    static int FindLength(Take take, bool isTune) {
        (SynthTrack track, SynthTrack repeated, _, double peak, _) = take;
        int length = track.Length, shortest = isTune ? repeated.Length : 1;
        while(length > shortest && Math.Abs(track.Left[length - 1]) <= peak * Quiet &&
              Math.Abs(track.Right[length - 1]) <= peak * Quiet) {
            length--;
        }
        return length;
    }


    // MAKE TRACK
    // Returns the strikes from the sample "first" on, for at least "shortest" samples and then
    // until they have died away, with the echoes of the room.
    //
    static SynthTrack MakeTrack(IReadOnlyList<Strike> strikes, int first, int shortest,
                                Room room) {
        int end = strikes.Select(strike => EndOf(strike) - first).DefaultIfEmpty().Max();
        var track = new SynthTrack(Math.Max(shortest, end) + (int)(room.Seconds * Rate));
        // A damped strike may send less sound into the room. Never cut the echoes of
        // earlier notes, even when several articulations share the same volume.
        bool firstGroup = true;
        foreach(var group in strikes.GroupBy(strike => strike.Echo ?? room.Echo)) {
            var part = firstGroup ? track : new SynthTrack(track.Length);
            firstGroup = false;
            foreach(Strike strike in group) {
                part.Add(strike.Samples, PlaceOf(strike) - first, strike.Level, strike.Pan,
                         strike.Path, strike.Start);
            }
            if(group.Key > 0) part.AddReverb(group.Key, room.Size, room.Damping);
            if(part != track) track.Add(part, 0);
        }
        return track;
    }

    static int PlaceOf(Strike strike) => (int)Math.Round(strike.Start * Rate);
    static int EndOf(Strike strike) => PlaceOf(strike) + strike.Samples.Length;


    // SET VOLUMES
    // Returns "track", which is all of the strikes, with the volumes applied. If there are several,
    // each is for its own strikes and their echoes, which then have to be made apart.
    //
    static SynthTrack SetVolumes(SynthTrack track, IReadOnlyList<Strike> strikes,
                                 IReadOnlyList<IReadOnlyList<SynthSpan>> volumes, Room room,
                                 IReadOnlyDictionary<int, int> ends = null) {
        if(volumes.Count == 1) {
            SetVolume(track, 0, volumes[0]);
            return track;
        }
        var all = new SynthTrack(track.Length);
        foreach(IGrouping<int, Strike> group in strikes.GroupBy(strike => strike.Volume)) {
            List<Strike> own = group.ToList();
            int first = own.Min(PlaceOf);
            int length = ends is null ? 0 : ends[group.Key] - first;
            SynthTrack part = MakeTrack(own, first, length, room);
            SetVolume(part, first, volumes[group.Key]);
            all.Add(part, first);
        }
        return all;
    }


    // SET VOLUME
    // Applies the volumes to the track, which starts at the sample "start", sample by sample.
    //
    static void SetVolume(SynthTrack track, int start, IReadOnlyList<SynthSpan> volumes) {
        int slide = (int)(VolumeSlideSeconds * Rate);
        for(int k = 0; k < volumes.Count; k++) {
            SynthSpan part = volumes[k];
            int first = PlaceOf(part.Start), last = PlaceOf(part.End);
            double steady = Loudness.ToGain(part.From);
            double next = k + 1 < volumes.Count ? Loudness.ToGain(volumes[k + 1].From) : 0;
            bool isStep = k + 1 < volumes.Count && volumes[k + 1].From != part.To;
            for(int i = first; i < last; i++) {
                double gain = steady;
                if(part.From != part.To) {
                    double done = Math.Clamp(((start + i) / (double)Rate - part.Start) /
                                             (part.End - part.Start), 0, 1);
                    gain = Loudness.ToGain(part.From + done * (part.To - part.From));
                }
                int left = last - i;
                if(isStep && left < slide) gain += (next - gain) * (1 - left / (double)slide);
                track.Left[i] = (float)(track.Left[i] * gain);
                track.Right[i] = (float)(track.Right[i] * gain);
            }
        }

        int PlaceOf(double seconds) {
            return (int)Math.Clamp(Math.Round(seconds * Rate) - start, 0, track.Length);
        }
    }


    // FINISH NOISE
    // Returns a loop as samples at an average level of "decibels", for Render.
    //
    static short[] FinishNoise(SynthTrack track, double decibels, bool loop, int overlap) {
        double gain = Math.Min(Peak / track.FindPeak(), ToGain(decibels) / track.FindLevel());
        if(loop) return ToSamples(track, track.Length + overlap, gain);
        const int fade = (int)(NoiseFadeSeconds * Rate);
        return ToSamples(track, track.Length, gain, fade, fade);
    }


    // TO SAMPLES
    // Returns the first "length" samples of each channel, from the start again if the track is
    // shorter, multiplied by "gain". The first "fadeIn" and the last "fadeOut" of them fade.
    //
    static short[] ToSamples(SynthTrack track, int length, double gain, int fadeIn = 0,
                             int fadeOut = 0) {
        var samples = new short[length * Channels];
        for(int i = 0; i < length; i++) {
            double level = gain * short.MaxValue;
            if(i < fadeIn) level *= (double)i / fadeIn;
            if(length - 1 - i < fadeOut) level *= (double)(length - 1 - i) / fadeOut;
            samples[2 * i] = ToShort(track.Left[i % track.Length] * level);
            samples[2 * i + 1] = ToShort(track.Right[i % track.Length] * level);
        }
        return samples;

        // The volumes of a tune can keep tones from cancelling out, and make a peak higher.
        static short ToShort(double sample) {
            return (short)Math.Round(Math.Clamp(sample, short.MinValue, short.MaxValue));
        }
    }


    // RING
    // Returns "seconds" of something that was struck, whose note is "pitch" Hz. If "glide" isn't
    // null, that is how the pitch changes. How long it rings then changes too, by the pitch to the
    // power of -"shorter", as it does from note to note.
    //
    static double[] Ring(double pitch, double seconds, ReadOnlySpan<Partial> partials,
                         SynthGlide glide = null, double shorter = 0) {
        if(glide is not null) return RingGliding(pitch, seconds, partials, glide, shorter);
        var samples = new double[(int)(seconds * Rate)];
        foreach(Partial partial in partials) {
            // A tone above half the rate would come back as a wrong one.
            if(pitch * partial.Ratio > 20000) continue;
            var wave = new Wave(pitch * partial.Ratio, 0, FallPerSample(partial.Seconds));
            for(int i = 0; i < samples.Length; i++) samples[i] += partial.Level * wave.Next();
        }
        Fade(samples, 0.0005, 0.05);
        return samples;
    }


    // Does what Ring does for a "glide". All the tones keep their place in their waves, so nothing
    // jumps.
    static double[] RingGliding(double pitch, double seconds, ReadOnlySpan<Partial> partials,
                                SynthGlide glide, double shorter) {
        double longest = seconds * Math.Pow(glide.Lowest / pitch, -shorter);
        double[] pitches = glide.Follow(0, (int)(longest * Rate));
        var samples = new double[pitches.Length];
        // How many waves the note has gone through, and how much of its ringing.
        double turns = 0, age = 0;
        for(int i = 0; i < samples.Length; i++) {
            foreach(Partial partial in partials) {
                double heard = Math.Clamp((20000 - pitches[i] * partial.Ratio) / 2000, 0, 1);
                if(heard == 0) continue;
                samples[i] += heard * partial.Level * Math.Pow(10, -3 * age / partial.Seconds) *
                              Math.Sin(2 * Math.PI * turns * partial.Ratio);
            }
            turns += pitches[i] / Rate;
            age += (shorter == 0 ? 1 : Math.Pow(pitches[i] / pitch, shorter)) / Rate;
        }
        Fade(samples, 0.0005, 0.05);
        return samples;
    }


    // BEEP
    // Returns "seconds" of steady tones. The pitches are in Hz.
    //
    static double[] Beep(double seconds, params double[] pitches) {
        var samples = new double[(int)(seconds * Rate)];
        foreach(double pitch in pitches) {
            var wave = new Wave(pitch, 0);
            for(int i = 0; i < samples.Length; i++) samples[i] += wave.Next() / pitches.Length;
        }
        Fade(samples, 0.005, 0.005);
        return samples;
    }


    // FADE
    // Fades the first "start" and the last "end" seconds, so that they don't click.
    //
    static void Fade(double[] samples, double start, double end) {
        int first = (int)(start * Rate), last = (int)(end * Rate);
        for(int i = 0; i < first; i++) samples[i] *= (double)i / first;
        for(int i = 0; i < last; i++) samples[^(i + 1)] *= (double)i / last;
    }


    // FALL PER SAMPLE
    // Returns what to multiply each sample by to fall by 60 decibels in "seconds".
    //
    static double FallPerSample(double seconds) => Math.Pow(10, -3 / (seconds * Rate));

    static double ToGain(double decibels) => Math.Pow(10, decibels / 20);

    // Returns how far a note is to one side: the higher, the more it is to the right.
    static double PanOf(double pitch, double middle, double spread) {
        return Math.Clamp(Math.Log2(pitch / middle) * spread, -0.5, 0.5);
    }


    // WAVE
    // A sine wave of "pitch" Hz that starts at "phase", in radians. "fall" is what each sample is
    // multiplied by to die away. Each is worked out from the two before it, which is several times
    // faster than asking for the sine, and most of the time here is spent on it.
    //
    struct Wave {
        readonly double turn, fall;
        double next, after;

        public Wave(double pitch, double phase, double fall = 1) {
            double angle = 2 * Math.PI * pitch / Rate;
            turn = 2 * fall * Math.Cos(angle);
            this.fall = fall * fall;
            next = Math.Sin(phase);
            after = fall * Math.Sin(phase + angle);
        }

        public double Next() {
            double now = next;
            next = after;
            after = turn * after - fall * now;
            return now;
        }
    }
}
