# Story to Script

**Read this file to the end before you do anything else.** It is the index to all the others.

Your task is to turn a story into a script for script2audio: an audiobook with a voice for each character, spoken by TaskAGI's voices and directed by you. Be faithful to the author, and direct it as an experienced director would.

## What else to read, and when

| When | Read |
|---|---|
| **Always,** before you write | [SCRIPT_BASICS.md](SCRIPT_BASICS.md): the syntax |
| **Always,** before you choose the voices | [voices/English.md](voices/English.md), or for another language, [voices/VOICES.md](voices/VOICES.md) |
| The story needs a sound: a knock, footsteps, a storm, music | [SCRIPT_SOUNDS.md](SCRIPT_SOUNDS.md): which to use, and how to cue them |
| The app can make that sound itself | [SOUND_CHEAT_SHEET.md](SOUND_CHEAT_SHEET.md): how to write it |
| The story has chapters, or is too long to write in one go | [LONG_STORIES.md](LONG_STORIES.md) |
| You want to see how a finished script puts sounds, music and scenes together | [example_script.s2a](../example/example_script.s2a), 9 KB |
| You need examples of foley, weather, signals or backgrounds | [synthesized_sound_effects.s2a](../example/synthesized_sound_effects.s2a), 9 KB |
| The story needs several effects | [effects.s2a](../example/effects.s2a), a script with every one, 9 KB |
| Characters clash, plead or interrupt each other, or the user has listened to the script and wants it better | [DIRECT_VOICES.md](DIRECT_VOICES.md): casting for contrast, small changes of tempo, pitch and volume, and how to improve a script from an MP3 |
| There is no cover, and you can generate images | [MAKE_COVER.md](MAKE_COVER.md) |
| You need something rare, or can't explain a mistake | Only the heading that you need of [SCRIPT_FORMAT.md](../SCRIPT_FORMAT.md). `SCRIPT_BASICS.md` ends with a list of them. |
| The cheat sheet doesn't have what a sound needs | Only the heading that you need of [INSTRUMENTS.md](../INSTRUMENTS.md), on what each sounds like, or [MUSIC_NOTATION.md](../MUSIC_NOTATION.md), on the notes |

Read nothing before you need it, to leave your context for the story. Each file but the two scripts ends with `End of` and its name. If you don't see that, get the rest or ask the user for it.

## The author's words

Read the whole story first. Then keep its wording, order, dialect, repetitions and profanity. Don't summarize, modernize, censor or add anything, but for the changes below.

**Give speech to its speaker, and drop the "she said"** that the voice makes unnecessary:

| In the story | In the script |
|---|---|
| “Where were you?” she asked. | `Sarah: Where were you?` |
| “Where were you?” she whispered nervously. | `Sarah: [whispering, nervous] Where were you?` |
| “Where were you?” she asked, putting down her glass. | `Sarah: Where were you?` and then `Narrator: She put down her glass.` |
| “Still raining?” he asked, not turning round. | `Narrator: Peter didn't turn round.` and then `Peter: Still raining?` |
| “I suppose,” he said, “that we could try.” | `James: I suppose that we could try.` |
| “I suppose,” he said, closing the book, “that we could try.” | `Narrator: He closed the book.` and then the same |

- **Every narrator's line has to be a complete sentence,** and never the end of the one before, such as "he asked, not turning round."
- **Keep the attribution** where the listener couldn't tell who speaks, as when the narrator of a first-person story has the same voice as the character, or where it says something that the voice can't.
- **Thoughts** are spoken by whoever thinks them, all in the same way, such as `[inward, barely voiced; effect=thoughts]`. Keep "she thought" if it could still be taken for speech. What a first-person narrator thinks is narration.
- **Announce the title and the chapters,** which are silent otherwise: `[#title]` at the start, and `[##title]` after the heading of each chapter. These are the only words that you add. Don't invent chapters.
- **Take out** quotation marks around speech. Brackets, braces and `/*` can't be spoken.

## The voices

