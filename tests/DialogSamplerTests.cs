// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for playing single dialogs: what is sent, and when nothing is, because speech is paid
// for.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Xunit;

public sealed class DialogSamplerTests: IDisposable {
    readonly FakeTaskAgi server = new();
    readonly TaskCompletionSource wait = new(); // what a retry waits for
    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;
    readonly TaskAgiClient client;
    readonly DialogSampler sampler;

    public DialogSamplerTests() {
        client = new TaskAgiClient(new HttpClient(server), "key", (_, _) => wait.Task);
        sampler = new DialogSampler(new SpeechCache(client, folder));
    }

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    static ScriptDocument Document(string entry, string voice = "Mara: Nadia [wry]") {
        return ScriptDocumentFile.Read(
            Encoding.UTF8.GetBytes($"T\n\nVoices\n\n{voice}\n\nScript\n\n{entry}\n"));
    }

    IEnumerable<string> Sent => server.Requests.Where(r => r.Method == "POST").Select(r => r.Body);

    [Fact]
    public async Task UsesTheCharactersSettings() {
        var character = new VoiceEntry {
            Text = "Mara: Nadia; speed=0.8; volume=50; language=en [quite wry]",
        };
        byte[] audio = await sampler.GetAsync(character, " Hi:\n there. ");
        Assert.Equal(["""{"text":"[quite wry] Hi: there.","voice":"Nadia","speed":0.8,""" +
                      "\"language\":\"en\"}"], Sent);

        var expected = new Mp3Joiner();
        expected.Add(server.Audio, 50);
        Assert.Equal(expected.ToArray(), audio);
    }

    // A dialog that is played by itself says the same as in the whole script, so that it isn't paid
    // for twice. If the number changes, it is something new.
    [Fact]
    public async Task SaysTheNumbersOfHeadings() {
        ScriptDocument document = Document("## Chapter #\n\nMara: [#title], [##title].");
        ScriptEntry entry = document.Entries[1];
        await sampler.GetAsync(entry);
        Assert.Contains("[wry] T, Chapter 1.", Assert.Single(Sent));
        Assert.True(sampler.IsGenerated(entry));
        document.Entries.Insert(0, new ScriptEntry(document, "## One"));
        Assert.False(sampler.IsGenerated(entry));
    }

    // The tempos of the script, the voices, the character and the dialog are multiplied, and none
    // is sent.
    [Fact]
    public async Task PlaysAtTheTempoWithoutSendingIt() {
        server.Audio = Tones.Mp3(1000, 1.5);
        ScriptDocument document = Document("Mara: [tempo=1.25; volume=50] Hi.",
                                           "Mara: Nadia; tempo=0.8");
        document.Options.Tempo = "0.75";
        document.VoiceOptions.Tempo = "2";
        async Task AssertPlays(double seconds, Task<byte[]> playing, double level) {
            (float[] samples, _) = Tones.DecodeWav(await playing);
            Assert.Equal(seconds, Tones.Length(samples), 0.03);
            Assert.Equal(level, Tones.Level(samples, 1000, 0.5), 0.01);
        }
        await AssertPlays(1, sampler.GetAsync(document.Entries[0]), 0.0791);
        await AssertPlays(1.25, sampler.GetAsync(document.Voices[0], "Hi.", document), 0.25);
        Assert.Equal(["""{"text":"Hi.","voice":"Nadia"}"""], Sent);

        // What is wrong with the script's isn't the dialog's fault.
        document.Options.Tempo = "fast";
        document.VoiceOptions.Tempo = "";
        document.Entries[0].Tempo = "";
        await AssertPlays(1.875, sampler.GetAsync(document.Entries[0]), 0.0791);
        document.Options.Tempo = "2";
        document.Voices[0].Tempo = "1.5";
        var ex = await Assert.ThrowsAsync<TaskAgiException>(
            () => sampler.GetAsync(document.Entries[0]));
        Assert.Contains("multiply to 3,", ex.Message);
        Assert.Single(Sent);
    }

