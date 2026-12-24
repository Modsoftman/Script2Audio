// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for playing a script while it is edited: what is in the mix, and what the player is told.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using Xunit;

public sealed class MixPlaybackTests: IDisposable {
    // How long each dialog takes.
    const double Second = 42 * 0.024;

    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;
    readonly FakeTaskAgi server = new();
    readonly FakeMixPlayer player = new();
    readonly AutoResetEvent decoded = new(false);
    readonly ScriptDocument document;
    readonly MixPlayback playback;
    readonly LiveMix live;
    readonly SpeechCache speeches;

    // Mara speaks for a second, the storm starts, Tom interrupts half a second before that, and the
    // storm stops after he does. Then there is a pause, and Mara speaks again.
    public MixPlaybackTests() {
        File.WriteAllBytes(Path.Combine(folder, "storm.mp3"), FakeMp3.Clip(80));
        document = ScriptDocumentFile.Read(Encoding.UTF8.GetBytes(
            "T\n\nVoices\n\nMara: Nadia [wry]\nTom: Amina\n\nSounds\n\n" +
            "storm: storm.mp3\n\nScript\n\nMara: One.\n\n{storm; under; loop}\n\n" +
            "Tom: [delay=-0.5] Two.\n\n{storm; stop}\n\n{pause 1}\n\nMara: [sad] Three."));
        playback = new MixPlayback(player);
        speeches = new SpeechCache(new TaskAgiClient(new HttpClient(server), "key"), SpeechFolder);
        live = new LiveMix(speeches);
        live.Decoded += () => decoded.Set();
        foreach(ScriptEntry entry in Entries.Where(entry => entry.IsDialog)) Speak(entry);
        Settle();
    }

    public void Dispose() {
        live.Dispose();
        // Nothing here may ever be paid for.
        Assert.Empty(server.Requests);
        Directory.Delete(folder, recursive: true);
    }

    string SpeechFolder => Path.Combine(folder, "speech");

    EditableList<ScriptEntry> Entries => document.Entries;

    string SpeechPath(ScriptEntry entry) {
        return Path.Combine(SpeechFolder, SpeechCache.FileName(DialogSampler.ReadDialog(entry)));
    }

    // Gives "entry" speech, as if it had been generated.
    void Speak(ScriptEntry entry, int frames = 42) {
        Directory.CreateDirectory(SpeechFolder);
        File.WriteAllBytes(SpeechPath(entry), FakeMp3.Clip(frames));
    }

    // The dialog says the same take number as before, but it is another performance.
    [Fact]
    public void PlaysTheTakeThatFollowsADeletedOne() {
        ScriptEntry last = Entries[^1];
        double before = live.Mix.EndOf(last);
        last.Take = "2";
        Speak(last, frames: 84);
        last.Take = "";
        new DialogSampler(speeches).DeleteTake(last);
        Settle();
        Assert.Equal("", last.Take);
        Assert.InRange(live.Mix.EndOf(last) - before, 0.9, 1.2);
    }

    // The script can be played with a sound that is still to be found, and nobody hears a mistake.
    [Fact]
    public void PlaysASoundWithoutAFileAsSilence() {
        document.Sounds[0].Path = "[tbd]";
        Entries[1].Text = "{storm; loop=3}";
        Settle();
        Assert.Equal(Entries.Count, Ready().Length);
        Assert.InRange(live.Mix.EndOf(Entries[1]) - live.Mix.EndOf(Entries[0]), 2.9, 3.1);
        Assert.Null(live.LoudnessOf(document.Sounds[0]));
    }

    // Comments are never heard, and never wait for speech, wherever they are. A dialog keeps its
    // speech when it gains some.
    [Fact]
    public void CommentsChangeNothingThatIsHeard() {
        ScriptEntry last = Entries[^1];
        double end = live.Mix.EndOf(last);
        ScriptEntry[] ready = Ready().Select(i => Entries[i]).ToArray();
        Entries[0].Text = "// above\n" + Entries[0].Text + "\n// below";
        ScriptEntry[] comments = [
            new(document, "// Alone"), new(document, "/*\n{storm; stop}\n*/"),
            new(document, "// Mara: Never spoken."),
        ];
        Entries.Insert(1, comments[0]);
        Entries.Insert(3, comments[1]);
        Entries.Add(comments[2]);
        Assert.Equal(ready, Ready().Select(i => Entries[i]));
        Assert.Equal(end, live.Mix.EndOf(last), 3);
        Assert.All(comments, comment => Assert.Null(live.Mix.StateOf(comment)));
    }

