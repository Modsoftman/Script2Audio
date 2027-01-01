# Files on disk

Read this before you change how scripts are opened, saved, linked, imported, exported to scripts or recovered, or what the app remembers. Mistakes here lose people's work, so test them well.

| File | What it does |
|---|---|
| `api/ChapterLinks.cs` | The links between a script and the files of its chapters, and what is wrong with one |
| `api/ScriptSource.cs` | Joins those files into one script, for `ScriptParser` |
| `api/ScriptFiles.cs` | What was in each file of the open script. Saves and reloads them |
| `api/ChapterExporter.cs` | Makes a script of its own from a chapter |
| `api/ScriptImporter.cs` | Puts another script in place of an empty chapter |
| `api/ScriptAssets.cs` | Copies what a script uses, for Save As Directory |
| `api/FileStates.cs` | Which files of sounds are there, without looking each time. See `MainWindow.Refresh` in [gui.md](gui.md) |
| `api/RecoveryStore.cs` | The copy of unsaved changes |
| `api/CrashLog.cs`, `gui/CrashHandler.cs` | What happens when the app crashes |
| `api/SettingsFile.cs` | A small file of settings, which `WindowSettings`, `ExportSettings` and `RecentFiles` use |
| `gui/SaveDirectoryWindow`, `gui/ImportConflictWindow` | The dialogs for Save As Directory and for conflicts |

In `MainWindow`, look at `OpenFileAsync`, `SaveFileAsync`, `SaveInFolderAsync`, `CheckDiskAsync`, `ReloadAsync`, `LinkToFileAsync`, `MoveToFileAsync` and `ImportScriptAsync`.

## Chapters in files of their own

- A chapter can be in a file of its own, an `.s2b`, which the script links to with `## [path.s2b]`. Everything after reading and before saving sees one script, with the chapters in place of the links, so nothing else in `api` has to know about the files. `ChapterLinks` is the only thing that decides what is a link and whether one can be followed. `ScriptSource` joins the files for `ScriptParser`, and `Locate` says which file a line came from, so a new message with a line number in it has to use `describeLine`. `Parse` with only bytes reports a link as a mistake, so that no chapter is ever left out silently.
- In a `ScriptDocument`, a linked chapter's heading has its title in `Text` and its file in `ScriptEntry.File`, which is the one setting that isn't in the text. A `ChapterFile` stays the same object when Save As gives it another path, because undo would otherwise bring back links to the first script's files, and saving would write over them. `ScriptDocumentFile.Write` gives the whole script as one file, and `WriteFiles` each file. `ScriptFiles` knows what was in each, and does the saving, the reloading and the packing for `RecoveryStore`. It only writes files that have changes, and leaves alone one whose link can't be followed. It only deletes one that the user has agreed to delete, along with its chapter, and only once the script is saved without the link, unless undo has brought the chapter back or another app has changed the file. Whatever a file has in it that belongs in another makes both count as modified, so that saving never drops it from one without adding it to the other.

## Copying between scripts and folders

- `ChapterExporter` makes a script of its own from a chapter, and `ScriptImporter` puts another script in place of an empty one. Both copy, and never write to the script that they read. The importer changes its own `ScriptDocument` of the other script to fit, with the paths and the names, merges the lists, and only then adds the entries as text, so that their names are looked up in the merged lists. `FindConflicts` returns what differs, and nothing in the script that is open changes before the user has settled all of it, so that Cancel leaves no trace. A linked chapter gets a new `ChapterFile`, which `ScriptFiles` writes when the script is saved. The exporter cues the endless loops that are already playing at the chapter in front of its heading, and the importer takes loops that are alone there to be those: it leaves out the ones that are playing where they go, and puts the others under the first heading. `ScriptDocument.FindPlaying` is the only thing that decides what is playing, for both. If an entry or a line of options gains a setting, add it to `IsSame` or `FindConflicts`, or a difference in it is lost without asking.
- `ScriptAssets` copies the sounds, the cover and the speech for File > Save As Directory, to where `AssetFolders` says, and `ScriptFiles.SaveAs` then saves the script and its chapters. `Copy` runs in the background and never touches the document, so `MainWindow` is disabled until it is done, and whatever could still change the script then has to check `IsEnabled`. It never replaces a sound or a picture, and `Undo` deletes only what it made. If the script format gains another path to a file, add it there and to `ChapterExporter.MovePaths`.

The speech in such a folder is in [speech.md](speech.md), and the synthesized sounds in [sounds.md](sounds.md).

## Crashes and recovery

- `CrashHandler` handles whatever nothing else does: it keeps the user's changes, writes a `CrashLog`, shows Windows' own message box and ends the app. It has to be reached in three ways, from the dispatcher, from the `AppDomain` and from `Main`, because Avalonia sends errors to different ones depending on what it was doing. A log never has the messages of errors in it, because they can quote the script. `RecoveryStore` keeps the copy of the changes, which `MainWindow` makes a few seconds after a change and deletes when they are saved or not wanted, so anything else that replaces or saves the document has to call `KeepChanges`. `MainWindow.Recovery` is null unless a test sets it, and tests must give it a temporary folder.

## What the app remembers

- `WindowSettings` remembers the size and place of the window, the width of the panel, the sizes of the larger dialogs, the heights of the boxes for long text, the navigation pane, whether the blank lines are shown, the size of the text, the theme, and which sections of each script are folded, each in a file next to the saved key. `MainWindow.WindowSettings` is null unless a test sets it, and tests must give it a temporary folder. It, `ExportSettings` and `RecentFiles` use `SettingsFile`.
- The comment editor's wrapping mode and its last custom character width are saved in `comment-wrap.txt`.
- The distance between staff lines in the score is saved in `score.txt`. Zero means **Fit**.
- `ExportSettings` remembers the last options of the normal and the multi-track export, each in a file next to the saved key. `MainWindow.ExportSettings` is null unless a test sets it, and tests must give it a temporary folder.
- `RecentFiles` remembers the scripts for File > Open Recent, whether they are opened or saved, but never the examples. `MainWindow.ShowRecentAsync` lists them each time the File menu opens. It looks for the files in the background, with a time limit, because a network drive that is gone can take many seconds. One that isn't found is only left out, not forgotten. `MainWindow.RecentFiles` is null unless a test sets it, and tests must give it a temporary folder.
