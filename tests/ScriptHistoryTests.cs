// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for undo and redo without the GUI: what becomes one step, and that going to any of them
// gives back exactly what there was.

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
    ScriptEntry Dialog => document.Entries[0];

    string Last => history.Steps[history.Index].Description;

    string Text() => Encoding.UTF8.GetString(ScriptDocumentFile.Write(document));

    // Makes a change, and returns what the step for it is called.
    string Describe(Action change) {
        int index = history.Index;
        change();
        history.Break();
        Assert.Equal(index + 1, history.Index);
        return Last;
    }

    // Types the text at the end of the entry, letter by letter.
    void Type(TextEntry entry, string text) {
        foreach(char letter in text) {
            entry.Text += letter;
            history.Record();
        }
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
