// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for keeping synthesized sounds in files. One that is wrong or out of date would be heard in
// place of what the script says, and what is deleted is next to speech that was paid for.

using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Xunit;

public sealed class SynthStoreTests: IDisposable {
    const string Recipe = "[piano, C4 { E4 | i=clarinet G4 }]";

    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;
    readonly SynthStore store;

    string PathOf(string recipe) => Path.Combine(folder, SynthStore.FileName(recipe, false));

    public SynthStoreTests() {
        store = new SynthStore(folder);
    }

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    // Keeps a sound, as if it had been slow to make, and returns it as a WAV.
    byte[] Keep(string recipe) {
        byte[] wav = SoundSampler.Load(new SoundSample(recipe, 100, false, null));
        store.Write(recipe, false, MemoryMarshal.Cast<byte, short>(DataOf(wav)));
        return wav;
    }

    // The samples of a WAV come after a header, and are the rest of it.
    static ReadOnlySpan<byte> DataOf(byte[] wav) =>
        wav.AsSpan(wav.AsSpan().IndexOf("data"u8) + 8);

    // Changes the fingerprint of an area in a file, as another version of the app would have it.
    void MakeOutOfDate(string recipe, string area) {
        byte[] file = File.ReadAllBytes(PathOf(recipe));
        int place = file.AsSpan().IndexOf(Encoding.UTF8.GetBytes(area + "="));
        Assert.True(place > 0);
        file[place + area.Length + 1] ^= 1;
        File.WriteAllBytes(PathOf(recipe), file);
    }

    [Fact]
    public void KeepsExactlyTheSameSamples() {
        byte[] wav = Keep(Recipe);
        // However it is laid out, as the two ways of reading a script differ in that.
        byte[] kept = store.TryRead(Recipe.Replace("{ ", "{\n   "), false);
        Assert.True(DataOf(wav).SequenceEqual(DataOf(kept)));
        Assert.Null(store.TryRead(Recipe, true));
    }

    // A copy for another computer must have the bundled audio, even before it was played.
    // Once the user makes a new variation the copy must have that one instead.
    [Fact]
    public void PortableCopyUsesTheSameSoundAsPlayback() {
        string user = Directory.CreateDirectory(Path.Combine(folder, "user")).FullName;
        var sounds = new SynthStore(user, folder);
        Keep(Recipe);
        sounds.Add(folder, [Recipe]);
        Assert.Empty(Directory.GetFiles(user));
        Assert.Equal(PathOf(Recipe), Assert.Single(sounds.FindPaths([Recipe])));

        sounds.Renew(Recipe);
        Assert.Empty(sounds.FindPaths([Recipe]));
        sounds.Write(Recipe, false, new short[4800]);
        string path = Assert.Single(sounds.FindPaths([Recipe, Recipe]));
        Assert.Equal(user, Path.GetDirectoryName(path));
        Assert.Equal(new SynthStore(user).TryRead(Recipe, false), sounds.TryRead(Recipe, false));
    }

    // It has a part for each instrument, and both use what the other instruments do.
    [Theory]
    [InlineData("shared")]
    [InlineData("instruments")]
    [InlineData("samples")]
    [InlineData("winds")]
    public void ReplacesWhatIsOutOfDate(string area) {
        Keep(Recipe);
        MakeOutOfDate(Recipe, area);
        Assert.Null(store.TryRead(Recipe, false));
        Keep(Recipe);
        Assert.NotNull(store.TryRead(Recipe, false));
        Assert.Single(Directory.GetFiles(folder));
    }

    [Fact]
    public void MakesADamagedSoundAgain() {
        Keep(Recipe);
        byte[] file = File.ReadAllBytes(PathOf(Recipe));
        File.WriteAllBytes(PathOf(Recipe), file[..(file.Length / 2)]);
        Assert.Null(store.TryRead(Recipe, false));
        var sounds = new SoundCache(store: store);
        Assert.True(sounds.Get(Recipe).Seconds > 1);
    }

    // Speech was paid for, and the other files may be anything.
    [Fact]
    public void DeletesOnlySoundsThatAreOutOfDate() {
        const string other = "[drums, kick]";
        Keep(Recipe);
        Keep(other);
        MakeOutOfDate(other, "drums");
        string speech = Path.Combine(folder, new string('a', 64) + ".mp3");
        string own = Path.Combine(folder, "own.flac");
        File.WriteAllText(speech, "");
        File.WriteAllText(own, "");
        string settings = Path.Combine(folder, "settings");
        store.DeleteOutOfDate(settings);
        Assert.Equal(new[] { PathOf(Recipe), speech, own }.Order(),
                     Directory.GetFiles(folder).Order());

        // Delete ALL Takes has all the sounds, but not what isn't the app's.
        var speeches = new SpeechCache(null, folder);
        Assert.Equal(1, speeches.MeasureSounds().Count);
        speeches.DeleteAll(SynthStore.FileNames([Recipe]).ToHashSet());
        Assert.True(File.Exists(PathOf(Recipe)));
        speeches.DeleteAll();
        Assert.Equal([own], Directory.GetFiles(folder));
    }
}
