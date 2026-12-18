// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Finds out whether a newer version of script2audio has been released on GitHub, and downloads
// its setup, which upgrades the installed copy in place. It remembers when it last looked, so
// that the GUI and the command line app each look at most once a day, and a version that the user
// chose to skip.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;


// UPDATE
// A release that is newer than the running copy: its "Version", its release "Notes", the "Page"
// that shows it on GitHub, and the address and file name of its setup, "SetupUrl" and
// "SetupName", which are null if it has none.
//
public record Update(Version Version, string Notes, string Page, string SetupUrl,
                     string SetupName);


// UPDATE CHECK
// Asks GitHub for the latest release, which leaves out drafts and prereleases, and compares its
// tag, such as v1.2.0, with the version that is running. What it remembers is kept in a file
// next to the saved TaskAGI key. Losing that file only means looking again, so it is never an
// error that it can't be read or written.
//
public class UpdateCheck {
    public const string Repository = "Modsoftman/Script2Audio";
    public const string ReleasesPage = "https://github.com/" + Repository + "/releases";
    const string LatestUrl = "https://api.github.com/repos/" + Repository + "/releases/latest";

    // The setup that the build makes is named Script2Audio-Setup-<version>-win-x64.exe.
    const string SetupPrefix = "Script2Audio-Setup-";
    const string SetupExtension = ".exe";

    // A file in the installed folder that only the setup puts there.
    const string Uninstaller = "unins000.exe";

    const string FileName = "update.txt";
    const string GuiCheckedVariable = "CHECKED";
    const string CliCheckedVariable = "CLI_CHECKED";
    const string SkippedVariable = "SKIPPED";

    // How often each app looks by itself.
    public static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    readonly HttpClient http;
    readonly string path;
    readonly string checkedVariable;


    // CONSTRUCTOR
    // Asks GitHub through "http" whether there is a version newer than "current", and keeps what
    // it remembers in "settingsFolder". "isCli" is whether it is for the command line app, which
    // remembers when it last looked apart from the GUI. Otherwise, using it every day would keep
    // the GUI from ever offering to install an update.
    //
    public UpdateCheck(HttpClient http,
                       Version    current,
                       string     settingsFolder,
                       bool       isCli = false) {
        this.http = http;
        Current = Normalize(current);
        path = Path.Combine(settingsFolder, FileName);
        checkedVariable = isCli ? CliCheckedVariable : GuiCheckedVariable;
    }