    // Does what the main window does after a change, without waiting for anything to be decoded.
    void Change(ScriptEntry place = null) {
        playback.Load(live.Update(document, ScriptDocumentChecker.Check(document, folder), folder,
                                  new FileStates(), place));
    }

    // Does the same, and waits.
    void Settle() {
        Change();
        while(live.IsPreparing) {
            Assert.True(decoded.WaitOne(10000));
            Change();
        }
    }

    // The numbers of the entries that can be heard, after a change.
    int[] Ready() {
        Settle();
        return Enumerable.Range(0, Entries.Count).Where(i => live.IsReady(Entries[i])).ToArray();
    }

    void PlayFrom(ScriptEntry entry) {
        playback.Stop();
        Assert.True(playback.Play(entry));
    }

    // Has the player get to "time", and returns what that led to.
    (PlaybackState, ScriptEntry) At(double time) {
        player.Position = time;
        playback.Update();
        return (playback.State, playback.Entry);
    }

    [Fact]
    public void FollowsTheScript() {
        Assert.True(live.IsComplete);
        Assert.False(live.NeedsSpeech);
        Assert.True(playback.Play(null));
        Assert.Equal((PlaybackState.Playing, Entries[0]), At(0.4));
        Assert.Empty(playback.Sounds);
        Assert.Equal((PlaybackState.Playing, Entries[2]), At(0.6));
        Assert.Equal((PlaybackState.Playing, Entries[2]), At(1.4));
        Assert.Equal([Entries[1]], playback.Sounds);
        Assert.Equal((PlaybackState.Playing, Entries[4]), At(1.6));
        Assert.Empty(playback.Sounds);
        Assert.Equal((PlaybackState.Playing, Entries[5]), At(4.5));
        player.HasEnded = true;
        Assert.Equal((PlaybackState.Stopped, null), At(5));
    }

    // None of these need new speech, so they are all in the mix at once.
    [Fact]
    public void FreeChangesAreHeardAtOnce() {
        PlayFrom(Entries[5]);
        double start = playback.Mix.StartOf(Entries[5]);
        player.Position = start + 0.25;
        Entries[4].Cue.Seconds = "3";
        Change();
        Assert.False(live.IsPreparing);
        Assert.True(live.IsComplete);

        // It goes on from the same place in the same entry, which is two seconds later now.
        Assert.Equal(start + 2, playback.Mix.StartOf(Entries[5]), 0.001);
        Assert.Equal(start + 2.25, player.Position, 0.001);
        Assert.Equal((false, 1), (player.IsPaused, player.Replacements));
        Assert.Same(playback.Mix.Layout, player.Mix);

        Entries[0].Volume = "50";
        Entries[2].Delay = "0.5";
        document.Voices[1].Volume = "90";
        Entries[1].Cue.Volume = "50";
        Entries.Move(4, 0);
        Change();
        Assert.True(live.IsComplete);
        Assert.Equal(playback.Mix.StartOf(Entries[5]) + 0.25, player.Position, 0.001);
        Assert.Equal((PlaybackState.Playing, Entries[5]), (playback.State, playback.Entry));
        Assert.Equal(2, player.Replacements);

        // The player isn't disturbed for what can't be heard.
        document.Title = "Other";
        document.Voices[0].Name = "Maria";
        Entries[0].Text = "{ pause 3.0 }";
        Entries.Add(new ScriptEntry(document, ""));
        Change();
        Assert.Equal(2, player.Replacements);
    }

