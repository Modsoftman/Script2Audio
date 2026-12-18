// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Calls TaskAGI's text-to-speech API. docs/TASKAGI_API.md describes how it behaves, and is
// where the limits, the statuses worth retrying and the shape of each reply come from.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;


// TASK AGI EXCEPTION
// Speech could not be generated: a request failed, or its reply couldn't be used. The message
// is written to be shown to the user.
//
public class TaskAgiException: Exception {
    // CONSTRUCTOR
    // "message" says what went wrong, and "inner" is the exception behind it, if there is one.
    //
    public TaskAgiException(string message, Exception inner = null): base(message, inner) {
    }

    // Whether it failed because TaskAGI doesn't accept the key.
    public bool IsWrongKey { get; init; }
}


// VOICE LIST
// The reply from GET /voices. Standard and Clones are null if the reply leaves them out.
//
public record VoiceList(IReadOnlyList<LibraryVoice>  Voices,
                        IReadOnlyList<StandardVoice> Standard,
                        IReadOnlyList<ClonedVoice>   Clones);


// LIBRARY VOICE
// A voice that is chosen by its name. Directable is whether it accepts moods in the writer's
// own words. Language is a code, such as "en", and Sample is the address of a recording. The
// rest only describe the voice, and are null if the reply leaves them out.
//
public record LibraryVoice(string                Name,
                           bool?                 Directable,
                           string                Gender = null,
                           string                Language = null,
                           string                Age = null,
                           string                Category = null,
                           string                Description = null,
                           IReadOnlyList<string> Tags = null,
                           string                Sample = null);


// STANDARD VOICE
// One of the simpler voices. Scripts can't use them, so they are read only to say so.
//
public record StandardVoice(string Id);


// CLONED VOICE
// A voice the user has saved. TaskAGI gives an Id such as "clone_DAP", which is what to send, but
// its documents say a number, so Id may be either. CloneId is the number that deletes it. Sample
// is the address of the recording it was made from, and Languages are codes, such as "en", which
// are empty when it can speak any. The rest may be missing.
//
public record ClonedVoice(JsonElement           Id,
                          string                Name,
                          bool?                 Directable,
                          [property: JsonPropertyName("clone_id")]
                          JsonElement           CloneId = default,
                          string                Tier = null,
                          IReadOnlyList<string> Languages = null,
                          string                Sample = null) {

    // VOICE
    // Returns what a script calls this voice, which is what TaskAGI is sent: the Id if it is a
    // string, and otherwise "clone_" and the number.
    //
    public string Voice => Id.ValueKind == JsonValueKind.String ? Id.GetString() : $"clone_{Id}";


    // IS CALLED
    // Returns true if "voice", from a script, names this clone: as its Voice, or as "clone_" and
    // its name or either of its numbers.
    //
    public bool IsCalled(string voice) {
        return new[] { Voice, $"clone_{Name}", $"clone_{CloneId}" }.Contains(voice);
    }
}


// TASK AGI CLIENT
// Lists the voices, generates speech and reads the account's usage, retrying the failures that
// are likely to pass.
//
public class TaskAgiClient {
    const string BaseUrl = "https://taskagi.net/api/hypervoice/v5";
    const int MaxAttempts = 4;

    static readonly JsonSerializerOptions Json =
        new JsonSerializerOptions(JsonSerializerDefaults.Web) {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };

    readonly HttpClient http;
    readonly string apiKey;
    readonly Func<TimeSpan, CancellationToken, Task> delay;


    // CONSTRUCTOR
    // Sends requests with "http", using the TaskAGI key "apiKey". "delay" waits before a
    // retry; the tests pass their own, so that they don't really wait.
    //
    public TaskAgiClient(HttpClient                              http,
                         string                                  apiKey,
                         Func<TimeSpan, CancellationToken, Task> delay = null) {
        this.http = http;
        this.apiKey = apiKey;
        this.delay = delay ?? Task.Delay;
    }


