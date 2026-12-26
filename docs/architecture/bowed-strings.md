# Bowed strings from recordings

What was learned from making the `cello`, for the violin, the viola and the double bass. The rules that the finished cello has to keep are in [sounds.md](sounds.md). This page is about how to get there: what went wrong, how it was heard, what the cause was, and in which order to work.

The numbers are the cello's. Use them to start from, and expect to change those that depend on the pitch or the size of the instrument.

## What went wrong, and why

| What the user heard | The cause | What put it right |
|---|---|---|
| Slides don't sound like a glissando, and the top is no longer a cello | One recording was stretched over the whole slide | A recording for every half step, never moved by much more than one |
| Slides sound like steps | It went from one recording to the next at once | `ReadAlong` blends the two keys on both sides of the pitch all the time, with their waves lined up |
| Quick notes sound like an organ | Notes faded in, and ran into the next | A bite at the start, and a release of 0.035 seconds if another note follows |
| Quick notes have too much articulation | Bite, fade and a sudden end add up to a gap of 5 to 8 dB between notes | Above four notes a second, less of all three, and a little overlap. The gap is now about 3 dB |
| Notes at four a second sound like a synthesizer, though slower and faster ones are good | Vibrato came after 0.15 seconds, so the pitch moved by only 2 to 5 cents in the whole note | The shorter the note, the sooner vibrato starts, down to 0.13 seconds, where there is none |
| Some notes have a wow | The recording wobbles, and `Continue` repeats its short steady part, wobble included | Pitch and level were made exact in the recording, from the phase of its strongest overtone |
| Vibrato sounds like a tape that runs unevenly | The resonances of the body moved along with the pitch | `AddWood`, whose resonances stay where they are, and vibrato of which no two waves are the same |
| High notes sound like a flute or a clarinet | Four causes, below | All four had to be put right |
| Open strings stand out in a scale | D3 and A3 were recorded on open strings | The same notes fingered on the string below |

### High notes like a flute

This took the most attempts. Making the high notes brighter as a whole didn't help. These did, together:

1. **Overtones.** With one microphone in a room without echo, each note has odd peaks of its own. In the worst, D5, one overtone was 14 dB above all the others, which is a whistle. Each overtone was brought close to the average of the same string at that frequency, over all the notes on it.
2. **Under the note.** The body makes a low, woody noise below the pitch, 20 to 25 dB above the silence and louder as the bow starts. The filter that took away the rumble of the room took it away too. `AddBowNoise` puts it back, along with the hiss of the bow.
3. **Vibrato.** High notes need about twice as much, and sooner: from 33 to 45 cents to each side at D5 and above.
4. **Wood.** With almost twice as much of it there, vibrato makes each overtone shimmer in its own way.

All of it fades in with the pitch, over an octave, so that no note is where the sound changes. The user chose the strongest version that was offered, so don't be timid.

## What to look out for in the recordings

- **Check that each note is the note that the file name says.** The cellist drifted by up to 240 cents within one scale. Tune every note by itself, and check the octave by its overtones, because the strongest one often isn't the lowest.
- **Choose the string for each note as a player would.** The file names say which string it is (`sulA`). Take the lowest note of each string but the lowest one from the string below, so that it isn't an open string.
- **Look for vibrato in the recordings.** The cello's had none, which is why the code adds it. If a violin or viola recording has its own, adding more makes two that fight each other, so either it is taken out first, or that recording isn't used.
- **Only about half a second is steady.** Everything in it is heard again and again in a long note.
- **Take away the hiss with care.** Whatever is removed below or between the overtones may be what makes it a real instrument. Compare the recording with the silence before it, first.
- **Evening out the overtones brings up noise.** Measure the noise between the overtones of each note before and after. In two of the 138, it was better to use the next touch of the same note.
- **Measure an overtone over a narrow band, and not at one frequency.** A recording that is a cent or two off reads far too low at its high overtones, which were then made up to 13 dB too loud.
- **Make all the notes equally loud and about as bright as their neighbours.** `v=` decides how loud a note is, and the touch only picks the recording.

## What to expect from each instrument

These haven't been tried yet, so check them.

- **Violin, from G3.** Most of its range is where the cello was the hardest, so begin with the high notes and not with the low ones. `HeightOf` starts at D4 and is full at D5, which would be nearly the whole violin. It has to depend on the instrument. The open strings are G3, D4, A4 and E5. The body is smaller, so its low noise and its resonances are higher than the cello's, and the echoes in `AddWood` are shorter.
- **Viola, from C3.** It is between the two. The open strings are C3, G3, D4 and A4.
- **Double bass, from E1.** The user chose it as it was, only louder, with no change to its tone: about as loud as the cello. The open strings are E1, A1, D2 and G2. Low notes take longer to start, and vibrato is narrow and slow. Small speakers hardly play the lowest notes, so check that their overtones are heard.

Most of `BowCello` should become one method for all of them, with what differs in a record for each instrument, as the woodwinds and brass have. The cello has to sound exactly the same afterwards. `SynthesizerTests` shows that.

## In which order to work

1. Measure every recording: its note, pitch, length, loudness, string, noise and overtones.
2. Prepare one recording for each half step and touch, and check all of them with numbers: pitch, level, brightness beside the neighbours, wobble, noise.
3. Put the sound in, and render the same set each time, so that versions can be compared: slides, the highest notes, each string slowly, a slow tune, something slurred, and quick separate notes.
4. Render scales over the whole range at 1, 2, 4, 7 and 10 notes a second, separate and slurred. They showed faults that no piece did. **Do this before the first version goes to the user**, as for the cello it came late.
5. Ask the user, with two or three versions that differ in one thing, equally loud, one after the other in one file, with the times. Say what to listen for.
6. When something sounds wrong, first measure how that note differs from one that sounds right. Guessing at it took more attempts each time.

What the user has said is good must stay as it is. Limit each change to the notes that it is for, by their length or their pitch, and check that the others come out the same, to the byte if possible.

Numbers can show that something is wrong, but not that it sounds right. Only the user can say that.
