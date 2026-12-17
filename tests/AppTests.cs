// SPDX-License-Identifier: MIT
//
// Tests that run the whole app on real files, with only TaskAGI replaced.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Xunit;

public sealed class AppTests: IDisposable {
    readonly FakeTaskAgi server = new();
    readonly string folder = Directory.CreateTempSubdirectory("script2audio").FullName;
    readonly StringWriter output = new();
    readonly StringWriter error = new();

    string ScriptPath => Path.Combine(folder, "play.s2a");
    string AudioPath => Path.Combine(folder, "play.mp3");

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    Task<int> RunAsync(params string[] args) {
        return App.RunAsync(args, new HttpClient(server), "key", Path.Combine(folder, "speech"),
                            output, error);
    }

    // Writes a script with two dialogs. Tom's voice is on line 6, and his words on line 12.
    void WriteScript(string voice = "Amina", string words = "Hello.") {
        File.WriteAllText(ScriptPath,
            $"Title\n\nVoices\n\nMara: Nadia\nTom: {voice}\n\nScript\n\n" +
            $"Mara: Who's there?\n\nTom: {words}\n");
    }

    // Returns the samples of the audio that was saved.
    float[] Audio() => Tones.Decode(File.ReadAllBytes(AudioPath)).Samples;

    // Checks that Nadia speaks at full volume, and then Tom at half of it.
    void AssertTomIsHalfAsLoud() {
        Assert.Equal(0.25, Tones.Level(Audio(), 1000, 0.5), 0.01);
        Assert.Equal(0.125, Tones.Level(Audio(), 1000, 1.5), 0.01);
    }

    [Theory]
    [InlineData("amina")]
    [InlineData("clone_42")]
    [InlineData("clone_Dad")]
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

    [Fact]
    public async Task AppliesVoiceOptions() {
        server.Audio = Tones.Mp3(1000, 1);
        WriteScript("Nadia; directable; speed=0.9; volume=50; language=en [wry]");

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
    [InlineData("153", "no library voice or clone")]
    [InlineData("af_alloy", "standard voices")]
    [InlineData("Amina; directable", "as directable, so it can't have that option")]
    [InlineData("clone_42; directable", "as directable, so it can't have that option")]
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

    [Fact]
    public async Task MixesSoundsWithTheSpeech() {
        server.Audio = Tones.Mp3(1000, 1);
        File.WriteAllBytes(Path.Combine(folder, "bell.wav"), Tones.Wav(2000, 1));
        File.WriteAllText(ScriptPath, "Title\nVoices\nMara: Nadia\nSounds\nbell: bell.wav\n" +
                                      "Script\n{bell}\n\nMara: [delay=0.5] Hi.");
        Assert.Equal(0, await RunAsync(ScriptPath));
        Assert.Equal(0.25, Tones.Level(Audio(), 2000, 0.5), 0.02);
        Assert.Equal(0.25, Tones.Level(Audio(), 1000, 2), 0.02);
        Assert.Equal(2.5, Tones.Length(Audio()), 0.05);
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

    [Theory]
    [InlineData("play.txt")]
    [InlineData("play")]
    [InlineData("play.s2a.txt")]
    public async Task RefusesOtherExtensions(string name) {
        WriteScript();
        string path = Path.Combine(folder, name);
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
    public async Task ShowsUsageForABadCommandLine(params string[] args) {
        Assert.Equal(2, await RunAsync(args));
        Assert.Contains("Usage:", error.ToString());
    }
}