    // GET VOICES ASYNC
    // Returns the voices this key can use. "cancellation" stops the request. Throws if the
    // request fails or the reply has no voices in it.
    //
    public async Task<VoiceList> GetVoicesAsync(CancellationToken cancellation = default) {
        byte[] body = await SendAsync(() => ApiRequest(HttpMethod.Get, "/voices"), cancellation);
        VoiceList list = Deserialize<VoiceList>(body);
        if(list.Voices is null) {
            throw new TaskAgiException("TaskAGI's reply had no list of voices.");
        }
        return list;
    }


    // GET USAGE ASYNC
    // Returns how much of the account's plan is used. Asking uses none of it. "cancellation"
    // stops the request. Throws if the request fails or the reply doesn't have the minutes.
    //
    public async Task<AccountUsage> GetUsageAsync(CancellationToken cancellation = default) {
        byte[] body = await SendAsync(() => ApiRequest(HttpMethod.Get, "/account"), cancellation);
        AccountReply reply = Deserialize<AccountReply>(body);
        if(reply.Usage?.MinutesUsed is not double used ||
           reply.Usage.RemainingMinutes is not double remaining) {
            throw new TaskAgiException("TaskAGI's reply didn't have the minutes used.");
        }
        return new AccountUsage(used, remaining);
    }


    // GENERATE SPEECH ASYNC
    // Has "voice" speak "text", and downloads the result. "speed" and "language" are left out of
    // the request if they are null. "cancellation" stops the requests. Returns the MP3 file.
    // Throws if either request fails or the reply has no audio.
    //
    public async Task<byte[]> GenerateSpeechAsync(string            text,
                                                  string            voice,
                                                  double?           speed = null,
                                                  string            language = null,
                                                  CancellationToken cancellation = default) {
        byte[] body = await SendAsync(() => {
            HttpRequestMessage request = ApiRequest(HttpMethod.Post, "/tts");
            request.Content = JsonContent.Create(new { text, voice, speed, language },
                                                 options: Json);
            return request;
        }, cancellation);

        TtsReply reply = Deserialize<TtsReply>(body);
        if(!Uri.TryCreate(reply.AudioUrl, UriKind.Absolute, out Uri audioUrl)) {
            throw new TaskAgiException(
                $"TaskAGI didn't return any audio. {reply.Message}".TrimEnd());
        }
        return await DownloadAsync(audioUrl, cancellation);
    }


    // DOWNLOAD SAMPLE ASYNC
    // Returns the recording of a voice at "address", the Sample in the list of voices, as an
    // MP3 file. Nothing is generated for this. "cancellation" stops the request. Throws if the
    // address isn't a web address or the request fails.
    //
    public async Task<byte[]> DownloadSampleAsync(string            address,
                                                  CancellationToken cancellation = default) {
        if(!Uri.TryCreate(address, UriKind.Absolute, out Uri url) ||
           url.Scheme != Uri.UriSchemeHttps) {
            throw new TaskAgiException("TaskAGI has no sample of this voice.");
        }
        return await DownloadAsync(url, cancellation);
    }


    // DOWNLOAD ASYNC
    // Returns the audio file at "url". It needs no key, so the request doesn't include it.
    // "cancellation" stops the request. Throws if the request fails.
    //
    Task<byte[]> DownloadAsync(Uri url, CancellationToken cancellation) {
        return SendAsync(() => new HttpRequestMessage(HttpMethod.Get, url), cancellation);
    }


