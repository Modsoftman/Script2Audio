// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for undo and redo without the GUI: what becomes one step, what each is called, and that
// going to any of them gives back exactly what there was.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

public class ScriptHistoryTests {
    const string Script = """
        The Visitor

        Voices

        Mara: Nadia; volume=50
        Tom: Victor

        Sounds

        door: door.mp3

        Script

        Mara: [sad] Who's there?

        {door; under}

        Tom: Me.

        """;

    // A clock that only moves when it is told to.
    sealed class Clock: TimeProvider {
        DateTimeOffset now = DateTimeOffset.UnixEpoch;

        public override DateTimeOffset GetUtcNow() => now;

        public void Wait(double seconds) => now += TimeSpan.FromSeconds(seconds);
    }

    readonly Clock clock = new();
    readonly ScriptDocument document =
        ScriptDocumentFile.Read(Encoding.UTF8.GetBytes(Script.ReplaceLineEndings("\n")));
    readonly ScriptHistory history;

    public ScriptHistoryTests() {
        history = new ScriptHistory(document, "Start", clock);
    }

    VoiceEntry Mara => document.Voices[0];
    SoundEntry Door => document.Sounds[0];
    ScriptEntry Dialog => document.Entries[0];
    SoundCue Cue => document.Entries[1].Cue;

    string Last => history.Steps[history.Index].Description;

    string Text() => Encoding.UTF8.GetString(ScriptDocumentFile.Write(document));

    // Does "change", and returns what the step for it is called.
    string Describe(Action change) {
        int index = history.Index;
        change();
        history.Break();
        Assert.Equal(index + 1, history.Index);
        return Last;
    }

    // Types "text" at the end of "entry", letter by letter.
    void Type(TextEntry entry, string text) {
        foreach(char letter in text) {
            entry.Text += letter;
            history.Record();
        }
    }

    [Fact]
    public void DescribesComments() {
        Assert.Equal("Comment out Mara's dialog “Who's there?”",
                     Describe(() => document.ToggleComment(Dialog)));
        Assert.Equal("Uncomment Mara's dialog “Who's there?”",
                     Describe(() => document.ToggleComment(Dialog)));
        Assert.Equal("Comment out sound “door”",
                     Describe(() => document.ToggleComment(Door)));
        Assert.Equal("Change comment “// door: door.mp3”", Describe(() => Door.Text += "3"));
        Assert.Equal("Add a comment to Mara's dialog “Who's there?”",
                     Describe(() => Dialog.Text = "// note\n" + Dialog.Text));
        Assert.Equal("Change a comment of Mara's dialog “Who's there?”",
                     Describe(() => Dialog.Text = Dialog.Text.Replace("note", "nope")));
        Assert.Equal("Remove a comment from Mara's dialog “Who's there?”",
                     Describe(() => Dialog.Text = Dialog.Text.Replace("// nope\n", "")));
        var block = new ScriptEntry(document, "/* {door}\n\n## Two */");
        Describe(() => document.Entries.Add(block));
        Assert.Equal("Uncomment 2 entries", Describe(() => document.ToggleComment(block)));
    }

