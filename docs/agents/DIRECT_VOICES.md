# Cast and direct the voices

How to cast characters who play off each other, direct them as a scene heats up, and improve a script once it can be heard, for an AI agent. The syntax is in [SCRIPT_BASICS.md](SCRIPT_BASICS.md).

## Cast for contrast

When one character leads and another gives way, such as an exacting boss and a nervous assistant, or a stern wife and a husband with an excuse, the voices should tell them apart before the words do. A cast that works well:

```text
Narrator: Amina; speed=1.2; tempo=1.2 [calm, measured]
Wife: Veronica; speed=1.1 [commanding, cold]
Husband: Jonah; speed=1.1; tempo=1.2; pitch=1 [tense, apologetic]
```

**This is an example, and not the cast to use every time.** Choose anew for each story, by the age, the accent and the temper of its characters, and use a variety of voices. What to copy is why these work:

| Role | Why it works | Look for |
|---|---|---|
| Narrator | Amina has a light accent and very clear diction, so every word is understood over the sounds. She is calm, and clearly not one of the couple. | Clear, articulate and even, and unlike the characters |
| The commanding one | Veronica is cold and sure of herself without having to shout | Controlled, stern or silky. A warm, amused or very polite voice can be just as firm. |
| The flustered one | Jonah is soft and soothing, so he sounds unsure at once, and has room to become desperate | Soft, gentle, young or eager. A deep, confident voice that loses its nerve works too. |

- **Anyone can have either role.** Go by the story.
- **Keep the defaults small.** The `speed` keeps the scene moving. The husband's `tempo=1.2` makes him nervous next to his wife, who takes her time, and his `pitch=1` makes him a little smaller. Other voices need other numbers, and many need none.
- **If the user wants to hear the room,** give `effect=room` to everyone who is in it, and not to the narrator, who then seems close to the listener and outside the scene.

## Direct them as the scene goes on

The mood does the most, and the settings only add to it.

**Make every change of pitch and tempo very small.** They go wrong easily: a little is heard as feeling, and a little more as a cartoon or a broken recording. If in doubt, leave them out.

| Setting in a dialog | Usual | The most, for one or two lines |
|---|---|---|
| `pitch` | 0.5 to 1 up, or 1 down | 2 up, as somebody breaks down |
| `tempo` | 1.1 to 1.2 | 1.4, at the very peak of panic |

**They add to the character's own.** The pitch is added, and the tempo is multiplied: with `tempo=1.2; pitch=1` in `Voices`, `[tempo=1.1; pitch=0.5]` is really a tempo of 1.32 and a pitch of 1.5. Keep the result to a tempo of about 1.7 and a pitch of about 3 at the very most.

- **Panic goes up in steps.** Start at `tempo=1.1; pitch=0.5`, go to `tempo=1.2; pitch=1` as it gets worse, and keep the most for the one moment when the character breaks. Let it fall back too, as people catch their breath.
- **The commanding one hardly changes.** Being steady is what makes them strong. Leave their tempo and pitch alone in most lines.
- **Slower can be colder.** `tempo=0.7` with `[amused]` or `[sarcastic]` draws out a line of a few words. Long ones drag.
- **A mood such as `[frantic and fast]` can already make the voice race.** Don't add a faster tempo. If the words are lost, slow it down, such as with `tempo=0.9`.

### Interrupt the one who babbles

Being cut off shows who is in charge better than any words. End the line with a dash, in the middle of a thought, and start the next early:

- **`delay=-0.5` is enough.** The natural pause of about 0.4 seconds is used up first, so it comes in right on the last word. For a real overlap, put `pause=0` on the line before.
- **Both are heard in full,** so end on words that can be lost, such as "Please don't—", and start the interruption with a short, hard one: "Talk?", "Enough."
- **Only two or three times in a scene.** In between, let one run on, and the other wait before answering.
- **Keep the author's words.** Interrupt only where the story does, or where a line breaks off.

### Show confidence and meekness with the volume

`volume` in a dialog multiplies the character's own, so 100 changes nothing. Most lines need none.

| Volume | For |
|---|---|
| `volume=75` | Somebody meek, worn out or ashamed, or a quiet, sarcastic aside, which can be more of a threat than a shout |
| `volume=150` | A sharp command, or a cry over loud sounds |
| `volume=200` | Rarely: a desperate outburst, or a voice that comes out very soft, such as a muffled one |

- **It isn't the same as a shout.** The mood has to ask for that.
- **Sounds can grow with the scene.** Cue the same storm at `volume=100`, then 125, then 150, and quieter again when it is over.
- **Leave room at the top.** With several loud lines or cues, put a volume for the whole script under the title, such as `[volume=50]`. It makes everything softer alike, and keeps the differences.

### An example

Another cast, with the same techniques:

```text
The Last Ferry
[volume=60]

Voices

Narrator: Penelope; speed=1.1 [calm, precise]
Ruth: Bianca [low, controlled, stern]
Martin: Gareth; speed=1.1; tempo=1.1; pitch=0.5 [nervous, apologetic]

Script

Narrator: The ferry was already a light on the water.

Martin: [meek, stumbling over his words; volume=75] I know, I know, I should have checked the time, it's just that the others—

Ruth: [cold, cutting him off; delay=-0.5] The others? You had the tickets.

Martin: [pleading; tempo=1.1; pitch=0.5] I did. I'm sorry. Please, can't we just—

Ruth: [quiet, final; delay=-0.5] No. Call them back.

Martin: [panicky, shouting; tempo=1.2; pitch=1] Wait! Come back!

Ruth: [sharp, commanding; volume=150] Louder.

Martin: [desperate, shouting; tempo=1.3; pitch=1.5; volume=150] Please! Come back!

Ruth: [amused; tempo=0.8; volume=75] There. That wasn't so hard.
```

## Listen, and improve it

Much can only be judged by ear. **Never generate the speech yourself,** as that uses the user's minutes. Suggest this instead, once the script is ready:

1. The user generates the speech in the app, listens, and exports an MP3.
2. They give you the MP3, and say what bothers them, and about when.
3. You change the script, and tell them which of the changes use minutes when they generate it again.
4. They export it again, and so on, until it is right.

**Use what you can of the MP3.** If you can hear audio, listen to it. If you can only run programs, a transcript with the time of each word shows gaps, overlaps and words that came out wrong, and a loudness meter shows sounds that cover the words. If you can do neither, say so, and work from what the user hears. Never say that you have heard something that you haven't.

| What is wrong | What to change | Uses minutes |
|---|---|---|
| A sound covers the words, or can't be heard | The `volume` of the sound or its cue | No |
| One sound of several in a recipe is too loud or soft | Its force, `f=`, or a cue of its own with another `volume` | No |
| A sound comes too early or late | The `delay` of its cue | No |
| A character is too loud or soft next to the others | The character's `volume` | No |
| A reply comes too late, or an interruption misses | `pause` or `delay` | No |
| A voice sounds like a cartoon, or breaks up | `pitch` or `tempo`, nearer to none | No |
| The feeling is wrong | The mood | Yes |
| A word is said wrong | A pronunciation | Yes |
| There is a gap between two words that belong together | Join them: `Feelingit is harder.` for "Feeling it is harder." | Yes |

- **Join words only after somebody has heard the gap,** never on a guess. Put a `//` comment above the line that says it is on purpose, or the next reader will correct it. Leave words that you find joined in a script as they are, unless the user says that they are a mistake.
- **Make the free changes first,** and all those that use minutes together. Only the dialogs that you changed are generated again.
- **Change only what is wrong.** A line that the user likes may never come out the same way again.

---

End of DIRECT_VOICES.md
