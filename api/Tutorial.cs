// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// What the tutorial says about the example script: an explanation of most phrases in it, and a tour
// of the most important ones and of the window. The page about the app on modsoftman.com has the
// same explanations.

using System;
using System.Collections.Generic;
using System.Linq;


// TUTORIAL PART
// What a tip is about: words of the script, or something else in the window. The loudness figure,
// the bar and the setting for the take are those of the tip's entry.
//
public enum TutorialPart { Text, Loudness, Bar, Panel, Takes, Transport, Navigation,
                           FileMenu }


// TUTORIAL TIP
// An explanation, "Text", of what "Part" says. "Heading" is Tutorial.Title or the heading of a
// section if it is about that, and "Entry" is the entry that it is about, if any. For words, those
// are "Length" characters of either from "Start". "IsStop" is whether the tour stops there.
//
public record TutorialTip(TutorialPart Part, string Heading, TextEntry Entry, int Start, int Length,
                          string Text, bool IsStop);


// TUTORIAL
// Finds what the tips are about in the example script, once it has been opened, and in which order
// the tour goes.
//
public class Tutorial {
    // What the heading of a tip about the title is.
    public const string Title = "Title";

    // Some explanations, and the whole text of the line or block of the script that they are about,
    // or null if they are only about the window. The same words come up many times in the script,
    // so the lines are looked for in order.
    record Line(string Text, params Note[] Notes);

    record Note(TutorialPart Part, string Phrase, string Text, bool IsStop);

    static Note Tip(string phrase, string text) => new(TutorialPart.Text, phrase, text, false);
    static Note Stop(string phrase, string text) => new(TutorialPart.Text, phrase, text, true);
    static Note Stop(TutorialPart part, string text) => new(part, null, text, true);

