# Musical notation

script2audio can play notes without any audio file. In the `Sounds` section of a script, write an instrument and its notes in square brackets, where the path of a file would go:

```text
Sounds

sting: [harp, t=160 C4 E4 G4 C5:2.]
doorbell: [chime, t=90 E5 C5:2]
```

A sound that is used only once can be in [its cue](SCRIPT_FORMAT.md#sounds-in-a-cue) instead, as in `{[chime, t=90 E5 C5:2]}`.

This page describes the notes. The instruments, and the other sounds that can be made like this, are in [Synthesized sounds](SCRIPT_FORMAT.md#synthesized-sounds), and [Instruments and synthesized sounds](INSTRUMENTS.md) says what each is like and good for. In the app, **Synthesize…** writes all of this for you, [with a piano](help/HELP.md#synthesize-a-sound). Open [synthesized_music.s2a](example/synthesized_music.s2a) to try the music examples or [synthesized_sound_effects.s2a](example/synthesized_sound_effects.s2a) for foley, weather and other sounds.

## In brief

| Write | For |
|---|---|
| `C4` `F#4` `Bb3` | A note, from `C2` to `C7`, or from `A0` to `C8` on the piano, `G3` to `E7` on the violin, `C3` to `G6` on the viola, `C2` to `A5` on the cello, `E1` to `G4` on the double bass, `E3` to `Eb6` on the trumpet and `C2` to `C4` on the timpani. `C4` is middle C. |
| `C4:2` | Its duration: `1` is a whole note, `2` a half, `4` a quarter, `8` an eighth and so on |
| `C4:4.` `C4:8t` `C4:8*4/5` | A dotted note, one of a triplet, and any other fraction |
| `R` `R:2` | A rest, as long as a note |
| `T` `T:4` | A rest in [ticks](#ticks), which are beats of the tempo. It is for every instrument, and the only rest for `foley` and `weather`. |
| `(C4 E4 G4):2` | A chord |
| `C4!` `C4!!` `C4!0` | [Staccato](#staccato), staccatissimo or normal for one note, chord or drum |
| `!` `!!` `!0` | The same for the following notes |
| `C4~ C4` | A tie: the next note goes on from this one, and isn't struck again |
| `C4/G4:2` | A [glide](#glides) from one note to another |
| `4{ C4 E4 }` | Notes that repeat, here four times |
| `{ v=50 C4 E4 }` | [Settings that are only for some notes](#settings-in-braces) |
| `4?{ slap T:0.5..2 }` | The same, but what is [left to chance](#left-to-chance) is picked anew each time |
| `{ C3:1 \| E4 G4 }` | Parts that are played together |
| `kick` `(snare hat):8` | For `drums` only: [a drum](#drums) in place of a note |
| `woodstep` `slap` | For `foley` only: [what is heard](#foley) in place of a note |
| `rain:10` `thunder` | For `weather` only: [rain, wind or thunder](#weather) in place of a note |
| `slap:0.5` `rain:10` | For `foley` and `weather`, every duration is in [ticks](#ticks) |
| `f=80` | For `foley` and `weather` only: how hard the steps or slaps are, or how strong the weather is |
| `u=10` | For `foley` only: how uneven the steps or slaps are |
| `s=3` `s=0?` | For `foley` only: how many semitones higher [the voices](#voices) are |
| `T:1..4` | A rest that is [left to chance](#left-to-chance) |
| `f=20..90` | For `foley` and `weather` only: a force that is left to chance. For `foley`, `s=-2..2` too. |
| `f=50?` `T:1..2..6?` | The same, but [mostly near a middle](#mostly-near-a-middle) |
| `f=50/slap` `v=50%/slap` | For `foley` only: a force or a volume [for one sound](#settings-for-single-sounds), here `slap`. `s=` and `p=` can have this too. |
| `seed=42` | [Other choices](#other-choices-with-a-seed) for everything that is random. It can only be the first thing after the comma. |
| `i=drums` `i=music-box` | [Another instrument](#several-instruments) from here on |
| `i=default` | The instrument in front of the comma again |
| `music, i=piano C4` | [No default instrument](#no-default-instrument), so each note needs an `i=` in front of it |
| `t=90` | The tempo, in quarter notes a minute. It starts at 120, or for `foley` and `weather` at 60. |
| `k=Ab` `k=Ab+` `k=Ab-` | The [key signature](#key-signatures) on the score. The first two are A flat major, the last A flat minor. |
| `h=l` `h=r` `h=auto` | Which [hand](#hands-and-sustain-pedal) plays a part on the score |
| `ped=on` `ped=off` `ped=change` `ped=bar` | The piano's [sustain pedal](#hands-and-sustain-pedal), for one part or several |
| `m=3/4` | The [time signature](#time-signatures). It starts at 4/4 and sets the bar lines for the score, rubato, accents and `ped=bar`. |
| `r=60/4` | [Rubato](#rubato), here of 60 in phrases of 4 bars. It starts at 0, which is none. |
| `a=50` `a=50/2,4` | [Accents](#accents), on the usual beats of a bar or on the ones that you say. They start at 0, which is none. |
| `d=8` | The duration of the notes that don't have their own. It starts at 4, or for `foley` and `weather` at 1. |
| `v=50` | The volume, from 0 to 100, where it starts |
| `p=-50` | The pan, from -100, the left, to 100, the right. It starts at 0, the middle. |
| `t~` `v~` `p~` `f~` `s~` | The start of a ramp, which ends at the next `t=`, `v=`, `p=`, `f=` or `s=` |

Everything has a blank or a new line on each side, and nothing has a blank inside it, except for chords and what is in braces. Capitals matter: notes, `R` and `T` are capitals, and everything else is small.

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

`R` is a rest. It has a duration like a note. `T` is a rest in [ticks](#ticks).

### Durations

A duration comes after a colon, and is only for that note, chord or rest. Without one, they have the duration of the last `d=`, or are quarter notes.

| Duration | Quarter notes |
|---|---|
| `1` `2` `4` `8` `16` `32` … | 4, 2, 1, ½, ¼, ⅛ |
| `4.` `4..` | 1½ and 1¾: each dot adds half of what the last one did |
| `4t` | ⅔, so that three take as long as two without the `t` |
| `8*4/5` | Four fifths of an eighth note, so that five take as long as four |
| `1*3` | 12, for three whole notes. Any duration can be multiplied by a whole number like this |

Dots, a `t` and a `*` can't be combined. `d=` can have any of them: `d=8t C4 E4 G4`.

Durations are exact, so parts with different fractions meet again however long they go on.

### Ticks

For sound effects, note lengths get in the way: a bigger number is shorter, and seconds have to be worked out. A tick is one beat of the tempo, as long as a quarter note, and a bigger number of them always lasts longer. `T` is a rest in ticks, for every instrument:

```text
distant bell: [bell, t=60 E3 T:3 E3 T:5 E3]
wind chimes: [chime, t=60 6?{ E6 T:0..2 G6 T:0..2 D6 T:0.5..4?1?50 }]
```

- **`t=` is how many ticks there are in a minute.** At `t=60`, a tick is a second, and at `t=120` half of one.
- **`T:4` is four ticks,** and `T:0.5` half of one. It can be 0. `T` alone is one tick, whatever `d=` says.
- **It comes after the note's own duration.** `E3 T:3` is four ticks in all, as `E3` is a quarter note.
- **`T` can be [left to chance](#left-to-chance),** as in `T:1..4`, but `R` can't. How many bars there are can't be told then.
- **[Foley](#foley) and [weather](#weather) have ticks for everything,** as in `slap:0.5`, `rain:10` and `d=2`, because they aren't music. So they have no dots, `t`, `*` or `R`. Without a duration, each takes one tick.

### Staccato

`A4!` plays a short, detached A. `A4!!` plays it even shorter, with a more percussive attack. Both leave the next note exactly where it was. Listen to the gap between the notes in each group of four.

```text
bow strokes: [cello, t=144 d=8 4{ D3 } ! 4{ D3 } !! 4{ D3 } !0 D3:2]
```

| From here on | For one note | How to play |
|---|---|---|
| `!` | `A4!` | Staccato |
| `!!` | `A4!!` | Staccatissimo |
| `!0` | `A4!0` | Normal |

- **Put the mark last**, after any duration, as in `A4:8!`, `(A3 C4 E4):4.!!` or `crash:2!`. A chord takes one mark for all its notes.
- **A mark on its own** lasts until the next one or the end of its braces. In `! A4 B4!0 C5!! D5`, only the B plays normally and the last note goes back to staccato.
- **A tie** keeps the note sounding. Put a mark only on the last note of a tie, as in `A4~ A4!`. Only the second half is shortened. A glide reaches its destination before the player lets go.
- **Every instrument and drum** has its own way of stopping. Fast bowed strings can bounce, a guitar string is muted and a cymbal is choked. The piano's sustain pedal can still let the strings ring.
- **Rests** pass over a setting and can't have a mark of their own. Foley and weather have no staccato.

### Ties

A `~` at the end of a note ties it to the next one, which goes on without being struck: `C4:1~ C4:2` is one note that is held for a whole note and a half.

- **The next note can be another one.** `C4~ E4` changes the pitch and strikes nothing, as a slur does.
- **Chords can be tied too.** Notes that are in both are held. The others change to the new ones, from the highest down. If the second chord has more notes, the rest of them are struck, and if it has fewer, the rest of the old ones end.
- **Settings can come between them,** as in `C4:2~ v=50 C4:2`.
- **A rest, [parts that are played together](#parts-that-are-played-together) or the end can't come after a tie.**

### Glides

On the **piano**, `C4/G4` plays C, D, E, F and G in the time of one note. The hand sweeps over the white keys between the two you write, even if either end is a black key. Try `[piano, t=100 C3/C6~ C6:4]` for a quick glissando that holds the last key. Swap the two ends and hold C3 to sweep down.

On other instruments, `C4/G4` starts at the first pitch and reaches the second at the end of its duration, going through everything in between by as many half steps in each moment. It is struck once, and counts as one note.

```text
siren: [pad, t=120 4{ A4/A5:2~ A5/A4:2~ } A4:4]
```

- **Ties make longer shapes:** `C4:4~ C4/G4:2~ G4:4` holds, glides and holds. The glide has to start at the pitch where the last note ends, and what comes after it has to start where it ended.
- **A glide can't be in a chord.** Write a part for each note: `{ C4/D4:2 | E4/F#4:2 | G4/A4:2 }`.
- **The instruments that are held are best for long glides:** the pad, organ, choir, strings, violin, viola, cello and double bass, and the woodwinds and brass. On other instruments that strike or pluck a single note, a long glide may be too quiet to hear by the end.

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

- **A chord is drums that are hit together,** and `R` and `T` are rests.
- **A duration sets when the next hit comes.** A drum normally rings on. Try `crash crash! crash!!` to hear [two ways to stop it early](#staccato).
- **Repeats, parts and settings work as they do for notes,** but a drum can't be tied or glide.
- **Drums can be in the same sound as other instruments,** with [`i=drums`](#several-instruments).

## Foley

`foley` is for sound effects rather than music. It works like `drums`, but plays real recordings. It has eight:

| Write | For |
|---|---|
| `woodstep` | A footstep in boots on a wooden floor |
| `stonestep` | A footstep in shoes on stone or concrete |
| `slap` | An open hand on skin |
| `dooropen` | A wooden door that is opened: the click of the latch, with no creak |
| `doorshut` | A wooden door that is shut, from gently to a slam |
| `knock` | One knock on a wooden door, from a gentle tap of the knuckles to pounding |
| `eww` | A man who says "eww", from mild distaste to disgust |
| `yuck` | The same man, who says "yuck" |

```text
walking: [foley, t=110 u=6 f=50 10{ woodstep }]
walking past: [foley, t=105 u=6 f=50 p=-80 p~ 11{ stonestep } p=80 stonestep]
slaps: [foley, t=65 u=12 f=50 8{ slap } f=90 slap]
someone comes in: [foley, f=40 dooropen:1.5 doorshut]
someone knocks: [foley, t=200 u=6 f=35 3{ knock }]
disgusted: [foley, t=60 f=60 eww f=80 yuck]
storming out: [foley, t=130 u=6 f=80 5{ woodstep } dooropen:2 f=100 doorshut]
```

Durations are in [ticks](#ticks), and the tempo starts at 60, so a tick is a second. Each step, slap, knock or door takes one unless you say otherwise, so the tempo is how many there are in a minute.

There are several recordings of each, and every hit is one of them, changed a little, so that no two are the same. Two settings are only for foley:

- **The force,** `f=`, is how hard the hits are, from 0 to 100. It starts at 70. A harder one is louder, and also brighter, which a volume can't do. 0 is the gentlest, and not silent.
- **How uneven they are,** `u=`, is how early or late each can be, as a percentage of its duration, from 0 to 50. It starts at 0, which is as exact as a machine. 5 to 15 sounds like a person. The sound as a whole stays as long as it was.

`f~` starts a [ramp](#ramps) of the force. With one of the tempo, they get faster and harder:

```text
breaking into a run: [foley, u=6 t=90 f=30 t~ f~ 14{ woodstep } t=170 f=90 woodstep]
in bursts: [foley, t=170 u=6 f=75 3{ 5{ stonestep } T:4 }]
```

The force alone decides how loud each hit is, whatever else is in the sound. So a gentle one by itself is as quiet as it is next to a hard one, and adding a slap or a door never changes the rest. Hits of the same force are about right next to each other, so `v=` is only for effect, such as steps that go away. If you still want one sound to be louder or softer than the others, give it [a setting of its own](#settings-for-single-sounds). To make the whole sound louder or quieter, use its `volume` in the script.

### Voices

`eww` and `yuck` are voices, and `s=` makes them higher or lower, as the [pitch](SCRIPT_FORMAT.md#pitch) of a sound does. It is in semitones, from -6 to 12, can have decimals, and starts at 0:

```text
three people: [foley, t=70 f=60 s=-3 eww s=2 yuck s=8 eww]
a whole class: [foley, t=150 f=30..90 s=6?3 12?{ eww T:0..0.5 }]
more and more disgusted: [foley, t=50 f=20 s=0 f~ s~ 5{ eww } f=100 s=4 eww]
```

- **Up to about 3 either way** can pass for another man. Around 6 to 9 higher is more like a woman or a child, and 3 to 6 lower a giant.
- **How long each takes stays the same.**
- **It is only for voices.** Steps, slaps, knocks and doors stay as they are, and if nothing in the sound has a voice, `s=` is reported as a mistake.
- **It can be [left to chance](#left-to-chance),** as in `s=-2..2` or `s=0?`, so that each voice gets its own. `s~` starts a [ramp](#ramps) of it.
- **The `pitch` in the script is added to it,** and changes everything in the sound. Doing both sounds a little rougher than one of them.
- **Version 1.7.1 of the app and older ones** report `s=`, `eww` and `yuck` as mistakes.

### Settings for single sounds

With a `/` and the name of a sound after it, `f=`, `v=`, `s=` and `p=` are only for that sound, wherever it comes after that. The others stay as they are:

| Write | Meaning |
|---|---|
| `f=50/slap` | Every slap has force 50, whatever the other `f=` and `f~` say |
| `f=50%/slap` | Every slap has half the force that the others have at that moment, so it follows each `f=` and `f~` |
| `v=50/slap` `v=150%/slap` | The same for the volume |
| `s=4/eww` | The voice of every `eww` is 4 semitones higher |
| `p=-40/knock` | Every knock comes from there |
| `f=60..100/slap` `s=0?/eww` | Each one picks its own, which is [left to chance](#left-to-chance). `f=40..60%/slap` works too. |
| `v=50/slap,knock` | Several sounds, with commas and no blanks |
| `f=/slap` | Slaps have the same force as the others again. `v=/slap`, `s=/slap` and `p=/slap` work in the same way. |

Here the steps get harder, and the knocks with them, but always half as hard. The door is shut at 40, whatever comes before it:

```text
who is there: [foley, t=110 u=6 f=50%/knock f=40/doorshut
  f=40 f~ 6{ woodstep } 2{ knock } 6{ woodstep } 2{ knock } f=100 woodstep doorshut]
```

- **It goes on until it is changed or ended.** In one of several [parts that are played together](#parts-that-are-played-together), it ends with that part. In front of the `{`, it is for all of them.
- **A percentage** can be from 0 to 200, and only `f=` and `v=` can have one. The force never gets above 100, though.
- **A volume** for single sounds can be up to 200, so you can raise a soft sound instead of turning down the rest. Something that is as loud as it can be already, such as a door that is slammed, hardly gets any louder.
- **It is for whole hits.** A plain `v=` also changes what still rings, but `v=50/slap` starts with the next slap.
- **A sound can't have a ramp of its own.** With a percentage it follows that of the others. For anything else, put it in a part of its own.
- **It changes nothing about the other sounds,** including what they leave to chance.
- **Version 1.7.2 of the app and older ones** report these as mistakes.

## Weather

`weather` makes anything from a drizzle to a storm. It has three names in place of notes:

| Write | For |
|---|---|
| `rain` | Rain, for as long as its duration |
| `wind` | Wind, for as long as its duration |
| `thunder` | One thunder, which rolls on for as long as it does, whatever its duration |

The force, `f=`, is how strong each is, from 0 to 100. It starts at 70.

| | Around 10 | Around 50 | Around 95 |
|---|---|---|---|
| `rain` | A drizzle | Steady rain | A downpour |
| `wind` | A breeze | Strong wind | A gale that howls |
| `thunder` | A rumble far away | A clap some way off | Lightning that strikes close by, with a crack |

```text
drizzle: [weather, t=60 f=15 rain:20]
storm: [weather, t=60
  { f=65 rain:24
  | f=50 wind:24
  | T:4 f=40 p=-60 thunder T:7 f=95 p=20 thunder }
]
storm coming: [weather, t=60
  { f=10 f~ rain:40 f=90
  | T:20 f=30 thunder T:11 f=90 thunder }
]
```

- **Durations are in [ticks](#ticks),** as for foley. A tick is a second unless you set the tempo, so `rain:20` is 20 seconds of rain.
- **Rain and wind that repeat have no gap in between,** nor where a loop starts again.
- **`f~` starts a [ramp](#ramps) of the force,** which also works within one long `rain` or `wind`.
- **For thunder at uneven times,** put rests between them that are [left to chance](#left-to-chance), in a part of its own. The app chooses among several recordings, never the same one twice in a row, so no two are the same.
- **A sound is as loud as its force says.** A drizzle by itself is as quiet as it is before a storm. To hear it better, use a higher `volume` in the script.

## Left to chance

Steps, slaps, chimes and thunder that come too regularly sound like a machine. Three things can be a range, with `..` between its ends, and the app picks a value in it, each as likely as any other:

- **A rest in ticks,** for every instrument, as in `T:1..4`, which is from 1 to 4 [ticks](#ticks) long. It can start at 0, so with `T:0..3` there is sometimes hardly any.
- **The force,** for `foley` and `weather`, as in `f=20..90`. Everything after it gets a force of its own, up to the next `f=`.
- **How high [a voice](#voices) is,** for `foley`, in the same way, as in `s=-2..2`.

```text
irregular thunder: [weather, t=60 f=20..90 5?{ thunder T:2..12 }]
restless storm: [weather, t=60
  { f=65 9{ rain:4 }
  | f=30..70 9?{ wind:4 }
  | f=15..95 4?{ T:1..8 thunder } }
]
someone pacing: [foley, t=95 u=8 f=35..60 4?{ 5?{ woodstep } T:1..4 }]
slaps now and then: [foley, t=80 f=40..90 6?{ slap T:0.5..2 }]
```

- **`4{ }` repeats what was picked,** exactly. `6{ slap T:0.5..2 }` is six slaps of the same force, with the same rest after each.
- **`4?{ }`, with a `?` after the count, picks anew each time.** `6?{ slap T:0.5..2 }` is six slaps that differ, at uneven times. That is all that it does, so without a `..` or a `?` in what it repeats, it is the same as `4{ }`. A repeat inside it needs a `?` of its own, as in `4?{ 5?{ woodstep } T:1..4 }`.
- **What makes each hit a little different is always new,** with or without a `?`: how early or late `u=` has it, and which recording is played. So the steps in `6{ woodstep }` aren't all alike.
- **The `loop` of a cue always repeats the whole sound exactly,** even with a `?` in it. If that is noticed, make the sound longer, with a higher count.
- **What is picked is always the same** each time you play or export the script, so what you hear is what you get. For other choices, use [another seed](#other-choices-with-a-seed).
- **How long it all takes is left to chance too.** Where rain has to last until the last thunder, give it some time to spare.
- **A rest like this can't be in a tempo ramp.**

### Mostly near a middle

With a `?` at its end, what is near the middle of a range is picked more often than what is near its ends. Two numbers can come after it, each with a `?` in front: the **spread** and the **skew**.

| Notation | What is picked |
|---|---|
| `f=20..90` | Anything from 20 to 90, each as likely |
| `f=20..90?` | Mostly near 55, which is halfway |
| `f=20..90?10` | The same, with a spread of 10 |
| `f=20..30..90?10` | Mostly near 30, which is the middle here |
| `f=20..30..90?10?50` | The same, but above 30 it goes further, so there is a much harder one now and then |
| `f=50?` `f=50?20` `f=30?10?50` | A force needs no range, and then can be anything from 0 to 100 |
| `s=0?` `s=-3?0.5` | The same for a voice, which can then be anything from -6 to 12, with a spread of 1 if none is given |
| `T:1..5?` | A rest of mostly about 3 ticks |
| `T:1..2..8?1?50` | Mostly about 2 ticks, with a spread of 1, and sometimes much longer |

- **The middle is what is picked most often.** Without one, it is halfway between the ends.
- **The spread is how far from the middle most of them are.** About two thirds are within one spread of it, and nearly all within two. (It is the standard deviation of a normal distribution.) That of a force is a whole number from 1 to 100, that of a voice is in semitones, and that of a rest is in ticks. Without one, it is a fifth of the range, or without a range, 10 for a force and 1 for a voice. If it is large for its range, everything in it is almost as likely.
- **The skew makes one side longer,** and the other shorter. It is from `-100` to `100`: above 0, more are higher or longer than the middle, and some of them by far, and below 0, more are lower or shorter. 50 is a good one to start with. At 100, there is hardly anything on the short side. Without one, both sides are the same. For a skew with the default spread, leave the spread out, as in `f=30??50`.
- **Nothing is ever outside the range.** Give a long side enough room, or most of it is cut off.
- **A rest always needs a range,** so that none is far too long.

```text
slaps, now and then a hard one: [foley, t=90 f=35?8?70 12?{ slap T:0.5..1..4?0.5?50 }]
mostly far thunder: [weather, t=60 f=25?10?60 5?{ thunder T:2..4..12?2?50 }]
```

## Settings

`i=`, `t=`, `k=`, `h=`, `ped=`, `m=`, `r=`, `a=`, `d=`, `v=` and `p=`, `f=` for [foley](#foley) and [weather](#weather), and `u=` and `s=` for foley, hold from where they are until they change, or until the end of the [braces](#settings-in-braces) that they are in. They take no time themselves.

- **The tempo** is any whole number above 0. The [tempo of the sound](SCRIPT_FORMAT.md#tempo) in the script multiplies it.
- **The volume** says how loud it sounds, so 50 is about half as loud. It changes everything that is heard at the time, along with the notes that still ring. The highest one in a sound sets how loud all of it is, except for foley and weather, where the force does: at 100, that is as loud as it can be, and a sound that never goes above 50 is about half as loud. So leave the loudest part at 100, and turn the others down. On the piano, notes at a lower volume are also mellower, as with a softer touch. To make the whole sound louder or quieter, use its `volume` in the script, after the `]`, which can go above 100.
- **The pan** is where the notes are heard. The strength stays the same, wherever that is. A note follows the pan for as long as it is held. After that, what still rings stays where it is if the pan jumps, but goes on moving with a ramp. A mono export has both sides in one, so nothing is lost there, but notes far to one side are a little quieter.

### Key signatures

`k=G` puts the sharp of G major beside the clef in [Score](help/HELP.md#read-a-score). Always write the pitch you want to hear. In `[flute, k=G F#4 F4 F4 F#4]` the first F sharp needs no sign, the next F gets a natural, the next is still natural and the last gets a sharp again.

- **Major** takes a capital letter, a sharp or flat if needed, and an optional `+`. Both `k=Ab` and `k=Ab+` give four flats.
- **Minor** takes a `-` at the end. `k=Ab-` gives seven flats. Keys with up to seven sharps or flats are available. `k=C` or `k=A-` clears them.
- **The name above the signature** uses the musical signs, as in A♭- and F♯. It leaves out the optional `+`. With **Infer keys** on, the score can suggest a missing key. It can also show the form of a minor key in brackets, as in `k=A- [harm.]` for harmonic A minor. Leave the brackets out of the recipe.
- **All parts share the key.** Put it before a group of parallel parts. You can change it without starting a new bar. A key inside a repeat lasts only to the closing brace.
- **The piano in Synthesize** writes new notes with flats in flat keys. Notes you have already written keep their spelling. Changing the key leaves the sound alone.

### Hands and sustain pedal

On two staves, `h=l` puts a part on the lower staff and `h=r` on the upper. This includes rests and whole chords, even when the left hand plays above middle C. `h=auto` lets [Score](help/HELP.md#read-a-score) choose again, as it does at the start. The hand changes nothing in the sound. You can hear either hand on its own by hiding the other staff and choosing **Only what is seen**.

The piano's sustain pedal lets a note ring after its key comes up. Its written length stays the same, so the next note starts on time.

| Write | What happens |
|---|---|
| `ped=on` | Press the pedal and hold it down. |
| `ped=off` | Lift the pedal. This is how the piano starts. |
| `ped=change` | Lift and immediately press again to clear the previous harmony. |
| `ped=bar` | Hold the pedal down and change it at each bar line. |

Each [part](#parts-that-are-played-together) has its own pedal. Here the left hand lets each group of three notes ring together while the right hand plays separate notes.

```text
piano: [piano, m=3/4
  { h=l ped=bar C3 G3 E4 D3 A3 F4
  | h=r E5 R G5 F5 R A5 }
]
```

Put `ped=bar` before the opening brace to give both hands the same pedal. The pedal lifts at the end of a part. A [tie](#ties) keeps a key down even through a change of pedal.

### Time signatures

`m=3/4` says that a bar has three quarter notes. It tells the score, [rubato](#rubato), [accents](#accents) and [sustain pedal](#hands-and-sustain-pedal) where the bars are.

- **The first number is how many beats there are in a bar,** up to 32, and the second how long each is: 2, 4, 8 or 16, as for [durations](#durations).
- **The first bar starts at the `m=`,** so notes that lead into it go in front: `G4 m=3/4 C5 E5 G5`. Without any `m=`, the bars are of 4/4, from the start.
- **It is for all the parts,** so it can't be in one of those that are played together, but goes in front of the `{`. It also can't be between a `t~` and its `t=`.
- **Bars don't have to be full,** and there is nothing to write between them. In the app, **Synthesize…** says how many there are, so if some notes are too long or too short, you can tell.

### Rubato

Without it, every note is exactly on the beat, which can sound like a machine. With rubato, the beat gives way as a player's does: each phrase starts a little slowly, moves on in its middle and slows down at its end.

```text
waltz: [piano, t=100 m=3/4 r=70/4 a=50
  { v=50 8{ C3 (E3 G3) (E3 G3) }
  | v=90 E4:2 G4 C5:2. B4:2 A4 G4:2. F4:2 A4 G4:2 E4 D4:2 G3 C4:2. }
]
```

- **The first number is how much,** from 0 to 200. 30 to 70 sounds natural, and 100 is about as far as a player would go: the beat is then 35% longer at the very end of a phrase. 200 is twice that. `r=0` ends it.
- **The second is how many bars a phrase has,** and is always needed. Most music has phrases of 4 or 8. Choose what fits it, or it slows down in the wrong places.
- **The first phrase starts at the `r=`,** and the others follow on from it. Put any notes that lead into the first phrase in front of the `r=`.
- **A whole phrase takes as long as it would without rubato.** If the notes end in the middle of one, they don't slow down.
- **Parts that are played together stay together,** so `r=` can't be in one of them, but goes in front of the `{`. If the longest part sets its own tempo, a new bar and a new phrase start after the `}`.
- **Sounds that are played together stay together too,** if they have the same tempo, time signature and rubato. So a drum machine can follow a piano.
- **It works with any tempo, and with tempo ramps,** but `r=` can't be between a `t~` and its `t=`.

### Accents

Without them, every note is about as strong as the others. `a=50` stresses the beats that matter, by making the other notes softer:

```text
oompah: [guitar, t=120
  { a=40/1,3 C3 G2 C3 G2 C3:1
  | a=70/2,4 R (E3 G3 C4) R (E3 G3 C4) R:1 }
]
```

- **The number is how much softer the others are,** from 0 to 100, where they sound half as loud. On the piano, they are also mellower. `a=0` ends it.
- **By itself, it follows the [time signature](#time-signatures).** The first beat of each bar is stressed. So is the third in 4/4, but half as much, and the fourth in 6/8, as well as the seventh in 9/8, and the seventh and the tenth in 12/8.
- **After a `/`, you can say which beats instead,** with commas and no blanks: `a=50/2,4` is the backbeat of rock and jazz. Beats are counted as the time signature does, so there are six in 6/8.
- **`&` is halfway to the next beat,** so `a=50/&` stresses every offbeat, as in ska, and `a=50/1,2&,4` a rhythm of its own.
- **Only notes that start right there are stressed.** One that is tied to a note before it isn't struck, so it can't be.
- **Each part can have its own,** unlike the key signature, the time signature and the rubato.
- **Drums can have accents too.** Foley and weather have their [force](#foley) instead.

### Settings in braces

Whatever is set between a `{` and its `}` is only for what is in there. After the `}`, everything is as it was before the `{`:

```text
answer: [harp, C4 E4 { i=flute v=60 d=8 G4 A4 G4 E4 } C4:2]
```

The last note is a harp again, at full volume.

- **This is so for all braces:** those that are played once, as here, [repeats](#repeats), each time that they are played, and each of the [parts that are played together](#parts-that-are-played-together).
- **A ramp has to end in the braces that it starts in,** and one that goes on around them can't be ended in there.
- **A tie can go on past the `}`** of braces without a `|`, unless another instrument plays after it.
- **The volume is for all that is heard at the time,** so when it goes back after a `}`, notes from in there that still ring get louder or softer too. Parts that are played together each have a volume of their own.
- **After a time signature or a rubato in braces,** the one from before starts again with a new bar or phrase.
- **Version 1.7.2 of the app and older ones** report braces with neither a number nor a `|` as a mistake, and there, settings in a repeat went on after it.

### Ramps

`v~` has the volume change evenly from there to the next `v=`, `t~` the tempo to the next `t=`, `p~` the pan to the next `p=`, `f~` the [force](#foley) to the next `f=`, and `s~` the pitch of [voices](#voices) to the next `s=`:

```text
crescendo: [harp, d=8 v=20 v~ C4 D4 E4 F4 G4 A4 B4 v=100 C5:2]
passing by: [pad, p=-100 v=0
  p~ v~ A4/A5:1~ p=0 v=100
  p~ v~ A5/A4:1 p=100 v=0
]
```

- **It goes on through notes that are held,** and doesn't only change from one to the next.
- **It needs an end,** with at least one note or rest before that, and in the same braces.
- **Ramps of the volume, the tempo, the pan, the force and the voices can overlap,** but not two of the same.
- **The volume, the pan, the force and the voices change evenly in time, and the tempo from beat to beat.**

## Repeats

A number right in front of a `{`, without a blank, plays what is in the braces that many times:

```text
arpeggio: [harp, t=140 d=8 4{ C4 E4 G4 C5 } C5:1]
```

- **Each time starts with the settings from in front of the braces,** and so does what comes after them, as [in all braces](#settings-in-braces). In `3{ C4 d=8 D4 } E4`, all the C4s and the E4 are quarter notes.
- **A ramp can go on around it:** `v=0 v~ 4{ C4 E4 } v=100` is one crescendo, and `4{ v=0 v~ C4:2 v=100 }` is four.
- **A tie can cross its ends,** wherever it could if the notes were written out.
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

## Other choices with a seed

A lot in a sound is random: everything that is [left to chance](#left-to-chance), which recording of a step is played, how the wind rises and falls, and how hard each string is plucked. It is the same each time that the sound is played. `seed=` and a whole number of up to 9 digits gives other choices, which are also the same each time, on every computer:

```text
slaps now and then: [foley, seed=42 t=80 f=40..90 6?{ slap T:0.5..2 }]
gale: [wind, seed=7]
```

- **It goes right after the comma,** before everything else.
- **The numbers mean nothing by themselves.** 43 is no closer to 42 than any other.
- **How much it changes depends on the sound.** What is left to chance changes the most, which can also make the sound longer or shorter. Foley, weather, `wind`, `static` and `drone` are plainly different too. The rest, which are `surf`, `phone` and instruments with nothing left to chance, have only minor randomness, so you may not hear any difference.
- **In the app, Regenerate picks one for you,** but doesn't add one to a sound with only minor randomness. You can still type one there.
- **`monitor`, `ringing`, `heartbeat` and `morse`** have nothing random at all, so they can't have a seed.
- **Version 1.5.0 of the app and older ones** report a seed as a mistake.

## Several instruments

The name in front of the comma is the instrument that the notes start with. `i=` goes on with another one, so a whole band can be in one sound:

```text
band: [piano, t=112 d=8 m=4/4 r=30/4
  { v=80 C3:1 G2:1
  | C5 E5 G5 E5 D5:2 R:2
  | i=drums v=60 2{ kick hat snare hat kick hat snare open } }
]
```

- **It works like the other settings:** it holds until it changes, and in one of the [parts that are played together](#parts-that-are-played-together), it is only for that part. So put it at the start of a part to hear both at once.
- **All the instruments can be mixed,** and so can `drums`. A name with a blank has a hyphen in its place: `i=music-box` and `i=choir-ooh`. Capitals matter here.
- **`i=default` goes back to the instrument in front of the comma,** as in `[harp, C4 i=cello D3 i=default E4]`, whichever that is. Version 1.7.2 of the app and older ones report it as a mistake.
- **After `i=drums`,** the notes are the [names of drums](#drums), up to the next `i=` or the end of the part.
- **Balance them with the volume.** At the same `v=`, each is about as loud as the others, just as if they were separate sounds. Leave the loudest at 100, and turn down the rest.
- **The tempo, the key signature, the time signature and the rubato** go in front of the `{`, once for all of them.
- **A note can't be tied to one of another instrument.**
- **Foley and weather can't be mixed in.** Play either and the music as two sounds, the first of them [`under`](SCRIPT_FORMAT.md#several-sounds-at-once) the script.

### No default instrument

With `music` in front of the comma, there is no instrument to start with, and each one is named where it starts:

```text
duet: [music, t=100
  { i=piano C3:1 G2:1
  | i=flute C5 E5 G5 E5 D5:2 R:2 }
]
```

- **Every note needs an `i=` that applies to it,** by the same rules as for any other setting. `[music, D3]` is a mistake, and so is a note after the `}` above, as an `i=` in braces is only for what is in there. Write `[music, i=piano D3]` or `[piano, D3]`, which sound exactly the same.
- **Rests need none,** as nothing plays them.
- **`i=default` is a mistake here,** as there is none to go back to.
- **An `i=` that names the instrument that plays anyway** isn't needed, but isn't a mistake either, as in `[cello, i=cello D3]`.
- **Version 1.7.2 of the app and older ones** report `music` as a mistake.

## Limits

- A sound can have at most 1,000 notes, counting each note of a chord and everything that repeats. A note that is tied to a different one counts as two.
- It can be at most 120 seconds long.
- When a cue has a `loop`, the notes repeat without a gap, and the last ones ring on over the start. Add a rest at the end if you want some silence there.

---

End of MUSIC_NOTATION.md
