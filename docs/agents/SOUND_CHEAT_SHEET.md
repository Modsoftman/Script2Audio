# Sound cheat sheet

This is a short guide to the sounds that script2audio makes itself, for an AI agent that writes scripts. [MUSIC_NOTATION.md](../MUSIC_NOTATION.md) describes all of the notation, and [INSTRUMENTS.md](../INSTRUMENTS.md) what each sound is like.

Write `name: [instrument, settings notes]; volume=60` under `Sounds`, or `{[instrument, settings notes]}` as a cue. Separate everything with blanks. Capitals matter.

## In brief

| | Music | `foley` and `weather` |
|---|---|---|
| **What is played** | `C4` `F#4` `Bb3`, or a chord, `(C4 E4 G4)` | For `foley`, `woodstep` `stonestep` `slap` `dooropen` `doorshut` `knock` `eww` `yuck`. For `weather`, `rain` `wind` `thunder`. |
| **Length** | A fraction of a whole note: `:1` whole, `:2` half, `:4` quarter, `:8` eighth, `:4.` dotted, `:8t` triplet | Ticks, which are beats of the tempo: `:2` is two, and `:0.5` half of one |
| **Without a length** | A quarter note, or what `d=8` says | One tick, or what `d=2` says |
| **Rest** | `R:2`, or `T:3` in ticks | `T:3` only |
| **Tempo** | Starts at `t=120` | Starts at `t=60`, so a tick is a second |
| **Key on the score** | `k=Ab` or `k=Ab+` for major, `k=Ab-` for minor. Always write every sharp and flat in the notes. | None |
| **Strength** | `v=0` to `v=100`, the volume | `f=0` to `f=100`, the force. For `foley`, `u=5` to `u=15` makes the timing human, and `s=-6` to `s=12` the voice in `eww` and `yuck` lower or higher, in semitones. |

- **Instruments:** `harp`, `piano`, `music box`, `bell`, `chime`, `pad`, `guitar`, `marimba`, `flute`, `clarinet`, `oboe`, `bassoon`, `trumpet`, `horn`, `trombone`, `tuba`, `organ`, `choir`, `choir ooh`, `strings`, `violin`, `viola`, `cello`, `double bass`, `timpani`.
- **Their notes** go from `C2` to `C7`, except for the piano, `A0` to `C8`, the violin, `G3` to `E7`, the viola, `C3` to `G6`, the cello, `C2` to `A5`, the double bass, `E1` to `G4`, the trumpet, `E3` to `Eb6`, and the timpani, `C2` to `C4`.
- **`drums`** has names in place of notes: `kick` `snare` `hat` `open` `clap` `high` `mid` `low` `ride` `crash`.
- **Sounds without notes:** `[heartbeat]` `[monitor]` `[phone]` `[ringing]` `[wind]` `[surf]` `[static]` `[drone]`. Morse code has words: `[morse, SOS]`.
- **Repeats:** `4{ … }` plays exactly the same four times. `4?{ … }` picks what is left to chance anew each time.
- **Settings for some notes only:** `C4 { v=50 d=8 D4 E4 } F4`. After the `}` of any braces, also of repeats and parts, everything is as before the `{`.
- **Parts:** `{ … | … }` plays them together.
- **Piano hands and pedal** use `h=l` for the lower staff, `h=r` for the upper or `h=auto`. Use `ped=bar` to sustain to each bar line or `ped=on`, `ped=change` and `ped=off` for manual changes. Put the pedal inside one part or before the braces for all.
- **Several instruments:** `i=cello` or `i=music-box` goes on with another one, and `i=default` with the first again. With `music` in place of the first, there is none until an `i=`, which suits parts that each have their own.
- **Staccato** `C4:8!`, very short `C4:8!!`, normal `C4!0`. Chords and drums too. Alone, `!`, `!!`, `!0` set a passage. The next note stays on time.
- **Ties and glides:** `C4~ C4` is one long note, and `C4/G4:2` slides. On piano, `C3/C6` sweeps the white keys.
- **Left to chance:** `T:1..4` is a rest of 1 to 4 ticks, and `f=35..60` a force that differs. `s=0?` has each voice differ a little.
- **For one sound:** in `foley`, `f=50/knock` is only for the knocks, and `f=50%/knock` has them half as hard as the rest, ramps included. `v=` works in the same way, and `s=4/eww` and `p=-40/knock` without a `%`. It is rarely needed, as sounds of the same force go together.
- **Ramps:** `v=20 v~ … v=100` gets louder. `t~` for the tempo, `p~` for the pan, from -100 to 100, `f~` for the force and `s~` for voices work in the same way.

## Patterns to copy

```text
sting: [harp, t=160 C4 E4 G4 C5:2.]
doorbell: [chime, t=90 E5 C5:2]
church bell: [bell, t=60 3{ E3 T:3 }]
dread: [pad, t=60 v=0 v~ (C3 G3 Eb4):1*2 v=100 (C3 G3 Eb4):1]
drum roll: [timpani, t=120 v=20 v~ 16{ C3:32 } v=100 C3:1]
tune and bass: [music, t=90
  { i=cello v=50 2{ C3:2 G2:2 }
  | i=flute v=100 E4 G4 C5 G4 E4:2 D4:2 }
]
timid knock: [foley, t=200 u=6 f=30 3{ knock }]
walking away: [foley, t=110 u=6 f=50 v~ 14{ stonestep } v=5 stonestep]
storming out: [foley, t=130 u=6 f=80 5{ woodstep } dooropen:2 f=100 doorshut]
pacing: [foley, t=95 u=8 f=35..60 4?{ 5?{ woodstep } T:1..4 }]
storm: [weather, t=60
  { f=65 10{ rain:4 }
  | f=30..60 10?{ wind:4 }
  | f=10..40 4?{ T:3..8 thunder } }
]; volume=30
```

## Mistakes to avoid

| Wrong | Right |
|---|---|
| `C E G` or `c4` | `C4 E4 G4`. A note always has a capital and an octave. |
| `C4, E4` | `C4 E4`. The only comma is after the instrument. |
| `4 { C4 }` | `4{ C4 }` |
| `[harp, C4:0.5]` | `[harp, C4:8]`. Only foley and weather have lengths in ticks. |
| `[foley, knock R knock]` | `[foley, knock T knock]` |
| `[music, { i=harp C4 } E4]` | `[music, i=harp { C4 } E4]`. After `music`, each note needs an `i=` that still holds. |
| `[harp, f=50 C4]` | `[harp, v=50 C4]`. Force is only for foley and weather. |
| `v=20 v~ C4` | `v=20 v~ C4 v=100`. A ramp needs an end. |
| `[foley, t=80 seed=42 knock]` | `[foley, seed=42 t=80 knock]`. A seed goes first. |
| `[foley, creak]` | Only the names above exist. For anything else, write `[tbd]`, with a `//` comment above it that says what to look for. |
| Foley or weather in the same sound as music | Two sounds, the first of them played with `under` |

The app reports all of those, but not these:

- **Settings hold until they change,** or until the `}` of the braces that they are in.
- **Parts can have different lengths,** so add up the beats in each. If one is too short, nothing says so.
- **What is left to chance can last longer than you expect.** Give the rain under it some time to spare.

A sound can have at most 1,000 notes, counting repeats, and be 120 seconds long.

---

End of SOUND_CHEAT_SHEET.md
