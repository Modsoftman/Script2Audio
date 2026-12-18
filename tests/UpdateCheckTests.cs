// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for checking GitHub for a newer release, with a fake GitHub and temporary folders.

using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Xunit;

public sealed class UpdateCheckTests: IDisposable {
    static readonly DateTime Now = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);

    readonly string folder = Directory.CreateTempSubdirectory("script2audio").FullName;
    readonly FakeGitHub gitHub = new();

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    UpdateCheck Check(string current = "9.0.0") {
        return new UpdateCheck(new HttpClient(gitHub), Version.Parse(current),
                               Path.Combine(folder, "settings"));
    }

    [Fact]
    public async Task FindsANewerRelease() {
        Update update = await Check().CheckAsync(Now);
        Assert.Equal(new Version(9, 1, 0), update.Version);
        Assert.Equal("Plays faster.", update.Notes);
        Assert.Equal("https://github.com/Modsoftman/Script2Audio/releases/tag/v9.1.0",
                     update.Page);
        Assert.Equal(FakeGitHub.SetupUrl, update.SetupUrl);
        Assert.Equal("Script2Audio-Setup-9.1.0-win-x64.exe", update.SetupName);
    }

    [Theory]
    [InlineData("v9.0.0", "9.0.0")]
    [InlineData("v9.0", "9.0.0.0")]
    [InlineData("v8.9.9", "9.0.0")]
    [InlineData("v9.1.0", "9.1.0.0")]
    public async Task IgnoresAReleaseThatIsntNewer(string tag, string current) {
        gitHub.Tag = tag;
        Assert.Null(await Check(current).CheckAsync(Now));
    }

    [Fact]
    public async Task ThereMayBeNoReleaseYet() {
        gitHub.Tag = null;
        Assert.Null(await Check().CheckAsync(Now));
    }

    [Fact]
    public async Task AReleaseWithoutASetupStillHasItsPage() {
        gitHub.HasSetup = false;
        Update update = await Check().CheckAsync(Now);
        Assert.Null(update.SetupUrl);
        Assert.Null(update.SetupName);
        Assert.Contains("/releases/tag/v9.1.0", update.Page);
        await Assert.ThrowsAsync<InvalidDataException>(
            () => Check().DownloadAsync(update, folder, null));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{ "tag_name": "latest" }""")]
    [InlineData("""{ "name": "no tag" }""")]
    [InlineData("[]")]
    public async Task FailsForWhatIsntARelease(string json) {
        gitHub.Json = json;
        Exception ex = await Record.ExceptionAsync(() => Check().CheckAsync(Now));
        Assert.True(UpdateCheck.IsFailure(ex), ex.ToString());
    }

    [Fact]
    public async Task FailsWhenGitHubRefuses() {
        gitHub.Status = HttpStatusCode.Forbidden;
        Exception ex = await Record.ExceptionAsync(() => Check().CheckAsync(Now));
        Assert.IsType<HttpRequestException>(ex);
        Assert.Contains("403", ex.Message);
        Assert.True(Check().IsDue(Now));
    }

    [Fact]
    public async Task LooksOnceADay() {
        Assert.True(Check().IsDue(Now));
        await Check().CheckAsync(Now);
        Assert.False(Check().IsDue(Now.AddHours(23)));
        Assert.True(Check().IsDue(Now.AddDays(1)));
        // The clock was put back.
        Assert.True(Check().IsDue(Now.AddMinutes(-1)));
    }

    [Fact]
    public async Task RemembersASkippedVersion() {
        Update update = await Check().CheckAsync(Now);
        Assert.False(Check().IsSkipped(update));
        Check().Skip(update);
        Assert.True(Check().IsSkipped(update));
        // Skipping doesn't lose when it last looked.
        Assert.False(Check().IsDue(Now));

        gitHub.Tag = "v9.2.0";
        Assert.False(Check().IsSkipped(await Check().CheckAsync(Now)));
    }

    [Fact]
    public void ASettingsFileThatCantBeReadIsIgnored() {
        // A folder where the file should be can't be read or written.
        Directory.CreateDirectory(Path.Combine(folder, "settings", "update.txt"));
        Assert.True(Check().IsDue(Now));
        Check().Skip(new Update(new Version(9, 1, 0), "", "", null, null));
    }

    [Fact]
    public async Task DownloadsTheSetup() {
        Update update = await Check().CheckAsync(Now);
        var reports = new List<double>();
        string setup = await Check().DownloadAsync(update, Path.Combine(folder, "download"),
                                                   new Progress(reports));
        Assert.Equal(Path.Combine(folder, "download", "Script2Audio-Setup-9.1.0-win-x64.exe"),
                     setup);
        Assert.Equal(gitHub.Setup, File.ReadAllBytes(setup));
        Assert.Equal(1, reports[^1]);
        Assert.Single(Directory.GetFiles(Path.Combine(folder, "download")));
    }

    [Fact]
    public void KnowsAnInstalledCopy() {
        Assert.False(UpdateCheck.IsInstalled(folder));
        File.WriteAllText(Path.Combine(folder, "unins000.exe"), "");
        Assert.True(UpdateCheck.IsInstalled(folder));
    }

    // Reports straight away, unlike System.Progress, which posts them.
    sealed class Progress(List<double> reports): IProgress<double> {
        public void Report(double value) => reports.Add(value);
    }
}