    [Fact]
    public void PausesAtWhatHasNoSpeechAndCanGoOnAfterIt() {
        Entries[2].Words = "Too.";
        Assert.Equal([0, 1, 3, 4, 5], Ready());
        Assert.Equal(MixState.NoSpeech, live.StateOf(Entries[2]));
        Assert.True(live.NeedsSpeech);
        Assert.False(live.IsComplete);

        // The character can't be heard as it is now either, unlike the sound.
        Assert.Equal([true, false], document.Voices.Select(live.IsReady));
        Assert.True(live.IsReady(document.Sounds[0]));

        PlayFrom(Entries[0]);
        Assert.Equal(PlaybackState.Playing, At(0.9).Item1);
        Assert.Equal((PlaybackState.Paused, Entries[2]), At(Second + 0.01));
        Assert.True(player.IsPaused);
        Assert.True(playback.Play(Entries[2]));
        Assert.Equal((PlaybackState.Playing, Entries[3]), (playback.State, playback.Entry));

        // Once it has speech, it is there without being asked for.
        Speak(Entries[2]);
        Assert.Equal([0, 1, 2, 3, 4, 5], Ready());
        Assert.False(live.NeedsSpeech);
    }

    [Fact]
    public void PausesWhenWhatIsPlayingCantBePlayedAnyMore() {
        PlayFrom(Entries[5]);
        player.Position += 0.2;
        Entries[5].Words = "Four.";
        Change();
        Assert.Equal((PlaybackState.Paused, Entries[5]), (playback.State, playback.Entry));
        Assert.True(player.IsPaused);
        Assert.False(playback.Play(Entries[5])); // nothing is left

        PlayFrom(Entries[4]);
        Entries.RemoveAt(4);
        Change();
        Assert.Equal(PlaybackState.Paused, playback.State);
    }

    // The same goes for what only the parser finds, such as a first dialog that interrupts.
    [Fact]
    public void LeavesOutOnlyWhatHasAMistake() {
        Entries[4].Cue.Seconds = "x";
        Assert.Equal([0, 1, 2, 3, 5], Ready());
        Entries[0].Delay = "-1";
        Assert.Equal([1, 3, 5], Ready()); // there is nothing for Tom to interrupt either
        Assert.Equal(MixState.Mistake, live.StateOf(Entries[0]));
        Entries[0].Delay = "";
        document.Voices[0].Speed = "9";
        Entries[2].Delay = "";
        Assert.Equal([1, 2, 3], Ready());
        document.Voices[0].Speed = "";
        document.Title = "";
        document.Sounds[0].TrimStart = "99";
        Assert.Equal([0, 2, 3, 5], Ready());
        File.WriteAllText(Path.Combine(folder, "storm.mp3"), "not audio");
        document.Sounds[0].TrimStart = "";
        Assert.Equal([0, 2, 3, 5], Ready());
    }

    // No speech has to be generated again for it, which Dispose checks too.
    [Fact]
    public void TheTempoChangesTheMixAtOnce() {
        double seconds = live.Mix.Layout.Parts[0].Next;
        document.Options.Tempo = "1.5";
        Settle();
        Assert.True(live.IsComplete);
        Assert.Equal(seconds / 1.5, live.Mix.Layout.Parts[0].Next, 0.001);
        document.Voices[0].Tempo = "0.5";
        Settle();
        Assert.Equal(seconds / 0.75, live.Mix.Layout.Parts[0].Next, 0.001);

        // A mistake in the script's is left out, and one in a dialog only leaves that out.
        document.Voices[0].Tempo = "";
        document.Options.Tempo = "9";
        Settle();
        Assert.True(live.IsComplete);
        Assert.Equal(seconds, live.Mix.Layout.Parts[0].Next, 0.001);
        document.Options.Tempo = "1.5";
        Entries[0].Tempo = "1.5";
        Assert.Equal([1, 3, 4, 5], Ready().Except([2]));
        Assert.Equal(MixState.Mistake, live.StateOf(Entries[0]));
    }