    // The pitches are added, and none is sent.
    [Fact]
    public async Task PlaysAtThePitchWithoutSendingIt() {
        server.Audio = Tones.Mp3(1000, 1.5);
        ScriptDocument document = Document("Mara: [pitch=-7] Hi.", "Mara: Nadia; pitch=-4");
        document.VoiceOptions.Pitch = "-1";
        async Task AssertPlays(int pitch) {
            (float[] samples, _) = Tones.DecodeWav(await sampler.GetAsync(document.Entries[0]));
            Assert.Equal(1.5, Tones.Length(samples), 0.03);
            Assert.Equal(0.25, Tones.Level(samples, pitch, 0.5), 0.02);
        }
        await AssertPlays(500);

        // What is wrong with all the voices' isn't the dialog's fault.
        document.VoiceOptions.Pitch = "low";
        document.Voices[0].Pitch = "12";
        document.Entries[0].Pitch = "";
        await AssertPlays(2000);
        document.VoiceOptions.Pitch = "1";
        Assert.False(sampler.IsGenerated(document.Entries[0]));
        var ex = await Assert.ThrowsAsync<TaskAgiException>(
            () => sampler.GetAsync(document.Entries[0]));
        Assert.Contains("add up to 13,", ex.Message);
        Assert.Equal(["""{"text":"Hi.","voice":"Nadia"}"""], Sent);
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

    // What is played has to be what the whole script would send, or it would be paid for twice.
    [Theory]
    [InlineData("Mara: Hi.")]
    [InlineData("MARA:  One:  two;\nthree.  ")]
    [InlineData("Mara: [SAD; speed=0.8; volume=50] Hi.")]
    [InlineData("Mara: Hi. [SAD; speed=0.8] [sigh]\nBye.")]
    [InlineData("Mara:\n[slow,\nthen fast] Hi.\nCharacter: no.")]
    public async Task TheWholeScriptUsesWhatWasPlayed(string entry) {
        ScriptDocument document = Document(entry);
        Assert.False(sampler.IsGenerated(document.Entries[0]));
        byte[] played = await sampler.GetAsync(document.Entries[0]);
        Assert.True(sampler.IsGenerated(document.Entries[0]));
        Assert.Single(Sent);

        // This is another program, which only has the files.
        var converter = new ScriptConverter(client, new SpeechCache(client, folder));
        CheckResult check = await converter.CheckAsync(ScriptDocumentFile.Write(document), folder);
        var audio = new Mp3Joiner();
        audio.Add(Assert.Single(await converter.GenerateAsync(check.Script)),
                  check.Script.Dialogs[0].Volume);
        Assert.Equal(played, audio.ToArray());
        Assert.Single(Sent);
    }

    [Fact]
    public async Task KnowsWhetherTheSpeechIsStillRight() {
        ScriptDocument document = Document("Mara: Hi.");
        (VoiceEntry mara, ScriptEntry entry) = (document.Voices[0], document.Entries[0]);
        await sampler.GetAsync(entry);

        void Check(bool isRight, Action change) {
            (string voice, string text) = (mara.Text, entry.Text);
            change();
            Assert.Equal(isRight, sampler.IsGenerated(entry));
            (mara.Text, entry.Text) = (voice, text);
            Assert.True(sampler.IsGenerated(entry));
        }
        Check(false, () => entry.Words = "Hi!");
        Check(false, () => entry.Mood = "sad");
        Check(false, () => entry.Speed = "0.8");
        Check(false, () => entry.Speed = "9");
        Check(false, () => entry.Unrecognized = "tone=1");
        Check(false, () => mara.Voice = "Rupert");
        Check(false, () => mara.Mood = "");
        Check(false, () => mara.Language = "en");
        Check(false, () => entry.Language = "en");
        Check(false, () => entry.Language = "xx");
        Check(false, () => entry.Take = "2");
        Check(false, () => entry.Take = "0");
        Check(true, () => entry.Take = "1");
        Check(false, () => entry.Text = "{bell}");
        Check(false, () => entry.Text = "Hi.");
        Check(true, () => entry.Volume = "50");
        Check(true, () => entry.Tempo = "1.5");
        Check(true, () => mara.Tempo = "1.5");
        Check(false, () => entry.Tempo = "9");
        Check(true, () => entry.Pitch = "-3");
        Check(true, () => mara.Pitch = "-3");
        Check(false, () => entry.Pitch = "13");
        Check(true, () => entry.Delay = "-1");
        Check(true, () => entry.Pause = "1");
        Check(true, () => entry.Mood = "wry"); // what it was already
        Check(true, () => mara.Name = "Tom");
        Assert.Single(Sent);
    }

    // The dialog's language replaces the character's, and is sent in the same way.
    [Fact]
    public async Task ADialogCanHaveItsOwnLanguage() {
        ScriptDocument document = Document(
            "Mara: [language=FR] Hi.\n\nMara: Hi.\n\nMara: [language=en] Hi.",
            "Mara: Nadia; language=en");
        foreach(ScriptEntry entry in document.Entries) await sampler.GetAsync(entry);
        Assert.Equal(["fr", "en"], Sent.Select(body => body.Split('"')[^2]));
        AssertSameAsTheScript(document);
    }

    // Each take is the same request, made again and kept apart from the others.
    [Fact]
    public async Task KeepsEachTake() {
        ScriptDocument document = Document("Mara: Hi.\n\nMara: [take=2] Hi.\n\nMara: [take=3] Hi.");
        foreach(ScriptEntry entry in document.Entries) await sampler.GetAsync(entry);
        Assert.Equal(3, Sent.Count());
        Assert.Single(Sent.Distinct());
        AssertSameAsTheScript(document);

        Assert.All(document.Entries, entry => Assert.Equal([1, 2, 3], sampler.FindTakes(entry)));
        document.Entries[0].Words = "Bye.";
        Assert.Empty(sampler.FindTakes(document.Entries[0]));
        document.Entries[0].Words = "Hi.";
        File.Delete(Path.Combine(folder, SpeechCache.FileName(
            DialogSampler.ReadDialog(document.Entries[1]))));
        var reopened = new DialogSampler(new SpeechCache(null, folder));
        Assert.Equal([1, 3], reopened.FindTakes(document.Entries[1]));

        document.Entries[2].Take = "2";
        document.Entries[1].Take = "";
        foreach(ScriptEntry entry in document.Entries) await sampler.GetAsync(entry);
        Assert.Equal(3, Sent.Count());
    }

    // Makes speech for each of "takes" of Mara's "Hi.", which can be told apart by its length.
    async Task GenerateTakesAsync(params int[] takes) {
        foreach(int take in takes) {
            server.Audio = FakeMp3.Clip(frames: take + 1);
            await sampler.GetAsync(Document($"Mara: [take={take}] Hi.").Entries[0]);
        }
    }

    // Returns which of the takes from GenerateTakesAsync each take of Mara's "Hi." is now, as
    // "cache" has them.
    async Task<string> FindPerformancesAsync(SpeechCache cache) {
        Dialog dialog = DialogSampler.ReadDialog(Document("Mara: Hi.").Entries[0]);
        var found = new List<string>();
        foreach(int take in cache.FindTakes(dialog)) {
            byte[] speech = await cache.GetAsync(dialog with { Take = take });
            int made = Enumerable.Range(1, 9).Single(
                n => speech.AsSpan().SequenceEqual(FakeMp3.Clip(frames: n + 1)));
            found.Add($"{take}:{made}");
        }
        return string.Join(' ', found);
    }

    // Every dialog that shares the takes keeps its performance, under its new number.
    [Theory]
    [InlineData("1 2 3", 2, "1:1 2:3", "|2|2|")]
    [InlineData("1 2 3", 1, "1:2 2:3", "||2|")]
    [InlineData("1 2 3", 3, "1:1 2:2", "|2|2|")]
    [InlineData("1 3", 3, "1:1", "|2||")]
    [InlineData("1 2 4", 2, "1:1 3:4", "|3|2|")]
    [InlineData("2", 2, "", "||2|")]
    public async Task DeletesATake(string takes, int deleted, string left, string numbers) {
        await GenerateTakesAsync(takes.Split(' ').Select(int.Parse).ToArray());
        int sent = Sent.Count();
        ScriptDocument document = Document(
            "Mara: Hi.\n\nMara: [take=2] Hi.\n\nMara: [take=3] Hi.\n\nMara: Bye.");
        HistoryEffect effect = sampler.DeleteTake(document.Entries[deleted - 1]);

        Assert.Equal(numbers, string.Join('|', document.Entries.Select(entry => entry.Take)));
        // It is the same in the files as in what is remembered.
        Assert.Equal(left, await FindPerformancesAsync(new SpeechCache(null, folder)));
        Assert.All(document.Entries, entry => Assert.False(entry.WasGenerated));
        Assert.Equal(left == "" ? 0 : left.Split(' ').Length, Directory.GetFiles(folder).Length);

        string all = string.Join(' ', takes.Split(' ').Select(take => $"{take}:{take}"));
        effect.Undo();
        Assert.Equal(all, await FindPerformancesAsync(new SpeechCache(null, folder)));
        effect.Redo();
        Assert.Equal(left, await FindPerformancesAsync(new SpeechCache(null, folder)));
        effect.Undo();
        Assert.Equal(all, await FindPerformancesAsync(new SpeechCache(null, folder)));
        Assert.Equal(sent, Sent.Count());
    }

    // The speech that this has already used is remembered, and has to move too.
    [Fact]
    public async Task RemembersTheTakesUnderTheirNewNumbers() {
        var cache = new SpeechCache(client, folder);
        Dialog second =
            DialogSampler.ReadDialog(Document("Mara: [take=2] Hi.").Entries[0]);
        await GenerateTakesAsync(1, 2, 3);
        Assert.Equal("1:1 2:2 3:3", await FindPerformancesAsync(cache));
        byte[] deleted = cache.DeleteTake(second);
        Assert.Equal("1:1 2:3", await FindPerformancesAsync(cache));
        cache.RestoreTake(second, deleted);
        Assert.Equal("1:1 2:2 3:3", await FindPerformancesAsync(cache));
    }

    // Half of the takes with new numbers would be worse than none. A folder is in the way here,
    // but it could also be a file that another program is using.
    [Fact]
    public async Task KeepsEveryTakeIfOneCannotBeMoved() {
        await GenerateTakesAsync(1, 2, 4);
        ScriptDocument document = Document("Mara: Hi.\n\nMara: [take=3] Hi.");
        Directory.CreateDirectory(Path.Combine(folder, SpeechCache.FileName(
            DialogSampler.ReadDialog(document.Entries[1]))));
        Assert.ThrowsAny<IOException>(() => sampler.DeleteTake(document.Entries[0]));
        Assert.Equal("1:1 2:2 4:4", await FindPerformancesAsync(new SpeechCache(null, folder)));
        Assert.Equal("3", document.Entries[1].Take);
    }

    // It would arrive under the number that it had, which is another take's by then.
    [Fact]
    public async Task DoesNotMoveATakeThatIsBeingGenerated() {
        await GenerateTakesAsync(1);
        ScriptDocument document = Document("Mara: Hi.\n\nMara: [take=2] Hi.");
        var ready = new TaskCompletionSource();
        server.Ready = ready.Task;
        Task<byte[]> generating = sampler.GetAsync(document.Entries[1]);
        Assert.ThrowsAny<IOException>(() => sampler.DeleteTake(document.Entries[0]));
        ready.SetResult();
        await generating;
        sampler.DeleteTake(document.Entries[0]);
        Assert.Equal([1], sampler.FindTakes(document.Entries[0]));
    }

    // Speech from before there were takes has this name, and mustn't be paid for again.
    [Theory]
    [InlineData("Mara: Hi.")]
    [InlineData("Mara: [take=1] Hi.")]
    public void TheFirstTakeHasTheNameFromBeforeThereWereTakes(string entry) {
        string name = Convert.ToHexStringLower(SHA256.HashData(
            Encoding.UTF8.GetBytes("""["[wry] Hi.","Nadia",null,null]"""))) + ".mp3";
        Assert.Equal(name,
                     SpeechCache.FileName(DialogSampler.ReadDialog(Document(entry).Entries[0])));
    }

    // The same request has to come from a dialog by itself and from the script, or it would be paid
    // for twice.
    static void AssertSameAsTheScript(ScriptDocument document) {
        CheckResult result = ScriptParser.Parse(ScriptDocumentFile.Write(document));
        Assert.DoesNotContain(result.Problems, problem => problem.Severity == Severity.Error);
        static object Read(Dialog dialog) =>
            (dialog.RequestText, dialog.Language, dialog.Take);
        Assert.Equal(result.Script.Dialogs.Select(Read),
                     document.Entries.Where(entry => entry.IsDialog)
                             .Select(entry => Read(DialogSampler.ReadDialog(entry))));
    }

    [Fact]
    public async Task SendsThePronunciation() {
        ScriptDocument document = Document(
            "## Gull Rock\n\nMara: To Gull\nRock, [##title].\n\nMara: Hi.\n\n" +
            "Mara: [language=fr] A gull.");
        PronunciationEntry rock = document.AddPronunciation("gull rock");
        rock.Replacement = "gull rawk";
        document.Pronunciations.Add(new PronunciationEntry { Text = "gull: gel; language=fr" });
        foreach(ScriptEntry entry in document.Entries.Skip(1)) await sampler.GetAsync(entry);
        Assert.Equal(["[wry] To gull rawk, gull rawk.", "[wry] Hi.", "[wry] A gel."],
                     Sent.Select(body => body.Split('"')[3]));
        AssertSameAsTheScript(document);

        // Only what has the word is out of date.
        bool[] Generated() => document.Entries.Skip(1).Select(sampler.IsGenerated).ToArray();
        Assert.Equal([true, true, true], Generated());
        rock.Replacement = "gull rok";
        Assert.Equal([false, true, true], Generated());
        rock.Language = "fr";
        Assert.Equal([false, true, true], Generated());
        rock.Text = "gull rock: gull rawk";
        Assert.Equal([true, true, true], Generated());
        document.Entries[0].Title = "Rock";
        Assert.Equal([false, true, true], Generated());
    }

    // What the panel plays until it is stopped is only paid for once, even after the script is
    // opened again.
    [Fact]
    public async Task RepeatsAWordWithAPause() {
        server.Audio = Tones.Mp3(1000, 0.5);
        ScriptDocument document = Document("Mara: Hi.", "Mara: Nadia; volume=50");
        PronunciationEntry entry = document.AddPronunciation("Siobhan");
        entry.Replacement = "shi-VAWN";
        Task<byte[]> Get(DialogSampler sampler) => sampler.GetRepeatingAsync(entry, document);
        (float[] samples, _) = Tones.DecodeWav(await Get(sampler));
        Assert.Equal(1.5, Tones.Length(samples), 0.1);
        int second = (int)(samples.Length / Tones.Length(samples));
        Assert.All(samples[^second..], sample => Assert.Equal(0, sample));
        Assert.NotEqual(0, Tones.Level(samples, 1000, 0.2), 0.01);
        await Get(sampler);
        await Get(new DialogSampler(new SpeechCache(client, folder)));
        Assert.Equal(["""{"text":"shi-VAWN","voice":"Nadia"}"""], Sent);
        entry.Replacement = "";
        await Assert.ThrowsAsync<TaskAgiException>(() => Get(sampler));
    }

    // It is said as the script would say it, if the script has it.
    [Fact]
    public void FindsWhoSaysAPronunciation() {
        ScriptDocument document = Document("Mara: Hi.\n\nTom: [language=fr] Tea.",
                                           "Mara: Nadia\nTom: Victor\nJo: Zoe; language=de");
        document.Pronunciations.Add(new PronunciationEntry { Text = "tea: tay" });
        PronunciationEntry entry = document.Pronunciations[0];
        (string, string) Speaker() {
            VoiceEntry speaker = DialogSampler.FindSpeaker(entry, document);
            return (speaker.Name, speaker.Language);
        }
        Assert.Equal(("Tom", "fr"), Speaker());
        entry.Word = "coffee";
        Assert.Equal(("Mara", ""), Speaker());
        entry.Language = "de";
        Assert.Equal(("Jo", "de"), Speaker());
        entry.Language = "es";
        Assert.Equal(("Mara", "es"), Speaker());
        Assert.Equal("Mara: Nadia", document.Voices[0].Text);

        // What is said isn't looked up again.
        document.Pronunciations.Add(new PronunciationEntry { Text = "tay: toe" });
        Assert.Contains("tay", DialogSampler.ReadContents(entry, document, out _).ToString());
        document.Entries.Clear();
        document.Voices.Clear();
        Assert.Null(DialogSampler.ReadContents(entry, document, out string problem));
        Assert.Equal("There is no character to say it.", problem);
    }

    [Fact]
    public async Task RemembersWhatIsOutOfDate() {
        ScriptDocument document = Document("Mara: Hi.\n\nMara: Bye.\n\n{bell}");
        SpeechState[] States(ScriptDocument d) => d.Entries.Select(sampler.GetState).ToArray();
        ScriptDocument Reopen() {
            sampler.KeepStates(document);
            ScriptDocument opened = ScriptDocumentFile.Read(ScriptDocumentFile.Write(document));
            sampler.RestoreStates(opened);
            return opened;
        }
        Assert.Equal([SpeechState.None, SpeechState.None, SpeechState.None], States(document));
        await sampler.GetAsync(document.Entries[0]);
        Assert.Equal([SpeechState.Generated, SpeechState.None, SpeechState.None],
                     States(document));

        document.Entries[0].Words = "Hi!";
        Assert.Equal([SpeechState.OutOfDate, SpeechState.None, SpeechState.None],
                     States(document));
        document = Reopen();
        Assert.Equal([SpeechState.OutOfDate, SpeechState.None, SpeechState.None],
                     States(document));

        // Generating it again leaves nothing behind.
        await sampler.GetAsync(document.Entries[0]);
        Assert.Equal(SpeechState.Generated, States(Reopen())[0]);
        Assert.All(Directory.GetFiles(folder), file => Assert.EndsWith(".mp3", file));
    }

    [Fact]
    public async Task AChangeWhileItIsGeneratedLeavesItOutOfDate() {
        server.FirstReplies.Enqueue(FakeTaskAgi.Reply(HttpStatusCode.BadGateway, "{}"));
        ScriptEntry entry = Document("Mara: Hi.").Entries[0];
        Task<byte[]> speech = sampler.GetAsync(entry);
        entry.Words = "Hi!";
        Assert.Equal(SpeechState.None, sampler.GetState(entry));
        wait.SetResult();
        await speech;
        Assert.Equal(SpeechState.OutOfDate, sampler.GetState(entry));
    }

    [Fact]
    public async Task KeptSpeechNeedsNoKey() {
        ScriptEntry entry = Document("Mara: Hi.").Entries[0];
        byte[] played = await sampler.GetAsync(entry);
        var keyless = new DialogSampler(new SpeechCache(null, folder));
        Assert.Equal(played, await keyless.GetAsync(entry));
        entry.Words = "Bye.";
        var ex = await Assert.ThrowsAsync<TaskAgiException>(() => keyless.GetAsync(entry));
        Assert.Equal(ApiKey.Missing, ex.Message);
    }

    [Fact]
    public async Task OnlyKeepsWhatCanBePlayed() {
        ScriptEntry entry = Document("Mara: Hi.").Entries[0];
        byte[] audio = server.Audio;
        server.Audio = "not audio"u8.ToArray();
        await Assert.ThrowsAsync<TaskAgiException>(() => sampler.GetAsync(entry));
        Assert.False(sampler.IsGenerated(entry));
        Assert.Empty(Directory.GetFiles(folder));

        // A file that has been damaged is replaced.
        server.Audio = audio;
        await sampler.GetAsync(entry);
        string file = Assert.Single(Directory.GetFiles(folder));
        File.WriteAllText(file, "damaged");
        Assert.Equal(audio,
                     await new DialogSampler(new SpeechCache(client, folder)).GetAsync(entry));
        Assert.Equal(audio, File.ReadAllBytes(file));
    }

    [Theory]
    [InlineData("Mara: Amina; speed=9", "Hi.", "speed must be a number")]
    [InlineData("Mara: Amina",          null,  "no words")]
    public async Task MistakesArentSent(string character, string words, string message) {
        var ex = await Assert.ThrowsAsync<TaskAgiException>(
            () => sampler.GetAsync(new VoiceEntry { Text = character }, words));
        Assert.Contains(message, ex.Message);
        Assert.Empty(server.Requests);
    }
}
