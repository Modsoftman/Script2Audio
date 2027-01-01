# AGENTS.md

script2audio turns a script, a plain text file with the extension `.s2a`, into audio with the TaskAGI text-to-speech API. It is in C# (.NET 10): a command line app that generates the audio, and an Avalonia GUI that edits scripts, with undo, redo and a history, plays samples of the voices and the sounds, and generates the speech of single dialogs or the whole script. It mixes the script while it plays, so that changes are heard at once, and makes an audio file only to export it.

## Use the real TaskAGI API as little as possible

**Every real request can use up the account's quota. Test with `dotnet test`, which never touches the network, and call the real API only to learn something that `tests/FakeTaskAgi.cs` can't show.**

When a real call is needed:

- Test one thing, with the smallest script that shows it: one character and one dialog of a word or two, unless the thing being tested needs more. Don't use `docs/example/example_script.s2a` for this.
- Run it once. Keep the audio and examine that, rather than generating it again.
- Write the script and its audio in a temporary folder, not in the repository.

The smallest script makes one speech request:

```text
T

Voices

A: Amina

Script

A: Hi.
```

## Documents

Read what the task needs, when it needs it:

- [docs/architecture/conventions.md](docs/architecture/conventions.md): how code is written (C# style, class and method comments, files, formatters). Read it before you write or change any code.
- [docs/help/HELP.md](docs/help/HELP.md): the online help, for users. Read the part about whatever you change in the GUI, and keep it right.
- [docs/FEATURES.md](docs/FEATURES.md): everything that the app does, in brief. The script2audio page on modsoftman.com has the same list. Update it whenever a feature is added, changed or removed, and say that the website needs the same change.
- [docs/SCRIPT_FORMAT.md](docs/SCRIPT_FORMAT.md): the script file format, and the mistakes to report. All of it can be edited in the GUI and turned into audio.
- [docs/MUSIC_NOTATION.md](docs/MUSIC_NOTATION.md): the notes of the sounds that the app synthesizes, for users and for agents that write scripts.
- [docs/INSTRUMENTS.md](docs/INSTRUMENTS.md): what each of those sounds is like, for choosing one without hearing it. Its times and ranges were measured, so measure again after a new sound or a change to one.
- [docs/agents/SOUND_CHEAT_SHEET.md](docs/agents/SOUND_CHEAT_SHEET.md): a page about those sounds for agents that write scripts, with patterns to copy. It repeats parts of the two above, so keep it right when they change, and keep it short.
- [docs/TASKAGI_API.md](docs/TASKAGI_API.md): how the TaskAGI API behaves. Read it before you change `api/TaskAgiClient.cs`.
- [docs/agents/STORY_TO_SCRIPT.md](docs/agents/STORY_TO_SCRIPT.md): instructions for an AI agent that turns a short story into a script. They are for whoever uses them, not for work on the code, so follow them only when asked to convert a story.
- [docs/agents/SCRIPT_BASICS.md](docs/agents/SCRIPT_BASICS.md), [docs/agents/SCRIPT_SOUNDS.md](docs/agents/SCRIPT_SOUNDS.md), [docs/agents/DIRECT_VOICES.md](docs/agents/DIRECT_VOICES.md), [docs/agents/LONG_STORIES.md](docs/agents/LONG_STORIES.md) and [docs/agents/MAKE_COVER.md](docs/agents/MAKE_COVER.md): what those instructions send an agent to, each only when it needs it. They repeat the parts of the script format that agents need most. Keep them right when it changes, and keep them short, as every line takes room from the agent's story.
- [docs/agents/voices/VOICES.md](docs/agents/voices/VOICES.md): TaskAGI's library voices, with a file for each language and their descriptions cut down to what helps to cast a story, for agents that can't run `script2audio --list-voices`. `installer/update-voices.ps1` writes the whole folder, so never edit it by hand. Run that before every release, and commit the files with the new version. They must never have the user's clones in them.

## Architecture

[docs/architecture/overview.md](docs/architecture/overview.md) is the map: how a script becomes audio, the main types, which class decides what, everything that common changes touch, and which tests to run. Read it first, unless the change is very small.

The rules for each area are in the pages beside it. **Before you change a file, read the page for its area.** They have what the code can't show, and breaking one of those rules often breaks something that no test finds. If a change touches several areas, read all of their pages.

| Before you change | Read |
|---|---|
| `Script.cs`, `ScriptParser`, `ScriptDocument*`, `ScriptComments`, `CommentTyping`, `CommentText`, `RecipeSource`, `FoldedSound`, `ScriptBlocks`, `Spacing`, `BlankLines`, `ScriptCompletion`, `Pronouncer`, `DivisionCounter`, or anything in the script format | [script.md](docs/architecture/script.md) |
| `ChapterLinks`, `ScriptSource`, `ScriptFiles`, `ScriptAssets`, `ChapterExporter`, `ScriptImporter`, `FileStates`, `RecoveryStore`, `Crash*`, `SettingsFile`, `RecentFiles`, or anything that opens, saves or deletes a user's file | [files.md](docs/architecture/files.md) |
| `TaskAgiClient`, `SpeechCache`, `ScriptConverter`, `DialogSampler`, `Speech*`, `Take*`, `ScriptTakes`, `Voice*`, `Mp3*`, `ApiKey`, `UsageMeter`, or anything that generates speech | [speech.md](docs/architecture/speech.md) |
| `SoundSampler`, `SoundCache`, `Synth*`, `InlineSound`, `Foley*`, `FlacDecoder`, `Waveform`, `api/foley`, `SynthWindow`, `TrimWindow` | [sounds.md](docs/architecture/sounds.md) |
| `TapWindow`, `Tap*`, `TappedRhythm`, `Rhythm*`, `Metronome`, `WrittenNote`, `SynthEditorRhythm` | [rhythm.md](docs/architecture/rhythm.md) |
| `Mix*` (but `Mixer` is in export.md), `LiveMix`, `ScriptMix`, `HitEndings`, `ClipCache`, `Limiter`, `Ramp`, `Loudness`, `LoudnessMeter`, `ScriptLoudness`, `TempoChanger`, the players, or anything about volume, tempo, pitch or timing | [mix.md](docs/architecture/mix.md) |
| `Mixer`, `FinishedMix`, `Export*`, the encoders, `Mp4Writer`, `MediaTransform`, `Chapter{Mixer,Marks}`, `TrackMixer`, `Loudness{Target,Plan}`, `BookMetadata`, `FileTags`, `Subtitles` | [export.md](docs/architecture/export.md) |
| Anything in `gui`, `ScriptHistory`, `ScriptChange`, `DocumentState`, `ScriptSearch`, `PlaceTrail`, `RowList`, `WindowSettings`, `Tutorial` | [gui.md](docs/architecture/gui.md) |
| Where something is in a window, how it looks, or a new window, panel or control | [design.md](docs/architecture/design.md), and gui.md |
| The help, `HelpPages`, `site`, `docs/example`, `ExampleScript`, the screenshots, the logo, packages, `installer`, `VERSION`, `UpdateCheck`, or before any release | [release.md](docs/architecture/release.md) |

When a change makes one of these pages wrong, or there is something new that the code can't show, change the page along with the code. Put a rule in the page for its area, once, and only in this file if every change needs it.

## Rules for every change

- All the logic goes in `api`, which targets plain `net10.0` and has no console or window code, so that `cli` and `gui` can share it. `cli` only handles arguments, files and messages, and `gui` only windows, files and messages.
- A script is read in two ways. `ScriptParser` is strict, and gives a `Script` to turn into audio. `ScriptDocumentFile` is forgiving, and gives a `ScriptDocument` to edit and write back. It must never lose anything that is in a file, so after a change to the format, change both.
- Never do anything that uses the account's minutes unless the user asked for it there and then. All speech goes through `SpeechCache`, and undo, playback, typing and checking never generate any.
- Never lose the user's work: not their scripts, their unsaved changes, or speech that was paid for.
- Never print the TaskAGI key, or put it in any file but the one that `ApiKey` uses.
- Never let tests see or change the user's real key, settings, speech or files, nor use the real TaskAGI or GitHub. Give them temporary folders.
- Never push a tag to try something out, because that publishes a release.
- If the folder `foleyx` is there, read `foleyx/CLAUDE.md` before you change anything about foley, commit or make a release, and do its checks before every commit.
- While you work, run the tests that are useful for what you are changing, with `dotnet test --filter` ([overview.md](docs/architecture/overview.md#tests) says which). Leave out those of distant code that the change is unlikely to affect. The small risk of missing something is accepted during development.
- Don't run tests before you change anything, or after a change that can't affect behavior, such as to a comment or a document.
- Don't run all the tests because you think that you are done. The user reviews the work first, and often asks for more.
- For a commit, choose tests by the impact of the change in the same way, and don't repeat those that have passed since the code they cover last changed.
- Run all of `dotnet test` only before a release, for a big commit that touches a lot, or when the user asks.
- The tests replace only the network, with `tests/FakeTaskAgi.cs`, and the players of voice samples and of whole scripts, so they need no key and make no sound. They run the GUI's real windows without a screen.
- Never add a test that only repeats what the code says, such as one that checks a constant, a message or a list against the same thing written again. A test has to show that something works.
- Keep a new test only if it is very valuable: a failure would be serious, such as lost work, used minutes, bad audio or a broken file, or what it tests is central to the app. While you work, add as many temporary tests as help you to make sure that a feature works, and delete them before it is committed. Say which ones you kept, and why.
- The bar for a test in `tests/GuiTests.cs` is very high, because each opens a real window, they run one at a time, and a person tries the app before every release. Only keep one for what does lasting harm and is easy to miss then: losing work, using the account's minutes without being asked, saving a bad key, not being able to update, or opening an unsafe link. Tests that helped while a feature was being developed are deleted once it works. How something looks is never tested.