    // No speech has to be generated again for it either, and nothing moves.
    [Fact]
    public void ThePitchChangesTheMixAtOnce() {
        (ScriptMix before, double next) = (live.Mix, live.Mix.Layout.Parts[0].Next);
        document.VoiceOptions.Pitch = "-3";
        Settle();
        Assert.True(live.IsComplete);
        Assert.NotSame(before, live.Mix);
        Assert.Equal(next, live.Mix.Layout.Parts[0].Next, 0.001);

        // A mistake in that of all the voices is left out, and one in a dialog only leaves it out.
        document.VoiceOptions.Pitch = "low";
        Settle();
        Assert.True(live.IsComplete);
        document.VoiceOptions.Pitch = "-3";
        Entries[0].Pitch = "-10";
        Assert.Equal([1, 3, 4, 5], Ready().Except([2]));
        Assert.Equal(MixState.Mistake, live.StateOf(Entries[0]));
    }

    [Fact]
    public void PlaysWithoutAnyDialog() {
        foreach(ScriptEntry entry in Entries.Where(entry => entry.IsDialog).ToList()) {
            Entries.Remove(entry);
        }
        Assert.Equal([0, 1, 2], Ready());
        Assert.True(playback.Play(null));
    }

    // A trim has to be decoded again, and what is playing goes on as it was until then. Play has
    // to wait where that sound can be heard.
    [Fact]
    public void GoesOnWhileAChangeIsPrepared() {
        PlayFrom(Entries[2]);
        player.Position += 0.2;
        ScriptMix before = playback.Mix;
        document.Sounds[0].TrimStart = "0.1";
        Change();
        Assert.Equal(MixState.Preparing, live.StateOf(Entries[1]));
        Assert.Same(before, playback.Mix);
        Assert.True(live.MustWait(Entries[2]));
        Assert.Equal((PlaybackState.Playing, false), (playback.State, player.IsPaused));
        Settle();
        Assert.False(live.MustWait(Entries[2]));
        Assert.NotSame(before, playback.Mix);
        Assert.Equal((PlaybackState.Playing, Entries[2]), (playback.State, playback.Entry));
        Assert.Equal(1, player.Replacements);
    }

    // Only what is close to a dialog that is being decoded again has to wait for it. The rest can be
    // played at once, but never with that dialog as it was before.
    [Fact]
    public void PlaysAwayFromWhatIsBeingPrepared() {
        ScriptDocument other = ScriptDocumentFile.Read(Encoding.UTF8.GetBytes(
            "T\n\nVoices\n\nA: Amina\n\nScript\n\nA: Long.\n\nA: Short.\n\n{pause 0}\n\n" +
            "A: Changed.\n\nA: After.\n"));
        (ScriptEntry far, ScriptEntry near, ScriptEntry pause, ScriptEntry changed,
         ScriptEntry after) = (other.Entries[0], other.Entries[1], other.Entries[2],
                               other.Entries[3], other.Entries[4]);
        Speak(far, frames: 300);
        foreach(ScriptEntry entry in new[] { near, changed, after }) Speak(entry);
        void Change() => playback.Load(live.Update(
            other, ScriptDocumentChecker.Check(other, folder), folder, new FileStates()));
        void Settle() {
            Change();
            while(live.IsPreparing) {
                Assert.True(decoded.WaitOne(10000));
                Change();
            }
        }
        playback.Load(null);
        Settle();
        Assert.True(playback.Play(far));
        player.Position = live.Mix.EndOf(far) - 0.5;
        playback.Pause();
        ScriptMix before = live.Mix;

        changed.Pitch = "-3";
        Change();
        Assert.Equal([false, true, true, true, false],
                     other.Entries.Select(entry => live.MustWait(entry)));
        // Where it was paused is nearer than the start of that entry.
        Assert.True(live.MustWait(far, playback.FindPause(far)));

        playback.Load(live.CatchUp());
        Assert.NotSame(before, playback.Mix);
        Assert.True(playback.Play(far));
        Assert.Equal((PlaybackState.Playing, far), At(live.Mix.StartOf(far)));
        Assert.Equal((PlaybackState.Playing, changed), At(live.Mix.EndOf(near)));
        Assert.True(playback.IsWaiting);
        Settle();
        Assert.Equal((false, changed), (playback.IsWaiting, playback.Entry));
    }

