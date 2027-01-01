# Design: tapping a rhythm

In **Synthesize…**, a dialog lets you tap a rhythm on any keys of the keyboard, along with a metronome, and shows it as you tap. The app writes it in the recipe as notes and rests with durations, all the notes of the same pitch. You can correct it there with the mouse or by typing. Then you fill in the real notes and chords at your own pace, by clicking keys: each one goes in the next note of the rhythm.

The user has agreed to this design. All of it is built, and [Building it](#building-it) says what turned out differently. Tapping first and filling in afterwards is the user's idea, and so are the metronome with its stronger tick, tapping with any key, rests that come from how long a key is held, and a dialog of its own for it. The first draft had you play the tune itself in time. [Decided](#decided) says why that was dropped.

## In short

1. **Tap Rhythm…** opens the dialog. **Start** counts you in for two bars, and the metronome goes on until you begin.
2. **Any key but Esc taps a note,** which lasts for as long as you hold it. Where no key is down, there is a rest. You see both as you tap, rounded to note lengths.
3. **Use This Rhythm** writes it at the cursor, with a frame around each note that still has to be filled in. Until then you can play it back, change it with the mouse or by typing, round it in another way, or tap it again.
4. **Each key that you click** goes in the next framed note, which keeps its duration, and the frame goes away.

## The dialog

**Tap Rhythm…** is a button after **Rest**, beside **Fill In**. Like that one, it is only for music, including drums, as foley and weather have ticks and not note lengths. It is dimmed without an instrument. The dialog is modal.

```text
┌ Tap a Rhythm ─────────────────────────────────────────────┐
│ Time signature [4/4 ▾]   Bars [As I tap ▾]                │
│ Tapping tempo [80 ▾] ↺ 120 in the recipe                  │
│ [x] Metronome   [Half time|Normal|Double time]            │
│ Beats  (1)  2  (3)  4         [ ] Hear my taps            │
│ Round to [1/8 ▾]                                          │
│                                                           │
│ |■■■■ ■■ ■■ ■■■■     |■■■■■■■■         ▌                  │
│  4    8  8  4    R    2                                   │
│ Durations [4 8 8 4 R:4 2                                ] │
│                                                           │
│ [● Start]  [▶ Play Back]      [Use This Rhythm]  [Cancel] │
└───────────────────────────────────────────────────────────┘
```

| Control | What it does | When the dialog opens |
|---|---|---|
| **Tapping tempo** | Quarter notes in a minute, only for this dialog | The tempo of the recipe at the cursor, as it is heard |
| **Time signature** | The beats in a bar, or none | The one that is set at the cursor, or none |
| **Bars** | **As I tap**, or 1, 2, 4 or 8 | As it was left |
| **Beats** | A click makes the tick of a beat strong or not | [See below](#the-beats) |
| **Hear my taps** | Plays a tone while a key is held | As it was left, at first off |
| **Metronome** | Switches the ticks on and off | As it was left |
| **Half time**, **Normal**, **Double time** | How many beats the metronome gives to a bar | **Half time** for 6/8, 9/8 and 12/8, and otherwise **Normal** |
| **Round to** | How fine the rhythm is, and the steps in which the mouse changes it | As it was left, at first 1/8 |

While you tap, all of them are dimmed, but nothing moves. Afterwards, **Round to** rounds the rhythm again. The others never change its durations: another tempo has **Play Back** go faster or slower, another time signature moves the lines of the bars, and **Bars** is for the next time that you tap.

**The tapping tempo is never written.** What goes in the recipe is note lengths, and they play at the tempo that the recipe has. So you can tap a fast rhythm at 60, and it plays at 120. ↺ goes back to the tempo of the recipe, which is shown beside it. To change that one, use **Tempo** in Synthesize.

**A time signature that you change** is written in front of the rhythm, as if it had been chosen for the next note in Synthesize. **Cancel** forgets it. Where the notation doesn't allow one, as in one of several parallel parts, that box is dimmed and says why.

## Tapping

1. **Start** counts you in: two bars of ticks, each of four without a time signature, with the number of each beat in large type, from 1. Then the metronome goes on for as long as it takes until the first tap. The bars that go by before that aren't part of the rhythm, which starts with the bar that the first tap is in.
2. **Tap any key** and hold it for as long as the note lasts. The mouse does the same, anywhere on the line of blocks.
3. **It ends** when the chosen number of bars is full. With **As I tap**, it ends with Esc or **Stop**, which is where **Start** was, or, once there was a tap, after two bars with no key down. The window losing the focus ends it too.
4. **Look at it, and hear it.** **Play Back** plays the rounded rhythm in the tone of the taps, with the metronome if that is on, at the tapping tempo. Choose another one to hear it as fast as the recipe. **Do Over**, which **Start** is called once there is a rhythm, taps it again. The duration that is played lights up in the box, as in a recipe. The old one is replaced at the first new tap, and **Ctrl+Z** brings it back. You can also [change it](#changing-the-rhythm).
5. **Use This Rhythm** closes the dialog and writes it at the cursor, or in place of the notes that are selected, as one change, so that one undo takes it out. Filling in then starts by itself.

- **A fixed number of bars** is always filled to its end, with a rest if need be, and a note that is still held is cut off there. So what comes next starts on a new bar, and it can go in a repeat. With **As I tap**, nothing is written after the last note.
- **Without the metronome** there is no count-in. The first tap is the start.
- **Use This Rhythm** is dimmed until there is a note, whether it was tapped, drawn or typed.
- **Cancel** loses nothing that took work: Synthesize keeps the rhythm for as long as it is open, and the dialog has it again the next time. Once it was used, the dialog starts empty.

### The keys

- **Every key counts the same** while you tap: letters, digits, the space bar, Enter, the arrows, F1 and Shift too. The dialog has to take them before anything in it does.
- **Esc stops,** and keeps what you have tapped. Only when nothing is being tapped or typed does it close the dialog, like **Cancel**.
- **For half a second after the end,** and until all keys are up, no key does anything. Otherwise a tap that comes too late could press **Use This Rhythm**, or a second Esc close the dialog.
- **The exceptions** are keys that the system uses itself, such as the Windows key, Alt with Tab, and those for the volume.
- **You can use several keys,** such as two fingers in turn for quick notes. Each press is a new note, whether or not the one before it has been let go.
- **Keys that go down together,** within 30 ms, are one note. It lasts until the last of them is let go. Chords come later, when you fill in.
- **A key that is held** repeats by itself, which must not count as taps.
- **Shift** can be used, but five presses of it in a row bring up the question about Sticky Keys in Windows. The help should say so.

### The line of blocks

The rhythm is written as sheet music on one staff line, with a line of blocks under it that show how long each note is held. The user asked for the notes after seeing those for drums, as they show at once whether the rhythm is right. A length that no single note has, or that goes on into the next bar, gets several that are tied, and rests are divided in the same way. The notes stay where they are in time, and are not spaced as in print. All of it is over a grid, which has a line for each step, a stronger one for each beat and the strongest for each bar:

- **While you hold a key,** a red dot with a tail grows along the staff with the time, as the user asked. It has no block yet. A line shows where the time has got to, also in the rests.
- **When you let go,** the dot becomes a note with its rounded length, and its block and the duration as it will be written appear under it. Rests get theirs once the next note starts.
- **Two small arrows** stay where you really pressed the key, down onto the block, and let it go, up from under it, so you can see whether you are early or late. Drums only have the first. They stay after the rhythm is changed by hand, as a record of what was tapped.
- **The beats** above light up as they go by, for those who tap without sound.
- **The time stays in the left third of the window,** so that you can see what comes next. The line moves along from there, and can be scrolled afterwards. **Play Back** goes along with it too.
- What it shows must not depend on colors alone, and a screen reader gets the durations as text.

### Notes and rests

- **A note lasts until its key is let go,** rounded to the nearest step, but at least one step, and never past the next tap.
- **What is left until the next tap** is a rest. So is what is before the first one, if you come in later than a bar starts. For a pickup on the fourth beat, just wait for that: with `m=4/4`, it gives `R:2.` and then the note.
- **A tap a little before a bar starts,** by up to half a step, is the first note of that bar. Those before the count-in ends are only heard, and don't count.
- **A gap of less than 0.1 s is never a rest,** as a finger has to come up before it can tap again. The note then lasts until the next one. With wider steps, more than that is rounded away anyway: at 1/8 and a tempo of 120, up to about an eighth of a second.
- **Brief taps give short notes with rests between them,** so a line in the dialog says to hold each key for as long as the note.
- **Drums can't be held,** so for them only the taps count, and each lasts until the next. A rest would sound the same, and only make the recipe longer. The last one is a beat long, or lasts until the end of the bars. One before the first tap is still written, as that moves the first drum.

### What is written

The notes are real ones, and not a new sign for a note that is missing. So the recipe is right at any time: Play plays the rhythm, nothing breaks if you stop halfway, and the notation, the guides and old versions of the app need no change.

All of them have the pitch of the last note before the cursor. If there is none that the instrument can play, it is the C in the middle of the piano, or the nearest key that it has. Drums get the last drum, or else the snare.

```text
[piano, t=100 m=3/4 C4 C4:8 C4:8 R C4:2.]
```

## Changing the rhythm

What was tapped is a draft. Before it goes in the recipe, you can correct it on the line of blocks, or in the box **Durations** under it. Both show the same rhythm, and a change in one is seen in the other at once. You can also make a whole rhythm in either, without tapping.

### With the mouse

On the line, everything else stays where it is in time, as when you move one note on a sheet with a ruler. Everything goes in the steps of **Round to**:

- **Drag the end of a block** to make the note longer or shorter. What it gives up becomes a rest, also after the last note, and it can grow until the next note starts.
- **Drag a block** to move it, up to the notes beside it.
- **Click in a rest** to put a note there, a step long, and drag on to make it longer. After the last note, this makes the rhythm longer.
- **Double-click a block** to divide it in two where you click.
- **Click a block** to select it. **Delete** makes a rest of it, so nothing after it moves.

The same works without a mouse: the left and right arrows select a block, with Shift they change where it ends, and with Ctrl they move it. The ends of the blocks need a handle that is wide enough to hit, also for a sixteenth note.

**For drums,** only where a hit starts can be heard. So the line has no blocks for them, only the notes, also while you tap, and no red dot. They stay where they are in time, so the grid, the arrows and the mouse work as for other instruments. A beam joins what is in one beat, or in three eighths in 6/8 and the like. A length that no single note has, such as `8*5`, gets the longest note that isn't longer, as drums can't be tied, with the real length under it. Blocks that lasted until the next hit were there first, and the user found them wrong. A click adds a hit, dragging moves it, and the one before it gets longer or shorter. A hit that is deleted leaves its time to the one before. How long the last one is can only be changed in **Durations**.

### By typing

**Durations** has the rhythm in the words of the notation, but without pitches:

```text
4 8 8 4 R:4 2
```

- **A duration alone is a note,** and one after `R:` is a rest. All that the [notation](../MUSIC_NOTATION.md#durations) has for durations is right here too, such as `4.`, `8t` and `8*5`, whatever **Round to** says. `R` alone is a rest of a quarter note.
- **What comes after a change moves,** unlike on the line. So this is the way to put a note in between, or to take one out with its time.
- **Every duration is written out,** also one that is the default in the recipe, where it is left out again.
- **While there is a mistake in it,** the word is marked in red, the line keeps the last rhythm that was right, and **Use This Rhythm** and **Play Back** are dimmed.
- **What is selected** in the box is also selected on the line, and the other way round.

**Under the line** it says how long the rhythm is, as in "2 bars and 1 beat", since both ways can leave a bar that isn't full. That is allowed, as in the recipe.

### Undo, and rounding again

- **Ctrl+Z and Ctrl+Y** go through everything that was done to the rhythm: each drag, what was typed, another rounding, and tapping it again. They are only for this dialog. In the recipe, the whole rhythm is still one step.
- **Round to** rounds what was really tapped, so it works until the rhythm is changed by hand. After that, it changes nothing that is there, and is only for the steps of the mouse. Otherwise, one click there would undo all the corrections. A line beside it says so, and undoing the corrections makes it work as before.

### Keys that tap, and keys that type

The dialog now has a box to type in, so it must always be clear which of the two a key does. Between **Start** and the end, every key taps, and the box is dimmed. When it ends, neither the box nor a button gets the focus until all keys are up and half a second has passed, and then it is the line of blocks, where a letter does nothing. In the box, Esc goes back to the line, and only from there closes the dialog.

## The metronome

- **The speed** is the tapping tempo. It starts as the tempo at the cursor times that of the sound and the script (`SynthWindow.FindTempo`), so that it is as fast as what you hear in Synthesize.
- **It ticks on the beats,** which are those of the time signature unless half or double time is chosen. Without a time signature, it ticks quarter notes, which is what the tempo counts.
- **A bar always starts with the rhythm,** also if the cursor is in the middle of one in the recipe, so that the count-in starts at 1. The first version ticked the bars of the recipe, which was confusing.
- **It is steady,** also where the recipe has a ramp of the tempo or rubato, as nobody can tap along with a beat that they can't foresee.
- **It is only heard,** and never in the recipe, the script or an export.
- The ticks are short, dry clicks, the strong one higher and louder, and those between the beats softer. They are made by code of their own, and not by `Synthesizer`, so that they never count as a change to the sounds.

### Half time and double time

This is how many beats a bar is felt in. It changes neither the tempo, nor how long a bar takes, nor what is written:

| Time signature | Half time | Normal | Double time |
|---|---|---|---|
| 2/4 | 1: on 1 | 2: 1, 2 | 4: 1, &, 2, & |
| 3/4 | 1: on 1 | 3: 1, 2, 3 | 6 |
| 4/4 | 2: 1, 3 | 4: 1, 2, 3, 4 | 8 |
| 6/8 | 2: 1, 4 | 6: 1 to 6 | 12 |
| None | Every other quarter note | Every quarter note | Every eighth note |

Half time gives the beats that [accents](../MUSIC_NOTATION.md#accents) stress by themselves, which `SynthAccent` knows, so it is right for other time signatures too: 12/8 has four, and 5/4 only the first. Double time adds a beat halfway to each next one, `&` in the notation.

When another time signature is chosen, this starts again with what is usual for it: half time for 6/8, 9/8 and 12/8, as those are felt in two, three and four, and **Normal** for all others.

### The beats

There is a button for each beat that the metronome gives, so in half time 4/4 has only 1 and 3, and 6/8 only 1 and 4. Those that are pressed in have a strong tick. At first, these are the ones that an `a=` at the cursor names, or else the first beat. Without a time signature there are no bars, so the buttons are dimmed and all the ticks are the same, although the notation then takes the bars to be 4/4.

The strong beats are only for the metronome. The first version could also write them in the recipe as accents, which the user had removed. **Accents** in Synthesize does that.

**Hear my taps** is off at first: even 25 ms after a key, a tone can put you off the beat, and nobody needs it to see what they tapped. **Play Back** is always heard.

## Rounding

The steps in which notes can start are those of **Round to**:

| Round to | A step, in quarter notes |
|---|---|
| 1/4 | 1 |
| 1/8 | ½ |
| 1/16 | ¼ |
| 1/8 triplets | ⅓ |

There is no choice that finds the steps by itself. Slightly uneven taps would come out as a mixture of dots, triplets and sixteenths that nobody meant. As the dialog keeps the real times, choosing another step after a take rounds it again, and you see what comes of it.

**The times when a note starts and ends** are what is rounded, and not how long it is. If each length were rounded by itself, the errors would add up.

- **With the metronome,** the steps stay where its beats are.
- **Without it,** nobody keeps exactly to a tempo that they can't hear. So after each tap, the steps move half of the way to where it really was. This follows somebody who is a little fast or slow, but one uneven tap doesn't move everything after it. For example, somebody who taps quarter notes 5% too slowly is never more than a tenth of a beat behind, where fixed steps of 1/8 would go wrong after five notes.
- **A note ends** on the same steps as it started on, also if they move after that.
- **Two taps never get the same step.** The second gets the next one, and those after it catch up as soon as there is room. So no tap is lost, even if **Round to** is too coarse for it. Only the end of a fixed number of bars can leave no room. The dialog then says that some taps didn't fit, and a finer step brings them back.
- **If a bar isn't a whole number of steps,** as 3/8 with 1/4, its last step is shorter.

A length is written in the simplest way there is, always as one word:

| Length | Written as |
|---|---|
| The default at that place | nothing, as for any note that is added |
| One that has a name | `1` `2.` `2` `4.` `4` `8.` `8` `16`, and `2t` `4t` `8t` for triplets |
| Any other number of steps | A multiple: `8*5` for five eighths, `4*5/3` for five eighths of a triplet |

Rests are written in the same way, as in `R:8`. So there are no ties. With one, a single tap would be two notes to fill in, and drums can't be tied. A note across the end of a bar needs nothing either, as the notation has no bar lines.

### An example

At `t=120`, a beat takes 0.5 s, and with 1/8 a step takes 0.25 s. These are times after the count-in ends:

| Pressed | Let go | From step | To step | Written |
|---|---|---|---|---|
| 0.03 | 0.47 | 0 | 2 | `C4` |
| 0.52 | 0.71 | 2 | 3 | `C4:8` |
| 0.77 | 0.95 | 3 | 4 | `C4:8 R` |
| 1.49 | 2.46 | 6 | 10 | `C4:2` |

## Filling in

While notes are filled in, these controls take the place of the help text above the piano, so that nothing moves:

```text
Note 3 of 12   [◀ Back] [Skip ▶] [Done]
```

The first note is the current one. What each thing does:

- **A click** gives the current note that pitch. It keeps its duration, sounds, and the next framed note becomes the current one.
- **For a chord,** hold Shift or turn on **Chord**, as anywhere in the dialog. All that you click goes in the current note, and a second click takes a key out again. It goes on to the next note when you let go of Shift, or turn **Chord** off.
- **Rests** that were tapped are passed over.
- **Rest** makes a rest of the current note, with the same duration, if one was tapped by mistake.
- **Back** and **Skip**, or the left and right arrows, go to the note before or after without changing it. A note that is skipped keeps its frame. Going back to one that is filled in and clicking another key changes it.
- **Audition** only plays, as always, so you can look for the right key first. The current note waits.
- **Delete Note** takes the current note out, with its time.

After the last note, it goes to the first one that was skipped. Once no frame is left, filling in ends, and the cursor is after the rhythm, ready for more. **Done** or Esc ends it earlier, and leaves the notes that aren't filled in as they are. Esc doesn't close the dialog then.

You can press Play at any time to hear how far it is, and then go on where you were.

### What you see

Two marks, which look different from each other without their color too:

```text
[piano, t=100  G4  E4:8  █C4:8█  ┆C4┆  ┆C4:2.┆ ]
               filled in  current  still to fill in
```

- **A thin amber frame** around each note that still has to be filled in. In this dialog, an amber frame already stands for what is chosen but not in the recipe yet.
- **The current note is selected,** like text, and so shows the usual color of a selection. The box scrolls to it.
- **Notes that are filled in** have no mark, so you see at a glance what is left.

The solid amber of the notes that are being played is still only for that, and can be on top of a frame.

The frames are only in the window. They aren't in the recipe, and are gone when the dialog closes, but the notes are not. To go on another time, select the notes and choose **Fill In**.

- **Undo** takes back one key at a time, and that note gets its frame again and is the current one. So the window remembers which notes were framed for each text that the recipe had, and not only for the last.
- **If the recipe is typed in,** the frames stay with their notes. A note that is changed that way counts as filled in.

### Fill In for other notes

**Fill In** works for any notes that are selected, tapped or not. It frames all of them, and so puts another tune on a rhythm that is there already. Rests are left out, and stay rests. Like a selection, it is only for one part, up to the next `{` or `|`.

## Sound and time

As only taps have to be on time, and not the notes, this needs much less than playing the tune itself would. On a fast computer, making one short note took from 30 to 440 ms, which would have been too late.

- **The ticks** need one device that stays open while you tap, and are given to it ahead of time.
- **A tap** makes a soft, plain tone for as long as the key is held, if **Hear my taps** is on. It needs nothing made ahead. It should be heard within about 30 ms, or it distracts more than it helps. If that can't be reached, taps are silent, and only the blocks show them.
- **The time when a key is pressed or let go is read first thing** when the event arrives, before anything is drawn or played.
- **The clock is what is heard.** You tap along with the ticks that come out of the speakers, so the time is compared with how far the output has got, `AudioOutput.Played`. That moves in jumps of what the device takes at once, so it is only used to find when the ticks started, and a `Stopwatch` counts from there.
- **Bluetooth** adds a delay that the system doesn't tell, often 0.2 s, and the user found all taps 125 ms late. So there are two **Delay** settings, for pressing keys and for letting them go. The first is taken off the clock too, for what the window shows. **Calibrate** finds both, as the user suggested: two bars of count-in and then four of 4/4, on a grid of sixteenths, at the tapping tempo, with a tick on each beat and a tock halfway between. The user presses a key on each tick and lets it go on each tock. A delay is the middle one of how late those are, if three quarters of them are within a tenth of a beat of that, or 60 ms if that is more. Otherwise nothing changes, and it says so. Over a tempo of 200 it is dimmed, as a late tap could then be an early one for the next tick.
- **Calibrate is a mode**, as the user wanted to see where the taps landed. The button stays pressed in and the line has a honey frame. It ends by itself after the four bars, or when there are enough taps and then none for two beats, but at least two seconds. Stop and Esc end it in the same way. Then **Calibrating…** shows for a few seconds, which it doesn't need, so that the user notices that something is worked out. The taps stay on the line as they really were, without the new delays, until Calibrate or Esc goes back to the rhythm. Neither the rhythm nor the other settings change. The taps are kept as they were, so that other delays round them again. Without the metronome, the delays mean nothing.

## In the code

| What | Where |
|---|---|
| `TappedRhythm`: from when keys were pressed and let go to notes and rests with their lengths. It has no clock and no sound, so all the rounding can be tested with numbers | `api`, new |
| `Rhythm`: notes and rests with exact lengths, as a `Fraction`, what the mouse and the keys do to them, and reading and writing **Durations**. The mouse and the box both change this, and nothing else has the rhythm | `api`, new |
| When the ticks come, which are strong, and the count-in, and the samples of the ticks and of the tone of a tap | `Metronome`, in `api`, new |
| The bar and the beat at the cursor, from `SynthTuneReader.Probe`, and whether an `m=` is set there | `SynthEditor` |
| Writing the rhythm as one change, with what was changed in the dialog in front, and starting to fill it in | `SynthEditor` |
| Which notes are still to fill in, and going on to the next | `SynthEditorFill.cs`, built |
| The device for ticks and taps | `gui`, new. `SamplePlayer` hands it out, so that the tests can replace it and make no sound |
| The frames | `RecipeMarks`, which can already draw an edge around a word |
| The dialog | `TapWindow`, in `gui`, new. `SynthWindow` only opens it and writes what comes back |
| The line of blocks | `RhythmLine`, in `gui`, new, with `RhythmStaff` for the notes over it, whose signs come from `WrittenNote`, in `api`. It draws, and says what was dragged, as `PianoKeys` does |

- **A key that is pressed for a selected note** already changes its pitch and keeps its duration and the selection (`SynthEditor.Press`). Filling in is that, with a step to the next note after it. The note has to be played before that step, as `PlayAdded` plays the one at the cursor.
- **Another instrument** that is chosen while filling in goes in front of the current note, and the notes after it get it too, unless it can't play them, as for any note that is added (`KeepInstrument`).
- **Chord** now makes a chord of the note that is selected as soon as it is turned on (`JoinChord`). For a framed note, that would keep the pitch it was tapped with, so there the first key has to replace that.
- **Taking the last key out of a chord** now deletes the note. While filling in, it has to stay, with its frame back, or its time would be gone and everything after it would come too early.
- **Durations are read by the code that reads those of the recipe,** in `SynthTuneReader`, so that the two never differ in what is right.
- **If a repeat is around the cursor,** the first time that it is played counts for the bar, as for everything else that `Probe` says. If the recipe can't be read up to there, the metronome has no strong ticks.
- **A recipe can have 1,000 notes at most.** A rhythm that goes over that is still written, and the recipe then says what is wrong, so that no tap is lost.

## Building it

Each step can be tried by itself, but for the second, which only tests can show:

1. **Filling in:** **Fill In** for notes that are selected, with the frames. It needs no new sound, and is what the user will spend the most time with.
2. **The rhythm:** `TappedRhythm`, `Rhythm` with its changes and its text, writing it in the recipe, and the metronome's beats, with tests in numbers.
3. **The dialog:** the sound, the keys, the line of blocks and the controls, with the box **Durations**. A rhythm can then be tapped, typed and used. The first thing to try is the delay between a key and its tone, as that may decide whether taps can be heard.
4. **The mouse:** changing the blocks, also with the arrow keys.
5. **The documents:** the help with a picture of the dialog, `FEATURES.md`, and `sounds.md` in the architecture. The website needs the same, with the next release.

How step 1 differs from the design:

- **Rest** isn't among the controls for filling in, as the button above them does it.
- **Round to** isn't there either, since the dialog has it.
- **The current note** has a thick frame besides the selection, so that it can still be seen while another box has the focus.
- **The recipe has the focus** while notes are filled in, as after every other change in the dialog. A tap that comes too late could type over the current note, so the dialog waits a moment after the last one.
- **A click on a note** makes it the current one, if it is one of those to fill in.
- **A tie stays,** so the two notes of one are filled in one after the other.
- **Glide** is dimmed.

What step 2 decided:

- **A time signature that is chosen in the dialog is always written,** also 4/4 where none is set, which the notation takes for granted. Only then does the first bar start at the rhythm.
- **The steps start again at each bar line,** so that they are always on the beats, also if the rhythm starts between two of them. Its start is a step too.
- **A length with a dot, or for a triplet, is written with any note,** as in `1.` and `16t`, and not only with those in the table.
- **The first notes have the pitch of the last note before them in the text,** also if that is in another part.
- **The code** is in `api/Rhythm.cs`, `api/TappedRhythm.cs`, `api/Metronome.cs` and `api/SynthEditorRhythm.cs`. `RhythmDraft` has the undo of the dialog, and `SynthEditor.FindRhythmPlace` what the dialog starts with. The sounds of the ticks and the taps are left for step 3.

How steps 3 and 4 differ from the design:

- **The time signature is chosen from a list,** which also has the one that is set at the cursor. Any other can be set in Synthesize first. **None** is only there if none is set.
- **While you tap, the line is empty** until the first tap, and the time goes through its first bar again and again. The rhythm that there was stays if you don't tap.
- **A drum** makes a short sound, however long its key is held.
- **Without the metronome,** the marks of the taps are shown against the steps as these move along with you, or they would be further and further from their notes.
- **Changing half or double time** starts again with the usual strong beats.
- **A key is heard about 25 ms after it is pressed,** measured on one computer with speakers, not counting the keyboard's own delay. With **Hear my taps**, that is. The device takes 10 ms at once, and with only that much waiting there were gaps, so it can't get much shorter this way.
- **The clock** doesn't start from one measurement, but takes the furthest that the device has got in the last second, which was steady to 3 ms.
- **The sounds** are in `api/TapSound.cs`, and the clock in `gui/TapPlayer.cs`.

What to test and keep: the rounding, as wrong lengths would make this useless, and that no key closes the dialog while you tap or just after, as that loses the rhythm. Also that changes on the line never move what comes after them. The rest is for a person to try.

## Left for later

- Hearing the rest of the recipe while you tap, such as the bass under a tune
- Letters on the piano keys, to fill in the notes from the keyboard
- Triplets and straight notes in the same rhythm
- The metronome while the recipe is played, and how loud it is
- Opening notes that are in the recipe already in the dialog, to change their rhythm and keep their pitches
- A pickup that is tapped during the count-in
- How early or late you are on average

## Decided

- **The rhythm comes first, and the notes afterwards,** at your own pace. Playing the tune in time, as in the first draft, needs notes that sound without any delay, and is hard with a mouse. A replay in time, during which you hit the right keys, has the same two problems.
- **The metronome** ticks with a stronger tick for the first beat of a bar if a time signature is set.
- **Tapping has a dialog of its own,** as the user suggested. Every key can be a tap there, and there is room to show the rhythm. **Fill In** stays in Synthesize, as it needs the piano.
- **The dialog has bars and strong beats,** as the user asked, and the strong beats are only for the metronome.
- **Half time and double time are about the beats of a bar,** as two in 4/4 or 6/8, and four in 2/4. How fast you tap is another thing, for which the dialog has a tempo of its own that is never written.
- **The rhythm can be changed before it is used,** with the mouse and by typing, as the user asked.
- **6/8 starts in half time,** with two beats in a bar. So do 9/8 and 12/8, for the same reason.
- **The count-in is two bars, from 1,** and the metronome then waits for the first tap, as the user asked after trying it.
- **Any key but Esc taps,** and several can be used. Esc ends the tapping.
- **How long a key is held counts,** and rests come from that.

## To decide

The design has an answer to each of these, but they are matters of taste:

- **Drums have no rests.** The other way is to write them as for other instruments, which looks more like sheet music.
- **On the line, nothing else moves, and in the box, all that follows does.** Each is what is usual there: a drawing against time, and text. The line could also have a way to push the rest along.
