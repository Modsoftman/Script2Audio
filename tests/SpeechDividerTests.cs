// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for dividing a dialog along with its speech: that nothing has to be generated again, and
// that the parts sound like the whole. Speech is a tone, with silence where it pauses.

using System;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

public sealed class SpeechDividerTests: IDisposable {
    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;
    readonly SpeechCache speeches;
    readonly DialogSampler sampler;

    public SpeechDividerTests() {
        speeches = new SpeechCache(null, folder); // so nothing can be generated
        sampler = new DialogSampler(speeches);
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);

    static ScriptDocument Read(string entry) => ScriptDocumentFile.Read(Encoding.UTF8.GetBytes(
        "T\n\nVoices\n\nMara: Nadia\n\nPronunciations\n\nNew York: Noo Yawk\n\n" +
        $"Script\n\n{entry}\n"));

    // Returns speech that is heard in "spoken", in seconds. It has no header, as TaskAGI's hasn't.
    static byte[] Speak(params (double From, double To)[] spoken) {
        var joiner = new Mp3Joiner();
        joiner.Add(Tones.Mp3(500, spoken[^1].To, time =>
            spoken.Any(part => time >= part.From && time < part.To) ? 0.25 : 0, silence: 0.4));
        return joiner.ToArray();
    }

    byte[] SpeechOf(ScriptEntry entry) => speeches.Find(DialogSampler.ReadDialog(entry))?.Invoke();

    [Fact]
    public void ThePartsSoundLikeTheWhole() {
        ScriptDocument document = Read("Mara: [sad; take=2] He opened the door. Nobody was there.");
        ScriptEntry entry = document.Entries[0];
        byte[] whole = Speak((0.1, 1.5), (2, 3.2));
        Dialog dialog = DialogSampler.ReadDialog(entry);
        speeches.AddTake(dialog, Speak((0.1, 3)));
        speeches.AddTake(dialog, whole);
        var keeper = new TakeKeeper(sampler);
        keeper.Settle(document);

        entry.Text = entry.Text.Replace("door. ", "door.\n\n");
        sampler.Split(entry, out string problem);
        Assert.Null(problem);
        keeper.Settle(document);
        Assert.Equal(["Mara: [sad] He opened the door.", "Mara: [sad] Nobody was there."],
                     document.Entries.Select(e => e.Text));

        float[] expected = Tones.Decode(whole).Samples;
        float[][] parts = document.Entries.Select(e => Tones.Decode(SpeechOf(e)).Samples).ToArray();
        Assert.Equal(expected.Length, parts.Sum(part => part.Length));
        // The words of the second part start after about a tenth of a second.
        Assert.InRange(Tones.Length(parts[0]), 1.85, 1.95);
        float[] joined = [.. parts[0], .. parts[1]];
        Assert.All(Enumerable.Range(0, joined.Length),
                   i => Assert.Equal(expected[i], joined[i], 0.002f));

        // Joined again, it has the take that it had.
        ScriptEntry second = document.Entries[1];
        ScriptDocument.DropSharedSettings(entry, second);
        string text = entry.Text + "\n" + ScriptDocument.TextToJoin(entry, second);
        document.Entries.Remove(second);
        entry.Text = text;
        keeper.Settle(document);
        Assert.Equal("2", entry.Take);
        Assert.Equal(whole, SpeechOf(entry));
    }

    // From the times alone, the second pause could as well be after "and". These are those of the
    // example's own speech.
    [Fact]
    public void ADivisionSaysWhereAPauseIs() {
        ScriptDocument document = Read(
            "Mara: Keeva turned off the radio and walked towards the door.");
        ScriptEntry entry = document.Entries[0];
        speeches.AddTake(DialogSampler.ReadDialog(entry),
                         Speak((0.06, 0.79), (1.59, 2.97), (3.59, 5.63)));
        entry.Text = entry.Text.Replace("radio ", "radio\n\n");
        sampler.Split(entry, out string problem);
        Assert.Null(problem);
        Assert.InRange(Tones.Length(Tones.Decode(SpeechOf(document.Entries[0])).Samples), 3, 3.55);
    }

    // Someone may have paid for another performance of one of the parts.
    [Fact]
    public void NoTakeIsReplacedOrAddedTwice() {
        byte[] other = FakeMp3.Clip(2);
        ScriptDocument document = Read("Mara: Yes.\n\nMara: Yes. No.");
        speeches.AddTake(DialogSampler.ReadDialog(document.Entries[0]), other);
        speeches.AddTake(DialogSampler.ReadDialog(document.Entries[1]),
                         Speak((0.1, 0.6), (1, 1.5)));
        for(int i = 0; i < 2; i++) {
            document.Entries[1].Text = "Mara: Yes.\n\nNo.";
            sampler.Split(document.Entries[1], out _);
            Assert.Equal(["", "2", ""], document.Entries.Select(entry => entry.Take));
            document.Entries.RemoveAt(2);
        }
        Assert.Equal(other, SpeechOf(document.Entries[0]));
        Assert.Equal([1, 2], sampler.FindTakes(document.Entries[0]));
    }

    // The words are divided all the same.
    [Theory]
    [InlineData("He opened|the door.", "pause")]
    [InlineData("He left. [sigh]|Nobody came.", "vocal sound")]
    [InlineData("He left.|[sad] [laughs] Nobody came.", "vocal sound")]
    [InlineData("I love New|York.", "pronunciation")]
    public void OnlyCutsWhereItIsSure(string words, string reason) {
        ScriptDocument document = Read("Mara: " + words.Replace('|', ' '));
        ScriptEntry entry = document.Entries[0];
        bool hasPause = reason != "pause";
        speeches.AddTake(DialogSampler.ReadDialog(entry),
                         hasPause ? Speak((0.1, 1), (1.5, 2.5)) : Speak((0.1, 2)));
        entry.Text = "Mara: " + words.Replace("|", "\n\n");
        sampler.Split(entry, out string problem);
        Assert.Contains(reason, problem);
        Assert.Equal(2, document.Entries.Count);
        Assert.All(document.Entries, part => Assert.Null(SpeechOf(part)));
    }
}
