# Musical notation

script2audio can play notes without any audio file. In the `Sounds` section of a script, write an instrument and its notes in square brackets, where the path of a file would go:

```text
Sounds

sting: [harp, t=160 C4 E4 G4 C5:2.]
doorbell: [chime, t=90 E5 C5:2]
```

A sound that is used only once can be in [its cue](SCRIPT_FORMAT.md#sounds-in-a-cue) instead, as in `{[chime, t=90 E5 C5:2]}`.

This page describes the notes. The instruments, and the other sounds that can be made like this, are in [Synthesized sounds](SCRIPT_FORMAT.md#synthesized-sounds), and [Instruments and synthesized sounds](INSTRUMENTS.md) says what each is like and good for. In the app, **Synthesize…** writes all of this for you, [with a piano](help/HELP.md#synthesize-a-sound). [synthesized_sounds.s2a](example/synthesized_sounds.s2a) has an example of everything here, to open and play.

## In brief

| Write | For |
|---|---|
| `C4` `F#4` `Bb3` | A note, from `C2` to `C7`. `C4` is middle C. |
| `C4:2` | Its duration: `1` is a whole note, `2` a half, `4` a quarter, `8` an eighth and so on |
| `C4:4.` `C4:8t` `C4:8*4/5` | A dotted note, one of a triplet, and any other fraction |
| `R` `R:2` | A rest |
| `(C4 E4 G4):2` | A chord |
| `C4~ C4` | A tie: the next note goes on from this one, and isn't struck again |
| `C4/G4:2` | A glide from one note to another, through every pitch in between |
| `4{ C4 E4 }` | Notes that repeat, here four times |
| `{ C3:1 \| E4 G4 }` | Parts that are played together |
| `kick` `(snare hat):8` | For `drums` only: [a drum](#drums) in place of a note |
| `woodstep` `slap` | For `foley` only: [what is heard](#foley) in place of a note |
| `f=80` `u=10` | For `foley` only: how hard the steps or slaps are, and how uneven |
| `t=90` | The tempo, in quarter notes a minute. It starts at 120. |
| `d=8` | The duration of the notes that don't have their own. It starts at 4. |
| `v=50` | The volume, from 0 to 100, where it starts |
| `p=-50` | The pan, from -100, the left, to 100, the right. It starts at 0, the middle. |
| `t~` `v~` `p~` `f~` | The start of a ramp, which ends at the next `t=`, `v=`, `p=` or `f=` |

Everything has a blank or a new line on each side, and nothing has a blank inside it, except for chords and what is in braces. Capitals matter: notes and `R` are capitals, and everything else is small.

A sound can go over several lines, up to its `]`, but can't have a blank line in it:

```text
theme: [music box, t=90
  { d=2 (C3 E3 G3) (G3 B3 D4)
  | d=8 C5 B4 A4 G4 A4 B4 D5 G4 }
]; volume=60
```

## Notes, chords and rests

A note is a letter from `A` to `G`, then `#` for a sharp or `b` for a flat if it has one, and then its octave. An octave goes from C up to B, so the note after `B3` is `C4`. The octave is always needed.

A chord is two or more notes in parentheses, with blanks between them. Its duration and its tie go after the parenthesis: `(C4 E4 G4):2~`.

`R` is a rest. It has a duration like a note.

### Durations

A duration comes after a colon, and is only for that note, chord or rest. Without one, they have the duration of the last `d=`, or are quarter notes.

| Duration | Quarter notes |
|---|---|
| `1` `2` `4` `8` `16` `32` … | 4, 2, 1, ½, ¼, ⅛ |
| `4.` `4..` | 1½ and 1¾: each dot adds half of what the last one did |
| `4t` | ⅔, so that three take as long as two without the `t` |
| `8*4/5` | Four fifths of an eighth note, so that five take as long as four |

Dots, a `t` and a fraction can't be combined. `d=` can have any of them: `d=8t C4 E4 G4`.

Durations are exact, so parts with different fractions meet again however long they go on.

### Ties

A `~` at the end of a note ties it to the next one, which goes on without being struck: `C4:1~ C4:2` is one note that is held for a whole note and a half.

- **The next note can be another one.** `C4~ E4` changes the pitch and strikes nothing, as a slur does.
- **Chords can be tied too.** Notes that are in both are held. The others change to the new ones, from the highest down. If the second chord has more notes, the rest of them are struck, and if it has fewer, the rest of the old ones end.
- **Settings can come between them,** as in `C4:2~ v=50 C4:2`.
- **A rest, a `{` or the end can't come after a tie.**

### Glides

`C4/G4` starts at the first pitch and reaches the second at the end of its duration, going through everything in between by as many half steps in each moment. It is struck once, and counts as one note.

```text
siren: [pad, t=120 4{ A4/A5:2~ A5/A4:2~ } A4:4]
```

- **Ties make longer shapes:** `C4:4~ C4/G4:2~ G4:4` holds, glides and holds. The glide has to start at the pitch where the last note ends, and what comes after it has to start where it ended.
- **A glide can't be in a chord.** Write a part for each note: `{ C4/D4:2 | E4/F#4:2 | G4/A4:2 }`.
- **The instruments that are held are best for long glides:** the pad, flute, organ, choir and strings. The others fade, so a long glide on them may be too quiet to hear by the end.

## Drums

`drums` has the names of drums in place of notes, in small letters:

| Write | For |
|---|---|
| `kick` | The big drum that is played with a foot |
| `snare` | The sharp, rattling one |
| `hat` `open` | A pair of small cymbals, closed and open |
| `clap` | Hands |
| `high` `mid` `low` | Three toms, from the highest down |
| `ride` `crash` | A cymbal to keep time on, and one for a big moment |

```text
beat: [drums, t=112 d=8 4{ (kick hat) hat (snare hat) hat (kick hat) kick (snare hat) open }]
```

- **A chord is drums that are hit together,** and `R` is a rest.
- **A duration only says when the next one comes,** as a drum rings for as long as it does.
- **Repeats, parts and settings work as they do for notes,** but a drum can't be tied or glide.

## Foley

`foley` is for sound effects rather than music. It works like `drums`, but plays real recordings. It has three:

| Write | For |
|---|---|
| `woodstep` | A footstep in boots on a wooden floor |
| `stonestep` | A footstep in shoes on stone or concrete |
| `slap` | An open hand on skin |

```text
walking: [foley, t=110 u=6 f=50 10{ woodstep }]
walking past: [foley, t=105 u=6 f=50 p=-80 p~ 11{ stonestep } p=80 stonestep]
slaps: [foley, t=65 u=12 f=50 8{ slap } f=90 slap]
```

At `d=4`, the tempo is how many steps or slaps there are in a minute. There are several recordings of each, and every hit is one of them, changed a little, so that no two are the same. Two settings are only for foley:

- **The force,** `f=`, is how hard the hits are, from 0 to 100. It starts at 70. A harder one is louder, and also brighter, which a volume can't do. 0 is the gentlest, and not silent.
- **How uneven they are,** `u=`, is how early or late each can be, as a percentage of its duration, from 0 to 50. It starts at 0, which is as exact as a machine. 5 to 15 sounds like a person. The sound as a whole stays as long as it was.

`f~` starts a [ramp](#ramps) of the force. With one of the tempo, they get faster and harder:

```text
breaking into a run: [foley, u=6 t=90 f=30 t~ f~ 14{ woodstep } t=170 f=90 woodstep]
in bursts: [foley, t=170 u=6 f=75 3{ 5{ stonestep } R:1 }]
```

As with the volume, only the differences in loudness count: the whole sound is made as loud as it can be, so a sound with nothing but gentle steps needs a lower `volume` in the script. Slaps are different: a sound with any in it is as loud as their force says, so a gentle one by itself is as quiet as it is next to a hard one.

## Settings

`t=`, `d=`, `v=` and `p=`, and `f=` and `u=` for [foley](#foley), hold from where they are until they change. They take no time themselves.

- **The tempo** is any whole number above 0. The [tempo of the sound](SCRIPT_FORMAT.md#tempo) in the script multiplies it.
- **The volume** says how loud it sounds, so 50 is about half as loud. It changes everything that is heard at the time, along with the notes that still ring. A tune is made as loud as it can be at its highest volume, so only the differences count. On the piano, notes at a lower volume are also mellower, as with a softer touch. For how loud the whole sound is, use its `volume` in the script, after the `]`.
- **The pan** is where the notes are heard. The strength stays the same, wherever that is. A note follows the pan for as long as it is held. After that, what still rings stays where it is if the pan jumps, but goes on moving with a ramp. A mono export has both sides in one, so nothing is lost there, but notes far to one side are a little quieter.

### Ramps

`v~` has the volume change evenly from there to the next `v=`, `t~` the tempo to the next `t=`, `p~` the pan to the next `p=`, and `f~` the [force](#foley) to the next `f=`:

```text
crescendo: [harp, d=8 v=20 v~ C4 D4 E4 F4 G4 A4 B4 v=100 C5:2]
passing by: [pad, p=-100 v=0
  p~ v~ A4/A5:1~ p=0 v=100
  p~ v~ A5/A4:1 p=100 v=0
]
```

- **It goes on through notes that are held,** and doesn't only change from one to the next.
- **It needs an end,** with at least one note or rest before that.
- **Ramps of the volume, the tempo, the pan and the force can overlap,** but not two of the same.
- **The volume, the pan and the force change evenly in time, and the tempo from beat to beat.**

## Repeats

A number right in front of a `{`, without a blank, plays what is in the braces that many times. It is the same as writing it out:

```text
arpeggio: [harp, t=140 d=8 4{ C4 E4 G4 C5 } C5:1]
```

- **Settings carry on,** from one time to the next and after the last. `3{ C4 d=8 D4 } E4` has only one quarter note, the first.
- **Ties and ramps can cross its ends,** wherever they could if it were written out: `v=0 v~ 4{ C4 E4 } v=100` is one crescendo, and `4{ v=0 v~ C4:2 v=100 }` is four.
- **Repeats can be in each other.** Parts that repeat need braces of their own: `4{ { C3:1 | C4 E4 G4 C5 } }`.

## Parts that are played together

In braces without a number, parts with a `|` between them all start at once. What comes after the `}` starts when the longest has ended:

```text
bass and tune: [pad, t=100
  { v=50 C3:1
  | v=90 C4 D4 E4 F4 }
  (C3 E4 G4):1
]
```

- **There can be any number of parts,** and each can have repeats and parts of its own.
- **Each part starts with the settings around it,** and what it sets is only for itself.
- **A ramp around the parts is for all of them,** and none can then set that itself: `v~ { C3:1 | E4 G4 } v=100`.
- **A ramp or a tie that starts in a part has to end in it.**

## Limits

- A sound can have at most 500 notes, counting each note of a chord and everything that repeats. A note that is tied to a different one counts as two.
- It can be at most 120 seconds long.
- When a cue has a `loop`, the notes repeat without a gap, and the last ones ring on over the start. Add a rest at the end if you want some silence there.

---

End of MUSIC_NOTATION.md
