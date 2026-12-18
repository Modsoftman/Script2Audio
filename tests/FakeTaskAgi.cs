// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Stands in for TaskAGI, so that the tests need no key or network. It records each request and
// answers as docs/TASKAGI_API.md says the real service does.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// A request the fake service received. Authorization is null if it had none.
record SentRequest(string Method, string Url, string Authorization, string Body);

sealed class FakeTaskAgi: HttpMessageHandler {
    const string DefaultVoices = """
        {
          "voices": [
            {
              "id": 153, "name": "Amina", "gender": "Female", "language": "en",
              "age": "Middle Aged", "category": "library",
              "description": "Warm, inviting West African female voice",
              "sample": "https://taskagi.net/samples/Amina.mp3", "avatar": "",
              "tags": ["warm", "inviting"], "directable": false
            },
            {
              "id": 8, "name": "Rupert", "gender": "Male", "language": "en", "age": "Elderly",
              "sample": "https://taskagi.net/samples/Rupert.mp3", "directable": true
            },
            { "id": 7, "name": "Nadia", "directable": true }
          ],
          "standard": [{ "id": "af_alloy", "name": "Alloy" }],
          "clones": [
            {
              "id": "clone_Dad", "clone_id": 42, "name": "Dad", "type": "clone",
              "tier": "instant", "directable": false, "languages": [],
              "sample": "https://taskagi.net/samples/Dad.wav"
            }
          ]
        }
        """;

    const string TtsReply = """
        {
          "success": true,
          "audio_url": "https://taskagi.net/audio/1.mp3",
          "message": "OK"
        }
        """;

    // What the account has used, in the reply from /account.
    public double MinutesUsed { get; set; } = 17.25;

    string AccountReply => string.Create(CultureInfo.InvariantCulture, $$"""
        {
          "success": true,
          "user": { "id": 1, "name": "A", "created_at": "2026-12-16T12:53:47.000000Z" },
          "plan": { "id": 9, "name": "Lifetime", "minutes_limit": 300 },
          "usage": {
            "minutes_used": {{MinutesUsed}}, "remaining_minutes": {{300 - MinutesUsed}},
            "usage_percentage": 6
          }
        }
        """);

    public List<SentRequest> Requests { get; } = new();

    // Replies to give before the normal ones.
    public Queue<HttpResponseMessage> FirstReplies { get; } = new();

    // Holds back every reply until it is done.
    public Task Ready { get; set; } = Task.CompletedTask;

    // Called with each request when it arrives, before it is held back.
    public Action<SentRequest> Sent { get; set; }

    // The reply to /voices.
    public string Voices { get; set; } = DefaultVoices;

    // What every audio link downloads.
    public byte[] Audio { get; set; } = FakeMp3.Clip(frames: 2);

    public static HttpResponseMessage Reply(HttpStatusCode status, string body) {
        return new HttpResponseMessage(status) {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellation) {
        string url = request.RequestUri.ToString();
        string body = request.Content is null
            ? ""
            : await request.Content.ReadAsStringAsync(cancellation);
        Requests.Add(new SentRequest(request.Method.Method, url,
                                     request.Headers.Authorization?.ToString(), body));
        Sent?.Invoke(Requests[^1]);

        await Ready.WaitAsync(cancellation);
        if(FirstReplies.TryDequeue(out HttpResponseMessage reply)) return reply;
        return url switch {
            "https://taskagi.net/api/hypervoice/v5/voices" => Reply(HttpStatusCode.OK, Voices),
            "https://taskagi.net/api/hypervoice/v5/tts"    => Reply(HttpStatusCode.OK, TtsReply),
            "https://taskagi.net/api/hypervoice/v5/account" =>
                Reply(HttpStatusCode.OK, AccountReply),
            "https://taskagi.net/audio/1.mp3" or
            "https://taskagi.net/samples/Amina.mp3" or
            "https://taskagi.net/samples/Rupert.mp3"       =>
                new HttpResponseMessage { Content = new ByteArrayContent(Audio) },
            // A clone's sample is the recording it was made from, which is a WAV file.
            "https://taskagi.net/samples/Dad.wav"          =>
                new HttpResponseMessage { Content = new ByteArrayContent(Tones.Wav(400, 1)) },
            _                                              => Reply(HttpStatusCode.NotFound, "{}"),
        };
    }
}
