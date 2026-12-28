# Design: effects and pan

The pan and the first effect, `through-door`, have been built, and [mix.md](../architecture/mix.md#pan) has their rules. The other effects are a proposal. The design adds two settings to characters, dialogs, sounds and cues:

- **`effect`** says what a voice or a sound is heard through or where it is: a telephone, a door, a cathedral.
- **`pan`** says how far to the left or the right it is.

```text
Voices

Mara: Nadia; pan=-25
Tom: Victor; pan=25
Operator: Amina; effect=phone

Sounds

storm: sounds/storm.wav; volume=60

Script

{storm; under; loop}

Mara: [effect=cathedral] Is anybody in here?

Operator: Hold the line, please.

{storm; under; loop; effect=through-door}

Tom: That's better. Leave it shut.
```

## The rules that it has to keep

1. **It costs no minutes.** Neither setting is sent to TaskAGI or is in the key of `SpeechCache`.
2. **It never moves anything.** Adding, changing or removing either one leaves every dialog and cue starting where it did. Echoes ring on over what comes next.
3. **A script without them sounds exactly as it does now,** down to the samples.
4. **What is heard is what is exported,** and playing from the middle sounds the same as playing from the start.
5. **The tracks of a multi-track export still add up to the mix.**

## What the user writes

### Effect

| Name | What it sounds like | How it is made, to start with |
|---|---|---|
| `phone` | The other end of a telephone | Built. Only 500 to 2,800 Hz, 8 dB louder around 1,800 Hz, and slightly distorted. 300 to 3,400 Hz, what a real telephone carries, wasn't enough of an effect for the user |
| `radio` | A small radio or a walkie-talkie | Built. Only 700 to 2,500 Hz, and heavily distorted. The user chose the roughest of three |
| `loudspeaker` | An announcement in a station | Built. Only 500 to 3,600 Hz, with a horn that rings at 750, 1,500 and 2,700 Hz, overdriven until it is cut off, echoes for about 0.9 seconds, and two more loudspeakers after 95 and 210 ms. The user asked for more of both the distortion and the loudspeakers than in the first samples, but less echo |
| `through-door` | Behind a closed door or a wall | Built. Little above 700 Hz, and less still above 1,800 Hz. The user chose it by ear, over one that let more of the consonants through |
| `thoughts` | Inside someone's head | Built. Warmer, with soft echoes for about 1.1 seconds, 14 dB quieter than the voice, and the two sides 60 degrees out of phase. The user wanted it to come from behind. At 90 degrees, something was missing, and at 180 it is silent in mono |
| `room` | A small room | Built. Echoes for about 0.3 seconds, 22 dB quieter than the voice. At 0.8 seconds, the user found echoes that were just as quiet too much |
| `hall` | A large hall, a church or a station | Built. Echoes for about 2.3 seconds, 20 dB quieter than the voice |
| `cathedral` | A cathedral or a cave | Built. Echoes for about 3.9 seconds, 14 dB quieter than the voice |
| `distant` | Someone who shouts from far away outdoors | Built. Little below 400 or above 1,800 Hz, no echoes, 9 dB quieter, and swelling and fading by up to 4.5 dB as if the wind carried it. The user liked that better than without the wind, or with a faint echo |
| `outside` | In the open, with nothing close by | Slightly less of the lowest sounds, and one or two faint, separate echoes in place of a room's |
| `none` | As it was generated or recorded | Turns off the effect of the character or the sound |

**`distant` and `outside` were far too echoey** in the first samples, which had an echo at -15 dB after 130 ms for `outside`, and for `distant` six echoes from 61 to 367 ms that were louder than the voice. Try them with little or no echo, and have the user listen before they are built. The same goes for every effect: make samples from speech that is kept, outside the app, and build the one that is chosen.

The frequencies and levels are first guesses, to be tuned by ear.

- **The nearest one counts,** as for a speed. A dialog's replaces its character's, and a cue's replaces its sound's.
- **There is one at a time,** and it has no strength. The volume does the rest.
- **Each leaves a voice as loud as it was,** except for `through-door` and `distant`, which are meant to be quieter. The figures in **Voices** and **Sounds** show what is left of the difference.
- **An unknown name is a mistake,** and the message lists the names.

### Pan

A number from -100, the left, to 100, the right. 0 is the middle, and the default. That is the same scale as `p=` in the [musical notation](../MUSIC_NOTATION.md).

- **The nearest one counts.** Adding them, as for a pitch, would make it hard to say where someone is.
- **Echoes aren't panned.** A voice at the left of a cathedral still fills it.
- **The help should suggest 15 to 40 for people who talk to each other.** At 100, a voice is in one ear only, which is tiring in headphones.

### Where neither can go

- **The lines of options for the script, all the voices and all the sounds.** Moving everybody to one side is no use, and the script's own would raise the question of whether it is for the sounds too.
- **`stop`, `wait` and `loop=0` cues.** None of them starts any audio. This is the rule that tempo and pitch have.

## How it works

The two are applied in different places. An effect makes other audio, so it is part of decoding. A pan is only a gain for each side, like a volume, so it is part of the mix, and is heard at once.

```text
speech or sound file
   -> trim -> tempo and pitch -> find where the speech ends -> effect     ClipAudio, once, kept
   -> gain, ramp and pan                                                  MixClip.AddTo
   -> room for speech, then the limiter                                   MixRenderer
```

An effect can't be applied while the mix plays. `MixRenderer` can start anywhere, and gives the same samples as from the start because its limiters settle within `StepsBefore`, 1.2 seconds. The echoes of a cathedral take four.

### The new class

`api/VoiceEffect.cs` has the names, what each is made of, and one method that is given samples and returns them changed, with the echoes apart. It is the only thing that knows what an effect is, so both readers, the checker, the completion and the panel ask it for the names.

It uses `SynthFilter` and `SynthReverb`, which are there already. **Don't change or move them.** They are in `SynthTools.cs`, which is in the fingerprint that `SynthVersions` checks, so even a comment there has every synthesized sound that people have kept made again. The new file doesn't go in a `SynthFile` area, as it doesn't change what a recipe makes.

### Echoes are a clip of their own

This is the main decision, and is built, but with the name `Echoes` in place of `Room`. `ClipAudio` gets a `Room`, another `ClipAudio` with only the echoes, in stereo, or null. `MixLayout` puts both in the mix at the same start, and `MixClip.Room` leads from one to the other.

If the echoes were mixed into the speech instead:

- **The script would move.** `ClipAudio.SpokenLength` is where the speech ends, and what a `pause` counts from. Echoes would put it later.
- **They would be cut off.** A dialog's clip stops at the end of its pause, so `pause=0` would silence a cathedral at the last word.
- **Subtitles would drift.** `SpeechTimer` finds words by the pauses between them, and echoes fill those.
- **A pan would move the room** along with the voice.

The end of the speech also has to be found before the effect is applied, because a filter makes the last sounds quieter, and could put them below the -50 dB that counts as silence.

What follows the room clip:

| Where | Change |
|---|---|
| `MixLayout.Add` for a dialog | Adds the room clip, which ends when the echoes do. `now` doesn't count it |
| `MixLayout.Length` | Includes it, so that the last line of a script rings out |
| `MixClip.IsSpeech` | Becomes a property that is set. It is now worked out from `Audio`, which wouldn't do for the room of a dialog |
| `StopAt`, `AddRamps` | A sound's room stops and ramps with it |
| `FindTracks` | It goes in the track of its character or sound, so the tracks add up |
| `MixLimits` | It belongs to the same block, so the marks count it. `BlockClips` still has only the main clip |

`phone`, `radio` and `through-door` have no echoes, so they need none of this.

### Sounds

- **Played once,** a sound works as a dialog does: `{knock; effect=hall}` lets the script go on when the knock ends, and its echoes ring on.
- **Stopped early,** its echoes stop too, with the same short fade. The echoes were made from the whole sound, so later ones would be of something that never played. A `ramp-start` on the `stop` hides it.
- **In a loop,** the echoes are mixed into the loop, and wrap around from its end to its start, as `SynthTrack.AddReverb` does with `isLoop`. The loop stays as long as it was, and nothing in the code that joins loops needs a room. The price is that a pan moves its echoes too.

### A loop that changes its effect

In the example at the top, the storm has to go on when the door shuts, not start again.

This is built. An effect never changes how long a loop is, so the same place in both is the same moment of the storm. So two loops also join if their `SoundSample`s differ only in the effect. The new one starts at the old one's offset, and blends from it over a quarter of a second, or over the cue's `ramp-start` if that is longer. The user chose it by ear, over a storm that only got louder.

A new pan goes there over a quarter of a second, or over the cue's `ramp-start` if that is longer, so that it can't click. A long one makes a car drive past.

### Pan

`MixClip` gets a gain for each side, which `AddTo` multiplies by `GainAt`. With `x = (pan + 100) / 200 × 90°`:

- **One channel,** which is all of TaskAGI's speech: `left = √2 cos x`, `right = √2 sin x`. It sounds about equally loud everywhere, and both are 1 in the middle.
- **Two channels:** the side that it moves away from is faded into the other one, as the web's `StereoPannerNode` does. Turning one side down instead would lose whatever is only there.
- **0 skips all of it,** so that rule 3 holds exactly.

Two things have to know about it:

- **`MixLayout.Channels`** is 2 if any clip has a pan. So one panned line makes the whole export stereo, as one stereo sound does now.
- **`MixClip.MostGain`** has to include it: up to √2 for one channel, and 2 for two. `MixLimits.FindLoudSteps` skips every step that can't be too loud, so it would miss marks without this.

In a mono export the sides are averaged, so a voice at 100 is 3 dB quieter there than one in the middle, and at 30 about 0.2 dB. The help should say so.

### Playing one entry by itself

- **A dialog:** `DialogSampler.GetAsync` returns the MP3 as it is unless there is a tempo or a pitch. A pan is applied by `SoundSampler.LoadToPlay`, with the same `Panning` as the mix. With an effect, whose echoes go on after the end, it should lay out its one-dialog `Script` with `MixLayout` instead, without the delay and the pause, and render that.
- **A sound or a cue:** `SoundSampler.LoadToPlay` applies both after the tempo and the pitch, and mixes the echoes in.
- **The Trim window and a pronunciation** leave them out. One is about the file, and the other about the word.

### Keeping it up to date

- **The effect** goes in the key of the clip in `LiveMix`, and in `SoundSample`, which is the key for sounds.
- **The pan** must stay out of both, or every change would decode the clip again. `Mixer.ReadSample` leaves it to `MixLayout`, as it does the volume.

## What it costs

- **Time:** `SynthReverb` took 0.28 seconds for a minute of audio, both sides, on this computer. An hour of speech in a cathedral is about 17 seconds of one processor's work, shared between the workers of `ClipCache`. Filters are much cheaper.
- **Memory:** echoes are stereo, so a dialog with them takes three times what it did: about 17 MB a minute instead of 6. A whole audiobook in a cathedral would be about 1 GB an hour. If that is a problem, keeping the echoes at half the rate halves their part, and nobody would hear it.

## Everything to change

[overview.md](../architecture/overview.md#a-setting-on-a-character-a-sound-a-dialog-or-a-cue) has the list for a new setting. For these two:

| Part | Files |
|---|---|
| Reading and writing | `Script.cs`, `ScriptParser`, `ScriptDocument`, `ScriptDocumentFile`, `ScriptDocumentChecker`, `ScriptCompletion` |
| Not losing them | `ScriptChange.ReadSettings`, `CopySettings` and `DropSharedSettings` in `ScriptDocument`, `IsSame` in `ScriptImporter`, `DialogSampler.Read` |
| Audio | `VoiceEffect` (new), `ClipAudio`, `MixClip`, `MixLayout`, `MixLimits`, `LiveMix`, `Mixer.ReadSample`, `SoundSampler`, `DialogSampler` |
| The panel | A list for the effect and a number for the pan, for a character, a dialog, a sound and a cue. `HelpTopic` for F1 |
| Documents | `SCRIPT_FORMAT.md`, the help, `FEATURES.md` and the website, `STORY_TO_SCRIPT.md`, `mix.md`, `speech.md` |

`STORY_TO_SCRIPT.md` should tell agents to use `phone`, `radio` and `through-door` where the story says so, and to leave the pan alone unless they are asked. `SCRIPT_FORMAT.md` should say that version 1.6.0 and older report both as mistakes.

## Steps

Each can be released by itself.

1. **Pan.** Done. It took the settings through every file above. A loop that carries on with another pan is in it too.
2. **Effects without echoes:** `through-door`, `phone` and `radio`. Done.
3. **Effects with echoes,** and so the room clip. `room`, `hall`, `cathedral`, `thoughts`, `distant` and `loudspeaker` are done. Only `outside` is left, if it is ever needed, and always with samples first.
4. **Loops that change their effect** while they play. Done, before the effects with echoes, as the storm in the example needed it.

## Tests

These are worth keeping, as each failure would be bad audio that is easy to miss:

- An effect with echoes moves no block, at any `pause`, and the echoes go on after the dialog.
- A script with neither setting renders the same samples as before. This is a temporary test, against audio made before the change.
- With both, rendering from the middle gives the same samples as from the start, and the tracks add up to the mix. `MixerTests` and `TrackMixerTests` do this already, so they only need a script with both.
- Changing either one finds the same kept speech, so nothing is paid for again.

How an effect sounds has to be judged by ear, with a few voices of each kind and a knock. Speech that is kept already will do, so it needs no minutes. Check subtitles on a long script with `phone` too, as `SpeechTimer` goes by how loud things are.

## Left out for now

- **A place for a whole scene.** A scene in a cathedral needs the effect on every line. An option on a section's heading would be the natural way, but headings must never change the audio today, and a phone call in a cathedral would need two effects at once. It is the most likely thing to be asked for next.
- **Movement of anything but a loop.** It would be a `pan-end`, beside the ramps. Synthesized sounds have `p~` for it already.
- **A strength, or more than one effect.** `effect=phone` leaves room for either later.

## To decide

**Should there be a way to give a whole scene an effect at once?** For example, everything from one heading to the next could be in a `cathedral`, without `effect=cathedral` on every dialog and cue. It is left out for now, as steps 1 to 3 are the same either way, and it can be added after them.

Decided: a dialog's pan replaces its character's, so that `pan=30` always means the same place, and there are ten effects, with `distant` and `outside`.
