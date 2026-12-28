# Documents, setup and releases

Read this before you change the help, the website, the example script, the screenshots, the logo, the packages, the setup or the updates, and before a release. The steps of a release are in [README.md](../../README.md#release).

| File | What it does |
|---|---|
| `api/HelpPages.cs` | Makes web pages of the documents, for the Help menu and the website |
| `api/AgentPages.cs` | Makes the Markdown files for AI agents that are on the website |
| `site/build.cs` | Makes the website |
| `api/ExampleScript.cs` | Finds the example scripts, and saves copies of them for the user |
| `tests/Screenshots.cs` | Takes the screenshots of the help |
| `installer/build.ps1`, `installer/script2audio.iss` | Make the setup |
| `installer/update-voices.ps1` | Writes `docs/agents/voices` |
| `installer/pack-foley.cs` | Packs the unfinished foley. See [sounds.md](sounds.md) |
| `api/UpdateCheck.cs`, `gui/UpdateWindow`, `gui/ReleaseNotesWindow`, `gui/MarkdownView.cs` | Finding, offering and describing new versions |
| `.github/workflows` | `release.yml` tests, builds and publishes a tag, and `site.yml` the website |

These documents about the architecture, and `docs/conventions.md`, are only for work on the code. They aren't in the setup or on the website.

## Help and website

- The Help menu shows `docs/help/HELP.md` and `docs/SCRIPT_FORMAT.md` in the browser. The build copies them next to the GUI, with the documents that they link to, and `HelpPages` makes them into web pages with a table of contents. A document that they link to has to be in its list, and in `gui/Script2Audio.Gui.csproj`.
- The website, <https://modsoftman.github.io/Script2Audio>, is the pages of `HelpPages` for people, and the same documents as plain Markdown in `agents` for chat assistants, which can cut a long page short. `site/build.cs` writes it to `site/out`, with the start pages `site/index.html` and `site/agents.html`, and `.github/workflows/site.yml` publishes it after each release. The documents that are only for agents are in `docs/agents`, and are published in `agents` itself. `STORY_TO_SCRIPT.md` is the index to all the others: a new one has to be in its table, which says when to read it, and in the list in `HelpPages`, as the index links to it. `AgentPages` also writes `SCRIPT_FORMAT.md`, `MUSIC_NOTATION.md` and `INSTRUMENTS.md` in parts, a file for each heading, such as `agents/SCRIPT_FORMAT/ramps.md`, and makes links to a heading go to its part, because an agent that reads web pages gets the whole of each. So in the documents for agents, link to the heading and not only to the document. `site/agents.html` has the size of each file, which the build fills in. Others link to its pages and headings, and F1 goes to many of them, so don't rename them without a good reason.
- `tests/Screenshots.cs` takes the screenshots in `docs/help/screenshots`, without a screen or the real API. After a change to how a window looks, take them again, in PowerShell: `$env:SCREENSHOTS = "$pwd/docs/help/screenshots"; dotnet test --filter Screenshots; $env:SCREENSHOTS = $null`. Look at them, and check that the numbers on them still match the lists in the help.
- The logo is `gui/logo.svg`, with a simpler `gui/logo-small.svg` for 24 pixels and less. `gui/logo.ico` is made from both, and is in the About window and the icon of both programs and, through a style in `GuiApp.axaml`, of every window. `HelpPages` puts `logo.svg` at the top of every page. The build doesn't make `logo.ico`, so make it again after a change to either.

## The example scripts

- Every `.s2a` in `docs/example` is installed, and is in Help > Examples. The website gives it to AI agents by itself, but a new one also needs a line in the list of `HelpPages`, and one in the table of `STORY_TO_SCRIPT.md` if it would help an agent to write a script, unless it is long. `ExampleScript` finds them, and saves a copy of one for the user, with its files. Sound files go in `docs/example/sounds` and covers in `docs/example/art`. `docs/example/art/cover.svg` is what `cover.jpg` was drawn from, and only the JPEG is installed.
- `docs/example/speech` has the speech of all their dialogs, with every take up to the one that each uses, under their names in `SpeechCache`, and `SpeechCache.Add` keeps it with the user's own, so that the examples play without a key. So a change to what TaskAGI is sent for an example, or to the key of `SpeechCache`, needs those files changed too. `ExampleScriptTests` names the ones that are wrong. Generate only the missing ones, in the GUI, and copy them from the user's speech folder.
- The setup also has their slow synthesized sounds there, which `installer/build.ps1` makes. It leaves out those after the comment "The sounds from here on are long.", which it looks for, in `synthesized_sounds.s2a`. The app makes those in the background, and the rest can be played meanwhile. So a long sound, above all rain or wind, which hardly compress, goes after that comment, at the end. The quick sounds come too, so that the examples play at once on a slow computer: all of them in the tutorial, but in `synthesized_sounds.s2a` only those before the heading "Woodwinds", as the rest would add about 30 MB. The build stops if it can't find that heading.

The tutorial, which explains one of them, is in [gui.md](gui.md).

## Versions, setup and updates

- `VERSION`, at the top, holds the app's semantic version. `Directory.Build.props` makes it the version of every project, and the About window shows it.
- `installer/build.ps1` publishes the GUI and the command line app, self-contained, into one folder, and makes the setup from `installer/script2audio.iss` with Inno Setup 6. It leaves out the debug files (`.pdb`) of the graphics libraries, which are big, but keeps ours, which put the line numbers in crash reports. The setup installs for the user or for everyone, associates `.s2a` with the GUI, and can put the folder on the PATH. Its `AppId` never changes, so that each version upgrades the one before. The uninstaller asks whether to delete the user's data too, with No as the default, and keeps it when it is silent. It deletes `script2audio` in the local application data folder, and two temporary folders, so if the app ever keeps anything elsewhere, add that to `DeleteAllData`. Pushing a tag `v` + `VERSION` makes `.github/workflows/release.yml` publish the release on GitHub, so never push a tag to try something out. Run the workflow by hand instead, with `gh workflow run release.yml`, which does everything but publish.
- `UpdateCheck` asks GitHub for the latest release, and the GUI offers it in `UpdateWindow`, which downloads the setup that the release has attached; the GUI then closes and runs it with `/SILENT /RELAUNCH`. So the setup's name has to start with `Script2Audio-Setup-`. The GUI looks every time it starts, and offers a version that it didn't offer last at once, but the same one at most once a day. The command line app looks at most once a day, and only prints where to get the release. What each remembers is apart, so that neither keeps the other from telling the user. Tests use `tests/FakeGitHub.cs`, never the real GitHub, and `MainWindow.Updates` is null unless a test sets it. The release notes are Markdown, which `MarkdownView` shows formatted, with Markdig, both in `UpdateWindow` and in `ReleaseNotesWindow`, which shows every release that `UpdateCheck.ListAsync` finds. It opens only `http` and `https` links, as the notes come from the web.
- `docs/THIRD_PARTY_NOTICES.md` lists everything that the setup includes and its license, so change it when a package is added or removed. `installer/build.ps1` fills the `licenses` folder of the app with `LICENSE`, the files in `licenses`, and the license files that the packages come with.
