// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Keeps the mix of a script up to date while it is edited, with whatever can be played so far. It
// only uses speech that has been generated already, and never asks TaskAGI for any.

using System;
using System.Collections.Generic;
using System.Linq;


// LIVE MIX
// The mix of one script at a time. Update must be called after every change to the document, and
// also after Decoded is raised. Everything but that event is for one thread.
//
public sealed class LiveMix: IDisposable {
    // How many times to leave out what the parser finds a mistake in. One mistake can lead to
    // another, but hardly ever more than that.
    const int MostTries = 20;

    readonly SpeechCache speeches;
    readonly ClipCache clips;

    // What is known about each entry of the script that isn't blank, as of the last change.
    Dictionary<ScriptEntry, MixState> states = new();

    // How loud the characters and the sounds are, as far as that is known.
    Dictionary<TextEntry, EntryLoudness> loudness = new();

    // The document that all of this is about.
    ScriptDocument document;

    // What to play, or null if nothing has been laid out yet. This is of the script as it was
    // before the last change while something in that is still being decoded.
    public ScriptMix Mix { get; private set; }

    // Whether there is something in the mix to hear.
    public bool HasAudio => Mix?.Layout.Clips.Count > 0;

    // Whether the mix has everything in the script.
    public bool IsComplete => Mix is not null && states.Values.All(s => s == MixState.Ready);

    public bool IsPreparing => states.ContainsValue(MixState.Preparing);

    // Whether there is a dialog without speech, or that can't have any until it is put right.
    public bool NeedsSpeech => states.Any(
        pair => pair.Key.IsDialog && pair.Value is MixState.NoSpeech or MixState.Mistake);

    // Raised, on another thread, when Update has something new to find, as for ClipCache.
    public event Action Decoded {
        add => clips.Decoded += value;
        remove => clips.Decoded -= value;
    }


    // CONSTRUCTOR
    // Gets the speech that has been generated from "speeches", and decodes with "clips", which this
    // disposes of, or one of its own if that is null.
    //
    public LiveMix(SpeechCache speeches, ClipCache clips = null) {
        this.speeches = speeches;
        this.clips = clips ?? new ClipCache();
    }


    // DISPOSE
    // Stops preparing anything.
    //
    public void Dispose() {
        clips.Dispose();
    }


    // STATE OF
    // Returns whether "entry", from the script, can be played as it is now, or null if it is blank.
    //
    public MixState? StateOf(ScriptEntry entry) {
        return states.TryGetValue(entry, out MixState state) ? state : null;
    }


    // IS READY
    // Returns whether "entry", from any section, will be heard as it is now. A character or a sound
    // is if everything that uses it is, and something does.
    //
    public bool IsReady(TextEntry entry) {
        if(entry is ScriptEntry block) return StateOf(block) == MixState.Ready;
        bool isUsed = false;
        foreach((ScriptEntry user, MixState state) in states) {
            bool uses = user.Cue is null ? entry == user.Speaker
                                         : !user.Cue.IsPause && entry == user.Cue.Sound;
            if(uses && state != MixState.Ready) return false;
            isUsed |= uses;
        }
        return isUsed;
    }


    // LOUDNESS OF
    // Returns how loud "entry", a character or a sound, is, or null if that isn't known. While
    // any speech is being decoded, this is what it was before.
    //
    public EntryLoudness LoudnessOf(TextEntry entry) => loudness.GetValueOrDefault(entry);


