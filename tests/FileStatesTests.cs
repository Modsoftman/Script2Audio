// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for remembering what is known about the files of sounds.

using System;
using System.IO;
using System.Threading;
using Xunit;

public sealed class FileStatesTests: IDisposable {
    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;

    string FilePath => Path.Combine(folder, "a.mp3");

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    [Fact]
    public void RemembersAFileUntilItIsForgotten() {
        File.WriteAllText(FilePath, "a");
        var files = new FileStates();
        DateTime? changed = files.GetChanged(FilePath);
        Assert.Equal(File.GetLastWriteTimeUtc(FilePath), changed);
        File.Delete(FilePath);
        Assert.Equal(changed, files.GetChanged(FilePath));
        files.Forget();
        Assert.Null(files.GetChanged(FilePath));
    }

    [Fact]
    public void RemembersThatThereIsNoFile() {
        var files = new FileStates();
        Assert.False(files.Exists(FilePath));
        File.WriteAllText(FilePath, "a");
        Assert.False(files.Exists(FilePath));
        files.Forget();
        Assert.True(files.Exists(FilePath));
    }

    [Fact]
    public void APathThatCantBeOneHasNoFile() {
        Assert.Null(new FileStates().GetChanged("a\0b"));
    }

    [Fact]
    public void SeesAChangeInTheFolderOfAFile() {
        File.WriteAllText(FilePath, "a");
        File.SetLastWriteTimeUtc(FilePath, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        using var files = new FileStates(watch: true);
        using var changed = new ManualResetEventSlim();
        files.Changed += changed.Set;
        Assert.Equal(2020, files.GetChanged(FilePath)?.Year);

        File.WriteAllText(FilePath, "b");
        Assert.True(changed.Wait(TimeSpan.FromSeconds(10)));
        Assert.NotEqual(2020, files.GetChanged(FilePath)?.Year);
    }
}