    // API REQUEST
    // Returns a new request to the API, with the key: "method" is its HTTP method, and "path"
    // is the endpoint, such as "/voices".
    //
    HttpRequestMessage ApiRequest(HttpMethod method, string path) {
        var request = new HttpRequestMessage(method, BaseUrl + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return request;
    }


    // SEND ASYNC
    // Sends a request, and sends it again after a wait if it fails in a way that may pass. A
    // request can't be sent twice, so "createRequest" makes a new one for each attempt.
    // "cancellation" stops the request and the waits. Returns the body of the reply. Throws if
    // TaskAGI can't be reached, or still reports an error after the last attempt.
    //
    async Task<byte[]> SendAsync(Func<HttpRequestMessage> createRequest,
                                 CancellationToken        cancellation) {
        try {
            for(int attempt = 1; ; attempt++) {
                using HttpRequestMessage request = createRequest();
                using HttpResponseMessage response = await http.SendAsync(request, cancellation);
                byte[] body = await response.Content.ReadAsByteArrayAsync(cancellation);
                if(response.IsSuccessStatusCode) return body;

                if(attempt == MaxAttempts || !CanRetry(response.StatusCode)) {
                    throw new TaskAgiException(DescribeFailure(response.StatusCode, body)) {
                        IsWrongKey = response.StatusCode == HttpStatusCode.Unauthorized,
                    };
                }
                await delay(RetryDelay(response, attempt), cancellation);
            }
        } catch(HttpRequestException ex) {
            throw new TaskAgiException($"Couldn't reach TaskAGI: {ex.Message}", ex);
        } catch(OperationCanceledException ex) when(!cancellation.IsCancellationRequested) {
            // HttpClient reports its own timeout as a cancellation.
            throw new TaskAgiException("TaskAGI took too long to reply.", ex);
        }
    }


    // CAN RETRY
    // Returns true if a request that failed with "status" may work if it is sent again.
    //
    static bool CanRetry(HttpStatusCode status) {
        return status is HttpStatusCode.TooManyRequests or HttpStatusCode.InternalServerError
                      or HttpStatusCode.BadGateway;
    }


    // RETRY DELAY
    // Returns how long to wait after "response", the failure of attempt number "attempt": as
    // long as it asks for, if it says.
    //
    static TimeSpan RetryDelay(HttpResponseMessage response, int attempt) {
        if(response.Headers.RetryAfter?.Delta is TimeSpan requested) return requested;

        // The rate limit is probably per minute, so a short wait wouldn't help.
        bool limited = response.StatusCode == HttpStatusCode.TooManyRequests;
        return TimeSpan.FromSeconds(limited ? 30 : 2 * attempt);
    }


    // DESCRIBE FAILURE
    // Returns a message for the user about a reply with the error "status", including
    // TaskAGI's own explanation if there is one in "body". Does not throw.
    //
    static string DescribeFailure(HttpStatusCode status, byte[] body) {
        string summary = status switch {
            HttpStatusCode.Unauthorized => "The TaskAGI key is missing or wrong",
            HttpStatusCode.Forbidden    => "TaskAGI refused the request, perhaps because you " +
                                           "are out of quota",
            _                           => "TaskAGI reported an error",
        };

        string message = null;
        try {
            message = JsonSerializer.Deserialize<ErrorReply>(body, Json)?.Message;
        } catch(JsonException) {
            // Not every error reply is JSON. The status is still useful.
        }
        string ending = string.IsNullOrEmpty(message) ? "." : $": {message}";
        return $"{summary} (HTTP {(int)status}){ending}";
    }


    // DESERIALIZE
    // Returns "body", the JSON of a reply, as a T. Throws if it isn't one.
    //
    static T Deserialize<T>(byte[] body) {
        try {
            return JsonSerializer.Deserialize<T>(body, Json) ??
                   throw new JsonException("The reply was null.");
        } catch(JsonException ex) {
            throw new TaskAgiException("TaskAGI's reply wasn't in the expected format.", ex);
        }
    }


    // TTS REPLY
    // The reply from POST /tts. AudioUrl is null if there is no audio.
    //
    record TtsReply([property: JsonPropertyName("audio_url")] string AudioUrl, string Message);


    // ACCOUNT REPLY
    // The parts of the reply from GET /account that are used. The rest, such as the user's
    // name, isn't read. Any of it is null if the reply leaves it out.
    //
    record AccountReply(AccountMinutes Usage);

    record AccountMinutes(
        [property: JsonPropertyName("minutes_used")]      double? MinutesUsed,
        [property: JsonPropertyName("remaining_minutes")] double? RemainingMinutes);


    // ERROR REPLY
    // The part of an error reply that explains it.
    //
    record ErrorReply(string Message);
}
