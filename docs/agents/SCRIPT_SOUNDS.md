# Sounds in a script

How to choose the sounds of a story and put them in its script, for an AI agent. To write one that the app makes itself, read [SOUND_CHEAT_SHEET.md](SOUND_CHEAT_SHEET.md) next.

## A complete example

```text
The Storm

Voices

Narrator: Simon [calm and unhurried]
Ellen: Nadia

Sounds

knock: [foley, t=80 u=5 f=95 3{ knock }]
storm: [weather, t=60
  { f=65 12{ rain:4 }
  | f=30..60 12?{ wind:4 }
  | f=10..40 4?{ T:3..8 thunder } }
]; volume=30
// A wood fire that crackles in a hearth, close by. A minute or more, to loop.
fire: [tbd]; volume=20

Script

{storm; under; loop; ramp-start=3}

Narrator: The storm had cut off the road by nightfall. Ellen drew her chair nearer to the fire.

{fire; under; loop; ramp-start=2}

{[bell, t=60 d=2 E3 E3 E3]; under; volume=50}

Narrator: Far away, the church bell struck three.

{knock}

Ellen: [whispering] Nobody could have come through that.

{storm; stop; under; ramp-start=4}

{fire; stop; under; ramp-start=4}
```

## Choose them

Add the sounds that the story needs, even if the user hasn't supplied any, but only those that are central to it: one that the plot turns on, that a scene is built around, or that the characters react to. Most stories need a handful at most, and many need none.

- Leave out what is only mentioned in passing, such as cups, clothes, or a door that changes nothing. If the scene would work as well without a sound, don't add it.
- Leave out what the voices do, such as laughs and sighs. Those are tags in the dialog.
- Keep the author's words, even where a sound now says the same.

For each sound, use the first of these that fits:

1. **A file from the user,** with the path that they gave you. Never make up a path.
2. **A sound that the app makes,** which needs no file: footsteps on wood or stone, slaps, knocks, a wooden door, a man's eww or yuck, rain, wind, thunder, a church bell, a chime, a heartbeat, a heart monitor, a telephone, Morse code, surf, radio static, a low hum, or music. Never use one for a different sound, such as surf for a river, or one only because it is there.
3. **`[tbd]`,** for all others. It is silent until the user finds a file. Put a `//` comment straight above it, on one line, that says what to look for: what is heard, its character, from where, how long, and whether it has to loop.

## Write them

