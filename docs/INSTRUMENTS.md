# Instruments and synthesized sounds

What each sound that script2audio can make by itself sounds like, how it behaves, and what it is good for. It is for choosing one without hearing it, such as when an AI agent writes a script, and for getting the most out of it.

[Synthesized sounds](SCRIPT_FORMAT.md#synthesized-sounds) says how to write one in a script, and [Musical notation](MUSIC_NOTATION.md) how to write its notes. Open [synthesized_music.s2a](example/synthesized_music.s2a) for the instruments and drums or [synthesized_sound_effects.s2a](example/synthesized_sound_effects.s2a) for the other sounds.

## Two kinds of instruments

The descriptions and times below are for normal playing. [Staccato and staccatissimo](MUSIC_NOTATION.md#staccato) shorten individual notes or whole passages on every instrument and drum. Try `[trumpet, t=144 d=8 4{ G4 } ! 4{ G4 } !! 4{ G4 }]` to hear the difference in the attack as well as the length.

**Struck or plucked:** harp, piano, music box, bell, chime, guitar, marimba, timpani, drums and foley.

- A note is loudest as it starts, and dies away by itself. Its duration says when the next note comes, and not how long it is heard.
- The piano's dampers stop a note when its key comes up, unless the [sustain pedal](MUSIC_NOTATION.md#hands-and-sustain-pedal) is down or the note is high enough to have no damper.
- Notes ring on over the ones after them. That suits notes that go together, such as those of a chord. For low notes that don't, leave more time between them.
- To keep a sound going, repeat short notes: `t=100 16{ D2:32 }` is a roll on the timpani.
- A volume that rises over a single long note does little, as the note is dying away. Let it rise over many short ones.

**Held:** pad, flute, clarinet, oboe, bassoon, trumpet, horn, trombone, tuba, organ, choir, choir ooh, strings, violin, viola, cello and double bass.

- A note goes on for exactly as long as its duration, and then fades. So these can fill any length of time, and swell: `v=0 v~ C4:1 v=100`.
- They start more slowly, so fast notes run together, most of all on the choir. For a clear rhythm, use something struck.
- Tie notes for a smooth line that isn't started again at each note: `C5~ D5~ E5:2`.
- Notes that aren't tied each start again, even if they are the same. The brass and the woodwinds with a reed also stop a moment before the next note, as a player's tongue does, so notes that repeat are clear. For short, light notes try `6{ Eb4:8! }`.

## The instruments at a glance

The best range is where each sounds the most like itself. All of them can play from `C2` to `C7`, except that the piano goes from `A0` to `C8`, the violin from `G3` to `E7`, the viola from `C3` to `G6`, the cello from `C2` to `A5`, the double bass from `E1` to `G4`, the trumpet from `E3` to `Eb6`, and the timpani from `C2` to `C4`. The last column is about how long a short note is still heard, at `C3`, `C4` and `C5`, with the echo of the room. For a held instrument and the piano, that is counted from the end of the note.

| Instrument | Kind | Best range | Start | Heard for, in seconds |
|---|---|---|---|---|
| `harp` | Plucked | C3 to C6 | At once | 4.4, 3.5, 2.7 |
| `piano` | Struck | A0 to C8 | At once | 1 |
| `music box` | Plucked | C5 to C7 | At once | 3.5, 2.9, 2.0 |
| `bell` | Struck | C3 to C5 | At once | 7.7, 5.4, 4.4 |
| `chime` | Struck | C4 to C6 | At once | 1.8, 2.1, 2.1 |
| `guitar` | Plucked | E2 to E5 | At once | 2.7, 2.1, 1.6 |
| `marimba` | Struck | C3 to C6 | At once | 2.2, 1.4, 1.0 |
| `timpani` | Struck | C2 to C4 | At once | 2.1, 2.0 (`C3`, `C4`) |
| `pad` | Held | C3 to C5 | Slow, about half a second | 2 |
| `flute` | Held | C4 to C6 | Quick | 1.5 |
| `clarinet` | Held | D3 to C6 | Quick | 0.6 |
| `oboe` | Held | C4 to C6 | Quick | 0.6 |
| `bassoon` | Held | C2 to C4 | Quick | 0.6 |
| `trumpet` | Held | F3 to C6 | Quick | 0.6 |
| `horn` | Held | C3 to F5 | Quick | 0.6 |
| `trombone` | Held | E2 to C5 | Quick | 0.6 |
| `tuba` | Held | C2 to C4 | Quick | 0.6 |
| `organ` | Held | C2 to C6 | Quick | 4.5 |
| `choir` | Held | C3 to G5 | Soft, about a quarter of a second | 3 |
| `choir ooh` | Held | C3 to G5 | Soft, about a quarter of a second | 3 |
| `strings` | Held | C2 to C6 | Soft, about a sixth of a second | 2 |
| `violin` | Held | G3 to E7 | Quick | 0.8 |
| `viola` | Held | C3 to C6 | Quick | 0.8 |
| `cello` | Held | C2 to A4 | Quick | 1.3 |
| `double bass` | Held | E1 to D3 | Quick | 0.5 |

## Each instrument

### harp

Bright strings that ring into each other in a medium-sized room. Rising notes or a broken chord make a sting, a dream or a change of scene. Low notes add warmth under a tune.

`[harp, t=160 C4 E4 G4 C5:2.]`

### piano

Recordings of a real Yamaha grand piano, close by and with little echo, so that each note is distinct. It has all 88 keys, from `A0` to `C8`, so it goes lower and higher than any other instrument. It suits almost any mood, from a lonely tune to a grand ending, and a scene where somebody plays one. With `m=3/4 ped=bar G5 F#5 C#5` the three notes ring together until the bar line. That suits slow, tender music, and fast music is clearer without it. The highest notes, from F6 up, ring on for two or three seconds in any case, as those of a real piano do. For a glissando, `C3/C6` sweeps up the white keys and `C6/C3` sweeps down. The hand plays more firmly at the top, speeding up on the way up and easing off on the way down. The timing and touch vary a little with each pass. Quick notes are played with a lighter touch and overlap a little, as a pianist would. A lower `v=` is a softer touch, and so mellower as well as quieter: play the accompaniment at 40 to 60 and the tune at 80 to 100. Keep chords below about C3 open, such as `(C2 G2 C3)`, or they sound muddy.

To hear what it can do, open [synthesized_music.s2a](example/synthesized_music.s2a) in the app, and go to **Piano pieces**.

`[piano, t=84 { v=60 C3:1 | v=60 d=8 R G3 C4 E4 | v=90 G4:2. E4:4 } (C3 G3 C4 E4 C5):1]`

### music box

Small, clear and metallic, with a click at the start of each note. It suggests childhood, memory, or something eerie if the tune is slow or in a minor key. Below C5 it stops sounding like a music box.

`[music box, t=90 A5 C6:2 D6 E6:4. F6:8 E6:2]`

### bell

A big church bell in a large space. Its tones clash a little, as a real bell's do, so chords and fast tunes sound muddy. One note at a time, a second or more apart, is best. E3 is a good note for a bell that tolls.

`[bell, t=60 d=2 E3 E3 E3]`

### chime

Soft metal bars, with little echo. Two falling notes are a doorbell, and three or four an announcement in a station or a shop.

`[chime, t=90 E5 C5:2]`

### guitar

A nylon-string guitar, close and warm. Single notes ring on, for fingerpicking. A chord is strummed from the lowest note up and stops at the end of its duration, so short chords make a rhythm. Chords of four to six notes between E2 and E5 sound the most natural, such as `(C3 E3 G3 C4 E4)`, `(G2 B2 D3 G3 B3 G4)` and `(A2 E3 A3 C4 E4)`.

`[guitar, t=92 { A2:1 | d=8 R E3 A3 C4 E4 C4 A3 E3 }]`

### marimba

Warm wooden bars that fade quickly, so fast tunes stay clear. It is light, playful or curious, and suits sneaking about, a puzzle or a comic moment. Repeat notes quickly for a roll.

`[marimba, t=132 d=8 C5 E5 G5 E5 A5 G5 E5 C5]`

### timpani

Recordings of real kettledrums, with a deep, clear pitch, from `C2` to `C4`. One hit marks a shock or an ending. A roll that gets louder builds up to one. Two notes a fourth apart, such as `C3 G2`, are a march or a fanfare. A lower `v=` is a softer stroke, and so mellower as well as quieter. For a roll, repeat notes that take a tenth of a second or less, such as `:32` at `t=100`: those are played with lighter strokes that run into each other, and slower ones as separate hits. Small speakers play the lowest notes weakly.

`[timpani, t=100 v=15 v~ 32{ D2:32 } v=100 D2:1]`

### pad

Smooth, wide and electronic, with no beat of its own. It is the most neutral one to put under words. Use slow chords of three or four notes.

`[pad, t=60 d=1 (A3 C4 E4) (F3 A3 C4) (C3 G3 E4)]`

### flute

One flute, with breath and a vibrato that comes in on longer notes. It is lonely, pastoral or gentle. Write a single tune for it, as chords are several flutes. The higher the note, the purer it sounds.

`[flute, t=76 E5:4. D5:8 E5:8 G5:8 A5:2]`

### clarinet, oboe and bassoon

One player each, close by and with little echo. A note that lasts about a second or more swells gently, with a vibrato that grows as it does, and recedes, as a breath does. At the end of a phrase it fades away, so put a rest there, and make the last note long enough to hear that. As on the flute, write a single tune, as a chord is several players, and tie notes to play them in one breath.

- `clarinet` is hollow and smooth, with a light vibrato on sustained notes. Below about C4 it is dark and woody, and above C5 clear and bright. It is wistful when slow, and sly or playful when quick.
- `oboe` is thin, nasal and plaintive, with a vibrato on longer notes. It is heard over anything else, so it suits a tune over chords, a shepherd, or the East. Below C4 it gets harsh.
- `bassoon` is low and dry. Short notes with rests between them are a clumsy walk or a grumpy old man, and long ones are grave. Its low notes buzz, as a real one's do.

`[clarinet, t=92 d=8 D4 F4 A4 D5 C5:4 A4:4 G4 A4 G4 F4 D4:2]`

`[oboe, t=66 A4:4. B4:8 C5:4 E5:4 D5:2 B4:2 A4:1]`

`[bassoon, t=108 d=8 C3 R E3 R G3 E3 C3 R G2:4 C3:4]`

### trumpet, horn, trombone and tuba

One player for each note, so a chord is a brass section. Each short note starts with a little push that is brighter than the rest of it, and so do repeated notes, which makes rhythms clear. One that lasts about a second or more swells instead, with a little vibrato, and recedes, or fades away if a rest comes after it. The horn, the trombone and the tuba are blown moderately hard and not blared, so a `v=` makes them quieter but not mellower. On the trumpet it does both.

- `trumpet` plays recordings of a real one, from `E3` to `Eb6`. How hard it is blown makes the most difference. At a `v=` of 80 to 100 it is bright and bold: a fanfare, a signal, a king who arrives. At 30 to 50 it is mellow, for one lonely tune at night. A note that swells, as in `v=10 v~ C5:1 v=100`, opens up from one to the other. Chords of three notes in the octave above C4 are the most like a fanfare.
- `horn` is a French horn, round and dark, as if from far away. It is noble, and suits a hunt, a wide landscape or a farewell. Chords of three or four between C3 and C5 are warm, and go under words better than the other brass.
- `trombone` is broad and heavy. A tie between two different notes slides from one to the other, more slowly than on the others. Low chords are solemn or threatening.
- `tuba` is the lowest, round and weighty. Use it for the bass under the others, or alone for something big and slow, or comical. Small speakers play its lowest notes weakly.

`[trumpet, t=120 d=8 G4 G4 G4 C5:4. G4 C5 E5 (C5 E5 G5):2]`

`[horn, t=72 F3:4 C4:2. A3:4 C4:4 (F3 A3 C4 F4):1]`

`[trombone, t=80 A2:2 F3:2 D3:4~ E3:4~ F3:1]`

`[tuba, t=100 C2 G2 C2 G2 F2 C3 G2:2]`

### organ

A pipe organ in a big church, whose echo goes on for seconds. Each note also sounds an octave below and several above, so chords are huge. It suits a church, a wedding, a funeral or gothic horror. Leave about 4 seconds for the echo before words that have to be clear.

`[organ, t=72 d=2 (C3 E4 G4 C5) (F2 F4 A4 C5) (G2 D4 G4 B4) (C3 E4 G4 C5)]`

### choir and choir ooh

About nine singers for each note, on one vowel and without words. Notes below about G3 are men, and those above become women. `choir` sings an open "aah", which is grand, holy or awed. `choir ooh` is darker and softer, and stays further behind words. Chords of three or four notes, at a tempo of 50 to 80 with half or whole notes, sound the best. Fast notes blur.

`[choir, t=66 d=2 (C3 G3 E4) (F3 A3 F4) (G3 B3 D4) (C3 G3 E4)]`

### strings

A string section, with about nine players for each note: basses and cellos below about C3, and violins higher up. It is the most dramatic one. Let slow chords swell for emotion, hold one low note for dread, and repeat short low notes for suspense. It is a section, and doesn't sound like a single violin.

`[strings, t=60 v=10 v~ (D3 A3 D4 F4):1 v=100 (C#3 A3 E4 G4):2]`

### violin

Recordings of a real violin, close by, with one player. It sings, so it suits a tune that is tender, longing or joyful, alone or over a `piano`, and a quick one can be a folk dance. Its lowest notes, up to about `C#4`, are dark and rich, and those above about `C6` thin and brilliant. It goes from `G3` to `E7`. Notes get vibrato as soon as they start, except for the quickest.

It is bowed as the `cello` is, below: tied notes are slurred in one stroke of the bow, and each other note gets a stroke of its own.

`[violin, t=66 v=60 d=8 F#4~ G4~ A4 B4:4.~ A4 B4~ E5~ D5~ B4 A4~ G4 E4:4.]`

### viola

Recordings of a real viola, close by, with one player. It is darker and more inward than the `violin`, which suits a tune that is sad, thoughtful or lonely, or a second voice under a violin. Its lowest notes, up to about `F#3`, are its own: dark and a little rough. It goes from `C3` to `G6`, and is at its best below about `C6`. Notes get vibrato as soon as they start, except for the quickest.

It is bowed as the `cello` is, below.

`[viola, t=66 v=60 d=8 B3~ C4~ D4 E4:4.~ D4 E4~ A4~ G4~ E4 D4~ C4 A3:4.]`

### cello

Recordings of a real cello, close by, with one player. It is the nearest to a human voice, so it suits a slow tune that is sad, tender or noble, alone or over a `piano`. Its lowest notes are dark and rough, and the ones above about `A4` intense, with a wide vibrato. It goes from `C2` to `A5`. Long notes get vibrato.

How the notes are tied matters more than for any other instrument. Each note that isn't tied to the last one gets a stroke of the bow of its own, with a bite at its start. Tied notes are slurred, in one stroke, as in `C4~ D4~ E4`. Mix both, as cellists do. A glide, such as `D3/A3`, is a finger that slides up the string. A higher `v=` also makes the tone harder and brighter. One note at a time sounds the most natural, as a cellist can't hold down a chord.

As on a real one, an open string rings on when the bow goes on to a higher string in a slur, which holds a broken chord together. The open strings are `C2`, `G2`, `D3` and `A3` on the cello, an octave higher on the viola, `G3`, `D4`, `A4` and `E5` on the violin, and `E1`, `A1`, `D2` and `G2` on the double bass. So `G2~ D3~ B3` rings, and `A2~ E3~ C4` doesn't.

`[cello, t=76 v=62 G4:4.~ F#4:4.~ B3:4. E4:4.~ D4:4.~ G3:4. A3:4.~ B3:8~ C4:2.]`

### double bass

Recordings of a real double bass, close by, with one player and a bow. It is deep, dark and heavy. Hold one low note that swells for dread, or let it walk slowly for something sad or solemn. It is also good under a `cello` or a `piano`. Notes are written as they sound, and not an octave higher, as in printed music for the bass. The ones below about `C2` are more felt than heard, and small speakers hardly play them, so don't put anything that matters only there. It goes from `E1` to `G4`.

It is bowed as the `cello` is, above.

To hear what the four of them can do, alone, with a piano and together, open [synthesized_music.s2a](example/synthesized_music.s2a) in the app, and go to **Strings alone**, near the end.

`[double bass, t=54 v=30 v~ E1:1~ v=95 E1:2 v~ F1:4 E1:4 v=40 E1:1]`

## Drums

`drums` is a drum machine with the [names of drums](MUSIC_NOTATION.md#drums) in place of notes. It sounds like one, and not like a drummer in a room. A drum isn't quieter because another is hit with it. Use `!` for a tighter sound or `!!` for a very short hit. Try `[drums, t=96 (kick open)! snare!! kick crash!]`.

| Drum | Sounds like | Dies away in about |
|---|---|---|
| `kick` | A deep thump with a click | 0.7 seconds |
| `snare` | A crack with a rattle | 0.5 seconds |
| `hat` | A short tick | 0.3 seconds |
| `open` | The same cymbals, hissing on | 0.5 seconds |
| `clap` | A few hands at once | 0.6 seconds |
| `high` `mid` `low` | Toms that drop in pitch, for fills | 0.7 to 0.8 seconds |
| `ride` | A clear ping, to keep time on | 1.2 seconds |
| `crash` | A big splash, for the first beat after a fill | 1.7 seconds |

In most beats, the kick is on the first and third quarter notes, the snare on the second and fourth, and the hat on every eighth. These are all one bar:

```text
rock: [drums, t=112 d=8 4{ (kick hat) hat (snare hat) hat (kick hat) kick (snare hat) hat }]
dance: [drums, t=124 d=8 4{ kick open (kick clap) open kick open (kick clap) open }]
march: [drums, t=110 d=8 4{ snare snare:16 snare:16 snare snare kick snare (kick snare) R }]
fill: [drums, t=120 d=16 high high high high mid mid mid mid low low low low (kick crash):4]
```

## Foley

`foley` has [footsteps, slaps, doors, knocks and two voices](MUSIC_NOTATION.md#foley) in place of notes, and is made from recordings. There are several of each, from soft to hard, and every hit is one of them, a little higher or lower, brighter or duller. So a long row of them doesn't sound like one recording that repeats. It has `woodstep`, a boot on a wooden floor, with a hollow knock, and `stonestep`, a shoe on stone or concrete, hard and dry. Its `slap` is an open hand on bare skin, a bright, sharp crack that starts at once and is gone in about a third of a second, with no voice in it. `dooropen` and `doorshut` are an ordinary wooden door inside a house, without a creak, a key or a knock. Opening it is the click and rattle of the latch as the door comes free. Shutting it is the latch and then a thump. Each lasts about a second. `knock` is one knock on a wooden door, short and dry: knuckles up to a force of about 50, then heavier and heavier, and from about 90 a fist that pounds, on a door that booms a little. `eww` and `yuck` are a man who is disgusted. An `eww` falls from high to low and lasts 0.6 to 1 second. A `yuck` lasts about 0.6 seconds, and ends with a hard k.

- **The force,** `f=`, makes the most difference. About 30 is somebody creeping, 50 is walking, and 90 is stamping. A slap is a light tap below 30, firm from about 60, and a loud crack from 80. A door is closed with care below 20, as usual at about 40, firmly at 60 to 70, and slammed from 90. However hard it is opened, it is never as loud as when it is slammed. A knock is timid below 20, polite at about 35, firm at 65, and pounding from 90.
- **Set `u=` from 4 to 8,** or 8 to 15 for slaps, or it sounds like a machine.
- **The tempo is the number of steps or slaps in a minute,** as each takes one [tick](MUSIC_NOTATION.md#ticks). About 80 is a stroll, 110 is an ordinary walk, 130 is a hurry, and 170 or more is a run. Slaps are slow at 45, steady at 65 and quick from 150.
- **Knocks are quicker than steps:** three at `t=200` are a polite visitor, five at `t=250` somebody insistent, and seven at `t=290` the police. Slow ones, at `t=80`, are ominous. One from another room only needs a lower `volume`.
- **A voice** is mildly put off at a force of about 20, and revolted at 90. `s=` makes it higher or lower, for [somebody else](MUSIC_NOTATION.md#voices). For several people, give each a pitch of their own.
- **Leave a door time:** write `dooropen:1.5` or more before what comes next, or it is shut while it still opens. To have words in between, use a sound for each.
- **A ramp of the pan** has them cross the room, and one of the volume has them come or go.
- **For a long walk, write more steps** rather than looping a few, as a loop repeats them exactly. With `f=40..60 30?{ woodstep }`, each step has a force of its own, [left to chance](MUSIC_NOTATION.md#left-to-chance).

```text
walking: [foley, t=110 u=6 f=50 10{ woodstep }]
pacing, then a stop: [foley, t=85 u=8 f=45 6{ woodstep } T f=60 woodstep]
walking past: [foley, t=105 u=6 f=50 p=-80 p~ 11{ stonestep } p=80 stonestep]
going away: [foley, t=110 u=6 f=50 v~ 14{ stonestep } v=5 stonestep]
running: [foley, t=175 u=5 f=85 16{ stonestep }]
someone pacing: [foley, t=95 u=8 f=35..60 4?{ 5?{ woodstep } T:1..4 }]
one slap: [foley, t=120 f=90 slap]
a row of slaps: [foley, t=65 u=10 f=65 8{ slap }]
the door opens: [foley, f=40 dooropen]
sneaking out: [foley, f=5 dooropen:3 doorshut]
slammed: [foley, f=100 doorshut]
a visitor: [foley, t=200 u=6 f=35 3{ knock }]
pounding: [foley, t=290 u=7 f=100 7{ knock }]
disgusted: [foley, t=60 f=60 eww f=80 yuck]
a whole class: [foley, t=150 f=30..90 s=6?3 12?{ eww T:0..0.5 }]
someone comes to the door: [foley, u=6 t=105 f=45 5{ woodstep } T t=200 3{ knock } t=60 T:1.5 f=40 dooropen]
```

## Weather

`weather` has [rain, wind and thunder](MUSIC_NOTATION.md#weather) in place of notes. Rain and wind are held for their durations, in [ticks](MUSIC_NOTATION.md#ticks), which are seconds at `t=60`, and go on without a gap when they repeat. Each `thunder` is a real recording, which lasts 4 to 14 seconds, whatever its duration.

| Force | `rain` | `wind` | `thunder` |
|---|---|---|---|
| 0 to 20 | A drizzle, with drops that are heard one by one | A breeze | A low, long rumble, miles away |
| 30 to 60 | Steady rain | Wind that rises and falls in gusts | A clap with a roll, some way off |
| 70 to 100 | A downpour, with a low wash under it | A gale that howls | A strike close by: a sharp crack, and then a roll |

- **The force decides how loud it is too.** From the weakest to the strongest, rain rises by about 22 decibels. A drizzle is quiet even at full volume, so it may need a higher `volume` in the script.
- **Rain and wind vary by themselves,** so a steady force is enough for a scene. A ramp is for weather that changes.
- **Rain sounds fullest with a little wind,** at a lower force than the rain.
- **Give thunder a part of its own,** with rests and forces that are [left to chance](MUSIC_NOTATION.md#left-to-chance), as in `f=15..90 4?{ thunder T:2..12 }`, so that it isn't regular.
- **Under a scene, use 40 seconds or more with a `loop`.** The loop repeats exactly, so the thunder comes back at the same moments, and the longer the sound is, the less that is noticed. Rests and forces in a `?{ }` make a long one easy to write. Where the story needs a thunder at one moment, play it in a cue of its own.

```text
drizzle: [weather, t=60 f=15 rain:24]
steady rain: [weather, t=60 { f=45 rain:32 | f=20 wind:32 }]
downpour: [weather, t=60 f=95 rain:24]
gale: [weather, t=60 f=90 wind:24]
far thunder: [weather, f=10 thunder]
lightning: [weather, f=95 thunder]
storm to loop: [weather, t=60
  { f=65 9{ rain:4 }
  | f=30..70 9?{ wind:4 }
  | f=15..95 4?{ T:1..8 thunder } }
]
far thunder, now and then close: [weather, t=60 f=25?12?60 5?{ T:2..4..14?2?60 thunder }]
storm: [weather, t=60
  { f=65 rain:24
  | f=50 wind:24
  | T:4 f=40 p=-60 thunder T:7 f=95 p=20 thunder }
]
```

## Sounds without notes

These only have a name, except for `morse`, which is followed by the words to send. All can be looped without a gap. In the **Synthesize…** dialog, they are the **Simple effects**.

| Sound | What is heard | Lasts, in seconds |
|---|---|---|
| `[wind]` | Wind outdoors that rises and falls, with a faint whistle | 24 |
| `[surf]` | Waves that break on a beach and draw back | 27 |
| `[static]` | Hiss and crackle between radio stations | 12 |
| `[drone]` | A low, uneasy hum, for dread | 20 |
| `[heartbeat]` | Six beats of a heart, from inside, at 68 a minute | 5.5 |
| `[monitor]` | Four beeps of a heart monitor, at 67 a minute | 3.6 |
| `[phone]` | Two rings of an old telephone bell, in the room | 5.2 |
| `[ringing]` | One ring, as the caller hears it in North America. A loop adds 4 seconds of silence after each. | 2 |
| `[morse, SOS]` | Beeps. The words set how long it takes. | 2.9 for SOS |

`wind`, `surf`, `static`, `drone` and `phone` can have a [seed](MUSIC_NOTATION.md#other-choices-with-a-seed), as in `[wind, seed=42]`, for another variation. That of `surf` and `phone` is hardly different.

## How loud they are

At the same volume, all the instruments and the drums sound about equally loud. A drum part that has one hit much louder than the rest, such as a last `(kick crash)` after a ride, is quieter. `wind`, `surf`, `static` and `drone` are quieter already, as they go under words. `ringing` is the loudest by far, so turn it down.

Everything is made as loud as it can be at `v=100`, except for `foley` and `weather`, which are as loud as their force says. So for music under a voice, start at `volume=25` to `volume=35` for the sound in the script. High and busy notes get in the way of words more than low and slow ones. The `v=` in the notes is for how loud some are next to the others, so leave the loudest at 100. If all of them are lower, the whole sound is quieter.

## Choosing one

| For | Try |
|---|---|
| A change of scene | `harp`, a few rising notes |
| Tenderness or sadness | `piano`, `guitar`, `flute`, `oboe`, `violin`, `viola`, `cello`, or slow `strings` |
| A fanfare, a king or an army | `trumpet`, with `timpani` |
| Something noble, or a wide landscape | `horn` |
| A threat | low `trombone` chords, or `tuba` |
| Memory or childhood | `music box` |
| Suspense | `strings`, short low notes that repeat, or `drone` |
| A shock | `timpani`, one hit, or `(kick crash)` on `drums` |
| Awe or something holy | `choir` or `organ` |
| Mystery or a ghost | `choir ooh`, or slow notes on `music box` |
| Comedy or sneaking about | `marimba`, `bassoon` or `clarinet` |
| A neutral mood under words | `pad` |
| Energy | `drums` |
| Footsteps on wood or stone | `foley`, with `woodstep` or `stonestep` |
| A slap, or a row of them | `foley`, with `slap` |
| A door that is opened, shut or slammed | `foley`, with `dooropen` or `doorshut` |
| A knock on a door, or pounding | `foley`, with `knock` |
| Somebody who is disgusted | `foley`, with `eww` or `yuck` |
| Rain, thunder or a storm | `weather` |

One sound can have [several instruments](MUSIC_NOTATION.md#several-instruments), such as a tune on the `flute` over chords on the `guitar`, with `drums`. Only `foley` and `weather` have to be sounds of their own. Several cues can also play at once, with `under`.

---

End of INSTRUMENTS.md
