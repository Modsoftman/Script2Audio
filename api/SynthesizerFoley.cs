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

    // How loud the peak of the hardest slap is. With slaps in it, a sound is as loud as their force
    // says, and not as loud as it can be, so that a soft one by itself is as soft as in a row with
    // hard ones.
    const double HardestSlap = 0.56;

    // The same for doors, knocks on them and voices, which are mostly heard by themselves. No
    // recording of one has a peak that is higher than about this, so that none of them turns the
    // sound down.
    const double HardestAlone = 0.57;

    // How many decibels softer the softest hit is than the hardest, before the peaks are pushed
    // down. Soft slaps, doors and voices would be lost behind anything else with as much as the
    // others.
    const double FoleyRange = 16, SlapRange = 10;

    // How much the peak of a slap is pushed down, as for SynthTrack.Squeeze, as it is hardly more
    // than that. Each is done by itself, because it would spoil anything longer that is heard with
    // them.
    const double SlapSqueeze = 6;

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

    // HAS ALONE
    // Returns whether the recipe is for foley, and has something that is mostly heard by itself:
    // a door that opens, shuts or is knocked on, or a voice that is built in.
    //
    static bool HasAlone(SynthRecipe recipe) {
        return recipe.Hits == SynthRecipe.Foley &&
               recipe.Tune.Notes.Any(note => IsAlone(NameOf(note)));
    }

    static bool IsAlone(string name) {
        return name is "dooropen" or "doorshut" or "knock" or "eww" or "yuck" ||
               FoleyExperimental.IsAlone(name);
    }

    // HAS ONLY STEPS
    // Returns whether the recipe is for foley, and all of its hits are footsteps.
    //
    static bool HasOnlySteps(SynthRecipe recipe) {
        return recipe.Hits == SynthRecipe.Foley &&
               recipe.Tune.Notes.All(note => NameOf(note) is "woodstep" or "stonestep");
    }

    static string NameOf(SynthNote note) {
        return SynthRecipe.Foley[SynthTuneReader.ToKey(note.Pitches[0].Frequency)];
    }


    // MAKE FOLEY
    // Returns the hits that the notes name, each as hard as it says there, and as early or late as
    // "random" has it. Those of a chord land together.
    //
    static IEnumerable<Strike> MakeFoley(SynthRecipe recipe, SynthRandom random) {
        SynthTune tune = recipe.Tune;
        double start = double.NaN, late = 0;

        // A slap is loudest at once, while a sound that starts is still fading in. So with slaps,
        // everything lands just after that.
        double wait = HasSlaps(recipe) ? SoundQueue.FadeInSeconds : 0;
        var last = new Dictionary<string, double[]>();
        foreach(SynthNote note in tune.Notes) {
            double luck = random.Noise();
            if(note.Start != start) (start, late) = (note.Start, luck * note.Stray);
            string name = NameOf(note);
            double force = LevelAt(tune.Forces[note.Force], note.Start) / 100;

            double[] recording = last[name] =
                PickRecording(name, force, last.GetValueOrDefault(name), random);
            double squeezed = FindSqueezed(name);
            double[] hit = VaryHit(ShiftVoice(recording, note.Shift), force, random,
                                   squeezed > 0 || IsAlone(name) ? SlapRange : FoleyRange);
            if(squeezed > 0) hit = SqueezeHit(hit, squeezed);
            yield return new Strike(Math.Max(0, start + late) + wait, hit,
                                    Pan: 0.1 * random.Noise());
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
        double force = notes.Average(note => LevelAt(tune.Forces[note.Force], note.Start)) / 100;
        int fade = (int)(RoomFade * Rate);
        var samples = new double[(int)Math.Round(recipe.Seconds * Rate) + fade];
        for(int i = 0; i < samples.Length; i++) {
            double edge = Math.Min(1, Math.Min(i, samples.Length - 1 - i) / (double)fade);
            samples[i] = noise[i % noise.Length] * Math.Sin(edge * Math.PI / 2);
        }
        return new Strike(0, samples, ToGain(-FoleyRange * (1 - force)), Volume: notes[0].Volume);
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
    // and brighter. The softest is "range" decibels softer than the hardest. "random" also makes it
    // a little higher or lower, brighter or duller, and quicker to die away. The pitch changes so
    // little that a row of them never seems a tune.
    //
    static double[] VaryHit(double[] recording, double force, SynthRandom random, double range) {
        double speed = Math.Pow(2, random.Noise() / 24);
        double level = ToGain(-range * (1 - force) + random.Noise());
        double bright = ToGain(-9 * (1 - force) + 1.5 * random.Noise());
        double slower = Math.Min(1, FoleyFade * Rate / recording.Length);
        double less = Math.Exp(-6 * random.Next() / Rate * slower);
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
