// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for calling TaskAGI: what is sent, and how failures are retried and reported.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

public class TaskAgiClientTests {
    readonly FakeTaskAgi server = new();
    readonly List<TimeSpan> waits = new(); // the waits asked for, which don't really happen
    readonly TaskAgiClient client;

    public TaskAgiClientTests() {
        client = new TaskAgiClient(new HttpClient(server), "key", (wait, _) => {
            waits.Add(wait);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task ReadsTheUsage() {
        AccountUsage usage = await client.GetUsageAsync();
        Assert.Equal(17.25, usage.MinutesUsed);
        Assert.Equal(282.75, usage.MinutesRemaining);

        server.FirstReplies.Enqueue(FakeTaskAgi.Reply(HttpStatusCode.OK, "{}"));
        await Assert.ThrowsAsync<TaskAgiException>(() => client.GetUsageAsync());
    }

    [Fact]
    public async Task GeneratesAndDownloadsSpeech() {
        byte[] audio = await client.GenerateSpeechAsync("Où es-tu?", "Hélène");

        Assert.Equal(server.Audio, audio);
        Assert.Equal(["POST", "GET"], server.Requests.Select(r => r.Method));
        JsonElement body = JsonDocument.Parse(server.Requests[0].Body).RootElement;
        Assert.Equal(["text", "voice"], body.EnumerateObject().Select(p => p.Name));
        Assert.Equal("Où es-tu?", body.GetProperty("text").GetString());
        Assert.Equal("Hélène", body.GetProperty("voice").GetString());
    }

    [Fact]
    public async Task SendsSpeedAndLanguage() {
        await client.GenerateSpeechAsync("Hi.", "Amina", 0.9, "en");
        Assert.Equal("""{"text":"Hi.","voice":"Amina","speed":0.9,"language":"en"}""",
                     server.Requests[0].Body);
    }

    [Fact]
    public async Task SendsTheKeyToTheApiButNotWhenDownloading() {
        await client.GenerateSpeechAsync("Hi.", "Amina");
        Assert.Equal(["Bearer key", null], server.Requests.Select(r => r.Authorization));
    }

    [Fact]
    public async Task DownloadsSamplesWithoutTheKey() {
        VoiceList voices = await client.GetVoicesAsync();
        Assert.Equal(server.Audio, await client.DownloadSampleAsync(voices.Voices[0].Sample));
        Assert.Equal(["Bearer key", null], server.Requests.Select(r => r.Authorization));
        await Assert.ThrowsAsync<TaskAgiException>(() => client.DownloadSampleAsync(null));
        await Assert.ThrowsAsync<TaskAgiException>(
            () => client.DownloadSampleAsync("file:///C:/a.mp3"));
    }

    // TaskAGI gives a clone's id as what to send, and its number separately. A script may use
    // either, or its name.
    [Fact]
    public async Task ReadsAClone() {
        VoiceList voices = await client.GetVoicesAsync();
        ClonedVoice dad = Assert.Single(voices.Clones);
        Assert.Equal("clone_Dad", dad.Voice);
        Assert.All(new[] { "clone_Dad", "clone_42" }, voice => Assert.True(dad.IsCalled(voice)));
        Assert.False(dad.IsCalled("clone_clone_Dad"));

        VoiceChoice choice = VoiceChoice.FromList(voices).Single(c => c.Name == "Dad");
        Assert.Equal(("clone_Dad", "Clone", "https://taskagi.net/samples/Dad.wav"),
                     (choice.Voice, choice.Type, choice.Sample));
        Assert.True(choice.SpeaksAnyLanguage);
    }

    // The first wait is what the service asks for, and the second is the client's own.
    [Fact]
    public async Task RetriesTemporaryFailures() {
        HttpResponseMessage limited = FakeTaskAgi.Reply(HttpStatusCode.TooManyRequests, "{}");
        limited.Headers.Add("Retry-After", "7");
        server.FirstReplies.Enqueue(limited);
        server.FirstReplies.Enqueue(FakeTaskAgi.Reply(HttpStatusCode.BadGateway, "{}"));

        Assert.Equal(server.Audio, await client.GenerateSpeechAsync("Hi.", "Amina"));
        Assert.Equal([TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(4)], waits);
    }

    [Fact]
    public async Task GivesUpAfterFourAttempts() {
        for(int i = 0; i < 10; i++) {
            server.FirstReplies.Enqueue(
                FakeTaskAgi.Reply(HttpStatusCode.InternalServerError, "<html>"));
        }

        var ex = await Assert.ThrowsAsync<TaskAgiException>(() => client.GetVoicesAsync());
        Assert.Contains("HTTP 500", ex.Message);
        Assert.Equal(4, server.Requests.Count);
    }

    [Fact]
    public async Task DoesNotRetryPermanentFailures() {
        server.FirstReplies.Enqueue(FakeTaskAgi.Reply(
            HttpStatusCode.Unauthorized, """{ "message": "Unauthenticated." }"""));

        var ex = await Assert.ThrowsAsync<TaskAgiException>(() => client.GetVoicesAsync());
        Assert.Contains("Unauthenticated.", ex.Message);
        Assert.Single(server.Requests);
    }

    [Fact]
    public async Task ReportsAReplyWithoutAudio() {
        server.FirstReplies.Enqueue(FakeTaskAgi.Reply(
            HttpStatusCode.OK, """{ "success": false, "message": "Try later." }"""));

        var ex = await Assert.ThrowsAsync<TaskAgiException>(
            () => client.GenerateSpeechAsync("Hi.", "Amina"));
        Assert.Contains("Try later.", ex.Message);
    }
}
