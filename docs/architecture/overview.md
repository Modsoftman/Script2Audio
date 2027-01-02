# Architecture

How script2audio is put together. This page is the map. The other pages in this folder have the rules for one area each, and [AGENTS.md](../../AGENTS.md) says which of them to read before a change.

| Page | Area |
|---|---|
| [script.md](script.md) | The script format: the two readers, the document that is edited, and everything that is written in a script |
| [files.md](files.md) | Files on disk: linked chapters, saving, importing, recovery and the remembered settings |
| [speech.md](speech.md) | TaskAGI, the speech that is kept, takes, dividing speech, and the key |
| [sounds.md](sounds.md) | Sound files, synthesized sounds and foley |
| [rhythm.md](rhythm.md) | Tapping a rhythm for a recipe |
| [mix.md](mix.md) | The mix, playing it while it is edited, volume, tempo, pitch and limiting |
| [export.md](export.md) | The files that are made: formats, loudness, chapters, tags, subtitles and tracks |
| [gui.md](gui.md) | The main window, undo, find, navigation, the start of the app and the tutorial |
| [design.md](design.md) | How the app is laid out and looks, and why |
| [release.md](release.md) | Help, website, example script, screenshots, setup, updates and licenses |
| [conventions.md](conventions.md) | How code is written |

## The projects

| Folder | What it is |
|---|---|
| `api` | All the logic, in plain `net10.0`, with no console or window code |
| `cli` | The command line app. `App.RunAsync` is given everything from outside, so that tests can run it whole |
| `gui` | The Avalonia app. `MainWindow` is most of it |
| `tests` | xUnit tests of all three, and `Screenshots.cs` |
| `site` | Makes the website from the documents |
| `installer` | Makes the setup, and packs the lists of voices and the foley |

## From a script to audio

There are two paths. They meet at `MixLayout`, so that what is heard while editing is what is exported.

```text
 .s2a file, with its .s2b chapters
        |
        +-- strict: ScriptSource, ScriptParser ----------> Script (never changes)
        |                                                    |
        |                          ScriptConverter.GenerateAsync, SpeechCache, TaskAgiClient
        |                                                    |
        |                                            Mixer.LayOut (waits for all of it)
        |                                                    |
        +-- forgiving: ScriptDocumentFile                    |
                |                                            |
         ScriptDocument (is edited)                          |
                |                                            |
         ScriptDocumentChecker, LiveMix, ClipCache           |
         (only what is kept or decoded so far)               |
                |                                            |
                +---------------> MixLayout <----------------+
                          (when each clip starts, how loud)
                                      |
                                 MixRenderer
                       (adds the clips together, limits them)
                                      |
               +----------------------+----------------------+
               |                                             |
     MixPlayback, MixPlayer                          FinishedMix, AudioEncoder
          (speakers)                                  (one file or many)
```

- **The command line app** goes down the right side: `ScriptConverter.CheckAsync`, then `GenerateAsync`, then `Mixer.Mix`, `ChapterMixer` or `TrackMixer`.
- **The GUI** goes down the left side after every change. `LiveMix.Update` still uses `ScriptParser`: it has `ScriptDocumentFile.WriteSome` write the entries without mistakes as a small script, and parses that. So the strict reader decides what everything means in both.
- **The GUI exports** the layout that `LiveMix` has, once it is complete, with `Mixer.Export`. Generating the whole script in the GUI goes through `ScriptConverter`, as in the command line app.
- **One dialog by itself** goes through `DialogSampler`, which makes a script with a single dialog of it and has `ScriptParser` read that.

## The main types

| Type | What it is | Where |
|---|---|---|
| `Script` | A script without mistakes, as records that never change: `Character`, `Sound`, and the `Block`s `Dialog`, `Cue`, `PauseCue` and `Division`. Volumes, tempos and pitches are already combined | `api/Script.cs` |
| `ScriptDocument` | A script to edit, mistakes and all. Values are the text in the file | `api/ScriptDocument.cs` |
| `TextEntry` | One entry of a `ScriptDocument`. Its kinds are `OptionsEntry` (with `VoiceOptionsEntry` and `SoundOptionsEntry`), `MetadataEntry`, `VoiceEntry`, `SoundEntry`, `PronunciationEntry` and `ScriptEntry` | `api/ScriptDocument.cs` |
| `Problem` | A mistake that `ScriptParser` found, with its line | `api/Script.cs` |
| `DocumentProblem` | A mistake that `ScriptDocumentChecker` found, with its entry | `api/ScriptDocumentChecker.cs` |
| `ClipAudio` | Decoded speech or sound, ready to mix | `api/MixLayout.cs` |
| `MixLayout` | Where every clip is in the mix. Never changes | `api/MixLayout.cs` |
| `ScriptMix` | A `MixLayout` along with which entry of the document is where, and which aren't ready | `api/ScriptMix.cs` |

