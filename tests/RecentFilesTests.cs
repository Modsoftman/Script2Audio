// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for remembering the scripts that were opened last.

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

public sealed class RecentFilesTests: IDisposable {
    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    [Fact]
    public void ListsEachScriptOnceWithTheLastFirst() {
        var recent = new RecentFiles(folder);
        recent.Add(@"C:\a=b.s2a");
        recent.Add(@"C:\é.s2a");
        recent.Add(@"C:\A=B.s2a");
        Assert.Equal([@"C:\A=B.s2a", @"C:\é.s2a"], new RecentFiles(folder).Read());
    }

    [Fact]
    public void ForgetsTheOldest() {
        var recent = new RecentFiles(folder);
        for(int i = 0; i <= RecentFiles.Limit; i++) recent.Add($"{i}.s2a");
        Assert.Equal(Enumerable.Range(1, RecentFiles.Limit).Reverse().Select(i => $"{i}.s2a"),
                     recent.Read());
    }

    [Fact]
    public async Task LeavesOutAScriptOnlyWhileItIsMissing() {
        string kept = Path.Combine(folder, "kept.s2a"), moved = Path.Combine(folder, "moved.s2a");
        File.WriteAllText(kept, "T");
        var recent = new RecentFiles(folder);
        recent.Add(kept);
        recent.Add(moved);
        Assert.Equal([kept], await recent.FindAsync(TimeSpan.FromMinutes(1)));
        File.WriteAllText(moved, "T");
        Assert.Equal([moved, kept], await recent.FindAsync(TimeSpan.FromMinutes(1)));
    }
}
