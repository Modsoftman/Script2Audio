// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for keeping copies of unsaved changes, and finding those that were left behind.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

public sealed class RecoveryStoreTests: IDisposable {
    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;

    string Copies => Path.Combine(folder, "recovery");
    string ScriptPath => Path.Combine(folder, "a.s2a");

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    // Leaves a copy behind, as an app that crashes does.
    void LeaveBehind(string scriptPath, byte[] contents) {
        using var store = new RecoveryStore(Copies);
        Assert.True(store.Keep(scriptPath, contents));
    }

    [Fact]
    public void FindsWhatWasLeftBehind() {
        File.WriteAllBytes(ScriptPath, [1]);
        LeaveBehind(ScriptPath, [1, 2]);
        using var store = new RecoveryStore(Copies);
        using RecoveryCopy copy = Assert.Single(store.FindLeftBehind());
        Assert.Equal(ScriptPath, copy.ScriptPath);
        Assert.Equal([1, 2], File.ReadAllBytes(copy.File));
        Assert.True((DateTime.Now - copy.KeptAt).Duration() < TimeSpan.FromMinutes(1));
        // The script itself is never touched.
        Assert.Equal([1], File.ReadAllBytes(ScriptPath));
    }

    [Fact]
    public void AScriptThatWasNeverSavedHasNoPath() {
        LeaveBehind(null, [1]);
        using var store = new RecoveryStore(Copies);
        using RecoveryCopy copy = Assert.Single(store.FindLeftBehind());
        Assert.Null(copy.ScriptPath);
    }

    [Fact]
    public void KeepsOnlyTheLastCopy() {
        using(var store = new RecoveryStore(Copies)) {
            Assert.True(store.Keep(ScriptPath, [1]));
            Assert.True(store.Keep(ScriptPath, [2]));
            Assert.True(store.Keep(null, [3]));
            Assert.Empty(store.FindLeftBehind());
        }
        using var next = new RecoveryStore(Copies);
        using RecoveryCopy copy = Assert.Single(next.FindLeftBehind());
        Assert.Null(copy.ScriptPath);
        Assert.Equal([3], File.ReadAllBytes(copy.File));
    }

    [Fact]
    public void RemoveLeavesNothing() {
        using var store = new RecoveryStore(Copies);
        store.Remove();
        store.Keep(ScriptPath, [1]);
        store.Remove();
        Assert.Empty(Directory.GetFiles(Copies));
        Assert.True(store.Keep(ScriptPath, [1]));
        Assert.NotEmpty(Directory.GetFiles(Copies));
    }

    [Fact]
    public void AnAppThatIsRunningKeepsItsCopy() {
        using var running = new RecoveryStore(Copies);
        running.Keep(ScriptPath, [1]);
        using var store = new RecoveryStore(Copies);
        Assert.Empty(store.FindLeftBehind());
    }

    [Fact]
    public void ACopyIsOnlyOfferedByOneAppAtATime() {
        LeaveBehind(null, [1]);
        using var first = new RecoveryStore(Copies);
        using var second = new RecoveryStore(Copies);
        IReadOnlyList<RecoveryCopy> copies = first.FindLeftBehind();
        Assert.Empty(second.FindLeftBehind());
        copies.Single().Dispose();
        RecoveryCopy copy = Assert.Single(second.FindLeftBehind());
        RecoveryStore.Discard(copy);
        Assert.Empty(Directory.GetFiles(Copies));
    }

    [Fact]
    public void WhatWasSavedIsNotOffered() {
        File.WriteAllBytes(ScriptPath, [1]);
        LeaveBehind(ScriptPath, [1]);
        using var store = new RecoveryStore(Copies);
        Assert.Empty(store.FindLeftBehind());
        Assert.Empty(Directory.GetFiles(Copies));
    }

    [Fact]
    public void ADamagedPathStillGivesTheCopy() {
        LeaveBehind(ScriptPath, [1]);
        File.WriteAllText(Directory.GetFiles(Copies, "*.path").Single(), "a\0b");
        using var store = new RecoveryStore(Copies);
        Assert.Single(store.FindLeftBehind()).Dispose();
    }

    [Fact]
    public void AFolderThatCannotBeMadeIsNotAnError() {
        File.WriteAllText(Copies, "");
        using var store = new RecoveryStore(Copies);
        Assert.False(store.Keep(ScriptPath, [1]));
        Assert.Empty(store.FindLeftBehind());
        store.Remove();
    }

    [Fact]
    public void TheCrashLogLeavesOutMessages() {
        Exception error;
        try {
            throw new InvalidOperationException("the script's words", new IOException("more"));
        } catch(InvalidOperationException ex) {
            error = ex;
        }
        string path = CrashLog.Write(folder, error, new DateTime(2026, 1, 2, 3, 4, 5));
        Assert.Equal("crash-20260102-030405-000.txt", Path.GetFileName(path));
        string log = File.ReadAllText(path);
        Assert.Contains("System.InvalidOperationException", log);
        Assert.Contains("System.IO.IOException", log);
        Assert.Contains(nameof(TheCrashLogLeavesOutMessages), log);
        Assert.DoesNotContain("the script's words", log);
        Assert.DoesNotContain("more", log);

        File.WriteAllText(Copies, "");
        Assert.Null(CrashLog.Write(Copies, error, DateTime.Now));
    }
}
