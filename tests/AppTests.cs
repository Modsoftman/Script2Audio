// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests that run the whole app on real files, with only TaskAGI replaced.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Xunit;

public sealed class AppTests: IDisposable {
    readonly FakeTaskAgi server = new();
    readonly FakeGitHub gitHub = new();
    readonly string folder = Directory.CreateTempSubdirectory("script2audio").FullName;
    readonly StringWriter output = new();
    readonly StringWriter error = new();

    string ScriptPath => Path.Combine(folder, "play.s2a");
    string AudioPath => Path.Combine(folder, "play.mp3");

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    // What the user types.
    string input = "";

    // The key in the environment variable.
    string environmentKey = "key";

    ApiKey Keys => new ApiKey(environmentKey, Path.Combine(folder, "settings"), folder);

    // What looks for a newer version, which most tests don't.
    UpdateCheck updates;

    UpdateCheck Updates() {
        return new UpdateCheck(new HttpClient(gitHub), new Version(9, 0, 0),
                               Path.Combine(folder, "settings"));
    }

    Task<int> RunAsync(params string[] args) {
        return App.RunAsync(args, new HttpClient(server), Keys, updates,
                            Path.Combine(folder, "speech"), new StringReader(input), output, error);
    }

    // Writes a script with two dialogs. Tom's voice is on line 6, and his words on line 12.
    void WriteScript(string voice = "Amina", string words = "Hello.") {
        File.WriteAllText(ScriptPath,
            $"Title\n\nVoices\n\nMara: Nadia\nTom: {voice}\n\nScript\n\n" +
            $"Mara: Who's there?\n\nTom: {words}\n");
    }

    // Returns the samples of the audio that was saved.
    float[] Audio() => Tones.Decode(File.ReadAllBytes(AudioPath)).Samples;

    // Checks that Nadia speaks at full volume, and then Tom half as loud, 10 decibels less.
    void AssertTomIsHalfAsLoud() {
        Assert.Equal(0.25, Tones.Level(Audio(), 1000, 0.5), 0.01);
        Assert.Equal(0.079, Tones.Level(Audio(), 1000, 1.5), 0.01);
    }

    [Theory]
    [InlineData("amina")]
    [InlineData("clone_42")]
    public async Task ConvertsAScript(string voice) {
        WriteScript(voice);

        Assert.Equal(0, await RunAsync(ScriptPath));

        Assert.Equal("", error.ToString());
        Assert.Equal(4 * 0.024, Tones.Length(Audio()), 0.01);
        List<SentRequest> speech = server.Requests.Where(r => r.Method == "POST").ToList();
        Assert.Equal(2, speech.Count);
        Assert.Contains("Nadia", speech[0].Body);
        Assert.Contains(voice, speech[1].Body);
    }

    // Only the script can be converted, as converting a chapter could use up a whole script's
    // minutes, but checking either checks both.
    [Fact]
    public async Task ConvertsAScriptWithAChapterInAFile() {
        string chapter = Path.Combine(folder, "storm.s2b");
        File.WriteAllText(ScriptPath, "Title\nVoices\nMara: Nadia\nScript\n\n## [storm.s2b]\n");
        File.WriteAllText(chapter, "## Storm\n[play.s2a]\n\nMara: Hi.\n\nTom: Hi.\n");
        Assert.Equal(1, await RunAsync("--check", chapter));
        Assert.Contains($"{chapter}: line 6: error", error.ToString());

        File.WriteAllText(chapter, "## Storm\n[play.s2a]\n\nMara: Hi.\n");
        Assert.Equal(1, await RunAsync(chapter));
        Assert.DoesNotContain(server.Requests, r => r.Method == "POST");
        Assert.Equal(0, await RunAsync(ScriptPath));
        Assert.Single(server.Requests, r => r.Method == "POST");
        Assert.True(File.Exists(AudioPath));
    }