    // Every dialog takes as long, and Mara has two, so she is at 100%. The volumes at the top count,
    // but not those in the script, and nor does a dialog without speech.
    [Fact]
    public void ComparesTheVoicesAndSoundsWithTheMainCharacter() {
        Assert.All(document.Voices, voice => Assert.Null(live.LoudnessOf(voice))); // all silent

        (VoiceEntry mara, VoiceEntry tom) = (document.Voices[0], document.Voices[1]);
        SoundEntry storm = document.Sounds[0];
        Entries[0].Words = "Four.";
        Entries[2].Words = "Five.";
        Entries[5].Words = "Six.";
        File.WriteAllBytes(SpeechPath(Entries[0]), Tones.Mp3(1000, 2, level: 0.2));
        File.WriteAllBytes(SpeechPath(Entries[2]), Tones.Mp3(1000, 2, level: 0.1));
        File.WriteAllBytes(SpeechPath(Entries[5]), Tones.Mp3(1000, 2, level: 0.2));
        File.WriteAllBytes(Path.Combine(folder, "other.wav"), Tones.Wav(1000, 2, level: 0.1));
        File.WriteAllBytes(Path.Combine(folder, "storm.wav"), Tones.Wav(1000, 2, level: 0.2));
        storm.Path = "storm.wav";
        var other = new SoundEntry { Text = "other: other.wav" }; // nothing uses it
        document.Sounds.Add(other);

        double[] Percents() => [.. new TextEntry[] { mara, tom, storm, other }.Select(
            entry => live.LoudnessOf(entry).Percent)];
        void AssertPercents(double main, params double[] levels) {
            Assert.All(levels.Zip(Percents()), pair => Assert.Equal(
                Loudness.ToVolume(pair.First / main), pair.Second, 1.0));
        }
        void Measure() {
            Settle();
            // A sound that nothing uses doesn't hold up the script.
            while(live.LoudnessOf(other) is null || live.LoudnessOf(storm) is null) {
                Assert.True(decoded.WaitOne(10000));
                Change();
            }
        }
        Measure();
        AssertPercents(0.2, 0.2, 0.1, 0.2, 0.1);

        // None of this has to be decoded, so it is there at once.
        double[] before = Percents();
        Entries[0].Volume = "50";
        Entries[1].Cue.Volume = "50";
        Change();
        Assert.Equal(before, Percents());
        storm.Volume = "50";
        Change();
        Assert.Equal([before[0], before[1], before[2] / 2, before[3]], Percents(),
                     (a, b) => Math.Abs(a - b) < 0.001);
        storm.Volume = "";
        mara.Volume = "50";
        Change();
        double half = 0.2 * Loudness.ToGain(50);
        AssertPercents(half, half, 0.1, 0.2, 0.1);

        // A voice that isn't the main one only changes its own.
        mara.Volume = "";
        tom.Volume = "50";
        Change();
        AssertPercents(0.2, 0.2, 0.1 * Loudness.ToGain(50), 0.2, 0.1);
        tom.Volume = "";
        Entries[5].Words = "Nobody has said this.";
        Change();
        Assert.Equal((1, 0), (live.LoudnessOf(mara).Missing, live.LoudnessOf(tom).Missing));
        AssertPercents(0.2, 0.2, 0.1, 0.2, 0.1);
    }

    // It is how long they speak that counts, and not how often. Someone who can't be heard is no
    // use to compare with.
    [Fact]
    public void TheMainCharacterSpeaksForTheLongest() {
        (VoiceEntry often, VoiceEntry longest) = (document.Voices[0], document.Voices[1]);
        MeasuredEntry Say(VoiceEntry who, double power, double seconds, double volume = 100) {
            return new MeasuredEntry(who, volume, new ClipLoudness(power, seconds));
        }
        var loudness = ScriptLoudness.Compare(
            [Say(often, 0.04, 1), Say(often, 0.04, 1), Say(longest, 0.01, 5)], []);
        Assert.Equal((longest, 100), (loudness[often].Main, loudness[longest].Percent));
        Assert.Equal(Loudness.ToVolume(2), loudness[often].Percent, 0.001);

        loudness = ScriptLoudness.Compare(
            [Say(often, 0.04, 1), Say(longest, 0.01, 5, volume: 0)], []);
        Assert.Equal((100, 0), (loudness[often].Percent, loudness[longest].Percent));
        Assert.Empty(ScriptLoudness.Compare([Say(longest, 0.01, 5, volume: 0)], []));
    }

