// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The foley of Synthesizer. Unlike everything else there, it is made from recordings, which are in
// the folder "foley", as noise and tones never sound like the real thing. Each hit is one of them,
// changed a little, so that no two are the same.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using NAudio.Wave;


static partial class Synthesizer {
    // How many recordings on each side of the one for a force can be used for it.
    const int FoleyReach = 2;

    // The longest recording, in seconds, that can die away as fast as a hit. A longer one does so
    // more slowly, or its end would be lost.
    const double FoleyFade = 0.35;

    // How loud the peak of the hardest slap is. All foley is made louder by as much as this allows,
    // whatever else is in the recipe. So each hit is always as loud as its force says, and
    // a volume means the same for all of them.
    const double HardestSlap = 0.56;

    // How many decibels softer the softest hit is than the hardest, before the peaks are pushed
    // down, unless FindLevel says otherwise.
    internal const double FoleyRange = 10;

    static readonly Room FoleyRoom = new(0.05, 0.3, 0.7);

    // How much the peak of a slap is pushed down, as for SynthTrack.Squeeze, as it is hardly more
    // than that. Each is done by itself, because it would spoil anything longer that is heard with
    // them.
    const double SlapSqueeze = 6;

    // The same for a footstep, which is hardly more than a peak either.
    const double StepSqueeze = 2;

    // How much quieter than its loudest sample a hit is once it is as good as over, so that a
    // script can go on after a stop.
    const double RungOut = 0.03;

    // How many seconds the level of a hit is measured over, and how many it takes to go from the
    // part whose peaks are pushed down to the rest.
    const double SlapStart = 0.1, SqueezeFade = 0.08;

    // What is added to the name of a hit for the noise of its room, and how many seconds that takes
    // to fade in and out.
    const string RoomSuffix = "-room";
    const double RoomFade = 0.3;

    // The recordings of each of SynthRecipe.Foley, from the softest hit to the hardest. All are
    // about as loud, as the force decides that.
    static readonly ConcurrentDictionary<string, Lazy<IReadOnlyList<double[]>>> FoleyRecordings =
        new();

    // How many seconds each recording is heard for, from RingOf.
    static readonly ConcurrentDictionary<double[], double> Rings =
        new(ReferenceEqualityComparer.Instance);

    // HIT VARIATION
    // What chance does to a hit, for VaryHit.
    //
    internal readonly record struct HitVariation(double Speed, double Level, double Bright,
                                                 double Fade) {
        public static HitVariation Pick(SynthRandom random) {
            return new(random.Noise(), random.Noise(), random.Noise(), random.Next());
        }
    }

    // FOLEY HIT
    // Everything that decides how one hit sounds and when, before it has been made. Ring is how
    // many seconds it is heard for.
    //
    internal record FoleyHit(SynthNote Note, string Name, double[] Recording, double Start,
                             double Force, HitVariation Variation, double Pan) {
        public double Ring => RingOf(Name, Recording) / Faster;
        public double Seconds => Recording.Length / (double)Rate / Faster;

        // How many times faster chance makes it, as in VaryHit.
        double Faster => Math.Pow(2, Variation.Speed / 24);
    }


    // FIND FOLEY
    // The name is one of SynthRecipe.Foley, or thunder, or that of a room, which can have none. The
    // recordings are only decoded once.
    //
    static IReadOnlyList<double[]> FindFoley(string name) {
        return FoleyRecordings.GetOrAdd(name, _ => new Lazy<IReadOnlyList<double[]>>(
            () => (FoleyExperimental.Find(name) ?? ReadFoley(name)).Select(DecodeFoley).ToList()))
            .Value;
    }