    [Fact]
    public async Task TellsOnceADayOfANewerVersionAndCarriesOn() {
        updates = Updates();
        WriteScript();
        Assert.Equal(0, await RunAsync(ScriptPath));
        Assert.StartsWith("script2audio 9.1.0 is available. You have 9.0.0. Get it from " +
                          "https://github.com/Modsoftman/Script2Audio/releases/tag/v9.1.0",
                          output.ToString());
        Assert.Equal("", error.ToString());
        Assert.True(File.Exists(AudioPath));

        Assert.Equal(0, await RunAsync(ScriptPath, "--force"));
        // It only looked, and didn't download the setup.
        Assert.Single(gitHub.Requests);
        // The GUI still offers it.
        Assert.True(Updates().ShouldOffer(new Update(new Version(9, 1, 0), "", "", null, null),
                                          DateTime.UtcNow));
    }

    [Theory]
    [InlineData("v9.0.0", null, false)]
    [InlineData("v9.1.0", null, true)] // skipped in the GUI
    [InlineData("v9.1.0", HttpStatusCode.Forbidden, false)]
    public async Task SaysNothingWithoutANewerVersion(string tag, HttpStatusCode? status,
                                                      bool skipped) {
        gitHub.Tag = tag;
        gitHub.Status = status;
        updates = Updates();
        if(skipped) {
            Updates().Skip(new Update(new Version(9, 1, 0), "", "", null, null));
        }
        Assert.Equal(0, await RunAsync("--test-key"));
        Assert.Single(gitHub.Requests);
        // It looks again the next time if it couldn't.
        Assert.Equal(status is not null, Updates().IsDue(DateTime.UtcNow));
        Assert.DoesNotContain("available", output.ToString());
        Assert.Equal("", error.ToString());
    }

    [Fact]
    public async Task AppliesVoiceOptions() {
        server.Audio = Tones.Mp3(1000, 1);
        WriteScript("Nadia; speed=0.9; volume=50; language=en [wry]");

        Assert.Equal(0, await RunAsync(ScriptPath));

        Assert.Equal("""{"text":"[wry] Hello.","voice":"Nadia","speed":0.9,"language":"en"}""",
                     server.Requests.Last(r => r.Method == "POST").Body);
        AssertTomIsHalfAsLoud();
    }

    [Fact]
    public async Task OnlyGeneratesWhatHasChanged() {
        string[] Sent() => server.Requests.Where(r => r.Method == "POST").Select(r => r.Body)
                                          .ToArray();
        server.Audio = Tones.Mp3(1000, 1);
        WriteScript();
        Assert.Equal(0, await RunAsync(ScriptPath));
        WriteScript(words: "[sad; speed=0.8] Hello.");
        Assert.Equal(0, await RunAsync(ScriptPath, "--force"));
        Assert.Equal(3, Sent().Length);
        Assert.Equal("""{"text":"[sad] Hello.","voice":"Amina","speed":0.8}""", Sent()[2]);

        // The volume is changed afterwards, so it isn't a reason to generate it again.
        WriteScript(words: "[sad; speed=0.8; volume=50] Hello.");
        Assert.Equal(0, await RunAsync(ScriptPath, "--force"));
        Assert.Equal(3, Sent().Length);
        AssertTomIsHalfAsLoud();
    }

    [Theory]
    [InlineData("Nobody", "no library voice or clone")]
    [InlineData("af_alloy", "standard voices")]
    public async Task ReportsUnusableVoicesBeforeGenerating(string voice, string message) {
        WriteScript(voice);

        Assert.Equal(1, await RunAsync(ScriptPath));

        Assert.Contains("line 6: error: ", error.ToString());
        Assert.Contains(message, error.ToString());
        Assert.DoesNotContain(server.Requests, r => r.Method == "POST");
        Assert.False(File.Exists(AudioPath));
    }

