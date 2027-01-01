// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for playing a script while it is edited: what is in the mix, and what the player is told.

using System;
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

    // Gives the entry speech, as if it had been generated.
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

        // A note can be passed even when the next dialog is waiting for speech.
        ScriptEntry next = Entries[4];
        next.Words = "Changed.";
        Settle();
        var runs = live.FindReadyRuns(Entries, ScriptDocumentChecker.Check(document, folder));
        Assert.True(runs[comments[1]]);
        Assert.DoesNotContain(next, runs.Keys);
        Assert.False(runs[Entries[5]]);

        comments[1].Text = "/* Unclosed";
        Settle();
        runs = live.FindReadyRuns(Entries, ScriptDocumentChecker.Check(document, folder));
        Assert.DoesNotContain(comments[1], runs.Keys);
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

    // Has the player get to that time, and returns what that led to.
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

    // Each quick press of the button goes further back, and never gets stuck at something that the
    // script goes straight on from, or that is over before the next press.
    [Fact]
    public void GoesBackFurtherWithEachPress() {
        ScriptEntry Back(double time) {
            player.Position = time;
            ScriptEntry entry = playback.FindBack([.. Entries], Entries[4]);
            playback.GoTo(entry);
            return entry;
        }
        double StartOf(int i) => playback.Mix.StartOf(Entries[i]);

        // The cues at 1 and 3 take no time.
        Speak(Entries[5], frames: 80);
        Settle();
        PlayFrom(Entries[5]);
        Assert.Equal(Entries[5], Back(StartOf(5) + 1.1));
        Assert.Equal(Entries[4], Back(StartOf(5) + 0.1));
        Assert.Equal(Entries[2], Back(StartOf(4) + 0.1));
        Assert.Equal(Entries[0], Back(StartOf(2) + 0.1));
        Assert.Equal(Entries[0], Back(StartOf(0) + 0.1));
        Assert.Equal(0, player.Position);

        // The next entry has started by the second press, as this one is so short.
        Entries[2].Text = "Tom: Hm.";
        Speak(Entries[2], frames: 8);
        Settle();
        playback.GoTo(Entries[4]);
        Assert.Equal(Entries[2], Back(StartOf(4) + 0.1));
        Assert.Equal(Entries[0], Back(StartOf(2) + 0.9));

        // While it is paused, every entry can be gone to.
        playback.GoTo(Entries[5]);
        At(StartOf(5) + 1.1);
        playback.Pause();
        ScriptEntry place = Entries[5];
        foreach(int i in new[] { 5, 4, 3, 2, 1, 0, 0 }) {
            place = playback.FindBack([.. Entries], place);
            Assert.Equal(Entries[i], place);
            playback.GoTo(place);
        }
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