    [Fact]
    public void DescribesSettings() {
        Assert.Equal("Set volume to 80% for the script",
                     Describe(() => document.Options.Volume = "80"));
        Assert.Equal("Set pitch to -1 for all the voices",
                     Describe(() => document.VoiceOptions.Pitch = "-1"));
        Assert.Equal("Set pitch to 2 for character “Mara”", Describe(() => Mara.Pitch = "2"));
        Assert.Equal("Set pitch to -3 for Mara's dialog “Who's there?”",
                     Describe(() => Dialog.Pitch = "-3"));
        Assert.Equal("Change volume from 50% to 75% for character “Mara”",
                     Describe(() => Mara.Volume = "75"));
        Assert.Equal("Clear volume (it was 75%) for character “Mara”",
                     Describe(() => Mara.Volume = ""));
        Assert.Equal("Set volume to “loud” for character “Mara”",
                     Describe(() => Mara.Volume = "loud"));
        Assert.Equal("Change voice from “Nadia” to “Zoe” for character “Mara”",
                     Describe(() => Mara.Voice = "Zoe"));
        Assert.Equal("Rename character “Mara” to “Marah”", Describe(() => Mara.Name = "Marah"));
        Assert.Equal("Set trim start to 1 second for sound “door”",
                     Describe(() => Door.TrimStart = "1"));
        Assert.Equal("Change file from “door.mp3” to “creak.mp3” for sound “door”",
                     Describe(() => Door.Path = "creak.mp3"));
        Assert.Equal("Change mood from “sad” to “happy” for Marah's dialog “Who's there?”",
                     Describe(() => Dialog.Mood = "happy"));
        Assert.Equal("Set speed to 0.8 and set pause to 2 seconds for " +
                     "Marah's dialog “Who's there?”",
                     Describe(() => {
                         Dialog.Speed = "0.8";
                         Dialog.Pause = "2";
                     }));
        Assert.Equal("Change character from “Marah” to “Tom” for Tom's dialog “Who's there?”",
                     Describe(() => Dialog.Speaker = document.Voices[1]));
        Assert.Equal("Turn on “loop” for sound cue “door”", Describe(() => Cue.Loop = true));
        Assert.Contains("start ramp", Describe(() => Cue.RampStart = "2"));
        Assert.Equal("Change title from “The Visitor” to “Night”",
                     Describe(() => document.Title = "Night"));
    }

    [Fact]
    public void DescribesPronunciations() {
        string before = Text();
        PronunciationEntry entry = null;
        Assert.Equal("Start a new pronunciation",
                     Describe(() => document.Pronunciations.Add(entry = new PronunciationEntry())));
        entry.Text = "Mara: MAH-ra";
        history.Record();
        history.Break();
        Assert.Equal("Set language to “fr” for the pronunciation of “Mara”",
                     Describe(() => entry.Language = "fr"));
        Assert.Equal("Turn on “match case” for the pronunciation of “Mara”",
                     Describe(() => entry.MatchCase = true));
        Assert.Contains("“MAH-ra” to “mar”", Describe(() => entry.Replacement = "mar"));
        Assert.Contains("“Tom”", Describe(() => document.Pronunciations.Add(
            new PronunciationEntry { Text = "Tom: tawm" })));
        string after = Text();
        Assert.Equal("Change the order", Describe(() => document.Pronunciations.Move(1, 0)));
        Assert.Contains("the pronunciation of “Mara”",
                        Describe(() => document.Pronunciations.Remove(entry)));
        Assert.Equal("Set language to “fr” for Mara's dialog “Who's there?”",
                     Describe(() => Dialog.Language = "fr"));
        Assert.Contains("take", Describe(() => Dialog.Take = "2"));
        history.GoTo(history.Index - 4);
        Assert.Equal(after, Text());
        history.GoTo(0);
        Assert.Equal(before, Text());
        Assert.Empty(document.Pronunciations);
    }

    [Fact]
    public void DescribesMetadata() {
        string before = Text();
        MetadataEntry entry = null;
        Assert.Equal("Start a new metadata field", Describe(() => entry = document.AddMetadata()));
        Assert.Equal("Add the author", Describe(() => entry.Field = "Author"));
        Assert.Equal("Set value to “Zoé Doe” for the author",
                     Describe(() => entry.Value = "Zoé Doe"));
        Assert.Equal("Change field from “Author” to “Narrator” for the narrator",
                     Describe(() => entry.Field = "Narrator"));
        Assert.Equal("Add the cover", Describe(() => document.Metadata.Add(
            new MetadataEntry { Text = "Cover: cover.jpg" })));
        Assert.Contains("Metadata\n\nNarrator: Zoé Doe\nCover: cover.jpg\n\nVoices", Text());
        history.GoTo(0);
        Assert.Equal(before, Text());
        Assert.Empty(document.Metadata);
    }

