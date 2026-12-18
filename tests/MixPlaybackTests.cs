// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for playing a script while it is edited: what is still in the audio, and where the player
// is sent.

using System;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

public sealed class MixPlaybackTests: IDisposable {
    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;
    readonly FakeMixPlayer player = new();
    readonly ScriptDocument document;
    readonly MixPlayback playback;

    // Mara speaks for a second, the storm starts, Tom interrupts half a second before that, and the
    // storm stops after he does. Then there is a pause, and Mara speaks again.
    static readonly MixPart[] Parts = [
        new(0, 1, null), new(1, 1, 2), new(0.5, 2, null), new(2, 2, null), new(2, 3, null),
        new(3, 4, null),
    ];

    public MixPlaybackTests() {
        File.WriteAllBytes(Path.Combine(folder, "storm.mp3"), FakeMp3.Clip(2));
        document = ScriptDocumentFile.Read(Encoding.UTF8.GetBytes(
            "T\n\nVoices\n\nMara: Nadia [wry]\nTom: Amina\n\nSounds\n\n" +
            "storm: storm.mp3\n\nScript\n\nMara: One.\n\n{storm; under; loop}\n\n" +
            "Tom: [delay=-0.5] Two.\n\n{storm; stop}\n\n{pause 1}\n\nMara: [sad] Three."));
        playback = new MixPlayback(player);
        playback.Load(new GeneratedMix(document, folder, "a.mp3", Parts));
    }

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    EditableList<ScriptEntry> Entries => document.Entries;

    // The numbers of the entries that are still in the audio.
    int[] UpToDate() {
        playback.Mix.Update(ScriptDocumentChecker.Check(document, folder), folder);
        return Enumerable.Range(0, Entries.Count)
                         .Where(i => playback.Mix.IsUpToDate(Entries[i])).ToArray();
    }

    // Plays from "entry", as if the writer had gone there during a pause.
    void PlayFrom(ScriptEntry entry) {
        UpToDate();
        if(playback.State == PlaybackState.Stopped) playback.Play(null);
        playback.Pause();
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
        UpToDate();
        Assert.True(playback.Mix.IsWholeScript);
        Assert.True(playback.Play(null));
        Assert.Equal((PlaybackState.Playing, Entries[0]), At(0.4));
        Assert.Empty(playback.Sounds);
        Assert.Equal((PlaybackState.Playing, Entries[2]), At(0.6));
        Assert.Equal((PlaybackState.Playing, Entries[2]), At(1.5));
        Assert.Equal([Entries[1]], playback.Sounds);
        Assert.Equal((PlaybackState.Playing, Entries[4]), At(2));
        Assert.Empty(playback.Sounds);
        Assert.Equal((PlaybackState.Playing, Entries[5]), At(4.5));
        player.HasEnded = true;
        Assert.Equal((PlaybackState.Stopped, null), At(5));
    }

    [Fact]
    public void RepeatsAnEntry() {
        playback.SetLooping(true);
        Assert.True(playback.Play(Entries[0]));

        // Tom interrupts at 0.5, but this is still Mara's dialog.
        Assert.Equal((PlaybackState.Playing, Entries[0]), At(0.9));
        Assert.Equal((PlaybackState.Playing, Entries[0]), At(1.01));
        Assert.Equal(0, player.Position);

        // What follows doesn't matter, until it isn't repeated any more.
        Entries[2].Words = "Too.";
        UpToDate();
        At(1.01);
        Assert.Equal(0, player.Position);
        playback.SetLooping(false);
        Assert.Equal((PlaybackState.Paused, Entries[2]), At(1.01));
        Entries[2].Words = "Two.";
        UpToDate();

        // It is whatever is playing when this is turned on that is repeated.
        Assert.True(playback.Play(Entries[0]));
        player.Position = 1.5;
        playback.SetLooping(true);
        Assert.Equal((PlaybackState.Playing, Entries[2]), At(2.01));
        Assert.Equal((0.5, true), (player.Position, playback.IsLooping));

        // A cue that takes no time goes on to what does.
        playback.GoTo(Entries[3]);
        Assert.Equal((PlaybackState.Playing, Entries[4]), At(2.01));
        Assert.Equal((PlaybackState.Playing, Entries[4]), At(3.01));
        Assert.Equal(2, player.Position);

        // The last one is repeated too, even if the file ends early, but not after a change.
        playback.GoTo(Entries[5]);
        player.HasEnded = true;
        Assert.Equal((PlaybackState.Playing, Entries[5]), At(3.9));
        Assert.Equal(3, player.Position);
        Entries[5].Words = "Four.";
        UpToDate();
        Assert.Equal((PlaybackState.Paused, Entries[5]), At(3.5));
    }