    // READ FOLEY
    // Returns the files of the recordings that are built in for the hit. They are in the order of
    // their names, woodstep-01.flac and so on.
    //
    static IEnumerable<byte[]> ReadFoley(string name) {
        Assembly assembly = typeof(Synthesizer).Assembly;
        return assembly.GetManifestResourceNames()
            .Where(file => file.StartsWith($"foley/{name}-", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal).Select(file => {
                using Stream stream = assembly.GetManifestResourceStream(file);
                var bytes = new byte[stream.Length];
                stream.ReadExactly(bytes);
                return bytes;
            });
    }


    // DECODE FOLEY
    // Returns the samples of a recording, which is a FLAC.
    //
    static double[] DecodeFoley(byte[] bytes) {
        using var reader = new WaveFileReader(new MemoryStream(
            FlacDecoder.Decode(bytes, FlacDecoder.FindStart(bytes))));
        var pcm = new byte[reader.Length];
        reader.ReadExactly(pcm);
        return MemoryMarshal.Cast<byte, short>(pcm).ToArray()
                            .Select(sample => sample / 32768.0).ToArray();
    }


    // HAS SLAPS
    // Returns whether the recipe is for foley, and any of its hits is a slap, or is treated as one.
    //
    static bool HasSlaps(SynthRecipe recipe) {
        return recipe.Hits == SynthRecipe.Foley &&
               recipe.Tune.Notes.Any(note => FindSqueezed(NameOf(note)) > 0);
    }

    // FIND SQUEEZED
    // Returns for how many seconds from its start the peaks of a hit are pushed down as those of a
    // slap are, or 0 if they aren't.
    //
    static double FindSqueezed(string name) {
        return name == "slap" ? double.PositiveInfinity : FoleyExperimental.FindSqueezed(name);
    }

    // FIND LEVEL
    // Returns how many decibels louder a hit is made than it was recorded, and how many softer the
    // softest is than the hardest. The levels were chosen by ear, so that hits of the same force go
    // together in a recipe without any volumes.
    //
    static (double Level, double Range) FindLevel(string name) => name switch {
        "slap"                                                 => (-7, FoleyRange),
        "woodstep" or "stonestep"                              => (1.7, FoleyRange),
        "dooropen" or "doorshut" or "knock" or "eww" or "yuck" => (-0.15, FoleyRange),
        _ => FoleyExperimental.FindLevel(name),
    };

    // IS ROUNDED
    // Returns whether a hit is so short and sharp that its highest peaks can be rounded off.
    // Limiting them instead would also turn down the hits just after it.
    //
    static bool IsRounded(string name) {
        return name is "woodstep" or "stonestep" || FoleyExperimental.IsRounded(name);
    }

    static string NameOf(SynthNote note) {
        return SynthRecipe.Foley[SynthTuneReader.ToKey(note.Pitches[0].Frequency)];
    }


    // PLAN FOLEY
    // Returns the hits that the notes name, each as hard as it says there, and as early or late as
    // "random" has it. Those of a chord land together. This takes next to no time, as nothing is
    // made yet.
    //
    static List<FoleyHit> PlanFoley(SynthRecipe recipe, SynthRandom random) {
        SynthTune tune = recipe.Tune;
        double start = double.NaN, late = 0;

        // A slap is loudest at once, while a sound that starts is still fading in. So with slaps,
        // everything lands just after that.
        double wait = HasSlaps(recipe) ? SoundQueue.FadeInSeconds : 0;
        var last = new Dictionary<string, double[]>();
        var hits = new List<FoleyHit>();
        foreach(SynthNote note in tune.Notes) {
            double luck = random.Noise();
            if(note.Start != start) (start, late) = (note.Start, luck * note.Stray);
            string name = NameOf(note);
            double force = ForceOf(tune, note);
            double[] recording = last[name] =
                PickRecording(name, force, last.GetValueOrDefault(name), random);
            HitVariation variation = HitVariation.Pick(random);
            hits.Add(new FoleyHit(note, name, recording, Math.Max(0, start + late) + wait, force,
                                  variation, Pan: 0.1 * random.Noise()));
        }
        return hits;
    }

    // Returns how hard the note is hit, from 0 to 1.
    static double ForceOf(SynthTune tune, SynthNote note) {
        return Math.Min(1, LevelAt(tune.Forces[note.Force], note.Start) * note.ForceShare / 100);
    }

    internal static List<FoleyHit> PlanFoley(SynthRecipe recipe) {
        return PlanFoley(recipe, StartRandom(recipe, 7));
    }


    // MAKE HIT
    // Returns the hit as it is heard.
    //
    static Strike MakeHit(FoleyHit hit) {
        double[] voiced = ShiftVoice(hit.Recording, hit.Note.Shift);
        return new Strike(hit.Start, MakeHit(hit.Name, voiced, hit.Force, hit.Variation),
                          Pan: hit.Pan);
    }

    static double[] MakeHit(string name, double[] recording, double force,
                            HitVariation variation) {
        (double level, double range) = FindLevel(name);
        double[] hit = VaryHit(recording, force, variation, range);
        double squeezed = FindSqueezed(name);
        if(squeezed > 0) hit = SqueezeHit(hit, squeezed);
        if(name is "woodstep" or "stonestep") hit = SqueezeStep(hit);
        double gain = ToGain(level);
        for(int i = 0; i < hit.Length; i++) hit[i] *= gain;
        if(IsRounded(name)) RoundPeaks(hit);
        return hit;
    }


    // RING OF
    // Returns how many seconds a hit with the recording is heard for, about.
    //
    static double RingOf(string name, double[] recording) {
        return Rings.GetOrAdd(recording, _ => {
            double[] hit = MakeHit(name, recording, 1, default);
            double loudest = hit.Max(Math.Abs);
            return (Array.FindLastIndex(hit, x => Math.Abs(x) >= RungOut * loudest) + 1) /
                   (double)Rate;
        });
    }


    // RENDER ENDING
    // Returns what is still heard of some hits from "from" on, in seconds of the recipe, until the
    // last has died away. They are just as they are when the whole recipe is rendered, but for the
    // noise of a room. "hits" are those that count, each with how many seconds to move it by, as in
    // a loop some are from the time before.
    //
    internal static short[] RenderEnding(SynthRecipe recipe,
                                         IEnumerable<(FoleyHit Hit, double Moved)> hits,
                                         double from) {
        var heard = hits.Where(
            h => h.Hit.Start + h.Hit.Seconds + FoleyRoom.Seconds + h.Moved > from).ToList();
        if(heard.Count == 0) return [];
        double end = heard.Max(h => h.Hit.Start + h.Hit.Seconds + h.Moved) + FoleyRoom.Seconds;
        var all = new SynthTrack((int)Math.Ceiling((end - from) * Rate) + 1);
        bool isPanned = IsPanned(recipe.Tune);
        foreach(var group in heard.GroupBy(h => (h.Moved, h.Hit.Note.Volume))) {
            List<Strike> strikes = group.Select(h => MakeHit(h.Hit) with {
                Level = GainOf(h.Hit.Note),
                Path  = isPanned ? FindPath(recipe.Tune, h.Hit.Note) : null,
            }).ToList();
            int first = strikes.Min(PlaceOf);
            SynthTrack part = MakeTrack(strikes, first, 0, FoleyRoom);
            SetVolume(part, first, recipe.Tune.Volumes[group.Key.Volume]);
            int place = first + (int)Math.Round((group.Key.Moved - from) * Rate);
            for(int i = Math.Max(0, -place); i < part.Length && place + i < all.Length; i++) {
                all.Left[place + i] += part.Left[i];
                all.Right[place + i] += part.Right[i];
            }
        }
        double gain = Limiter.Ceiling / HardestSlap;
        LimitTrack(all, gain, repeats: false);
        return ToSamples(all, all.Length, gain, fadeOut: Math.Min(all.Length, Rate / 20));
    }


    // LIMIT TRACK
    // Turns the track down for a moment wherever hits that come together would be too loud, once it
    // has been multiplied by "gain". If it "repeats", its end leads into its start. Everything goes
    // through a limiter again, at its volume, so this only keeps the samples from being clipped.
    //
    static void LimitTrack(SynthTrack track, double gain, bool repeats) {
        const int size = MixLayout.Step;
        var peaks = new float[(track.Length + size - 1) / size];
        for(int i = 0; i < track.Length; i++) {
            float loudest = Math.Max(Math.Abs(track.Left[i]), Math.Abs(track.Right[i]));
            peaks[i / size] = Math.Max(peaks[i / size], loudest * (float)gain);
        }
        if(peaks.All(peak => peak <= 1)) return;
        var limiter = new Limiter(ceiling: 1);
        limiter.Follow(peaks[0]);
        // What it does at the start of a loop depends on the end.
        if(repeats) {
            for(int k = 0; k < peaks.Length; k++) limiter.Follow(peaks[(k + 1) % peaks.Length]);
        }
        for(int k = 0; k < peaks.Length; k++) {
            float next = k + 1 < peaks.Length ? peaks[k + 1] : repeats ? peaks[0] : 0;
            (float from, float to) = limiter.Follow(next);
            for(int i = k * size; i < Math.Min(track.Length, (k + 1) * size); i++) {
                float change = from + (to - from) * (i - k * size) / size;
                track.Left[i] *= change;
                track.Right[i] *= change;
            }
        }
    }


    // SHIFT VOICE
    // Returns the recording with its voice "semitones" higher, which takes as long. It sounds as it
    // would with that pitch for the whole sound.
    //
    static double[] ShiftVoice(double[] recording, double semitones) {
        if(semitones == 0) return recording;
        short[] samples = Array.ConvertAll(recording, sample => (short)Math.Round(sample * 32768));
        return Array.ConvertAll(
            TempoChanger.Change(samples, 1, Rate, tempo: 1, semitones, isSpeech: false),
            sample => sample / 32768.0);
    }


    // SQUEEZE HIT
    // Returns the hit with its peaks pushed down for "seconds" from its start. What comes after
    // that would be distorted, so it is only turned up, by as much as the start is louder for it,
    // or less if its own peaks would then be higher than those of the hardest slap.
    //
    static double[] SqueezeHit(double[] hit, double seconds) {
        double most = HardestSlap / Math.Tanh(SlapSqueeze);
        double[] pushed =
            hit.Select(x => most * Math.Tanh(SlapSqueeze * x / HardestSlap)).ToArray();
        if(seconds * Rate >= hit.Length) return pushed;

        int end = (int)(seconds * Rate), fade = (int)(SqueezeFade * Rate);
        int start = Math.Min(hit.Length, (int)(SlapStart * Rate));
        double gain = Math.Min(
            Math.Sqrt(pushed.Take(start).Sum(x => x * x) / hit.Take(start).Sum(x => x * x)),
            HardestSlap / hit.Skip(end).Max(Math.Abs));
        return hit.Select((x, i) => {
            double part = Math.Clamp((i - end) / (double)fade, 0, 1);
            return pushed[i] * (1 - part) + gain * x * part;
        }).ToArray();
    }


    // SQUEEZE STEP
    // Returns the hit with its peaks pushed down, and the rest louder for it.
    //
    static double[] SqueezeStep(double[] hit) {
        double peak = hit.Max(Math.Abs), most = peak / Math.Tanh(StepSqueeze);
        if(peak == 0) return hit;
        return Array.ConvertAll(hit, x => most * Math.Tanh(StepSqueeze * x / peak));
    }


    // ROUND PEAKS
    // Bends whatever goes further than most of the way to HardestSlap, so that it never gets there.
    //
    static void RoundPeaks(double[] hit) {
        const double knee = 0.75 * HardestSlap, room = HardestSlap - knee;
        for(int i = 0; i < hit.Length; i++) {
            double over = Math.Abs(hit[i]) - knee;
            if(over > 0) hit[i] = Math.Sign(hit[i]) * (knee + room * Math.Tanh(over / room));
        }
    }


    // MAKE ROOM NOISE
    // Returns the noise of the room that the hits were recorded in, for as long as the recipe is,
    // so that it isn't silent between them. Returns null if none of them has one. It stays as loud
    // all the time, next to hits of the average force. What fades out after the end is as long as
    // what fades in at the start, so that a loop has no seam.
    //
    static Strike? MakeRoomNoise(SynthRecipe recipe) {
        if(recipe.Hits != SynthRecipe.Foley) return null;
        SynthTune tune = recipe.Tune;
        List<SynthNote> notes = tune.Notes.Where(
            note => FindFoley(NameOf(note) + RoomSuffix).Count > 0).ToList();
        if(notes.Count == 0) return null;

        double[] noise = FindFoley(NameOf(notes[0]) + RoomSuffix)[0];
        double force = notes.Average(note => ForceOf(tune, note));
        int fade = (int)(RoomFade * Rate);
        var samples = new double[(int)Math.Round(recipe.Seconds * Rate) + fade];
        for(int i = 0; i < samples.Length; i++) {
            double edge = Math.Min(1, Math.Min(i, samples.Length - 1 - i) / (double)fade);
            samples[i] = noise[i % noise.Length] * Math.Sin(edge * Math.PI / 2);
        }
        (double level, double range) = FindLevel(NameOf(notes[0]));
        return new Strike(0, samples, ToGain(level - range * (1 - force)) * GainOf(notes[0]),
                          Volume: notes[0].Volume);
    }


    // PICK RECORDING
    // Returns one of the recordings of "name" that are about right for "force", from 0 to 1. It is
    // never "last", if that isn't null, as the same one twice in a row would be noticed.
    //
    static double[] PickRecording(string name, double force, double[] last, SynthRandom random) {
        IReadOnlyList<double[]> all = FindFoley(name);
        int middle = (int)Math.Round(force * (all.Count - 1));
        List<double[]> near = all.Where(
            (hit, i) => Math.Abs(i - middle) <= FoleyReach && hit != last).ToList();
        return near[(int)(random.Next() * near.Count)];
    }


    // LEVEL AT
    // Returns the level at "time", where a span that starts then counts and one that ends then
    // doesn't.
    //
    internal static double LevelAt(IReadOnlyList<SynthSpan> spans, double time) {
        SynthSpan span = spans.LastOrDefault(span => span.Start <= time, spans[0]);
        if(span.From == span.To) return span.To;
        return span.From + (span.To - span.From) * (time - span.Start) / (span.End - span.Start);
    }


    // VARY HIT
    // Returns the recording as if it had been hit with "force", from 0 to 1: a harder one is louder
    // and brighter. The softest is "range" decibels softer than the hardest. "variation" also makes
    // it a little higher or lower, brighter or duller, and quicker to die away. The pitch changes
    // so little that a row of them never seems a tune.
    //
    static double[] VaryHit(double[] recording, double force, HitVariation variation,
                            double range) {
        double speed = Math.Pow(2, variation.Speed / 24);
        double level = ToGain(-range * (1 - force) + variation.Level);
        double bright = ToGain(-9 * (1 - force) + 1.5 * variation.Bright);
        double slower = Math.Min(1, FoleyFade * Rate / recording.Length);
        double less = Math.Exp(-6 * variation.Fade / Rate * slower);
        double part = 1 - Math.Exp(-2 * Math.PI * 1800 / Rate), low = 0;
        var samples = new double[(int)(recording.Length / speed)];
        for(int i = 0; i < samples.Length; i++) {
            double sample = ReadAt(i * speed);
            low += part * (sample - low);
            samples[i] = level * (low + bright * (sample - low));
            level *= less;
        }
        return samples;

        // Returns the sample at "place", on a curve through the two on each side of it.
        double ReadAt(double place) {
            int first = (int)place;
            double t = place - first;
            double Get(int i) => i < 0 || i >= recording.Length ? 0 : recording[i];
            (double a, double b, double c, double d) =
                (Get(first - 1), Get(first), Get(first + 1), Get(first + 2));
            return b + 0.5 * t * (c - a + t * (2 * a - 5 * b + 4 * c - d +
                                               t * (3 * (b - c) + d - a)));
        }
    }
}
