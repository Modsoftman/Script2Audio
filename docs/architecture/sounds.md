# Sounds: files, synthesized sounds and foley

Read this before you change how sounds are read or made. [MUSIC_NOTATION.md](../MUSIC_NOTATION.md) has the notation, and [INSTRUMENTS.md](../INSTRUMENTS.md) what each sound is like.

| File | What it does |
|---|---|
| `api/SoundSampler.cs` | Reads any sound, from a file or a recipe, with its trims and tempo |
| `api/FlacDecoder.cs` | Reads FLAC files |
| `api/SoundCache.cs`, `api/Waveform.cs` | Decoded sounds that were played by themselves, and their shapes |
| `api/InlineSound.cs` | Cues that have their recipe in them |
| `api/SynthRecipe.cs` | Reads a recipe: its name, its options and where it ends |
| `api/SynthTune.cs`, `api/SynthTuneReader.cs`, `api/SynthTime.cs` | The notes: tokens, what they mean, and exact times |
| `api/Synthesizer*.cs`, `api/SynthTools.cs` | Make the audio |
| `api/FoleyExperimental.cs` | Unfinished foley, which needs a key |
| `api/SynthEditor.cs`, `gui/SynthWindow` | The **Synthesize…** dialog, with `gui/PianoKeys.cs`, `gui/DrumPads.cs` and `gui/RecipeMarks.cs` |
| `gui/TrimWindow`, `gui/TrimBar.cs`, `gui/WaveformView.cs` | The dialog that trims a sound |
| `gui/NameSoundWindow` | Asks for the name of a sound that moves from a cue to `Sounds` |

A recipe goes from its text to samples like this: `SynthRecipe` reads all of it, `SynthTuneReader` makes its notes a `SynthTune`, a `SynthClock` turns places into seconds, `Synthesizer` makes the samples, and `SoundSampler` treats them like those of a file.

## Reading sounds

- `SoundSampler` reads the sounds. It turns an Ogg Vorbis file or a FLAC into a WAV with 16-bit samples as it reads it, so everything after that only has to handle MP3s and WAVs. The NVorbis package, which decodes it, leaves out what is damaged or comes after the first recording without any error, so `DecodeOgg` checks for that, and refuses the file. `FlacDecoder`, our own, does the same for a FLAC. It reads every kind that other programs make, and not only what `FlacEncoder` does, so after a change to it, check it with files from `ffmpeg` too, if it is there.
- A sound that is `[tbd]` is still to be found. It is a good sound of 0 seconds, never a mistake or a warning. `SoundSampler.IsTbd` is the only thing that decides that, and `Resolve` keeps a folder from being put in front of it, so whatever handles the path of a sound has to use them. `SoundSampler.Load` gives it no samples, or some silence if it loops, so that the loop still takes its time, and `MixLayout.Tracks` leaves it out. `TryRead` gives none to play by itself.
- `SoundCache` keeps the sounds that were played by themselves or trimmed last, decoded, with their waveforms, because decoding a long one takes seconds. `MainWindow` shares its one with `TrimWindow`. The mix decodes its sounds apart from it, with `SoundSampler.Load`, at its own rate.

## Recipes

- What a sound plays is either the path of a file or a recipe in square brackets for a sound that the app makes itself, such as `[harp, C4 E4]`. `SynthRecipe` is the only thing that decides which it is, where a recipe ends and what is wrong with one, so both readers, the checker and the GUI all ask it. Use `SoundSampler.IsFile` before treating the path of a sound as a file. A recipe can go over several lines, with comments but no blank lines in between, so whatever divides the `Sounds` section into lines has to use `SynthRecipe.FindLast` first. A `ScriptDocument` keeps the lines as they are written.
- A cue can have the recipe of its sound in it, as in `{[wind]}` or `{gale: [wind]; under}`, for one that is used only once. `InlineSound` is the only thing that decides which cues are ones and when their names can be used, so both readers and the checker ask it. In a `Script`, that is a `Sound` whose `IsInline` is true, which isn't in `Script.Sounds`. In a `ScriptDocument`, `SoundCue.IsInline` is true, and its `Sound` is a `SoundEntry` that is in no list: `ScriptDocument.InlineSounds` finds them, and `FindSound` looks there too. Its name only lasts while it plays, but nothing else can have it. It stays the same object while it is typed, so that the cues that use its name follow it, and `AddMissing` never lists it. `NameSound` moves it to `Sounds`, and must never change what is heard. Whatever is for every sound of a script has to handle these as well.
- [docs/MUSIC_NOTATION.md](../MUSIC_NOTATION.md) describes the notes of a recipe. `SynthTune` divides them into tokens, and `SynthTuneReader` reads those, and is the only thing that decides what is wrong with them, and which word is to blame, in `blamed`, so a new mistake that is about an earlier word has to set that. It writes out what repeats before it reads anything else, so nothing after that knows about repeats. For the drum machine and for foley, the key of a note is the index of its name in `SynthRecipe.Drums` or `SynthRecipe.Foley`, so everything that has keys also works for those, as long as it is given that list, which `SynthRecipe.FindHits` finds. The force and the unevenness are only for foley. A `SynthNote.Start` leaves out how early or late a hit is, which only `Synthesizer.MakeFoley` adds, so that places stay exact. Places are exact, as a `Fraction` of quarter notes, and only a `SynthClock` makes seconds of them, or parts with different fractions would drift apart. A tune that never uses the pan has to stay exactly as it was before there was one.

## Making them

- `Synthesizer` makes the sounds of recipes from numbers alone, with what is in `SynthTools`, so that they are the same on every system, and need no file or package. People's scripts rely on how they sound, so a change to either mustn't change a sound that is there already, unless the user asks for that. `SynthesizerTests.SoundsTheSameInEveryVersion` shows if it did. Its random numbers come from `SynthRandom`, never from .NET. Its instruments that imitate real ones are in `SynthesizerInstruments.cs`, the piano in `SynthesizerPiano.cs`, the drums in `SynthesizerDrums.cs`, and foley in `SynthesizerFoley.cs`. All but the drums and foley make several notes at a time, in `MakeSeveral`, and the order mustn't matter. In those that are held, each note has random numbers of its own. The others share one sequence, so each method such as `PluckHarp` takes its numbers from it at once, with `SplitOff`, and returns a function that does the slow part later. Foley is the exception to all of this: its hits are the recordings in `api/foley`, which are built into the library, because hits made from noise and tones sounded musical and not real. `VaryHit` only changes a recording, and adds nothing to it. Never change, add or take away the recordings of a hit once it has been in a release, as that changes which ones scripts get. A new hit needs recordings that we may distribute, named from the softest to the hardest, and its name in `SynthRecipe.Foley`.
- `FoleyExperimental` adds hits to foley that aren't finished, and does nothing without its key. If the folder `foleyx` is there, which Git ignores, read `foleyx/CLAUDE.md` before you change anything about foley or make a release.

## The dialog

- `SynthEditor` is all the logic of the **Synthesize…** dialog, `SynthWindow`: the text of the recipe, the cursor, and what each button and piano key does to them. The text is the only state, and everything else is read from it. `SynthWindow` makes the changes through the selection of the box, so that its own undo works, and it makes the audio in the background once the recipe has been left alone for a moment, so that Play is quick, and cancels it if the recipe changes. `PianoKeys` and `DrumPads` only draw the keys and the hits, and `RecipeMarks` the notes that are played and the mistake, over the box. After a change to the notation, change `SynthTuneReader`, `SynthEditor`, `docs/MUSIC_NOTATION.md` and `docs/example/synthesized_sounds.s2a`, which has an example of everything.
