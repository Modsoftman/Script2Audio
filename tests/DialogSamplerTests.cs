// SPDX-License-Identifier: MIT
//
// Tests for sample dialogs: what is sent, and when nothing is, because speech is paid for.

using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Xunit;

public class DialogSamplerTests {
    readonly FakeTaskAgi server = new();
    readonly TaskCompletionSource wait = new(); // what a retry waits for
    readonly DialogSampler sampler;

    public DialogSamplerTests() {
        sampler = new DialogSampler(
            new TaskAgiClient(new HttpClient(server), "key", (_, _) => wait.Task));
    }

    IEnumerable<string> Sent => server.Requests.Where(r => r.Method == "POST").Select(r => r.Body);

    [Fact]
    public async Task UsesTheCharactersSettings() {
        var character = new VoiceEntry {
            Text = "Mara: Nadia; directable; speed=0.8; volume=50; language=en [quite wry]",
        };
        byte[] audio = await sampler.GetAsync(character, " Hi:\n there. ");
        Assert.Equal(["""{"text":"[quite wry] Hi: there.","voice":"Nadia","speed":0.8,""" +
                      "\"language\":\"en\"}"], Sent);

        var expected = new Mp3Joiner();
        expected.Add(server.Audio, 50);
        Assert.Equal(expected.ToArray(), audio);
    }

    [Fact]
    public async Task OnlyGeneratesWhatIsNew() {
        var character = new VoiceEntry { Text = "Mara: Amina" };
        byte[] first = await sampler.GetAsync(character, "Hi.");
        Assert.Equal(first, await sampler.GetAsync(character, "Hi."));
        character.Name = "Tom";
        character.Volume = "50";
        await sampler.GetAsync(character, "Hi.");
        Assert.Single(Sent);

        // Changing the volume must not have changed what was kept.
        character.Volume = "";
        Assert.Equal(first, await sampler.GetAsync(character, "Hi."));

        character.Mood = "sad";
        await sampler.GetAsync(character, "Hi.");
        character.Speed = "0.8";
        await sampler.GetAsync(character, "Hi.");
        character.Voice = "Rupert";
        await sampler.GetAsync(character, "Hi.");
        character.Language = "en";
        await sampler.GetAsync(character, "Hi.");
        await sampler.GetAsync(character, "Bye.");
        Assert.Equal(6, Sent.Count());

        // Going back to earlier settings is free too.
        character.Text = "Mara: Amina";
        Assert.Equal(first, await sampler.GetAsync(character, "Hi."));
        Assert.Equal(6, Sent.Count());
    }

    [Fact]
    public async Task AskingAgainWhileItIsGeneratedDoesntPayTwice() {
        server.FirstReplies.Enqueue(FakeTaskAgi.Reply(HttpStatusCode.BadGateway, "{}"));
        var character = new VoiceEntry { Text = "Mara: Amina" };
        Task<byte[]> first = sampler.GetAsync(character, "Hi.");
        Task<byte[]> second = sampler.GetAsync(character, "Hi.");
        Assert.False(first.IsCompleted);
        wait.SetResult();
        Assert.Equal(await first, await second);
        Assert.Equal(2, Sent.Count()); // the failure and the retry
    }

    [Fact]
    public async Task TriesAgainAfterAFailure() {
        server.FirstReplies.Enqueue(FakeTaskAgi.Reply(HttpStatusCode.Forbidden, "{}"));
        var character = new VoiceEntry { Text = "Mara: Amina" };
        await Assert.ThrowsAsync<TaskAgiException>(() => sampler.GetAsync(character, "Hi."));
        Assert.NotEmpty(await sampler.GetAsync(character, "Hi."));
    }

    [Theory]
    [InlineData("Mara: Amina; speed=9", "Hi.", "speed must be a number")]
    [InlineData("Mara: Amina; loud",    "Hi.", "isn't a voice option")]
    [InlineData("Mara: Amina [wry]",    "Hi.", "isn't one of the moods")]
    [InlineData("Mara:",                "Hi.", "has no voice")]
    [InlineData("Mara: Amina",          " ",   "no words")]
    [InlineData("Mara: Amina",          null,  "no words")]
    public async Task MistakesArentSent(string character, string words, string message) {
        var ex = await Assert.ThrowsAsync<TaskAgiException>(
            () => sampler.GetAsync(new VoiceEntry { Text = character }, words));
        Assert.Contains(message, ex.Message);
        Assert.Empty(server.Requests);
    }
}
