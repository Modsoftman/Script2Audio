// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for finding and saving the TaskAGI key, with made-up keys in temporary folders.

using System;
using System.IO;
using Xunit;

public sealed class ApiKeyTests: IDisposable {
    readonly string folder = Directory.CreateTempSubdirectory("script2audio").FullName;

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    string SavedFolder => Path.Combine(folder, "saved");

    ApiKey Keys(string fromEnvironment = null) {
        return new ApiKey(fromEnvironment, SavedFolder, folder);
    }

    [Theory]
    [InlineData("HYPERVOICE_KEY=abc=1", "abc=1")]
    [InlineData("# My key\r\nOTHER=x\r\n HYPERVOICE_KEY = \"abc\" \r\n", "abc")]
    [InlineData("#HYPERVOICE_KEY=abc", null)]
    [InlineData("HYPERVOICE_KEY=", null)]
    [InlineData("", null)]
    public void ReadsTheFile(string contents, string expected) {
        File.WriteAllText(Path.Combine(folder, "env.dev"), contents);
        Assert.Equal(expected, Keys().Find());
    }

    [Fact]
    public void SavesTheKeyForLaterRuns() {
        File.WriteAllText(Path.Combine(folder, "env.dev"), "HYPERVOICE_KEY=file");
        Keys().Save("first", 1);
        Keys().Save("2|b=c", 1);
        Assert.Equal("2|b=c", Keys().Find());
        Assert.Equal("2|b=c", Keys("environment").FindSaved());
        Assert.Equal("environment", Keys("environment").Find());

        Keys().Save("", 1);
        Keys().Save("", 1); // there is nothing left to remove
        Assert.Null(Keys().FindSaved());
        Assert.Equal("file", Keys().Find());
    }

    [Theory]
    [InlineData("a b")]
    [InlineData("a\nb")]
    [InlineData("clé")]
    [InlineData("\"a\"")]
    public void RefusesWhatCantBeAKey(string key) {
        Assert.Throws<ArgumentException>(() => Keys().Save(key, 1));
        Assert.False(Directory.Exists(SavedFolder));
    }
}