    [Fact]
    public void DescribesWords() {
        Assert.Equal("Add “Hello?” to Mara's dialog “Who's there? Hello?”",
                     Describe(() => Dialog.Words += " Hello?"));
        Assert.Equal("Change “there?” to “this?” in Mara's dialog “Who's this? Hello?”",
                     Describe(() => Dialog.Words = "Who's this? Hello?"));
        Assert.Equal("Delete “Who's this?” from Mara's dialog “Hello?”",
                     Describe(() => Dialog.Words = "Hello?"));
        Assert.Equal("Add a new line to Mara's dialog “Hello?”",
                     Describe(() => Dialog.Text += "\n"));
        Assert.Equal("Clear Mara's dialog “Hello?”", Describe(() => Dialog.Text = ""));
        Assert.Equal("Add Tom's dialog “Good morning to everyone who has come s…”",
                     Describe(() => Dialog.Text =
                         "Tom: Good morning to everyone who has come so far today."));
        // This doesn't cut an emoji in half.
        Assert.Contains("👍…”", Describe(() => Dialog.Text =
            "Tom: " + string.Concat(Enumerable.Repeat("👍", 30))));
    }

    [Fact]
    public void DescribesEntries() {
        Assert.Equal("Add a pause", Describe(() => history.Do(
            () => document.Entries.Add(new ScriptEntry(document, "{pause 1}")))));
        Assert.Equal("Delete sound cue “door”",
                     Describe(() => document.Entries.RemoveAt(1)));
        Assert.Equal("Move Tom's dialog “Me.” up", Describe(() => {
            ScriptEntry tom = document.Entries[1];
            history.Do(() => {
                document.Entries.RemoveAt(1);
                document.Entries.Insert(0, tom);
            }, moved: tom);
        }));
        Assert.Equal("Add character “Character 1”", Describe(() => document.AddVoice()));
        Assert.Equal("Add sound cue “sound 1”", Describe(() => history.Do(() => {
            document.Entries.Add(
                new ScriptEntry(document, "{" + document.AddSound().Name + "}"));
        })));
        // "there" was in the dialog, so this isn't new.
        Assert.Equal("Split Mara's dialog “Who's there?”", Describe(() => history.Do(() => {
            document.Entries[1].Text = "Mara: [sad] Who's\n\nthere?";
            document.Split(document.Entries[1]);
        })));
        Assert.Equal("Mara: [sad] there?", document.Entries[2].Text);
        Assert.Equal("Join Mara's dialog “there?” to Mara's dialog “Who's”",
                     Describe(() => history.Do(() => {
                         document.Entries.RemoveAt(2);
                         document.Entries[1].Text += "\nthere?";
                     })));
    }

    [Fact]
    public void GoesToAnyStep() {
        ScriptEntry[] entries = [.. document.Entries];
        VoiceEntry[] voices = [.. document.Voices];
        var texts = new List<string> { Text() };
        Action[] changes = [
            () => Mara.Name = "Marah",
            () => document.Title = "Night",
            () => document.Entries.RemoveAt(0),
            () => document.Entries.Add(new ScriptEntry(document, "Grandma: Hello.")),
            () => document.AddMissing(),
            () => document.Voices[2].Name = "Gran",
            () => document.Entries.Move(2, 0),
            () => document.Entries[0].Text = "{bell; loop=5}",
            () => document.Entries[0].Text = "Marah:  Hi  there",
            () => document.Sounds.Clear(),
            () => document.Voices.RemoveAt(1),
        ];
        foreach(Action change in changes) {
            Describe(change);
            texts.Add(Text());
        }
        Assert.False(history.CanRedo);

        // Every step from every other.
        for(int from = 0; from < texts.Count; from++) {
            for(int to = 0; to < texts.Count; to++) {
                history.GoTo(from);
                Assert.Equal(texts[from], Text());
                history.GoTo(to);
                Assert.Equal(texts[to], Text());
                Assert.Equal(to, history.Index);
                Assert.Equal(texts.Count, history.Steps.Count);
            }
        }
        history.GoTo(0);
        Assert.False(history.CanUndo);
        Assert.Equal([false, true], history.Steps.Take(2).Select(step => step.IsUndone));

        // These are the same objects as before, which the generated audio goes by.
        Assert.Equal(entries, document.Entries);
        Assert.Equal(voices, document.Voices);
        Assert.Same(voices[0], Dialog.Speaker);
        Mara.Name = "Ann";
        Assert.StartsWith("Ann: ", Dialog.Text);
    }