    // Another document has nothing decoded yet.
    [Fact]
    public void WaitsForWhatIsBeingPrepared() {
        ScriptDocument other = ScriptDocumentFile.Read(ScriptDocumentFile.Write(document));
        other.Entries[0].Words = "Nobody has said this.";
        Speak(other.Entries[0]);
        void Change() => playback.Load(live.Update(
            other, ScriptDocumentChecker.Check(other, folder), folder, new FileStates()));
        playback.Load(null);
        Change();
        Assert.True(live.IsPreparing);
        Assert.True(live.MustWait(null));
        Assert.True(playback.Play(null));
        Assert.Equal((PlaybackState.Playing, true), (playback.State, playback.IsWaiting));
        playback.Update();
        Assert.True(player.IsPaused);
        while(live.IsPreparing) {
            Assert.True(decoded.WaitOne(10000));
            Change();
        }
        Assert.Equal((PlaybackState.Playing, false), (playback.State, playback.IsWaiting));
        Assert.False(player.IsPaused);
        Assert.Equal(other.Entries[0], playback.Entry);
    }

    // What comes after the writer's place is wanted first, also if they go somewhere else while
    // it is being prepared.
    [Fact]
    public void PreparesFromThePlaceToTheEndAndThenFromTheStart() {
        using var cache = new ClipCache(1, gap: TimeSpan.Zero);
        using var mix = new LiveMix(new SpeechCache(null, SpeechFolder), cache);
        ScriptDocument lines = ScriptDocumentFile.Read(Encoding.UTF8.GetBytes(
            "T\n\nVoices\n\nTom: Amina\n\nScript\n" +
            string.Concat(Enumerable.Range(0, 8).Select(i => $"\nTom: Number {i}.\n"))));
        foreach(ScriptEntry entry in lines.Entries) Speak(entry);
        object[] keys = [.. lines.Entries.Select(
            entry => (object)(SpeechCache.FileName(DialogSampler.ReadDialog(entry)), 1.0, 0.0))];
        void Update(int place) => mix.Update(lines, ScriptDocumentChecker.Check(lines, folder),
                                             folder, new FileStates(), lines.Entries[place]);

        var order = new List<int>();
        using var reached = new SemaphoreSlim(0);
        using var go = new SemaphoreSlim(0);
        mix.Decoded += () => {
            order.AddRange(Enumerable.Range(0, keys.Length).Where(
                i => !order.Contains(i) && cache.TryGet(keys[i], out _)));
            if(order.Count == keys.Length) reached.Release();
        };
        // This holds up the worker until the places are known.
        cache.Want([new ClipSource("first", () => {
            go.Wait();
            return null;
        })]);
        Update(0);
        Update(5);
        go.Release();
        Assert.True(reached.Wait(10000));
        Assert.Equal([5, 6, 7, 0, 1, 2, 3, 4], order);
    }

    // Each time that it is raised, the window has to lay out the whole script again.
    [Fact]
    public void DecodedIsNotRaisedForEverythingInALongScript() {
        using var cache = new ClipCache(1, gap: TimeSpan.FromHours(1));
        using var done = new ManualResetEventSlim();
        int raised = 0;
        cache.Decoded += () => {
            raised++;
            if(cache.TryGet(99, out _)) done.Set();
        };
        cache.Want([.. Enumerable.Range(0, 100).Select(i => new ClipSource(i, () => null))]);
        Assert.True(done.Wait(10000));
        Assert.Equal(2, raised); // for the first, and when there is nothing more to do
    }