    [Fact]
    public async Task MakesNoRequestsIfTheFileHasErrors() {
        WriteScript(words: "[sad; delay=soon] Hello.");
        Assert.Equal(1, await RunAsync(ScriptPath));
        Assert.Contains("line 12: error: ", error.ToString());
        Assert.Empty(server.Requests);
    }

    // As on another computer, which has none of it yet.
    [Fact]
    public async Task UsesTheSpeechNextToAScript() {
        WriteScript();
        Assert.Equal(0, await RunAsync(ScriptPath));
        Directory.Move(Path.Combine(folder, "speech"), Path.Combine(folder, "genspeech"));
        File.Delete(AudioPath);
        int count = server.Requests.Count(r => r.Method == "POST");
        Assert.Equal(0, await RunAsync(ScriptPath));
        Assert.Equal(count, server.Requests.Count(r => r.Method == "POST"));
        Assert.True(File.Exists(AudioPath));
    }

    [Fact]
    public async Task ChecksAScriptWithoutGenerating() {
        WriteScript();
        Assert.Equal(0, await RunAsync("--check", ScriptPath));
        Assert.Contains("need speech: 2.", output.ToString());
        Assert.Equal("", error.ToString());

        WriteScript(voice: "Nobody");
        Assert.Equal(1, await RunAsync(ScriptPath, "--check"));
        Assert.Contains("line 6: error: ", error.ToString());

        Assert.DoesNotContain(server.Requests, r => r.Method == "POST");
        Assert.False(File.Exists(AudioPath));
    }

    [Fact]
    public async Task NamesTheLineWhenSpeechFails() {
        WriteScript();
        server.Audio = "not audio"u8.ToArray();
        Assert.Equal(1, await RunAsync(ScriptPath));
        Assert.Contains("line 10: ", error.ToString());
        Assert.False(File.Exists(AudioPath));
    }

    [Fact]
    public async Task ReplacesAudioOnlyWhenForced() {
        WriteScript();
        File.WriteAllText(AudioPath, "a favourite take");

        Assert.Equal(1, await RunAsync(ScriptPath));
        Assert.Equal("a favourite take", File.ReadAllText(AudioPath));
        Assert.Empty(server.Requests);

        Assert.Equal(0, await RunAsync(ScriptPath, "--force"));
        Assert.Equal(4 * 0.024, Tones.Length(Audio()), 0.01);
    }

    // Both a sound and the speech are heard, whatever the kind of file.
    [Theory]
    [InlineData("a.ogg", false)]
    [InlineData("a.WAV", false)]
    [InlineData("a.wav", true)]
    [InlineData("a.flac", false)]
    [InlineData("a.m4b", false)]
    public async Task TheNameOfTheAudioSaysWhatKindItIs(string name, bool mono) {
        server.Audio = Tones.Mp3(1000, 1);
        File.WriteAllBytes(Path.Combine(folder, "bell.wav"), Tones.Wav(2000, 1, channels: 2));
        File.WriteAllText(ScriptPath, "Title\nVoices\nMara: Nadia\nSounds\nbell: bell.wav\n" +
                                      "Script\n{bell}\n\nMara: Hi.");
        string path = Path.Combine(folder, name);
        string[] options = mono ? ["--mono", "--quality", "high"] : ["--quality", "Smaller"];
        Assert.Equal(0, await RunAsync([ScriptPath, "-o", path, .. options]));
        byte[] file = File.ReadAllBytes(path);
        (float[] samples, int channels) =
            name.EndsWith("ogg") ? Tones.DecodeOgg(file)
            : name.EndsWith("flac") ? Tones.DecodeFlac(file)
            : name.EndsWith("m4b") ? Tones.DecodeM4b(file) : Tones.DecodeWav(file);
        Assert.Equal(mono ? 1 : 2, channels);
        Assert.Equal(0.25, Tones.Level(samples, 2000, 0.5), 0.02);
        Assert.Equal(0.25, Tones.Level(samples, 1000, 1.5), 0.02);
        Assert.Empty(Directory.GetFiles(folder, "*.tmp"));
    }

