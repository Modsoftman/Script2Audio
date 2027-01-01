# Tapping a rhythm

Read this before you change **Tap Rhythm…**, the dialog of **Synthesize…** where a rhythm is tapped on the keyboard, along with a metronome, and then written in the recipe as notes that are all the same. The real notes are filled in afterwards, as [sounds.md](sounds.md#the-dialog) says under **Fill In**. What the dialog does is in [the help](../help/HELP.md#tap-a-rhythm). This page has what the code can't show.

| File | What it does |
|---|---|
| `api/Rhythm.cs`, `api/WrittenNote.cs`, `api/TappedRhythm.cs`, `api/Metronome.cs`, `api/SynthEditorRhythm.cs` | Rhythms that are tapped, drawn or typed, before they go in a recipe |
| `gui/TapWindow`, `gui/RhythmLine.cs`, `gui/RhythmStaff.cs`, `gui/TapPlayer.cs`, `api/TapSound.cs` | The dialog for those, its line of blocks and the notes over it, and its clock and sound |

## Rules

- A rhythm that is tapped is a `TappedRhythm`, which `Round` makes a `Rhythm` of: notes and rests with exact lengths, without pitches. Nothing in either knows about a clock or a window. The changes for the mouse mustn't move anything but the note that they are for, and `RhythmDraft` never rounds again what was changed by hand, or that would be lost. `SynthTuneReader.ReadNoteLength` reads the lengths that are typed, as it does those of a recipe.
- `TapWindow` takes every key, in `OnAnyKeyDown`, before anything in the window does, both while a rhythm is tapped and for half a second after that. Otherwise Enter would use the rhythm, Esc close the dialog and Space press a button. `HelpLink` sees F1 even before that, so it asks `TakesKeys`. The time of a tap is read first thing, before anything is drawn.
- What a tap is compared with is what is heard, not what was sent to the device: `TapPlayer.Now`. It only keeps 20 ms of sound waiting, as a tap is heard that much later. With 10 ms there were gaps, and `AudioOutput.Played` alone jumps by 10 ms. `TapClock` is the same without sound, which the tests get from `SamplePlayer.OpenTaps`.
- `TapSound` makes the ticks and the tones, and isn't part of `Synthesizer`, so that a change to it never counts as one to the sounds of scripts.
- What is written has to be right at any time. So the notes are real ones, with the pitch of the last note before the cursor, and not a new sign for one that is missing. Nothing breaks if the user stops halfway, and old versions of the app can read it. The frames of **Fill In** are only in the window.
- The tapping tempo and the strong beats are only for the dialog, and are never written. The user had the strong beats taken out of the recipe, where **Accents** does that.
- A time signature that is chosen in the dialog is always written, also 4/4 where none is set, as only then does the first bar start at the rhythm.
- No tap and no rhythm may be lost: not by a key that is pressed too late, by rounding, by **Cancel**, which has Synthesize keep it for the next time, or by a recipe that gets too long, which is written all the same and then says what is wrong.
- What the line shows must not depend on colors alone, and a screen reader gets the durations as text.

## How it is rounded

- The times when a note starts and ends are rounded, and not how long it is, or the errors would add up.
- The user chooses the steps. Found by themselves, they would make a mixture of dots, triplets and sixteenths of slightly uneven taps, which nobody meant. The real times are kept, so another step rounds them again.
- With the metronome, the steps stay on its beats, and start again at each bar line. Without it, nobody keeps exactly to a tempo that they can't hear, so after each tap the steps move half of the way to where it was. That follows somebody who is a little fast or slow, but one uneven tap doesn't move everything after it.
- Two taps never get the same step: the second gets the next one. Only the end of a fixed number of bars can leave no room, and the dialog then says so.
- A short gap is never a rest, as a finger has to come up before it can tap again. Keys that go down together are one note.
- Drums can't be held, so only when they are hit counts, and they have no rests, but for one before the first hit. So their line has notes and no blocks. Blocks that lasted until the next hit were there first, and the user found them wrong.
- A length is always one word, such as `8*5`, and never a tie, which would be two notes to fill in. Ties are only in the notes that are drawn over the line.

## The metronome and the delay

- It is steady, also where the recipe has a ramp of the tempo or rubato, as nobody can tap along with a beat that they can't foresee.
- A bar always starts with the rhythm, so that the count-in starts at 1. Ticking the bars of the recipe was tried, and was confusing.
- Half time and double time are how many beats a bar is felt in. They change neither the tempo nor what is written. 6/8, 9/8 and 12/8 start in half time.
- **Hear my taps** is off at first. A tone was heard about 25 ms after its key on one computer with speakers, and even that can put somebody off the beat.
- Bluetooth adds a delay that Windows doesn't tell, often 0.2 seconds, so there are two settings for it, one for pressing keys and one for letting them go, and **Calibrate** finds both. It takes the middle one of how late the taps were, and changes nothing if they are too uneven. It is dimmed at a fast tempo, as a late tap could then be an early one for the next tick.
- **Calibrate** is a mode, as the user wanted to see where the taps landed: they stay on the line as they really were, without the new delays. **Calibrating…** shows for longer than it needs, so that the user notices that something is worked out.

## Decided

- **The rhythm comes first, and the notes afterwards,** at the user's own pace, which was the user's idea. Playing the tune itself in time was the first draft. It needs notes that sound without any delay, which can't be made that fast, and is hard with a mouse.
- **On the line, nothing else moves when a note is changed. In Durations, all that follows does.** Each is what is usual there: a drawing against time, and text.
- **The count-in is two bars, and the metronome then waits** for the first tap, as the user asked after trying it.
- **The notes are drawn over the blocks,** as they show at once whether the rhythm is right.

Ideas that were left for later: hearing the rest of the recipe while tapping, letters on the piano keys to fill in notes from the keyboard, triplets and straight notes in one rhythm, and opening notes that are in the recipe already, to change their rhythm and keep their pitches.