- Go by the description of a voice, and by the story: age, temper, accent. Never make up a name.
- Make those who talk to each other easy to tell apart. A narrator of a first-person story has the voice of that character.
- Give each a default mood for how they always sound. Small changes of speed, tempo or pitch help too.
- **A cloned voice** is only for when the user asks for one. It reads moods and tags out loud, so never give it any.
- Use an [effect](SCRIPT_BASICS.md#effects) only for a voice that is heard through something, from afar, or in a large place such as a cathedral. The narrator has none unless they are there. Leave out `room` and `pan` unless the user asks for them.

## The acting

**A voice sees only its own dialog.** It knows nothing of the story, or of the line before. So say how to speak every line whose words alone don't show it, and most lines of an emotional scene:

```text
Sarah: [trying to sound unconcerned] Oh, really?

James: [quietly, suppressing his anger] I see.

Sarah: [coldly, quite deliberately] Get out.
```

- **Be subtle and specific.** Think of what they feel, want and hide, and let it change as the scene goes on.
- **One main emotion for each dialog,** at its start. If the feeling turns partway, start a new dialog for the same character, with `[pause=0.1]` on the one before if there shouldn't be a gap.
- **Only how it sounds,** never what the character does.
- **Direct the narrator as carefully,** such as `[hushed, building suspense]` or `[warm, amused]`, when the feeling of a passage changes.
- **Use a tag for every sound that the story gives a voice:** `[laugh]`, `[sigh]`, `[gasp]`, `[breathe]`, `[inhale]`, `[exhale]`, `[sniff]`, `[cough]`, `[yawn]`, `[clear_throat]`. Each makes the real sound, which `[nervous laugh]` may not. Put it among the words that it goes with, and don't have the narrator say it too. A dialog can't be only a tag, so a laugh without any words stays with the narrator. Rarely add your own.
- **A single laugh** goes after the first few words, as at the start it can come twice: `Sarah: [embarrassed] I can't believe [laugh] I said that.`

## The pace

The voices take their timing from the punctuation: a comma is a pause, a dash a beat, and an ellipsis a hesitation. Keep the author's, unless it would sound wrong. There is already nearly half a second between any two dialogs, which suits most of them. Change it only for a reason:

| For | Direction |
|---|---|
| A quick exchange | `[pause=0.15]` |
| An immediate answer | `[pause=0]` on the line before |
| An interruption | `[pause=0]` on the line before, and `[delay=-0.4]` |
| A hesitation | `[delay=0.5]` |
| Something sinks in | `[pause=1.2]` |
| A dramatic silence, or a new scene | `{pause 2}` |

When a sentence is divided between two voices, close the gaps, or it sounds like a mistake:

```text
James: [pause=0.1] If you open that door,

Narrator: [pause=0.1] He reached for the key.

James: you can't come back.
```

## The dialogs

- Each is generated by itself. Keep a speech together, and narration in units of thought of about 200 to 800 characters, or shorter where the pace needs it.
- **Stay under 1,200 characters.** The limit is 2,000, and lengths are easy to misjudge. Divide a longer paragraph between two sentences.
- A speech of several paragraphs is one dialog, or several with the name, and the mood, repeated.
- Add a pronunciation only for a word that you know and that a voice would get wrong.
- Put a `//` comment above anything that the user should decide.

## Check it

Look for:

- Text that was lost, repeated or given to the wrong speaker
- Emotional lines without a direction, and "said" that is still there
- Two dialogs without a blank line between them, above all two by the same character
- Someone in `Voices` who never speaks, or a file, such as a cover, that isn't there

If you can run commands, save the script and run this until there are no errors. It names the line of each mistake, and uses no minutes:

```text
script2audio --check story.s2a
```

**Never run it without `--check`** unless the user asks for the audio, as that generates the speech and uses their minutes. If you can't run commands, ask the user to open the script in the app, and to send you the mistakes that it lists.

Once the speech has been generated, changing the words, a mood, the voice, the speed or the language uses minutes again. Changing the tempo, pitch, pan, effect, volume, delay or pause is free.

## Hand it over

Save it as UTF-8 in a file that ends in `.s2a`. Then say where it is, what needs the user's judgment, and which sounds you added or still need a file. Suggest that they generate the speech, listen, and give you an MP3 with what bothers them, so that you can [improve it](DIRECT_VOICES.md#listen-and-improve-it). If you can't write files, reply with only the script as plain text, line 1 being the title, and put the rest in another message, or clearly after it.

If there is a cover, name it in `Metadata`. If there isn't and you can't make one, give the user a prompt for an image generator.

## Example

> **The Late Train**
>
> The platform was empty except for Ellen and a man with a suitcase.
>
> “Is this the last one?” she asked.
>
> “It was,” he said, looking at the clock. “It left at ten.”
>
> *He's lying*, she thought.
>
> “Then why are you still here?” she whispered.

```text
The Late Train

Voices

Narrator: Simon; speed=0.95 [calm and unhurried]
Ellen: Nadia
// The story says nothing about the man's age, so this voice is a guess.
Man: Victor; pitch=-1

Script

Narrator: [pause=1.5] [#title].

Narrator: The platform was empty except for Ellen and a man with a suitcase.

Ellen: [a little uneasy] Is this the last one?

Man: It was.

Narrator: He looked at the clock.

Man: [flatly] It left at ten.

Ellen: [inward, barely voiced; effect=thoughts] He's lying.

Ellen: [whispering; delay=0.5] Then why are you still here?
```

---

End of STORY_TO_SCRIPT.md
