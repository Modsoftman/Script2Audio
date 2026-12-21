// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Stands in for GitHub's releases, so that the tests of update checks need no network.

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

sealed class FakeGitHub: HttpMessageHandler {
    public const string SetupUrl =
        "https://github.com/Modsoftman/Script2Audio/releases/download/v9.1.0/" +
        "Script2Audio-Setup-9.1.0-win-x64.exe";

    // What the latest release's tag is, or null if there is no release.
    public string Tag { get; set; } = "v9.1.0";

    // Whether the release has a setup attached.
    public bool HasSetup { get; set; } = true;

    // What answers the request for the latest release instead, if it isn't null.
    public HttpStatusCode? Status { get; set; }
    public string Json { get; set; }

    // What the answer waits for, such as to be slow.
    public Task Delay { get; set; } = Task.CompletedTask;

    // What the list of every release says, from the newest, which GitHub doesn't promise. It has
    // a prerelease and a tag that isn't a version, which are left out.
    public string ReleasesJson { get; set; } = """
        [
          { "tag_name": "v9.0.0", "html_url": "https://github.com/x/9.0.0",
            "published_at": "2026-12-01T10:00:00Z", "body": "## New\n\n- **Loops** play." },
          { "tag_name": "v9.2.0-beta", "prerelease": true, "body": "Not yet." },
          { "tag_name": "v9.1.0", "html_url": "https://github.com/x/9.1.0",
            "published_at": "2026-12-10T10:00:00Z", "body": "Plays faster." },
          { "tag_name": "nightly", "body": "Not a version." },
          { "tag_name": "v8.0", "body": "" }
        ]
        """;

    // What the setup is.
    public byte[] Setup { get; set; } = Encoding.ASCII.GetBytes("MZ setup");

    public List<string> Requests { get; } = new();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                                                                 CancellationToken  cancel) {
        string url = request.RequestUri.ToString();
        Requests.Add(url);
        await Delay.WaitAsync(cancel);
        if(!request.Headers.UserAgent.ToString().Contains("script2audio")) {
            return new HttpResponseMessage(HttpStatusCode.Forbidden);
        }
        if(url.EndsWith("/repos/Modsoftman/Script2Audio/releases?per_page=100")) {
            if(Status is HttpStatusCode failure) return new HttpResponseMessage(failure);
            return new HttpResponseMessage(HttpStatusCode.OK) {
                Content = new StringContent(ReleasesJson, Encoding.UTF8, "application/json"),
            };
        }
        if(url == SetupUrl) {
            return new HttpResponseMessage(HttpStatusCode.OK) {
                Content = new ByteArrayContent(Setup),
            };
        }
        if(!url.EndsWith("/repos/Modsoftman/Script2Audio/releases/latest")) {
            throw new HttpRequestException($"Nothing fake is at {url}.");
        }
        if(Status is HttpStatusCode status) {
            return new HttpResponseMessage(status);
        }
        if(Tag is null && Json is null) {
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
        string asset = HasSetup ? $$"""
            {
              "name": "Script2Audio-Setup-9.1.0-win-x64.exe",
              "browser_download_url": "{{SetupUrl}}"
            }
            """ : """{ "name": "notes.txt", "browser_download_url": "https://x/notes.txt" }""";
        string json = Json ?? $$"""
            {
              "tag_name": "{{Tag}}",
              "html_url": "https://github.com/Modsoftman/Script2Audio/releases/tag/{{Tag}}",
              "body": "Plays faster.",
              "assets": [{{asset}}]
            }
            """;
        return new HttpResponseMessage(HttpStatusCode.OK) {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
    }
}