    static readonly Line[] Lines = [
        new("# The Keeper of Gull Rock",
            Stop("# The Keeper of Gull Rock",
                "Welcome! This short radio play shows what a script can do. Press Next for " +
                "a tour, or click anything underlined to see what it does. Nothing here " +
                "can be changed, so feel free to look around.\n\nThis line is the title, " +
                "which is always the first. The # in front of it is optional, and makes it " +
                "look like a heading.")),
        new(null,
            Stop(TutorialPart.Transport,
                "These play the script from wherever you are, and go to the part before or " +
                "after. The balloons are hidden while the script plays, and come back as " +
                "soon as you pause it. Try Play now."),
            Stop(TutorialPart.Navigation,
                "This opens the navigation pane, with the chapters, sections and " +
                "bookmarks. While the script plays, click there or in the script, or use " +
                "the up and down arrow keys, to move the playhead.")),
        new("[tempo=1.2; volume=65]",
            Stop("tempo=1.2",
                "Makes the whole script a fifth faster, at the same pitch: the speech, the " +
                "sounds and the timing."),
            Tip("volume=65",
                "How loud the whole script is, as a percentage. Every other volume is " +
                "multiplied by this one.")),
        new("Metadata",
            Stop("Metadata",
                "This optional section says who wrote the script, what it is about and the " +
                "like. Exported files are tagged with it, for players and audiobook apps to " +
                "show. It changes nothing that is heard.")),
        new("Narrator: The script2audio cast",
            Tip("Narrator",
                "Who reads it, which audiobook players show. This isn't a character.")),
        new("Cover: art/cover.jpg",
            Tip("Cover: art/cover.jpg",
                "A JPEG or PNG picture, in a folder next to the script. It goes in every " +
                "exported file, and beside those of an audiobook.")),
        new("Voices",
            Stop("Voices",
                "The Voices section has one line for each character, with the TaskAGI " +
                "voice that speaks for them.")),
        new("[volume=150]",
            Tip("[volume=150]",
                "An option for all the voices. They sound half as loud again, so that they " +
                "stand out from the sounds.")),
        new("Narrator: Rupert; speed=0.95; pitch=-2 [calm and unhurried, like a bedtime " +
            "story]",
            Tip("Narrator",
                "The character's name, as the script uses it. A narrator is a character " +
                "like any other."),
            Stop("Rupert",
                "The TaskAGI voice that speaks for this character."),
            Tip("speed=0.95",
                "A little slower than normal, which is 1. The voice speaks more slowly. " +
                "Any dialog can change it."),
            Tip("pitch=-2",
                "Two semitones lower, for a deeper voice. The pitch is changed after the " +
                "speech is generated, so it costs nothing."),
            Stop("[calm and unhurried, like a bedtime story]",
                "The default mood, in your own words. It is used for every dialog of this " +
                "character that doesn't start with a mood of its own."),
            Stop(TutorialPart.Loudness,
                "How loud each voice and sound is, next to the character who speaks the " +
                "most. It helps to balance them. Point at a figure to see more.")),
        new("Caoimhe: Nadia [wry and a little tired]",
            Tip("Caoimhe: Nadia [wry and a little tired]",
                "Each character has their own voice and their own default mood.")),
        new("Old Tom: Victor; speed=0.9; tempo=0.8; pitch=-2; language=en",
            Tip("Old Tom",
                "A name can contain spaces."),
            Tip("speed=0.9",
                "Slower than normal, as befits an old lighthouse keeper."),
            Tip("tempo=0.8",
                "Slows his recordings down as well, at the same pitch, without generating " +
                "them again."),
            Tip("pitch=-2",
                "A deeper voice, two semitones lower."),
            Tip("language=en",
                "Speak English. Without it, TaskAGI works out the language for itself.")),
        new("French Operator: Hélène; volume=87; language=fr [urgent, through static]",
            Tip("volume=87",
                "A little quieter than the others, as it comes over the radio. A dialog's " +
                "own volume multiplies this one."),
            Tip("language=fr",
                "This character speaks French.")),
        new("Radio Operator: Amina; speed=1.1; tempo=1.05; volume=87",
            Tip("speed=1.1",
                "Asks the voice to speak faster than normal: a hurried call over the radio."),
            Tip("tempo=1.05",
                "Makes the finished recording a little faster as well. Changing the tempo " +
                "costs nothing, as the speech isn't generated again.")),
        new("Sounds",
            Stop("Sounds",
                "The Sounds section gives a name to each audio file, and says how loud it " +
                "is and which part of it to play.")),
        new("[volume=120]",
            Tip("[volume=120]",
                "An option for all the sounds. It multiplies the volume of each of them.")),
        new("storm: sounds/storm.mp3; volume=95; trim-start=0.07; trim-end=2.89",
            Tip("storm",
                "The name that the script uses to cue this sound."),
            Stop("sounds/storm.mp3",
                "An MP3, Ogg Vorbis, FLAC, or WAV file, in a folder next to the script."),
            Tip("volume=95",
                "How loud this sound is, wherever it is cued. A cue's own volume " +
                "multiplies this one."),
            Tip("trim-start=0.07",
                "Leaves out the first 0.07 seconds of the file, a moment of silence that " +
                "would be heard each time the loop repeats."),
            Tip("trim-end=2.89",
                "Leaves out the last 2.89 seconds of the file. A loop repeats only the " +
                "part that is left.")),
        new("knock: sounds/knocking.mp3; volume=62; trim-start=0.7; trim-end=0.2",
            Tip("trim-start=0.7",
                "Leaves out the first 0.7 seconds of the file.")),
        new("pounding: sounds/knocking.mp3; tempo=1.15; volume=67.5; trim-end=0.3",
            Tip("pounding: sounds/knocking.mp3",
                "The same file under a second name, louder and with the start left in: a " +
                "more insistent knock."),
            Tip("tempo=1.15",
                "Faster than the same file is as the knock, but at the same pitch.")),
        new("Pronunciations",
            Tip("Pronunciations",
                "This optional section says how to pronounce names and words, for the whole " +
                "script.")),
        new("Caoimhe: Keeva",
            Stop("Caoimhe: Keeva",
                "How to pronounce an Irish name. The script keeps the real spelling, and " +
                "TaskAGI is sent Keeva wherever Caoimhe is spoken about.")),
        new("Script",
            Stop("Script",
                "The Script section: dialogs, sound cues and pauses, with a blank line " +
                "between each one.")),
        new("## Chapter #: An Unexpected Knock",
            Stop("## Chapter #: An Unexpected Knock",
                "The heading of a chapter. The ## in front makes it a chapter, and ### would " +
                "make it a section. Its title, on the right, is \"Chapter #\": the # is " +
                "replaced by its number, so this is Chapter 1.")),
        new("{storm; under; loop; volume=60; ramp-start=4}",
            Stop("storm",
                "A sound cue: the sound's name in braces."),
            Stop("under",
                "The script carries on over the sound, instead of waiting for it to end."),
            Tip("loop",
                "Repeats the sound until it is stopped, or the script ends."),
            Tip("volume=60",
                "60% of the storm's own volume, for this cue only."),
            Stop("ramp-start=4",
                "The storm fades in from silence, over four seconds.")),
        new("{pause 4}",
            Stop("{pause 4}",
                "Four seconds of silence. Sounds that are already playing carry on through " +
                "it, so only the storm is heard. The script's tempo of 1.2 makes it a " +
                "little over three seconds.")),
        new("Narrator: [volume=150] [#title]",
            Stop("[#title]",
                "Says the title of the script, without the # in front of it.")),
        new("Narrator: [volume=150; pause=3] [##title]",
            Tip("[##title]",
                "Says the title of the chapter, with its number: Chapter 1: An Unexpected " +
                "Knock.")),
        new("Narrator: [tempo=1.1] Nobody had visited the lighthouse at Gull Rock since " +
            "October. So when the knocking came, a little after midnight, Caoimhe took it " +
            "for the wind.",
            Stop("Narrator:",
                "A dialog: the character's name, then the words to speak. TaskAGI makes " +
                "one recording of each dialog."),
            Tip("[tempo=1.1]",
                "A tenth faster, for this dialog only. It multiplies the tempo of the " +
                "whole script."),
            Stop(TutorialPart.Bar,
                "A yellow bar means that this can be heard as it is now. In a script of " +
                "your own, red means that it has a mistake, or has changed and needs new " +
                "speech.")),
        new("{knock}",
            Tip("{knock}",
                "Plays the knock once, and the script goes on when it ends.")),
        new("Caoimhe: The wind doesn't usually knock three times.",
            Tip("Caoimhe:",
                "With no directions, Caoimhe speaks in her default mood: wry and a little " +
                "tired.")),
        new("{pounding}",
            Tip("{pounding}",
                "The same knocking, under its other name: louder, faster and longer.")),
        new("Caoimhe: [calling out, cautious; pause=0] Who's there?",
            Stop("calling out, cautious",
                "Directions go in square brackets after the colon. A mood for this dialog " +
                "replaces Caoimhe's default one."),
            Tip("pause=0",
                "No silence after she speaks, so that Tom can cut in.")),
        new("Old Tom: [hoarse, shouting over the wind; speed=1.1; tempo=0.9; volume=115; " +
            "delay=-0.3] It's Tom! Tom Brennan! Let me in before I drown standing up!",
            Tip("hoarse, shouting over the wind",
                "A mood in your own words."),
            Tip("speed=1.1",
                "Faster than Tom's usual 0.9, for this dialog only."),
            Tip("tempo=0.9",
                "A little slower afterwards, which takes some of the hurry out of the " +
                "faster speed."),
            Tip("volume=115",
                "115% of Tom's volume, for this dialog only."),
            Stop("delay=-0.3",
                "Starts early, overlapping the end of Caoimhe's line, to interrupt her.")),
        new("{door; under}",
            Tip("{door; under}",
                "Plays the door once, under the script, so that the storm comes in while " +
                "it is still opening.")),
        new("{storm; under; loop; volume=150; ramp-start=1.5; ramp-end=2}",
            Stop("{storm; under; loop; volume=150;",
                "The storm is already looping, so it carries on without a break, and gets " +
                "much louder: the door is open."),
            Tip("ramp-start=1.5",
                "Takes a second and a half to rise from 60 to 150."),
            Tip("ramp-end=2",
                "Starts to change two seconds before the storm's next cue, as Caoimhe " +
                "pushes the door shut.")),
        new("{pause 5}",
            Tip("{pause 5}",
                "A pause with nothing but the storm and the door.")),
        new("Narrator: [volume=150] The storm came in first, and the old man came in " +
            "after it. Caoimhe pushed the door shut behind him.",
            Tip("[volume=150]",
                "The narrator speaks up to be heard over the open door.")),
        new("{storm; under; loop; volume=60; ramp-start=1; ramp-end=2}",
            Tip("{storm; under; loop; volume=60; ramp-start=1;",
                "The storm falls to 60 again. The end ramp of the cue before and the start " +
                "ramp of this one join into a single smooth change."),
            Tip("ramp-end=2",
                "Starts to change two seconds before the next cue, in the silence after " +
                "Caoimhe speaks.")),
        new("## Chapter #: Old Tom",
            Tip("## Chapter #: Old Tom",
                "The second chapter, which numbers itself as Chapter 2.")),
        new("Narrator: [volume=150] [##title]",
            Tip("[##title]",
                "Says Chapter 2: Old Tom.")),
        new("Old Tom: [sigh; delay=1.5] That's better. You've let the fire go down, I see.",
            Tip("sigh",
                "One of TaskAGI's own mood tags. A sigh before he speaks."),
            Tip("delay=1.5",
                "Extra silence before he speaks.")),
        new("Caoimhe: [flat disbelief; pause=2; take=2] Tom. They buried you in the " +
            "spring.",
            Tip("pause=2",
                "A long silence after she speaks, for the news to sink in."),
            Stop("take=2",
                "TaskAGI performs the same words differently each time, so you can have " +
                "several takes of a dialog. This one uses the second."),
            Stop(TutorialPart.Takes,
                "The take that is used, and how many there are. In a script of your own, " +
                "choose one that has a ♪ in the list to hear it for free, or the next number " +
                "to generate another, which uses your minutes. You can delete those that " +
                "you don't want.")),
        new("{storm; loop=0; volume=130}",
            Tip("{storm; loop=0; volume=130}",
                "A gust of wind. A loop of no length only sets the volume, so the storm " +
                "swells to 130 at this moment.")),
        new("{storm; under; loop; volume=60; ramp-start=3}",
            Tip("{storm; under; loop; volume=60; ramp-start=3}",
                "Then the gust dies down over three seconds, behind Tom's reply.")),
        new("Old Tom: [slowly, with quiet amusement] Did they? Well.\nI'll tell you one " +
            "thing: it didn't take.",
            Tip("I'll tell you one thing: it didn't take.",
                "A dialog can go on for several lines. The line breaks make no difference " +
                "to the speech.")),
        new("### Section #: Radio Call",
            Stop("### Section #: Radio Call",
                "The heading of a section of the chapter, numbered 2.1. It changes nothing " +
                "that is heard.")),
        new("{static; loop=2; ramp-end=1}",
            Tip("loop=2",
                "Two seconds of static, repeating the sound as needed. The script waits " +
                "for it."),
            Tip("ramp-end=1",
                "For the last second, it falls to the volume of the next cue.")),
        new("{static; under; loop; volume=60}",
            Tip("{static; under; loop; volume=60}",
                "Then the static carries on at 60%, under the radio calls.")),
        new("French Operator: [pause=0; #mark French lady] Gull Rock, ici Port Élise. " +
            "Répondez, s'il vous plaît!",
            Stop("#mark French lady",
                "A bookmark, with a name, to find this line again from the Navigate menu " +
                "or the navigation pane. It changes nothing that is heard."),
            Tip("Gull Rock, ici Port Élise. Répondez, s'il vous plaît!",
                "A dialog in another language. The script is UTF-8, so accented letters " +
                "are fine anywhere.")),
        new("Radio Operator: [fearful; delay=-0.4] Gull Rock, this is Port Élise. Are you " +
            "receiving?\nYour light has gone out.",
            Tip("fearful",
                "Another of TaskAGI's mood tags."),
            Tip("delay=-0.4",
                "Cuts in over the end of the French call.")),
        new("Caoimhe: [brisk and professional; tempo=0.7] Port Élise, this is Gull Rock. [a " +
            "little worried] Say that again?",
            Tip("tempo=0.7",
                "Slower, for this dialog only. The pitch of the voice stays the same."),
            Stop("[a little worried]",
                "A mood partway through a dialog changes how the rest of it is spoken.")),
        new("{static; stop; ramp-start=1}",
            Tip("stop",
                "Stops the sound."),
            Tip("ramp-start=1",
                "It fades out over a second, instead of stopping at once, and the script " +
                "waits for it.")),
        new("### Section #: The Surprise",
            Tip("### Section #: The Surprise",
                "A second section, numbered 2.2.")),
        new("Caoimhe: [whispering; speed=0.8] I lit it myself an hour ago.",
            Tip("whispering",
                "A TaskAGI tag that makes the voice whisper."),
            Tip("speed=0.8",
                "Slowly, for this dialog only.")),
        new("Old Tom: [laugh; delay=0.5] An hour, was it? [gently, almost kindly] Look " +
            "again, Caoimhe.",
            Tip("laugh",
                "Another tag. He laughs before he speaks."),
            Tip("[gently, almost kindly]",
                "The mood changes partway through, this time in your own words.")),
        new("{pounding; under; loop=7; volume=150}",
            Tip("{pounding; under; loop=7; volume=150}",
                "Repeats the pounding for a set time, and starts it under the narrator's " +
                "line.")),
        new("{pounding; wait}",
            Stop("{pounding; wait}",
                "Waits for the pounding to end before the script goes on.")),
        new("{pounding; under; loop; volume=150}",
            Tip("{pounding; under; loop; volume=150}",
                "The pounding carries on without a break, now until it is stopped.")),
        new("Narrator: [tempo=0.85; volume=150; delay=0; pause=1] The End",
            Tip("tempo=0.85",
                "Slower than usual, for the last words."),
            Tip("The End",
                "The last dialog."),
            Stop(TutorialPart.Panel,
                "The settings of whatever you click, here the last dialog. In a script of " +
                "your own, you can change them here or in the text on the left, and the " +
                "other always follows.")),
        new("/*\nNow fade out the two sounds,\nthe pounding quicker, the storm slower\n*/",
            Tip("Now fade out the two sounds,",
                "A comment, between /* and */: a note that is never spoken and costs " +
                "nothing. One that is a single line starts with // instead.")),
        new("{pounding; stop; under; ramp-start=2}",
            Tip("under",
                "The script doesn't wait for the pounding to fade, so the storm starts to " +
                "fade at the same time."),
            Tip("ramp-start=2",
                "The pounding fades out over two seconds.")),
        new("{storm; stop; ramp-start=4}",
            Tip("{storm; stop; ramp-start=4}",
                "The storm fades out over four seconds, and the script ends with it.")),
        new(null,
            Stop(TutorialPart.FileMenu,
                "In a script of your own, this menu generates the speech, which uses the " +
                "minutes of your TaskAGI account, and exports the audio as one file, a " +
                "file for each chapter, or a track for each voice and sound.\n\nThat is " +
                "the end of the tour. Finish lets you make a copy of the example to change.")),
    ];

