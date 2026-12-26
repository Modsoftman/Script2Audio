# Bowed strings from recordings

What was learned from making the `cello`, the `violin`, the `viola` and the `double bass`, for whoever changes one of them or makes another. The rules that the finished ones have to keep are in [sounds.md](sounds.md). This page is about how to get there: what went wrong, how it was heard, what the cause was, and in which order to work.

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

## What was expected from each instrument

- **Violin, from G3.** This one is done, and the user liked its first version, because it began with everything above. What it still needed is in the next section. This was expected: most of its range is where the cello was the hardest, so begin with the high notes and not with the low ones. `HeightOf` starts at D4 and is full at D5, which would be nearly the whole violin. It has to depend on the instrument. The open strings are G3, D4, A4 and E5. The body is smaller, so its low noise and its resonances are higher than the cello's, and the echoes in `AddWood` are shorter.
- **Viola, from C3.** This one is done, with nearly the violin's settings. It is between the two. The open strings are C3, G3, D4 and A4.
- **Double bass, from E1.** This one is done. The user chose it as it was, only louder, with no change to its tone, so its overtones weren't evened. Its vibrato is narrow and slow.

`Bow` plays all of them, and `BowedString` has what differs. The others have to sound exactly the same after a change to it. Compare the audio of the same pieces, to the byte.

## What the violin taught

- **Measure the noise that is added against the noise that is there.** The hiss for the cello came out at -22 dB, and the violin's recordings have about -30, so the user heard background noise. Begin with none, and add some only if the high notes sound like a flute.
- **Don't let the evening of the overtones raise anything above 9 kHz.** There is little there but hiss, which went up by as much as 14 dB.
- **Vibrato mustn't change the loudness, or it sounds like a wow.** On D5 it fell by 3 to 4 dB with each wave. The resonances of `AddWood` and the echo of the room both do that, as each has narrow dips that a wide vibrato goes in and out of. So `IsEven` keeps the loudness as it was before `AddWood`, measured over 0.024 seconds, which leaves only the shimmer of the overtones, and the room has a third of the cello's echo.
- **Choose the recording by the pitch without the vibrato.** Beyond 25 cents, a wide one goes back and forth between the recordings of two keys.
- **`AddWood` makes some notes stand out.** Its resonances added 3 dB to E6 and none to D6. `IsEven` takes that away too. Don't do it by making the recordings louder or softer, because a note that is repeated uses the one of the key beside it, and was then 5 dB off.
- **Trace the pitch and the loudness of a note every 20 milliseconds** when it sounds wrong, and turn off one part of the sound at a time. The first two guesses at the cause of the wow were wrong.
- **Vibrato differs with the instrument.** On the cello it grows in a long note. On the violin the user wanted it at once, and wider at first.
- **Find the notes of a recording by their pitch, and not by counting.** The player drifted by a quarter tone within a file, and played fewer notes than its name says. The nearest take for each key can be a half step away, or a little more at the top.
- **Measure the loudness as far ahead as back.** At first it was only measured back, which put it right too late, and a high note still wobbled by over 2 dB.
- **These recordings last about five seconds**, and are steady. Two and a half of them are used, so a long note repeats much less than on the cello.

## What the viola taught

- **Check the loudness within each recording after the overtones are evened, and not only as a whole.** On G4, the lowest overtone was strong as the bow started and then almost gone, so evening the steady part made the start 12 dB too loud. The same note on another string was fine.
- **An open string rings on when the bow leaves it for a higher one in a slur.** Without that, the low notes of a broken chord are cut off. The double bass is tuned in fourths, so a leap of a fourth is already another string there (`Apart`).

## What the double bass taught

- **Check the pitch from the very start of each recording.** The step that makes the pitch exact can lose its way where a note starts, and then spoils a good recording. It made G3 sag by 23 cents, which the user heard at once in a tune, and D#2 nearly a half step flat for a quarter of a second.
- **Measure that over at least 80 milliseconds, without the high overtones.** Over shorter times, hiss makes a good soft note look as if it wavered. One was nearly replaced by a worse one for that.
- **Compare the loudness of the notes in a tune, and not only in a scale.** What the room adds to a pitch and what chance adds to a note (`Uneven`) can come together. G3 was 2.5 dB too loud in the tune, and fine in the scale.
- **As much energy isn't as loud.** The body gave the violin's E5 5 dB more around 2600 Hz, where the ear is keenest. It stood out in a tune, though the levels said that it was like the others. `Harsh` makes that one softer and duller.
- **Compare the overtones of each note with those of its neighbours.** The double bass's A3 on the G string was almost a pure tone, with its octave 23 dB down in place of 6 to 16, and sounded hollow. A repeated note uses the recording of the key beside it every other time, so if only every other one stands out, its own recording is the odd one. The same note on the D string was fine.
- **Look for wolf notes.** On B2, the body fought the string, and the pitch wobbled by 60 cents at every touch. The same note on another string was fine.

## In which order to work

1. Measure every recording: its note, pitch, length, loudness, string, noise and overtones.
2. Prepare one recording for each half step and touch, and check all of them with numbers: pitch, level, brightness beside the neighbours, wobble, noise.
3. Put the sound in, and render the same set each time, so that versions can be compared: slides, the highest notes, each string slowly, a slow tune, something slurred, and quick separate notes.
4. Render scales over the whole range at 1, 2, 4, 7 and 10 notes a second, separate and slurred. They showed faults that no piece did. **Do this before the first version goes to the user**, as for the cello it came late.
5. Ask the user, with two or three versions that differ in one thing, equally loud, one after the other in one file, with the times. Say what to listen for.
6. When something sounds wrong, first measure how that note differs from one that sounds right. Guessing at it took more attempts each time.

What the user has said is good must stay as it is. Limit each change to the notes that it is for, by their length or their pitch, and check that the others come out the same, to the byte if possible.

Numbers can show that something is wrong, but not that it sounds right. Only the user can say that.
