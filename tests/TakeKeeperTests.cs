// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for which take a dialog uses after it has been changed.

using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Xunit;

public sealed class TakeKeeperTests: IDisposable {
    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;
    readonly DialogSampler sampler;
    readonly TakeKeeper keeper;
    readonly ScriptDocument document = ScriptDocumentFile.Read(Encoding.UTF8.GetBytes(
        "T\n\nVoices\n\nMara: Nadia\n\nScript\n\nMara: [sad; take=2] Hi.\n\nMara: [take=3] Bye."));

    public TakeKeeperTests() {
        sampler = new DialogSampler(new SpeechCache(
            new TaskAgiClient(new HttpClient(new FakeTaskAgi()), "key"), folder));
        keeper = new TakeKeeper(sampler);
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);

    ScriptEntry Hi => document.Entries[0];

    // Makes a change, and returns the take of Hi after it.
    string TakeAfter(Action change) {
        change();
        keeper.Settle(document);
        return Hi.Take;
    }

    // Generates "takes" of Hi, and leaves its take as it was.
    async Task GenerateAsync(params string[] takes) {
        string last = Hi.Take;
        foreach(string take in takes) {
            Hi.Take = take;
            await sampler.GetAsync(Hi);
        }
        Hi.Take = last;
    }

    [Fact]
    public async Task ATakeIsOfWhatIsSaid() {
        await GenerateAsync("1", "2");
        keeper.Settle(document);
        // None of these is sent.
        Assert.Equal("2", TakeAfter(() => (Hi.Volume, Hi.Tempo, Hi.Pause) = ("50", "1.5", "1")));
        // Nobody knows yet what this will be.
        Assert.Equal("2", TakeAfter(() => Hi.Speed = "0."));
        Assert.Equal("", TakeAfter(() => Hi.Speed = "0.8"));
        Assert.Equal("2", TakeAfter(() => Hi.Speed = ""));
        Assert.Equal("", TakeAfter(() => Hi.Words = "Hey."));
        Assert.Equal("", TakeAfter(() => (Hi.Words, Hi.Take) = ("Oh.", "4")));
        Assert.Equal("2", TakeAfter(() => Hi.Words = "Hi."));
        Assert.Equal("", TakeAfter(() => document.Voices[0].Voice = "Amina"));
    }

    // The one after the last is the next to generate.
    [Theory]
    [InlineData("", "2", "")]
    [InlineData("1", "2", "2")]
    [InlineData("1", "3", "")]
    [InlineData("1 2", "9", "2")]
    [InlineData("1 2", "1", "1")]
    public async Task NoEarlierTakeIsMissing(string kept, string take, string expected) {
        await GenerateAsync(kept.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        Hi.Take = take;
        Assert.Equal(expected, TakeAfter(() => {}));
    }

    // Speech that has been paid for isn't lost because an earlier take was never generated.
    [Fact]
    public async Task TakesAreNumberedAgainWithoutTheGaps() {
        await GenerateAsync("2", "4");
        document.Entries[1].Text = "Mara: [sad; take=4] Hi.";
        keeper.Settle(document);
        Assert.Equal(("", "2"), (Hi.Take, document.Entries[1].Take));
        Assert.Equal([1, 2], sampler.FindTakes(Hi));
        Assert.Equal(2, Directory.GetFiles(folder).Length);
    }

    // The take that undo brings back is the one that the user had then.
    [Fact]
    public async Task ARestoredTakeStays() {
        await GenerateAsync("1", "2");
        keeper.Settle(document);
        TakeAfter(() => Hi.Take = "");
        TakeAfter(() => Hi.Words = "Hey.");
        (Hi.Words, Hi.Take) = ("Hi.", "2");
        keeper.SettleRestored(document);
        Assert.Equal("2", Hi.Take);
        Hi.Words = "Hey.";
        keeper.SettleRestored(document);
        Assert.Equal("", Hi.Take);
    }
}