    // The real one, for the version that is running, in the folder that ApiKey.Default saves the
    // key in. "isCli" is as for the constructor.
    public static UpdateCheck Default(HttpClient http, bool isCli = false) => new UpdateCheck(
        http, typeof(UpdateCheck).Assembly.GetName().Version,
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                                               Environment.SpecialFolderOption.Create),
                     "script2audio"), isCli);

    // The version that is running, as major.minor.patch.
    public Version Current { get; }


    // IS INSTALLED
    // Returns whether the program in "folder" was put there by the setup, so that running a newer
    // setup would replace it. A copy that was built from the source wouldn't be.
    //
    public static bool IsInstalled(string folder) {
        return File.Exists(Path.Combine(folder, Uninstaller));
    }


    // IS FAILURE
    // Returns whether "ex" is one of the ways that checking or downloading can fail, which are
    // worth telling the user about but not stopping for.
    //
    public static bool IsFailure(Exception ex) {
        return ex is HttpRequestException or TaskCanceledException or JsonException
                  or InvalidDataException or IOException or UnauthorizedAccessException;
    }


    // IS DUE
    // Returns whether a day has passed since this app last asked GitHub, as of "now", or it never
    // did. A time in the future means the clock has been changed, so it is due then too.
    //
    public bool IsDue(DateTime now) {
        string text = Read(checkedVariable);
        if(!DateTime.TryParse(text, CultureInfo.InvariantCulture,
                              DateTimeStyles.RoundtripKind, out DateTime last)) {
            return true;
        }
        TimeSpan since = now.ToUniversalTime() - last.ToUniversalTime();
        return since < TimeSpan.Zero || since >= Interval;
    }


    // IS SKIPPED
    // Returns whether the user chose to skip "update", so that it isn't offered by itself again.
    // A later version still is.
    //
    public bool IsSkipped(Update update) {
        return Version.TryParse(Read(SkippedVariable), out Version skipped) &&
               Normalize(skipped) == update.Version;
    }


    // SKIP
    // Remembers that the user doesn't want "update", so that it is offered again only when asked
    // for.
    //
    public void Skip(Update update) => Write(SkippedVariable, update.Version.ToString(3));


    // CHECK ASYNC
    // Asks GitHub for the latest release, and remembers that it did at "now". Returns it if it is
    // newer than Current, or null if it isn't or there isn't one. Throws if GitHub can't be
    // reached, or says something that can't be understood.
    //
    public async Task<Update> CheckAsync(DateTime now, CancellationToken cancel = default) {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestUrl);
        // GitHub refuses requests without a User-Agent.
        request.Headers.UserAgent.ParseAdd("script2audio");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using HttpResponseMessage response = await http.SendAsync(request, cancel);
        // There is no release yet.
        if(response.StatusCode == HttpStatusCode.NotFound) {
            Write(checkedVariable, now.ToUniversalTime().ToString("o"));
            return null;
        }
        if(!response.IsSuccessStatusCode) {
            throw new HttpRequestException(
                $"GitHub answered {(int)response.StatusCode} {response.ReasonPhrase}.");
        }
        string json = await response.Content.ReadAsStringAsync(cancel);
        Update latest = Parse(json);
        Write(checkedVariable, now.ToUniversalTime().ToString("o"));
        return latest.Version > Current ? latest : null;
    }


    // PARSE
    // Returns the release that GitHub describes in "json". Throws if it isn't a release, or its
    // tag isn't a version number.
    //
    static Update Parse(string json) {
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement release = document.RootElement;
        string tag = GetString(release, "tag_name") ??
                     throw new InvalidDataException("The latest release has no tag.");
        if(!Version.TryParse(tag.TrimStart('v', 'V'), out Version version)) {
            throw new InvalidDataException($"The latest release's tag, {tag}, isn't a version.");
        }

        string setupUrl = null, setupName = null;
        if(release.TryGetProperty("assets", out JsonElement assets) &&
           assets.ValueKind == JsonValueKind.Array) {
            JsonElement setup = assets.EnumerateArray().FirstOrDefault(asset =>
                GetString(asset, "name") is string name &&
                name.StartsWith(SetupPrefix, StringComparison.OrdinalIgnoreCase) &&
                name.EndsWith(SetupExtension, StringComparison.OrdinalIgnoreCase));
            if(setup.ValueKind == JsonValueKind.Object) {
                setupName = Path.GetFileName(GetString(setup, "name"));
                setupUrl = GetString(setup, "browser_download_url");
                if(setupUrl is null) setupName = null;
            }
        }
        return new Update(Normalize(version), GetString(release, "body") ?? "",
                          GetString(release, "html_url") ?? ReleasesPage, setupUrl, setupName);
    }

    static string GetString(JsonElement element, string name) {
        return element.ValueKind == JsonValueKind.Object &&
               element.TryGetProperty(name, out JsonElement value) &&
               value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }


    // DOWNLOAD ASYNC
    // Downloads the setup of "update" into "folder", telling "progress", if it isn't null, how
    // much of it has come, from 0 to 1, when that is known. Returns the path of the setup. Throws
    // if the update has no setup, it can't be downloaded or saved, or "cancel" is cancelled.
    //
    public async Task<string> DownloadAsync(Update            update,
                                            string            folder,
                                            IProgress<double> progress,
                                            CancellationToken cancel = default) {
        if(update.SetupUrl is null) {
            throw new InvalidDataException("The release has no setup to download.");
        }
        Directory.CreateDirectory(folder);
        string setup = Path.Combine(folder, update.SetupName);
        string partial = setup + ".part";

        using var request = new HttpRequestMessage(HttpMethod.Get, update.SetupUrl);
        request.Headers.UserAgent.ParseAdd("script2audio");
        using HttpResponseMessage response = await http.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, cancel);
        if(!response.IsSuccessStatusCode) {
            throw new HttpRequestException(
                $"GitHub answered {(int)response.StatusCode} {response.ReasonPhrase}.");
        }
        long? length = response.Content.Headers.ContentLength;
        try {
            await using(Stream source = await response.Content.ReadAsStreamAsync(cancel))
            await using(var target = new FileStream(partial, FileMode.Create, FileAccess.Write)) {
                var buffer = new byte[81920];
                long received = 0;
                int count;
                while((count = await source.ReadAsync(buffer, cancel)) > 0) {
                    await target.WriteAsync(buffer.AsMemory(0, count), cancel);
                    received += count;
                    if(length > 0) progress?.Report(Math.Min(1, (double)received / length.Value));
                }
            }
            // Only a whole setup gets its real name, so that half of one is never run.
            File.Move(partial, setup, overwrite: true);
        } finally {
            if(File.Exists(partial)) File.Delete(partial);
        }
        return setup;
    }


    // NORMALIZE
    // Returns "version" as major.minor.patch, so that 1.2 and 1.2.0.0 are both 1.2.0.
    //
    static Version Normalize(Version version) {
        return new Version(version.Major, version.Minor, Math.Max(version.Build, 0));
    }


    // READ
    // Returns the value of "variable" in the file, or null if it has none or can't be read.
    //
    string Read(string variable) {
        try {
            if(!File.Exists(path)) return null;
            foreach(string line in File.ReadLines(path)) {
                int equals = line.IndexOf('=');
                if(equals >= 0 && line[..equals].Trim() == variable) {
                    return line[(equals + 1)..].Trim();
                }
            }
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            // It is only a reminder.
        }
        return null;
    }


    // WRITE
    // Sets "variable" to "value" in the file, keeping the other values. Does nothing if the file
    // can't be written, as it is only a reminder.
    //
    void Write(string variable, string value) {
        try {
            string[] others = File.Exists(path)
                ? File.ReadLines(path).Where(line => !line.StartsWith(variable + "=")).ToArray()
                : [];
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, string.Join("", others.Select(line => line + "\n")) +
                                    $"{variable}={value}\n");
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            // Next time it looks again.
        }
    }
}