    // UPDATE
    // Brings the mix up to date with "document". "problems" are the mistakes that are in it, and
    // "folder" is where its script is, or null. "files" is what is known about the files of sounds.
    // What has to be decoded is done from "place" to the end of the script, and then from its
    // start; "place" can be null. Returns Mix.
    //
    public ScriptMix Update(ScriptDocument document, IReadOnlyList<DocumentProblem> problems,
                            string folder, FileStates files, ScriptEntry place = null) {
        if(document != this.document) {
            Mix = null;
            loudness = new();
        }
        this.document = document;
        List<ScriptEntry> entries = document.Entries
            .Where(entry => ScriptDocumentFile.WriteEntry(entry) != "").ToList();
        states = entries.ToDictionary(entry => entry, _ => MixState.Mistake);
        (Script script, List<ScriptEntry> read) = Read(entries, problems, folder, files);
        if(script is null) {
            // Nobody knows which of them the mistake is in.
            states = entries.ToDictionary(entry => entry, _ => MixState.NoSpeech);
            loudness = new();
            return Mix;
        }

        // Nothing here waits for the disk, apart from looking for speech that isn't there yet.
        var sources = new ClipSource[read.Count];
        for(int i = 0; i < read.Count; i++) {
            (states[read[i]], sources[i]) = Find(script.Blocks[i], folder, files);
        }
        int first = Math.Max(0, read.IndexOf(place));
        List<(SoundEntry Sound, double Volume, ClipSource Source)> sounds =
            FindSounds(sources, folder, files);
        clips.Want(sources.Skip(first).Concat(sources.Take(first))
                          .Concat(sounds.Select(sound => sound.Source))
                          .Where(source => source is not null).ToList());
        CompareLoudness(entries, read, script, sources, sounds);

        // What was playing goes on as it was while something in it is decoded again.
        if(Mix is not null && read.Exists(entry => StateOf(entry) == MixState.Preparing &&
                                                   Mix.IsReady(entry))) {
            return Mix;
        }

        var audio = new Dictionary<Block, ClipAudio>(ReferenceEqualityComparer.Instance);
        for(int i = 0; i < read.Count; i++) {
            if(sources[i] is not null && clips.TryGet(sources[i].Key, out ClipAudio clip)) {
                audio[script.Blocks[i]] = clip;
            }
        }
        var layout = new MixLayout(script, block => audio.GetValueOrDefault(block));

        // What was left out takes no time.
        var parts = new List<MixPart>();
        int next = 0;
        foreach(ScriptEntry entry in entries) {
            double now = parts.Count > 0 ? parts[^1].Next : 0;
            bool isRead = next < read.Count && read[next] == entry;
            parts.Add(isRead ? layout.Parts[next++] : new MixPart(now, now, null));
        }
        return Mix = new ScriptMix(layout, entries, parts, states);
    }


    // READ
    // Returns what of "entries" can be read, as a script, and the entries that its blocks are, in
    // the same order, or null for both if there is no telling. The other parameters are as for
    // Update.
    //
    (Script, List<ScriptEntry>) Read(List<ScriptEntry>              entries,
                                     IReadOnlyList<DocumentProblem> problems,
                                     string                         folder,
                                     FileStates                     files) {
        HashSet<TextEntry> included = document.Voices.Concat<TextEntry>(document.Sounds)
            .Concat(entries).Where(entry => ScriptDocumentChecker.GetReadiness(
                entry, document, problems, folder, files) != Readiness.Mistake).ToHashSet();
        for(int i = 0; i < MostTries; i++) {
            (byte[] file, SortedList<int, TextEntry> lines) =
                ScriptDocumentFile.WriteSome(document, included.Contains);
            CheckResult result = ScriptParser.Parse(file, isUnfinished: true);
            TextEntry FindEntry(int line) {
                return lines.LastOrDefault(pair => pair.Key <= line).Value;
            }
            if(result.Script is Script script) {
                List<ScriptEntry> read =
                    script.Blocks.Select(block => FindEntry(block.Line) as ScriptEntry).ToList();
                return read.SequenceEqual(entries.Where(included.Contains))
                    ? (script, read) : (null, null);
            }

            // The parser finds some mistakes that the checker doesn't.
            int count = included.Count;
            foreach(Problem problem in result.Problems.Where(p => p.Severity == Severity.Error)) {
                if(FindEntry(problem.Line) is TextEntry mistaken) included.Remove(mistaken);
            }
            if(included.Count == count) break;
        }
        return (null, null);
    }


    // FIND
    // Returns whether "block" can be played yet, and what to decode for it, or null if that is
    // nothing. "folder" and "files" are as for Update.
    //
    (MixState, ClipSource) Find(Block block, string folder, FileStates files) {
        ClipSource source;
        if(block is Dialog dialog) {
            source = FindSpeech(dialog);
            if(source is null) return (MixState.NoSpeech, null);
        } else if(block is Cue { Stop: false, Wait: false } cue) {
            SoundSample sample = Mixer.ReadSample(cue, folder);
            if(files.GetChanged(sample.Path) is not DateTime changed) {
                return (MixState.Mistake, null);
            }
            source = SoundSource(sample, changed);
        } else {
            return (MixState.Ready, null);
        }
        if(!clips.TryGet(source.Key, out ClipAudio audio)) return (MixState.Preparing, source);
        return (audio is null ? MixState.Mistake : MixState.Ready, source);
    }


