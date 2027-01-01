// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Keeps the mix of a script up to date while it is edited, with whatever can be played so far. It
// only uses speech that has been generated already, and never asks TaskAGI for any.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;


// LIVE MIX
// The mix of one script at a time. Update must be called after every change to the document, and
// also after Decoded is raised. Everything but that event is for one thread.
//
public sealed class LiveMix: IDisposable {
    // How many times to leave out what the parser finds a mistake in. One mistake can lead to
    // another, but hardly ever more than that.
    const int MostTries = 20;

    // How soon after the start of playing, in seconds, something that is still being prepared is too
    // close to start at all. Further on, it has some time to get ready, and the player waits for it
    // if that isn't enough.
    const double TooClose = 5;

    // How many blocks from where the user is on are prepared before the loops that are already
    // running there.
    const int Near = 10;

    // How long to wait before looking for what is limited, as the user may still be typing.
    static readonly TimeSpan LimitDelay = TimeSpan.FromMilliseconds(250);

    readonly SpeechCache speeches;
    readonly ClipCache clips;
    readonly SoundCache sounds;

    // What is known about each entry of the script that isn't blank, as of the last change.
    Dictionary<ScriptEntry, MixState> states = new();

    // Whether everything that uses each pronunciation is ready, for those that something uses. It
    // is null until it is needed after a change.
    Dictionary<PronunciationEntry, bool> pronunciations;

    // How loud the characters and the sounds are, as far as that is known.
    Dictionary<TextEntry, EntryLoudness> loudness = new();

    // Where the limiter steps in, as far as that is known, and what was last looked through to find
    // it. The lock is for "limits" and "search", which another thread uses too.
    readonly object locker = new();
    Dictionary<TextEntry, LimitInfo> limits = new();
    CancellationTokenSource search;
    MixLimits searched;

    // The script as it is now, as far as it has been decoded, while Mix is of how it was before the
    // last change, or null.
    ScriptMix latest;

    // The mix from before anything that is being decoded again was changed, or null. It shows where
    // the sounds among that can be heard.
    ScriptMix before;

    // The document that all of this is about.
    ScriptDocument document;

    // Has what the last Update found decoded in the order for an entry, or null if there is none.
    Action<ScriptEntry> prepareFrom;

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

    // Raised, on another thread, when LimitOf has something new. There is no need for Update then.
    public event Action LimitsFound;


    // CONSTRUCTOR
    // "clips" does the decoding, and is disposed of by this. "sounds" keeps what recipes make, so
    // that another tempo or trim doesn't make it again. If either is null, it has one of its own.
    //
    public LiveMix(SpeechCache speeches, ClipCache clips = null, SoundCache sounds = null) {
        this.speeches = speeches;
        this.sounds = sounds ?? new SoundCache();
        this.clips = clips ?? new ClipCache();
    }

    public void Dispose() {
        StopSearch();
        clips.Dispose();
    }


    // STATE OF
    // Returns whether the entry can be played as it is now, or null if it is blank.
    //
    public MixState? StateOf(ScriptEntry entry) {
        return states.TryGetValue(entry, out MixState state) ? state : null;
    }


    // MUST WAIT
    // Returns whether it is too early to play from the entry, because that, or something that is
    // heard there or almost at once, is still being prepared. "entry" can be null, as for
    // ScriptMix.FindNext. "time" is where in Mix it would go on from, in seconds, or null for the
    // start of the entry.
    //
    public bool MustWait(ScriptEntry entry, double? time = null) {
        if(Mix is null || !IsPreparing) return false;
        ScriptMix now = latest ?? Mix;
        ScriptEntry next = now.FindNext(entry);
        if(next is null) return false;
        if(!now.IsReady(next)) return true;
        double FindStart(ScriptMix mix) {
            if(time is not double at) return mix.StartOf(next);
            return mix == Mix ? at : Mix.FindTime(at, mix);
        }
        if(now.FindGap(next) is ScriptEntry gap && now.StateOf(gap) == MixState.Preparing &&
           now.StartOf(gap) - FindStart(now) < TooClose) {
            return true;
        }
        // A dialog that interrupts can start before a sound that comes before it in the script.
        return before is not null && before.IsReady(next) &&
               before.SoundsAt(FindStart(before), TooClose)
                     .Any(cue => StateOf(cue) == MixState.Preparing);
    }