## Who decides what

Each of these questions is answered in one place, and everything else asks it. Don't answer one again somewhere else.

| Question | Class |
|---|---|
| What is a comment? | `ScriptComments` |
| What does a key do in a comment? | `CommentTyping` |
| Where does a block of the script end? | `ScriptBlocks` |
| How many blank lines go between two entries in a file? | `Spacing`, and `BlankLines` for those that the user changes |
| What is a heading of a chapter or section? | `ScriptParser.SplitDivision` |
| What number does a heading have? | `DivisionCounter` |
| Is a heading a link to a file, and can it be followed? | `ChapterLinks` |
| Which words does a pronunciation change? | `Pronouncer` |
| Is a sound a file or a recipe, and where does a recipe end? | `SynthRecipe`, and `SoundSampler.IsFile` |
| Is a sound still to be found? | `SoundSampler.IsTbd` |
| Is a cue one with its own recipe? | `InlineSound` |
| What do the notes of a recipe mean, and which word is wrong? | `SynthTuneReader` |
| Is a field of the metadata right? | `BookMetadata.DescribeMistake` |
| Which sounds are playing at an entry? | `ScriptDocument.FindPlaying` |
| Where can a vocal sound go? | `ScriptEntry.CanInsertSound` |
| What does a volume multiply the samples by? | `Loudness` |
| Is this speech kept already? | `SpeechCache` |
| Is a synthesized sound that is kept still right? | `SynthVersions` |
| When does the script go on after foley is stopped? | `HitEndings` |

## Threads

- The `ScriptDocument`, its entries and the windows belong to the window's thread.
- `Script`, `MixLayout` and `ScriptMix` never change once they are made, so any thread can read them.
- `ClipCache` decodes, and `MixLimits` searches, in the background. They come back through events of `LiveMix`, which can be raised on other threads: `Decoded` ends up in `MainWindow.UpdateMixSoon`, and `LimitsFound` in `MarkLimits`.
- `MixPlayer` and `SamplePlayer` make audio on threads of their own.

## Common changes, and everything that they touch

### A setting on a character, a sound, a dialog or a cue

1. `Script.cs`: the record's property, and `ScriptParser`, which reads and checks it, and combines it with those of the section and the script.
2. `ScriptDocument.cs`: the property of the entry. `ScriptDocumentFile`: reading it and writing it. `ScriptDocumentChecker`: its mistakes.
3. `ScriptChange.ReadSettings`, or undo and the history can't describe it.
4. For a dialog: `ScriptDocument.CopySettings` and `DropSharedSettings`, or splitting and joining lose it, and `DialogSampler.Read`, or the dialog plays without it by itself.
5. For a character, a sound, a pronunciation or a line of options: `IsSame` or `FindConflicts` in `ScriptImporter`, or importing loses it.
6. For a line of options: `ScriptDocumentFile.CopyGood`, or the GUI plays without it.
7. If TaskAGI is sent it: `TaskAgiClient` and the key in `SpeechCache.FileName`, and in such a way that speech without the setting keeps its name. If it isn't sent: it must stay out of that key.
8. If it changes what is heard: `ClipAudio` or `MixLayout`, `DialogSampler` or `SoundSampler.TryRead` for playing the entry by itself, and the key of the clip in `LiveMix`.
9. If it is a path to a file: `ScriptAssets` and `ChapterExporter.MovePaths`.
10. The panel in `gui/MainWindow.axaml`. For a cue, also `SoundCue.Settings` and `UsableSettings`, or changing its action goes wrong.
11. `docs/SCRIPT_FORMAT.md`, the help and `docs/FEATURES.md`, and check `docs/agents/STORY_TO_SCRIPT.md`, `docs/agents/SCRIPT_BASICS.md` and `docs/agents/SCRIPT_SOUNDS.md`.

