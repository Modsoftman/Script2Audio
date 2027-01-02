# script2audio Help

**Have a story already?** See how to [turn it into a script with AI](#turn-a-story-into-a-script-with-ai).

## Concepts

script2audio turns a written script into an audio file, such as an MP3. You write who speaks and what they say, and where the sounds go. TaskAGI HyperVoice, an online service, speaks the words, and script2audio mixes the speech and the sounds together.

### A script is a text file

A script is a plain text file, whose name ends in `.s2a`. It has a title and up to five sections:

| Section | What is in it |
|---|---|
| **Metadata** | Who wrote it, its cover and the like, for the [tags of the files](#metadata). You may not need any. |
| **Voices** | The characters, and the voice that each one has. A narrator is a character too. |
| **Sounds** | The audio files that the script plays, each with a short name |
| **Pronunciations** | Words that TaskAGI says wrongly, and how to say them. You may not need any. |
| **Script** | What is heard, in order: dialogs, sound cues and pauses |

The script can be divided into [chapters and sections](#chapters-and-sections), to find your way around it. A chapter can also be in [a file of its own](#keep-a-chapter-in-its-own-file).

Each character, sound, pronunciation, dialog, cue, pause or heading is an **entry**. You can write a script in any text editor, but you don't need to know the format to use the app. [Script file format](../SCRIPT_FORMAT.md) describes all of it.

### The text and the panel are the same thing

The left of the window shows the script as text, and the panel on the right shows the settings of the entry that you are in. They are two views of the same thing. Choose `sad` in the panel (2), and `[sad]` appears in the text (1). Type `[sad]` in the text, and the panel shows it. Use whichever is quicker.

![The whole window, with a dialog that starts with [sad] and the panel with the mood sad](screenshots/full-window.png)

### From script to audio

1. **Generate the speech.** Each dialog is sent to TaskAGI, which returns a recording of it. This needs an internet connection and a [TaskAGI key](#set-your-taskagi-key), and uses the minutes of your TaskAGI plan.
2. **Listen and change.** Play the script in the app, and edit it, even while it plays. Your computer puts the speech, sounds and pauses together as you go. This costs nothing.
3. **Generate what is new.** Only dialogs whose speech would be different have to be generated again.
4. **Export.** Save the finished audio as an MP3, an M4B audiobook, an Ogg Vorbis file, a FLAC or a WAV, or as [a file for each chapter](#export-a-file-for-each-chapter) or [a track for each character and sound](#export-a-track-for-each-character-and-sound).

### Speech is only paid for once

script2audio keeps all the speech that it generates. A dialog is only generated again if something that TaskAGI is sent has changed:

| Changing this uses minutes | Changing this is free |
|---|---|
| The words, or how to pronounce them | The volume, the tempo, the pitch, the pan and the effect |
| The mood | The delay and the pause |
| The speed | Sounds, cues and pauses |
| The voice or the language | The order of the script, and the names of characters |
| The [take](#try-another-take), to one that you haven't generated | The take, to one that you have |

- **A change to a character counts for all their dialogs.** A different voice means generating everything that they say again. A different speed or default mood only affects the dialogs that don't have their own.
- **Going back is free.** If you undo a change, the speech from before it is still there.
- **What you hear is what you get.** TaskAGI performs the same words differently each time. The performance that you hear when you play a dialog is the one that goes in the whole script. If you don't like it, [try another take](#try-another-take).

### Synthesized sounds are kept too

A long piece of [synthesized](#synthesize-a-sound) music takes a few seconds to make. When you save or close a script, the app keeps the ones that it has made for it, next to the speech, so that they are ready at once when you open the script again. What you only tried out isn't kept, and when you change a sound and save, its old version is deleted. An update that changes how sounds are made deletes the old ones too. They never use any minutes. The app and the command line can play sounds directly from the installed examples, even in a script you saved under another name.

### Defaults and exceptions

A character has a default mood, speed, language, pan and effect, which apply to everything they say. A dialog can have its own, which is used instead. The pan and the effect of a cue are used instead of its sound's too.

Volumes and tempos are different, because they multiply. A volume says how loud something sounds, so a dialog at 50% is about half as loud as its character usually is, and a cue at 50% is about half as loud as its sound usually is. So you can make a character or sound louder everywhere, and keep the differences between its dialogs or cues.

The lines under the title, **Voices** and **Sounds** can have a volume too, for everything under them. To make all the sounds quieter next to the voices, for example, click the line under **Sounds** and type `[volume=70]`, or set it in the panel. The one under the title makes the whole script louder or quieter.

### Speed and tempo

There are two ways to make speech faster or slower:

| | Speed | Tempo |
|---|---|---|
| What it does | Asks the voice to speak faster or slower | Makes the finished recording faster or slower, at the same pitch |
| Range | 0.5 to 1.5 | 0.5 to 2 |
| Changing it | Generates the speech again, which uses your minutes | Is free, but long audio takes [a moment to prepare](#before-you-change-a-tempo) |
| Where it goes | A character or a dialog | The whole script, all the voices, a character, a dialog, all the sounds or a sound |

For the tempo of the whole script, click the line under its title. Type it there, as in `[tempo=1.1]`, or set it in the panel. It is for everything: the speech, the sounds and the timing. At 2, a delay, a pause, a ramp or a timed loop lasts half as many seconds as it says, so everything keeps its place.

The line under the **Voices** heading is only for the speech, and the one under **Sounds** only for the sounds. Each character, dialog, sound and cue can have a tempo too.

Tempos multiply, so if the script is at 1.1 and a character at 1.2, the character is at 1.32. For any dialog, sound or cue, they can't go below 0.5 or above 2 together. Speech usually sounds fine up to about 1.5.

To change only the timing, set the tempo of the script to 2, say, and those of the voices and the sounds to 0.5. Speech and sounds are then as they were, and only the delays, pauses, ramps and timed loops are shorter.

#### Before you change a tempo

A tempo changes audio that is already finished, which has a price:

- **It sounds less natural,** the more so the further it is from 1. Everything is squeezed or stretched, also what wouldn't change if it were really played faster: the attack of a note, the crash of a cymbal, the thud of a knock.
- **It takes time.** The app has to prepare the audio again after each change, and each time that you open the script. That can be a few seconds for a long sound. A tempo for the whole script, or for all the sounds, does this to every sound in it.

What to do instead depends on what it is:

- **For a sound that the app [synthesizes](#synthesize-a-sound), change `t=` in its recipe,** such as `t=120` in place of `t=100`. That is generally better: the notes, steps or knocks come faster, but each of them sounds as it should. The sound has to be made again once, but music is then kept for the next time. `t=` makes no difference to a sound that has no beat, such as a single door or thunder.
- **For speech, use the tempo.** The speed is no substitute, because TaskAGI performs the words again, and that can be a very different performance. The tempo keeps the one that you like. To make only the speech faster, set it in the line under **Voices**, and not in the one under the title.
- **For a sound in a file,** the tempo is the only way.

**How the tempo works.** Playing a recording faster would squeeze its sound waves, which raises the pitch. Instead, script2audio cuts the audio into overlapping pieces, a few hundredths of a second long, and puts them closer together or further apart, each fading into the next. So there are fewer or more waves, but each keeps its shape. Each piece is taken from close to its place, wherever its waves best carry on from the piece before, so that the joins are hard to hear. This method is called WSOLA, for waveform similarity overlap-add. Werner Verhelst and Marc Roelands published it in "An overlap-add technique based on waveform similarity (WSOLA) for high quality time-scale modification of speech", Proc. IEEE ICASSP-93, vol. 2, pp. 554–557, 1993.

### Pitch

You can make a voice higher or lower, which is a quick way to make a giant or a child, or to tell apart two characters who share a voice. Set the **Pitch** of a character or a dialog in its panel, or click the line under the **Voices** heading to set it for all the voices.

It is in semitones, the steps between neighboring keys of a piano, from -12 to 12. A negative number is lower, and 0 leaves the voice as it is. The whole voice moves, so the speaker seems larger or smaller. Up to about 3 either way can pass for another person, and further sounds like a cartoon or a monster.

Sounds can have a pitch in the same way: set it for a sound or a cue, or for all the sounds in the line under the **Sounds** heading.

Pitches add up, so if a character is at -3 and one of their dialogs at 1, that dialog is at -2. Together they can't go below -12 or above 12.

Changing the pitch is free, like the tempo, and the speech or the sound takes as long as before. Music can sound rough far from its own pitch or tempo. If the app [synthesized it](#synthesize-a-sound), changing its notes is cleaner.

### Pan

You can put a voice or a sound to the left or the right, so that listeners can tell who is speaking, or where a door is. Set the **Pan** of a character, a dialog, a sound or a cue in its panel.

It is from -100, all the way to the left, to 100, all the way to the right, and 0 is the middle. For people who talk to each other, about 15 to 40 to each side is enough. At 100, a voice is in one ear only, which is tiring in headphones.

A dialog's pan is used instead of its character's, and a cue's instead of its sound's, so 0 puts one line in the middle. If a loop carries on with another pan, it moves there gradually. With a long start ramp, that can be a car that drives past.

Changing the pan is free, and you hear it at once. A script with one is exported in stereo, unless you [choose mono](#export-the-audio). Then everything is in the middle again, and what was far to one side is a little quieter.

### Effects

An effect is what a voice or a sound is heard through. Set the **Effect** of a character, a dialog, a sound or a cue in its panel. These are the ones to choose from:

- **phone:** the other end of a telephone.
- **radio:** an old radio or a walkie-talkie. It adds no hiss, so play a sound of static under it if you want one.
- **loudspeaker:** an announcement in a train station, from a metal horn and more than one loudspeaker. It can be hard to follow, so keep it short.
- **through-door:** behind a closed door or a wall.
- **room:** in a small room, with faint, short echoes.
- **hall:** in a large hall, a church or a station, with faint echoes that take about two seconds to die away.
- **cathedral:** in a cathedral or a cave, with stronger echoes, for about four seconds.
- **distant:** far away and outdoors, for somebody who is shouting. It is thin and much quieter, and swells a little, as if the wind carried it. You don't have to turn it down yourself.
- **thoughts:** inside somebody's head, for what a character thinks but doesn't say. It is warm, with soft echoes, and seems to come from no direction, which is heard best in headphones.

Give **room**, **hall** or **cathedral** to everybody and every sound that is in the same place. Their echoes go on after the words, over whatever comes next, but nothing in the script moves.

A dialog's effect is used instead of its character's, and a cue's instead of its sound's. Choose **none** there to turn that off. If a loop carries on with another effect, it changes to that gradually, so a storm can be muffled until somebody opens the door.

Changing the effect is free, and you hear it at once.

### Time runs down the page

Each entry of the script starts when the one before it ends. There are two ways to overlap them:

- **A sound can play under the script.** The script goes on while it plays, so rain can fall behind a whole conversation.
- **A dialog or a sound can start early.** A negative delay makes one character interrupt another, or a door slam over somebody's last word.

### The audio follows the script

There is nothing to generate again after a change that is free, such as to a volume, a tempo, a pitch, a pan, an effect, a pause or the order of the script. You hear it the next time you press **Play**, or almost at once if the script is playing. The [colored bars](#what-the-colors-mean) beside the script show what can be heard, and what needs new speech first.

## Get started

### Install script2audio

Download `Script2Audio-Setup-<version>-win-x64.exe` from the [releases on GitHub](https://github.com/Modsoftman/Script2Audio/releases/latest), and run it. It installs this app and the [command line app](#the-command-line), and needs nothing else on your computer.

- **Install for me only,** the default, needs no administrator. **Install for all users** puts it in Program Files for everyone on the computer.
- **Add the command line app to the PATH,** ticked by default, lets you type `script2audio` in any terminal that you open afterwards.
- **Script files open in script2audio.** Double-click any `.s2a` file to edit it. If you had already chosen another app for them, such as a text editor, Windows keeps that choice. To change it, right-click a script, choose **Open with > Choose another app**, pick **script2audio** and choose **Always**, or set it in **Settings > Apps > Default apps > script2audio**.

Windows may warn that the setup is from an unknown publisher, as it isn't signed. Choose **More info**, then **Run anyway**.

To uninstall, use **Settings > Apps > Installed apps**. You are asked whether to delete your TaskAGI key, your settings and all the speech you have generated too. Choose **No** to keep them, for if you install it again, as generating the speech again would use your TaskAGI minutes. You can still delete them later: the question says which folder they are in, and how big it is. Your scripts and exported audio are never deleted.

### Open the example tutorial

When you open script2audio, it offers a tour of an example script, a short radio play with several characters and sounds. It first [checks for a new version](#update-script2audio), for a few seconds at most, and says under the title what it found. You can answer once that is done. If it couldn't check, such as without an internet connection, it tries again the next time that you open script2audio.

![The Welcome to script2audio window, which offers the tutorial](screenshots/welcome.png)

- **Open the Tutorial** opens the example straight away.
- **Not Now** goes on without it.
- **Don't show me this again** stops the window from appearing when script2audio opens.

You can open the tutorial at any time with **Help > Open Example Tutorial**. The window doesn't appear when you open a script by double-clicking it, or recover one.

![The example tutorial, with a balloon that explains part of the script](screenshots/tutorial.png)

- **Take the tour.** A balloon explains one thing at a time. Press **Next** or **Prev** to go on or back. **Escape** closes the balloon, and **Continue Tour** at the top opens it again.
- **Click anything with a dotted line under it** to see what it does. **Next** then goes on with the tour from there.
- **Listen to it.** Its speech is included, so you can press **Play** straight away, without a TaskAGI key and without using any minutes. The balloons are hidden while the script plays, and come back as soon as you pause it. To [go to another part](#play-the-whole-script) while it plays, click it, or use the navigation pane or the up and down arrows.
- **Nothing can be changed,** so feel free to look around. The settings are shown in the panel, but the buttons and menus that would change the script are off.

**End Tutorial** at the top, or **Finish** on the last balloon, closes the example and starts a new script.

### Look at the examples

**Help > Examples** lists the scripts that come with script2audio, and opens the one that you choose:

- **The Keeper of Gull Rock** is the radio play of the tutorial, without the balloons.
- **The Ring** is a short comedy that plays each of the [effects](#effects), such as a telephone, a hall or somebody's thoughts, with a narrator who says which is which.
- **Synthesized Music** has the instruments and drums, examples of the notation and pieces for soloists and ensembles.
- **Synthesized Sound Effects** has footsteps, doors, slaps, voices, weather, signals and backgrounds.

They are read-only. You can look at every setting, [find](#find-and-replace) something, and play them straight away, as their speech and most of their music are included. The app makes the longer pieces at the end of **Synthesized Music** and the storms at the end of **Synthesized Sound Effects** in the background when you first open each script. Playing an example needs no TaskAGI key and uses none of your minutes. You can also select text and copy it, to paste it into a script of your own.

To change one, press **Save As…** at the top, or choose **File > Save As…**. This saves a copy where you choose, with its sound files in a folder called `sounds` beside it and its cover in one called `art`, and opens the copy. If there is a different file with the same name in one of those folders, yours stays as it is, and the copy's gets a number. Only what you change so that it [has to be generated again](#speech-is-only-paid-for-once) needs a key and minutes.

### Update script2audio

Each time it opens, script2audio looks on GitHub for a newer version. If the [welcome window](#open-the-example-tutorial) is shown, it waits for that. The first time it finds one, it says straight away what is new in it. After that, it offers the same version at most once a day.

![The Update script2audio window, offering version 1.1.0](screenshots/update.png)

- **Install Now** downloads the new setup, closes script2audio, installs the new version and opens it again. If your script has changes, you can save them first.
- **Skip This Version** doesn't offer that version again by itself. A later one still is.
- **Later** asks again the next time that you open script2audio, once a day has passed.

Choose **Help > Check for Updates** to look straight away, whether or not you skipped a version. A copy that you built yourself, rather than installed, opens the release page instead of installing.

Choose **Help > Release Notes** to read what is new in every version, newest first, as GitHub has it. The version that you have is marked.

![The Release Notes window, with the notes of two versions](screenshots/release-notes.png)

### Set your TaskAGI key

You need a key to generate speech and to hear samples of the voices. You can write and edit scripts without one.

script2audio doesn't speak the words itself. TaskAGI HyperVoice, an online AI service, turns text into natural-sounding speech, with a wide choice of voices and moods that you describe in your own words. script2audio sends it each dialog, with the character's voice, mood and speed, and HyperVoice sends back the recording. So you need your own TaskAGI account, and its key, and the speech uses the minutes of your TaskAGI plan.

**If you don't have an account yet,** the author would appreciate it if you signed up with [the author's affiliate link](https://taskagi.net/go/modsoftman). TaskAGI then pays the author a share of what you pay in your first year, which helps keep script2audio going. Once you have an account, sign in at taskagi.net, open the Studio, and create a key on its API page.

![The Set TaskAGI Key window](screenshots/key.png)

Choose **Audio > Set TaskAGI Key**.

1. Paste your key here. It is saved on this computer, for you only. **Save** checks a new key with TaskAGI first, which needs an internet connection but uses none of your minutes. If the key doesn't work, or can't be checked, the window says why and nothing is saved.
2. If you don't have a TaskAGI account, this signs you up for TaskAGI HyperVoice with the author's affiliate link. The line under it says where to find your key once you have one.

The title bar then shows how many minutes you have used in this session and this month, how many are left, and when they reset. That is at midnight UTC at the start of each month, which the title bar shows in your own time, so it can be the evening of the last day. It is brought up to date after each dialog that is generated.

### Make your first audio

1. Choose **File > New**. The script starts with a narrator, and an empty dialog for them.
2. Click after `Narrator:` under **Script**, and type what they say, such as `Somebody was knocking.`
3. Press Enter twice, and type a name, a colon and some words, such as `Mara: Who's there?`
4. Click somewhere else. Anyone new is added to **Voices**, with a voice that suits their name.
5. Click a dialog, and press **Play** in the panel to hear it.
6. Choose **Audio > Generate Speech**. The app says what it will cost. Press **Generate**.
7. Press **Play script**, at the bottom right, to hear the whole script.
8. Choose **File > Export Audio** to save it as a file.

## The main window

![The main window, with its parts numbered](screenshots/main-window.png)

1. **The menus.** Anything that has a keyboard shortcut shows it there. They are all [listed below](#keyboard-shortcuts). The button with three lines beside them shows the [navigation pane](#the-navigation-pane).
2. **The title** of the script, and under it a line for options that apply to all of it, the volume and the [tempo](#speed-and-tempo). If the script has [metadata](#metadata), it is under that.
3. **Voices:** a line for each character. The figure at its end is [how loud they are](#compare-how-loud-things-are). The line above them is for options of all the voices: the volume, the tempo and the [pitch](#pitch).
4. **Sounds:** a line for each audio file, with the same figure. The line above them is for the same options of all the sounds.
5. **Pronunciations:** a line for each word that is [said another way](#pronunciations).
6. **The script itself.** The note (♪) means that the speech of a dialog has been generated. An orange wave with a flat top, here or in the lists above, means that something is [too loud](#find-what-is-too-loud). A ribbon is a [bookmark](#bookmarks). A dotted line is under each word that has a pronunciation.
7. **[The panel](#the-panel),** with the settings of the entry that you are in. Click any entry to see its settings.
8. **The controls for the whole script.** See [Play the whole script](#play-the-whole-script).
9. **The status line.** On its left are messages about what has just happened. If one is too long for the line, hold the pointer over it to read all of it. On its right is how many dialogs still need speech, with about how many minutes that takes, and how many [problems](#fix-problems) the script has. Each is only there if there are any.

The triangle beside a heading [folds that section](#fold-the-sections).

To resize the panel or the [navigation pane](#the-navigation-pane), drag the grip in the middle of the line between it and the script. The grip has diagonal lines, and lights up under the pointer. Double-click it for the normal width.

The first time, the window takes most of the screen. After that, it opens with the size and place that it had, maximized or not, and the panel is as wide as you left it. The windows of **Synthesize**, **Score**, **Trim & Level**, **Voices** and **History** keep the size that you give them too. If the screen that the window was on isn't there any more, it goes back to how it was the first time.

### The panel

The panel shows the entry that you are in. Its top has the same things for every kind of entry, and never scrolls. Only the settings under it do.

![The top of the panel for a dialog](screenshots/panel.png)

1. **Add a bookmark,** or [name or remove it](#bookmarks). The ribbon is filled if there is one.
2. **Move** the entry up or down.
3. **Delete** the entry. **Edit > Undo** brings it back.
4. **Play** this entry by itself, or pause it. The buttons around it, from left to right, go back to its start, skip back or forward 5 seconds, and repeat it until you turn that off. You can skip in it once it has been started, also while it is paused. Skipping never leaves the entry: past its end, it stops, or starts again if it repeats. If **Play** is dimmed, hold the pointer over it to see why.
5. **What playing it costs:** **♪ Free** if its speech has been generated already, or else about how many minutes of your TaskAGI plan that will use. Sounds are always free.
6. **Take:** which [performance](#try-another-take) of the dialog to use, and how many there are. Choosing one is free, and plays it once.
7. **New take** generates [another one](#try-another-take), which uses your minutes.
8. **Delete take** [deletes the one that is chosen](#delete-a-take).

What an entry can't have now is dimmed, and what its kind never has isn't there. Only dialogs have takes, for example, and a pause or a heading has nothing to play. In a narrow panel, the takes and the buttons for playing are on two lines, and the name of each setting is above its box.

The settings of a character, a dialog or a sound are in groups. At the right of each group's name is what a change costs:

- **Speech** is what TaskAGI is sent. After a change, the speech has to be generated again, which uses minutes.
- **Mix** and **Timing** are what the app does with the audio afterwards. They are free to change as often as you like.

A setting that the entry has itself is in copper, or in orange with the dark theme. An empty box shows in dimmer italics what applies, such as the character's own speed. That isn't set in this entry, and it goes away as soon as you type. **↺** is there if the entry has a setting of its own. It takes that out of the script again, and **Edit > Undo** brings it back.

A box for long text, such as the **Source** of a sound or a **Description**, has a handle with diagonal lines under it. Drag that to make the box higher or lower, or double-click it to fit the box to its text. The app remembers the height for the next time, one for sounds from files and another for recipes.

### Get help where you are

Press **F1** anywhere, and this help opens in your browser at the part about what you are doing:

- **In the script,** it is about what the cursor is in or right beside. In `[sad; pitch=-2]`, that can be moods or the pitch, and in the recipe of a synthesized sound it is that very word: at `r=30/4` it is rubato, and at `T:1..4` what is left to chance.
- **In the panel or a dialog,** it is about the box or the button that has the focus, such as **Rubato** in **Synthesize**.
- **In a menu,** it is about the item that is highlighted, or else about that menu, if there is something about it.

If there is nothing in particular, it opens at the start. Dialogs also have a **?** in the bottom left corner, which opens the help about the whole dialog. The one at the top right of the panel is about the kind of entry that the panel shows, such as a character, a sound, a cue or a pause, and the one above the [controls for the whole script](#play-the-whole-script) is about those. A short question or message has none, but F1 works there too.

### Fold the sections

Press the triangle to the left of **Metadata**, **Voices**, **Sounds**, **Pronunciations** or **Script** to leave only its heading, with how many entries it has. If there are mistakes in what is hidden, the heading has a red bar and says how many [problems](#fix-problems) there are. Press it again to show them. **View > Fold All Sections** does it for all of them at once, and then becomes **Unfold All Sections**.

![Two folded sections, with how many entries each has](screenshots/folded.png)

Folding only changes what you see. What is hidden is still played, checked, exported and saved, and **Replace All** changes it too. The app remembers what is folded in each script on this computer, but never puts it in the file.

A section opens by itself when you go to something in it, such as a problem, a bookmark or a match of a search, or with **Back** or **Undo**. **Play script** opens **Script**, but if you fold it while the script plays, it stays folded. The arrow keys pass over what is folded.

### Compare how loud things are

The figure at the end of each line in **Voices** and **Sounds** is how loud it sounds, compared with the character who speaks the most, who is always at 100%. Anything else at 100% is as loud as they are, and at 50% about half as loud. If one character is hard to hear next to the others, or a sound drowns them, the figures show it, and by how much.

- **It counts the volume on that line,** and those for all the voices or all the sounds, but not those of single dialogs and cues. Change the volume, and the figure follows. The character who speaks the most stays at 100%, so a change to their volume moves all the other figures instead.
- **Voices aren't equally loud to begin with.** TaskAGI makes some quieter than others, and a whisper much quieter than a shout, so a character's figure depends on their moods too. Hold the mouse over the figure to see how far their dialogs go from quiet to loud.
- **Only speech that has been generated counts.** The figure is fainter while some of a character's dialogs have none. A dash means that there is nothing to measure yet.
- **100% isn't a target.** A storm behind a conversation is usually better well below it, and a sudden knock can be above.

### Find what is too loud

Where everything that plays at once is louder than audio can be, a limiter turns it down for that moment. An orange mark, a wave with its top cut flat, shows where. Hold the mouse over it to see for how much of the time that is, and the highest volume at which it wouldn't happen. The time includes the half second in which the volume comes back.

- **On a dialog or a cue,** it is about everything that can be heard while that plays. The volume is the one to give that dialog or cue, if nothing else changes.
- **On a sound,** it means that the sound is turned down somewhere in the script, or when it is played by itself. The volume is the one for its line, which changes all of its cues.
- **On a character,** it means that their voice is turned down somewhere. While someone speaks, the limiter turns the sounds down first, by up to half, to make room. That alone isn't marked on the character, only on the dialog, the cue and the sound.
- **On the line under the title, Voices or Sounds,** it is about everything that the line is for. The volume is the one for that line, which is a quick way to turn all of it down at once and keep the differences.
- **If even 0% wouldn't avoid it,** the rest is too loud without this. Look at the other entries with a mark.
- **You don't have to get rid of every mark.** A sound that makes a little room for a voice is often just right. But if a voice is marked, or something is turned down for much of the time, a lower volume usually sounds better.

The marks appear a moment after a change, and only count speech that has been generated.

### Open a recent script

**File > Open Recent** lists up to 10 scripts that you opened or saved last, with the latest first. The one that is open now isn't in the list, and neither is one that has been moved, renamed or deleted. A script on a drive that isn't connected is listed again once the drive is back. The submenu is dimmed if there is nothing to list.

### Close a script

**File > Close** does the same as **File > New**: it asks whether to save any changes, and then starts a new script. To close the app, choose **File > Exit**.

## Write the script

The script works like one page of text. Click in an entry to put the cursor there and type, and the arrow keys then go from one entry to the next.

An entry can also be **selected** without the cursor in it, to look at its settings or to listen. The entry that is playing is, and so is one that you go to with the [controls for the whole script](#play-the-whole-script). So is one that you choose in the [navigation pane](#the-navigation-pane) or the **Navigate** menu. The title and the **Script** heading can be selected too: click beside the words. The up and down arrows then select what is before or after. Press Enter to put the cursor at the end of the text, or click in it.

| To do this | Do this |
|---|---|
| Start a new entry | Press Enter twice. In **Metadata**, **Voices**, **Sounds** and **Pronunciations**, press it once. |
| Start an entry with a character, a sound, a pause or a heading | In a new entry of the script, a list of them appears as you would type them: `Mara:`, `{knock}`, `{[` for a [sound that the app makes](#synthesize-a-sound), `{pause`, `##` for a chapter and `###` for a section. It gets shorter as you type, with or without the signs. Press the up and down arrows to choose one and Tab or Enter to use it, or click one. Press Escape to close the list, and Tab to open it again. Tab also opens it in the name at the start of an entry that is already right, to change it for another. |
| Change who says a dialog | Change the name before the colon. While it isn't the name of a character, a list of the characters appears, as for a new entry, and the rest of the dialog is kept. |
| Change the sound of a cue | Change its name, inside the braces. While it isn't the name of a sound, a list of the sounds appears, and the cue's options are kept. |
| Split a dialog in two | Press Enter twice in the middle of it. The second part is given the same name, mood and other settings, which go again if you join them. If there is a pause there, [the speech is divided too](#divide-a-dialog-with-its-speech). |
| Join an entry to the one before | Press Backspace at its start |
| Add a sound cue | Type `{` at the start of a line, and then the name of the sound |
| Add footsteps, a knock, rain or thunder | Choose **Append > Foley (footsteps, doors)…** or **Append > Weather (rain, storms)…**, and [make the sound](#synthesize-a-sound) |
| Add another sound to synthesize that is only used here | Choose **Append > Simple effects (wind, telephone)…** or **Append > Music…**, or type `{[` and [what to synthesize](#use-a-synthesized-sound-only-once) |
| Add a pause | Type `{pause 2}`, or choose **Append > Pause** |
| Say how to pronounce a word | Select it in a dialog, and choose **Append > Pronunciation**. See [Pronunciations](#pronunciations). |
| Add an entry after the one that you are in | Use the **Append** menu |
| Add an entry at the end | Press a button below the script, such as **Add dialog** or **Add chapter** |
| Start a chapter or a section | Type `## ` or `### ` and its title at the start of a line, or choose **Append > Chapter** or **Append > Section**. See [Chapters and sections](#chapters-and-sections). |
| Add or remove a bookmark | Click at the far right of the entry, where the pointer turns into a hand, or use the ribbon at the top of the panel. See [Bookmarks](#bookmarks). |
| Go to a chapter, a section or a bookmark | Use the [navigation pane](#the-navigation-pane) or the **Navigate** menu |
| Go back to where you were | Press Alt+Left. See [Go back to where you were](#go-back-to-where-you-were). |
| Play, move or delete an entry | [Right-click it](#play-move-or-delete-an-entry), or use the top of [the panel](#the-panel) |
| Comment out an entry, or uncomment it | Press Ctrl+/, or choose **Edit > Comment Out** or **Edit > Uncomment**. See [Comments](#comments). |

![The list of what a new entry can start with](screenshots/completions.png)

A character that the script uses can't be deleted. Delete what uses it first, or change that to use another. A sound that the script uses [can be deleted along with its cues](#delete-a-sound).

### Play, move or delete an entry

Right-click an entry for what you can do with it: cut, copy and paste text, play it or the script from there, append something after it, bookmark it, comment it out, move it or delete it. The right-click also goes to the entry, and keeps any text that you have selected in it.

![The menu of an entry](screenshots/entry-menu.png)

The same is in the menus, and most of it has a key:

- **Play Entry** (F5) does what **Play** at the top of [the panel](#the-panel) does, so it uses your minutes if the dialog has no speech yet. Holding the key down plays it only once. **Play Script** (Shift+F5) plays the whole script from that entry, and never uses any. Both pause what is playing already, and are in the **Audio** menu.
- **Move Up** (Alt+Up) and **Move Down** (Alt+Down) stay within the section, such as **Sounds**. In a box of the panel with a list of values, those keys open the list instead. They are in the **Edit** menu, with **Delete Entry**.

### Blank lines

The blank lines of a file mean nothing, apart from the one between two dialogs, and the app keeps them where they are. Usually they aren't shown, and anything new gets them to suit what is around it. To see and change them, choose **View > Blank Lines**. Choose it again to hide them.

![The script with its blank lines, and the cursor in one](screenshots/blank-lines.png)

Each blank line then has a row of its own, and there is a thin rule under everything. Click a blank line, or go to it with the arrow keys. Then:

- **Press Enter** to add another.
- **Press Backspace or Delete** to take it away. Removing the last blank beside a comment closes the gap, just as the controls in the [comment panel](#comments) do. The last blank between two dialogs has to stay, or they would be read as one.
- **Type something** to start a new entry there, of whatever kind the section has. The blank lines above and below it stay. The first line under the title is for the options of the whole script, and under **Voices** or **Sounds** a `[` there starts those of the section.
- **Press Tab** for the list of what the line can start with, in any section. It doesn't open by itself in a blank line.

At the end of an entry, Enter goes to a new blank line under it. In a dialog, press it twice, as the first only starts another line of the dialog. At the start of an entry, Enter adds a blank line above it, and Backspace takes one away. Deleting all the text of an entry leaves a blank line. **Undo** works for all of this.

The headings of the sections, such as **Voices**, are then shown as the file has them, in capitals or not. Click one to change its capitals, such as to `VOICES`. No other change to it is kept, or it wouldn't be a heading any more. Enter at its end adds a blank line under it.

An empty line for options isn't in the file, so it isn't there while the blank lines are shown. The app remembers whether you were showing them.

### The size of the text

To make everything larger or smaller, choose **View > Larger Text** or **View > Smaller Text**, or press Ctrl and `+` or `-`. **View > Reset Text Size**, or Ctrl+0, puts it back.

This is for the script, the menus, the buttons, the panel, [the navigation pane](#the-navigation-pane) and all the other windows. With larger text, the panel and the windows get larger too, so that as much fits in them as before. If a window would get higher than your screen, it scrolls, and its buttons stay in sight. The keys also work while you [synthesize a sound](#synthesize-a-sound). It changes nothing in the script or its audio, and the app remembers it.

### Light or dark

The app is light or dark as Windows is, and changes along with it. To have it always light or always dark, choose **View > Theme > Light** or **Dark**. **System Default** makes it follow Windows again. This is for all the windows, and the app remembers it.

### Tooltips

Hold the pointer over a button or a setting to read what it does. Once you know your way around, choose **Help > Show Tooltips** to turn these off, and again to have them back. The app remembers it.

Those that tell you something that you can't see anywhere else are always there: the rest of a text that is cut off, what the marks and the figures in the script say about its loudness, how a word is [pronounced](#pronunciations), and why a button is dimmed.

### Comments

A comment is a note for yourself, or a part of the script that is turned off for now. It is never spoken, sent to TaskAGI or heard, so it uses none of your minutes. Comments can go in every section, and between the title and **Voices**.

**Use `//` for notes that can wrap.** To turn off part of a script or keep a layout, put it in `/* … */`. The wrap commands leave the whole block alone, including any `//` lines inside it.

- **Type `//` at the start of a line** to make that line a comment. Elsewhere in a line, `//` is part of the text.
- **Type `/*` at the start of a line** for a comment that can have several lines, even blank ones. The app adds the `*/` that ends it, and moves anything after the cursor to the line below. Press Enter for another line of the comment. When you are done, type `*/`, which takes the place of the one that is there, or go past it with the arrow keys.
- **To add a comment above a character or a sound that the script uses,** type `//` or `/*` in front of its name. The comment gets a line of its own, and the name moves down to the next.
- **Press Enter in a `//` line** to start another line with `// `. A line containing just `//` makes a paragraph break. Press Backspace just after the prefix on an empty comment line to remove it. Press Enter on the resulting plain line to continue outside the comment.
- **Press Enter inside a `/* */` comment** to start a line without added indentation. Press Enter after `*/` to write what the comment is about, which is then attached to it, or to go to it if it is there already. Press Enter twice to leave the comment in a row of its own.
- **Press Ctrl+Enter in either kind of comment** to go straight to what follows it without changing the comment's text or layout.
- **With the caret in an entry's text, press Ctrl+/, or choose Edit > Comment Out,** to turn the entry off. It puts `/*` above the entry and `*/` below it. If a line already ends in `*/`, it would close the block early. In that case the editor puts `//` on each line and warns you that **Wrap All Comments** can change the layout. Select the resulting comment and press Ctrl+/ again, or choose **Uncomment**, to restore the text. **Uncomment** is available on standalone comments. Uncommenting a `/* */` block makes entries from the text inside it. One **Undo** puts back either.

![A standalone comment with its editor open, and a comment attached to a dialog](screenshots/comments.png)

1. **A comment with a blank line before and after it** has a row of its own, in dim slanting letters.
2. **An attached comment** touches an entry above or below it, or sits between its lines. Moving the entry carries the comment with it. Select the comment to edit, move or delete it on its own. When you move it, it is attached to the entry that it is then beside, while a comment in a row of its own stays in one.
3. **The panel follows the caret** and shows one run of `//` lines or one `/* */` block at a time. Edit the markers, indentation and line breaks as written. A complete edit reaches the script as you type. While the text in the box is incomplete, the script keeps the last valid edit. What is incomplete is dropped if you go to another comment, or change this one in the script.

Comments between lines of a recipe stay with the recipe. Edit them with the recipe in the script or in the panel's source box. They are shown or hidden with the rest of the recipe.

Drag the grip under the comment box to resize it. Double-click the grip to fit the box to the comment. The app remembers the height for the next comment.

**Gap above** and **Gap below** show how many blank lines separate the comment from the next row on each side. Use **+**, **−**, or type a count and press Enter. Zero closes the gap. Two runs of `//` lines then become one comment, while neighboring block comments keep separate editors. **Undo** restores the previous gap and both comments if they merged. The controls also work with blank lines hidden.

**Rewrap** rewrites the current `//` comment to fit the script, the panel, or a character count. It counts the indentation and prefix in the width and keeps bare `//` lines as paragraph breaks. The app remembers which width you chose.

**Edit > Wrap All Comments** fits every run of `//` lines to the script width, including comments between lines of a dialog or recipe. It treats script, notes and columns of text alike. The status line says how many comments changed. One **Undo** reverses the whole command.

A character or a sound that the script uses can't be commented out, as the script would lose it. A heading that is commented out isn't numbered, and isn't in the [navigation pane](#the-navigation-pane) or the **Navigate** menu. [Find and replace](#find-and-replace) looks in comments too, unless it is set to **Dialog only**.

### Find and replace

Press Ctrl+F, or choose **Edit > Find…**, to open a bar above the script, and type what to find. If some text is selected in the script, that is what it finds. All the matches are colored as you type, the first is selected and has a line around it, and the bar says how many there are.

- **Enter** or **F3** goes to the next match, and **Shift+Enter** or **Shift+F3** to the one before. After the last, it goes on from the top.
- **Escape** closes the bar and puts the cursor at the match. F3 still works then.

The list in the bar says where to look:

| Choice | What it searches |
|---|---|
| **Dialog only** | Only the words that the characters say. Not their names, nor anything in square brackets, nor comments. |
| **Script only** | Everything under the **Script** heading: names, directions, dialog, sound cues, pauses and headings |
| **Everywhere** | The whole file, with the title, the options, **Metadata**, **Voices**, **Sounds** and **Pronunciations** |

It starts with **Dialog only**, and remembers what you choose until you close the app.

**Match case** tells capitals from small letters, and **Whole words** leaves out matches that are only part of a word. A new line in a dialog counts as a blank, so a phrase is found even if it goes on to the next line. Replacing it then puts it all on one line.

To replace text, press Ctrl+R or choose **Edit > Replace…**. **Replace**, or Enter in the second box, changes the match that is selected and goes to the next. **Replace All** changes every match, and one **Undo** puts them all back.

To rename a character or a sound, replace the name **Everywhere** with **Replace All**, or change it in **Voices** or **Sounds**, which changes the entries that use it too. With **Script only**, the new name is a new character. Dialogs whose words have changed [need new speech](#speech-is-only-paid-for-once).

### Chapters and sections

Divide a long script into chapters, and chapters into sections, so that you can see what is where and get to it quickly. A chapter starts with a line such as `## The Storm`, and a section with one such as `### Midnight`. There are several ways to add one:

- **Type it** at the start of any line. The space after the `##` gives it an entry of its own, above or below whatever else was there.
- **Choose Append > Chapter or Append > Section** to put one after the entry that you are in. To start the script with one, click the **Script** heading first.
- **Press Add chapter or Add section** below the script to put one at the end.

The menu and the buttons give it a title for you to type over.

In the panel, you can change the title, and make a chapter a section or the other way round. You can also move a heading up or down, or delete it. Only the heading moves or goes, and not what is under it, unless you delete a chapter that is in [its own file](#keep-a-chapter-in-its-own-file).

A heading is silent. It takes no time, uses none of your minutes and changes nothing that you hear. Sounds play on through it. But an export can have [a mark for each chapter](#chapter-marks), or be [a file for each chapter](#export-a-file-for-each-chapter).

A script doesn't need any headings, and can have sections without chapters. The title of the script can have a `#` in front of it, as in `# The Visitor`, to go with the others, but doesn't need one.

#### Number the headings

Put a `#` in the title of a chapter or a section, and it becomes its number. `## Chapter #: The Storm` is shown as `Chapter 1: The Storm` if it is the first chapter. New headings are called `Chapter #` and `Section #`, so they are numbered unless you type something else.

- **Chapters are 1, 2, 3 and so on.** Sections are 1.1, 1.2 and 1.3 in the first chapter, and 2.1 in the second. Without a chapter before them, they are 1, 2 and 3.
- **Every heading with a title counts,** even if its title has no `#`.
- **The numbers follow your changes.** Move, add or delete a heading, and those after it are numbered again.
- **You see the number** in the script, the navigation pane, the **Navigate** menu and the chapters of an export. Put the cursor in the heading, and its text has the `#` again.

#### Refer to a heading in a dialog

A dialog can say the title of the script, or the number or the title of the chapter or section that it is in:

| Type this | To say |
|---|---|
| `[#title]` | The title of the script |
| `[##]` | The number of the chapter, such as `2` |
| `[##title]` | The title of the chapter, with its number if it has one |
| `[###]` | The number of the section, such as `2.1` |
| `[###title]` | The title of the section, with its number if it has one |

For example, `Narrator: [#title]. [##title].` after the heading `## Chapter #` says "The Visitor. Chapter 2."

The script always shows them as you typed them. TaskAGI is sent the words that they stand for, so when a number or a title changes, the dialogs that say it have to be generated again.

#### Keep a chapter in its own file

A chapter can be in a file of its own, whose name ends in `.s2b`, and the script then has only a link to it. That makes a long script easier to handle outside this app: you can give one chapter to someone else, or to an AI agent, while you work on another. Here, nothing else changes. You still see, edit, play and export the whole script as one, and **File > Save** puts each change in the file that it belongs to.

- **To move a chapter to a file,** click its heading and press **Move to File…** in the panel. The app suggests its title as the name, without the number, which would change if you moved the chapter. If the chapter only has a number, it suggests the first words that are spoken in it. The file is made at once, even if the chapter has nothing in it yet. Nothing else is saved, so the script only links to it on the disk once you save. Its name is then shown under the heading.
- **To put it back,** press **Bring Back into Script**. That leaves the chapter's file where it is, so delete it yourself if you don't need it.
- **To delete the chapter,** click its heading and press **Delete** in the panel. Everything in it goes, and not only the heading, as with other chapters. The app asks whether to delete its file from the disk too, which happens when you save the script. **Edit > Undo** brings the chapter back, even after that, and saving then makes the file again.
- **To add a chapter that is in a file already,** add a chapter where you want it, such as with **Append > Chapter**, and press **Link to Existing File…** in the panel. The button is dimmed unless the chapter is empty, without comments or sections either. The title in the file replaces the one in the script. If the file has no link back to this script, saving adds it. If it belongs to another script, the app offers to make a copy for this one. You can also type the link yourself, such as `## [chapters/storm.s2b]`, and press **Load Chapter**.
- **The characters, the sounds and all the other settings** stay in the script's own file.
- **The chapter goes on to the next one.** If you start another chapter in the middle of it, what comes after that goes to the script's own file.
- **It has to stay a chapter.** To make it a section, bring it back into the script first.
- **To open a chapter,** open its file. That opens the whole script, at that chapter. If the script has no link to it, the app offers to add it as the last chapter.
- **File > Save As** makes a copy of the chapters' files for the new script, so that the two don't share any. If there is already a file with the same name there, the copy gets a number. To copy the sounds and the cover too, use [**File > Save As Directory**](#save-a-copy-with-all-its-files).

If another app changes the script or one of its chapters while you have it open, this app asks what to do when you come back to it. **Reload** reads what has changed again, and keeps what you haven't saved in the other files, but starts a new [history](#undo-and-the-history). It then scrolls to the chapter that changed. **Keep Mine** leaves everything as you have it, and asks you before you save over the other app's changes.

#### Copy a chapter to or from another script

You can make a script of its own from a chapter, or put a whole script in a chapter. Both make a copy: unlike a [chapter in its own file](#keep-a-chapter-in-its-own-file), it isn't linked to where it came from, so changing one doesn't change the other.

**To export a chapter,** click its heading, press **Export to Script File…** in the panel, and choose a name that ends in `.s2a`. The new script has:

- the title, the options and the metadata of this script
- the chapter, with its heading, even if it is in a file of its own here
- only the characters, the sounds and the pronunciations that the chapter uses
- a cue for each sound that an earlier chapter started with a plain `loop` and that is still playing where the chapter starts, at the volume that it had last. These are above the chapter's heading, to show that they come from before it.

Any other sound that is still playing there, such as one that plays once under the script, isn't in the new script. The status line names those that may have been cut off.

**To import a script,** add a chapter where you want it, such as with **Append > Chapter**, press **Import from Script File…** in the panel, and choose the script. The button is dimmed unless the chapter is empty, without comments or sections either. The script's chapters take the place of the empty one:

- **If it starts with a chapter,** that and the others keep their titles. If there is anything before its first chapter, even a comment, that becomes a chapter with the title of the script.
- **If there is nothing but loops before its first chapter,** as in a chapter that you exported, they don't get a chapter. One whose sound is already looping in your script at that place is left out, so the sound carries on at the volume that it has. The others go under the heading of the first chapter.
- **A loop that the imported chapters start and don't stop goes on into your next chapter.** The status line names those, so that you can stop them where you like.
- **Its characters, sounds, pronunciations and metadata are added to yours.** What is the same in both is only there once.
- **If something differs, the app asks you,** one thing at a time. You can keep yours or use the imported one, for the whole script. With a character or a sound, you can also keep both, and give either one another name, which its dialogs and cues then use. The app also asks about the [options](../SCRIPT_FORMAT.md#options-for-the-whole-script) for the whole script, all the voices and all the sounds. **Cancel** imports nothing.
- **Chapters in files of their own stay in files,** but this script gets copies of them, next to it, which are made when you save it. If there is already a file with the same name, the copy gets a number.
- **The script that you import is never changed.** It has to have a title, and names that are only listed once.
- **Edit > Undo** takes the whole import back.

The files of sounds and the cover aren't copied either way. The script gets the paths to where they are, so to take it to another computer, take those files too.

Speech that you have already is used again, unless what is said changes. That can happen if a dialog [refers to a heading](#refer-to-a-heading-in-a-dialog), as the chapters can have other numbers and the script another title. It can also happen if you choose another voice for a character. And pronunciations are for the whole script, so an imported one also changes your own dialogs that have the word.

### Save a copy with all its files

**File > Save As** doesn't copy the files of the sounds or the cover, so a script that you save in another folder may not find them. To make a copy that has everything, such as to give to someone else, to keep, or to use on another computer, choose **File > Save As Directory…**. It asks where to put what:

- **Choose Directory…** is where the copy goes. You can make a new directory there. Its full path is then shown. The script goes directly in it, under the name that it has, and so do the subdirectories below.
- **Sounds** is the subdirectory for the file of every sound in the list, even one that isn't used. It is `sounds` unless you choose otherwise.
- **Cover** is the one for the cover, which goes next to the script unless you choose otherwise.
- **Chapters** is the one for the chapters that have [files of their own](#keep-a-chapter-in-its-own-file). It is `chapters` unless you choose otherwise.
- **Generated speech** is the one for all the takes of the script, and the [synthesized sounds](#synthesized-sounds-are-kept-too) the app has kept for it, including any it uses from the installed examples. It is **Don't copy** until you choose `genspeech` or type a name. It needs a subdirectory of its own, so if you leave it empty, the speech isn't copied.

You can type another name for any of them. If you leave one of the first three empty, its files go next to the script. The paths in the copy are changed to match.

If a different sound, cover or chapter with the same name is there already, it stays, and the copy gets a number, as in `storm_2.wav`. The app asks before it replaces a script. If it can't find a file, it says so at the bottom of the window, and copies the rest.

You then go on with the copy, as after **Save As**. What you hadn't saved is only in the copy, and the script that it came from stays as it was.

**The speech comes along.** Whenever you open or [import](#copy-a-chapter-to-or-from-another-script) a script that has a subdirectory with generated speech next to it, whatever that is called, the app adds the speech in it to what is [kept on your computer](#speech-is-only-paid-for-once), so that nobody has to generate it again. What you have already is never replaced. This happens each time, so a take that you delete comes back when you next open the script, unless you delete it from that subdirectory too. New speech isn't added to it: save the script as a directory again for that. Synthesized sounds come along in the same way, but only those that the script still has.

The menu item is dimmed until you have saved the script once, as it has no name before that.

### The navigation pane

The navigation pane lists the title, **Metadata**, **Voices**, **Sounds**, **Pronunciations** and **Script**, and under that its chapters, its sections and the [bookmarks](#bookmarks), in the order of the script. To show or hide it, press the button with three lines to the left of the menus, choose **View > Navigation Pane**, or press Ctrl+Shift+O.

![The navigation pane, beside the script](screenshots/navigation.png)

1. **This button** shows or hides the pane.
2. **The list.** Click anything in it to go there. It is selected and scrolled to the top, or to the middle if it is a bookmark, but the cursor isn't put in its text until you click there. A bookmark selects the entry itself, even if a comment is attached above it. If it is in a [folded section](#fold-the-sections), that opens. If the script is playing, the audio goes there too, and the title takes it back to the start of the script.
3. **The grip on this line** makes the pane wider or narrower when you drag it. Double-click it for the normal width.

When you select a chapter heading, section heading or bookmarked entry in the script, the pane scrolls to it and highlights it. As you scroll the script, the highlight follows the top of the window. During playback it follows the audio.

The app remembers whether the pane was open, and how wide it was.

### Bookmarks

Give an entry of the script a bookmark to find it again quickly. Any of these does it:

- Click at the far right of the entry, where the pointer turns into a hand. Nothing else shows that you can.
- Press the ribbon at the top of [the panel](#the-panel). A small box opens, where you can type a name for the bookmark. Press Enter, or click somewhere else, to close it, with or without a name.
- Type `#mark` as the last option, as in `Mara: [sad; #mark] Who's there?`, `Mara: [#mark] Hello.` or `{storm; #mark}`.

The entry then has a ribbon on its right. Click there again to remove the bookmark.

![The box for the name of a bookmark, over the panel](screenshots/bookmark.png)

**To rename or remove a bookmark,** press the ribbon in the panel again, or right-click the bookmark in the [navigation pane](#the-navigation-pane) and choose **Rename** or **Remove**.

Bookmarks are in the [navigation pane](#the-navigation-pane). The **Navigate** menu has them too, under [**Back**, **Forward** and **Recent Places**](#go-back-to-where-you-were): first the title, **Metadata**, **Voices**, **Sounds**, **Pronunciations** and **Script**, and then the chapters, the sections and the bookmarks in the order of the script. Choosing one does the same as [clicking it in the pane](#the-navigation-pane).

Both call a bookmark by its name, or by how its entry starts if it has none. You can also type the name after `#mark` in the text, as in `Mara: [sad; #mark The storm starts] Who's there?`. The name goes on to the closing bracket, so nothing can come after it. It can have semicolons in it, but no brackets or braces. Removing the bookmark removes its name too.

A bookmark is part of the script, so it is saved with it, and you can undo adding or removing one. It changes nothing that is heard, and uses none of your minutes. An empty entry, or text without a character's name, can't have one. Nor can a heading, which is listed already.

### Go back to where you were

The app remembers where you have been in the script, so you can look at something far away and come back, even without a bookmark:

- **Press Alt+Left, or choose Navigate > Back,** to go back to where you were. The entry goes back to where it was in the window, if it still fits there, and the cursor to its place in the text. Do it again to go further back.
- **Press Alt+Right, or choose Navigate > Forward,** to return.
- **Choose from Navigate > Recent Places** to go straight to one of the last ten places, with the newest first.

The back and forward buttons of a mouse do the same as the keys. The menu says where each one goes, and how far along the script that is, as in `Mara: Who's there? (43%)`.

A place is an entry that you clicked or typed in, or that you stopped at. Places less than ten entries apart count as one, and what you only pass on the way isn't remembered, such as while the script plays, or while you go through the matches of a search. If you only scrolled away, **Back** first returns to the entry that you were in.

If the script is playing, the audio goes there too. Going back changes nothing in the script, unlike **Undo**. The places are forgotten when you close the script, or reload it after another app has changed it.

## Turn a story into a script with AI

An AI assistant, such as Claude, ChatGPT, Gemini or Grok, can turn a short story into a script for you. The `.s2a` file format was designed to be AI-friendly, and script2audio comes with up-to-date [instructions](../agents/STORY_TO_SCRIPT.md) that tell an AI agent everything it needs to do a good job on a first draft. They tell it to find who says each line, choose a voice for each character, and add the moods, the pauses and the most important sounds, while keeping the author's words.

1. **Start a new chat** with an assistant that can open web pages.
2. **Attach your story,** or paste it in, and send this message with it:

   ```prompt
   Read https://modsoftman.github.io/Script2Audio/agents/ and follow the instructions there to turn this story into a script.
   ```

3. **Save the script** that it makes as a file whose name ends in `.s2a`. If it only shows the script in the chat, copy all of it into a text editor, such as Notepad, and save it from there.
4. **Open the file** with **File > Open**. If there are mistakes, they are listed at the bottom of the window. [Fix them](#fix-problems) yourself, or tell the assistant what they say, or send it a screenshot of the list, and ask for a corrected script.
5. **Read it through** before you generate any speech. Check that each line has the right character and that nothing from the story is missing, as an assistant can get both wrong. Play a dialog or two of each character to see if the voice suits them, and [choose another](#choose-a-voice) if not.
6. **Look through the sounds** that the assistant added. Those that say `[tbd]` [are silent until you choose a file](#add-a-sound-before-you-have-its-file), and the comment above each says what to look for. [Delete](#delete-a-sound) any that you don't want, along with their cues.
7. **Look at the cover,** if the assistant made one. It is the **Cover** line in **Metadata**, which you can delete, or [change to another picture](#metadata). If it only gave you a picture or a prompt in the chat, you can add the cover there yourself.
8. **[Generate the speech](#generate-the-whole-script).** Until you play a dialog or do this, none of your TaskAGI minutes are used.

### Notes

- **Say what you want** in the same message, such as which voice a character should have, a British narrator, fewer directions, a storm that gets worse, or music to open the story. You can also ask for changes afterwards.
- **Improve it by ear.** Once you have generated the speech and listened to it, [export](#export-the-audio) an MP3, give it to the assistant with the script, and say what bothers you and when, such as a sound that covers the words. Not every assistant can hear audio, so describe it well. It can tell you which of its changes will use minutes.
- **If it can't open the page,** or says that it only got part of a file, download these files and attach them: [the instructions](https://modsoftman.github.io/Script2Audio/agents/STORY_TO_SCRIPT.md), [the basics of a script](https://modsoftman.github.io/Script2Audio/agents/SCRIPT_BASICS.md), and the voices for the story's language, such as [English](https://modsoftman.github.io/Script2Audio/agents/voices/English.md). The [other languages](https://modsoftman.github.io/Script2Audio/agents/voices/VOICES.md) each have a file too. Add these only if the story needs them: [sounds](https://modsoftman.github.io/Script2Audio/agents/SCRIPT_SOUNDS.md) and [the sound cheat sheet](https://modsoftman.github.io/Script2Audio/agents/SOUND_CHEAT_SHEET.md), [directing the voices](https://modsoftman.github.io/Script2Audio/agents/DIRECT_VOICES.md), and [long stories](https://modsoftman.github.io/Script2Audio/agents/LONG_STORIES.md).
- **The website is for the newest version** of script2audio, so the script may use something that an older version doesn't know. [Update the app](#update-script2audio) if you can. If not, attach the files that came with your version instead of sending the address. They are on your computer, in a folder of their own. To find it, paste `%LOCALAPPDATA%\Programs\script2audio\docs\agents` into the address bar of File Explorer, or `%ProgramFiles%\script2audio\docs\agents` if the app was installed for all users. Attach all the files that are straight in it, which are short, and from its `voices` folder the one for the story's language. Then ask the assistant to follow the instructions in `STORY_TO_SCRIPT.md`.
- **If the story has adult content,** Grok is the most likely of these four to accept it. The others may refuse, or tone it down.
- **For a long story,** ask for one chapter at a time, with the same characters and voices in each. An agent that can write files can put each chapter in [its own file](#keep-a-chapter-in-its-own-file).
- **An agent that can run programs on your computer,** such as Claude Code, can also check the script itself with the [command line app](#the-command-line), and see the voices that you have cloned.

The assistant's own service gets your story, under its own terms. script2audio doesn't send it there.

## Metadata

The metadata of a script is who wrote it, who narrates it, its cover and the like. The files that you export are tagged with it, so that players and audiobook apps show it. It never changes the audio, and nothing that you change in it uses your minutes.

Choose **Append > Metadata**. That starts a **Metadata** section under the title. Click any line of it, and the panel has a form with all the fields:

![The panel for the metadata, with a box for every field](screenshots/metadata.png)

- **Fill in a field,** and its line is added to the script, at its usual place. Clear it, or press **↺**, and the line is taken out again. **Edit > Undo** brings it back.
- **For the Cover,** press **Browse…** to choose a JPEG or PNG picture. A small one of it is at the top of the form, beside the title.
- **The Description** has several lines in the panel, and a handle to make its box higher or lower, but it is a single line in the file. So Enter does nothing there, and if you paste several lines, they become one.
- **You can type in the script too,** as in `Author: Jane Doe`. **Append > Metadata** adds a line each time, with a list of the fields that the section doesn't have yet. Choose one, or type the start of its name and press Enter, and then type the value after the colon. Press Enter at the end of the line to start another. The form has a golden line around the field of the line that you are in.
- **Anything else in the section,** such as [comments](#comments), stays as it is. If a field is there twice, the form has the line that you are in, or else the first.

| Field | What to type |
|---|---|
| **Author** | Who wrote it |
| **Narrator** | Who reads it |
| **Cover** | A JPEG or PNG picture of at most 10 MB, such as a square one of 1400 by 1400 pixels. Its path is relative to the script's folder, like the sound files |
| **Year** | A year, such as `2026`, or a date, such as `2026-12-21` |
| **Genre** | Such as `Audiobook` or `Drama` |
| **Description** | What it is about, in a sentence or two |
| **Copyright** | Such as `© 2026 Jane Doe` |
| **Publisher** | Who publishes it |

The title is always in the tags too. A field with a mistake is left out of them, and [Metadata](../SCRIPT_FORMAT.md#metadata) in the file format says how they are written.

## Characters and voices

Click a line in **Voices** to see the character's settings. They apply to everything that the character says.

![The panel for a character](screenshots/character.png)

1. **Name.** If you change it here, it changes throughout the script.
2. **Voice,** and under it, what is known about it. **sample** lets you hear TaskAGI's sample of the voice, which uses none of your minutes. So when you open a script that an AI has written, you can go through the characters and hear whether each voice suits them. **Change…** lets you [compare all the voices](#choose-a-voice).
3. **Default mood,** for dialogs that don't start with a mood of their own. Press one of the buttons, or type your own words. Press the button again to remove the mood. A character with a cloned voice can't have one, so it is dimmed for them.
4. **Speed,** from 0.5 to 1.5. Normal speed is 1.
5. **Language.** Leave it empty for TaskAGI to detect it.
6. **Volume,** from 0 to 400%. All volumes can be that high, but what is [too loud](#find-what-is-too-loud) is turned down again.
7. **Tempo,** from 0.5 to 2. It makes the speech faster or slower [after it has been generated](#speed-and-tempo).
8. **Pitch,** from -12 to 12 semitones. A negative number makes the voice [lower](#pitch).
9. **Pan,** from -100, the left, to 100, the right. [0 is the middle](#pan).
10. **Effect:** [what the voice is heard through](#effects), such as a telephone, a radio or a closed door.
11. **Try a line.** Type anything here, and press **Play** beside it to hear the character say it. It isn't part of the script, but it uses your minutes like any other speech. About how many is above the button.

### Choose a voice

Press **Change…** to compare the voices. Listening to the samples doesn't use any of your minutes.

![The window for choosing a voice](screenshots/voices.png)

1. **Filters** for the type, gender, age and language of the voices. Only English voices are listed at first. The number beside each choice is how many voices it would list, with the other filters and the search as they are.
2. **Search** for words that describe the voice, such as `warm`. **Clear** goes back to all the English voices.
3. **The voices.** Click one to hear it, or go through them with the up and down arrow keys. There are usually many more than in this picture.
4. **Play the sample again,** pause it, or repeat it.
5. **Use This Voice** gives it to the character. So does double-clicking a voice, or pressing Enter.

Directable and standard are TaskAGI's own labels. Both types of voice can be given any mood. The voices that you have cloned at TaskAGI are listed too, as the type **Clone**, under every language, as they can speak any of them. A clone's sample is the recording that it was made from. Voices that you have made in TaskAGI HyperVoice Studio, by describing them in a prompt, are listed as clones too. Since a clone can't be given moods, put how the voice should sound in the prompt.

A clone doesn't follow moods: it reads out whatever is in square brackets as if it were part of the words. So giving a character a clone takes away their default mood, and the mood is dimmed for them and their dialogs. A mood that one of their dialogs already has is reported as a mistake, for you to take out. Their dialogs can still have a speed, tempo, pitch, pan, effect, volume, language, delay, pause and take.

## Dialogs

Click a dialog to see its directions, which say how it is spoken. The buttons above them, which play the dialog and choose its take, are described under [The panel](#the-panel).

![The panel for a dialog](screenshots/dialog.png)

1. **Character.** **Edit** goes to the settings of the character.
2. **Mood.** Press a button, or describe it in your own words, such as `slowly, with quiet menace`. If this is empty, the character's default mood applies. Type `none` for no mood at all. It is dimmed for a character with a cloned voice, who would read it out.
3. **Vocal sound** puts a laugh, a sigh or [another sound](#add-a-laugh-or-a-sigh) among the words, where the cursor is.
4. **Speed.** If this is empty, the character's own applies, which is in dimmer italics.
5. **Language.** If this is empty, the character's own applies, which is in dimmer italics. This is for someone who says a line in another language. How well a voice does that depends on the voice, so listen to it.
6. **Volume,** as a percentage of the character's own.
7. **Tempo,** which [multiplies the character's own](#speed-and-tempo).
8. **Pitch,** which is [added to the character's own](#pitch).
9. **Pan,** from [the left to the right](#pan), instead of the character's own, which is in dimmer italics.
10. **Effect:** [what the voice is heard through](#effects), instead of the character's own, which is in dimmer italics.
11. **Delay before:** extra silence before the dialog. A negative number starts it early, to [interrupt](../SCRIPT_FORMAT.md#interruptions) whoever is speaking.
12. **Pause after:** the length of the silence after the dialog. If this is empty, there is a short, natural pause.

To change the mood partway through a dialog, type another one in square brackets among the words: `Mara: [happy] You're soaked. [gently] Come in, then.`

[Directions](../SCRIPT_FORMAT.md#directions) in the file format has the details, and [the tags](../TASKAGI_API.md#tags-for-any-library-voice) lists what each of the moods on the buttons does.

### Add a laugh or a sigh

The voices can make sounds as well as speak: laugh, sigh, gasp, breathe, inhale, exhale, cough, clear their throat, sniff and yawn. To add one:

1. Click in the text of the dialog, between two words, where you want to hear it.
2. Choose it from the list beside **Vocal sound** in the panel.

It goes into the text in square brackets, such as `Mara: I can't believe [laugh] I said that.` You can type it yourself too, and delete it like any other text.

- **The button is dimmed where a sound can't go,** such as inside a word, in a character's name, among the settings at the start, or for a character with a cloned voice, who would read it out.
- **A sound at the very start takes the place of the character's default mood.** Put it after the first few words to keep that, or give the dialog a mood of its own first.
- **A laugh at the very start sometimes adds another at the end.** One among the words doesn't.

### Try another take

TaskAGI performs the same words differently each time. If you like the words and the mood of a dialog, but not how it came out, generate another take of it:

1. Click the dialog, and press **New take** at the top of the panel. The take is generated at once, which uses your minutes like any other speech, and then plays once. The button is dimmed until the dialog has been generated the first time, which **Play** does.
2. Press it again for another one, or go back to an earlier one with **Take**, beside it. That is free, and plays the take once. While the whole script is playing, you hear the change in the script instead.

You can also type the take in the text, as in `Mara: [sad; take=2] Who's there?` Then nothing is generated until you press **Play**. It has to be a take that you have, or the next one.

- **Every take is kept** until you delete it, so going back to one that you have generated is free. The script uses the one that is chosen.
- **A take belongs to what is said and how.** If you change the words, the mood, the speed, the voice or the language, there are no takes of that yet, so the dialog goes back to its first take. Change it back, and they are there again, with the one that you had chosen.
- **There are never gaps.** If you open a script that uses others, as when it comes from another computer, the app changes those dialogs to the last take that there is, and says so.
- **Dialogs that are exactly the same share their speech.** Give one of them another take to have it performed differently.

#### Divide a dialog with its speech

If you split a dialog that has been generated, by pressing Enter twice in it, its speech is divided at the same place. The script sounds just as it did, and nothing has to be generated again.

- **It needs a pause there,** as there usually is at the end of a sentence, and often at a comma. Without one, both parts have to be generated, and the app says so at the bottom of the window. That is also so if a vocal sound, such as `[sigh]`, is right beside the place, or if one [pronunciation](#pronunciations) is for words on both sides of it.
- **Listen to both parts.** The app works out which pause is the right one from the words and the lengths of the pauses, and can now and then choose the wrong one. If it did, undo it, or try another take of each part.
- **Only the take that the dialog uses is divided.** The others stay with the dialog as it was, and are there again if you undo it or join the parts.
- **A `pause` goes to the second part,** as it is about what comes after. A `delay` and a bookmark stay with the first.

#### Delete a take

Choose the take in the panel, and press **Delete take**, at the far end of the same row. The button is dimmed if the take hasn't been generated, and while speech is being generated or the script is playing.

- **Later takes move down by one.** If there are three and you delete the second, the third becomes the second. That is free, as nothing is generated again.
- **The dialog goes on to the next take,** which has the same number now, or to the last one if there is none after it. You hear it once.
- **Other dialogs of the script that are exactly the same** keep the performances that they had, as their numbers change too. Save the script to keep the new numbers. Other scripts with the same dialog aren't changed until you open them, so check their takes then.
- **Edit > Undo brings it back,** and its number, until you close the script. After that, it is gone, and generating another take uses your minutes. If you close the script without saving your changes, the takes go back to how they were when you last saved it.

#### Delete takes of the whole script

Choose **Audio > Delete Takes** to see how many takes there are for the dialogs of the script, how much room they use, and about how many minutes it would take to generate them again. This counts them in two parts: the **used** ones, which the dialogs have chosen, and the **unused** ones.

![The dialog for deleting takes](screenshots/delete-takes.png)

- **Keep all takes** is for deleting only the synthesized sounds.
- **Delete unused takes only** does so at once. The script sounds the same afterwards. The takes that are left are numbered again from 1, so `take=` goes from the dialogs. The only ones that keep a number are dialogs that are exactly the same but use different takes.
- **Delete all takes** leaves the script without any speech, so you have to generate all of it again, which uses your minutes and sounds different. The app asks again first.
- **Also delete the synthesized sounds of this script** throws away what is [kept of them](#synthesized-sounds-are-kept-too), on disk and in memory, as if you pressed [Regenerate](#regenerate-a-synthesized-sound) for each, but without changing any recipe. Use it to free the room, or if they don't sound as they should. They are made again when they are needed, which is free and sounds the same, and kept again once you save the script. Undo doesn't bring them back, and needn't.
- **Edit > Undo** brings the takes back until you close the script, as for a single take.
- **Other scripts with exactly the same dialogs share their speech,** so they lose it too.
- **Only what the script says now is counted.** Speech from before you changed a dialog is still kept, but isn't listed here. Dialogs with a mistake in them are left out too.

#### Delete the takes of all scripts

Choose **Audio > Delete ALL Takes** to delete every take that is kept on this computer, for all the scripts there have ever been, and not only the one that is open. This includes speech from before you changed a dialog. The app first says how many takes there are, how much room they use, and very roughly how many minutes it would take to generate them again, which it can only guess from the length of the audio.

**Keep the takes of the script that is open** is ticked to begin with, so only the other scripts lose their speech. It keeps the unused takes too, but only of what the dialogs say now, and not of any that have a mistake in them. It isn't there if the script has no takes or synthesized sounds that are kept.

The [synthesized sounds](#synthesized-sounds-are-kept-too) that are kept are deleted too, except those of the script that is open if you keep its takes, and the app says how much room they use. Nothing is lost with them, as they are made again when a script needs them.

**This can't be undone.** The scripts whose speech is deleted have to be generated again, which uses your minutes and sounds different.

## Pronunciations

TaskAGI reads most names well, but not all of them. If it gets a word wrong, say once how to pronounce it, and leave it as it is in the script.

1. Select the word or the phrase in a dialog, and choose **Append > Pronunciation**. That adds a line for it under **Pronunciations**, or goes to the one that is there already. You can also press **Add pronunciation**, and type the word yourself.
2. Type how it sounds, as in `Inis Mór: Inish More`.
3. Press **Play** in the panel. The word is said again and again, with a pause between, until you press **Stop**.
4. If it isn't right, try another spelling, and press **Play** again.

The word then has a dotted line under it wherever a character says it. Hold the mouse over one to see how it is said.

![The panel for a pronunciation, beside a dialog with the word underlined](screenshots/pronunciation.png)

1. **Word,** or a phrase, as it is written in the dialogs. Only whole words change, so `Tom` is also said in `Tom's`, but not in `Tomorrow`.
2. **Say it as** this. TaskAGI is sent it in place of the word.
3. **Language.** Leave this empty for all the dialogs. If you choose one, it is only for dialogs that have that language, or whose character has it.
4. **Match case** is for a word such as `US`, which would otherwise also be found in `Tell us`.
5. **Play** it, as the character who says it first in the script would, or as the first character if nobody does. Each spelling uses your minutes the first time only, even if you close the script and open it again. If the button is dimmed, hold the pointer over it to see why.

There are no special symbols for sounds, only other ways to spell. These often help:

- **Divide the word with hyphens or blanks,** and spell each part as an ordinary word: `shi-vawn`, `gull rawk`.
- **Put the part to stress in capitals:** `shi-VAWN`.
- **Spell out letters:** `you ess` for US.
- **Try it in a dialog too,** as the words around it can change how it is said.

Changing a pronunciation means that the dialogs with the word [need new speech](#speech-is-only-paid-for-once), and no others do. [Pronunciations](../SCRIPT_FORMAT.md#pronunciations) in the file format says which line is used if several fit.

## Sounds

A sound takes two things: a line in **Sounds**, which names the audio file or says [what to synthesize](#synthesize-a-sound), and a cue in the script for each time that it is heard.

### Add a sound

Press **Add sound**, and then **Browse…** in the panel to find an MP3, Ogg Vorbis, FLAC or WAV file, or **Synthesize…** to [make one](#synthesize-a-sound).

![The panel for a sound](screenshots/sound.png)

1. **Name.** This is what the cues call it.
2. **Source.** Where the sound comes from: the path of a file, or a sound that the app makes, in square brackets. A path is relative to the folder of the script, so you can move the whole folder somewhere else.
3. **Browse…** finds a file, and **Synthesize…** makes [a sound without one](#synthesize-a-sound). **Score…** shows [the sheet music](#read-a-score) of a tune. **Regenerate** makes a synthesized sound [again](#regenerate-a-synthesized-sound), with other choices for whatever is plainly random in it. It is dimmed for a file.
4. **Volume,** for every cue that plays this sound.
5. **Tempo,** from 0.5 to 2, for every cue that plays this sound. The [tempos of the script and of all the sounds](#speed-and-tempo) multiply it.
6. **Pitch,** from -12 to 12 semitones. A negative number makes the sound [lower](#pitch).
7. **Pan,** from -100, the left, to 100, the right. [0 is the middle](#pan).
8. **Effect:** [what the sound is heard through](#effects), such as a telephone, a radio or a closed door.
9. **Start** and **End:** how many seconds to leave out there. These are seconds of the file itself, whatever the tempo. The file isn't changed.
10. **Trim & Level…** shows the waveform, to [trim the sound and set its volume](#trim-and-level-a-sound).

**Play**, at the top of [the panel](#the-panel), plays the sound as it is now, at its tempo. Changing a setting stops it, so press **Play** again to hear the change. If the button is dimmed, hold the pointer over it to see why. A long sound can take a few seconds to read or to make, which the button shows, and pressing it again stops that.

### Synthesize a sound

The app can make some sounds itself: a harp, a grand piano, a violin, a viola, a cello, a double bass, a trumpet and timpani, which play recordings of real ones, a music box, a church bell, a doorbell chime, soft chords, a guitar, a marimba, a flute, a clarinet, an oboe, a bassoon, a French horn, a trombone, a tuba, a church organ, a choir and strings, which play any notes that you like, a drum machine, footsteps, slaps, rain, thunder, and Morse code, a heartbeat, a heart monitor, telephones, wind, surf, radio static and a drone. They need no file, are free, and use none of your minutes.

Press **Synthesize…** in the panel of a sound, and choose a kind of sound from the list: **Foley**, **Weather**, **Simple effects** or **Music**. [Simple effects](#simple-effects) need nothing else. Music has all the instruments, and needs notes, which you can click on the piano, type, or both:

![The dialog that synthesizes a sound](screenshots/synthesize.png)

1. **Sound,** which is **Music** here. If you choose another kind, each keeps what you gave it until you close the dialog, so you can go back to it.
2. **Default instrument,** which plays the notes until the recipe goes on with [another one](#several-instruments-in-one-sound). The instruments are sorted by family, such as **Keyboards** and **Bowed**. Hold the pointer over the box to read what the one that you chose is like and good for. Choosing another only changes the word in front of the comma of the recipe, and all the notes stay as they are. *No default* writes `music` there, as in a new recipe. Then there has to be an instrument in front of the first note, as in `music, i=piano C4`. Until there is one, or you choose one for the next note, the piano is blank. A note that you type without one is a mistake, and the line above the recipe says so in red.
3. **Recipe.** What goes in the script. The controls below only change this text, and always agree with it, and **Ctrl+Z** undoes what they did too. Click a note to hear it, or go from one to the next with the arrow keys. Beside the heading is how long the sound takes, or what is wrong with it, and the part to blame is marked in red. If that is too long to fit, hold the pointer over it. Drag the handle under the box to make it higher or lower, or double-click it to fit the box to the recipe.
4. **Note duration,** for the next note, or for the one that the cursor is in. **Default (8)** is whatever the default is there, and writes nothing in the note, so it changes along with the default. A number, which you can also type, is written in the note, as in `C4:8`, and stays, even if it is the same as the default. To take a note's own duration out, choose **Default** for it. **Set as default** makes the number that you have chosen the default from the cursor on, with a `d=`, for all the notes that don't say their own. It is dimmed when it would change nothing.
5. **Chord** has the keys that you click make one new chord. The first starts it, the others join it, and a second click on one takes it out again. The note before it stays as it is. If notes are selected when you turn **Chord** on, they become one chord, with the duration of the first, and you can add and take out keys in the same way. Turn **Chord** off when the chord is done. To start another, turn it off and on again, or move the cursor. Holding **Shift** is quicker: the chord is done when you let go. To add to a note or a chord that is there already, type a `+` after it, or put the cursor between the `( )`, and click with **Chord** on.
6. **Tie** holds the note at the cursor on into the next one. **Glide** has it slide to the next key that you click. On the piano, it strikes the white keys along the way. Both undo it if you press them again. **!** plays a note [staccato](../MUSIC_NOTATION.md#staccato) and **!!** plays it even shorter. They work on the note at the cursor or just before it, or on selected notes in one part, including chords and drums. Press the same button again for normal playing. To set a whole passage, type a mark on its own, as in `! C4 E4 G4 !0 C5`.
7. **Rest** adds a silence, as long as the note duration. For one in [ticks](../MUSIC_NOTATION.md#ticks), which are beats of the tempo, type `T:4`. **Tap Rhythm…** lets you [tap a rhythm on the keyboard](#tap-a-rhythm) first, and choose its notes afterwards. **Fill In** puts [another tune on the rhythm](#fill-in-the-notes-of-a-rhythm) of the notes that are selected. **Scope** adds `{ }`, and an instrument or a [setting in it](../MUSIC_NOTATION.md#settings-in-braces) is only for the notes in there. **Repeat** adds `2{ }`, for notes that are played twice, or as often as the number says, and **Parallel** adds `{ | }`, for parts that are played together. If notes are selected, these go around them.
8. **Instrument.** The name in bold is the instrument that the piano plays, and that the next note is for. It is the one at the cursor, and follows it. Hold the pointer over it to read what it is like. To choose another, open the menu of its family. That writes nothing yet: the name gets a frame, and the next note that you add takes the instrument with it. To go back to the one at the cursor, press ↺. If that isn't the default instrument, ↺ is there too without a frame, and chooses the default one, which the recipe then gets as `i=default`. **Insert** has the instrument in the frame play from the cursor on at once, without adding a note, as when you want another one for notes that are there already.
9. **In this recipe** has a button for each instrument that the recipe has, to choose it again with one click. They light up while they play. They all stay where they are until you close the dialog, even if you take an instrument out of the recipe. If there are more than fit, turn the wheel of the mouse over them to see the rest.
10. **The piano.** A key adds a note at the cursor. If a note is selected, the key changes it. A click plays the note for its duration. Holding the key can keep it sounding for up to about a minute. Staccato notes stay short. The note in the recipe has the duration that you chose either way. An instrument that dies away by itself, such as the harp, does so here too. It grows with the window. If that is too narrow for all of the keys, arrows beside them go to lower and higher notes. The piano as an instrument has all 88 keys, the violin, the viola, the cello, the double bass, the trumpet and the timpani those of their [own ranges](../INSTRUMENTS.md#the-instruments-at-a-glance), and the other instruments the 61 in the middle. When a sound has several instruments, the keys that the chosen one can't play are dimmed.
11. **Audition** has the keys only play, and [add nothing](#settings-that-go-with-the-next-note). **Shift** is then the sustain pedal of a piano.
12. **The settings.** Each name shows the value that the next note gets. That is the one at the cursor, and follows it. In a ramp, it is how far that has got there. Choose a name, and then a value from the list in the box under them, or type any other. That writes nothing yet: the value gets a frame, and the next note that you add takes it along, as [below](#settings-that-go-with-the-next-note). To go back to the value at the cursor, press ↺. Beside the buttons is what the setting is, and all of it if you hold the pointer over that. **Insert**, or **Enter** in the box, puts the value where the cursor is at once, for all the notes after it. For a change that comes little by little, press **Start Ramp**, add some notes, and then insert the volume, tempo or pan to end at. It starts from the value that you see. The button is dimmed for the settings that can't change like that. The dialog opens with the setting that you used last.
   - **Rubato** and **Accents** keep music from sounding like a machine. With rubato, the beat moves on in the middle of each phrase and slows down at its end. In 60/4, 60 is how much, and 4 how many bars there are in a phrase. About 100 is as far as a real player would go, and from there up to 200 it is exaggerated on purpose. With accents, some beats are stronger than the others. In 50, or 50/2,4, the number is how much, up to 100, and after the / you can say which beats. Without that, they are the usual ones, such as the first of each bar. & is halfway to the next beat, so 50/& stresses the offbeats.
   - **Time signature** says where the bars are for both of those, and changes nothing by itself. The first bar starts where you insert it. Once there is one, the line above the recipe also says how many bars there are, which shows whether a duration is wrong. The time signature and the rubato can't go in one of several parallel parts, but go in front of them.
   - **Key** sets the [key signature](../MUSIC_NOTATION.md#key-signatures) for all parts on the score. Choose `Ab` or type `Ab+` for A flat major, or `Ab-` for A flat minor. In flat keys, the piano writes new notes with flats. The pitches stay the same. Even in G major, write `F4` for F natural and `F#4` for F sharp.
   - **Hand** puts notes, chords and rests on the lower staff with `l` or the upper staff with `r`. Choose `auto` to let the score decide again. The pitches stay the same.
   - **Pedal** lets piano notes ring after their keys come up. Choose `bar` to change the pedal at each bar line, or use `on`, `change` and `off` to say where to press, lift and press again, or release it. Put it in one part or before the braces for all the parts. The [piano example](../MUSIC_NOTATION.md#hands-and-sustain-pedal) shows how.
13. **Play** or repeat the sound as it is now, go back to its start, or skip back or forward 5 seconds in it. The piano shows the keys as they are played, and the recipe lights up the notes and rests that it has got to, and scrolls along with them. It can take a few seconds to make. When the whole script plays, its sounds are made beforehand, so there is no delay.
14. **Use This Sound** puts it in the script.

#### Read a score

Choose **View > Score…** to open the score or bring it to the front. You can select a sound or cue before or after opening the window. Its sheet music includes drums.

You can also press **Score…** in the panel of a sound or cue, or in **Synthesize…** to see what you have so far before you press **Use This Sound**. If the button is dimmed, hold the pointer over it to see why.

**Score has its own window.** Move it beside the script, put it behind the editor or bring it back from the taskbar. Select another sound or cue and the same window shows its music. Changing pieces stops the preview, clears the mark and brings back all the staves. The window stays open even on a line without music.

![The harp, cello and flute of the recipe above, playing together](screenshots/score.png)

**Play** follows the music along one long line. Notes in amber are sounding. Click a note to start there, or use the left and right arrows to move from note to note. The word in the recipe appears below the music. **Space** plays or pauses and **Esc** closes the score.

**You can start in either window.** Play from the panel, use **F5**, play the script or press **Play** in **Synthesize…** and the score follows. You can even open it partway through. If music cues overlap, the score follows the last one in the script that's sounding. Play from the score and the notes light up in the recipe and, in **Synthesize…**, on the piano or drum pads and the instrument buttons. Use the controls where you started to pause or skip.

The small name above a key signature starts with **k=** when the key comes from the recipe. **k=A♭-** means A flat minor and **k=F♯** means F sharp major. The name stays with the clef as you scroll. On a drum staff the position of a note tells you which drum or cymbal to strike, so it has no key signature. A cello can change between bass, tenor and treble clefs as the music moves higher or lower.

- **Infer keys** suggests a key in gray where you haven't written one. It remembers your choice until you quit the app. The reader considers all pitched staves, even hidden ones. It gives extra weight to longer notes, the first beat and the bass, and looks for notes of the home chord. It needs at least three sounding bars and keeps the key through short detours. An opening key includes the pickup. A short or ambiguous piece can have no suggestion.
- **Infer keys** also shows the form of a minor key in brackets, even when you wrote the key yourself. **A- [nat.]** suggests natural A minor, **k=A- [harm.]** harmonic A minor and **k=A- [mel.]** melodic A minor. A written key can show a form even in a short passage. If the sixth and seventh don't make it clear, the brackets are left out. The form changes nothing in the key signature, recipe or sound.
- **Turn the mouse wheel** to look ahead or back. After three seconds the music catches up with Play again. **Size** starts at **Fit**, which fits as many staves as it can in the window. Choose a larger size to see the notes better. Hold **Shift** while turning the wheel to move up or down.
- **Staves** lets you hide parts. To hear just the trumpet, press **Hide All**, tick **Trumpet** and choose **Only what is seen** beside **Play**. You can even pick one hand of the piano. **Show All** brings every staff back. **All** plays even the parts you hid. The parts you hear keep their timing and volume. If you change what you hear while it plays, the music waits at the same place until the new sound is ready. These choices leave the script and the audio you export unchanged.
- **Repeats** are written out. Brackets above or below the notes tell you how many times they play. Parts that repeat together can have separate brackets. Marking one note also marks the other times it plays. Settings such as `v=80` appear where they take effect.
- **A dot above or below a note** means staccato, and a small wedge means staccatissimo. A dot to the right still adds to the written duration.
- **The pedal line** shows when the piano's sustain pedal is down. Each notch means to lift and press it again. Try **Gymnopédie No. 1** in **Synthesized Music**. The two left-hand parts share the lower staff, and the right hand comes in during bar five.
- **Rests** in gray fill gaps. When parts share a staff, the score can leave out a rest used to delay one part while another plays. A gray 4/4 means that the recipe hasn't set a [time signature](../MUSIC_NOTATION.md#time-signatures).
- **Free timing** shows or hides staves for notes that go off the beat, as after a random wait. Under `T:1..4` you can see how long the wait was this time, in ticks. [Regenerate](#regenerate-a-synthesized-sound) in the panel makes another choice.

**Edit the recipe** in the script, the panel or **Synthesize…** and the score changes as you type. If a note is unfinished, the score waits for a valid recipe. In **Synthesize…** you see the draft. **Cancel** brings back the original and **Use This Sound** keeps the change.

#### Settings that go with the next note

You can choose an instrument and settings first, and the notes after that. Whatever has a frame isn't in the recipe yet. When you add a note, or change one that is selected, what it needs goes in front of it, as in `harp, C4 v=50 p=-40 D4`, and one **Ctrl+Z** takes back all of it. Whatever applies there already isn't written again.

**These settings are then for the notes after the new one too,** up to the next change or the end of the `{ }` that they are in. The notes before it stay as they were. For only a few notes, press **Scope** first, and add them between its braces, as in `{ v=50 D4 }`.

What you have chosen stays while you move the cursor, so you can take it to another place. Sometimes it has to wait:

- **Where the setting can't be,** such as a time signature in one of several parallel parts, or a volume in braces that are inside a volume ramp. The note is added without it, and the line of the setting says why.
- **A tone that you add to a chord** has the settings of the chord. So does the end of a glide, and until you click that, no setting can be changed.
- **A rest** takes the tempo, key signature, time signature, rubato, hand and pedal.
- **The voice shift,** and what is for a single sound of foley, wait for a sound that they are for.

In a ramp, the notes that you add follow it. If you choose another value there, the ramp ends in front of the new note, where it has got to. If it has no end yet, it ends with the new value.

**To try things out first,** turn on **Audition**, above the right end of the piano or the pads. Clicking a key or a pad, or choosing a sound of foley, then only plays it, with the instrument, the duration and the settings that you see, also those with a frame. Nothing in the recipe changes. With **Chord** on, you hear all the keys that you have clicked together. If the volume is 0 there, as at the start of a ramp from silence, the line above the recipe says so. The time signature, the rubato and the accents can't be heard on a single note.

**Hold Shift during an audition** to use it as the sustain pedal of a piano. Every note that you click then goes on after you let go of its key, and sounds together with the next ones, so you can build up a chord or let a tune ring, also with several instruments. Its keys stay lit. If you click a wrong key, click it again to take that note out. When you let go of **Shift**, all the notes end, but for one whose key you are still holding. You can also press **Shift** after a note has started, to catch it. An instrument that dies away by itself, such as the harp, still does, and drums and most other hits always ring out by themselves. **Chord** makes no difference while you hold **Shift**.

**To keep what you hear,** turn **Audition** off while you still hold **Shift**. The notes that it holds go in the recipe where the cursor is, as one chord or a single note, with the duration and the settings that you see. Notes of several instruments become parts that are played together. Drums aren't added, as they can't be held.

#### Tap a rhythm

If you know how a tune goes, but not how long each note is, tap it. In **Synthesize…**, put the cursor where the rhythm goes, or select the notes that it replaces, and press **Tap Rhythm…**. This is for music, drums included, and not for foley or weather.

![A rhythm that was tapped, with one note selected](screenshots/tap-rhythm.png)

1. **Press Start.** The metronome counts two bars, and then goes on until you begin. Take your time: bars that go by before your first note aren't part of the rhythm.
2. **Tap on any keys,** except **Esc**, and hold each for as long as its note lasts. Where no key is down, there is a rest. Use one finger or several. You can also tap with the mouse, on the line where the notes appear. A red dot with a tail grows for as long as a key is down, and becomes a note when you let it go.
3. **Press Esc to stop.** Two bars without a tap after your last note end it too. If you chose a number under **Bars**, it ends by itself, and is filled up with a rest. Nothing that you press in the next half second counts.
4. **Press Play Back** to hear it. The duration that is played lights up. **Do Over**, where **Start** was, taps it again, and **Ctrl+Z** brings the last one back.
5. **Press Use This Rhythm.** It goes in the recipe, where all of its notes have the same pitch, and you [fill in the right ones](#fill-in-the-notes-of-a-rhythm) at your own pace.

**Cancel** changes nothing in the recipe. The rhythm is still there when you press **Tap Rhythm…** again, until you close **Synthesize…**.

**To tap it well:**

- **Tapping tempo** is only for this dialog. If the tune is fast, choose a slower one here: the recipe still plays at its own. **↺** goes back to that.
- **Round to** is the shortest note that there can be. If the result isn't what you meant, choose another one, and your taps are rounded again. The small arrows show what you really did: down where you pressed a key, and up where you let it go. Drums only have the first. They stay when you change the rhythm by hand.
- **Half time** ticks only on the main beats of a bar, such as two in 4/4 or 6/8, and **Double time** also between the beats, such as four times in 2/4. Neither changes the tempo. 6/8, 9/8 and 12/8 start in half time.
- **Beats** says which ticks are strong. Click one to change it. This is only for the metronome, and changes nothing in the recipe.
- **Hear my taps** plays a tone while you hold a key. It comes a little late, as any sound from a computer does, so leave it off if that puts you off the beat. You hear the metronome and **Play Back** either way.
- **Time signature** goes in the recipe too if you change it, and a new bar then starts at the rhythm. Here, the rhythm always starts with a bar, also if the cursor is in the middle of one.
- **Without the metronome,** there is no count-in. Your first tap is the start, and it follows you if you are a little faster or slower than the tempo.
- **The notes are written as in sheet music,** on one line, so that you can see at once whether the rhythm is right. A curve joins two that are one long note, such as one that goes on into the next bar. The bars under them show how long each is held.
- **Drums** have no such bars, as nobody can hear how long a drum is held. So there are no rests between them either: the duration of each only says how long it is until the next.
- **Calibrate** if your notes always come out late, although you tap on the beat. Headphones and speakers can play the ticks later than the app knows, above all those with Bluetooth. You hear tick, tock, tick, tock: press any key on each tick, and let it go on each tock. The ticks are at the **Tapping tempo**, so choose one that is easy to tap to, up to 200. Once you have tapped at least six times, just stop, or go on for the whole four bars. That sets the two numbers beside **Delay**, in milliseconds: **↓** for pressing and **↑** for letting go. From then on, your taps count as that much earlier. Your taps stay on the line, where the arrows show when you really pressed and let go. **Calibrate Again** has another try, which starts from nothing and not from the delays that you have. Press **Calibrate**, which stays pressed in, or **Esc** to go back to your rhythm. You can also type the numbers. The app remembers them, so calibrate again when you change your headphones or speakers.
- **Shift** counts as a key, but pressing it five times in a row has Windows ask about Sticky Keys.

**To change it before you use it,** drag on the line, in steps of **Round to**. Nothing else moves:

- **Drag the end of a note** to make it longer or shorter, or the note itself to move it.
- **Click in a rest,** or after the end, to add a note.
- **Double-click a note** to divide it in two.
- **Click a note and press Delete** to make a rest of it.
- **For drums,** click on the line to add a hit, drag a note to move it, and click one and press **Delete** to take it out.
- **With the keyboard,** the left and right arrows select a note, with **Shift** they change its end, and with **Ctrl** they move it.

Or type in **Durations**, which has the same rhythm as text: `4` is a quarter note, `8` an eighth, `4.` a dotted one and `R:4` a rest, [as in a recipe](../MUSIC_NOTATION.md#durations). What you type moves everything after it. You can make a whole rhythm in either way, without tapping. Once you have changed it, **Round to** no longer rounds your taps, as that would undo your changes. **Ctrl+Z** and **Ctrl+Y** undo and redo all of it.

#### Fill in the notes of a rhythm

You can [tap a rhythm](#tap-a-rhythm) or write it first, with any notes, and choose the right ones afterwards. Or put another tune on a rhythm that you have already. Select the notes, and press **Fill In**. Each gets a frame, and the thick one is around the note that is next:

- **Click a key,** and that note gets its pitch. It keeps its duration, and the frame goes to the next note.
- **For a chord,** hold **Shift** while you click its keys. When you let go, the next note is up. **Chord** does the same until you turn it off.
- **Rest** makes a rest of the note, which is as long. Rests that are there already are passed over.
- **Back** and **Skip,** or the left and right arrow keys, go to another note, to change it again or to leave it for later. You can also click a note. Those that you skip come after the last one.
- **Audition** only plays, as always, so that you can look for the right key first.
- **Ctrl+Z** takes back the last key, and that note is next again.

When no frame is left, you go on adding notes as before. **Done** or **Esc** ends it earlier, and leaves the rest of the notes as they are. The frames aren't part of the recipe. If you close the dialog before you are done, select the notes that are left the next time, and press **Fill In** again.

A tie between two notes stays, so click the same key for both if the note is to go on, or another one to change its pitch without striking it again.

#### Several instruments in one sound

One sound can have a whole band. Choose another instrument, and click a key: the recipe gets an `i=` in front of the note, as in `harp, C4 i=cello D3`. It is then for all the notes after it too, up to the next `i=` or the end of the `{ }` that it is in. If those can't be played by it, as a harp can't play drums, they keep the instrument that they had. To change the instrument of notes that are there already, put the cursor in front of them, choose the instrument, and press **Insert** beside its name.

To go back to the default instrument, press ↺ beside the name. The next note then gets an `i=default`, as in `harp, C4 i=cello D3 i=default E4`, which stays right if you choose another default later.

To have two at once, press **Parallel**, and choose an instrument in each part. If one is too loud, insert a lower volume in its part. An instrument that you have chosen stays so while you move the cursor, so you can take it to another place. A few things don't go with another instrument:

- **A chord** has only one, so with **Chord** on, the first key after you choose another one starts a new chord.
- **A tie** can't go on with another one, so the note before the new one is untied.
- **A rest** needs none, so what you have chosen waits for the next note.
- **A glide** ends with the instrument that it started with. Until you click its second key, no other can be chosen.

Foley and weather can't be mixed with instruments.

The **Drum machine**, under **Percussion**, has ten drums and cymbals in place of the piano. They work like the keys: click one to add it, or turn on **Chord** to hit several together. Select a bar and press **Repeat** to make a beat of it. To have drums along with a tune, press **Parallel**, and choose the drum machine in one of the parts. The drums then take the place of the piano whenever the cursor is in it.

![The drums, in place of the piano](screenshots/synthesize-drums.png)

**Foley** is real recordings, changed a little each time, so no two are the same: footsteps on wood and on stone, slaps, knocks on a door, a door that opens and shuts, and a man who says eww or yuck. They are in menus: **Steps**, **Doors**, **Hits** and **Voices**. Choose one, and it is added where the cursor is. Under **In this recipe**, each sound that the recipe has gets a pad, which adds it again with one click. The pads work like those of the drums, and light up as the sounds are played. They all stay where they are until you close the dialog, even if you take a sound out of the recipe. If there are more than ten, scroll to see the rest.

Foley has three more settings in the row of names, in place of those that are only for music. They work in the same way, and go [with the next sound](#settings-that-go-with-the-next-note) that you add. **Force** is how hard they are, from 0 to 100: a harder one is louder and brighter, so a door goes from shut with care to slammed. **Start Ramp** has them get harder or softer little by little, up to the next force. **Uneven %** is how early or late each can be, so that they don't sound like a machine. **Semitone voice shift** is how many semitones higher the [voices](../MUSIC_NOTATION.md#voices) are, or lower if it is negative, so that the same man can be somebody else, and **Start Ramp** has them go up or down little by little. Nothing else is changed by it. **For**, beside the value, says what the volume, the pan, the force or the voice shift is for: **Everything**, or a single sound of the recipe, such as only the knocks. It is dimmed for the other settings, which are always for everything. The values that you see are those of the sound that it names. That sound then ignores what the others have. With a volume or a force such as `50%`, it has half of theirs, and follows their ramps. To have it follow the others again, empty the box. [Settings for single sounds](../MUSIC_NOTATION.md#settings-for-single-sounds) has the details. **Note duration** is for everything too. Durations aren't those of notes here, but [ticks](../MUSIC_NOTATION.md#ticks), and can have decimals. The tempo is how many ticks there are in a minute, so with a duration of 1, it is how many steps or slaps. At 60, a tick is a second. In a script, the name for these is `foley`.

![Foley, with a menu for each kind of sound, and a pad for each one in the recipe](screenshots/synthesize-foley.png)

**Weather** has pads for rain, wind and thunder, which work in the same way. **Force** is how strong each is, from 0 to 100: from a drizzle to a downpour, from a breeze to a gale, and from a rumble far away to lightning that strikes close by. Rain and wind last for their durations, which are in ticks too, and thunder for as long as it rolls. For a storm, put the three in **Parallel** parts. A sound is as loud as its force says, so a drizzle by itself is quiet. In a script, the name for these is `weather`. For wind alone, without any settings, there is also one in [Simple effects](#simple-effects).

![Weather, with a storm whose thunder is left to chance](screenshots/synthesize-weather.png)

Some things can be left to chance, so that they don't come like clockwork. For foley and weather, as the **Force**, `20..90` gives each step or thunder after it a force of its own, from 20 to 90, and `50?` gives each one a force that is mostly near 50. For a rest whose length varies, type it in the recipe of any instrument, such as `T:1..5` for 1 to 5 ticks, or `T:1..5?` for one that is mostly near the middle. [Mostly near a middle](../MUSIC_NOTATION.md#mostly-near-a-middle) says how to set how much they vary, and to have a much harder one or a much longer rest now and then. A repeat plays the same choices each time. To have new ones each time, put a `?` after its count, as in `6?{ thunder T:2..4 }`. The **Loop** of a cue always repeats the whole sound exactly, so make the sound longer if that is noticed. What the app picks stays the same whenever you play or export the script, until you [regenerate](#regenerate-a-synthesized-sound) the sound.

[Musical notation](../MUSIC_NOTATION.md) describes everything that you can type in the recipe. You can write it in the script itself too, after the name of the sound and in square brackets, on as many lines as you like. To hear what is possible, open **Help > Examples** and choose **Synthesized Music** or **Synthesized Sound Effects**.

### Simple effects

These are single sounds that need no notes and have nothing to set. Under **Synthesize…**, choose **Simple effects** from the list, and then one of them:

![The simple effects, with Morse code chosen](screenshots/synthesize-simple.png)

- **In the background:** wind, surf, radio static and a drone. They are made to be [looped](#cue-a-sound) under a scene.
- **Signals and machines:** an old telephone, the ringing that a caller hears, a heart monitor, a heartbeat and Morse code. Loop the ringing, the monitor or the heartbeat for as long as you need it. For Morse code, type the words in the box under it, which shows their dots and dashes too.

[Sounds without notes](../INSTRUMENTS.md#sounds-without-notes) says how long each one lasts.

### Show or hide a long recipe

If a recipe in **Sounds** spans several lines, it opens folded. The sound's name and any comments attached above or below the recipe stay visible. Click the small **+** in its brackets to show the recipe, including its internal comments, and the **−** to its left to fold it again. The [tutorial](#open-the-example-tutorial) starts by showing the recipe for the storm.

Click a visible comment or the sound's name to edit it while the recipe is folded. A line in a comment gets a `//` if it has none, and a name can't have a colon. If you delete the whole comment, you can type another in its place until you go somewhere else. The arrow keys go through the comment above, the name and the comment below in order.

To see and change all of the sound in the panel while its recipe stays hidden, click beside the text instead. Only the **+** shows the lines in the script, or [Find](#find-and-replace) if what it finds is in them. Showing or hiding them changes nothing in the script.

### Regenerate a synthesized sound

**Regenerate**, in the panel of a synthesized sound or of a cue that has one in it, throws away what is kept of the sound, makes it again and plays it. That is free. Use it for two things:

- **To hear another variation.** Footsteps and the rest of foley, weather, wind, static, the drone, and anything that is left to chance, such as the rests in `T:1..5`, come out differently each time.
- **If a sound isn't what its recipe says,** as when something is wrong with the copy that is kept. Other sounds have only minor randomness, or none, so they stay as they are and are only made again.

The variation is a number in the recipe, such as `seed=4821` in `[wind, seed=4821]`, so the sound stays like that, on any computer. **Edit > Undo** goes back to the one before, and taking the number out goes back to the first. You can also [type one yourself](../MUSIC_NOTATION.md#other-choices-with-a-seed), even for a sound with only minor randomness, and **Regenerate** then changes it.

### Use a synthesized sound only once

A synthesized sound that you need in only one place doesn't have to be listed in **Sounds**. The **Append** menu has the four kinds, by the same names as in the dialog: **Foley (footsteps, doors)…**, **Weather (rain, storms)…**, **Simple effects (wind, telephone)…** and **Music…**. Choose one, make the sound, and press **Use This Sound**. The cue that this adds has the sound in it:

```text
{[harp, t=160 C4 E4 G4 C5:2.]; volume=60}
```

Its notes light up as they are played, in the script and in the panel.

You can type it as well. In the panel, **Synthesize…** changes the sound, **Regenerate** [makes it again](#regenerate-a-synthesized-sound), and the rest is as for [any other cue](#cue-a-sound).

To stop the sound later on, or wait for it to end, give it a **Name** in the panel, which goes in front in the text. That is only for while the sound plays:

```text
{gale: [wind]; under; loop}

Mara: Listen to that.

{gale; stop; ramp-start=3}
```

If you want to use the sound again, press **Move to Sounds**. It moves the sound to **Sounds**, and asks for a name if it doesn't have one yet. The script sounds the same as before, and any cue can now play the sound.

### Add a sound before you have its file

Type `[tbd]` as the **Source** of a sound that you still have to find, or choose **Nothing yet** under **Synthesize…**. It is silent until you choose a file or a sound to synthesize, but you can already put its cues in the script, and set their volumes and ramps. A cue takes no time, except that one that loops for a number of seconds still takes that long. The script can be played and exported as usual.

An AI assistant that [turns a story into a script](#turn-a-story-into-a-script-with-ai) uses this for the sounds that it thinks the story needs, with a comment above each that says what to look for.

### Delete a sound

Click the sound under **Sounds**, and press the bin at the top of the panel. If the script uses it, the app asks whether to delete all of its cues too, wherever they are, including in chapters that are in their own files. This is a quick way to get rid of a sound that an AI assistant added and you don't want. The dialogs stay as they are, so no speech has to be generated again. **Edit > Undo** brings all of it back, and so does **Edit > Restore Deleted Entry** if you have changed other things since. Each cue then goes after the entry that it used to follow, or as near to there as it can.

### Trim and level a sound

**Trim & Level** shows the waveform of the whole file, as high as its volume makes it. It shows and plays the sound as it is in the file, without any tempo. What is faint is left out. The lines above and below are the loudest that audio can be. Anything past the dotted lines, at 95% of that, is too loud, so a limiter turns the sound down for a moment there, rather than letting it distort.

![The dialog that trims a sound and sets its volume](screenshots/trim.png)

1. **The handles,** above the waveform. Drag them, or the lines under them, to where the sound should start and end. The arrow keys move the one that you used last by a hundredth of a second.
2. **How much** is left out at each end, and how much is kept.
3. **Volume,** for every cue that plays this sound. It is the same setting as in the panel.
4. **The limiter.** If it has to turn the sound down, this says so, with the highest volume at which it wouldn't. Going above that volume is fine, but it mostly brings up the quieter parts, as the loudest can't get any louder. What the limiter takes away from the waveform is in red. **Play** has the same limiter as the audio of the script. There, other sounds and speech at the same time, or a cue with a volume of its own, can make the limiter do more. While someone is speaking, it turns the sounds down first, so a sound that is turned up too far mostly stops getting louder, rather than making the voices drop.
5. **Reset** goes back to the trims and the volume that the sound had when you opened this.
6. **Zoom** out and in, to place the handles more exactly. The mouse wheel does this too, and Shift with the wheel scrolls.
7. **Play** what is between the handles, go back to its start, or repeat it. A line moves across the waveform to show where the sound has got to. Moving a handle or changing the volume stops it, so press **Play** again to hear the change.
8. **OK** changes the sound. **Cancel** leaves it as it was.

### Cue a sound

A cue is the name of a sound in braces, such as `{knock}`. Normally the script waits until the sound ends. The panel has the other choices:

![The panel for a sound cue](screenshots/cue.png)

1. **Which sound** to play. **Edit** goes to its settings. **Score…** opens [the sheet music](#read-a-score) if it has any.
2. **Action:** what to do with the sound. **Play** starts it. **Stop** ends one that was started earlier. To fade it out, give it a start ramp too. **Wait for its end** holds the script until one that was started earlier has finished.
3. **Under the script:** go on with the script while the sound plays, or while it fades out.
4. **Loop for** this many seconds, repeating the sound. If the number is empty, it repeats until another cue stops it, or the script ends. If the same sound's loop is playing or has just ended, it carries on from where that got to, and changes gradually to its new volume, unless this cue has another tempo or pitch. Then it starts from the beginning. A cue that doesn't loop always starts the sound from the beginning, at its new volume straight away.
5. **Volume,** as a percentage of the sound's own.
6. **Tempo,** which multiplies [the sound's own](#speed-and-tempo), for this cue only.
7. **Pitch,** which is [added to the sound's own](#pitch), for this cue only.
8. **Pan,** from [the left to the right](#pan), instead of the sound's own, for this cue only.
9. **Effect:** [what the sound is heard through](#effects), instead of its own, for this cue only.
10. **Delay:** how many seconds after the cue the sound starts. If it plays under the script, the script goes on in the meantime, so a sound can come partway through a dialog. A negative number starts it early, over the end of what comes before.
11. **Pause:** silence after the sound, before the script goes on. A sound under the script can't have one.
12. **Start ramp:** how many seconds the sound takes to get to this volume, up from silence. If its loop is already playing, it goes there from the volume that it has. If the cue stops the sound, this is how long it takes to fade out. Without a ramp, a sound stops at once, except that foley, such as steps and knocks, [finishes its last hit](../SCRIPT_FORMAT.md#stopping-foley).
13. **End ramp:** how many seconds before its end the sound starts to fall to silence. If the same loop is cued again, it goes to the volume of that cue instead.

What the action can't have is dimmed: a cue that stops a sound can only have a start ramp and be **Under the script**, and one that waits has no settings. If you choose another action, the settings that it can't have are taken out of the script, and the status line says which. They come back when you choose an action that can have them, or with **Edit > Undo**. If you typed such a setting in the script yourself, its field stays usable, so that you can take it out.

**Play**, at the top of the panel, plays the cue by itself, with its ramps, but without its delay and pause. It is dimmed for a cue that stops a sound or waits for one. How two loops run into each other can only be heard by playing the script.

For example, this plays a storm quietly behind two dialogs:

```text
{storm; under; loop; volume=50}

Narrator: Nobody had visited the lighthouse since October.

Mara: Who's there?

{storm; stop}
```

To fade the storm in and out, use `{storm; under; loop; volume=50; ramp-start=3}` and `{storm; stop; ramp-start=4}`. The script waits for a sound to fade out, unless the cue also has `under`.

[Sound cues](../SCRIPT_FORMAT.md#sound-cues), [Delays and pauses of sounds](../SCRIPT_FORMAT.md#delays-and-pauses-of-sounds) and [Ramps](../SCRIPT_FORMAT.md#ramps) in the file format have more examples.

### Pauses

Choose **Append > Pause** for a silence after the entry that you are in, and set its length in the panel. Sounds that are playing under the script go on through it.

## Generate the whole script

Choose **Audio > Generate Speech**, or press Ctrl+G. The app works out which dialogs have no speech yet, and about how many minutes they will use. Nothing is sent until you press **Generate**.

![The window that says what generating will cost](screenshots/generate.png)

- If there is nothing left to generate, it says so, and nothing is sent.
- If you cancel, or something goes wrong, the speech that has already been generated is kept. Trying again costs less, and after a failure the window shows how many minutes that takes and how many you have left now.
- Nothing else uses your minutes without asking, except **New take**, and playing a single dialog, a pronunciation or the line of a character that has no speech yet. The panel shows [what that will cost](#the-panel). Playing the whole script never does.

The status line at the bottom of the window says how many dialogs still need speech, and about how many minutes that takes.

### What the colors mean

The bar on the left of each entry shows whether it can be heard:

![Entries with a yellow bar, a blue bar, a red bar and no bar](screenshots/bars.png)

1. **Yellow:** will be heard just as it is now.
2. **Blue:** being prepared. Its speech or sound is there, and turns yellow in a moment. When you open a long script, the bars turn yellow one after another, from the entry that you are in to the end, and then from the start.
3. **Red:** changed since its speech was generated, so it needs new speech. Red also marks a [mistake](#fix-problems). Point at the bar to see which it is.
4. **No bar:** its speech has never been generated.

Comments in the script have a yellow bar because they need no audio. Headings follow the readiness of the audio around them. The bar runs through both comments and blank lines in a playable passage, and stops at an entry that still needs audio or has a mistake.

A line in **Voices**, **Sounds** or **Pronunciations** can have a yellow bar too, once everything that uses it is ready, or a red one for a mistake. The line that you are in can also have a bar that only shows that you are there.

### Play the whole script

![The controls for the whole script](screenshots/transport.png)

1. **The time** that the audio has got to, or where it would start, and how long the whole script is. The length is only there once all the speech has been [generated](#generate-the-whole-script).
2. **Repeat** this entry until you turn this off.
3. Go to the **start of the script**.
4. **Go back:** to the start of this entry, or to the one before if this has only just started. So each quick press goes one further back.
5. **Skip back** 5 seconds.
6. **Play** the script from the entry that you are in, or **pause** it.
7. **Skip forward** 5 seconds.
8. Go to the **next entry**.
9. Go to the **last entry**.

"Only just started" is the first second of an entry. You also have a second after each press to go further back, even if an entry is so short that the next one has started by then. While the script plays, going back passes over anything that takes no time, such as a sound that starts under the next dialog.

Skipping goes through the time of the script, also into other entries. If the audio is paused, it stays paused, and **Play script** goes on from there. Skipping passes over dialogs that have no speech yet, and never uses your minutes.

While it plays, the script shows where it has got to:

![The script while it plays](screenshots/playing.png)

1. A **sound** (♫) that can be heard under the script.
2. The **entry** (▶) that is playing.

In a cue with [its own synthesized sound](#use-a-synthesized-sound-only-once), the notes light up as they are played, also in the panel if you are in that cue. If several of them play at once, they all do. A recipe in **Sounds** stays as it is while cues play it, and lights up when you play the sound there.

Click another entry to go on from there, or press the up or down arrow to go to the one before or after. The arrows pass over anything that takes no time, such as a sound that starts under the next dialog. You can also edit the script while it plays, and hear the change almost at once.

The audio pauses when it gets to an entry that needs new speech, or that has a mistake. Press **Play script** to go on after it, or generate its speech or put it right first. If an entry is still being prepared, the audio waits for it, and then goes on by itself.

After a change to a tempo, a pitch or a sound, the app has to make that audio again, which can take a few seconds if it is long. Until then, **Play script** is dimmed and shows a spinner if you are in that entry, less than five seconds before it, or where that sound can be heard. You can play from anywhere else in the meantime. If the audio then gets to the entry before it is ready, it waits, and you can press the spinner to pause.

### Export the audio

Choose **File > Export Audio** to save the whole script as one file, as it is now. If any speech is missing, the app first says what generating it will cost. Then it asks what kind of file to make:

![The options for exporting the audio](screenshots/export.png)

1. **Format.**
    - **MP3** plays almost everywhere, so it is the best one to share. It can only be made on Windows.
    - **M4B** is for a whole audiobook in one file, with its [chapters](#chapter-marks), its cover and who wrote it. Audiobook players such as BookPlayer open it, and so does VLC. Apple Books can too, but an iPhone or iPad only gets an audiobook of your own into it from a Mac: add it to Books there, and then sync the device in Finder. It can only be made on Windows, and can't be longer than 24 hours. The N editions of Windows need the Media Feature Pack for it, which is free, from **Optional features** in the Windows settings.
    - **Ogg Vorbis** is about as small as an MP3, and can be made on any system, but some players, such as Apple's, may not play it.
    - **FLAC** loses nothing, like a WAV, but is often about half as big. Most audio editors can open it, and so can many players.
    - **WAV** isn't compressed, so it loses nothing, but it is large. Any audio or video editor can open it. It can't be bigger than 4 GB, which is about 6 hours in stereo.
2. **Channels.** **Automatic** is stereo if any sound in the script is, or if anything has a [pan](#pan), and otherwise mono. **Mono** is always one channel, which makes a smaller file. Something that is only on one side is then quieter. Playing the script in the app is always in stereo. An Ogg Vorbis file always has two channels, which are the same if it is mono.
3. **Quality,** for an MP3, an M4B or an Ogg Vorbis file. The better it is, the bigger the file.
4. **[Loudness](#loudness).** Under it is how loud the script is now.
5. **[Chapter marks](#chapter-marks).**
6. **[Subtitles](#subtitles),** in a file beside the audio.
7. **[Tags](#tags):** what the file is tagged with.
8. **About how big the file will be,** and whether there are subtitles with it.

At the top are the cover and the title of the script, how long the audio is and how many chapters it has.

Press **Export…** to choose where to save it. The app remembers the options for the next time. Making the file of a long script can take from a few seconds to a few minutes. The app shows how much is done and about how long is left, and you can cancel it. If there was already a file with that name, it stays as it was until the new one is finished.

#### Loudness

Places that publish audio ask for a level, so that listeners don't have to change the volume between one thing and the next. Choose one, and the whole script is made louder or quieter by the same amount to get there. Then a limiter turns down the loudest moments, so that no peak is above the limit.

| Choice | Level | Highest peak | What it is for |
|---|---|---|---|
| **Off** | As it is | As it is | Going on to edit the audio in another app, or when the script is as loud as you want it |
| **Podcast** | -16 LUFS | -1 dBFS | Apple Podcasts, and most other podcast services |
| **YouTube** | -14 LUFS | -1 dBFS | The sound of a video. YouTube turns louder audio down to this level, so going above it gains nothing. It doesn't turn quieter audio up |
| **Audiobook** | -20 dB RMS | -3 dBFS | ACX, which sells audiobooks on Audible and wants each file to be from -23 to -18 dB RMS |
| **Custom** | From -30 to -10 LUFS | -1 dBFS | Anywhere else that asks for a level. Type the number, such as -18.5 |

LUFS say how loud something is to listen to, leaving out the pauses. RMS is a plain average of all of it, pauses too. In both, a number closer to 0 is louder, and 10 more sounds about twice as loud.

- **The options show how loud the script is now,** and once the audio is exported, the bottom of the window says how loud it is, also with **Off**.
- **Playing the script doesn't change.** The loudness is only for the file, so an exported file can be louder or quieter than what you hear in the app.
- **If the level can't be reached,** the app says so, and how loud the audio is instead. That happens if a script has a few moments that are far louder than the rest, as getting to the level would take so much limiting that you would hear it. Turn those moments down, or the rest up, and try again. A file of the **Smaller** quality has the least room, because encoding it moves the peaks the most.
- **Meeting the Audiobook level isn't all that ACX asks for.** It also has rules about the noise in the pauses, the kind of file and more, and about audio made with text-to-speech, so read them first.
- **Another app may show about 3 LUFS less for a mono file,** such as -19 instead of -16. script2audio counts its one channel twice, because it is heard on both sides, so that mono and stereo sound equally loud. Some apps count it once. RMS is the same either way.

#### Chapter marks

If the script has [chapters](#chapters-and-sections), the file can have a mark where each one starts, with its title. Players that know about chapters, such as many of those for podcasts and audiobooks, can then list them and go from one to another. Others ignore the marks, and the audio is the same either way.

- **An MP3, an M4B, an Ogg Vorbis file or a FLAC can have them.** A WAV can't, so the box is dimmed for one, and also if the script has no chapters.
- **Anything before the first chapter** gets a mark too, called `Opening`.
- **An MP3 can have up to 255 marks,** and an Ogg Vorbis file or a FLAC up to 999. An M4B can have any number, but some players only show them if there are no more than 255.
- **Sections and bookmarks** don't get one.

#### Subtitles

The app can make subtitles along with the audio, such as `visitor.srt` beside `visitor.mp3`. Keep both files in the same folder, and a player such as mpv or VLC can show them. In VLC, turn on one of **Audio > Visualizations** first, as audio has no picture to put them on. Most video editors and YouTube can add them to a video. It is an SRT file, which is plain text, so you can change it in any text editor.

- **They follow the speech.** The app finds the pauses in each dialog and matches them to the words, so the subtitles keep up even if a long narration speeds up and slows down. Now and then one can be up to about half a second early or late.
- **They are easy to read.** Each has one or two lines of up to 42 letters, and ends with a sentence or a phrase where it can.
- **They have the words as you wrote them,** without moods, and without the changes that [pronunciations](#pronunciations) make to them. Sounds have no subtitles.
- **When two people speak at once,** they share a subtitle, with a dash in front of what each says.
- **Making them is free.** It uses none of your minutes.

Turn on **Say who speaks, when that changes** to have the name of the character in front, as in `Mara: Who's there?`. It is only there when someone else starts to speak. Under it, choose the character whose name to leave out, or **None**. The app suggests the narrator or, if there is none, whoever has the most to say.

If there are subtitles with that name already, the app asks before it replaces them, as you may have changed them.

#### Tags

An MP3, an M4B, an Ogg Vorbis file or a FLAC is tagged with the title of the script and its [metadata](#metadata), so that players show who wrote it, who narrates it and its cover. A WAV can't have tags.

- **The title** is both the title and the album of the file.
- **The author** is the artist, and **the narrator** is the composer, which is where audiobook players look for one. An MP3 and an M4B also have the narrator in a tag of its own.
- **The cover** is in the file, so it shows wherever the file goes.

### Export a file for each chapter

Choose **File > Export Chapters** to make a file of each chapter instead, such as for the episodes of a series or the tracks of an audiobook. It is dimmed if the script has no chapters.

It asks for the same [options](#export-the-audio) as for one file, except the chapter marks, and without M4B, which is for having all the chapters in one file. Then it asks where to put the files. They go in a folder there with the name of the script, such as `visitor-Chapters`, and are called `01-The_Storm.mp3`, `02-Morning.mp3` and so on. Blanks and punctuation in a title become underscores. If there is anything before the first chapter, it goes in `00-Opening.mp3`.

- **Played one after another, the files are the whole script.** A sound that plays on into the next chapter is cut there, and goes on in the next file. If you don't want that, stop it before the chapter ends.
- **A chapter that takes no time** gets no file.
- **With [subtitles](#subtitles),** each chapter has its own file of them, such as `01-The_Storm.srt`, timed from the start of the chapter.
- **All the chapters get the same change of [loudness](#loudness),** so a quiet chapter stays quieter than the others, and can be too quiet for an audiobook even if the whole script isn't. The app lists the chapters that aren't from -23 to -18 dB RMS when you choose **Audiobook**. To put one right, change the volumes in it.
- **The app asks before it replaces any files,** but it doesn't delete one from before whose chapter has since gone or been renamed, so look out for old ones.

The folder is made to be an audiobook. Each file is [tagged](#tags) as a numbered track of one album, which is the script's title, with the title of its chapter. The cover is in each file, and also beside them, as `cover.jpg` or `cover.png`. A playlist, such as `The_Visitor.m3u8`, lists them in order.

Players that take a folder to be one book, such as BookPlayer on an iPhone, Smart AudioBook Player on Android and the Audiobookshelf server, then show it as one, with its chapters, its cover and where you got to. Copy the whole folder to them. For one file instead, use **File > Export Audio** and choose **M4B**.

### Export a track for each character and sound

Choose **File > Multi-Track Export** to mix the script in another app, such as Audacity or Reaper. It makes a file for each character and for each sound, with their volumes, fades and places in the script already in them. All of them start with the script and are equally long, so add them all to a project in the other app, each at the very start, and they play together as the script does.

![The options for exporting the tracks](screenshots/tracks.png)

1. **Format.** Only those that lose nothing, as you will be changing the audio and saving it again. In a **FLAC**, silence takes almost no room, and tracks are mostly silence, so it is much smaller. Choose **WAV** if the other app can't open a FLAC, as some video editors can't.
2. **Avoid all limiting.** Where everything together is too loud, [a limiter turns it down](#find-what-is-too-loud) for a moment in the mix.
    - **If this is on,** the tracks are made as if the script had the lower volume that it says, at which nothing has to be turned down. So they are quieter than the mix, but nothing in them rises and falls because of another track, which is the best start for mixing them yourself. The script keeps its volume. To hear it that way in the app, type the lower volume under the title.
    - **If it is off,** each track is turned down where it is in the mix. Together, they sound just like it. But if you then take a loud sound out, the others still dip where it was.
    - **If nothing in the script is limited,** it makes no difference.
3. **About how big the tracks will be together,** how many there are, and how long each is. A character or a sound that is never heard has no track.

Press **Export…** to choose where to put the tracks. They go in a folder there with the name of the script, such as `visitor-Tracks`, and are called `Voice-Mara.flac` and `Sound-storm.flac`, for example. Blanks and punctuation in a name become underscores, as in `Voice-Old_Tom.flac`, so that the files are easy to use on any system. The app asks before it replaces any, but it doesn't delete the track of a character or sound that you have since renamed or taken out, so look out for old ones.

- **The tracks are stereo if any sound in the script is, or if anything has a [pan](#pan),** even those that are the same on both sides. Some apps play a mono track more quietly than a stereo one, which would change the balance.
- **They have no [loudness](#loudness) to choose,** because they have to add up to the mix. Set that in the other app, once you have mixed them.
- **In the other app, volumes are in decibels.** Halving a volume in script2audio takes away 10 decibels. To bring the tracks back up, raise the volume of all of them, or of the whole project, by the same amount, and add a limiter there if they get too loud.

## Undo and the history

**Edit > Undo** takes back one change at a time, whether you typed it or made it in the panel. **Edit > History** lists all of the changes since you opened the script:

![The History window](screenshots/history.png)

1. A **checkpoint** (⚑): a name for how the script was at that time. Add one with **Edit > Checkpoints > Add Checkpoint** before you try something. The same menu takes you back to it.
2. **Where the script is now.**
3. **A change that has been undone.** Click it to do it again.

Click any step to go to how the script was just after it. If you go back and then change something, the steps after that are lost, and so are their checkpoints.

The history isn't saved with the script, so it starts again whenever you open one.

## Recover unsaved changes

While a script has changes that you haven't saved, script2audio keeps a copy of it, at most a few seconds old, apart from the script's own file. If the app or the computer stops unexpectedly, it asks about those changes the next time you open it:

- **Recover** opens the script with the changes in it. They still aren't saved, so your file stays as it was until you choose **File > Save**.
- **Discard** deletes the copy for good.
- **Later** asks again the next time.

If something goes wrong in the app itself, it says so, and then closes. The message gives the file that has the details of the error, which help to find out what happened if you [report it](#report-a-problem). Your script isn't in it. The undo history isn't recovered, but the speech is kept, so it doesn't use more minutes.

## Fix problems

The app checks the script as you edit it, and counts the problems in a red box at the right of the status line. Click that, or choose **View > Problems**, to unfold the list, and again to fold it. The triangle at the right of the list folds it too. Click a problem to go to it. The list is as high as it needs to be for up to five problems, and scrolls if there are more. To make it higher or lower, drag the grip in the middle of its top edge. The app remembers that height for the next time that you open the list, and double-clicking the grip goes back to fitting the problems. The list never opens by itself while you type, only when you try to generate or export and a mistake is in the way.

![The list of problems, over the status line that counts them](screenshots/problems.png)

| Problem | What to do |
|---|---|
| The audio can't be generated or exported | Fix everything in the list first. The entries with mistakes have red bars. |
| The script can't be saved | Some mistakes would make the file read back as something else. The message says which ones to fix. |
| A sound file isn't found | Click the sound, and find the file with **Browse…** |
| No TaskAGI key was found | Choose [**Audio > Set TaskAGI Key**](#set-your-taskagi-key) |
| There may not be enough minutes | Wait until they reset, or generate the script in parts. What you have generated is kept. |
| `[#mark]` is a bookmark, not a mood | Only the first square brackets of a dialog can have a [bookmark](#bookmarks). Delete it, and press the ribbon at the top of the panel instead. |
| `[##]` or another reference has nothing to refer to | It is for a [chapter or a section](#refer-to-a-heading-in-a-dialog) that the dialog is in, so there has to be one above it. A new chapter starts without a section. |
| A heading needs a title | Write one after the signs of the [chapter or the section](#chapters-and-sections) |
| A chapter's file doesn't exist, or can't be used | Check the path in the link, and that the first two lines of the file are its title and a link to this script. Then press **Load Chapter**. The rest of the script can still be saved, and that never changes the chapter's file. See [Keep a chapter in its own file](#keep-a-chapter-in-its-own-file). |
| `#mark` has to come last | Move it to the end of the options, as everything after it is the [bookmark's](#bookmarks) name. Only the command line app says this, as the GUI moves it when it saves. |
| A name or a word is said wrongly | Add a [pronunciation](#pronunciations) for it |
| A dialog sounds wrong | [Try another take](#try-another-take) or another mood, or write the words another way. Playing it again without a change gives the same performance. |
| The app closed unexpectedly | Open it again, and [recover your changes](#recover-unsaved-changes) |
| You deleted something by mistake | Use **Edit > Undo**, or **Edit > Restore Deleted Entry** if you have changed other things since |

### Report a problem

If something doesn't work as this help says, or you have a suggestion, [open an issue on GitHub](https://github.com/Modsoftman/Script2Audio/issues). Say what you did, what happened, and which version you have, which is in **Help > About script2audio**. Anyone can read it, so don't include your TaskAGI key, or a script that you want to keep private.

## Keyboard shortcuts

| Keys | What they do |
|---|---|
| F1 | Open this help, at the part about [where you are](#get-help-where-you-are) |
| Ctrl+N | New script |
| Ctrl+O | Open a script |
| Ctrl+S | Save |
| Ctrl+Shift+S | Save as |
| F5 | Play the entry that you are in, or pause it |
| Shift+F5 | Play the script from the entry that you are in, or pause it |
| Ctrl+G | Generate the speech |
| Ctrl+E | Export the audio |
| Ctrl+Shift+E | Export a track for each character and sound |
| Ctrl+Z | Undo |
| Ctrl+Y or Ctrl+Shift+Z | Redo |
| Ctrl+H | History |
| Ctrl+F | Find |
| Ctrl+R | Replace |
| F3 and Shift+F3 | Go to the next match, or the one before |
| Alt+Left and Alt+Right | Go back to where you were, or forward again |
| Alt+Up and Alt+Down | Move the selected entry or comment up or down |
| Ctrl+Shift+O | Show or hide the navigation pane |
| Ctrl+`+` and Ctrl+`-` | Make [the text](#the-size-of-the-text) larger or smaller |
| Ctrl+0 | Put the text back to its normal size |
| Ctrl+/ | Comment out the entry, or uncomment it. On a keyboard where `/` needs Shift, Ctrl+Shift and that key does it too. |
| Ctrl+Enter | Continue after the comment at the caret |
| Ctrl+X, Ctrl+C, Ctrl+V | Cut, copy and paste |
| Ctrl+A | Select all the text of the entry |
| Up and down arrows | Go to the preceding or following entry or comment when the caret is outside the text |
| Enter | Put the cursor in the entry that is selected |

## The command line

There is also a command line app, which turns a script into audio without opening a window. The setup installs it next to this app, and can put it on the PATH:

```text
script2audio visitor.s2a -o visitor.mp3
```

The end of the audio's name says what kind of file to make: `.mp3`, `.m4b`, `.ogg`, `.flac` or `.wav`. Add `--mono` for one channel, and `--quality smaller` or `--quality high` to change the quality of an MP3, an M4B or an Ogg Vorbis file:

```text
script2audio visitor.s2a -o visitor.ogg --mono --quality high
```

Add `--loudness` to bring the audio to [a level](#loudness): `podcast`, `youtube`, `audiobook`, or a number from -30 to -10, which is in LUFS. It says how loud the audio is when it is finished:

```text
script2audio visitor.s2a -o visitor.mp3 --loudness podcast
script2audio visitor.s2a -o visitor.mp3 --loudness -18
```

If the script has chapters, the file has [a mark for each](#chapter-marks), unless you add `--no-chapter-marks`. Add `--chapters` to make [a file for each chapter](#export-a-file-for-each-chapter) instead, as an audiobook. They go in a folder where the audio would be, which is `visitor-Chapters` here. The files are [tagged](#tags) with the script's metadata, as they are in this app:

```text
script2audio visitor.s2a -o visitor.mp3 --chapters
```

Add `--subtitles` to make [subtitles](#subtitles) too, which are in `visitor.srt` here. Add `--speaker-names` instead to have them say who speaks when that changes, and `--unnamed` with the name of a character to leave that one out:

```text
script2audio visitor.s2a -o visitor.mp3 --unnamed Narrator
```

It uses the same key and the same speech as this app, so nothing is paid for twice. That includes the speech in [a directory next to the script](#save-a-copy-with-all-its-files), whatever it is called. It also uses the synthesized sounds that this app has kept. Unlike this app, it doesn't ask before it uses your minutes. Run `script2audio --help` for its options.

Once a day, it also looks on GitHub for a newer version. If there is one that you haven't skipped in this app, it says where to get it and carries on. It never installs it.

To look for mistakes in a script without making any audio, use `--check`. It also says how much speech still has to be generated, and about how many minutes that will use. To see the voices that a script can use, with the gender, age, language and description of each, use `--list-voices`. If the script has [chapters in their own files](#keep-a-chapter-in-its-own-file), `--check` looks at those too, and you can also give it one of them to check the script that it is in. Neither uses any of your minutes:

```text
script2audio --check visitor.s2a
script2audio --list-voices
```

A script with a lot of synthesized music takes a while to be ready the first time that this app opens it. To have that done already, such as by a program that makes scripts, use `--keep-sounds`. It [keeps](#synthesized-sounds-are-kept-too) the script's longer sounds with your speech, or in the folder that you give it with `-o`. It needs no key, and uses none of your minutes:

```text
script2audio --keep-sounds visitor.s2a
```

With `--keep-all-sounds` instead, it keeps the short sounds too, which helps a little on a slow computer.

An AI agent can use `--check` and `--list-voices` to [turn a story into a script](#turn-a-story-into-a-script-with-ai).

You can set the key there too, for both apps. It asks for the key, saves it only if it works, and checks with you before it replaces another one that works:

```powershell
script2audio --set-key
```

To check that TaskAGI can be reached and accepts your key, without using any of your minutes:

```powershell
script2audio --test-key
```

## Privacy

script2audio gathers no information about you or your computer. It has no analytics or tracking, and the author never sees your scripts, your audio or your key. It only connects to two services:

- **TaskAGI,** to list its voices and generate speech, using your own private account and [key](#set-your-taskagi-key). It is sent the words of each dialog, with the voice, mood, speed and language to say them in.
- **GitHub,** each time the window opens, and once a day from the command line app, to look for a [newer version](#update-script2audio), and to download it if you choose to install it. Nothing from your scripts or your computer is sent.

## More information

- [Script file format](../SCRIPT_FORMAT.md) describes everything that a script can have in it. It is also in the **Help** menu.
- [Musical notation](../MUSIC_NOTATION.md) describes the notes of [synthesized sounds](#synthesize-a-sound), and [Instruments and synthesized sounds](../INSTRUMENTS.md) what each of them is like.
- [Story to script](../agents/STORY_TO_SCRIPT.md) has the instructions for an AI agent that [turns a story into a script](#turn-a-story-into-a-script-with-ai), and the [lists of voices](../agents/voices/VOICES.md) are for it too.
- [TaskAGI HyperVoice v5 API](../TASKAGI_API.md) describes how the service behaves, including what each mood does.
- [example_script.s2a](../example/example_script.s2a) is a longer script to learn from. **Help > Open Example Tutorial** [explains it](#open-the-example-tutorial), and **Help > Examples** [opens it and the others](#look-at-the-examples).
- [Third-party licenses](../THIRD_PARTY_NOTICES.md) lists what script2audio is built with. It is also in **Help > About script2audio**.
