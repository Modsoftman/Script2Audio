// SPDX-License-Identifier: MIT
//
// Tests for finding the TaskAGI key, with made-up keys in a temporary folder.

using System;
using System.IO;
using Xunit;

public sealed class ApiKeyTests: IDisposable {
    readonly string folder = Directory.CreateTempSubdirectory("script2audio").FullName;

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    [Theory]
    [InlineData("HYPERVOICE_KEY=abc=1", "abc=1")]
    [InlineData("# My key\r\nOTHER=x\r\n HYPERVOICE_KEY = \"abc\" \r\n", "abc")]
    [InlineData("#HYPERVOICE_KEY=abc", null)]
    [InlineData("HYPERVOICE_KEY=", null)]
    [InlineData("", null)]
    public void ReadsTheFile(string contents, string expected) {
        File.WriteAllText(Path.Combine(folder, "env.dev"), contents);
        Assert.Equal(expected, ApiKey.Find(null, folder));
    }

    [Fact]
    public void PrefersTheEnvironmentVariable() {
        File.WriteAllText(Path.Combine(folder, "env.dev"), "HYPERVOICE_KEY=file");
        Assert.Equal("environment", ApiKey.Find("environment", folder));
        Assert.Equal("file", ApiKey.Find("", folder));
    }

    [Fact]
    public void ReturnsNullWithoutAFile() {
        Assert.Null(ApiKey.Find(null, folder));
    }
}