    // CATCH UP
    // Has Mix be of the script as it is now, without what is still being decoded, instead of as it
    // was before the last change. This is for when playing starts, as nothing that is heard then
    // has to go on. Returns Mix.
    //
    public ScriptMix CatchUp() {
        Mix = latest ?? Mix;
        latest = null;
        return Mix;
    }


    // IS READY
    // Returns whether an entry, from any section, will be heard as it is now. A character, a sound
    // or a pronunciation is if everything that uses it is, and something does.
    //
    public bool IsReady(TextEntry entry) {
        if(entry is ScriptEntry block) return StateOf(block) == MixState.Ready;
        if(entry is PronunciationEntry pronunciation) {
            pronunciations ??= FindPronunciations();
            return pronunciations.GetValueOrDefault(pronunciation);
        }
        bool isUsed = false;
        foreach((ScriptEntry user, MixState state) in states) {
            bool uses = user.Cue is null ? entry == user.Speaker
                                         : !user.Cue.IsPause && entry == user.Cue.Sound;
            if(uses && state != MixState.Ready) return false;
            isUsed |= uses;
        }
        return isUsed;
    }


    // FIND READY RUNS
    // Returns the entries with a yellow bar, with whether the entry just before each has one too.
    // Comments need no audio of their own. Headings follow the readiness of the audio around them.
    //
    public Dictionary<ScriptEntry, bool> FindReadyRuns(IReadOnlyList<ScriptEntry> entries,
                                                       IReadOnlyList<DocumentProblem> problems) {
        var mistakes = problems.Select(problem => problem.Item).OfType<ScriptEntry>().ToHashSet();
        var ready = new HashSet<ScriptEntry>();
        var silent = new List<ScriptEntry>();
        // Whether the last entry that isn't silent is ready, or null before the first.
        bool? last = null;
        foreach(ScriptEntry entry in entries) {
            if(mistakes.Contains(entry)) {
                silent.Clear();
                last = false;
                continue;
            }
            if(entry.IsComment) {
                ready.Add(entry);
                continue;
            }
            if(entry.IsDivision) {
                silent.Add(entry);
                continue;
            }
            bool isReady = IsReady(entry);
            if(isReady) {
                ready.Add(entry);
                if(last != false) ready.UnionWith(silent);
            }
            silent.Clear();
            last = isReady;
        }
        if(last == true) ready.UnionWith(silent);

        var runs = new Dictionary<ScriptEntry, bool>();
        ScriptEntry before = null;
        foreach(ScriptEntry entry in entries) {
            if(ready.Contains(entry)) runs[entry] = before is not null && ready.Contains(before);
            before = entry;
        }
        return runs;
    }


    // FIND PRONUNCIATIONS
    // Returns the pronunciations that something uses, and whether all of that is ready.
    //
    Dictionary<PronunciationEntry, bool> FindPronunciations() {
        var found = new Dictionary<PronunciationEntry, bool>();
        foreach((ScriptEntry user, MixState state) in states) {
            foreach(PronunciationEntry entry in DialogSampler.FindPronunciations(user)) {
                found[entry] = found.GetValueOrDefault(entry, true) && state == MixState.Ready;
            }
        }
        return found;
    }


    // LOUDNESS OF
    // Returns how loud a character or a sound is, or null if that isn't known. While any speech is
    // being decoded, this is what it was before.
    //
    public EntryLoudness LoudnessOf(TextEntry entry) => loudness.GetValueOrDefault(entry);


    // LIMIT OF
    // Returns what the limiter does to an entry, from any section, or null if it does nothing or
    // that isn't known yet. For a moment after a change, this is what it was before.
    //
    public LimitInfo LimitOf(TextEntry entry) {
        lock(locker) return limits.GetValueOrDefault(entry);
    }