    // It says so before any speech is paid for.
    [Fact]
    public async Task RefusesOtherKindsOfAudio() {
        WriteScript();
        Assert.Equal(1, await RunAsync(ScriptPath, "-o", Path.Combine(folder, "a.m4a")));
        Assert.Contains("must end in", error.ToString());
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task RefusesAnM4bForEachChapter() {
        WriteScript();
        Assert.Equal(1, await RunAsync(ScriptPath, "--chapters", "-o",
                                       Path.Combine(folder, "a.m4b")));
        Assert.Contains(".m4b", error.ToString());
        Assert.Empty(server.Requests);
    }

    // The audio has the script's name unless another is given, and so could one of its sounds.
    [Fact]
    public async Task NeverReplacesASound() {
        byte[] sound = FakeMp3.Clip(2);
        File.WriteAllBytes(AudioPath, sound);
        File.WriteAllText(ScriptPath, "Title\nVoices\nMara: Nadia\nSounds\nbell: play.mp3\n" +
                                      "Script\n{bell}\n\nMara: Hi.");
        Assert.Equal(1, await RunAsync(ScriptPath, "--force"));
        Assert.Contains("the sound 'bell'", error.ToString());
        Assert.Equal(sound, File.ReadAllBytes(AudioPath));
        Assert.DoesNotContain(server.Requests, r => r.Method == "POST");
    }

    [Fact]
    public async Task NeverReplacesTheScript() {
        WriteScript();
        Assert.Equal(1, await RunAsync(ScriptPath, "-o", ScriptPath, "--force"));
        Assert.StartsWith("Title", File.ReadAllText(ScriptPath));
    }

    [Fact]
    public async Task RefusesOtherExtensions() {
        WriteScript();
        string path = Path.Combine(folder, "play.txt");
        File.Move(ScriptPath, path);

        Assert.Equal(1, await RunAsync(path));

        Assert.Contains("must end in .s2a", error.ToString());
        Assert.Empty(server.Requests);
        Assert.Empty(Directory.GetFiles(folder, "*.mp3"));
    }

    [Fact]
    public async Task AcceptsTheExtensionInUpperCase() {
        WriteScript();
        string path = Path.Combine(folder, "PLAY.S2A");
        File.Move(ScriptPath, path);

        Assert.Equal(0, await RunAsync(path));
        Assert.True(File.Exists(Path.Combine(folder, "PLAY.mp3")));
    }

    [Theory]
    [InlineData]
    [InlineData("a.s2a", "b.s2a")]
    [InlineData("a.s2a", "-o")]
    [InlineData("a.s2a", "--unknown")]
    [InlineData("a.s2a", "--quality")]
    [InlineData("a.s2a", "--quality", "best")]
    [InlineData("a.s2a", "--loudness")]
    [InlineData("--set-key", "--test-key")]
    [InlineData("a.s2a", "--test-key")]
    public async Task ShowsUsageForABadCommandLine(params string[] args) {
        Assert.Equal(2, await RunAsync(args));
        Assert.Contains("Usage:", error.ToString());
    }

    // Returns how loud the WAV at "path" is, in LUFS.
    static double Lufs(string path) {
        (float[] samples, int channels) = Tones.DecodeWav(File.ReadAllBytes(path));
        Assert.Equal(1, channels);
        var meter = new LoudnessMeter(channels);
        meter.Add(samples);
        return 10 * Math.Log10(meter.Measure().Power);
    }

    [Theory]
    [InlineData("podcast", -16)]
    [InlineData("YouTube", -14)]
    [InlineData("-18", -18)]
    [InlineData("-18.5", -18.5)]
    public async Task BringsTheAudioToALoudness(string loudness, double expected) {
        server.Audio = Tones.Mp3(1000, 1);
        WriteScript();
        string path = Path.Combine(folder, "a.wav");
        Assert.Equal(0, await RunAsync("--loudness", loudness, ScriptPath, "-o", path));
        Assert.Equal("", error.ToString());
        Assert.Equal(expected, Lufs(path), 0.5);
        Assert.Contains(FormattableString.Invariant($"The loudness is {expected:0.0} LUFS."),
                        output.ToString());
    }

    [Theory]
    [InlineData("-31")]
    [InlineData("-9")]
    [InlineData("14")]
    [InlineData("loud")]
    [InlineData("--force")]
    public async Task SaysWhatIsWrongWithALoudness(string loudness) {
        WriteScript();
        Assert.Equal(2, await RunAsync(ScriptPath, "--loudness", loudness));
        Assert.Contains($"The loudness can't be '{loudness}'", error.ToString());
        Assert.Contains("from -30 to -10", error.ToString());
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task SaysWhichChaptersAreTooQuietForAnAudiobook() {
        server.Audio = Tones.Mp3(1000, 1);
        File.WriteAllText(ScriptPath, "Title\n\nVoices\n\nMara: Nadia\n\nScript\n\n" +
                                      "## The Storm\n\nMara: Hello.\n\n## Dawn\n\nMara: [volume=40] Bye.\n");
        Assert.Equal(0, await RunAsync(ScriptPath, "--chapters", "--loudness", "audiobook"));
        Assert.Contains("The loudness is -20.0 dB RMS.", output.ToString());
        Assert.Matches(@"has to be: .*Dawn \(-3\d\.\d dB RMS\)", output.ToString());
    }

    [Fact]
    public async Task TestsTheKeyWithoutGenerating() {
        Assert.Equal(0, await RunAsync("--test-key"));
        Assert.Contains("the key works", output.ToString());
        SentRequest request = Assert.Single(server.Requests);
        Assert.Equal("Bearer key", request.Authorization);
        Assert.EndsWith("/account", request.Url);

        server.FirstReplies.Enqueue(FakeTaskAgi.Reply(HttpStatusCode.Unauthorized, "{}"));
        Assert.Equal(1, await RunAsync("--test-key"));
        Assert.Contains("missing or wrong", error.ToString());

        environmentKey = null;
        Assert.Equal(1, await RunAsync("--test-key"));
        Assert.Contains(ApiKey.Missing, error.ToString());
        Assert.Equal(2, server.Requests.Count);
    }

    [Fact]
    public async Task SavesAKeyThatIsGivenOrTyped() {
        environmentKey = null;
        Assert.Equal(0, await RunAsync("--set-key", "first"));
        Assert.Equal("first", Keys.Find());
        Assert.Equal("Bearer first", Assert.Single(server.Requests).Authorization);

        Keys.Save("", 16);
        input = " typed \n";
        Assert.Equal(0, await RunAsync("--set-key"));
        Assert.Equal("typed", Keys.Find());
        Assert.Equal(16, Keys.FindRolloverDay());
        Assert.DoesNotContain("environment variable", output.ToString());

        environmentKey = "key";
        Assert.Equal(0, await RunAsync("--set-key", "typed"));
        Assert.Contains("environment variable", output.ToString());
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "y", "new")]
    [InlineData(HttpStatusCode.OK, "n", "old")]
    [InlineData(HttpStatusCode.OK, "", "old")]
    [InlineData(HttpStatusCode.Forbidden, "", "old")] // it may still work
    [InlineData(HttpStatusCode.Unauthorized, "", "new")]
    public async Task AsksBeforeReplacingAKeyThatWorks(HttpStatusCode status, string answer,
                                                       string expected) {
        Keys.Save("old", 1);
        // The new key is checked first, and it works.
        const string Account = """{"usage":{"minutes_used":1,"remaining_minutes":2}}""";
        server.FirstReplies.Enqueue(FakeTaskAgi.Reply(HttpStatusCode.OK, Account));
        server.FirstReplies.Enqueue(FakeTaskAgi.Reply(status, Account));
        input = answer;

        Assert.Equal(expected == "new" ? 0 : 1, await RunAsync("--set-key", "new"));

        Assert.Equal(expected, Keys.FindSaved());
        Assert.Equal(["Bearer new", "Bearer old"], server.Requests.Select(r => r.Authorization));
        Assert.Equal(status != HttpStatusCode.Unauthorized,
                     output.ToString().Contains("Replace it?"));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "doesn't accept this key")]
    [InlineData(HttpStatusCode.Forbidden, "couldn't be checked")]
    public async Task NeverSavesAKeyThatDoesntWork(HttpStatusCode status, string message) {
        Keys.Save("old", 1);
        server.FirstReplies.Enqueue(FakeTaskAgi.Reply(status, "{}"));
        input = "y";
        Assert.Equal(1, await RunAsync("--set-key", "bad"));
        Assert.Contains(message, error.ToString());
        Assert.Equal("", output.ToString()); // it doesn't ask
        Assert.Equal("old", Keys.FindSaved());
    }