    [Fact]
    public void KeepsWhichOfTwoWithTheSameNameIsUsed() {
        var second = new VoiceEntry { Text = "Mara: Zoe" };
        document.Voices.Add(second);
        Dialog.Speaker = second;
        history.Break();
        document.Entries[0].Text = "Tom: Hi.";
        history.Break();
        history.GoTo(1);
        Assert.Same(second, Dialog.Speaker);
        Assert.Equal("Mara: [sad] Who's there?", Dialog.Text);
    }

    [Fact]
    public void TypingIsOneStepUntilItStops() {
        Type(Dialog, " Hello");
        Assert.Equal(1, history.Index);
        Assert.Equal("Add “Hello” to Mara's dialog “Who's there? Hello”", Last);
        clock.Wait(3);
        Type(Dialog, "?");
        Assert.Equal(2, history.Index);
        history.Break();
        Type(Dialog, "!");
        Assert.Equal(3, history.Index);
        Type(document.Entries[2], "!");
        Assert.Equal(4, history.Index);

        // A setting typed in the panel changes more than a letter of the text at first.
        Dialog.Speed = "1";
        history.Record();
        Dialog.Speed = "1.";
        history.Record();
        Dialog.Speed = "1.2";
        history.Record();
        Assert.Equal(5, history.Index);
        Assert.StartsWith("Set speed to 1.2 for", Last);

        // Choosing one value after another isn't typing.
        Mara.Volume = "75";
        history.Record();
        Mara.Volume = "100";
        history.Record();
        Assert.Equal(7, history.Index);
    }

    [Fact]
    public void TypingThatIsTakenBackIsNoStep() {
        Type(Dialog, "ab");
        Dialog.Text = Dialog.Text[..^1];
        history.Record();
        Assert.Equal(1, history.Index);
        Dialog.Text = Dialog.Text[..^1];
        history.Record();
        Assert.Equal(0, history.Index);
        Assert.Single(history.Steps);
    }

    // The blank line is recorded before the entry is split, which then takes its place.
    [Fact]
    public void ANewLineAndTheEntryItMakesAreOneStep() {
        Type(Dialog, "\n");
        Type(Dialog, "\n");
        history.Do(() => document.Split(Dialog));
        Assert.Equal(["Start", "Add a new line to Mara's dialog “Who's there?”",
                      "Start a new entry"], history.Steps.Select(step => step.Description));
        history.GoTo(1);
        Assert.Equal("Mara: [sad] Who's there?\n", Dialog.Text);
        Assert.Equal(3, document.Entries.Count);
    }

    [Fact]
    public void SomethingElseReplacesWhatWasUndone() {
        Describe(() => Mara.Speed = "0.8");
        Describe(() => Mara.Speed = "1.2");
        history.GoTo(1);
        Describe(() => document.Title = "Night");
        Assert.False(history.CanRedo);
        Assert.Equal(3, history.Steps.Count);
        Assert.Null(history.GoTo(3));
        Assert.Null(history.GoTo(-1));
    }

