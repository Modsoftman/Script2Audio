// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for keeping decoded sounds.

using System;
using System.IO;
using System.Threading;
using Xunit;

public sealed class SoundCacheTests: IDisposable {
    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    // Writes a sound, of which each second takes 88200 bytes, and returns its path.
    string Write(string name, double seconds) {
        string path = Path.Combine(folder, name);
        File.WriteAllBytes(path, Tones.Wav(400, seconds));
        return path;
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

    // What nobody waits for any more is stopped, which mustn't keep it from being made later.
    [Fact]
    public void MakesARecipeThatWasCancelledAgain() {
        var cache = new SoundCache();
        const string recipe = "[piano, C4]";
        Assert.ThrowsAny<OperationCanceledException>(
            () => cache.Get(recipe, cancel: new CancellationToken(canceled: true)));
        Assert.True(cache.Get(recipe).Seconds > 0);
    }
}