    // UPDATE
    // Brings the mix up to date with the document. "problems" are the mistakes that are in it, and
    // "folder" is where its script is, or null. What has to be decoded is done from "place" to the
    // end of the script, along with the loops that are running there, and then from its start;
    // "place" can be null. Returns Mix.
    //
    public ScriptMix Update(ScriptDocument document, IReadOnlyList<DocumentProblem> problems,
                            string folder, FileStates files, ScriptEntry place = null) {
        if(document != this.document) {
            Mix = before = null;
            loudness = new();
            ForgetLimits();
        }
        this.document = document;
        latest = null;
        prepareFrom = null;
        pronunciations = null;
        List<ScriptEntry> entries = document.Entries
            .Where(entry => ScriptDocumentFile.WriteEntry(entry) != "").ToList();
        states = entries.ToDictionary(entry => entry, _ => MixState.Mistake);
        (Script script, List<ScriptEntry> read) = Read(entries, problems, folder, files);
        if(script is null) {
            // Nobody knows which of them the mistake is in.
            states = entries.ToDictionary(entry => entry, _ => MixState.NoSpeech);
            loudness = new();
            ForgetLimits();
            return Mix;
        }

        // Nothing here waits for the disk, apart from looking for speech that isn't there yet.
        var sources = new ClipSource[read.Count];
        speeches.LookQuickly(() => {
            for(int i = 0; i < read.Count; i++) {
                (states[read[i]], sources[i]) = Find(script.Blocks[i], folder, files);
            }
            return true;
        });
        List<(SoundEntry Sound, double Volume, ClipSource Source)> sounds =
            FindSounds(sources, folder, files);
        HashSet<ScriptEntry> known = read.ToHashSet();
        prepareFrom = from => {
            // The user can be in one that isn't among them, such as a blank one.
            int at = document.Entries.IndexOf(from);
            int first = document.Entries.Take(at).Count(known.Contains);
            clips.Want(sources.Skip(first).Take(Near).Concat(FindRunning(script, sources, first))
                              .Concat(sources.Skip(first + Near)).Concat(sources.Take(first))
                              .Concat(sounds.Select(sound => sound.Source))
                              .Where(source => source is not null).ToList());
        };
        prepareFrom(place);
        CompareLoudness(entries, read, script, sources, sounds);

        var audio = new Dictionary<Block, ClipAudio>(ReferenceEqualityComparer.Instance);
        for(int i = 0; i < read.Count; i++) {
            if(sources[i] is not null && clips.TryGet(sources[i].Key, out ClipAudio clip)) {
                audio[script.Blocks[i]] = clip;
            }
        }
        var layout = new MixLayout(script, block => audio.GetValueOrDefault(block));
        if(!IsPreparing) FindLimits(layout, read, sounds);

        // What was left out takes no time.
        var parts = new List<MixPart>();
        int next = 0;
        foreach(ScriptEntry entry in entries) {
            double now = parts.Count > 0 ? parts[^1].Next : 0;
            bool isRead = next < read.Count && read[next] == entry;
            parts.Add(isRead ? layout.Parts[next++] : new MixPart(now, now, null));
        }
        var mix = new ScriptMix(layout, entries, parts, states);

        // What was playing goes on as it was while something in it is decoded again.
        if(Mix is not null && read.Exists(entry => StateOf(entry) == MixState.Preparing &&
                                                   Mix.IsReady(entry))) {
            latest = mix;
            before ??= Mix;
            return Mix;
        }
        if(!IsPreparing) before = null;
        return Mix = mix;
    }


    // PREPARE FROM
    // Has what isn't ready yet decoded from "place" on, as Update does, but at once and without
    // laying out the script. This is for when the user goes somewhere else.
    //
    public void PrepareFrom(ScriptEntry place) {
        if(IsPreparing) prepareFrom?.Invoke(place);
    }


    // FIND RUNNING
    // Returns how to get the audio of the loops that were started before the block at "place" and
    // haven't been stopped by then, as they are heard there too.
    //
    static IEnumerable<ClipSource> FindRunning(Script script, ClipSource[] sources, int place) {
        var running = new Dictionary<Sound, ClipSource>();
        for(int i = 0; i < place; i++) {
            if(script.Blocks[i] is not Cue { Sound: not null } cue) continue;
            running.Remove(cue.Sound);
            if(!cue.Stop && cue.Loop) running[cue.Sound] = sources[i];
        }
        return running.Values;
    }