    // FIND SPEECH
    // Returns how to get the audio of "dialog", or null if it has no speech.
    //
    ClipSource FindSpeech(Dialog dialog) {
        // The same speech at another tempo is other audio.
        (string, double) key = (SpeechCache.FileName(dialog), dialog.Tempo);

        // If it has been decoded, there is no need to look for its file.
        if(clips.TryGet(key, out _)) return new ClipSource(key, null);
        Func<byte[]> read = speeches.Find(dialog);
        if(read is null) return null;
        return new ClipSource(key, () => Measure(ClipAudio.LoadSpeech(read(), dialog.Tempo)));
    }


    // SOUND SOURCE
    // Returns how to get the audio of "sample", whose file was last written at "changed".
    //
    static ClipSource SoundSource(SoundSample sample, DateTime changed) {
        return new ClipSource((sample, changed), () => Measure(ClipAudio.LoadSound(sample)));
    }


    // MEASURE
    // Returns "audio" once it has been measured, so that nothing has to wait for that later.
    //
    static ClipAudio Measure(ClipAudio audio) {
        _ = audio.Measured;
        return audio;
    }


    // FIND SOUNDS
    // Returns the sounds in the document that can be measured, with their volumes and how to get
    // their audio. That is what a cue plays, if it is among "sources", so that nothing is decoded
    // twice, but a sound can be measured before anything uses it. "folder" and "files" are as for
    // Update.
    //
    List<(SoundEntry, double, ClipSource)> FindSounds(IReadOnlyList<ClipSource> sources,
                                                      string folder, FileStates files) {
        var keys = sources.Where(source => source is not null).Select(s => s.Key).ToHashSet();
        var sounds = new List<(SoundEntry, double, ClipSource)>();
        foreach(SoundEntry sound in document.Sounds) {
            SoundSample sample = SoundSampler.TryRead(sound, folder, out _, document);
            if(sample is null || files.GetChanged(sample.Path) is not DateTime changed) continue;
            SoundSample once = sample with { Volume = 100 }, loop = once with { Loop = true };
            bool isLoop = keys.Contains((loop, changed)) && !keys.Contains((once, changed));
            sounds.Add((sound, sample.Volume, SoundSource(isLoop ? loop : once, changed)));
        }
        return sounds;
    }


    // COMPARE LOUDNESS
    // Works out how loud the characters and "sounds" are, once all the speech there is has been
    // decoded. "read" are those of "entries" that are the blocks of "script", and "sources" is how
    // to get the audio of each of them.
    //
    void CompareLoudness(
            List<ScriptEntry> entries, List<ScriptEntry> read, Script script, ClipSource[] sources,
            List<(SoundEntry Sound, double Volume, ClipSource Source)> sounds) {
        // The figures, and who speaks the most, would jump about until then.
        if(read.Exists(entry => entry.IsDialog && StateOf(entry) == MixState.Preparing)) return;

        ClipLoudness Find(ClipSource source) {
            return source is not null && clips.TryGet(source.Key, out ClipAudio audio)
                ? audio?.Measured : null;
        }
        var dialogs = new List<MeasuredEntry>();
        int next = 0;
        foreach(ScriptEntry entry in entries) {
            // Those that were read are in the same order.
            int i = next < read.Count && read[next] == entry ? next++ : -1;
            if(!entry.IsDialog || entry.Speaker is null) continue;
            dialogs.Add(i >= 0 && script.Blocks[i] is Dialog dialog
                ? new MeasuredEntry(entry.Speaker, dialog.Character.Volume, Find(sources[i]))
                : new MeasuredEntry(entry.Speaker, 100, null));
        }
        loudness = ScriptLoudness.Compare(dialogs, sounds.Select(
            sound => new MeasuredEntry(sound.Sound, sound.Volume, Find(sound.Source))));
    }
}