    [Theory]
    [InlineData("")]
    [InlineData("a b")]
    public async Task RefusesWhatCantBeAKey(string key) {
        Keys.Save("old", 1);
        Assert.Equal(1, await RunAsync("--set-key", key));
        Assert.Contains("isn't a key", error.ToString());
        Assert.Equal("old", Keys.FindSaved());
    }

    // Writes a script with a dialog before its chapters, which it has none of if "chapters" is
    // empty.
    void WriteChapters(string chapters = "## The Storm\n\nTom: Hello.\n\n## Dawn\n\nMara: Bye.\n") {
        server.Audio = Tones.Mp3(1000, 1);
        File.WriteAllText(ScriptPath, "Title\n\nVoices\n\nMara: Nadia\nTom: Amina\n\nScript\n\n" +
                                      $"Mara: Who's there?\n\n{chapters}");
    }

    [Fact]
    public async Task MakesAFileForEachChapter() {
        WriteChapters();
        string chapters = Path.Combine(folder, "other-Chapters");
        string[] args = [ScriptPath, "--chapters", "-o", Path.Combine(folder, "other.wav")];
        Assert.Equal(0, await RunAsync(args));
        Assert.Equal("", error.ToString());
        Assert.Contains($"Saved 3 files in {chapters}", output.ToString());
        Assert.Contains("The loudness is -", output.ToString());
        Assert.Equal(["00-Opening.wav", "01-The_Storm.wav", "02-Dawn.wav", "Title.m3u8"],
                     Directory.GetFiles(chapters).Select(Path.GetFileName).Order());
        Assert.False(File.Exists(Path.Combine(folder, "other.wav")));

        // It doesn't pay for anything before it finds that the folder is there.
        WriteChapters("## The Storm\n\nTom: Something new.\n");
        int requests = server.Requests.Count;
        Assert.Equal(1, await RunAsync(args));
        Assert.Contains("already exists", error.ToString());
        Assert.Equal(requests, server.Requests.Count);
        Assert.Equal(0, await RunAsync([.. args, "--force"]));
        Assert.Equal(4, Directory.GetFiles(chapters).Length);
    }

