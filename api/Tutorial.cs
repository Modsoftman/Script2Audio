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
                           AudioMenu, FileMenu, HelpMenu }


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
    // or null if they are only about the window. One that ends with a new line is only the start of
    // a block that is too long to repeat here. The same words come up many times in the script, so
    // the lines are looked for in order.
    record Line(string Text, params Note[] Notes);

    record Note(TutorialPart Part, string Phrase, string Text, bool IsStop);

    static Note Tip(string phrase, string text) => new(TutorialPart.Text, phrase, text, false);
    static Note Stop(string phrase, string text) => new(TutorialPart.Text, phrase, text, true);
    static Note Stop(TutorialPart part, string text) => new(part, null, text, true);

    // The sound whose recipe the tour explains, and shows as it starts. The other recipes of several
    // lines stay hidden, as in any script that opens, so no tip is about anything in them but the
    // name.
    public const string ShownRecipe = "storm";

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
                "These play the script from wherever you are, go to the part before or " +
                "after, and skip 5 seconds. The balloons are hidden while the script " +
                "plays, and come back as soon as you pause it. Try Play script now."),
            Stop(TutorialPart.Navigation,
                "This opens the navigation pane, with the chapters, sections and " +
                "bookmarks. While the script plays, click there or in the script, or use " +
                "the up and down arrow keys, to move the playhead.")),
        new("[volume=45]",
            Tip("[volume=45]",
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
        new("[tempo=1.2; volume=150]",
            Stop("tempo=1.2",
                "An option for all the voices, which makes them a fifth faster, at the same " +
                "pitch. The pauses inside what they say get shorter too, but not those between " +
                "one entry and the next, nor the sounds."),
            Tip("volume=150",
                "This is for all the voices too. They sound half as loud again, so that they " +
                "stand out from the sounds.")),
        new("Narrator: Rupert; speed=0.95; pitch=-2; volume=125 [calm and unhurried, like a " +
            "bedtime story]",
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
            Tip("volume=125",
                "A quarter louder than the other voices. This costs nothing either."),
            Stop("[calm and unhurried, like a bedtime story]",
                "The default mood, in your own words. It is used for every dialog of this " +
                "character that doesn't start with a mood of its own."),
            Stop(TutorialPart.Loudness,
                "How loud each voice and sound is, next to the character who speaks the " +
                "most. It helps to balance them. Point at a figure to see more.")),
        new("Caoimhe: Nadia; effect=room [wry and a little tired]",
            Tip("Caoimhe: Nadia",
                "Each character has their own voice."),
            Tip("effect=room",
                "Faint, short echoes, as she is indoors. So are Tom and the sounds in the " +
                "room, but not the narrator or the storm."),
            Tip("[wry and a little tired]",
                "Her default mood, for every dialog that doesn't say otherwise.")),
        new("Old Tom: Victor; speed=0.9; tempo=0.8; pitch=-2; effect=room; language=en",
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
        new("French Operator: Hélène; effect=radio; volume=80; language=fr [urgent, through " +
            "static]",
            Tip("effect=radio",
                "Makes the voice thin and rough, as over an old radio. The hiss behind it is a " +
                "sound of its own, further down."),
            Tip("volume=80",
                "A little quieter than the others, as it comes over the radio. A dialog's " +
                "own volume multiplies this one."),
            Tip("language=fr",
                "This character speaks French.")),
        new("Radio Operator: Amina; speed=1.1; tempo=1.05; effect=radio; volume=87",
            Tip("speed=1.1",
                "Asks the voice to speak faster than normal: a hurried call over the radio."),
            Tip("tempo=1.05",
                "Makes the finished recording a little faster as well. Changing the tempo " +
                "costs nothing, as the speech isn't generated again."),
            Tip("effect=radio",
                "The same as for the French operator, as both of them call over the radio.")),
        new("Sounds",
            Stop("Sounds",
                "The Sounds section gives a name to each sound, and says how loud it is. A " +
                "sound can be an audio file, or one that the app makes itself.")),
        new("[volume=112]",
            Tip("[volume=112]",
                "An option for all the sounds. It multiplies the volume of each of them.")),
        new("fanfare: [organ, t=120\n",
            Stop("fanfare",
                "The music that opens the play, which the app makes itself from a recipe of " +
                "notes. Click the + to see it. Recipes can get very complicated, but you " +
                "needn't write one yourself. It's designed for an AI helper. (See Help > Turn " +
                "a Story into a Script with AI.)")),
        new("storm: [weather, t=60\n  { f=65 28{ rain:4 }\n  | f=35..70 28?{ wind:4 }\n" +
            "  | f=15..50 9?{ T:5..12 thunder } }\n]; effect=through-door; volume=100",
            Tip("storm",
                "The name that the script uses to cue this sound."),
            Stop("[weather, t=60",
                "Sound effects have recipes too. Weather is rain, wind and thunder, in parts " +
                "that play together. Foley, further down, is footsteps, knocks, slaps and " +
                "doors."),
            Stop("f=65",
                "The force, from 0 to 100. For rain, that is from a drizzle to a downpour. " +
                "Foley has it too: a knock goes from a gentle tap to pounding."),
            Stop("f=35..70 28?{ wind:4 }",
                "Two dots leave the force to chance, here from 35 to 70. The ? has it picked " +
                "again for each of the 28 gusts, so no two need be alike."),
            Stop("T:5..12",
                "A rest of 5 to 12 seconds, also left to chance, so that the thunder never " +
                "comes regularly. What is picked stays the same each time you play it."),
            Tip("effect=through-door",
                "The storm is outside, so it is muffled. Only the cue for when the door opens " +
                "turns this off."),
            Tip("volume=100",
                "How loud this sound is, wherever it is cued. A cue's own volume " +
                "multiplies this one.")),
        new("knock: [foley, t=180 u=6 f=60 3{ knock }]; effect=room",
            Tip("[foley, t=180 u=6 f=60 3{ knock }]",
                "Three knocks on a door, from real recordings. t is how many there would be " +
                "in a minute, u how uneven they are, and f how hard.")),
        new("pounding: [foley, t=276 u=7 f=95 6{ knock }]; effect=room",
            Tip("[foley, t=276 u=7 f=95 6{ knock }]",
                "Six knocks, faster and much harder: a more insistent visitor.")),
        new("pounding again: sounds/knocking.mp3; effect=room; volume=110",
            Stop("sounds/knocking.mp3",
                "An MP3, Ogg Vorbis, FLAC, or WAV file, in a folder next to the script.")),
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
                "The Script section: dialogs, sound cues and pauses. A blank line ends " +
                "a dialog, and the others can come straight after one another.")),
        new("## Chapter #: An Unexpected Knock",
            Stop("## Chapter #: An Unexpected Knock",
                "The heading of a chapter. The ## in front makes it a chapter, and ### would " +
                "make it a section. Its title, on the right, is \"Chapter #\": the # is " +
                "replaced by its number, so this is Chapter 1.")),
        new("{fanfare; under}",
            Stop("fanfare",
                "A sound cue: the sound's name in braces."),
            Stop("under",
                "The script carries on over the sound, instead of waiting for it to end.")),
        new("{pause 6.5}",
            Stop("{pause 6.5}",
                "6.5 seconds of silence. Sounds that are already playing carry on through " +
                "it, so only the music is heard.")),
        new("{storm; under; loop; volume=60; ramp-start=3}",
            Stop("loop",
                "Repeats the sound until it is stopped, or the script ends. A minute of storm is " +
                "enough for the whole play."),
            Tip("volume=60",
                "60% of the storm's own volume, for this cue only."),
            Stop("ramp-start=3",
                "The storm fades in from silence, over three seconds.")),
        new("{fanfare; stop; under; ramp-start=5}",
            Tip("{fanfare; stop; under; ramp-start=5}",
                "The music fades out over five seconds, behind the title.")),
        new("Narrator: [pan=-20; volume=150; pause=1.7] [#title]",
            Tip("pan=-20",
                "A little to the left, for this dialog only. The next one is as far to the " +
                "right."),
            Stop("[#title]",
                "Says the title of the script, without the # in front of it.")),
        new("Narrator: [pan=20; volume=150] [##title]",
            Tip("[##title]",
                "Says the title of the chapter, with its number: Chapter 1: An Unexpected " +
                "Knock.")),
        new("{radio swing; under; loop; pan=-50; ramp-start=2.5}",
            Tip("{radio swing; under; loop; pan=-50; ramp-start=2.5}",
                "The music on Caoimhe's radio fades in on the left, over its static and the " +
                "storm. Any number of sounds can play at once.")),
        new("{radio swing; under; loop; volume=75; pan=-50; ramp-start=1}",
            Tip("{radio swing; under; loop; volume=75; pan=-50; ramp-start=1}",
                "The music carries on without a break, but goes down behind the words.")),
        new("Narrator: [tempo=1.1] Nobody had visited the lighthouse at Gull Rock since " +
            "October. So when the knocking came, a little after midnight, Caoimhe took it " +
            "for the wind.",
            Stop("Narrator:",
                "A dialog: the character's name, then the words to speak. TaskAGI makes " +
                "one recording of each dialog."),
            Tip("[tempo=1.1]",
                "A tenth faster, for this dialog only. It multiplies the tempo of all " +
                "the voices."),
            Stop(TutorialPart.Bar,
                "A yellow bar means that this can be heard as it is now. In a script of " +
                "your own, red means that it has a mistake, or has changed and needs new " +
                "speech.")),
        new("{knock; volume=115; pan=50}",
            Tip("{knock; volume=115; pan=50}",
                "Plays the knocks once, a little louder, on the right, where the door is. " +
                "The script goes on when they end.")),
        new("Caoimhe: [pan=-50] The wind doesn't usually knock three times.",
            Tip("Caoimhe:",
                "With no mood in the directions, Caoimhe speaks in her default one: wry and " +
                "a little tired."),
            Stop("pan=-50",
                "Puts her on the left, across the room from the door. -100 is all the way to " +
                "the left, 0 the middle and 100 all the way to the right. Sounds can have " +
                "one too, such as the knocks on the right. Changing it costs nothing.")),
        new("{pounding; volume=115; pan=50}",
            Tip("{pounding; volume=115; pan=50}",
                "The other knocks: harder, faster and more of them.")),
        new("Caoimhe: [calling out, cautious; pan=-50; pause=0] Who's there?",
            Stop("calling out, cautious",
                "Directions go in square brackets after the colon. A mood for this dialog " +
                "replaces Caoimhe's default one."),
            Stop("pause=0",
                "The seconds of silence after she speaks. There are none here, so that Tom can " +
                "come straight in. The delay=-0.3 in his own line then goes further, and has " +
                "him start before she has finished.")),
        new("Old Tom: [hoarse, shouting over the wind; speed=1.1; tempo=0.9; pan=50; " +
            "effect=through-door; volume=115; delay=-0.3] It's Tom! Tom Brennan! Let me in before I " +
            "drown standing up!",
            Tip("hoarse, shouting over the wind",
                "A mood in your own words."),
            Tip("speed=1.1",
                "Faster than Tom's usual 0.9, for this dialog only."),
            Tip("tempo=0.9",
                "A little slower afterwards, which takes some of the hurry out of the " +
                "faster speed."),
            Tip("pan=50",
                "On the right, where the door is."),
            Stop("effect=through-door",
                "Muffles him, as he is still outside. An effect costs nothing, as it is added " +
                "to the recording. Sounds can have one too."),
            Tip("volume=115",
                "115% of Tom's volume, for this dialog only."),
            Stop("delay=-0.3",
                "Starts early, overlapping the end of Caoimhe's line, to interrupt her.")),
        new("{radio swing; stop}",
            Tip("{radio swing; stop}",
                "Stops the music at once, as she turns off the radio.")),
        new("{[foley, t=108 v=66 f=10 p=-50 p~ 6{woodstep} p=50]; volume=150; effect=room}",
            Stop("{[foley, t=108 v=66 f=10 p=-50 p~ 6{woodstep} p=50]; volume=150; effect=room}",
                "Six soft footsteps, from the left to the door on the right. A sound that is " +
                "used only once can be in its cue, without a name in the Sounds section.")),
        new("{door opens; pan=50}",
            Tip("{door opens; pan=50}",
                "Plays the door once, and the script goes on when it ends.")),
        new("{storm; under; loop; volume=150; pan=30; effect=none; ramp-start=1; ramp-end=1.5}",
            Stop("{storm; under; loop; volume=150;",
                "The storm is already looping, so it carries on without a break, and gets " +
                "much louder: the door is open."),
            Tip("pan=30",
                "The storm moves towards the door as it gets louder, and back to the middle " +
                "with its next cue."),
            Tip("effect=none",
                "With the door open, nothing muffles the storm any more. It clears gradually, " +
                "along with its volume and its pan, and goes on from the same moment."),
            Tip("ramp-start=1",
                "Takes a second to rise from 60 to 150."),
            Tip("ramp-end=1.5",
                "Starts to change a second and a half before the storm's next cue, as Caoimhe " +
                "pushes the door shut.")),
        new("Narrator: [volume=150] The storm came in first, and the old man came in " +
            "after it. Caoimhe pushed the door shut behind him.",
            Tip("[volume=150]",
                "The narrator speaks up to be heard over the open door.")),
        new("{storm; under; loop; volume=60; ramp-start=1; ramp-end=1.5}",
            Tip("{storm; under; loop; volume=60; ramp-start=1;",
                "The storm falls to 60 again. The end ramp of the cue before and the start " +
                "ramp of this one join into a single smooth change."),
            Tip("ramp-end=1.5",
                "Starts to change a second and a half before the next cue, in the silence after " +
                "Caoimhe speaks.")),
        new("## Chapter #: Old Tom",
            Tip("## Chapter #: Old Tom",
                "The second chapter, which numbers itself as Chapter 2.")),
        new("Narrator: [volume=150; delay=1.2] [##title]",
            Tip("[##title]",
                "Says Chapter 2: Old Tom.")),
        new("Old Tom: [sigh; pan=-50; delay=1.2] That's better. You've let the fire go down, I " +
            "see.",
            Tip("sigh",
                "One of TaskAGI's own mood tags. A sigh before he speaks."),
            Tip("delay=1.2",
                "Extra silence before he speaks.")),
        new("Caoimhe: [flat disbelief; pan=-50; pause=1.7; take=2] Tom. They buried you in " +
            "the spring.",
            Tip("pause=1.7",
                "A long silence after she speaks, for the news to sink in."),
            Stop("take=2",
                "TaskAGI performs the same words differently each time, so you can have " +
                "several takes of a dialog. This one uses the second."),
            Stop(TutorialPart.Takes,
                "The take that is used, and how many there are. In a script of your own, " +
                "choosing another is free, and plays it. New take generates one more, " +
                "which uses your minutes, and Delete take takes away one that you don't " +
                "want.")),
        new("{storm; loop=0; volume=130}",
            Tip("{storm; loop=0; volume=130}",
                "A gust of wind. A loop of no length only sets the volume, so the storm " +
                "swells to 130 at this moment.")),
        new("{storm; under; loop; volume=60; ramp-start=2.5}",
            Tip("{storm; under; loop; volume=60; ramp-start=2.5}",
                "Then the gust dies down over two and a half seconds, behind Tom's reply.")),
        new("Old Tom: [slowly, with quiet amusement; pan=-50; volume=150] Did they? Well.\n" +
            "I'll tell you one thing: it didn't take.",
            Tip("I'll tell you one thing: it didn't take.",
                "A dialog can go on for several lines. The line breaks make no difference " +
                "to the speech.")),
        new("### Section #: Radio Call",
            Stop("### Section #: Radio Call",
                "The heading of a section of the chapter, numbered 2.1. It changes nothing " +
                "that is heard.")),
        new("{[morse, Gull Rock]; under; volume=50}",
            Tip("[morse, Gull Rock]",
                "Another sound that the app makes: the name of the lighthouse in Morse code.")),
        new("{static; loop=1.5; ramp-end=1}",
            Tip("loop=1.5",
                "A second and a half of static, repeating the sound as needed. The script waits " +
                "for it."),
            Tip("ramp-end=1",
                "For the last second, it falls to the volume of the next cue.")),
        new("{static; under; loop; volume=40}",
            Tip("{static; under; loop; volume=40}",
                "Then the static carries on at 40%, under the radio calls.")),
        new("French Operator: [volume=75; pause=0; #mark French lady] Gull Rock, ici Port " +
            "Élise. Répondez, s'il vous plaît!",
            Stop("#mark French lady",
                "A bookmark, with a name, to find this line again from the Navigate menu " +
                "or the navigation pane. It changes nothing that is heard."),
            Tip("Gull Rock, ici Port Élise. Répondez, s'il vous plaît!",
                "A dialog in another language. The script is UTF-8, so accented letters " +
                "are fine anywhere.")),
        new("Radio Operator: [fearful; volume=75; delay=-0.3] Gull Rock, this is Port Élise. " +
            "Are you receiving?\nYour light has gone out.",
            Tip("fearful",
                "Another of TaskAGI's mood tags."),
            Tip("delay=-0.3",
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
        new("Old Tom: [laugh; pan=-50; delay=0.4] An hour, was it? [gently, almost kindly] " +
            "Look again, Caoimhe.",
            Tip("laugh",
                "Another tag. He laughs before he speaks."),
            Tip("[gently, almost kindly]",
                "The mood changes partway through, this time in your own words.")),
        new("{pounding again; under; loop; volume=115; pan=50}",
            Tip("{pounding again; under; loop; volume=115; pan=50}",
                "Repeats the pounding under the words, until it is stopped.")),
        new("{pounding again; stop; under; ramp-start=5}",
            Tip("Now fade out the two sounds,",
                "A comment, between /* and */: a note that is never spoken and costs " +
                "nothing. One that is a single line starts with // instead."),
            Tip("under",
                "The script doesn't wait for the pounding to fade, so the storm starts to " +
                "fade at the same time."),
            Tip("ramp-start=5",
                "The pounding fades out over five seconds.")),
        new("{closing; under}",
            Tip("{closing; under}",
                "The closing music starts while the other sounds fade, and plays to its end " +
                "behind the last words.")),
        new("Narrator: [tempo=0.85; volume=200; delay=1.7; pause=0.8] The End",
            Tip("tempo=0.85",
                "Slower than usual, for the last words."),
            Tip("The End",
                "The last dialog."),
            Stop(TutorialPart.Panel,
                "The settings of whatever you click, here the last dialog. At the top, you " +
                "can bookmark, move or delete it, and play it by itself. In a script of " +
                "your own, you can change the settings here or in the text on the left, and " +
                "the other always follows.")),
        new(null,
            Stop(TutorialPart.AudioMenu,
                "In a script of your own, this menu generates the speech, which uses the " +
                "minutes of your TaskAGI account. Your key for that is set here too."),
            Stop(TutorialPart.FileMenu,
                "This menu exports the audio as one file, a file for each chapter, or a " +
                "track for each voice and sound."),
            Stop(TutorialPart.HelpMenu,
                "Help > Examples opens the scripts that come with the app, this one " +
                "included. They are read-only, but you can look at every setting, play them, " +
                "and copy things from them into your own scripts. To change one, use File > " +
                "Save As… and work on your copy.\n\nThat is the end of the tour. Help > Open " +
                "Example Tutorial starts it again.")),
    ];

    // All that were found, in the order of the script. Those about playing it come after the title,
    // and those about the menus are last.
    public IReadOnlyList<TutorialTip> Tips { get; }

    // Those that the tour goes to.
    public IReadOnlyList<TutorialTip> Stops { get; }

    // The lines and phrases that aren't in the script. There are only any if the example was
    // changed without changing the explanations.
    public IReadOnlyList<string> Missing { get; }


    // CONSTRUCTOR
    // The document is the example script. Any tips that it doesn't have are left out.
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
                    next, place => IsLine(place.Entry is { IsComment: false } found
                                              ? found.Content : place.Text, line.Text));
                if(index < 0) {
                    missing.Add(line.Text);
                    continue;
                }
                (heading, entry, text) = page[index];
                next = index + 1;
            }
            int from = 0, start = 0, length = 0;
            foreach(Note note in line.Notes) {
                if(note.Phrase is not null) {
                    start = FindPhrase(text, note.Phrase, from);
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

        static bool IsLine(string text, string line) => line.EndsWith('\n')
            ? text.StartsWith(line, StringComparison.Ordinal) : text == line;
    }


    // FIND PHRASE
    // Returns where the phrase is in the text, from "from" on, or -1 if it isn't there. It is only
    // looked for in a comment if it isn't anywhere else.
    //
    static int FindPhrase(string text, string phrase, int from) {
        int at = text.IndexOf(phrase, from, StringComparison.Ordinal);
        while(at >= 0 && ScriptComments.IsInComment(text, at)) {
            at = text.IndexOf(phrase, at + 1, StringComparison.Ordinal);
        }
        return at >= 0 ? at : text.IndexOf(phrase, from, StringComparison.Ordinal);
    }


    // NUMBER OF
    // Returns which stop of the tour the tip is, from 1, or 0 if the tour doesn't stop there.
    //
    public int NumberOf(TutorialTip tip) => Stops.ToList().IndexOf(tip) + 1;


    // STOP AFTER
    // Returns null if there is none.
    //
    public TutorialTip StopAfter(TutorialTip tip) {
        return Tips.SkipWhile(other => other != tip).Skip(1).FirstOrDefault(other => other.IsStop);
    }


    // STOP BEFORE
    // Returns null if there is none.
    //
    public TutorialTip StopBefore(TutorialTip tip) {
        return Tips.TakeWhile(other => other != tip).LastOrDefault(other => other.IsStop);
    }
}
