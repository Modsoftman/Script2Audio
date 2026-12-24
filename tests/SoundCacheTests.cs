// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for keeping decoded sounds.

using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

public sealed class SoundCacheTests: IDisposable {
    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    // Writes a sound of "seconds", of which each takes 88200 bytes, and returns its path.
    string Write(string name, double seconds) {
        string path = Path.Combine(folder, name);
        File.WriteAllBytes(path, Tones.Wav(400, seconds));
        return path;
    }

    [Fact]
    public async Task DecodesAFileOnlyOnce() {
        var cache = new SoundCache();
        string path = Write("a", 1);
        DecodedSound[] sounds = await Task.WhenAll(
            Enumerable.Range(0, 8).Select(_ => Task.Run(() => cache.Get(path))));
        Assert.Single(sounds.Distinct());
        Assert.Same(sounds[0], cache.Get(path));
    }

    [Fact]
    public void DecodesAFileThatHasChangedAgain() {
        var cache = new SoundCache();
        string path = Write("a", 1);
        Assert.Equal(1, cache.Get(path).Seconds, 6);
        Write("a", 2);
        Assert.Equal(2, cache.Get(path).Seconds, 6);

        // This has the same size.
        DecodedSound last = cache.Get(path);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
        Assert.NotSame(last, cache.Get(path));
    }

    [Fact]
    public void ForgetsTheSoundsThatWereUsedLongestAgo() {
        var cache = new SoundCache(mostBytes: 200_000);
        string a = Write("a", 1), b = Write("b", 1), c = Write("c", 1), big = Write("big", 5);
        DecodedSound first = cache.Get(a), second = cache.Get(b);
        Assert.Same(first, cache.Get(a));
        cache.Get(c); // there is only room for two
        Assert.Same(first, cache.Get(a));
        Assert.NotSame(second, cache.Get(b));

        // The last is kept even if there isn't room for it.
        Assert.Same(cache.Get(big), cache.Get(big));
        Assert.NotSame(first, cache.Get(a));
    }

    // What nobody waits for any more is stopped, which mustn't keep it from being made later.
    [Fact]
    public void MakesARecipeThatWasCancelledAgain() {
        var cache = new SoundCache();
        const string recipe = "[piano, C4]";
        Assert.ThrowsAny<OperationCanceledException>(
            () => cache.Get(recipe, cancel: new CancellationToken(canceled: true)));
        Assert.True(cache.Get(recipe).Seconds > 0);
    }

    // A file can be fixed, or have been in use by another app.
    [Fact]
    public void TriesAFileThatFailedAgain() {
        var cache = new SoundCache();
        string path = Path.Combine(folder, "a");
        Assert.Contains("There is no file",
                        Assert.Throws<InvalidDataException>(() => cache.Get(path)).Message);
        Write("a", 1);
        using(File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
            Assert.Throws<IOException>(() => cache.Get(path));
        }
        Assert.Equal(1, cache.Get(path).Seconds, 6);
    }
}
