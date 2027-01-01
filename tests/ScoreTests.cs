// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The written durations and source positions must agree with the music that actually plays.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

public class ScoreTests {
    // A high accompaniment still belongs to the left hand. Selecting it must play the
    // whole chord, with the pedal, even when the other hand crosses underneath.
    [Fact]
    public void AHandOwnsItsStrikesEvenAfterTheKeysComeUp() {
        const string text = "[piano, t=60 m=3/4 ped=bar { h=l (C3 E5) R:2 | " +
                            "h=r ped=off C2 R:2 }]";
        SynthTune tune = SynthRecipe.ReadTune(text);
        var score = new Score(tune);
        var left = score.VisibleNotes(new HashSet<int> { 0 });
        Assert.Equal(2, left.Count);
        Assert.All(left, i => Assert.Equal(3, tune.Notes[i].Seconds));
        var right = Assert.Single(score.VisibleNotes(new HashSet<int> { 1 }));
        Assert.Equal(1, tune.Notes[right].Seconds);
        Assert.Empty(tune.FindKeys(1.5, null));
        Assert.All(score.Signs.Where(s => s.Heads.Count > 0), s => Assert.Equal(1, s.End));
    }

    [Fact]
    public void OnlyASustainedChangeCanMoveASuggestedKey() {
        // Include the pickup in C. Visit D for two bars, then settle in it later.
        // A written key must take over even if the notes still point to D.
        const string text = "[piano, C4:8 m=4/4 4{ C4 E4 G4 C5 } 2{ D4 F#4 A4 D5 } " +
                            "4{ C4 E4 G4 C5 } " +
                            "4{ D4 F#4 A4 D5 } k=G 4{ D4 F#4 A4 D5 }]";
        SynthTune tune = SynthRecipe.Parse(text).Tune;
        var score = new Score(tune, inferKeys: true);
        Assert.Equal(new[] { (0d, "C", true), (20.25, "D", true), (28.25, "G", false) },
                     score.Keys.Select(k => (k.Start, k.Signature.Name, k.Inferred)));
        Assert.Single(new Score(tune).Keys);
    }

    [Fact]
    public void MinorFormsFollowTheNotesBetweenKeyChanges() {
        const string text = "[flute, m=4/4 4{ A4 C5 E5 A4 A4 F5 G5 A4 } " +
                            "k=A- E5 F5 G#5 A5 { k=D- A4 B4 C#5 D5 } A4 C5 E5 A5]";
        SynthTune tune = SynthRecipe.ReadTune(text);
        var written = new Score(tune);
        var inferred = new Score(tune, inferKeys: true);
        string[] Labels(Score score) => new ScoreLayout(score, new HashSet<int>()).Keys
            .Select(key => key.Label).ToArray();

        Assert.Equal(["k=A-", "k=D-", "k=A-"], Labels(written));
        Assert.Equal(["A- [nat.]", "k=A- [harm.]", "k=D- [mel.]", "k=A-"], Labels(inferred));
        Assert.Equal(written.Keys, inferred.Keys.Skip(1).Select(k => k with { MinorForm = null }));
    }

    // F4 must sound natural even where the staff says F sharp. A change of key in
    // braces also has to end there, without changing even the length of a random wait.
    [Fact]
    public void AKeySignatureChangesOnlyTheSpelling() {
        const string text = "[flute, k=G+ F#4 F4 F4 F#4 F4 { k=Ab- Cb5 C5 } F#4 T:1..3 G4]";
        string plain = text.Replace("k=G+ ", "").Replace("k=Ab- ", "");
        SynthTune tune = SynthRecipe.Parse(text).Tune;
        SynthTune original = SynthRecipe.Parse(plain).Tune;
        Assert.Equal(original.Notes.Select(n => (n.Start, n.Pitches[0].Frequency)),
                     tune.Notes.Select(n => (n.Start, n.Pitches[0].Frequency)));
        var score = new Score(tune);
        Assert.Equal(new string[] { null, "n", null, "#", "n", null, "n", null, null },
                     score.Signs.SelectMany(sign => sign.Heads).Select(head => head.Accidental));
    }