    [Fact]
    public async Task MakesSubtitles() {
        WriteScript();
        server.Audio = Tones.Mp3(1000, 1);
        // A mistake in a name is found before anything is paid for.
        Assert.Equal(1, await RunAsync(ScriptPath, "--unnamed", "Tim"));
        Assert.Contains("no character called 'Tim'", error.ToString());
        Assert.DoesNotContain(server.Requests, request => request.Method == "POST");

        Assert.Equal(0, await RunAsync(ScriptPath, "--unnamed", "tom"));
        string path = Path.Combine(folder, "play.srt");
        Assert.Matches(@"^1\r\n00:00:00,\d{3} --> 00:00:01,\d{3}\r\nMara: Who's there\?\r\n\r\n" +
                       @"2\r\n00:00:01,\d{3} --> 00:00:02,\d{3}\r\nHello\.\r\n\r\n$",
                       File.ReadAllText(path));

        // Subtitles that are there may have been put right by hand.
        File.Delete(AudioPath);
        File.WriteAllText(path, "mine");
        Assert.Equal(1, await RunAsync(ScriptPath, "--subtitles"));
        Assert.Contains("play.srt already exists", error.ToString());
        Assert.Equal(0, await RunAsync(ScriptPath));
        Assert.Equal("mine", File.ReadAllText(path));
    }