In `Sounds`, `name: path or [sound]; settings`. The settings are `volume`, from 0 to 400, `tempo`, from 0.5 to 2, `pitch`, from -12 to 12, `pan`, from -100 on the left to 100 on the right, `effect`, one of those in [SCRIPT_BASICS.md](SCRIPT_BASICS.md#effects), and `trim-start` and `trim-end`, in seconds. Give each a short, plain name, and use a separate sound for each thing that the user may want to delete.

In `Script`, a cue is a name in braces, always **on a line of its own**, never in a dialog. Blank lines around it are optional:

| Cue | Effect |
|---|---|
| `{knock}` | Plays it, and the script waits for it to end |
| `{knock; under}` | Plays it, and the script goes on over it |
| `{storm; under; loop}` | Repeats it under the script until it is stopped |
| `{storm; loop=5}` | Repeats it for 5 seconds, and the script waits |
| `{storm; stop}` | Stops it. Foley finishes its last hit first, so it needs no ramp for that. |
| `{storm; stop; under; ramp-start=4}` | Fades it out over 4 seconds, and the script goes on |
| `{storm; wait}` | Waits for one that was started with `under` to end. Never for a plain `loop`. |
| `{storm; under; loop; volume=60; ramp-start=2}` | Changes a loop that is playing to this volume, over 2 seconds. A `pan` or an `effect` changes in the same way. |

- **A cue can also have** `volume`, `tempo`, `pitch`, `pan` and `effect`, for this time only, and `ramp-end`, to fade out at the end.
- **To place a sound exactly,** use `delay`, in seconds: `{thunder; under; delay=2}` comes 2 seconds into what follows, and `{slam; delay=-0.4}` over the end of what comes before, as for an interruption.
- **A sound that is heard once** can be in its cue, and not in `Sounds`: `{[weather, f=95 thunder]; under}`. Give it a name there only if a later cue has to stop it or wait for it: `{gale: [wind]; under; loop}`. A file can't be in a cue.
- **Put a cue where the sound is heard,** just before anyone reacts to it. If that is partway through a dialog, divide the dialog between two sentences, or make two of one that has it in the middle.
- **A background** is `under` and `loop`, at a volume of about 20 to 40, so that the words stay clear. Bring it in and out with ramps, and stop it where the scene ends, or it goes on to the end of the script.
- **What is outside** can be muffled until somebody opens the door: `{storm; under; loop; volume=30; effect=through-door}`, and then `{storm; under; loop; volume=60; effect=none; ramp-start=1}`. A knock on the door needs no effect, as it is heard on this side too.
- **When a sound is repeated,** cue each one if the story tells them one by one. If it only says that they went on, use one loop.

## Direct them

Footsteps, knocks, slaps and doors tell the listener who comes and goes, and in what temper. Direct each one as you would an actor, with the force, `f=`, and the tempo, `t=`:

| Who | Sound |
|---|---|
| A timid visitor | `[foley, t=100 u=10 f=20 2{ knock }]` |
| The police | `[foley, t=230 u=7 f=95 6{ knock }]` |
| Somebody who storms out | `[foley, t=130 u=6 f=80 5{ woodstep } dooropen:2 f=100 doorshut]` |
| Somebody who walks away | `[foley, t=110 u=6 f=50 v~ 14{ stonestep } v=5 stonestep]` |

- Someone creeps at a force of about 30, walks at 50 and stamps at 90. A door is eased shut at 5 and slammed at 100. The force also sets how loud each is, so don't balance them with `v=`.
- Set `u=` so that the hits aren't exactly even, and leave some to chance, as in `f=35..60` and `T:1..4`, for someone who paces or hesitates.
- Tell a small event in one sound where the story does: steps that come nearer, a pause, a knock, and then the door.
- Let the weather follow the story, growing as a storm comes nearer. Loop 40 seconds or more, with a part each for the rain, the wind and the thunder.
- Where the story needs a thunder at one moment, give it a cue of its own.
- If the surface, the door or the weather is something else, such as snow, an iron gate or hail, use `[tbd]`.

## Use music sparingly

Most stories need no music. Add it only where the story has some, or where it does what the words, a pause or another sound can't: open or close the story in its period and mood, mark a change of scene that could be missed, or carry a moment that everything turns on.

- Keep it short and simple, as you can't hear it: a few notes on `harp` or `chime`, or two or three slow chords on `strings` or `pad`. An opening can be up to about 15 seconds.
- Let it finish before the words start, or fade it out under them.
- If a character plays a tune that exists, write it only if it is in the public domain and you know its notes. Otherwise use `[tbd]`.
- To choose an instrument by mood, see [Choosing one](../INSTRUMENTS.md#choosing-one).

## Look up the rest

| For | Read |
|---|---|
| The notes of a sound that the app makes | [SOUND_CHEAT_SHEET.md](SOUND_CHEAT_SHEET.md), which is nearly always enough |
| Several sounds at once, or fades and loops in detail | [Several sounds at once](../SCRIPT_FORMAT.md#several-sounds-at-once), [Ramps](../SCRIPT_FORMAT.md#ramps) |
| What a footstep, a door or a knock sounds like | [Foley](../INSTRUMENTS.md#foley), and [how to write it](../MUSIC_NOTATION.md#foley) |
| What rain, wind or thunder sounds like | [Weather](../INSTRUMENTS.md#weather), and [how to write it](../MUSIC_NOTATION.md#weather) |
| The settings of all the sounds together | [Options for all the sounds](../SCRIPT_FORMAT.md#options-for-all-the-sounds) |

---

End of SCRIPT_SOUNDS.md