    // All that were found, in the order of the script. Those about playing it come after the title,
    // and the one about the File menu is last.
    public IReadOnlyList<TutorialTip> Tips { get; }

    // Those that the tour goes to.
    public IReadOnlyList<TutorialTip> Stops { get; }

    // The lines and phrases that aren't in the script. There are only any if the example was
    // changed without changing the explanations.
    public IReadOnlyList<string> Missing { get; }


    // CONSTRUCTOR
    // Finds the tips in "document", which is the example script. Any that it doesn't have are left
    // out.
    //
    public Tutorial(ScriptDocument document) {
        // Everything on the page, in order.
        List<(string Heading, TextEntry Entry, string Text)> page = [
            (Title, null, document.Title),
            .. document.OptionsList.Select(Read),
            ("Metadata", null, "Metadata"),
            .. document.Metadata.Select(Read),
            ("Voices", null, "Voices"),
            .. document.VoiceOptionsList.Select(Read), .. document.Voices.Select(Read),
            ("Sounds", null, "Sounds"),
            .. document.SoundOptionsList.Select(Read), .. document.Sounds.Select(Read),
            ("Pronunciations", null, "Pronunciations"),
            .. document.Pronunciations.Select(Read),
            ("Script", null, "Script"),
            .. document.Entries.Select(Read),
        ];
        List<TutorialTip> tips = [];
        List<string> missing = [];
        int next = 0;
        foreach(Line line in Lines) {
            (string heading, TextEntry entry, string text) = (null, null, null);
            if(line.Text is not null) {
                // Comments that are part of an entry are left out, so that adding one keeps the
                // tips, but the places of the phrases are in the whole text, as it is shown.
                int index = page.FindIndex(
                    next, place => (place.Entry is { IsComment: false } found
                                        ? found.Content : place.Text) == line.Text);
                if(index < 0) {
                    missing.Add(line.Text);
                    continue;
                }
                (heading, entry, text) = page[index];
                next = index + 1;
            }
            int from = 0;
            foreach(Note note in line.Notes) {
                int start = 0, length = 0;
                if(note.Phrase is not null) {
                    start = entry?.IsComment == true
                        ? text.IndexOf(note.Phrase, from, StringComparison.Ordinal)
                        : FindPhrase(text, note.Phrase, from);
                    if(start < 0) {
                        missing.Add(note.Phrase);
                        continue;
                    }
                    length = note.Phrase.Length;
                    from = start + length;
                }
                tips.Add(new TutorialTip(note.Part, heading, entry, start, length, note.Text,
                                         note.IsStop));
            }
        }
        Tips = tips;
        Stops = tips.Where(tip => tip.IsStop).ToList();
        Missing = missing;

        static (string, TextEntry, string) Read(TextEntry entry) => (null, entry, entry.Text);
    }


    // FIND PHRASE
    // Returns where "phrase" is in "text", from "from" on, but not in a comment, or -1 if it isn't.
    //
    static int FindPhrase(string text, string phrase, int from) {
        int at = text.IndexOf(phrase, from, StringComparison.Ordinal);
        while(at >= 0 && ScriptComments.IsInComment(text, at)) {
            at = text.IndexOf(phrase, at + 1, StringComparison.Ordinal);
        }
        return at;
    }


    // NUMBER OF
    // Returns which stop of the tour "tip" is, from 1, or 0 if the tour doesn't stop there.
    //
    public int NumberOf(TutorialTip tip) => Stops.ToList().IndexOf(tip) + 1;


    // STOP AFTER
    // Returns the first stop of the tour that is after "tip", or null if there is none.
    //
    public TutorialTip StopAfter(TutorialTip tip) {
        return Tips.SkipWhile(other => other != tip).Skip(1).FirstOrDefault(other => other.IsStop);
    }


    // STOP BEFORE
    // Returns the last stop of the tour that is before "tip", or null if there is none.
    //
    public TutorialTip StopBefore(TutorialTip tip) {
        return Tips.TakeWhile(other => other != tip).LastOrDefault(other => other.IsStop);
    }
}