    [Fact]
    public void TheTempoCanBeUndone() {
        string text = Text();
        Assert.Equal("Set tempo to 1.2 for the script",
                     Describe(() => document.Options.Tempo = "1.2"));
        Assert.Equal("Change tempo from 1.2 to 1.5 for the script",
                     Describe(() => document.Options.Tempo = "1.5"));
        Assert.Equal("Set tempo to 1.1 for character “Mara”", Describe(() => Mara.Tempo = "1.1"));
        Assert.Equal("Set tempo to 0.9 for Mara's dialog “Who's there?”",
                     Describe(() => Dialog.Tempo = "0.9"));
        history.GoTo(2);
        Assert.Equal(new HistoryPlace(document.Options, 10), history.GoTo(1));
        Assert.Equal("1.2", document.Options.Tempo);
        history.GoTo(0);
        Assert.Equal(text, Text());

        // Typing it is one step, but it doesn't go on from typing the title.
        document.Title += "s";
        history.Record();
        document.Options.Tempo = "1";
        history.Record();
        document.Options.Tempo = "1.";
        history.Record();
        document.Options.Tempo = "1.3";
        history.Record();
        Assert.Equal(3, history.Steps.Count);
        Assert.Equal("Set tempo to 1.3 for the script", Last);
    }

    // Leaving an entry can list a new character, even just after undo has gone there.
    [Fact]
    public void TidyingUpIsNoStepAndKeepsWhatWasUndone() {
        Describe(() => Dialog.Text = "Grandma: Who's there?");
        Describe(() => document.Title = "Night");
        history.GoTo(1);
        history.Amend(document.AddMissing);
        Assert.True(history.CanRedo);
        Assert.Equal(3, history.Steps.Count);
        history.GoTo(0);
        Assert.Equal(2, document.Voices.Count);
        history.GoTo(1);
        Assert.Equal(3, document.Voices.Count);
        Assert.Same(document.Voices[2], Dialog.Speaker);
        history.GoTo(2);
        Assert.Equal("Night", document.Title);

        // If it undoes the step, there is none.
        history.GoTo(1);
        history.Amend(() => {
            document.Voices.RemoveAt(2);
            Dialog.Text = "Mara: [sad] Who's there?";
        });
        Assert.Equal(0, history.Index);
        Assert.Equal(["Start", "Change title from “The Visitor” to “Night”"],
                     history.Steps.Select(step => step.Description));
    }

    [Fact]
    public void CheckpointsStayWithTheirSteps() {
        history.AddCheckpoint("Start");
        Type(Dialog, " Hel");
        history.AddCheckpoint("Hel");
        // This is typed soon enough, but the checkpoint has to stay before it.
        Type(Dialog, "lo");
        Assert.Equal(2, history.Index);
        history.AddCheckpoint("Hello");
        history.AddCheckpoint(" Again ");
        Assert.Equal([new("Start", 0), new("Hel", 1), new("Hello", 2), new("Again", 2)],
                     history.Checkpoints);
        Assert.Throws<ArgumentException>(() => history.AddCheckpoint("hello"));
        Assert.Throws<ArgumentException>(() => history.AddCheckpoint(" "));

        history.GoTo(history.FindCheckpoint("HEL").Index);
        Assert.EndsWith(" Hel", Dialog.Text);
        history.AddCheckpoint("Back");
        Assert.True(history.CanRedo);
        history.DeleteCheckpoints(["Hel", "Again"]);
        Assert.Equal([new("Start", 0), new("Back", 1), new("Hello", 2)], history.Checkpoints);
        Assert.Equal(3, history.Steps.Count);

        Describe(() => document.Title = "Night");
        Assert.Equal([new("Start", 0), new("Back", 1)], history.Checkpoints);

        // A step that turns out to change nothing leaves its checkpoints to the one before.
        history.AddCheckpoint("Night");
        history.Amend(() => document.Title = "The Visitor");
        Assert.Equal([new("Start", 0), new("Back", 1), new("Night", 1)], history.Checkpoints);
    }

