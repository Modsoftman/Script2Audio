// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for finding where the limiter steps in, and what volume would avoid it. The speech and the
// sounds are steady tones, so that it is known how loud they are together.

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Xunit;

public sealed class MixLimitsTests: IDisposable {
    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;
    readonly AutoResetEvent decoded = new(false), found = new(false);
    readonly LiveMix live;
    int searches;
    ScriptDocument document;

    public MixLimitsTests() {
        Write("loud.wav", 1.2 / 2, 200);
        Write("half.wav", 0.4, 300);
        Write("full.wav", 0.99, 500);
        // There is no client, so nothing can ever be asked for.
        live = new LiveMix(new SpeechCache(null, folder));
        live.Decoded += () => decoded.Set();
        live.LimitsFound += () => {
            Interlocked.Increment(ref searches);
            found.Set();
        };
    }

    public void Dispose() {
        live.Dispose();
        Directory.Delete(folder, recursive: true);
    }

    void Write(string name, double level, int pitch) {
        File.WriteAllBytes(Path.Combine(folder, name), Tones.Wav(pitch, 2, level, 48000));
    }

    // Opens a script in which each dialog has two seconds of speech at "level".
    void Open(string blocks, double level = 0.7) {
        document = ScriptDocumentFile.Read(Encoding.UTF8.GetBytes(
            "T\n\nVoices\n\nMara: Nadia\nTom: Amina\n\nSounds\n\nloud: loud.wav\n" +
            $"half: half.wav\nfull: full.wav; volume=50\n\nScript\n\n{blocks}"));
        foreach(ScriptEntry entry in document.Entries.Where(entry => entry.IsDialog)
                                                      .DistinctBy(entry => entry.Text)) {
            string name = SpeechCache.FileName(DialogSampler.ReadDialog(entry));
            File.WriteAllBytes(Path.Combine(folder, name), Tones.Mp3(1000, 2, level: level));
        }
        Search();
    }

    void Update() {
        live.Update(document, ScriptDocumentChecker.Check(document, folder), folder,
                    new FileStates());
    }

    // Does what the main window does after a change, and waits for what that finds.
    void Search() {
        Update();
        while(live.IsPreparing) {
            Assert.True(decoded.WaitOne(10000));
            Update();
        }
        // A sound that nothing uses can be decoded later, which is a search of its own.
        while(document.Sounds.Any(sound => live.LoudnessOf(sound) is null) &&
              document.Entries.Any(entry => entry.IsDialog)) {
            Assert.True(decoded.WaitOne(10000));
            Update();
        }
        Assert.True(found.WaitOne(10000));
    }

    LimitInfo Of(TextEntry entry) => live.LimitOf(entry);
    LimitInfo OfBlock(int index) => Of(document.Entries[index]);

    // The volume that it gives is the highest whole one that puts an end to it.
    [Fact]
    public void GivesTheVolumeThatAvoidsIt() {
        Open("Mara: One.\n\n{loud; volume=200}\n\nTom: Two.");
        LimitInfo cue = OfBlock(1), sound = Of(document.Sounds[0]);
        Assert.True(cue.IsFixable && cue.IsOnlySounds && !cue.IsAlone);
        Assert.InRange(cue.Percent, 99, 100);
        // 0.6 can be turned up to 0.95.
        double highest = Loudness.ToVolume(0.95 / 0.6);
        Assert.Equal(Math.Floor(highest), cue.Volume, 1.0);
        Assert.Equal(Math.Floor(highest / 2), sound.Volume, 1.0);
        Assert.Null(OfBlock(0));
        // What comes just after it is still a little quieter, but that isn't because of Tom.
        Assert.Null(OfBlock(2));

        document.Entries[1].Cue.Volume = $"{cue.Volume + 1}";
        Search();
        Assert.Equal(cue.Volume, OfBlock(1).Volume);
        document.Entries[1].Cue.Volume = $"{cue.Volume}";
        Search();
        Assert.Null(OfBlock(1));
        Assert.Null(Of(document.Sounds[0]));
    }

    // While sounds make room for speech, the voice isn't turned down.
    [Fact]
    public void AVoiceIsOnlyLimitedIfItIsTurnedDown() {
        Open("{half; under}\n\nMara: One.");
        Assert.True(OfBlock(0).IsOnlySounds);
        Assert.True(OfBlock(1).IsOnlySounds);
        Assert.NotNull(Of(document.Sounds[1]));
        Assert.Null(Of(document.Voices[0]));
        // 0.4 and 0.55 are as much as there is room for.
        Assert.Equal(Loudness.ToVolume(0.55 / 0.7), OfBlock(1).Volume, 2.0);

        document.Voices[0].Volume = "200";
        Search();
        LimitInfo voice = Of(document.Voices[0]);
        Assert.False(voice.IsOnlySounds);
        Assert.False(OfBlock(1).IsOnlySounds);
        // The sounds can give way by half, so there is room for 0.75 of the voice.
        Assert.Equal(Loudness.ToVolume(0.75 / 0.7), voice.Volume, 2.0);
        document.Voices[0].Volume = $"{voice.Volume}";
        Search();
        Assert.Null(Of(document.Voices[0]));
        Assert.NotNull(OfBlock(1));
    }
}