    [Fact]
    public async Task MakesSubtitlesForEachChapter() {
        WriteChapters();
        Assert.Equal(0, await RunAsync(ScriptPath, "--chapters", "--subtitles"));
        string chapters = Path.Combine(folder, "play-Chapters");
        Assert.Equal(["00-Opening.srt", "01-The_Storm.srt", "02-Dawn.srt"],
                     Directory.GetFiles(chapters, "*.srt").Select(Path.GetFileName).Order());
        // Its times are from the start of the chapter.
        Assert.StartsWith("1\r\n00:00:00,",
                          File.ReadAllText(Path.Combine(chapters, "02-Dawn.srt")));
    }

    [Fact]
    public async Task TagsTheFilesWithTheMetadata() {
        WriteChapters();
        string script = File.ReadAllText(ScriptPath);
        File.WriteAllText(ScriptPath, script.Replace(
            "Title\n\n", "Title\n\nMetadata\n\nAuthor: Zoé Doe\nCover: cover.jpg\n\n"));
        byte[] cover = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];
        File.WriteAllBytes(Path.Combine(folder, "cover.jpg"), cover);

        string audio = Path.Combine(folder, "other.flac");
        Assert.Equal(0, await RunAsync(ScriptPath, "-o", audio));
        Assert.Contains("ARTIST=Zoé Doe", FlacReader.ReadComments(File.ReadAllBytes(audio)));
        Assert.Contains("TITLE=Title", FlacReader.ReadComments(File.ReadAllBytes(audio)));

        Assert.Equal(0, await RunAsync(ScriptPath, "-o", audio, "--chapters"));
        string chapters = Path.Combine(folder, "other-Chapters");
        Assert.Equal(cover, File.ReadAllBytes(Path.Combine(chapters, "cover.jpg")));
        Assert.Contains("TRACKNUMBER=2", FlacReader.ReadComments(
            File.ReadAllBytes(Path.Combine(chapters, "01-The_Storm.flac"))));
        Assert.StartsWith("#EXTM3U\n", File.ReadAllText(Path.Combine(chapters, "Title.m3u8")));
    }

    [Fact]
    public async Task NeedsChaptersToMakeAFileForEach() {
        WriteChapters("### Only a section\n\nTom: Hello.\n");
        Assert.Equal(1, await RunAsync(ScriptPath, "--chapters"));
        Assert.Contains("has no chapters", error.ToString());
        Assert.DoesNotContain(server.Requests, request => request.Method == "POST");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MarksTheChapters(bool marks) {
        WriteChapters();
        string path = Path.Combine(folder, "play.flac");
        string[] args = [ScriptPath, "-o", path, .. marks ? [] : new[] { "--no-chapter-marks" }];
        Assert.Equal(0, await RunAsync(args));
        IReadOnlyList<string> comments = FlacReader.ReadComments(File.ReadAllBytes(path));
        Assert.Equal(marks ? ["CHAPTER001NAME=Opening", "CHAPTER002NAME=The Storm",
                              "CHAPTER003NAME=Dawn"] : [],
                     comments.Where(comment => comment.Contains("NAME=")));
    }
}