    [Fact]
    public void ChangesOnlyAffectWhatTheyAreHeardIn() {
        Assert.Equal([0, 1, 2, 3, 4, 5], UpToDate());
        document.Title = "Other";
        document.Voices[0].Name = "Maria";
        Entries[0].Text = "Maria:  One.\n";
        Entries[4].Text = "{ pause 1.0 }";
        Assert.Equal([0, 1, 2, 3, 4, 5], UpToDate());

        // The last dialog has a mood of its own.
        document.Voices[0].Mood = "dry";
        Assert.Equal([1, 2, 3, 4, 5], UpToDate());
        Assert.False(playback.Mix.IsUpToDate(document.Voices[0]));
        Assert.True(playback.Mix.IsUpToDate(document.Voices[1]));
        document.Voices[0].Mood = "wry";

        // None of these costs anything, but they can be heard.
        Entries[2].Delay = "-0.4";
        document.Voices[1].Volume = "90";
        Entries[5].Pause = "1";
        Entries[4].Cue.Seconds = "2";
        Assert.Equal([0, 1, 3], UpToDate());

        // A cue that stops a sound goes with the one that starts it.
        Entries[1].Cue.Volume = "50";
        Assert.Equal([0], UpToDate());
        Entries[1].Cue.Volume = "";
        Assert.Equal([0, 1, 3], UpToDate());
        document.Sounds[0].TrimStart = "0.01";
        Assert.Equal([0], UpToDate());
        document.Sounds[0].TrimStart = "";
        File.SetLastWriteTimeUtc(Path.Combine(folder, "storm.mp3"), DateTime.UnixEpoch);
        Assert.Equal([0], UpToDate());
        Entries[0].Speed = "9";
        Assert.Empty(UpToDate());
    }

    // The storm is under Tom, and stops when he does.
    [Fact]
    public void ASoundThatChangesAlsoChangesWhatItIsUnder() {
        ScriptEntry start = Entries[1], stop = Entries[3];
        Entries.Remove(start);
        Assert.Equal([0, 3, 4], UpToDate()); // neither Tom nor the stop
        Entries.Insert(1, start);
        Assert.Equal([0, 1, 2, 3, 4, 5], UpToDate());
        start.Cue.Volume = "50";
        Assert.Equal([0, 4, 5], UpToDate());
        start.Cue.Volume = "";
        Entries.Move(1, 2);
        Assert.Equal([0, 2, 3, 4, 5], UpToDate());
        Entries.Move(2, 1);

        // Without the stop, it goes on under the rest. So does a new one.
        Entries.Remove(stop);
        Assert.Equal([0, 1, 2], UpToDate());
        Entries.Insert(3, stop);
        Assert.Equal([0, 1, 2, 3, 4, 5], UpToDate());
        Entries.Insert(4, new ScriptEntry(document, "{storm; under; loop}"));
        Assert.Equal([0, 1, 2, 3], UpToDate());
    }

    // A loop that carries on from the storm where it is stopped starts from what the storm was.
    [Fact]
    public void ALoopThatCarriesOnChangesWithWhatItCarriesOn() {
        Entries.Insert(4, new ScriptEntry(document, "{storm; loop=1}"));
        MixPart[] parts = [.. Parts[..4], new(2, 3, 3), .. Parts[4..].Select(part =>
            part with { Start = part.Start + 1, Next = part.Next + 1 })];
        playback.Load(new GeneratedMix(document, folder, "a.mp3", parts));
        Assert.Equal([0, 1, 2, 3, 4, 5, 6], UpToDate());
        Entries[1].Cue.Volume = "50";
        Assert.Equal([0, 5, 6], UpToDate());
    }

    // A sound that isn't a plain loop ends by itself, in the middle of the pause here.
    [Fact]
    public void ATimedSoundChangesWhatItIsUnderUntilItEnds() {
        Entries.RemoveAt(3);
        Entries[1].Cue.LoopSeconds = "1.5";
        MixPart[] parts = [Parts[0], new(1, 1, 2.5), Parts[2], Parts[4], Parts[5]];
        playback.Load(new GeneratedMix(document, folder, "a.mp3", parts));
        ScriptEntry storm = Entries[1];
        Entries.Remove(storm);
        Assert.Equal([0, 3], UpToDate());

        // A new one is the same, whether it is timed or plays once, and it has to be long enough
        // to reach an entry.
        File.WriteAllBytes(Path.Combine(folder, "fire.mp3"), FakeMp3.Clip(50)); // 1.2 seconds
        document.Sounds.Add(new SoundEntry { Text = "fire: fire.mp3" });
        Entries.Insert(1, storm);
        Assert.Equal([0, 1, 2, 3, 4], UpToDate());
        var fire = new ScriptEntry(document, "{fire; under}");
        Entries.Insert(3, fire);
        Assert.Equal([0, 1, 2], UpToDate());
        fire.Text = "{fire; under; loop=0.9}";
        Assert.Equal([0, 1, 2, 5], UpToDate());
        Entries.Remove(fire);
        Entries.Insert(0, fire);
        Assert.Equal([2, 4, 5], UpToDate()); // Tom interrupts, while it is still burning
        Entries.Remove(fire);

        // The storm has longer to reach if what it was under is taken away.
        Entries.RemoveAt(3);
        Assert.Equal([0, 1, 2], UpToDate());
    }