### A new format to export

`ExportOptions` (with its `Formats`, `ChapterFormats` and `PeakMargin`), `AudioEncoder.Create` and an encoder, `ChapterMarks`, `FileTags`, the arguments in `cli/App.cs`, `ExportOptionsWindow`, a reader for the tests that shares no code with the encoder, the notices if it needs a package, and the documents. See [export.md](export.md).

### A button, a menu item or a shortcut

`gui/MainWindow.axaml` and its handler in `MainWindow.axaml.cs`. If it changes something, the class `changes` or a check of `IsReadOnly`. `history.Do` if it changes several things. `Pass` if it moves the selection by itself. Then the help and its screenshots. See [gui.md](gui.md).

### A new sound to synthesize

`SynthRecipe` for its name, `SynthKind` for its place in the dialog, `Synthesizer` for how it is made, a file of its own in the right area of `SynthFile` in `api/Script2Audio.Api.csproj`, `docs/MUSIC_NOTATION.md`, `docs/INSTRUMENTS.md`, `docs/agents/SOUND_CHEAT_SHEET.md` and the relevant example in `docs/example/synthesized_music.s2a` or `docs/example/synthesized_sound_effects.s2a`. The sounds that are there already must stay the same. See [sounds.md](sounds.md).

## Finding things

- Every source file starts with a comment that says what it is for, and the classes and methods in `api` whose names don't say everything have one that starts with the name in capitals. So this lists most of what a file has in it, without reading all of it:

  ```powershell
  Select-String -Path api/MixLayout.cs -Pattern '^\s*// [A-Z][A-Z0-9 ]+$'
  ```

- `git log -S SomeName --oneline` finds when something came to be and why.

## Tests

Many classes in `api` have a file of tests with the same name, such as `tests/TakeKeeperTests.cs`. Others are tested in these, or have no tests, because only what would do serious harm or is central to the app is tested:

| To test | Run |
|---|---|
| `TaskAgiClient`, `SpeechCache` and speech for single dialogs | `TaskAgiClientTests`, `DialogSamplerTests` |
| `ScriptDocument`, `ScriptDocumentFile`, `ScriptDocumentChecker`, `ScriptCompletion`, `FoldedSound` | `ScriptDocumentTests` |
| `CommentTyping`, `CommentText`, `RecipeSource` | `ScriptCommentsTests` |
| `MetadataForm` | `MetadataFormTests` |
| `MixLayout`, `HitEndings`, `MixRenderer`, `Mixer` | `MixerTests` |
| `SynthStore`, `SynthVersions` | `SynthStoreTests` |
| `LiveMix`, `ClipCache`, `ScriptMix`, `ScriptLoudness` | `MixPlaybackTests` |
| `Limiter` | `MixerTests`, `MixLimitsTests` |
| `ChapterLinks` | `ScriptSourceTests`, `ScriptFilesTests` |
| `ScriptChange`, `DocumentState` | `ScriptHistoryTests` |
| `SpeechTimer` | `SubtitlesTests`, `SpeechDividerTests` |
| `SynthRecipe`, `SynthTuneReader` and the instruments | `SynthEditorTests`, `SynthTuneTests`, `SynthesizerTests` |
| Written music, note identities and playback of individual staves | `ScoreTests`, `ScoreAudioTests` |
| `Rhythm`, `TappedRhythm`, `SynthEditorRhythm.cs` | `RhythmTests` |
| `FlacDecoder`, `Waveform` | `SoundSamplerTests` |
| The encoders, `ExportOptions`, `ChapterMixer`, `FileTags`, `LoudnessPlan` | `ExportTests`, `TagsTests`, `LoudnessTargetTests` |
| The command line app | `AppTests` |
| The windows | `GuiTests` |

```powershell
dotnet test --filter "FullyQualifiedName~ScriptParserTests|FullyQualifiedName~ScriptDocumentTests"
```

The helpers are `FakeTaskAgi` (the service), `FakeGitHub` (releases), `FakeMixPlayer`, `FakeMp3` and `Tones` (audio to test with), and `FlacReader`, `Mp4Reader` and `Id3Reader`, which read what was exported.
