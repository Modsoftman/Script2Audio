# AGENTS.md

script2audio turns a script, a plain text file with the extension `.s2a`, into audio with the TaskAGI text-to-speech API. It is in C# (.NET 10): a command line app that generates the audio, and an Avalonia GUI that edits scripts, with undo, redo and a history, plays samples of the voices and the sounds, and generates the speech of single dialogs or the whole script. It mixes the script while it plays, so that changes are heard at once, and makes an audio file only to export it.

## Use the real TaskAGI API as little as possible

**Every real request can use up the account's quota. Test with `dotnet test`, which never touches the network, and call the real API only to learn something that `tests/FakeTaskAgi.cs` can't show.**

When a real call is needed:

- Test one thing, with the smallest script that shows it: one character and one dialog of a word or two, unless the thing being tested needs more. Don't use `docs/simple_script.s2a` or `docs/example_script.s2a` for this.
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

- [docs/conventions.md](docs/conventions.md): how code is written (C# style, class and method comments, files, formatters). Read it before you write or change any code.
- [docs/HELP.md](docs/HELP.md): the online help, for users. Read the part about whatever you change in the GUI, and keep it right.
- [docs/SCRIPT_FORMAT.md](docs/SCRIPT_FORMAT.md): the script file format, and the mistakes to report. All of it can be edited in the GUI and turned into audio.
- [docs/TASKAGI_API.md](docs/TASKAGI_API.md): how the TaskAGI API behaves. Read it before you change `api/TaskAgiClient.cs`.

## Rules

- All the logic goes in `api`, which targets plain `net10.0` and has no console or window code, so that `cli` and `gui` can share it. `cli` only handles arguments, files and messages, and `gui` only windows, files and messages.
- A script is read in two ways. `ScriptParser` is strict, and gives a `Script` to turn into audio. `ScriptDocumentFile` is forgiving, and gives a `ScriptDocument` to edit and write back. It must never lose anything that is in a file, so after a change to the format, change both.
- In a `TextEntry` (the options under the title, a character, a sound or a block of the script), the text and the settings always say the same thing, and changing either one changes the other. The main window shows the text on the left and the settings in the panel on the right, so keep that link in `api`, not in the window.
- An option for the whole script goes in `OptionsEntry`, the line in square brackets under the title. `ScriptDocument` always has exactly one, which is never deleted, split or moved. `ScriptDocumentFile.WriteSome` has to leave out an option that has a mistake, or nothing could be played.
- `ScriptHistory` is undo and redo, for the whole document. It compares the document with how it last was, so a change doesn't have to say what it is, and `ScriptChange` describes the difference for the menu and the History window. A checkpoint is a name on one of its steps, so it goes when the step does. If an entry gains a setting, add it to `ScriptChange.ReadSettings`. In `MainWindow`, wrap a change of several things in `history.Do`, to be undone in one step, and anything that only tidies up after the user in `history.Amend`, or it would wipe out what can be redone.
- If a part of the script format isn't supported, `ScriptParser` reports it as an error with its line number, and never ignores it.
- `MixLayout` works out when each clip of speech or sound starts and how loud it is, and never changes once it is made, so other threads can read it. `MixRenderer` adds the clips together from any position, a few milliseconds at a time, and gives the same samples as from the start. Both the player and `Mixer`, which makes the file, use them, so what is heard is what is exported, except that the player is always in stereo.
- `AudioEncoder` writes an MP3, an Ogg Vorbis file or a WAV, as `ExportOptions` says. Only `Mp3Encoder` needs Windows, as the NAudio.Lame package only comes with LAME for Windows, so `ExportOptions.Formats` leaves MP3 out on other systems. Keep everything else about exporting working on any system. `OggEncoder` works around faults in the OggVorbisEncoder package, which it describes, and some of them make bad audio without any error. So before changing its version, its channels or its qualities, check what it makes by decoding it, as `ExportTests` does.
- `SoundSampler` reads the sounds. It turns an Ogg Vorbis file into a WAV as it reads it, so everything after that only has to handle MP3s and WAVs. The NVorbis package, which decodes it, leaves out what is damaged or comes after the first recording without any error, so `DecodeOgg` checks for that, and refuses the file.
- Only the window's thread can make rows, and each takes some milliseconds, so `MainWindow.ShowRows` fills the window when a script opens and adds the rest in short slices. `RowList` is the entries that have a row so far, and follows every change to `ScriptDocument.Entries`. So an entry may not have a row yet, and whatever needs one has to call `RowList.GrowTo` first, as `GoToEntry` does.
- `SoundCache` keeps the sounds that were played by themselves or trimmed last, decoded, with their waveforms, because decoding a long one takes seconds. `MainWindow` shares its one with `TrimWindow`. The mix decodes its sounds apart from it, with `SoundSampler.Load`, at its own rate.
- `ExportSettings` remembers the last options in a file next to the saved key. `MainWindow.ExportSettings` is null unless a test sets it, and tests must give it a temporary folder.
- `MainWindow.Refresh` runs after every letter that is typed, so what it calls neither throws for a mistake that the user is still typing, which is why `SoundSampler` has `TryRead`, nor looks at the disk each time. It asks `FileStates` about the files of sounds, which remembers them until the window is activated again or a change is seen in the folder of one that is there. A GUI test that writes a sound file after the window has opened does it with `WriteSound`, which comes back to the window as the user would.
- A volume is a percentage of how loud something sounds, not of its samples. Only `Loudness` turns one into what to multiply the audio by, so everything that applies or draws a volume has to use it.
- The tempo makes speech faster after it is generated, unlike the speed, which TaskAGI is sent, so it must never be part of the key in `SpeechCache`. `ScriptParser` multiplies those of the script, the character and the dialog into `Dialog.Tempo`. `ClipAudio.LoadSpeech` applies it, with `TempoChanger`, to everything that is heard or exported, and `LiveMix` has it in the key of each clip. `TempoChanger` is made for one voice, not for music. The script's tempo is also for its timing: `MixLayout` divides every number of seconds in the Script section by it, and so does `SoundSampler.TryRead` for a cue that is played by itself. So if the format gains another length of time there, divide that too. The trims of a sound are places in its file, so they stay as they are.
- `LoudnessMeter` measures how loud audio is to listen to. `ClipAudio` keeps what it finds, and `LiveMix` has `ScriptLoudness` compare the characters and the sounds with the character who speaks for the longest, who is at 100%, for the figures beside them in the main window. Those only use speech that is kept, and only the volumes in `Voices` and `Sounds`.
- `Limiter` turns down what would be too loud. `MixRenderer` uses two for the mix, one that turns down only the sounds, to make room for the speech, and then one for everything, `SoundSampler.LoadToPlay` for a sound that is played by itself, and `Waveform` to draw what it does, so that all three agree about a sound that plays alone. `MixRenderer.StepsBefore` has to be long enough for both to settle, or playing from the middle would sound different.
- `LiveMix` is the mix of the script that is being edited. `MainWindow.Refresh` updates it, and it leaves out what has no speech or has a mistake. `ClipCache` decodes speech and sounds in the background, once each, from the entry that the user is in to the end and then from the start. Until something that changed has been decoded, the mix from before goes on. While there is more to decode, it only raises `Decoded` a few times a second, because each time lays out the whole script again in the window's thread. `ScriptMix` is one state of it, with which entries can be heard and when, and `MixPlayback` follows it, pauses at what is missing, and keeps its place when the mix is replaced. None of them may ever ask TaskAGI for anything: they find speech with `SpeechCache.Find`, which only looks at what is kept.
- `MixPlayer` plays a mix and `SamplePlayer` a sample, both through `AudioOutput`, which is the only thing that uses SDL. They work on other threads, so a problem there is kept and thrown from the next call on the GUI's. Their tests use SDL's dummy device, which makes no sound.
- All speech is generated through `SpeechCache`, which keeps it in files that the command line app and the GUI share, so that nothing is paid for twice. Its key is everything that TaskAGI is sent, so if a request gains a field, add it to the key.
- The Help menu shows `docs/HELP.md` and `docs/SCRIPT_FORMAT.md` in the browser. The build copies them next to the GUI, with the documents that they link to, and `HelpPages` makes them into web pages with a table of contents. A document that they link to has to be in its list, and in `gui/Script2Audio.Gui.csproj`.
- `tests/Screenshots.cs` takes the screenshots in `docs/help`, without a screen or the real API. After a change to how a window looks, take them again, in PowerShell: `$env:SCREENSHOTS = "$pwd/docs/help"; dotnet test --filter Screenshots; $env:SCREENSHOTS = $null`. Look at them, and check that the numbers on them still match the lists in the help.
- `docs/THIRD_PARTY_NOTICES.md` lists everything that the setup includes and its license, so change it when a package is added or removed. `installer/build.ps1` fills the `licenses` folder of the app with `LICENSE`, the files in `licenses`, and the license files that the packages come with.
- The logo is `gui/logo.svg`, with a simpler `gui/logo-small.svg` for 24 pixels and less. `gui/logo.ico` is made from both, and is in the About window and the icon of both programs and, through a style in `GuiApp.axaml`, of every window. `HelpPages` puts `logo.svg` at the top of every page. The build doesn't make `logo.ico`, so make it again after a change to either.
- `VERSION`, at the top, holds the app's semantic version. `Directory.Build.props` makes it the version of every project, and the About window shows it.
- `installer/build.ps1` publishes the GUI and the command line app, self-contained, into one folder, and makes the setup from `installer/script2audio.iss` with Inno Setup 6. The setup installs for the user or for everyone, associates `.s2a` with the GUI, and can put the folder on the PATH. Its `AppId` never changes, so that each version upgrades the one before. Pushing a tag `v` + `VERSION` makes `.github/workflows/release.yml` publish the release on GitHub, so never push a tag to try something out.
- `UpdateCheck` asks GitHub for the latest release, and the GUI offers it in `UpdateWindow`, which downloads the setup that the release has attached; the GUI then closes and runs it with `/SILENT /RELAUNCH`. So the setup's name has to start with `Script2Audio-Setup-`. The command line app only prints where to get the release, and remembers when it last looked apart from the GUI, so that neither keeps the other from looking. Tests use `tests/FakeGitHub.cs`, never the real GitHub, and `MainWindow.Updates` is null unless a test sets it.
- `CrashHandler` handles whatever nothing else does: it keeps the user's changes, writes a `CrashLog`, shows Windows' own message box and ends the app. It has to be reached in three ways, from the dispatcher, from the `AppDomain` and from `Main`, because Avalonia sends errors to different ones depending on what it was doing. A log never has the messages of errors in it, because they can quote the script. `RecoveryStore` keeps the copy of the changes, which `MainWindow` makes a few seconds after a change and deletes when they are saved or not wanted, so anything else that replaces or saves the document has to call `KeepChanges`. `MainWindow.Recovery` is null unless a test sets it, and tests must give it a temporary folder.
- After a change, run `dotnet test`. The tests replace only the network, with `tests/FakeTaskAgi.cs`, and the players of voice samples and of whole scripts, so they need no key and make no sound. They run the GUI's real windows without a screen.
- `ApiKey` finds the TaskAGI key: in the `HYPERVOICE_KEY` environment variable, then where Help > Set TaskAGI Key and the command line app's `--set-key` save it, which is `script2audio/env.dev` in the user's local application data folder, and then in `env.dev` in the folder that the app is run from, such as the top folder, where Git ignores it. The rollover day, when the account's minutes reset, is saved with it. Both check a new key with `ApiKey.CheckAsync` first, so that one that doesn't work is never saved. Don't print the key or put it in any other file. Tests must give `ApiKey` temporary folders, so that they never see or change the real one.
