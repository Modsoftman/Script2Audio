// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for subtitles: that they are there when their words are spoken, that they are easy to read,
// and that nothing in the script is lost. Speech is a tone, with silence where it pauses.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Xunit;

public class SubtitlesTests {
    static readonly ExportOptions Plain = ExportOptions.Default with { Subtitles = true };

    // Returns the mix of "blocks". Each dialog lasts for the seconds that "spoken" has for it, from
    // the start of its first part to the end of its last, and is only heard during them. Without
    // any, it takes as long as its words need.
    static MixLayout LayOut(string blocks, params (double From, double To)[][] spoken) {
        string text = "Title\nVoices\nMara: Nadia\nTom: Amina\nPronunciations\nSQL: sequel\n" +
                      $"Script\n{blocks}";
        CheckResult check = ScriptParser.Parse(Encoding.UTF8.GetBytes(text));
        Assert.True(check.Script is not null, string.Join("\n", check.Problems));
        int next = 0;
        return new MixLayout(check.Script, block => {
            (double From, double To)[] parts = next < spoken.Length ? spoken[next++]
                : [(0, Math.Max(1, ((Dialog)block).Text.Length / 15.0))];
            return ClipAudio.LoadSpeech(Tones.Mp3(500, parts[^1].To, time =>
                parts.Any(part => time >= part.From && time < part.To) ? 0.25 : 0));
        });
    }

    static string[] TextOf(IReadOnlyList<Subtitle> subtitles) =>
        subtitles.Select(subtitle => string.Join('|', subtitle.Lines)).ToArray();

    // The second part is much faster than the first, and the third has a pause where there is no
    // punctuation. Spread evenly, nothing would be in the right place.
    [Fact]
    public void FollowTheSpeechWhenItsPaceIsUneven() {
        IReadOnlyList<Subtitle> subtitles = Subtitles.Make(LayOut(
            "Mara: He opened the door. Nobody was there, and yet the old lamp was burning.",
            [(0, 3), (4, 5), (6.4, 7.4), (7.9, 8.9)]), Plain);
        Assert.Equal("He opened the door.", TextOf(subtitles)[0]);
        Assert.Equal("Nobody was there,", TextOf(subtitles)[1]);
        Assert.Equal("and yet the old lamp was burning.",
                     string.Join(' ', subtitles.Skip(2).SelectMany(s => s.Lines)));
        Assert.Equal(0, subtitles[0].Start, 60.0);
        Assert.Equal(4000, subtitles[1].Start, 60.0);
        Assert.Equal(6400, subtitles[2].Start, 60.0);
        // It is gone before the next one, as there is a long pause.
        Assert.InRange(subtitles[0].End, 3000, 3500);
    }

    [Fact]
    public void HaveTheWordsAsTheyAreWritten() {
        IReadOnlyList<Subtitle> subtitles = Subtitles.Make(LayOut(
            "Mara: [wry; speed=0.9] I know SQL. [laugh] Do “you”—really?"), Plain);
        Assert.Equal("I know SQL. Do “you”—really?",
                     string.Join(' ', subtitles.SelectMany(subtitle => subtitle.Lines)));
    }

    [Fact]
    public void NameTheSpeakerWhenItChanges() {
        MixLayout layout = LayOut("Mara: One.\n\nMara: Two.\n\nTom: Three.\n\nMara: Four.");
        Assert.Equal(["One.", "Two.", "Three.", "Four."], TextOf(Subtitles.Make(layout, Plain)));
        ExportOptions named = Plain with { SpeakerNames = true };
        Assert.Equal(["Mara: One.", "Two.", "Tom: Three.", "Mara: Four."],
                     TextOf(Subtitles.Make(layout, named)));
        // One that isn't named still counts as a change.
        Assert.Equal(["Mara: One.", "Two.", "Three.", "Mara: Four."],
                     TextOf(Subtitles.Make(layout, named with { Unnamed = "tom" })));
    }