    // Something long mustn't keep back the news of what was decoded before it.
    [Fact]
    public void DecodedIsRaisedWhileSomethingLongIsDecoded() {
        using var cache = new ClipCache(1, gap: TimeSpan.FromMilliseconds(50));
        using var told = new ManualResetEventSlim();
        using var go = new ManualResetEventSlim();
        cache.Decoded += () => {
            if(cache.TryGet("second", out _)) told.Set();
        };
        cache.Want([new ClipSource("first", () => null), new ClipSource("second", () => null),
                    new ClipSource("long", () => {
                        go.Wait();
                        return null;
                    })]);
        Assert.True(told.Wait(10000));
        Assert.False(cache.TryGet("long", out _));
        go.Set();
    }

    [Fact]
    public void SpeechThatHasGoneIsNeverPaidFor() {
        ScriptEntry added = new ScriptEntry(document, "Tom: Wait.");
        Entries.Add(added);
        Speak(added);
        Func<byte[]> read = new SpeechCache(null, SpeechFolder).Find(
            DialogSampler.ReadDialog(added));
        Assert.NotNull(read);
        File.Delete(SpeechPath(added));
        Assert.Throws<InvalidDataException>(() => read());
        Assert.Equal([0, 1, 2, 3, 4, 5], Ready());
        Assert.Equal(MixState.NoSpeech, live.StateOf(added));
        // Dispose checks that nothing was sent.
    }

    [Fact]
    public void RepeatsAnEntry() {
        playback.SetLooping(true);
        Assert.True(playback.Play(Entries[0]));

        // Tom interrupts at 0.5, but this is still Mara's dialog.
        Assert.Equal((PlaybackState.Playing, Entries[0]), At(0.9));
        Assert.Equal((PlaybackState.Playing, Entries[0]), At(Second + 0.01));
        Assert.Equal(0, player.Position);

        // What follows doesn't matter, until it isn't repeated any more.
        Entries[2].Words = "Too.";
        Settle();
        At(Second + 0.01);
        Assert.Equal((0, PlaybackState.Playing), (player.Position, playback.State));
        playback.SetLooping(false);
        Assert.Equal((PlaybackState.Paused, Entries[2]), At(Second + 0.01));
        Entries[2].Words = "Two.";
        Settle();

        // It is whatever is playing when this is turned on that is repeated.
        Assert.True(playback.Play(Entries[0]));
        player.Position = 1.4;
        playback.SetLooping(true);
        Assert.Equal((PlaybackState.Playing, Entries[2]), At(1.6));
        Assert.Equal((Second - 0.5, true), (player.Position, playback.IsLooping));

        // A cue that takes no time goes on to what does.
        playback.GoTo(Entries[3]);
        Assert.Equal((PlaybackState.Playing, Entries[4]), At(1.6));

        // The last one is repeated too, even if the mix ends early.
        playback.GoTo(Entries[5]);
        player.HasEnded = true;
        Assert.Equal((PlaybackState.Playing, Entries[5]), At(3.4));
        Assert.Equal(playback.Mix.StartOf(Entries[5]), player.Position);
    }

    [Fact]
    public void GoesOnFromWhereItWasPausedOrFromAnotherEntry() {
        PlayFrom(Entries[4]);
        At(2);
        playback.Pause();
        Assert.True(playback.Play(Entries[4]));
        Assert.Equal(2, player.Position);
        playback.Pause();

        // A change during the pause moves the place along with the entry.
        Entries[2].Delay = "0.5";
        Settle();
        Assert.True(playback.Play(null));
        Assert.Equal(3, player.Position, 0.001);
        playback.Pause();
        Assert.True(playback.Play(Entries[5]));
        Assert.Equal(playback.Mix.StartOf(Entries[5]), player.Position);

        // It is the same after it was stopped, except that it has forgotten where it was.
        player.Position += 0.5;
        playback.Stop();
        Assert.True(playback.Play(Entries[5]));
        Assert.Equal(playback.Mix.StartOf(Entries[5]), player.Position);
        playback.Stop();
        Assert.True(playback.Play(null));
        Assert.Equal(0, player.Position);
        playback.Load(null);
        Assert.Equal((PlaybackState.Stopped, null), (playback.State, playback.Entry));
        Assert.False(playback.Play(null));
    }
}
