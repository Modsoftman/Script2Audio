// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for the real player of whole scripts, with a device of SDL's that makes no sound but takes
// as long over it as a real one.

using System;
using System.Text;
using System.Threading;
using SDL;
using Xunit;

public sealed class MixPlayerTests: IDisposable {
    // SDL's silent device often takes no samples if it is opened just as it is closed, which real
    // ones don't do. So one is open for as long as the tests run.
    static readonly Lazy<AudioOutput> KeptOpen = new(() => new AudioOutput(2, 44100));

    readonly MixPlayer player = new();

    public MixPlayerTests() {
        SDL3.SDL_SetHint(SDL3.SDL_HINT_AUDIO_DRIVER, "dummy");
        _ = KeptOpen.Value;
    }

    public void Dispose() => player.Close();

    // A dialog of that many seconds, and then a second of silence.
    static MixLayout Lay(double seconds, int volume = 100) {
        Script script = ScriptParser.Parse(Encoding.UTF8.GetBytes(
            $"T\nVoices\nA: Amina; volume={volume}\nScript\nA: Hi.\n\n{{pause 1}}")).Script;
        ClipAudio speech = ClipAudio.LoadSpeech(Tones.Mp3(440, seconds));
        return new MixLayout(script, _ => speech);
    }

    // Samples are laid out on another thread, and can be stopped before that is done.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void PlaysASampleToItsEnd(int channels) {
        var queue = new Lazy<SoundQueue>(() => new SoundQueue(
            Tones.Wav(440, 0.1, channels: channels), loop: true, seconds: 0.35));
        using var sample = new QueuePlayer(queue, 2, 44100);
        sample.Pause();
        Thread.Sleep(50);
        Assert.False(sample.HasEnded);
        sample.Resume();
        WaitUntil(() => sample.HasEnded);
        Assert.InRange(sample.Position, 0.35, 0.5);
        new QueuePlayer(queue, 2, 44100).Dispose();

        using var broken = new QueuePlayer(new Lazy<SoundQueue>(
            () => throw new InvalidOperationException("It is broken.")), 2, 44100);
        WaitUntil(() => {
            try {
                return broken.HasEnded;
            } catch(System.IO.IOException ex) {
                return ex.Message == "It is broken.";
            }
        });
    }

    static void WaitUntil(Func<bool> condition) {
        Assert.True(SpinWait.SpinUntil(condition, 10000));
    }

    [Fact]
    public void PlaysToTheEnd() {
        MixLayout longer = Lay(1);
        player.Play(Lay(0.2), 1);
        // How far it has got by now depends on how busy the computer is.
        Assert.InRange(player.Position, 1, 1.5);
        WaitUntil(() => player.HasEnded);
        Assert.InRange(player.Position, 1.15, 1.5);

        // It can go on from there if something is added.
        player.Replace(longer, time => time);
        Assert.False(player.HasEnded);
        WaitUntil(() => player.Position > 1.6);
        player.Close();
        Assert.False(player.HasEnded);
    }

    [Fact]
    public void KeepsItsPlaceWhenTheMixIsReplaced() {
        MixLayout quiet = Lay(30, 50), loud = Lay(30);
        player.Play(Lay(2), 0);
        WaitUntil(() => player.Position > 0.1);
        player.Replace(quiet, time => time + 10);
        double position = player.Position;
        Assert.InRange(position, 10.1, 15);
        player.Replace(loud, time => time + 10);
        Assert.InRange(player.Position, position + 10, position + 15);
        WaitUntil(() => player.Position > position + 10.4);
        player.Pause();
        position = player.Position;
        Thread.Sleep(50);
        Assert.Equal(position, player.Position, 0.02);
    }
}
