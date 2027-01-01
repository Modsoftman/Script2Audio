# Design: music as a score

A window that shows the music of a recipe as sheet music, and plays it. Each instrument has its own staff, and the piano has the usual two. What repeats is written out, with a bracket over it that says so. Settings such as `v=80` are written along the staff.

The first version only shows and plays. [Editing later](#editing-later) says how changing notes could work. [Decided](#decided) has what the user chose.

## In short

1. **View > Score…** opens the window or brings it to the front, even before a piece is selected. The **Score…** buttons in **Synthesize…** and the panel of a sound or cue open the same window.
2. **The music is one long line** that scrolls sideways, with everything that sounds together in one column.
3. **Each instrument has a staff.** Keyboards have two. An instrument that can play several notes at once has all of its parts on those. Any other, such as the flute, gets another staff for each part that is played at the same time.
4. **Play** lights up the notes as they are heard, and the music moves along, so that what comes next is always in sight.
5. **Notes whose timing is left to chance** are on staves of their own, without bar lines, with the notation that they come from.
6. **Any staff can be hidden,** and Play can play everything or only what is seen.
7. **Every sign knows its word in the recipe,** from the start. Editing depends on that.

## What gets a score

| Recipe | Score |
|---|---|
| Any instrument, `music`, and `drums` | Yes |
| `foley` and `weather` | No. They aren't music, and have ticks and not note lengths |
| Morse code, simple effects, `[tbd]` and files | No |

So `f=`, `u=` and `s=` are never in a score, as the notation only has them for foley and weather. How loud music is played is `v=`.

The **Score…** buttons are dimmed where there is no score or the recipe has a mistake. Their tooltips say why. The View menu command stays available.

## The window

```text
┌ Score: waltz ─────────────────────────────────────────────────────────┐
│          ♩ = 150   r=40/4                                             │
│              3   v=90                                                 │
│ Piano  ╭ 𝄞   4  ●  │ ●───      ●  │ ●───────  │ ●───     ●  │         │
│        │                                                              │
│        │     3   v=55    ┌ 2× ─1──────┬─2─────┐                        │
│        ╰ 𝄢   4     │ ●     ●     ●  │ ●     ●     ●  │                │
│                   1                 2                                 │
│ ◄═══════════════▓▓▓▓▓══════════════════════════════════════════════►  │
├───────────────────────────────────────────────────────────────────────┤
│ [▶ Play] [⏮] [−5 s] [+5 s] [Loop]  Bar 3 of 33  [ ] Infer keys  Size  │
│ Play [All|Only what is seen]   [Staves ▾]   [x] Free timing           │
│ [?]                                                          [Close]  │
└───────────────────────────────────────────────────────────────────────┘
```

- **It has a window of its own** that remembers its size. It can go behind the script and come back from the taskbar. It follows the selected sound or cue and updates as the user types. Synthesize borrows that window for the draft until it is accepted or cancelled. Leave the window open with Play disabled while the music is incomplete.
- **From Synthesize,** it shows the recipe as it is at that moment, with changes that aren't used yet.
- **It is one long line,** and all the staves are there from its start to its end. The wheel of the mouse scrolls it sideways.
- **The names of the instruments, the clefs and the key and time signatures stay at the left** while the music scrolls under them, so that it can be read anywhere. The number of each bar is above it.
- **Size** is for the notes. **Fit**, which it starts with, makes them as large as the height of the window allows, within limits, so that all the staves are in sight. If they don't fit at the smallest size, or at one that the user chose, the window also scrolls up and down. The choice is remembered.
- **The colors** are those of the theme, so the ink is light in the dark theme. Amber is only for what is being played, as elsewhere in the app.

### Playing

- **The window that starts playback keeps control.** The score follows the panel, F5, Synthesize and the script. Opening or closing it leaves their playback alone. If several music cues are sounding, follow the last in script order. While Score plays, the recipe, instrument buttons and piano or drum pads follow the notes being heard.
- **Play, Rewind, the skips and Loop** are the same buttons as in Synthesize, and it sounds the same: with the volume, tempo, pitch and effect of the sound in the script.
- **The notes that are heard are amber,** in every staff, and have an edge as well, so that it doesn't depend on the color alone. A thin line marks the time.
- **What comes next is always in sight.** The time stays a quarter of the way into the window, and the music moves along under it, so three quarters of the window are for what is still to come. Before that place is reached, and once the end is in sight, the line moves instead.
- **The music moves evenly** from each column to the next, and doesn't jump from note to note or bar to bar.
- **With Loop,** the first bars are there again after the end, in gray, since they are what comes next.
- **The user can look around** while it plays. Three seconds after the last scroll, the window goes back to the time.
- **In a narrow window** with quick notes, three quarters of it can be less than a second. So the window can't be made narrower than about two bars of eighth notes at its smallest size.
- **A click on a note** has it marked, and Play starts there. If it repeats, a thinner mark is on the same note in the other times, as all of them are one word of the recipe. The status line has that word, such as `(E3 G3)`.
- **Space** plays and pauses, the arrow keys go from note to note, and Esc closes the window.
- **A screen reader** gets the word of the marked note, its bar and its instrument as text.

### Hiding staves

- **Staves** opens a list with a check box for each staff, by the name of its instrument. **Show All** and **Hide All** change the whole list at once and leave it open. To see just one part, hide all and tick that part. The two staves of a piano are apart there, as **Piano, upper** and **Piano, lower**, so that one hand can be looked at or played by itself.
- **Free timing** shows or hides all the staves for [free timing](#free-timing) at once. It is dimmed if there are none.
- **What is hidden leaves no gap.** The other staves move together, the columns that only it needed go, and with **Fit** the rest gets larger. The list says how many are hidden, as in **Staves (2 hidden)**, so that nobody takes a part of the music for all of it.
- **It is only for looking and listening here.** The recipe, the script and the export stay as they are, and the next time that the window opens, everything is shown.

**Play** has two choices beside it, which match that:

- **All** plays everything, whatever is hidden. This is what it starts with.
- **Only what is seen** leaves out the notes on hidden staves. Each note that is left sounds exactly as it does in the whole, as loud and at the same time, and where nothing is left there is silence. So it is what to use for hearing one part of the music, or all but one.
- **A change to what is heard** holds the place and shows the spinner on Play until the new audio is ready. Letting the old music go on could play a short piece to its end without ever hearing the chosen part. A change while paused waits for Play.
- **If everything is hidden,** Play is dimmed with **Only what is seen**.

## Staves

### Which instruments have two

| Instruments | Staves |
|---|---|
| Piano, organ, harp | Two, joined by a brace |
| Marimba, music box, pad, strings, choir, choir ooh, bell, chime | Two if the notes need them or the recipe assigns a hand, otherwise one |
| All others | One |

The organ and the harp are always written on two staves, as the piano is. A real organ has a third for the pedals, but the recipe can't say which notes those are. The second group can go from C2 to C7 here. "Need" means that on the better of the two clefs, notes in this recipe would have more than three ledger lines. All the parts count for that. So a tune for the music box has one staff, and the hymn for the choir two.

### Clefs

Most staves keep one clef for the whole piece. For the cello, compare the ledger lines for each bar and charge the cost of six ledger lines to change clef. Prefer bass where it reads about as well. This keeps the clef steady through short excursions.

| Instruments | Clefs |
|---|---|
| Violin, flute, oboe, clarinet, trumpet | Treble |
| Viola | Alto |
| Cello | Bass, tenor or treble |
| Bassoon, trombone, horn | Bass or treble |
| Double bass | Bass with an 8 under it |
| Tuba, timpani | Bass |
| Guitar | Treble with an 8 under it |
| Instruments that can have two staves | Treble and bass, or the better one for a single staff |
| Drums | Percussion |

- **Everything is at the pitch that is heard.** A clarinet, a horn or a trumpet has no part in another key, because a D4 in the recipe has to look like a D4. The 8 under a clef says that the notes sound an octave lower than on the plain one, so the guitar and the double bass look as their players know them.
- **Very high and very low notes** get an `8va` or `15ma` line over them, or `8vb` under them, if they would have more than four ledger lines. It is for everything on the staff at that time, so it is only there if no other note would be harder to read with it. The piano goes from A0 to C8, and needs this.

### Drums

One staff of five lines, with the places that are usual for a drum set: `kick` in the lowest space, `low`, `mid` and `high` in the second space, on the fourth line and in the top space, and `snare` in the third space. Cymbals have an x for a head: `ride` on the top line, `hat` and `open` above it, the open one with a small circle, and `crash` on a line above that. `clap` is an x in the third space. The name of each is in its tooltip, as not everyone knows these places.

### Several parts at once

It depends on whether one player can play them all:

| Instruments | Parts at the same time |
|---|---|
| Those that have two staves or can have them, the guitar and the drums | All on the staves that the instrument has |
| Violin, viola, cello, double bass, and all woodwinds and brass | A staff for each part, as for two flutes |
| Timpani | One staff, as they are one player's drums |

**Parts that share a staff** are told apart as in printed music:

- **Stems go up for the higher part and down for the lower,** wherever both are on the staff. A part that is alone there has stems as usual, by where its notes are.
- **A third part** has its stems in the direction where there is more room, and its heads are moved sideways if they would touch others.
- **Heads that are the same** in two parts are drawn once, with both stems. If they differ, as a half and a quarter note do, or are next to each other, one is moved sideways.
- **Rests** move up or down, or to the side of a long stem so that they stay close to their staff. A rest that two parts have at the same time is drawn once. It then has two words of the recipe. Give a piano voice's opening rests to the hand that plays its first note.
- **Which is the higher part** is decided for each pair of braces, by the average pitch, so that stems don't change direction from note to note.

**On two staves,** `h=l` gives a part to the lower staff and `h=r` to the upper. This includes rests and whole chords. Each parallel part inherits the hand and can set its own. With `h=auto`, the default, notes that share a beam stay together on the staff where they need fewer ledger lines, and stay on the last one if that is equal. A chord wider than an octave is divided at middle C. If automatic placement leaves one staff empty in the whole recipe although there are always two parts, as in the example with high notes, the lower part gets the lower staff, with the clef that fits it.

**Where each part has a staff,** those of one instrument are joined at the left, with its name once, and the highest is on top:

- **How many there are** comes from the braces, and not from comparing times: parts with a `|` between them need the sum of their staves, and what is played one after the other needs only the most of any. This is worked out for each instrument by itself. So a tune that changes hands with `i=` in one part has a staff for each instrument, with rests in the others.
- **What is outside the braces** goes on the top staff of its instrument.

In both cases:

- **What only rings on** isn't playing at the same time. Only durations count.
- **Instruments are in the order in which they first play,** as their buttons are in Synthesize.

In the first twelve bars of Gymnopédie No. 1 the bass and the chords share the lower staff. The right hand rests for four bars, then plays a single melody. The pedal lets the melody notes ring together without adding voices. The last F♯ is tied across three bar lines and stays down through each change of pedal.

## Notes

- **The names are as they are typed.** `Bb3` is a B flat, and `A#3` an A sharp, although they sound the same.
- **The key signature** goes after the clef on every pitched staff. `k=Ab` and `k=Ab+` mean A flat major, `k=Ab-` A flat minor. It changes only how notes are written. The recipe always gives each pitch in full. An accidental lasts for that staff and octave until the next bar or change of key. The piano spells new notes with flats in flat keys.
- **The key name** appears in small type above the signature. Only keys from the recipe have the prefix `k=`, as in k=A♭- or k=F♯. A change to the relative major or minor changes the name even though the signature has the same sharps or flats.
- **Infer keys** starts off and remembers the choice for the session. It can supply a signature and name in gray when no key has been written. Show the form of a written or suggested minor key in brackets (`[nat.]`, `[harm.]` or `[mel.]`) only if the sixth and seventh make it clear. All pitched staves count together, even hidden ones. Ignore free timing, drums and pickups as evidence. Print the opening suggestion and the first meter before the pickup. Require at least three sounding bars for a first suggestion or a change, and leave an ambiguous opening unmarked. The choice never writes into the recipe.
- **A length that no single note has** gets several that are tied, and so does one that goes over the end of a bar. `WrittenNote` does this already for the rhythms that are tapped.
- **Triplets and others,** such as `8t` and `8*4/5`, get a number, and a bracket if no beam joins them.
- **Beams** join what is in one beat, or in three eighths in 6/8 and the like, as in the dialog for tapping.
- **A tie** is a curve to the next note. To another pitch, as in `C4~ E4`, it is the same curve, which then reads as a slur, and that is what is heard.
- **A glide** is a slanting line from its note to a small head without a stem, where it ends.
- **Rests in the recipe** are in ink. A single rest for an entire bar is a centered whole rest even in 3/4. Omit a leading rest or the rest of a silent voice when another voice on the staff already accounts for that time and sounds during it. Keep a rest in a part that explicitly assigns its hand, such as the first beat before each left-hand chord in Gymnopédie. Keep the source words and durations. Where a staff has a gap of its own, gray rests fill it up.

### Bars

- **The bar lines are where the notation has them:** a bar starts at each `m=`, and what is in front of it is cut short, which gives a pickup. Bar 1 is the first bar after the first `m=`, so that the numbers agree with the count that Synthesize shows.
- **Without any `m=`,** there are bars of 4/4, as the notation says. The time signature is then gray, and its tooltip says that `m=` sets it. Music in another time has its bar lines in the wrong places then. The user wants that, as it encourages people to write the time signature, which accents and rubato need too.

### Free timing

A rest such as `T:4` or `T:0.5` is as long as a note, and is written as any rest. `T:1..4` isn't: after it, no note is on a beat any more. Such notes are kept apart from the others, on staves without bar lines, as the user decided.

```text
 Free timing, seed=42
 Chime  𝄞  ●   T:0..2    ●   T:0..2      ●   T:0.5..4?1?50        ●
               = 1.37        = 0.21          = 1.08
```

- **These staves are under all the others,** with a line between them, and one set for each instrument that needs it. They follow the same rules for clefs, for one or two staves and for several parts.
- **They have no bar lines, time signature or beams.** Each note has its own sign, and is where it is heard, so it is still in line with the staves above.
- **Each rest shows its notation,** `T:1..4`, and under that what was picked for it this time, `= 2.37`. A repeat with a `?`, as `4?{`, has its bracket, so it is plain that each time differs.
- **The seed** is beside the name of the set, if the recipe has one. **Regenerate** gives a recipe another, and with it another score.
- **What goes there** is everything in that part from such a rest on, up to the next `m=`, which starts a new bar, or else to its end. Notes in front of the rest stay on the usual staff, unless they are less than a bar. Otherwise wind chimes would have one lonely note up there.
- **The other parts aren't affected,** and stay where they are. What comes after the `}` is, but only if the part with the chance was the longest, as that is what decides when it starts.
- **The usual staff** has gray rests in the meantime. An instrument that only has free timing has no usual staff.
- **A fixed rest that no sign is as long as,** such as `T:1.37`, puts notes off the beat in the same way. So its notes go there too, with only `T:1.37` at the rest. That is why the set is called free and not random.

### Parts with their own tempo

A part can have a `t=` of its own, and then its beats and its bars aren't those of the others. So **what is in one column is what is heard at the same time,** in seconds, and not what is at the same place in the bar. For all other music, that is the same thing. In such a part, the tempo is over its own staff, and its bar lines are only on that. If it shares a staff, they are short ones on its side of it. The bar lines go through several staves only where they are at the same time.

## Settings

| Setting | How it is shown |
|---|---|
| `t=` | `♩ = 120`, over the top staff |
| `t~` | A dashed line from there to the new tempo |
| `m=` | The time signature, on every staff |
| `k=` | The key signature, on every pitched staff |
| `r=` `a=` | As written, `r=40/4` over the top staff, and `a=50/2,4` over its own |
| `v=` | As written, `v=80`, over its staff |
| `v~` | A hairpin that opens or closes, up to the new volume |
| `p=` `p~` | As written, with an arrow for the ramp |
| `i=` | Nothing, as the staff says it |
| `h=` | The choice of staff shows the hand |
| `ped=` | A pedal line with a notch at each change, including each bar line for `ped=bar`. A shared pedal goes under the lowest visible piano staff. A part's own pedal goes under its staff. |
| `d=` | Nothing, as each note shows its length |
| `seed=` | Beside the name of the [free timing](#free-timing), if there is any |

- **They are words and not *mf* or *pp*,** as the user asked. A number is exact, and is what can be typed.
- **A staff shows a value where it differs from that of the note before it on the same staff.** So `v=55` in front of a `{` is on every staff that it is for, and where a `}` ends it, the old value comes back in sight, as in `v=100`. That is the only way to see it, since no word of the recipe says so. What a recipe starts with, such as `v=100`, isn't shown.
- **Where parts share a staff,** what is for the higher one is over the staff, and what is for the lower ones is under it. If all of them have the same, it is shown once, over the staff.
- **Several at one place** are beside each other, or above each other if there is no room.

## Repeats

Everything that repeats is written out, with a bracket over all of it:

```text
┌────────────────┬────────────────┬────────────────┬────────────────┐
 4× 1             2                3                4
```

- **At its start is the count,** `4×`, or `4?×` for `4?{`, where each time picks anew. The ticks join one continuous line. The count and the numbers sit on the side facing the staff. Each time gets its number if there is room. In `8{ (E3 B3 E4) }`, there is none.
- **A repeat in a repeat** has its bracket closer to the staff than the outer one, and so there is one for each outer time. Overlapping repeats in parallel parts need separate lines too, even at the same nesting depth. Reuse a line once its previous bracket has ended.
- **It is over the staves that it is for.** If parts are in it, it is over the highest of them. Where parts share a staff, that of a lower part is under the staff.
- **Its count stays in sight** at the left while the bracket is scrolled, as a long one often starts outside the window.
- **`{ }` without a count** gets nothing, as it plays once.
- **The pointer over a bracket** marks all that belongs to it.

It is one bracket and not one for each time, because short repeats are common, and eight labels over eight notes can't be read.

## In the code

### Boundaries between the tasks

1. **Read the recipe once for its meaning.** The reader attaches the original token, the path through parts and repeats, the clock and the sounding note numbers to each occurrence. Two occurrences of a repeated word share a token, but strike different notes. A tie does the reverse. Keep both identities.
2. **Write the music.** Choose staves and clefs using the whole piece. Split the written durations using exact fractions, then ask the clock of that word for the time at each cut. A sign has one staff and can have several heads. The first head for a sounding note decides which staff plays it, even across a tie. A rest added to fill a gap has no source word.
3. **Lay out just the visible staves.** Keep the staff numbers, clefs, note numbers and times from the whole piece. Hiding a staff can change the spacing, never which hand a note is in. The view reports a mark to the window and accepts a time in recipe seconds. It needs no player.
4. **Prepare audio separately.** Share the ordinary preview path with Synthesize. Pass the whole recipe and the numbers of the notes to hear to the synthesizer for a partial preview. Only Score owns that preview. A change of choice supersedes any earlier request. Save the position before stopping the old audio and resume there when the new audio is ready.
5. **Open a read-only window.** Follow the script selection from the panel or preview a draft from Synthesize. Remember the window size and note size. Keep the mark and hidden staves local to each piece. The script, undo history, kept audio and export never depend on those choices.

```text
recipe text ─ SynthTuneReader ─> SynthTune, with its words
                                     │
                                   Score          staves, bars, signs     api
                                     │
                                 ScoreLayout      where each sign goes    api
                                     │
                                  ScoreView       draws, finds a sign     gui
                                     │
                                ScoreWindow       plays                   gui
```

| What | Where |
|---|---|
| What the reader keeps about each occurrence of a word | `SynthWord` in `api/SynthTune.cs` |
| `Score`: from the words to staves, bars and signs | `api/Score.cs` and `api/ScoreWriter.cs` |
| `ScoreLayout`: columns, stems, what has to move sideways, and where each sign is, in spaces between staff lines | `api/ScoreLayout.cs` |
| `ScoreView`: draws that, and says which sign is at a point | `gui/ScoreView.cs` and `gui/ScoreView.Draw.cs` |
| `ScoreWindow`: the detached window | `gui/ScoreWindow.axaml` and its code behind |
| Making the audio of a recipe with the settings of its sound, for Synthesize and this | `gui/RecipeAudio.cs` and `api/ScoreAudio.cs` |

### What the reader keeps

`SynthTune.Notes` can't be used. It has pitches in Hz and times in seconds, so whether a note was written `Bb` or `A#`, its exact length, the bars and the repeats are gone. Reading the text a second time elsewhere isn't an option either, as `SynthTuneReader` is the only thing that decides what notes mean. But it already adds a `SynthWord` for each note, chord and rest, each time that it is played, so this is where the rest goes:

| New in `SynthWord` | For |
|---|---|
| Its place and its length, as a `Fraction` | Signs and ties |
| The instrument, and the time signature with its start | Staves and bars |
| Which part of which braces it is in, from the outside in | Which staff it is on, and where its stem goes |
| Which time of which repeats it is in, from the outside in | Brackets |
| The notation of a length that was picked, and what was picked | Free timing |
| Which notes of the tune it struck | Playing only what is seen |
| Each setting in effect, with the word that set it, or none if it is the default | Settings along the staff, and editing |

The tune also keeps the ramps, from the word that starts each to the one that ends it, and where each part ends.

- **`Repeat` writes out copies before anything is read,** so it has to put on each `Item` which time it is. It mustn't add items for that. They would change `Item.Number`, and with it what is left to chance, or count towards the most that there can be.
- **The place isn't enough to tell when something is.** After parts with their own tempo, `ReadParts` starts a new clock at the same place, so two notes can have one place and different times. Hence columns go by seconds, where two times closer than `SameTime` are the same.
- **It must change nothing that is heard.** `SynthesizerTests.SoundsTheSameInEveryVersion` shows that.
- **These files are in the area `Shared` of `SynthFile`,** so any change to them has every kept sound made again once. That can't be avoided here, but is a reason to do it in one step. `Score.cs` and `ScoreLayout.cs` don't change how anything sounds, and so mustn't be in an area.

### Playing only what is seen

The recipe can't just be read without the hidden notes. Three things would change what is left:

- **How loud it is.** `PlayInstrument` and `MakeTune` make each instrument, and then the whole, as loud as they can be. Without the loud part, a quiet one would be raised. So the gains have to be those of the whole.
- **What is random.** Instruments such as the harp and the guitar take their random numbers note by note, in order. So a hidden note still has to take its numbers, and only isn't made.
- **What depends on its neighbors,** such as rolls on the timpani and slurs. So these are planned with all the notes.

Hence `Synthesizer` gets the whole tune and which of its notes to leave out. When it makes the whole piece it remembers the gains and lengths for as long as the parsed recipe is in use. Changing to a solo then needs only the notes that are seen. If the gains aren't known yet, as when the whole was loaded from a file, the first selection has to measure all the notes too. If the notes reach a higher peak without the others, which cancelled a part of it, they are turned down just enough.

- **Such audio mustn't get into `SoundCache` or `SynthStore`** under the recipe, or the script would play and export only a part of the music. The window keeps it itself.
- **A `SynthWord` has to know which notes it struck,** so that a staff can say which ones it has. A note that is tied from one staff of the piano to the other belongs to the one where it was struck.
- **This changes `Synthesizer.cs`,** which has kept sounds made again once, as for the reader. So do both before a release, and not one release apart.

### Drawing

- **The signs come from [Bravura](https://github.com/steinbergmedia/bravura).** Avalonia loads the 889,228-byte OpenType font from the GUI assembly. Its SIL Open Font License 1.1 is in `licenses/Bravura.txt`. The view draws lines, stems, beams, curves and hairpins itself.
- **`ScoreLayout` has no Avalonia in it.** It needs how wide each sign is, which is a small table. So all of it can be tested with numbers.
- **Only the bars in sight are drawn,** as the window is drawn anew for each step while it plays. A recipe can have up to 1,000 notes, which is little for the layout.
- **`NoteSign` counts dots and names the tuplet**, for lengths such as `2..` and `8*4/5`. Tapped rhythms keep their original choice of signs.
- **There is a limit on extra signs.** A very fast tempo and a very large length multiplier can put millions of bars in a short recipe. After 4,096 extra cuts the writer keeps the remaining durations together. When a single sign can't represent a duration exactly, the original notation appears beside it. The clock, selection and audio still cover the full duration.

## Editing later

**The text of the recipe stays the only state,** as in Synthesize. The score never has notes of its own. A change in it is a change of the text by `SynthEditor`, and the score is made again from that. So the box, the score and the piano always agree, undo works, and nothing in a recipe that the score doesn't show, such as a comment or its line breaks, can be lost.

| In the score | In the text |
|---|---|
| Click a note | Selects its word |
| Press a key, or drag the note up or down | `Press`, which keeps its length |
| Change its length | The same choice as in Synthesize. What follows moves |
| Delete | Asks nothing, and leaves a rest of the same length, so that nothing moves |
| Click a gap or a gray rest | Puts the cursor there, in the text of that part |
| Click a setting | Selects its word, or for one that came back at a `}`, those braces |
| Change a note in a repeat | Changes it every time, which the marks on the other ones show beforehand. **Write Out** makes notes of the repeat first, to change only one |

**Where:** the score would be a second view in Synthesize, in place of the box, with a switch **Text** and **Score**. Everything else there, such as the piano, the settings, **Fill In** and **Tap Rhythm…**, already works on what is selected in the text. A window with editing of its own would need all of it again. `ScoreWindow` can stay for reading.

What the first version does for this, although it doesn't need all of it yet:

- **Every sign has its word,** and every word its signs, in all the times that it is played.
- **Gray rests know the part that they fill,** and where in the text that ends.
- **`ScoreView` only shows a `Score` and says what was clicked,** as `PianoKeys` does. It knows nothing about playing or the window, so that it can go in Synthesize as it is.
- **A new `Score` keeps the mark and the scrolling.** What is in front of a change stays where it was, as the columns go from left to right.

What it doesn't do: show a recipe with a mistake. While notes are edited, the text often has one for a moment. The score would then keep what it last showed, dimmed, as the line in the dialog for tapping does.

## Verification

The independent tasks meet at three interfaces. `SynthTune.Words` supplies the score writer with the occurrences of each token, `Score` supplies the layout and the staff filter with the same note numbers, and `RecipeAudio` supplies the player with either the full preview or a temporary selection.

For a visual pass use the flute, drums and cello, then the round for three, the waltz, the hymn, the ska and Gymnopédie. Try the wind chimes for free timing. Check both themes, following a loop in a narrow window, seeking by a repeated note and switching hands while the piano plays. Include the shortest and longest recipes when testing horizontal scrolling.

What to test and keep:

- **Nothing is lost or moved:** in every recipe of the examples, each word that is played has signs that add up to its length, and each bar of a part adds up to the bar. This one test covers most mistakes that would make a score wrong.
- **The word of each sign is the right one,** also in repeats, as later an edit would change the wrong note.
- **What is seen sounds as it does in the whole:** the audio of the staves, each by itself, adds up to that of all of them, and none of it is ever kept as the recipe's own. The drums and the timpani only come close if their notes are on several staves, as `Squeeze` pushes down the peaks of all of them together.
- **The reader's sounds and choices don't change,** which the tests that are there already show.

How it looks is for a person to judge.

## Not in this design

- Printing, PDF and MusicXML
- Lines that go down the window, as on a page. If one long line turns out not to work, only `ScoreLayout` and `ScoreView` have to change
- *mf*, articulation, fingering, lyrics and chord names
- A score for foley and weather, for which a line of time would suit better than a staff

## Decided

- **Parts of a polyphonic instrument share its staves.** The first draft gave each part a staff, which needed up to five for Gymnopédie. The user turned that down. Which instruments count as polyphonic is this design's reading of it, in [the table](#several-parts-at-once).
- **One long line,** as it is easier to build and may work. The user's condition is that what comes next is always in sight. The first draft had lines down the window.
- **Bars of 4/4 without an `m=`,** to encourage people to write one.
- **Settings are as written,** such as `v=80`, and what repeats is written out, with a note that it does.
- **Notes with random timing are kept, on staves of their own** without bar lines, with the notation that they were picked by. Leaving them out was the user's first idea, and then one would hear notes that aren't there.
- **Staves can be hidden,** all those with free timing at once too, and Play can play all or only what is seen.