    // Mara has the most dialogs, but Tom has more to say.
    [Theory]
    [InlineData("Mara", "Tom", "", "Tom")]
    [InlineData("Mara", "Tom", "Ann", "Tom")]
    [InlineData("Mara", "Tom", "mara", "Mara")]
    [InlineData("Mara", "Tom", ExportOptions.Nobody, ExportOptions.Nobody)]
    [InlineData("narrator", "Tom", "", "narrator")]
    [InlineData("Old Narrator", "Tom", "", "Old Narrator")]
    public void SuggestWhoseNameToLeaveOut(string first, string second, string last,
                                           string expected) {
        ScriptDocument script = ScriptDocumentFile.Read(Encoding.UTF8.GetBytes(
            $"Title\n\nVoices\n\n{first}: Nadia\n{second}: Amina\n\nScript\n\n" +
            $"{first}: [with a long and careful description of the mood] Yes.\n\n{first}: No.\n\n" +
            $"{second}: There is a good deal more to say than that.\n"));
        Assert.Equal(expected, Subtitles.SuggestUnnamed(script, last));
    }

    [Fact]
    public void ShareASubtitleWhenTwoSpeakAtOnce() {
        IReadOnlyList<Subtitle> subtitles = Subtitles.Make(LayOut(
            "Mara: Stay here.\n\nTom: [delay=-2] I can't.", [(0, 4)], [(0, 4)]), Plain);
        Assert.Equal(["Stay here.", "- Stay here.|- I can't.", "I can't."], TextOf(subtitles));
        Assert.Equal(2000, subtitles[1].Start, 100.0);
        Assert.Equal(4000, subtitles[2].Start, 500.0);

        // Cutting someone off a little isn't worth another subtitle.
        subtitles = Subtitles.Make(LayOut(
            "Mara: Stay here.\n\nTom: [delay=-0.3] I can't.", [(0, 2)], [(0, 2)]), Plain);
        Assert.Equal(["Stay here.", "I can't."], TextOf(subtitles));
    }

    [Theory]
    [InlineData("The harbour was quiet that morning, quieter than anyone could remember, and the " +
                "boats lay still on the grey water while Mr. Penn walked slowly along the wall " +
                "looking for the one with the blue sail that his brother had promised to leave " +
                "for him before the storm came in — if it ever came. It was not there. He " +
                "counted them again: twelve, thirteen, fourteen boats and not one blue sail", 42)]
    [InlineData("その朝、港は静かだった。誰も覚えていないほど静かで、船は灰色の水の上にじっと" +
                "浮かんでいた。彼は「青い帆の船」を探しながら、ゆっくりと壁に沿って歩いた。", 16)]
    public void AreEasyToReadAndLoseNothing(string words, int widest) {
        MixLayout layout = LayOut($"Mara: {words}");
        IReadOnlyList<Subtitle> subtitles = Subtitles.Make(layout, Plain);
        Assert.True(subtitles.Count > 1);
        Assert.All(subtitles, subtitle => {
            Assert.InRange(subtitle.Lines.Count, 1, 2);
            Assert.All(subtitle.Lines, line => Assert.InRange(line.Length, 1, widest));
            Assert.InRange(subtitle.End - subtitle.Start, 500, 8000);
        });
        Assert.All(subtitles.Zip(subtitles.Skip(1)),
                   pair => Assert.True(pair.First.End <= pair.Second.Start));
        Assert.True(subtitles[^1].End <= layout.Seconds * 1000 + 1);
        string separator = widest == 42 ? " " : "";
        Assert.Equal(words, string.Join(separator, subtitles.SelectMany(s => s.Lines)));
    }

    // None of these has anything to match, and the last is a word that doesn't fit in a line.
    [Fact]
    public void ManageWithOddSpeech() {
        MixLayout silent = LayOut("Mara: Hello, you.", [(1, 1)]);
        Assert.Equal(["Hello, you."], TextOf(Subtitles.Make(silent, Plain)));
        string word = new('a', 60);
        Assert.Equal([word], TextOf(Subtitles.Make(LayOut($"Mara: {word}"), Plain)));
    }
}