    [Fact]
    public void EveryExampleKeepsEveryWordAndStrike() {
        string folder = Path.Combine(AppContext.BaseDirectory, "docs", "example");
        var examples = ExampleScript.FindAll(folder);
        Assert.NotEmpty(examples);
        foreach(ExampleScript example in examples) {
            ScriptDocument document = ScriptDocumentFile.Read(File.ReadAllBytes(example.FilePath));
            foreach(SoundEntry sound in document.Sounds.Concat(document.InlineSounds)) {
                if(!sound.IsRecipe || SoundSampler.IsTbd(sound.Path)) continue;
                SynthRecipe recipe = SynthRecipe.Parse(sound.Path);
                if(recipe.Tune is null || SynthRecipe.HasTicks(recipe.Name)) continue;
                CheckScore(sound.Path);
            }
        }
    }

    static void CheckScore(string text) {
        SynthTune tune = SynthRecipe.ReadTune(text);
        var score = new Score(tune);
        Assert.Equal(Enumerable.Range(0, tune.Notes.Count), score.VisibleNotes(new HashSet<int>())
                                                                .Order());
        var signs = score.Signs.Where(s => s.Word is not null).ToLookup(s => s.Word);
        foreach(SynthWord word in tune.Words) {
            Assert.Equal(word.Token.Text, text[word.Token.Start..word.Token.End]);
            Assert.NotEmpty(signs[word]);
            // Both hands of a split chord have to last as long as the chord.
            foreach(var staff in signs[word].GroupBy(s => s.Staff)) {
                Fraction written = Fraction.Zero;
                double time = word.Start;
                foreach(ScoreSign sign in staff) {
                    Assert.Equal(time, sign.Start, 8);
                    written += sign.Length;
                    time = sign.End;
                }
                Assert.Equal(word.Length, written);
                Assert.Equal(word.End, time, 8);
            }
            Assert.Equal(word.Tones.Select(tone => tone.Note).Order(),
                         signs[word].SelectMany(s => s.Heads).Select(h => h.Note).Distinct()
                                    .Order());
        }
    }

    [Fact]
    public void PartsMeetInSecondsEvenWithSeparateBarLines() {
        const string text = "[music, m=4/4 { i=flute t=60 C5 D5 E5 F5 | " +
                            "i=oboe t=120 C4:1 D4:1 }]";
        var score = new Score(SynthRecipe.ReadTune(text));
        Assert.Single(score.Bars, b => b.Staff == 0);
        var second = score.Bars.Single(b => b.Staff == 1 && b.Number == 2);
        Assert.Equal(score.Signs.Single(s => s.Word.Token.Text == "E5").Start, second.Start);

        var duet = new Score(SynthRecipe.ReadTune("[flute, { C5 | E5 F5 }]"));
        ScoreSign rest = Assert.Single(duet.Signs, s => s.Word is null);
        Assert.Equal(new Fraction(1, 1), rest.Length);
        Assert.Equal(duet.Seconds, rest.End);
    }

    [Fact]
    public void RepeatingATieKeepsItsWordButStrikesAgain() {
        const string text = "[piano, C4:8 m=3/4 2{ 2{ Bb2:1~ A#4:2 } }]";
        SynthTune tune = SynthRecipe.ReadTune(text);
        var score = new Score(tune);
        var tied = score.Signs.Where(s => s.Word?.Token.Text == "Bb2:1~").ToList();
        Assert.Equal(8, tied.Count);
        Assert.Single(tied.Select(s => s.Word.Token.Start).Distinct());
        Assert.Equal(4, tied.Select(s => s.Heads.Single().Note).Distinct().Count());
        Assert.Equal(new[] { 0, 0.25, 1.75, 3.25, 4.75, 6.25, 7.75, 9.25, 10.75 },
                     score.Bars.Where(b => b.Staff == 0).Select(b => b.Start));
        Assert.Equal(3, score.Repeats.Count);
        // A tied note which changes hands is played only by the hand that struck it.
        Assert.Equal(new[] { 0 }, score.VisibleNotes(new HashSet<int> { 1 }));
    }
}
