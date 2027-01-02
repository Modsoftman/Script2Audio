# Script file format

A script is a plain text file that script2audio turns into audio, using the
TaskAGI API described in [TASKAGI_API.md](TASKAGI_API.md).

A short but complete script:

```text
The Visitor

Voices

Narrator: Amina; speed=0.95
Mara: Nadia [wry and a little tired]

Sounds

knock: sounds/knock.mp3; volume=80

Script

Narrator: It was a little after midnight.

{knock}

Mara: [calling out, cautious] Who's there?
I'm not expecting anyone.
```

[example_script.s2a](example/example_script.s2a) is a longer one, with several characters,
many kinds of directions, and sounds that play between the dialogs and under them.

## Overall layout

1. Line 1 is the title. It can have a `#` and a space in front of it, as in `# The Visitor`, which aren't part of it. The line under it can have [options for the whole script](#options-for-the-whole-script), such as `[tempo=1.2]`.
2. Next come the sections `Metadata`, `Voices`, `Sounds`, `Pronunciations` and `Script`, in that order. Each
   starts with its name alone on a line.

Only the title is required. Leave out any section, heading and all, that the script has nothing for. A script without `Voices` can still play sounds.

General rules:

- The file is UTF-8, so accented letters can be used anywhere, including in names: `Zoé: Hélène; language=fr`. Plain ASCII files are already valid UTF-8.
- Names and headings can be in upper or lower case: `MARA` and `Mara` are the same character.
- Spaces at the start and end of a line are ignored, and a line of only spaces counts as blank.
- In `Metadata`, `Voices`, `Sounds` and `Pronunciations`, each entry is one line, and blank lines are ignored. Only a [synthesized sound](#synthesized-sounds) can go over several lines, there and [in a cue](#sounds-in-a-cue).
- A line that starts with `//` is a [comment](#comments), anywhere after the title.
- Semicolons separate options everywhere: in `Voices`, `Sounds`, `Pronunciations`, directions and sound cues. Spaces around them are optional. Commas have no special meaning, so a mood can contain them. Semicolons in the spoken text are just punctuation.
- The file's name must end in `.s2a`, in upper or lower case. The rest of the name doesn't matter.
- A chapter can be in [a file of its own](#chapters-in-files-of-their-own), whose name ends in `.s2b`.

## Options for the whole script

Options that apply to everything go on one line under the title, in square brackets, with semicolons between them:

```text
The Visitor
[tempo=1.1; volume=90]
```

They can be in any order. Leave the line out if you don't need it.

| Option | Description |
|---|---|
| `tempo` | 0.5 to 2. [How many times faster](#tempo) to make the whole script: the speech, the sounds, and the seconds of delays, pauses, loops and ramps. All the other tempos multiply it. |
| `volume` | 0 to 400. [How loud](#volumes) to make the whole script, as a percentage. All the other volumes multiply it. |

## Metadata

Who wrote the script, who narrates it, its cover and the like. It is only for the [tags of the files](help/HELP.md#tags) that are exported, so it never changes the audio or what TaskAGI is sent:

```text
Metadata

Author: Jane Doe
Narrator: The script2audio cast
Cover: art/cover.jpg
Year: 2026
Genre: Audiobook
Description: A storm, a knock at midnight; and a guest nobody invited.
Copyright: © 2026 Jane Doe
Publisher: Modsoftman
```

Each line is a field, a colon and its value, which is all the rest of the line, semicolons and brackets included. Leave out any that you don't need. The fields can be in any order, and in upper or lower case.

| Field | Value |
|---|---|
| `Author` | Who wrote it. Players show it as the artist. |
| `Narrator` | Who reads it. Audiobook players show it, from the composer of an MP3 or an M4B. |
| `Cover` | A JPEG or PNG picture, of at most 10 MB, relative to the script's folder, like the sound files. Every file has it. |
| `Year` | A year, such as `2026`, or a date, such as `2026-12-21`. |
| `Genre` | Such as `Audiobook` or `Drama`. |
| `Description` | What it is about, in a sentence or two. |
| `Copyright` | Such as `© 2026 Jane Doe`. |
| `Publisher` | Who publishes it. |

The title, on line 1, is always in the tags too, as the title of a file of the whole script and as the album of every file.

## Voices

One line for each character. A narrator is a character like any other.

```text
Name: voice; speed=number; tempo=number; pitch=number; pan=number; effect=name; volume=number; language=code [default mood]
```

| Part | Required | Meaning |
|---|---|---|
| Name | Yes | The character's name, as used in the script. It can contain spaces, but not `:` `[` `]` `{` or `}`. |
| voice | Yes | The TaskAGI voice: a library voice's name (`Amina`) or a clone (`clone_Dad`, its name after `clone_`). Don't use a library voice's number. TaskAGI's standard voices, such as `af_alloy`, can't be used. |
| `speed` | No | 0.5 to 1.5. Normal speed is 1.0, which is the default. This is how fast the voice speaks the words. |
| `tempo` | No | 0.5 to 2. [How many times faster](#tempo) to make the speech once it has been generated. 1 leaves it as it was and is the default. The tempos of the script and of all the voices multiply it. |
| `pitch` | No | -12 to 12. [How many semitones higher](#pitch) to make the voice, or lower if it is negative, once the speech has been generated. 0 leaves it as it was and is the default. The pitch of all the voices is added to it. |
| `pan` | No | -100 to 100. [How far to the left or the right](#pan) the voice is. 0 is the middle and the default. |
| `effect` | No | [What the voice is heard through](#effects), such as `phone`, `radio`, `through-door` or `room`. `none` is the default. |
| `volume` | No | [How loud it sounds](#volumes), as a percentage from 0 to 400. 100 leaves the voice as generated and is the default. The volumes of the script and of all the voices multiply it. |
| `language` | No | `en`, `fr`, `de`, `es`, `it`, `pt`, `ja`, `zh` or `ko`. If left out, TaskAGI detects it. |
| default mood | No | Used for any dialog that doesn't start with its own. See [Directions](#directions). A clone can't have one. |

`speed`, `tempo`, `pitch`, `pan`, `effect`, `volume` and `language` can be in any order. The default mood always comes last.

The speed, pan, effect and mood are only defaults, and any dialog can
[override them](#directions). A dialog's own [tempo](#tempo) and [volume](#volumes)
multiply the character's instead, and its [pitch](#pitch) is added to it. Two characters can share a voice.

### Options for all the voices

Options that apply to every character go on one line under the heading, in square brackets, before the characters:

```text
Voices
[tempo=1.2; pitch=-1; volume=80]

Mara: Nadia
Old Tom: Victor; tempo=0.9
```

They are `tempo`, from 0.5 to 2, `pitch`, from -12 to 12, and `volume`, from 0 to 400. All are for the speech: the [tempo](#tempo) doesn't change the sounds or the seconds, the [pitch](#pitch) doesn't change the sounds either, and the [volume](#volumes) makes all the voices louder or quieter next to the sounds. Leave the line out if you don't need it.

## Sounds

This section is optional. It has an entry for each sound, which is an audio file or [is synthesized](#synthesized-sounds).

```text
name: path to file or [what to synthesize]; tempo=number; pitch=number; pan=number; effect=name; volume=number; trim-start=seconds; trim-end=seconds
```

| Part | Required | Meaning |
|---|---|---|
| name | Yes | The name used in the script. It can contain spaces, but not `:` `;` `[` `]` `{` or `}`. It can't be `pause`, or start with the word `pause`, in upper or lower case, because that is for [pauses](#pauses). |
| path | Yes | An MP3, Ogg Vorbis, FLAC or WAV file, relative to the folder the script is in. It can contain spaces and commas, but not `;`, and doesn't need quotes. Or, in square brackets, [what to synthesize](#synthesized-sounds), or `[tbd]` for a sound that is [still to be found](#sounds-still-to-be-found). |
| `tempo` | No | 0.5 to 2. [How many times faster](#tempo) to play it, at the same pitch. 1 is the default. The tempos of the script and of all the sounds multiply it. |
| `pitch` | No | -12 to 12. [How many semitones higher](#pitch) to play it, or lower if it is negative. 0 is the default. The pitch of all the sounds is added to it. |
| `pan` | No | -100 to 100. [How far to the left or the right](#pan) it is. 0 leaves it where it is in the file and is the default. |
| `effect` | No | [What the sound is heard through](#effects), such as `phone`, `radio`, `through-door` or `room`. `none` is the default. |
| `volume` | No | [How loud it sounds](#volumes), as a percentage from 0 to 400. 100 plays the file as recorded and is the default. The volumes of the script, of all the sounds and of a cue [multiply it](#volumes). |
| `trim-start` | No | How many seconds to leave out at the start of the file, whatever the tempo. 0 is the default. |
| `trim-end` | No | How many seconds to leave out at the end of the file, whatever the tempo. 0 is the default. |

The options can be in any order. The trims can have decimals: with `trim-start=0.5; trim-end=1.25`, a file of 4 seconds plays from 0.5 to 2.75 seconds. They apply to every cue, and a sound that loops repeats only the part that is left. Where it repeats, the last hundredth of a second fades into the start, so that there is no click. The last hundredth of a second before a sound ends fades out for the same reason. The short silence that an encoder adds to each end of an MP3 is left out too, if the file says how long it is. The file itself isn't changed.

### Synthesized sounds

script2audio can make some sounds itself, so they need no file. They are free, use none of the account's minutes, and are the same each time. Write one in square brackets in place of the path, with any options after the `]`:

```text
Sounds

doorbell: [chime, t=90 E5 C5:2]
wind: [wind]; volume=40
signal: [morse, SOS]
theme: [music box, t=90
  { d=2 (C3 E3 G3) (G3 B3 D4)
  | d=8 C5 B4 A4 G4 A4 B4 D5 G4 }
]; volume=60
```

| Write | Sound |
|---|---|
| `[harp, notes]` | Plucked strings that ring on, for stings, dreams and changes of scene |
| `[piano, notes]` | A real grand piano, with all its notes, from A0 to C8. A note is held for as long as you say, and a lower `v=` is also a softer touch. |
| `[music box, notes]` | Small, bright and a little eerie. Best from C5 up. |
| `[bell, notes]` | A church bell. Low notes, such as E3, sound the largest. |
| `[chime, notes]` | Soft metal bars, for a doorbell or an announcement |
| `[pad, notes]` | Soft chords that are held for as long as you say, to put under a scene |
| `[guitar, notes]` | Nylon strings. A chord is strummed and stops at its end, and single notes ring on. |
| `[marimba, notes]` | Wooden bars, warm and light |
| `[flute, notes]` | Soft and breathy, for a lonely tune. Best from C4 up. |
| `[clarinet, notes]` | Hollow and smooth, wistful or sly |
| `[oboe, notes]` | Thin, nasal and plaintive. Best from C4 to C6. |
| `[bassoon, notes]` | Low and dry, comical when short and grave when long. Best from C2 to C4. |
| `[trumpet, notes]` | A real trumpet, from E3 to Eb6: bright and bold for a fanfare or a signal, and mellow when `v=` is low |
| `[horn, notes]` | A French horn, round and far away, for something noble |
| `[trombone, notes]` | Broad and heavy, below the trumpet. Tied notes slide. |
| `[tuba, notes]` | The lowest of the brass. Best from C2 to C4. |
| `[organ, notes]` | A church organ, held for as long as you say |
| `[choir, notes]` | Voices that sing "aah", held for as long as you say |
| `[choir ooh, notes]` | The same voices, softer, on "ooh" |
| `[strings, notes]` | The strings of an orchestra, held for as long as you say, for drama or suspense |
| `[violin, notes]` | A real violin, sweet and bright, from G3 to E7. Notes that are tied are played with one stroke of the bow. |
| `[viola, notes]` | A real viola, darker and warmer than the violin, from C3 to G6. Notes that are tied are played with one stroke of the bow. |
| `[cello, notes]` | A real cello, warm and close to a voice, from C2 to A5. Notes that are tied are played with one stroke of the bow. |
| `[double bass, notes]` | A real double bass, bowed, deep and heavy, from E1 to G4. Notes that are tied are played with one stroke of the bow. |
| `[timpani, notes]` | Real kettledrums, for a big moment or a roll, from C2 to C4. |
| `[music, notes]` | No sound of its own, but any of the instruments above and `drums`, each named with `i=` in front of its notes, as in `[music, i=piano C4 E4]`. [No default instrument](MUSIC_NOTATION.md#no-default-instrument) says more. |
| `[drums, notes]` | A drum machine. Its notes are the [names of drums](MUSIC_NOTATION.md#drums), such as `kick` and `snare`. |
| `[foley, notes]` | Footsteps on wood or stone, slaps, knocks, a door that opens or shuts, or a man who says eww or yuck, as hard, as fast and as uneven as you say, from recordings. It has [`woodstep`, `stonestep`, `slap`, `dooropen`, `doorshut`, `knock`, `eww` and `yuck`](MUSIC_NOTATION.md#foley) in place of notes. |
| `[weather, notes]` | Rain, wind and thunder, alone or together, from a drizzle to a storm. It has [`rain`, `wind` and `thunder`](MUSIC_NOTATION.md#weather) in place of notes. |
| `[morse, words]` | The words in Morse code. They can have letters, digits and most punctuation. |
| `[monitor]` | The beep of a heart monitor |
| `[heartbeat]` | A heart, heard from inside |
| `[phone]` | The bell of an old telephone, in the room |
| `[ringing]` | What a caller hears until somebody answers |
| `[wind]` | Wind that rises and falls. For another strength, or with rain, use `weather`. |
| `[surf]` | Waves that break on a beach |
| `[static]` | The hiss and crackle of a radio between stations |
| `[drone]` | A low, uneasy hum |

- **The notes of the instruments,** from `harp` to `timpani`, are written like `t=90 C4 (E4 G4):2 R C5`. For [staccato](MUSIC_NOTATION.md#staccato) and staccatissimo, write `C4!` or `C4!!`. Drums take these marks too. [Musical notation](MUSIC_NOTATION.md) describes everything that they can have. [Instruments and synthesized sounds](INSTRUMENTS.md) says more about what each sounds like, its best range and how long it rings.
- **Instruments can be mixed** in one sound, with `i=`, as in `[piano, { C4 E4 G4 C5 | i=drums kick hat snare hat }]`. [Several instruments](MUSIC_NOTATION.md#several-instruments) says how. Foley and weather can't be.
- **For another variation of one,** put a [seed](MUSIC_NOTATION.md#other-choices-with-a-seed) right after its name, as in `[wind, seed=42]` or `[foley, seed=42 4{ woodstep }]`. The same seed always gives the same sound. `monitor`, `ringing`, `heartbeat` and `morse` have nothing random, so they can't have one.
- **One that is used only once** can be [in its cue](#sounds-in-a-cue) instead, as in `{[harp, C4 E4 G4]}`.
- **All of them can be looped,** without a gap or a click. Wind, surf, static and the drone last 12 to 27 seconds each time.
- **All of it goes in the brackets,** up to the `]`, which is the last thing before the options or the end of the line. It can go over several lines, but without a blank line. [Comments](#comments) can be on lines of their own in between.
- **A file whose name starts with a bracket** is still a file if anything comes after the `]`, as in `[old] knock.mp3`.
- **They are in stereo,** so a script with one is exported in stereo unless you choose mono.

### Sounds still to be found

A sound that is `[tbd]`, in upper or lower case, has no file yet. It is silent, and everything else about it works, so a script can have its cues in place before there is anything to play. A comment above it can say what to look for:

```text
Sounds

// A heavy storm from indoors: steady rain and distant thunder. A minute or more, to loop.
storm: [tbd]; volume=40
```

- **It lasts 0 seconds,** so `{storm}` takes no time.
- **A loop still takes its time, in silence.** With `{storm; loop=20}`, the script waits for 20 seconds, and with `{storm; under; loop=20}`, it goes on.
- **It can have every option,** and so can its cues. They count once `[tbd]` is replaced with a path or a sound to synthesize. Until then, the trims are ignored.
- **It isn't a mistake,** and nothing warns about it.

### Options for all the sounds

Options that apply to every sound go on one line under the heading, in square brackets, before the sounds:

```text
Sounds
[tempo=1.2; volume=70]

storm: sounds/storm.wav; volume=60
knock: sounds/knock.wav; tempo=1.5
```

They are `tempo`, from 0.5 to 2, `pitch`, from -12 to 12, and `volume`, from 0 to 400. The [pitch](#pitch) is added to that of each sound. The others multiply theirs, so the knock here plays 1.2 × 1.5 = 1.8 times faster, and the storm is at 70% of 60%, which is 42%. All are only for the sounds: the [tempo](#tempo) doesn't change the speech or the seconds, and the [volume](#volumes) doesn't change the speech. Leave the line out if you don't need it.

## Pronunciations

If TaskAGI says a word wrongly, list it here with a spelling that it says right. The dialogs keep the usual spelling, and TaskAGI is sent this one instead:

```text
Pronunciations

Siobhan: shi-VAWN
Gull Rock: gull rawk
Siobhan: chi-vonne; language=fr
US: you ess; match-case
```

Each line is a word or a phrase, a colon and how to say it, and then any options:

| Option | Meaning |
|---|---|
| `match-case` | Only where the capitals are the same, so that `US` isn't found in `Tell us`. Without it, they make no difference. |
| `language=code` | Only in dialogs with this language, which is their own or their character's. The codes are those in [Voices](#voices). |

- **They apply to what every character says.** Names, moods and headings stay as they are, but the words that a [reference to a heading](#chapters-and-sections) stands for change too.
- **Only whole words change.** `Siobhan` is found in `Siobhan's`, but not in `Siobhans`. Characters of Chinese, Japanese and Korean are found anywhere, as words in those aren't always apart.
- **A phrase is found even if it goes on to the next line,** and a straight apostrophe is the same as a curly one.
- **The longest match is used,** so `Gull Rock` comes before `Gull`. If the same words are listed more than once, a line with the dialog's language comes first, and then one with `match-case`. The order of the lines makes no difference.
- **What is put in isn't looked up again,** so one line never changes what another one did.
- **A line with a language needs dialogs that say theirs.** If neither the dialog nor its character has a `language`, TaskAGI detects it, and script2audio can't know which it is. Only the lines without one apply then.
- The word can't contain a colon, and neither it nor the pronunciation can contain a semicolon, a bracket or a brace.

There is no phonetic alphabet: the pronunciation is ordinary text, which TaskAGI reads as it reads everything else. Hyphens and capitals often help, but the only way to know is to listen.

## Script

The script is a series of blocks. A block is a dialog, a sound cue, a [pause](#pauses), or the heading of a [chapter or a section](#chapters-and-sections).

- **Two dialogs need a blank line between them,** as a dialog can go over several lines.
- **Between any other blocks, blank lines are optional.** A cue, a pause or a heading ends by itself, and also ends the dialog above it. There can be any number of blank lines, and they mean nothing.

```text
{storm; under; loop}
{pause 2}
Mara: The storm came in first,
and the old man came in after it.
{door slams}
{pause 1}

Mara: Tom?

Tom: Who else?
```

Up to version 1.6.0, every block needed a blank line before and after it, so those versions report a script like this as full of mistakes.

### Dialog

```text
Name: [directions] The words to speak,
on as many lines as you like.
```

- The name must be listed in `Voices`.
- The directions are optional. [Moods](#moods) can go anywhere in the words too.
- Line breaks within a dialog have no effect on the speech. The lines are joined with spaces.
- Several spaces or tabs in a row count as one space, in the words, in moods and in what pronunciations put in their place. So adding one doesn't mean that the speech has to be generated again.
- A blank line ends the dialog, and so does a cue, a pause or a heading on the next line. To continue with the same character, start the next dialog with their name again.
- Only the first colon matters, so the text can contain colons of its own.
- Square brackets are only for directions, and braces only for sound cues and pauses, so neither can be part of the spoken text.

### Directions

Directions say how a dialog is spoken. They usually go straight after the colon, in square brackets, and can contain a mood, a speed, a tempo, a pitch, a pan, an effect, a volume, a language, a delay, a pause, a [take](#takes) and a [bookmark](#bookmarks):

```text
[mood; speed=number; tempo=number; pitch=number; pan=number; effect=name; volume=number; language=code; delay=seconds; pause=seconds; take=number; #mark name]
```

Use any of the twelve, with the mood first and the bookmark last. The mood can contain commas, but not semicolons. The ten settings apply to the whole of this dialog, and the mood to what comes after it. The mood, speed, language, [pan](#pan) and [effect](#effects) each replace the character's, and the [tempo](#tempo) and the [volume](#volumes) multiply the character's, and the [pitch](#pitch) is added to it. If you leave one out, the character's setting applies.

| Directions | Effect |
|---|---|
| `[sad]` | Sad, at the character's usual speed and volume |
| `[slowly, with quiet menace; speed=0.8]` | The mood is `slowly, with quiet menace`, and the speed is 0.8 |
| `[none]` | In no mood, not even the character's default one |
| `[speed=1.3; volume=150]` | At speed 1.3, and half as loud again as the character usually is, in their default mood |
| `[tempo=1.2]` | A fifth faster than the character usually is, without generating anything again |
| `[pitch=-2]` | Two semitones lower than the character usually is, without generating anything again |
| `[pan=-40]` | From the left, without generating anything again |
| `[effect=phone]` | Over the telephone, without generating anything again |
| `[effect=through-door]` | From behind a closed door, without generating anything again |
| `[language=fr]` | In French, for a character who usually speaks another language |
| `[sad; delay=1.5]` | Sad, after an extra silence of a second and a half |
| `[angry; delay=-0.8]` | Angry, and starting 0.8 seconds early, to [interrupt](#interruptions) |
| `[pause=0]` | No pause at the end, so whatever comes next follows at once |
| `[pause=1]` | A pause of one second in total at the end |
| `[take=2]` | Another [performance](#takes) of the same words |
| `[#mark]` | A [bookmark](#bookmarks), which changes nothing that is heard |

Speed, tempo, pitch, pan and volume have the same ranges as in `Voices`, and the effect and the language have the same names and codes. How well a voice speaks a language that isn't its own depends on the voice, so listen to it.

The delay and the pause control the timing before and after the dialog:

- **`delay`** adds silence before the dialog starts, on top of any natural pause. Without it, nothing is added. A negative delay starts the dialog early instead, so that it can [interrupt](#interruptions) the one before.
- **`pause`** sets the total length of the silence after the speech, and after any laugh that ends it. TaskAGI ends its speech with a [natural pause](TASKAGI_API.md#post-tts), which is cut short or extended to this length. Without it, the natural pause is left as it is.

Both are in seconds and can have decimals, such as `delay=0.125`. The [tempo](#tempo) of the whole script makes them shorter or longer. Only the delay can be negative. They apply to this dialog only, so they can't be set in `Voices`. Sounds that are already playing continue through them.

The next dialog's delay is added to this one's pause, so `pause=1` followed by `delay=0.5` makes a second and a half. Speech also starts with a very short silence of its own, under a tenth of a second, which neither option removes.

To change the mood partway through a dialog, put another one in square brackets there. Moods can go anywhere, and there can be several in a row:

```text
Mara: [happy; speed=1.1] I got the job! [sigh] [a little worried] The commute will be rough, though.
```

- **Only the first pair of square brackets can have the settings or a [bookmark](#bookmarks).** The others can only have a mood each.
- **The settings are for the whole dialog, wherever the first pair is.** `Mara: I got the job! [sigh; speed=1.1] Oh well.` is the same as `Mara: [speed=1.1] I got the job! [sigh] Oh well.`, which is how the GUI writes it.
- **The default mood is for a dialog that doesn't start with a mood.** It applies until the first one among the words.
- **`[none]` leaves out the default mood,** as in `Mara: [none; speed=0.9] Hello.` It can only be at the start of a dialog, as a voice can't be told to stop following a mood. Start a new dialog for that.

To change the speed, the tempo, the pitch, the pan, the effect, the volume or the language partway through a speech, start a new dialog with the same character:

```text
Mara: [happy] I got the job!

Mara: [whispering; volume=70] Don't tell anyone yet.
```

#### Interruptions

A negative delay makes a dialog overlap the one before it, as when one person talks over another:

```text
Mara: [pause=0] I only meant that if we waited until morning

Old Tom: [angry; delay=-0.8] We are not waiting!
```

- **The overlap is counted back from the end of the pause, not the end of the speech.** A negative delay uses up the pause first, so `delay=-0.3` after a natural pause usually only shortens the gap. Put `pause=0` on the first dialog, as above, to make nearly all of the delay an overlap.
- **Both are heard in full.** The first speaker isn't cut off or made quieter.
- **The script continues when both have ended,** including their pauses, even if the first speaker finishes last.
- **A dialog can overlap a sound too,** if the script was waiting for that sound to end, with or without a `wait` cue.
- **A [pause](#pauses) between the two is used up first,** like the silence at the end of a dialog.
- **A dialog never starts before the dialog or sound it overlaps.** If the delay is longer than that, they start together. After a `wait` cue, it never starts before the last dialog either.
- **The first dialog can't have a negative delay** unless there is a sound before it to overlap.

#### Moods

There are two kinds of mood:

- **Tags** are TaskAGI's own names for moods. They are `[happy]`, `[sad]`, `[angry]`,
  `[fearful]`, `[disgusted]`, `[surprised]`, `[whispering]`, `[awe]`, `[laugh]`,
  `[sigh]`, `[yawn]`, `[cough]`, `[breathe]`, `[inhale]`, `[exhale]`, `[gasp]`,
  `[sniff]` and `[clear_throat]`. TASKAGI_API.md describes the
  [effect of each one](TASKAGI_API.md#tags-for-any-library-voice).
- **Free-form moods** are anything else, written in your own words, such as `[slowly, with quiet menace]`.

Every library voice can have both kinds, and so can default moods. TaskAGI lists only some voices as [directable](TASKAGI_API.md#directable-voices), but the others follow free-form moods as well. A misspelled tag, such as `[whispring]`, counts as a free-form mood, so it isn't reported.

**A clone can't have any mood.** It reads out whatever is in square brackets instead of following it, so a mood for a clone, whether a default mood or one in a dialog, is a mistake. A clone's dialogs can still have the settings in their first square brackets, such as `[speed=0.9; pause=0]`, as those aren't sent as words.

```text
Mara: Nadia [wry and a little tired]
Radio Operator: Amina [fearful, through static]
```

#### Takes

TaskAGI performs the same words differently each time. `take` is a whole number from 1 to 99 that says which performance to use:

```text
Mara: [sad; take=2] Who's there?
```

- **Each take is generated once and kept,** so changing back to one costs nothing. Deleting one in the GUI gives those after it the number before, and changes the numbers in the script that is open.
- **Without a `take`, it is the first,** so `take=1` changes nothing.
- **Dialogs that are exactly the same share their speech.** Another take makes one of them different.
- **A take is only kept on this computer.** The number doesn't describe the performance, so on another computer it has to be generated, and sounds different.

### Sound cues

A cue is a sound's name in braces. It is always on a line of its own:

```text
Mara: Who's there?

{knock}

Mara: I said, who's there?
```

- The line starts with `{` and ends with `}`, and has nothing else on it.
- Each cue needs its own line, but no blank line before or after it.
- A cue can't go inside a dialog. To play a sound partway through a speech, end the dialog, cue the sound, and start another dialog with the same character. Directions only apply to one dialog, so give them again if they should carry on.

| Cue | Effect |
|---|---|
| `{knock}` | Plays the sound once, and the script continues when it ends |
| `{storm; under}` | Starts the sound, and the script continues over it. It plays once, unless it is stopped first. |
| `{storm; stop}` | Stops that sound. Any others keep playing. It can stop gradually, with a [ramp](#ramps). [Foley](#stopping-foley) finishes its last hit. |
| `{storm; wait}` | Waits for that sound, which was started with `under`, to end. Then the script continues. |

These options go after the sound's name, in any order, and can be combined with
each other, but not with `wait`. With `stop`, only `ramp-start` and `under` can be used.
The exception is `#mark`, which can go with anything, and comes last:

| Option | Effect |
|---|---|
| `under` | The script continues over the sound instead of waiting for it |
| `loop=seconds` | Plays the sound for this long, repeating it as needed, then cuts it off. The number must be 0 or more and can have decimals. The [tempo](#tempo) of the whole script makes it shorter or longer. 0 only [sets the volume](#ramps) between two loops. |
| `loop` | Repeats the sound until it is stopped. Needs `under`, or the script would wait forever. |
| `volume=number` | Multiplies the sound's own volume by this percentage, this time only. See [Volumes](#volumes). |
| `tempo=number` | Multiplies the sound's own tempo by this, this time only. 0.5 to 2. See [Tempo](#tempo). |
| `pitch=number` | Is added to the sound's own pitch, this time only. -12 to 12. See [Pitch](#pitch). |
| `pan=number` | Replaces the sound's own pan, this time only. -100 to 100. See [Pan](#pan). |
| `effect=name` | Replaces the sound's own effect, this time only. See [Effects](#effects). |
| `ramp-start=seconds` | How long after this cue the sound takes to get to the cue's volume, or to silence with `stop`. It starts from silence, or from the volume that the sound's loop already has if this cue carries it on. See [Ramps](#ramps). |
| `ramp-end=seconds` | How long before the sound ends, or another cue takes it over, its volume starts to change. It goes to silence, or to the volume of the next cue if that carries on the same loop. Can't be used with `stop`. See [Ramps](#ramps). |
| `delay=seconds` | Starts the sound this long after the cue, or before it if it is negative. See [Delays and pauses of sounds](#delays-and-pauses-of-sounds). |
| `pause=seconds` | Adds this much silence after the sound before the script continues. Can't be used with `under`. |
| `#mark`, `#mark name` | Gives the cue a [bookmark](#bookmarks). |

For example:

| Cue | Effect |
|---|---|
| `{static; loop=5}` | Five seconds of static, then the script continues |
| `{storm; under; loop=20}` | A storm behind the next 20 seconds of the script |
| `{storm; under; loop; volume=40}` | A storm at 40% of its usual volume, which lasts until it is stopped |
| `{thunder; under; delay=2}` | Thunder in two seconds' time, while the script continues |
| `{slam; delay=-0.5}` | A door that slams over the last half second of what comes before |

#### Delays and pauses of sounds

A cue that plays a sound can have a `delay` and a `pause`, as a [dialog](#directions) can. Here the thunder comes partway through Mara's words, and the door slams over the end of them:

```text
{thunder; under; delay=2}

Mara: [pause=0] It's only a storm. It will have passed over by the morning.

{slam; delay=-0.5; pause=1}

Mara: Who's there?
```

- **With `under`, only the sound waits for the delay.** The script continues at once. Without it, the script waits for the delay, the sound and the pause.
- **A negative delay starts the sound early,** over the end of what comes before. As for an [interruption](#interruptions), it is counted back from where the script has got to, so it uses up any silence there first, and the sound never starts before the dialog or sound that it overlaps. The script continues when both have ended.
- **A `pause` is added after the sound.** Unlike that of a dialog, it doesn't replace any silence that is in the sound itself. It can't be negative, and a sound that plays `under` the script can't have one, as nothing waits for it.
- **Both are in seconds,** and can have decimals. The [tempo](#tempo) of the whole script makes them shorter or longer.
- **They are only for cues that play a sound.** `Sounds` can't have them, and nor can a cue with `stop`, `wait` or `loop=0`.
- **Everything about a sound that is [cued again](#several-sounds-at-once) happens when it starts, and not at its cue.** Until the delay is over, the same sound goes on as it was. Then it starts again or, if both are loops, carries on with the new options.
- **A sound that is still to start can be called off.** It never starts if a `stop` comes first, or another cue that starts the same sound sooner. Nor does a plain `loop` if the script ends first.

#### Sounds in a cue

A [synthesized sound](#synthesized-sounds) that is used only once doesn't need an entry in `Sounds`. It can be in the cue itself, in place of the name, with the cue's options after the `]`:

```text
{[harp, t=160 C4 E4 G4 C5:2.]; volume=60}

{gale: [wind]; under; loop; volume=40}

Mara: Listen to that.

{gale; stop; ramp-start=3}
```

- **Every option of a cue can be used,** except `stop` and `wait`, as this cue is what starts the sound. The trims aren't options of a cue, so a sound that needs them has to be in `Sounds`. The tempo, the pitch and the volume of [all the sounds](#options-for-all-the-sounds) apply as usual.
- **Without a name,** each cue is a sound of its own, so two can overlap, even with the same notes.
- **A name in front,** with a colon, is for later cues to use the sound while it plays under the script. They can stop it, wait for it or, if it has a plain `loop`, carry that on, as in `{gale; under; loop; volume=20; ramp-start=2}`. The name can't be used before this cue, after the sound has been stopped or waited for, or to play it again. A sound that needs any of that has to be in `Sounds`.
- **The name has to be different** from that of every other sound, in `Sounds` or in a cue, even once the sound has stopped. The same names are allowed as in `Sounds`.
- **It can go over several lines,** as in `Sounds`, with [comments](#comments) in between but no blank line. The options and the `}` go on the line with the `]`.
- **It can be `[tbd]`,** for a sound that is [still to be found](#sounds-still-to-be-found), but not a file, which has to be listed in `Sounds`.
- **Version 1.5.0 of the app and older ones** report such a cue as a mistake.

#### Several sounds at once

Any number of sounds can play at once. Here the storm and the fire play together,
the knock is heard over both, and the fire carries on after the storm stops:

```text
{storm; under; loop}

{fire; under; loop; volume=40}

Narrator: The storm had not let up since morning.

{knock}

Mara: Come in, quickly, and shut the door.

{storm; stop}

Mara: That's better.
```

- **Each sound plays one copy at a time.** Cueing a sound that is already playing starts it again from the beginning, with the new cue's options, unless both cues loop. To overlap a sound with itself, list the file under two names.
- **A loop that is cued while the same sound's loop is playing, or just as it ends, carries on from where that got to,** with the new cue's options, without a break, so `{storm; loop=1}` twice is the same as `{storm; loop=2}`. If its volume is different and neither has a [ramp](#ramps), the sound changes to it gradually, at 15 decibels a second, which takes from a hundredth of a second to two seconds: going from 100 to 40 takes about half a second, and from 100 to 10 about one and a third.
- **Any other cue starts the sound from the beginning, at its new volume straight away unless it has a [ramp](#ramps).** That includes a loop after a `stop`, and a cue without `loop` right after the same sound's loop, so `{storm; loop=1; volume=150}` then `{storm; volume=20}` plays a second of loud storm, then the whole storm quietly from its start. Only a loop that carries on changes its volume gradually by itself.
- **Stopping a sound that has already ended does nothing,** and neither does waiting for it.
- **A sound that loops until it is stopped can't be waited for,** because it would never end. One with a number of seconds, such as `loop=20`, can be.
- **Waiting is only for the sound that is named.** Any others keep playing. Without a `wait`, the script never waits for a sound that was started with `under`.
- **A sound with a plain `loop` that is never stopped plays until the last block of the script has finished,** whether that is a dialog, a pause or a sound that the script waits for. Any other sound that is still playing then isn't cut off: it plays until the sound itself is over.

Here the fire crackles behind Mara's words, and the narrator only goes on when it has burned out:

```text
{fire; under; loop=20}

Mara: I'll just sit here until it goes out.

{fire; wait}

Narrator: And she did.
```

#### Ramps

A ramp changes the volume of a sound gradually, up or down:

| Option | Meaning |
|---|---|
| `ramp-start=seconds` | How long after this cue the sound takes to get to the cue's volume, or to silence if the cue is a `stop` |
| `ramp-end=seconds` | How long before the sound ends, or another cue takes it over, its volume starts to change |

For example:

| Cue | Effect |
|---|---|
| `{music; ramp-start=2; ramp-end=3}` | Plays the music once. It rises from silence for 2 seconds, and falls to silence for the last 3. |
| `{music; loop=10; ramp-start=2; ramp-end=3}` | The same for 10 seconds of music, with 5 at full volume |
| `{storm; stop; ramp-start=4}` | Stops the storm by falling to silence over 4 seconds. Then the script continues. |
| `{storm; stop; under; ramp-start=4}` | The same, but the script continues over it |

- **Both are in seconds,** 0 or more, and can have decimals. The [tempo](#tempo) of the whole script makes them shorter or longer.
- **A ramp is part of the sound's length,** and doesn't add to it.
- **It is even in [volume](#volumes),** so it sounds even. A ramp from 100 to silence is at 50 halfway.
- **With `stop`, only `ramp-start` can be used,** because the ramp comes after the cue.

**Loops in a row** are one continuous sound, so a ramp between them goes straight from one volume to the other. The `ramp-end` of the first and the `ramp-start` of the second make one ramp. Here the storm is at 100 for 3 seconds, takes 5 seconds to change to 50, and stays there for 2:

```text
{storm; loop=5; ramp-end=2; volume=100}

{storm; loop=5; ramp-start=3; volume=50}
```

It is the same for a loop that plays under the script until another cue takes it over. Here the change starts 2 seconds before the second cue, behind the end of Mara's words, and ends 3 seconds after it:

```text
{storm; under; loop; ramp-end=2}

Mara: I think it's passing.

{storm; under; loop; volume=50; ramp-start=3}
```

**A loop of 0 seconds** sets the volume at a single moment. Between two loops, it lets the sound go through silence, or any other volume, without starting again. It can't have a ramp of its own, as it has no time for one:

```text
{storm; loop=5; ramp-end=2}

{storm; loop=0; volume=0}

{storm; loop=5; volume=50; ramp-start=3}
```

- **After a `stop`, a sound starts again from the beginning.** While the ramp of the `stop` is still going on, though, a loop of it carries on from there, and from the volume that it has got to.
- **Another `stop` during that ramp takes over from it,** and `wait` waits for it to finish.
- **A ramp that stops a sound finishes even if the script ends first.**
- **Before a plain `stop` or the end of the script,** a loop with a `ramp-end` has reached silence just as it stops.
- **The ramps of a loop with a number of seconds have to fit in it.** Any others that don't fit are shortened, both by as much. That can happen if a sound is short, or is stopped or taken over early.

### Stopping foley

A sound made of [foley](MUSIC_NOTATION.md#foley), such as steps or knocks, is never cut off in the middle of a hit:

- **`{steps; stop}` starts no more hits,** and the last one rings out. The script goes on when the next one was due, if that is within a second, so that what follows comes on the beat. Otherwise it goes on once the last can't be heard any more.
- **`{steps; stop; under}` does the same,** but the script goes on at once.
- **With a ramp,** no hit starts once the volume has got to half of what it was.
- **At the end of the script,** a loop that is still playing also finishes its last hit.

It makes no difference to a loop with a number of seconds, which ends just then.

### Pauses

A pause is written in braces like a sound cue: the word `pause`, a space, and how many seconds of silence to add:

```text
{knock}

{pause 12.38}

{knock}
```

- The number of seconds is required. It must be 0 or more, and can have decimals. The [tempo](#tempo) of the whole script makes the pause shorter or longer.
- A pause has no other options, except `#mark` for a [bookmark](#bookmarks), as in `{pause 2; #mark}`.
- Like a cue, it is always on a line of its own.
- Sounds that are already playing under the script continue through it.
- After a dialog, it is added to the silence that the dialog ends with. To set the whole length of that silence, use the [`pause` direction](#directions) instead.
- After a sound, it is the same as a [`pause` in its cue](#delays-and-pauses-of-sounds).
- `pause` is reserved, so no sound in `Sounds` can be called `pause`, or have a name that starts with the word `pause`.

### Chapters and sections

A heading divides the script up, to find your way around it. Two `#` start a chapter, and three start a section of it:

```text
## The Storm

### Midnight

Narrator: It was a little after midnight.

### The knock

{knock}

## Morning
```

- After the signs come a space and a title, which is required. The title goes on to the end of the line, and can have anything in it, such as a colon or brackets.
- Like a cue, a heading is always on a line of its own.
- A script can have chapters without sections, or sections without chapters. There are only these two levels, as one `#` is for the [title of the script](#overall-layout).
- A heading is silent and takes no time. It isn't sent to TaskAGI, and changes nothing that is heard: sounds play on through it, and a dialog after it can still [interrupt](#interruptions) the one before it.
- A heading can't have a [bookmark](#bookmarks), as the GUI lists it already.
- Without the space, it isn't a heading, so a character can be called `#1`. A name can't start with one or more `#` and a space.

A `#` in the title of a chapter or a section, or several together, stands for its number, so `## Chapter #` is `Chapter 1` if it is the first. Chapters are numbered 1, 2 and 3. Sections are numbered 1.1, 1.2 and 1.3 in the first chapter, or 1, 2 and 3 before any chapter. Every heading with a title counts, even if its title has no `#`. A `#` in the title of the script is only a character.

A dialog can refer to the title of the script, or to the last chapter or section before it:

| In a dialog | Replaced by |
|---|---|
| `[#title]` | The title of the script, without the `#` in front of it |
| `[##]` | The number of the chapter |
| `[##title]` | The title of the chapter, with its number in place of any `#` |
| `[###]` | The number of the section |
| `[###title]` | The title of the section, with its number in place of any `#` |

```text
## Chapter #: The Storm

Narrator: [sad] [#title]. [##title]. This is chapter [##].
```

- They can be anywhere in the words, and as often as you like. They aren't moods, so the directions can come before or after them.
- They can be in upper or lower case.
- `[#]` is a mistake, as the script has no number.
- A new chapter has no section until the next `###`.
- Brackets and braces in a title become round brackets, as they would mean something else in a dialog.

The GUI lists the headings in its navigation pane and its **Navigate** menu. An exported file can have [a mark for each chapter](help/HELP.md#chapter-marks), or there can be [a file for each](help/HELP.md#export-a-file-for-each-chapter). Sections aren't part of the export.

A chapter starts at the time that the script has got to at its heading. What can be heard before the first chapter is called `Opening` in an export. A chapter that takes no time is left out of it.

### Chapters in files of their own

A chapter can be in a file of its own, whose name ends in `.s2b`. The script has a link in its place, and the chapter's file links back to the script. This is `book.s2a`:

```text
The Visitor

Voices

Narrator: Amina

Script

## Opening

Narrator: It began with a storm.

## [chapters/storm.s2b]

## Morning

Narrator: By then, it was over.
```

And this is `chapters/storm.s2b`:

```text
## Chapter #: The Storm
[../book.s2a]

Narrator: It was a little after midnight.

### The knock

Narrator: Then somebody knocked.
```

The result is the same as with the chapter in place of the link, so moving one to a file or back changes nothing that is heard or sent, and costs nothing.

- **In the script, a link is `##`, a space and the path of the chapter's file in square brackets,** with nothing else on the line. The title is only in the chapter's file.
- **In the chapter's file, line 1 is the title,** after `##` and a space, and **line 2 is the path of the script** in square brackets. Then comes the rest of the chapter, written as in the `Script` section, but without that heading.
- **Each path is relative to the file that it is in,** with `/` or `\` between folders. It can't be a full path, or have square brackets in it.
- **A chapter's file has one chapter.** It can have sections, but no other `##` and no links, so there is only one level of files. A section can't be in a file of its own.
- **Everything else is in the script:** `Metadata`, `Voices`, `Sounds`, `Pronunciations` and all the options. The paths of sounds are always relative to the script's folder, wherever the chapter is.
- **Only another chapter can come after a link,** whether it is a link or an ordinary heading, as anything else would be part of the linked chapter. [Comments](#comments) can.
- **A script can have both kinds of chapter,** in any order. They are numbered together.
- **A file can only be linked to once,** and belongs to one script.
- **To leave a chapter out,** comment out its link. The chapters after it are numbered as if it weren't there.

Up to version 1.3.0, a line such as `## [storm.s2b]` was a chapter with that title, and those versions leave out what is in the file without saying so.

### Bookmarks

The option `#mark` gives a dialog, a sound cue or a pause a bookmark, which the GUI lists in its **Navigate** menu:

```text
Mara: [#mark] Who's there?

Mara: [sad; speed=0.9; #mark Mara gives up] Is anyone there?

{storm; under; loop; #mark Act 2; the storm}

{pause 2; #mark}
```

- It can have a name, which is everything after `#mark` and a space, up to the closing bracket or brace. The name needs no quotation marks, and can have semicolons in it, but no brackets or braces.
- Without a name, the GUI makes one up from what is in the block. That is never written in the file.
- It changes nothing that is heard, and isn't sent to TaskAGI, so adding or removing one costs nothing.
- It always comes last, after any other options, and can go with any of them. It can be in upper or lower case.
- In a dialog, it can only be in the first square brackets.
- `#mark` can't be a mood. The word `mark` without the `#` is nothing special.
- Characters, sounds, headings and the lines of options can't have one.

### Volumes

A volume says how loud something sounds, compared with how it was generated or recorded: 50 is about half as loud, 200 about twice and 400 about four times as loud. Each halving takes away 10 decibels, and each doubling adds 10. At 0 it is silent. Two voices or sounds at the same volume aren't always equally loud, because they may not have been to begin with. TaskAGI makes a whisper much quieter than a shout, for example.

The volume of a dialog or a sound cue is a percentage of the volume that its character or sound has in `Voices` or `Sounds`. The two are multiplied:

| In `Voices` or `Sounds` | In the dialog or cue | Result |
|---|---|---|
| `volume=80` | none | 80% |
| none | `volume=50` | 50% |
| `volume=80` | `volume=50` | 40% |
| `volume=50` | `volume=200` | 100% |

There can also be a volume for [the whole script](#options-for-the-whole-script), for [all the voices](#options-for-all-the-voices) and for [all the sounds](#options-for-all-the-sounds). Those that apply are multiplied in too, so with `[volume=50]` under the title and `[volume=80]` under `Sounds`, every cue is at 40% of what it would be without them.

Each one can be from 0 to 400, and the result can be more than that. Changing the volume of a character or sound makes all of their dialogs or cues louder or quieter, and keeps the differences between them. So does changing the volume of a section or of the script.

### Tempo

The tempo makes speech faster or slower after it has been generated: 1.25 is a quarter faster, and 0.8 a fifth slower. The pitch of the voice stays the same. It does the same to sounds. It is separate from the `speed`, which TaskAGI is sent, and which changes how the words are spoken. Both can be used together.

A tempo can be given at several levels, and each changes everything under it:

| Where | Speech | Sounds | Seconds in the script |
|---|---|---|---|
| [Under the title](#options-for-the-whole-script) | Yes | Yes | Yes |
| [Under `Voices`](#options-for-all-the-voices) | Yes | No | No |
| A character, or a dialog | Only theirs | No | No |
| [Under `Sounds`](#options-for-all-the-sounds) | No | Yes | No |
| A sound, or a cue | No | Only that one | No |

```text
The Visitor
[tempo=1.1]

Voices

Mara: Nadia; speed=1.2; tempo=1.25

Script

Mara: [tempo=0.8] Who's there?
```

- **They are multiplied,** like [volumes](#volumes). Mara usually has a tempo of 1.1 × 1.25 = 1.375 here, and 1.1 × 1.25 × 0.8 = 1.1 in this dialog. So a change to the tempo of the script keeps the differences between the characters.
- **Each one can be from 0.5 to 2, and so must the result** for each dialog, sound and cue. Speech is usually fine up to about 1.5, and starts to break up towards 2. Laughs, sighs and breaths suffer first.
- **Changing it costs nothing,** because it isn't sent to TaskAGI.
- **Only the tempo of the whole script changes its timing.** Every number of seconds in the `Script` section is divided by it: a `delay`, a `pause`, a [pause](#pauses) of its own, the length of a `loop` and the [ramps](#ramps) of a cue. So at `[tempo=2]`, `{pause 3}` lasts a second and a half, and an [interruption](#interruptions) still comes in at about the same word. The numbers in the file are what they would be at a tempo of 1.
- **To change only the timing,** set the tempo of the script, and undo it for the voices and the sounds. With `[tempo=2]` under the title and `[tempo=0.5]` under both `Voices` and `Sounds`, speech and sounds are as they were, and every number of seconds is halved.
- **The tempo of the voices, a character or a dialog is only for their speech.** The natural pause after a dialog is part of that, but the seconds in its directions aren't changed.
- **`trim-start` and `trim-end` are seconds of the file as it is,** so no tempo changes them. The number of seconds of a `loop` is how long it is heard for, so only the tempo of the whole script changes that.
- **Voices and steady sounds take it best.** A sharp sound, such as a knock, can lose its edge, and music can sound rough, the more so the further the tempo is from 1. For a [synthesized sound](#synthesized-sounds), another `t=` in its notes is cleaner.
- **A loop is only carried on at the same tempo and [pitch](#pitch).** If a cue has another one, its loop starts again from the beginning. Another volume, [pan](#pan) or [effect](#effects) doesn't matter. A `loop=0` has none of them, but takes those of the loop beside it.

### Pitch

The pitch makes a voice higher or lower after its speech has been generated, and does the same to sounds. It is in semitones, the steps between neighboring keys of a piano: `pitch=3` is three higher, `pitch=-3` three lower, and 12 is an octave. It can have decimals. The script's own options can't have one.

It can be given for [all the voices](#options-for-all-the-voices), a character or a dialog, and for [all the sounds](#options-for-all-the-sounds), a sound or a cue:

```text
Voices
[pitch=-1]

Giant: Victor; pitch=-5

Script

Giant: [pitch=2] Who's there?
```

- **They are added together,** unlike tempos and volumes. The giant is usually at -1 - 5 = -6 here, and at -1 - 5 + 2 = -4 in this dialog.
- **Each one can be from -12 to 12, and so must the result** for each dialog, sound and cue.
- **The whole voice moves, not only its notes,** so a speaker seems smaller or larger. Up to about 3 either way can pass for another person, and further sounds like a cartoon or a monster.
- **The speech or the sound takes as long as it did,** so nothing else in the script moves. The [tempo](#tempo) changes that separately.
- **Changing it costs nothing,** because it isn't sent to TaskAGI.
- **Music can sound rough** far from its own pitch. For a [synthesized sound](#synthesized-sounds), other notes are cleaner.
- **Version 1.5.0 of the app and older ones** report the pitch of a sound, and a tempo or a pitch in a cue, as mistakes.

### Pan

The pan puts a voice or a sound to the left or the right. `pan=-100` is all the way to the left, `pan=100` all the way to the right, and 0 is the middle, which is the default. It can have decimals.

It can be given for a character or a dialog, and for a sound or a cue:

```text
Voices

Mara: Nadia; pan=-25
Tom: Victor; pan=25

Script

Mara: Where are you?

Tom: [pan=80] Over here!
```

- **The nearest one counts,** like a speed. Tom is at 80 in this dialog, and not at 25 + 80. `pan=0` in a dialog puts it in the middle, wherever its character is.
- **The options for the whole script, all the voices and all the sounds can't have one.**
- **From about 15 to 40 is enough for people who talk to each other.** At 100, a voice is in one ear only, which is tiring in headphones.
- **It sounds about as loud wherever it is.**
- **A sound that is in stereo stays so.** The side that it moves away from is faded into the other, so nothing in it is lost. The `p=` in the [notes](MUSIC_NOTATION.md) of a synthesized sound is for each note, and this moves all of them.
- **A loop that is carried on goes to its new pan gradually,** in a quarter of a second, or in as long as the `ramp-start` of the cue if that is longer. So `{car; under; loop=5; pan=100; ramp-start=5}` after a loop at `pan=-100` drives past.
- **A `loop=0` can't have one.** It stays where the loop before it is.
- **Changing it costs nothing,** because it isn't sent to TaskAGI, and it moves nothing else in the script.
- **A script with one is exported in stereo** unless you choose mono. In mono, what is all the way to one side is a little quieter.
- **Version 1.6.0 of the app and older ones** report it as a mistake.

### Effects

An effect is what a voice or a sound is heard through:

| Effect | What it sounds like |
|---|---|
| `phone` | The other end of a telephone: thin, with a slight ring and a little distortion |
| `radio` | An old radio or a walkie-talkie: thinner still, and rough |
| `loudspeaker` | An announcement in a train station: harsh, from a metal horn, and from more than one loudspeaker |
| `through-door` | Behind a closed door or a wall: muffled and a little quieter, but still possible to follow |
| `room` | In a small room: faint, short echoes, which take the voice away from the microphone |
| `hall` | In a large hall, a church or a station: faint echoes, which take about two seconds to die away |
| `cathedral` | In a cathedral or a cave: stronger echoes, for about four seconds |
| `distant` | Far away and outdoors: thin and much quieter, and swelling a little, as if the wind carried it |
| `thoughts` | Inside somebody's head: warm, with soft echoes, and from no direction |
| `none` | As it was generated or recorded, which is the default |

It can be given for a character or a dialog, and for a sound or a cue:

```text
Tom: [shouting; effect=through-door] Let me in!

{door opens}

Tom: Thank you.
```

- **The nearest one counts,** like a pan. `effect=none` in a dialog or a cue turns off the one of its character or sound.
- **`phone`, `radio` and `loudspeaker` leave a voice about as loud as it was.** They add no noise of their own, so give a radio a sound of static under it if it should hiss.
- **`room`, `hall` and `cathedral` are for everybody and everything that is in there,** so give it to the sounds there too, or they seem to be somewhere else than the voices. Their echoes go on after a dialog or a sound, over whatever comes next, and stop with a sound that is stopped. A script with one is exported in stereo unless you choose mono.
- **`loudspeaker` can be hard to follow,** as in a real station. Keep what has to be understood short, or have somebody repeat it.
- **`distant` is best for somebody who is shouting,** as a calm voice only sounds small. It is 9 dB quieter by itself, so it needs no volume, but one can bring somebody nearer or further away.
- **`thoughts` is for what a character thinks, but doesn't say.** The two sides are slightly out of phase, which is heard best in headphones. In mono, and on a device with one speaker, the voice is about 1 dB quieter. A script with one is exported in stereo unless you choose mono.
- **`through-door` is for what is on the other side of the door.** A knock on the door is heard on this side too, so it needs none.
- **The options for the whole script, all the voices and all the sounds can't have one.**
- **A loop that is carried on changes to its new effect gradually,** in a quarter of a second, or in as long as the `ramp-start` of the cue if that is longer. So a storm can be muffled until somebody opens the door: `{storm; under; loop; volume=60; effect=through-door}` and then `{storm; under; loop; volume=200; effect=none; ramp-start=1}`.
- **A `loop=0` can't have one.** It has that of the loop beside it.
- **Changing it costs nothing,** because it isn't sent to TaskAGI, and it moves nothing else in the script.
- **Version 1.6.0 of the app and older ones** report it as a mistake.

## Comments

A comment is a note in the script, or a part of it that is turned off. It is never spoken, sent to TaskAGI or heard, so adding, changing or removing one costs nothing.

```text
The Visitor
// A first draft, for two voices.

Voices

Narrator: Amina
// Mara needs to sound older.
Mara: Nadia [wry]

Script

// Act one

Narrator: It was a little after midnight.
// Slower here?
The house was quiet.

/* Not yet:

{knock}

Mara: Who's there? */
```

**Use `//` for notes that can wrap and `/* … */` for text whose line breaks matter.** In the editor, **Edit > Wrap All Comments** reflows consecutive `//` lines to fit the script, even inside a recipe or when the text looks like script. A line with just `//` keeps a paragraph break. The command leaves `/* … */` blocks exactly as written, including any `//` lines inside them. Use a block to turn off part of a script that you want to bring back later.

A line that starts with `//` is a comment, after any spaces. It can be anywhere after the title, which is always line 1, even if it starts with `//`.

- **Only the start of a line makes a comment.** Elsewhere, `//` is part of the text, so `Mara: // hello` is spoken, and a web address in a dialog is read out.
- **A comment that touches an entry belongs to it,** above it, below it or between the lines of a dialog. One with a blank line before and after it stands alone.
- **Between two entries that it touches,** a comment belongs to the one below, but straight under the heading of a chapter or a section, it belongs to that.
- **A comment isn't a blank line,** so the blank line between two dialogs is still needed when there is a comment between them.

A comment of many lines starts a line with `/*` and ends one with `*/`, which can be the same line:

- **It can have anything in it,** including blank lines, headings and `//`. The blank lines in it don't divide anything.
- **It can touch an entry,** just as a `//` comment can, and then belongs to it. Nothing else can be on the lines with its `/*` and `*/`.
- **It ends at the first line that ends with `*/`,** so one can't be put inside another.
- **`/*` or `*/` anywhere else in a dialog is a mistake,** as it would be read out loud. Elsewhere, as in the path of a sound or in the title, they are only text.

**Ctrl+/** in the editor puts `/*` and `*/` on lines of their own around an entry. If a line already ends in `*/`, it would close the block early, so the editor uses `//` on each line instead. Those lines can be rewrapped. Press Ctrl+/ again to uncomment the entry.

What is commented out isn't there at all:

- **A heading that is commented out isn't counted,** so the ones after it are numbered as if it weren't there.
- **A dialog that is commented out doesn't use its character,** nor its sounds or pronunciations.
- **A sound goes on playing under a comment,** and the dialog after one can still [interrupt](#interruptions) what is before it.
- **A dialog whose first line is commented out has no character,** as the name is on that line, so it is a mistake if the rest isn't commented out too.

Up to version 1.2.0, a line of a dialog that started with `//` was spoken. It is a comment now. Up to version 1.6.0, a comment in `/*` and `*/` had to have a blank line before and after it, so those versions report one that touches an entry as a mistake.

## How a script maps to the API

Each dialog becomes one `POST /tts` request. For example, this dialog:

```text
Old Tom: Victor; speed=0.9; language=en       (in Voices)

Old Tom: [sigh] That's better.                            (in Script)
You've let the fire go down, I see.
```

is sent as:

```json
{
  "text": "[sigh] That's better. You've let the fire go down, I see.",
  "voice": "Victor",
  "speed": 0.9,
  "language": "en"
}
```

- **The moods are sent as part of the text**, in square brackets, where they are in the dialog. The speed goes in
  the `speed` field.
- **The language goes in the `language` field.** It is the dialog's own, or else the character's, and is left out if neither has one.
- **A word with a [pronunciation](#pronunciations) is sent as that.** So if it changes, the dialogs that have the word are generated again, and no others.
- **The tempo, the pitch, the pan and the effect aren't sent.** script2audio changes the speech that comes back.
- **The volume isn't sent**, because TaskAGI has no setting for it. script2audio
  applies it when it mixes the script. Play, in the GUI, rounds the volume of a dialog to
  the nearest step of about 1.5 decibels, so there a volume from about 95 to 105 changes nothing.
- **What would be too loud is turned down.** If everything that is playing at once is louder than
  an audio file can hold, it gets quieter for that moment, rather than being distorted. The sounds are turned down first, by up to half, to leave room for the speech. Only if that isn't enough does the whole mix get quieter, speech included. Play, in the GUI, turns down a sound or a cue that is too loud by itself. The GUI also [marks where this happens](help/HELP.md#find-what-is-too-loud), and says what volume would avoid it.
- **A bookmark isn't sent**, and nothing is done with it.
- **The [metadata](#metadata) isn't sent.** It is only for the tags of the files.
- **A comment isn't sent**, nor counted in the 2,000 characters, so the words of a dialog are sent as if it weren't there.
- **The heading of a chapter or a section isn't sent.** Chapters are only used for exporting.
- **A reference to a heading is sent as the words that it stands for.** So if the number or the title changes, the dialog is generated again.
- **The delay and pause aren't sent**, because TaskAGI has no timed pauses. script2audio adds the delay before the audio that comes back, and trims or adds silence at its end to make the pause. For a negative delay, it mixes the two overlapping parts together.
- **The take isn't sent.** The same request is made again for each one, and what comes back is kept apart from the other takes.
- **The speech is kept**, so a dialog is only generated again if something that is sent changes, or for a take that it hasn't had. The tempo, pitch, pan, effect, volume, delay and pause aren't sent, so changing them costs nothing. What Play generates in the GUI is used for the whole script too.
- **Each request is limited to 2,000 characters**, including the moods, and with the pronunciations in place of the words. Split a
  longer speech into several dialogs.
- **`format` and `emotion` aren't in the file format**, because TaskAGI accepts
  them but they have no effect.

## Mistakes to report

script2audio should check the whole file before making any requests, and give
line numbers for what it finds, and the name of the file if a chapter is in its own.

Errors, which stop the run:

- A missing title, or sections out of order
- A line of metadata that isn't one of the fields, is given twice or has no value, a year that isn't a year or a date, or a cover that isn't there, isn't a JPEG or PNG, or is bigger than 10 MB
- A file that isn't valid UTF-8
- A name listed twice in the same section
- An unknown setting, or a value out of range
- A take that isn't a whole number from 1 to 99
- Tempos that multiply to less than 0.5 or more than 2 for a dialog, a sound or a cue
- Pitches that add up to less than -12 or more than 12 for a dialog, a sound or a cue
- Anything but one line of options and the `Metadata` section between the title and `Voices`, or options of a section that aren't on one line straight under its heading
- A heading without a title, or with one `#` or more than three
- A character whose name looks like a heading, such as `# 1`
- A link to a [chapter's file](#chapters-in-files-of-their-own) that doesn't exist, can't be read, has a full path, or is linked to already, or a link with anything else on its line
- Anything but a comment or another chapter after a link
- A section with a link, in its title or under it, as only a chapter can be in a file of its own
- A chapter's file that doesn't start with `##` and a title, that has another `##` or a link to a chapter in it, or whose line 2 isn't a link to a script, or is one to another script that exists
- `[#]` in a dialog, or another misspelled reference to a heading, such as `[##name]`
- A reference to a chapter or a section that isn't there, such as `[###]` in a chapter before its first section
- A block in the script that starts with neither a listed character, a brace nor a `#`. This is often a stray blank line, or a cue, in the middle of a dialog.
- A later line of a dialog that starts with a listed character's name and a colon. This usually means the blank line before it is missing.
- A sound cue or pause that isn't on a line of its own
- A negative delay on a dialog or a cue with no dialog or sound before it to overlap
- A cue for a sound that isn't listed, or a sound file that doesn't exist, unless it is `[tbd]`
- A sound to synthesize that doesn't exist, whose `[` isn't closed, or that has a mistake in its [notes](MUSIC_NOTATION.md)
- Options of a synthesized sound that are inside its brackets
- A file in a cue, instead of in `Sounds`, or a cue that has both a sound to synthesize and `stop` or `wait`
- A name that is given to a sound in a cue and that another sound has too
- A cue that uses such a name before the sound starts, after it has been stopped or waited for, or to play it again
- Trims that leave nothing of a sound
- A sound called `pause`
- A pause without a number of seconds, or with any option but `#mark`
- A cue that combines `wait` with another option, or `stop` with any but `ramp-start` and `under`, not counting `#mark`
- Ramps that add up to more than the number of seconds of their `loop`
- A tempo, a pitch, a pan, an effect, a delay or a pause on a `loop=0`
- A `pause` on a cue with `under`
- An effect that there isn't
- A `wait` cue for a sound that is playing under the script with a plain `loop`, which would never end
- A cue with a plain `loop` but no `under`
- A bracket or brace that isn't closed
- Anything but a mood in square brackets that aren't the first in their dialog
- A mood for a character with a cloned voice, as a default mood or in one of their dialogs
- Square brackets with nothing in them
- `[none]` after the start of a dialog
- `#mark` as a default mood, in square brackets that aren't the first in their dialog, or with a semicolon straight after it, because it has to come last
- A mood that comes after a speed, tempo, pitch, pan, effect, volume, language, delay, pause or take
- A pronunciation without a word, or without how to say it, or with `:`, `;`, a bracket or a brace where it can't be
- A pronunciation of the same words as another, for the same language, unless only one of them has `match-case`
- A comma where a semicolon is needed, as in `[sad, speed=0.8]`, which would otherwise be read as one long mood
- A dialog with no words to speak
- A `/*` that is never closed, which is reported on its line, with everything after it still read as usual from the next blank line
- `/*` or `*/` in a dialog, apart from a comment of its own
- A dialog whose first line, with the character's name, is commented out, but not the rest
- More than 2,000 characters in one request
- A voice that isn't in the `voices` or `clones` lists from `GET /voices`. This includes standard voices.

Warnings:

- A character, a sound or a pronunciation that is listed but never used
- A `stop` or `wait` cue that can never have anything to stop or wait for, because that sound wasn't started with `under` earlier in the script, or has already been stopped or waited for
- A chapter's file whose line 2 is a link to a script that doesn't exist, as when the script has been renamed
- A cue with `loop=0` that has no other loop of the same sound before or after it, so that it does nothing

---

End of SCRIPT_FORMAT.md