    [Fact]
    public void SaysWhereItWent() {
        Type(Dialog, " Hello?");
        ScriptEntry last = document.Entries[2];
        Describe(() => document.Entries.Remove(last));
        Describe(() => document.Title = "Night");
        Assert.Equal(new HistoryPlace(null, 11), history.GoTo(2));
        Assert.Equal(new HistoryPlace(last, last.Text.Length), history.GoTo(1));
        Assert.Equal(new HistoryPlace(Dialog, 24), history.GoTo(0));
        Assert.Equal(new HistoryPlace(Dialog, 31), history.GoTo(1));
        // This goes to what is next to the one that is gone.
        Assert.Equal(new HistoryPlace(document.Entries[1], 0), history.GoTo(2));
    }

    [Fact]
    public void ABookmarkIsAStep() {
        string before = Text();
        Assert.Equal("Add a bookmark to Mara's dialog “Who's there?”",
                     Describe(() => Dialog.IsMarked = true));
        Assert.Equal("Add a bookmark to sound cue “door”",
                     Describe(() => document.Entries[1].IsMarked = true));
        Assert.Equal("Set bookmark name to “Knocking” for sound cue “door”",
                     Describe(() => document.Entries[1].BookmarkName = "Knocking"));
        Assert.Equal("Remove the bookmark from sound cue “door”",
                     Describe(() => document.Entries[1].IsMarked = false));
        Assert.Equal("Add a bookmark to sound cue “door”",
                     Describe(() => document.Entries[1].Text = "{door; under; #mark Knock}"));
        Assert.Equal("Remove the bookmark from Mara's dialog “Who's there?”",
                     Describe(() => Dialog.IsMarked = false));
        history.GoTo(0);
        Assert.Equal(before, Text());
        Assert.Empty(document.Outline);
        history.GoTo(2);
        Assert.Equal(document.Entries.Take(2), document.Outline.Select(b => b.Entry));
    }

    [Fact]
    public void AStepCanBeGivenItsDescription() {
        history.Do(() => {
            Dialog.Words = "Hello?";
            document.Title = "Hello";
        }, description: "Greet");
        Assert.Equal("Greet", Last);
        Assert.Equal(1, history.Index);
    }

    [Fact]
    public void AHeadingIsAStep() {
        string before = Text();
        var heading = new ScriptEntry(document, "## One");
        Assert.Equal("Add chapter “One”", Describe(() => document.Entries.Insert(0, heading)));
        Assert.Equal("Rename chapter “One” to “Two”", Describe(() => heading.Title = "Two"));
        Assert.Equal("Change kind from “chapter” to “section” for section “Two”",
                     Describe(() => heading.Level = DivisionLevel.Section));
        Assert.Equal("Change “### Two” to “Tom: Hi.”", Describe(() => heading.Text = "Tom: Hi."));
        history.GoTo(2);
        Assert.Equal((DivisionLevel.Chapter, "Two"), (heading.Level, heading.Title));
        history.GoTo(0);
        Assert.Equal(before, Text());
    }

    // Going past several steps does all of them, in order, and one that can't be undone is where it
    // stops.
    [Fact]
    public void UndoesWhatElseAStepDid() {
        var done = new List<string>();
        bool isStuck = false;
        void Do(string name, Action change) => history.DoWithEffect(() => {
            change();
            return new HistoryEffect(Dialog, () => done.Add($"+{name}"), () => {
                if(isStuck && name == "a") throw new IOException("stuck");
                done.Add($"-{name}");
            });
        }, name);

        Do("a", () => {});
        Do("b", () => Dialog.Take = "2");
        Assert.Equal(3, history.Steps.Count);
        history.GoTo(0);
        history.GoTo(2);
        Assert.Equal(["-b", "-a", "+a", "+b"], done);
        Assert.Equal("2", Dialog.Take);

        isStuck = true;
        Assert.Throws<IOException>(() => history.GoTo(0));
        Assert.Equal((1, ""), (history.Index, Dialog.Take));
        Assert.Throws<IOException>(() => history.GoTo(0));
        isStuck = false;
        Assert.Equal(Dialog, history.GoTo(0).Entry);
    }
}