    [Fact]
    public void PausesAtAChangeAndCanGoOnAfterIt() {
        PlayFrom(Entries[0]);
        Entries[4].Cue.Seconds = "9";
        UpToDate();
        Assert.Equal(PlaybackState.Playing, At(1.9).Item1);
        Assert.Equal((PlaybackState.Paused, Entries[4]), At(2.01));
        Assert.True(player.IsPaused);
        Assert.True(playback.Play(Entries[4]));
        Assert.Equal((3, Entries[5]), (player.Position, playback.Entry));

        // If it is put back, it is played from its start.
        playback.Pause();
        Entries[4].Cue.Seconds = "1";
        PlayFrom(Entries[4]);
        Assert.Equal((2, Entries[4]), (player.Position, playback.Entry));
    }

    // Tom would be heard half a second before Mara finishes.
    [Fact]
    public void PausesBeforeAnInterruptionThatHasChanged() {
        PlayFrom(Entries[0]);
        Entries[2].Words = "Too.";
        UpToDate();
        Assert.Equal(PlaybackState.Playing, At(0.45).Item1);
        Assert.Equal((PlaybackState.Paused, Entries[2]), At(0.5));
    }

    [Fact]
    public void PausesWhenWhatIsPlayingChanges() {
        PlayFrom(Entries[5]);
        Entries[5].Words = "Four.";
        UpToDate();
        Assert.Equal((PlaybackState.Paused, Entries[5]), At(3.2));
        Assert.False(playback.Play(Entries[5])); // nothing is left
        Assert.Equal(PlaybackState.Paused, playback.State);
    }

    [Fact]
    public void GoesOnFromWhereItWasPausedOrFromAnotherEntry() {
        PlayFrom(Entries[4]);
        At(2.5);
        playback.Pause();
        Assert.True(playback.Play(Entries[4]));
        Assert.Equal(2.5, player.Position);
        playback.Pause();
        Assert.True(playback.Play(null));
        Assert.Equal(2.5, player.Position);
        playback.Pause();
        Assert.True(playback.Play(Entries[5]));
        Assert.Equal(3, player.Position);

        // It is the same after it was stopped, except that it has forgotten where it was.
        At(3.5);
        playback.Stop();
        Assert.True(playback.Play(Entries[5]));
        Assert.Equal(3, player.Position);
        playback.Stop();
        Assert.True(playback.Play(null));
        Assert.Equal(0, player.Position);

        // It skips what has changed.
        playback.Stop();
        Entries[2].Words = "Too.";
        UpToDate();
        Assert.True(playback.Play(Entries[2]));
        Assert.Equal((2, Entries[3]), (player.Position, playback.Entry));
    }

    [Fact]
    public void FollowsEntriesThatWereMovedOrDeleted() {
        ScriptEntry pause = Entries[4], last = Entries[5];
        Entries.Remove(pause);
        Entries.Add(pause);
        Assert.Equal([0, 1, 2, 3, 4, 5], UpToDate());
        Assert.False(playback.Mix.IsWholeScript);
        PlayFrom(Entries[3]);
        Assert.Equal((PlaybackState.Playing, last), At(2));
        Assert.Equal(3, player.Position);
        Assert.Equal((PlaybackState.Playing, pause), At(4));
        Assert.Equal(2, player.Position);
        Assert.Equal((PlaybackState.Stopped, null), At(3));

        Entries.Remove(pause);
        PlayFrom(Entries[3]);
        Assert.Equal((PlaybackState.Playing, last), At(2));
        Entries.Remove(last);
        UpToDate();
        Assert.Equal(PlaybackState.Paused, At(3.1).Item1);
    }

    [Fact]
    public void PausesAtSomethingAdded() {
        var added = new ScriptEntry(document, "Tom: Wait.");
        Entries.Insert(5, added);
        PlayFrom(Entries[4]);
        Assert.Equal((PlaybackState.Paused, added), At(3));

        // That is so at the end of the audio too, however the player counts it. A blank entry isn't
        // in the script.
        Entries.Remove(added);
        Entries.Add(new ScriptEntry(document, ""));
        Entries.Add(added);
        PlayFrom(Entries[5]);
        player.HasEnded = true;
        Assert.Equal((PlaybackState.Paused, added), At(3.98));
    }

    [Fact]
    public void ANewMixGoesOnFromTheSameEntry() {
        PlayFrom(Entries[4]);
        At(2.5);
        playback.Pause();
        playback.Load(new GeneratedMix(document, folder, "b.mp3", Parts));
        Assert.Equal((PlaybackState.Paused, Entries[4]), (playback.State, playback.Entry));
        Assert.True(playback.Play(Entries[4]));
        Assert.Equal(("b.mp3", 2), (player.Path, player.Position));
        playback.Load(null);
        Assert.Equal((PlaybackState.Stopped, null), (playback.State, playback.Entry));
        Assert.False(playback.Play(null));
    }
}