    // READ
    // Returns what of "entries" can be read, as a script, and the entries that its blocks are, in
    // the same order, or null for both if there is no telling.
    //
    (Script, List<ScriptEntry>) Read(List<ScriptEntry>              entries,
                                     IReadOnlyList<DocumentProblem> problems,
                                     string                         folder,
                                     FileStates                     files) {
        HashSet<TextEntry> included = document.Voices.Concat<TextEntry>(document.Sounds)
            .Concat(document.Pronunciations).Concat(entries)
            .Where(entry => ScriptDocumentChecker.GetReadiness(
                entry, document, problems, folder, files) != Readiness.Mistake).ToHashSet();
        for(int i = 0; i < MostTries; i++) {
            (byte[] file, SortedList<int, TextEntry> lines) =
                ScriptDocumentFile.WriteSome(document, included.Contains);
            CheckResult result = ScriptParser.Parse(file);
            TextEntry FindEntry(int line) {
                (int first, int end) = (0, lines.Count);
                while(first < end) {
                    int middle = (first + end) / 2;
                    if(lines.Keys[middle] <= line) {
                        first = middle + 1;
                    } else {
                        end = middle;
                    }
                }
                return first == 0 ? null : lines.Values[first - 1];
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
    // Returns whether the block can be played yet, and what to decode for it, or null if that is
    // nothing.
    //
    (MixState, ClipSource) Find(Block block, string folder, FileStates files) {
        ClipSource source;
        if(block is Dialog dialog) {
            source = FindSpeech(dialog);
            if(source is null) return (MixState.NoSpeech, null);
        } else if(block is Cue { Stop: false, Wait: false } cue) {
            SoundSample sample = Mixer.ReadSample(cue, folder);
            DateTime? changed = FindChanged(sample, files);
            if(changed is null) return (MixState.Mistake, null);
            source = SoundSource(sample, changed.Value);
        } else {
            return (MixState.Ready, null);
        }
        if(!clips.TryGet(source.Key, out ClipAudio audio)) return (MixState.Preparing, source);
        return (audio is null ? MixState.Mistake : MixState.Ready, source);
    }


    // FIND SPEECH
    // Returns null if the dialog has no speech.
    //
    ClipSource FindSpeech(Dialog dialog) {
        // The same speech at another tempo or pitch, or with another effect, is other audio.
        var key = (speeches.KeyOf(dialog), dialog.Tempo, dialog.Pitch, dialog.Effect);

        // If it has been decoded, there is no need to look for its file.
        if(clips.TryGet(key, out _)) return new ClipSource(key, null);
        Func<byte[]> read = speeches.Find(dialog);
        if(read is null) return null;
        return new ClipSource(key, () => Measure(
            ClipAudio.LoadSpeech(read(), dialog.Tempo, dialog.Pitch, dialog.Effect)));
    }


    // FIND CHANGED
    // Returns when the sound's file was last written, or null if there is none. One that is
    // synthesized has no file to look at, and only changes when it is to be made again.
    //
    DateTime? FindChanged(SoundSample sample, FileStates files) {
        return SoundSampler.IsFile(sample.Path) ? files.GetChanged(sample.Path)
                                                : sounds.FindForgotten(sample.Path);
    }


    // SOUND SOURCE
    // "changed" is when the sound's file was last written.
    //
    ClipSource SoundSource(SoundSample sample, DateTime changed) {
        return new ClipSource((sample, changed),
                              () => Measure(ClipAudio.LoadSound(sample, sounds)));
    }


    // MEASURE
    // Returns the same audio once it has been measured, so that nothing has to wait for that later.
    //
    static ClipAudio Measure(ClipAudio audio) {
        _ = audio.Measured;
        return audio;
    }


    // FIND SOUNDS
    // Returns the sounds in the document that can be measured, with their volumes and how to get
    // their audio. That is what a cue plays, if it is among "sources", so that nothing is decoded
    // twice, but a sound can be measured before anything uses it.
    //
    List<(SoundEntry, double, ClipSource)> FindSounds(IReadOnlyList<ClipSource> sources,
                                                      string folder, FileStates files) {
        var keys = sources.Where(source => source is not null).Select(s => s.Key).ToHashSet();
        var sounds = new List<(SoundEntry, double, ClipSource)>();
        foreach(SoundEntry sound in document.Sounds) {
            SoundSample sample = SoundSampler.TryRead(sound, folder, out _, document);
            if(sample is null || FindChanged(sample, files) is not DateTime changed) continue;
            // The volume and the pan are left to the mix, as they are by Mixer.ReadSample.
            SoundSample once = sample with { Volume = 100, Pan = 0 };
            SoundSample loop = once with { Loop = true };
            bool isLoop = keys.Contains((loop, changed)) && !keys.Contains((once, changed));
            sounds.Add((sound, sample.Volume, SoundSource(isLoop ? loop : once, changed)));
        }
        return sounds;
    }


    // COMPARE LOUDNESS
    // Works out how loud the characters and the sounds are, once all the speech there is has been
    // decoded. "read" are those of "entries" that are the blocks of the script, and "sources" is
    // how to get the audio of each of them.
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


    // FIND LIMITS
    // Starts to look for what the limiter turns down, unless that has been done already. "read" are
    // the entries that are the blocks of the layout, and "sounds" are those of the document.
    //
    void FindLimits(MixLayout layout, List<ScriptEntry> read,
                    List<(SoundEntry Sound, double Volume, ClipSource Source)> sounds) {
        // Those of the script that play something, by each entry whose volume they have.
        var blocks = new Dictionary<TextEntry, List<int>>();
        // A sound that is in a cue has only the volume of the cue.
        HashSet<TextEntry> inline = [.. document.InlineSounds];
        for(int i = 0; i < read.Count; i++) {
            if(layout.BlockClips[i] is null) continue;
            TextEntry[] levels = read[i].IsDialog
                ? [read[i], read[i].Speaker, document.VoiceOptions, document.Options]
                : [read[i], read[i].Cue.Sound, document.SoundOptions, document.Options];
            foreach(TextEntry level in levels.Where(
                        level => level is not null && !inline.Contains(level))) {
                if(!blocks.ContainsKey(level)) blocks[level] = new List<int>();
                blocks[level].Add(i);
            }
        }
        var targets = blocks.Select(
            pair => new LimitTarget(pair.Key, OwnVolume(pair.Key), pair.Value)).ToList();
        var alone = new List<SoundAlone>();
        foreach((SoundEntry sound, double volume, ClipSource source) in sounds) {
            if(!clips.TryGet(source.Key, out ClipAudio audio) || audio is null) continue;
            alone.Add(new SoundAlone(volume, ScriptParser.ReadPan(sound.Pan) ?? 0, audio, [
                new(sound, OwnVolume(sound)),
                new(document.SoundOptions, OwnVolume(document.SoundOptions)),
                new(document.Options, OwnVolume(document.Options)),
            ]));
        }

        var wanted = new MixLimits(layout, targets, alone);
        if(searched is not null && wanted.IsSameAs(searched)) return;
        StopSearch();
        searched = wanted;
        var cancel = new CancellationTokenSource();
        lock(locker) search = cancel;
        BackgroundWork.Run(() => SearchAsync(wanted, cancel.Token));
    }


    // OWN VOLUME
    // Returns the volume that the entry itself has, as a percentage, without any that multiply it.
    // One with a mistake isn't used, so it counts as 100.
    //
    static double OwnVolume(TextEntry entry) {
        return ScriptParser.ReadVolume(entry switch {
            OptionsEntry options        => options.Volume,
            VoiceEntry voice            => voice.Volume,
            SoundEntry sound            => sound.Volume,
            ScriptEntry { Cue: null } e => e.Volume,
            ScriptEntry e               => e.Cue.Volume,
            _                           => "",
        }) ?? 100;
    }


    // SEARCH ASYNC
    // Keeps what "wanted" finds, after a moment, unless it is cancelled before then.
    //
    async Task SearchAsync(MixLimits wanted, CancellationToken cancel) {
        try {
            await Task.Delay(LimitDelay, cancel);
            Dictionary<TextEntry, LimitInfo> found = wanted.Find(cancel);
            lock(locker) {
                cancel.ThrowIfCancellationRequested();
                limits = found;
            }
        } catch(OperationCanceledException) {
            return; // something has changed since
        }
        LimitsFound?.Invoke();
    }


    // STOP SEARCH
    // Has what is being looked for now never be found.
    //
    void StopSearch() {
        lock(locker) {
            search?.Cancel();
            search = null;
        }
        searched = null;
    }


    // FORGET LIMITS
    // Does the same, and forgets what was found before.
    //
    void ForgetLimits() {
        StopSearch();
        lock(locker) limits = new();
    }
}
