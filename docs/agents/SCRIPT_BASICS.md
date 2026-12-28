# Script basics

The part of the `.s2a` format that nearly every script needs, for an AI agent. For sounds, read [SCRIPT_SOUNDS.md](SCRIPT_SOUNDS.md) as well. For anything rarer, look up only the heading that you need, in the list at the end.

## A complete script

```text
The Visitor

Metadata

Author: Jane Doe

Voices

// The story doesn't say how old Mara is, so this voice is a guess.
Narrator: Amina; speed=0.95 [calm and unhurried]
Mara: Nadia [wry and a little tired]
Old Tom: Victor; pitch=-1

Pronunciations

Siobhan: shi-VAWN

Script

Narrator: [pause=1.5] [#title].

## Chapter #: The Storm

Narrator: [##title].

Narrator: It was a little after midnight, and Siobhan was late.

Mara: [calling out, cautious; pause=0] Who's there? I'm not

Old Tom: [hoarse; delay=-0.4] It's Tom!

{pause 2}

Mara: [whispering; volume=80] They buried you in the spring. [sigh] Come in, then.
```

## Layout

- The file is plain text in UTF-8, and its name ends in `.s2a`. Line 1 is the title, with nothing before it.
- The sections are `Metadata`, `Voices`, `Sounds`, `Pronunciations` and `Script`, in that order, each with its name alone on a line. Leave out any that would be empty.
- In `Script`, **two dialogs in a row need a blank line between them.** Around a cue or a pause in braces, or a heading, one is optional. Each of those has a line of its own.
- Semicolons separate settings, never commas: `[sad; speed=0.8]`. A mood can have commas in it.
- A line that starts with `//` is a comment. It is never spoken.

## Voices

`Name: voice; settings [default mood]`, one line for each character, the narrator included. Only the name and the voice are required, and the mood comes last.

| Setting | Range | What it does |
|---|---|---|
| `speed` | 0.5 to 1.5 | How fast the voice speaks. 1 is normal. |
| `tempo` | 0.5 to 2 | Makes the finished speech faster or slower. 1 is normal. |
| `pitch` | -12 to 12 | Makes it higher or lower, in semitones. Beyond 3 either way, it sounds like a cartoon or a monster. |
| `volume` | 0 to 200 | How loud it is, as a percentage |
| `pan` | -100 to 100 | Where it is, from the left to the right. 0 is the middle. |
| `effect` | See [Effects](#effects) | What it is heard through, such as a telephone |
| `language` | `en` `fr` `de` `es` `it` `pt` `ja` `zh` `ko` | Detected if you leave it out |

## Dialogs

`Name: [mood; settings] The words.` The name must be in `Voices`. The directions in brackets are optional.

- Put each dialog on one line. A blank line ends it, so start the next paragraph with the name again.
- Brackets and braces can't be spoken. Use round brackets or commas in their place.
- A dialog can have at most 2,000 characters.

The first brackets can have a mood, which comes first, and these settings, which are for the whole dialog:

| Setting | What it does |
|---|---|
| `speed`, `language`, `pan`, `effect` | Replace the character's |
| `tempo`, `volume` | Multiply the character's |
| `pitch` | Is added to the character's |
| `pause=1.2` | The whole silence after the dialog, in seconds, in place of the natural one of about 0.4 |
| `delay=0.5` | More silence before it, in seconds. A negative one starts it early, to interrupt. Put `pause=0` on the dialog before. |

- **A mood is in your own words,** such as `[slowly, with quiet menace]`, and replaces the default one. Another can go among the words, alone in its brackets: `I got the job! [a little worried] It's far, though.`
- **`[none]`,** at the start, leaves out the default mood: `[none; speed=0.9]`.
- **A tag is a sound,** such as `[laugh]` or `[sigh]`, and can be anywhere in the words. A dialog needs words too: `Mara: [laugh]` is a mistake.

## Effects

`effect=` can be given for a character or a dialog, and for a sound or a cue. Most dialogs have none.

| Effect | For somebody |
|---|---|
| `phone` | At the other end of a telephone |
| `radio` | Heard over a radio or a walkie-talkie |
| `loudspeaker` | Making an announcement, as in a station |
| `through-door` | Behind a closed door or a wall |
| `distant` | Shouting from far away outdoors. It is quieter already. |
| `thoughts` | Thinking the words, and not saying them |
| `room`, `hall`, `cathedral` | In a place that echoes: a small room, a large hall or a church, a cathedral or a cave |
| `none` | None, although the character or the sound has one |

## Pauses, headings and pronunciations

- `{pause 2}` is a silence of 2 seconds, added to that of the dialog before it.
- `## Title` starts a chapter, and `### Title` a section of it. They are silent. A `#` in the title is replaced by its number.
- In a dialog, `[#title]` says the title of the script, `[##title]` that of the chapter and `[###title]` that of the section.
- `Siobhan: shi-VAWN`, in `Pronunciations`, changes how a word is said, and not how it is written.

## Mistakes that are easy to make

| Wrong | Right |
|---|---|
| `[sad, speed=0.8]` or `[speed=0.8; sad]` | `[sad; speed=0.8]` |
| `Mara: I heard {knock} a knock.` | The cue on a line of its own, between two dialogs |
| A second paragraph without a name | `Mara:` again, after a blank line |

## Look up the rest

[SCRIPT_FORMAT.md](../SCRIPT_FORMAT.md) has everything, and is long, so go only to the heading that you need.

| For | Heading |
|---|---|
| The tempo or the volume of the whole script | [Options for the whole script](../SCRIPT_FORMAT.md#options-for-the-whole-script) |
| The author, the cover, the year and other tags | [Metadata](../SCRIPT_FORMAT.md#metadata) |
| Settings for all the voices together | [Options for all the voices](../SCRIPT_FORMAT.md#options-for-all-the-voices) |
| How a line is spoken, in full | [Directions](../SCRIPT_FORMAT.md#directions), [Moods](../SCRIPT_FORMAT.md#moods), [Interruptions](../SCRIPT_FORMAT.md#interruptions), [Takes](../SCRIPT_FORMAT.md#takes) |
| Left and right, or an effect, in full | [Pan](../SCRIPT_FORMAT.md#pan), [Effects](../SCRIPT_FORMAT.md#effects) |
| Pronunciations for one language, or by capitals | [Pronunciations](../SCRIPT_FORMAT.md#pronunciations) |
| Numbers in headings | [Chapters and sections](../SCRIPT_FORMAT.md#chapters-and-sections) |
| Bookmarks | [Bookmarks](../SCRIPT_FORMAT.md#bookmarks) |
| How volumes, tempos or pitches combine | [Volumes](../SCRIPT_FORMAT.md#volumes), [Tempo](../SCRIPT_FORMAT.md#tempo), [Pitch](../SCRIPT_FORMAT.md#pitch) |
| Comments of several lines | [Comments](../SCRIPT_FORMAT.md#comments) |
| A mistake that you can't explain | [Mistakes to report](../SCRIPT_FORMAT.md#mistakes-to-report) |

---

End of SCRIPT_BASICS.md
