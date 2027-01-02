<img src="gui/logo.svg" alt="The script2audio logo: a script, and a head that speaks it" width="128">

# script2audio

script2audio turns a written script into an audio file, like a radio play. You write who speaks and what they say, and where the sounds go. [TaskAGI HyperVoice](https://taskagi.net/go/modsoftman), an online AI service, speaks the words, and script2audio mixes the speech and the sounds together.

It has a window to write scripts in, hear the voices and generate the audio, and a command line app that turns a script into audio without opening a window.

![The main window of script2audio, with its parts numbered](docs/help/screenshots/main-window.png)

1. **The menus.** File, Edit, View, Append, Navigate and Help. The button beside them shows the navigation pane.
2. **The title** of the script.
3. **Voices:** a line for each character, with the voice that speaks for them, and their default speed and mood.
4. **Sounds:** a line for each audio file, such as a storm or a knock, with its volume and how much of it to leave out.
5. **The script itself:** dialogs, sound cues in braces, and pauses, in the order that they are heard. A mood such as `[calling out, cautious]` says how a line is spoken. The note (♪) means that the speech of a dialog has been generated.
6. **The panel,** with the settings of the entry that you are in. The text and the panel are two views of the same thing, so choosing a mood here puts it in the text, and typing it in the text shows it here.
7. **The controls for the whole script:** generate the speech, and play the script from any entry.
8. **Messages** about what has just happened.

## What it does

- **Write a script as text, or with the panel.** A script is one plain text file, whose name ends in `.s2a`, with a title and three sections: Voices, Sounds and Script.
- **Choose a voice for each character,** from TaskAGI's library or your own cloned voices, and hear a sample of each one for free.
- **Direct each line** with a mood, in your own words or from the buttons, and a speed, a tempo, a pitch, a pan, an effect, a volume, a delay and a pause. A negative delay makes one character interrupt another.
- **Try another take** of a line, for a different performance of the same words, and go back to any of them for free.
- **Synthesize sounds** without a file, such as a guitar, bells, a choir, drums, wind or a heartbeat, with a piano to write the notes.
- **Add sounds,** trim them and set their volume on a waveform, and play them once, under the script, or in a loop, with ramps to fade them in and out.
- **Pay for speech only once.** Every recording is kept, so playing a line again, undoing a change or changing only a volume, a tempo, a pitch, a pan or an effect uses none of your minutes. Before it generates anything, the app says about how many minutes it will use.
- **Hear changes as you make them.** Change a volume, a tempo, a pitch, a pan, an effect, a pause or the order of the script while it plays, and you hear it almost at once.
- **See what is ready.** Colored bars beside the script show which entries can be heard, which need new speech, and which have mistakes.
- **Find your way around** a long script, with numbered chapters and sections, bookmarks, and a pane that lists them.
- **Undo anything,** go back to any step in the History window, and name checkpoints to go back to.
- **Export** the whole script as an MP3, an M4B audiobook, an Ogg Vorbis file, a FLAC or a WAV, with marks for its chapters, at the right loudness for a podcast, YouTube or an audiobook, and with subtitles. Or export a file for each chapter, or a track for each character and sound, to mix in another app.

## Install

Download `Script2Audio-Setup-<version>-win-x64.exe` from the [latest release](https://github.com/Modsoftman/Script2Audio/releases/latest), and run it. It installs the window and the command line app for 64-bit Windows 10 or 11, with everything they need, makes `.s2a` files open in the window, and can put `script2audio` on the PATH. The app then tells you when there is a newer version, and installs it for you.

The setup isn't signed, so Windows may warn about it. Choose **More info**, then **Run anyway**.

## Privacy

script2audio gathers no information about you or your computer. It has no analytics or tracking, and the author never sees your scripts, your audio or your key. It only connects to two services:

- **TaskAGI,** to list its voices and generate speech, using your own private account and key. It is sent the words of each dialog, with the voice, mood, speed and language to say them in.
- **GitHub,** each time the window opens, and once a day from the command line app, to look for a newer version, and to download it if you choose to install it. Nothing from your scripts or your computer is sent.

## What you need

- **Windows.** The setup is only for Windows, and so are LAME, which encodes the MP3s, and the encoder for M4Bs, which is part of Windows. Ogg Vorbis files, FLACs and WAVs don't need it.
- **The [.NET 10 SDK](https://dotnet.microsoft.com/download),** only to build it yourself.
- **A TaskAGI account and its key,** to generate speech. You can write and edit scripts without one. If you don't have an account yet, the author would appreciate it if you signed up with [the author's affiliate link](https://taskagi.net/go/modsoftman). TaskAGI then pays the author a share of what you pay in your first year, which helps keep script2audio going. Then choose **Audio > Set TaskAGI Key** in the app, and paste your key there, or run `script2audio --set-key`.

## Build and run

```powershell
dotnet build
```

Run the window:

```powershell
dotnet run --project gui
```

Or turn a script into audio from the command line. Unlike the window, it doesn't ask before it uses your minutes:

```powershell
dotnet run --project cli -- docs/example/example_script.s2a -o example_script.mp3
```

Look for mistakes in a script, or list the voices that it can use, without using any minutes:

```powershell
dotnet run --project cli -- --check docs/example/example_script.s2a
```

```powershell
dotnet run --project cli -- --list-voices
```

Run the tests, which need no key and never use the network:

```powershell
dotnet test
```

GitHub builds the setup for each release, so you only need to build it yourself to try out a change to the installer. That needs [Inno Setup 6](https://jrsoftware.org/isinfo.php), which `winget install JRSoftware.InnoSetup` installs, and puts the setup in `installer/out`:

```powershell
./installer/build.ps1
```

## Release

Update [the lists of voices](docs/agents/voices/VOICES.md), which needs a TaskAGI key but uses none of your minutes:

```powershell
powershell -File installer/update-voices.ps1
```

Change the version in `VERSION`, commit both, and push a tag of the same version. GitHub then runs the tests, builds the setup and publishes the release, which the app finds when it looks for updates:

```powershell
git tag v1.1.0
git push origin v1.1.0
```

Once the release is out, `.github/workflows/site.yml` publishes the online help and the documents for AI agents at <https://modsoftman.github.io/Script2Audio>. To see that site first, build it with an address of your own, and serve `site/out` there with any web server:

```powershell
dotnet run site/build.cs http://localhost:8123
```

## Learn more

- [Features](docs/FEATURES.md): everything that it does, in brief.
- [Help](docs/help/HELP.md): how to use the app. It is also in its **Help** menu.
- [Script file format](docs/SCRIPT_FORMAT.md): everything that a script can have in it.
- [Musical notation](docs/MUSIC_NOTATION.md): the notes of synthesized sounds.
- [Instruments and synthesized sounds](docs/INSTRUMENTS.md): what each of them sounds like and is good for.
- [Story to script](docs/agents/STORY_TO_SCRIPT.md): instructions to give to an AI agent, along with the [basics of a script](docs/agents/SCRIPT_BASICS.md), to have it turn a short story into a script. If it can't run the command line app, give it the [list of voices](docs/agents/voices/VOICES.md) for the story's language too. It only needs the files about [sounds](docs/agents/SCRIPT_SOUNDS.md), [directing the voices](docs/agents/DIRECT_VOICES.md), [long stories](docs/agents/LONG_STORIES.md) and [covers](docs/agents/MAKE_COVER.md) for a story that has them.
- [example_script.s2a](docs/example/example_script.s2a): a longer script to learn from, and [what it sounds like](docs/example/example_script.mp3), also [as an M4B audiobook](docs/example/example_script.m4b). **Help > Open Example Tutorial** in the app explains it and plays it without a key. [effects.s2a](docs/example/effects.s2a) is a short comedy with every effect. Try [synthesized music](docs/example/synthesized_music.s2a) or [synthesized sound effects](docs/example/synthesized_sound_effects.s2a) to hear what the app can make. **Help > Examples** opens all the examples, to look at, play and save a copy of.
- [TaskAGI HyperVoice v5 API](docs/TASKAGI_API.md): how the service behaves, including what each mood does.
- [Architecture](docs/architecture/overview.md), [conventions](docs/architecture/conventions.md) and [AGENTS.md](AGENTS.md): how the code is organized and written, and the rules for changing it.

## Report a problem

[Open an issue](https://github.com/Modsoftman/Script2Audio/issues) for a bug or a suggestion. Anyone can read it, so leave out your TaskAGI key.

## License

[MIT License (modified)](LICENSE). Copies and changed versions must keep the author's TaskAGI affiliate link wherever the app shows it, and add no other.

LAME, Avalonia, .NET and the other components that script2audio is built with keep [their own licenses](docs/THIRD_PARTY_NOTICES.md).
