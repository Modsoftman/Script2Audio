# The GUI

Read this before you change anything in `gui`. The dialogs that belong to one area are in the page about it, but what is here is for them too.

| File | What it does |
|---|---|
| `gui/MainWindow.axaml` | The window: the script as text on the left, and a `DataTemplate` for the settings of each kind of entry on the right |
| `gui/MainWindow.axaml.cs` | Everything that it does, in about 5,000 lines. Its parts are listed below |
| `gui/GuiApp.axaml`, `gui/Program.cs` | The start of the app, and its styles |
| `api/ScriptHistory.cs`, `api/ScriptChange.cs`, `api/DocumentState.cs` | Undo, what each change is called, and what the document was |
| `api/ScriptSearch.cs`, `gui/FindBar` | Find and replace |
| `api/PlaceTrail.cs` | Back and Forward |
| `api/RowList.cs` | Fills the window a little at a time |
| `api/WindowSettings.cs` | What the window remembers. See [files.md](files.md) |
| `gui/PlaceKeeper.cs` | Puts the window and the larger dialogs back as they were |
| `gui/TextSizes.cs` | The size of the text that the user types |
| `gui/BlankRows.cs` | The blank lines in one place, while they are shown |
| `gui/CommentShades.cs`, `gui/NoteLights.cs`, `gui/PronunciationMarks.cs`, `gui/TipMarks.cs` | What is drawn over the text |
| `api/Tutorial.cs`, `gui/TutorialGuide.cs`, `gui/Balloon` | The tutorial |
| `gui/HistoryWindow`, `gui/AddCheckpointWindow`, `gui/DeleteCheckpointWindow` | The history |
| `gui/PlayButtons`, `gui/Choices.cs`, `gui/MessageWindow.cs` | Parts that are shared: the buttons to play something, the suggested values, and a message box |
| `gui/WelcomeWindow`, `gui/AboutWindow` | The splash screen and About |
| `gui/HelpLink.cs`, `api/HelpTopic.cs` | F1, and the ? of the dialogs, the panel and the controls for the whole script |

## Finding your way in MainWindow.axaml.cs

It is too long to read whole, so search for one of these methods and read around it. They are in the order of the file:

| Part | Methods to look for |
|---|---|
| Properties that the XAML binds to, and the constructor, which connects everything | `MainWindow(HttpClient` |
| Opening, saving, recovery and changes on disk | `OpenFileAsync`, `SaveFileAsync`, `ShowRows`, `KeepChanges`, `CheckDiskAsync` |
| After every change | `Refresh` |
| Starting, the example and the tutorial | `StartAsync`, `OpenTutorialAsync` |
| Generating and exporting | `GenerateAsync`, `ExportFileAsync`, `ExportChaptersToAsync`, `ExportTracksToAsync` |
| Keys and menus | `OnKeyDown`, `OnFileMenuOpened`, `OnEditMenuOpened` |
| Find and replace | `OpenFind`, `GoToMatch`, `ReplaceAll` |
| Undo, history and checkpoints | `MakeStep`, `GoToCheckpoint`, `ShowHistory` |
| Back, forward and navigation | `NoteSpot`, `Pass`, `GoToPlace`, `ShowOutline`, `ChooseItem`, `FollowOutline` |
| The selection and the panel | `ShowInPanel`, `PanelContentOf` |
| Takes and the marks beside the entries | `SayChosenTake`, `MarkReadiness`, `MarkLimit`, `MarkLoudness` |
| Typing: splitting, joining and the list that completes a name | `OnEntryKeyDown`, `SplitEntry`, `JoinEntries`, `ShowCompletions` |
| The blank lines | `ShowBlanks`, `OnBlankKeyDown`, `GoToBlank`, `StartEntry`, `MakeBlank` |
| Adding, deleting and moving entries | `InsertEntry`, `OnDeleteEntry`, `MoveCurrent` |
| Voices, and playing samples | `OnChangeVoice`, `PlaySpeechAsync`, `PlaySoundAsync` |
| Chapters in files, importing and exporting | `LinkToFileAsync`, `MoveToFileAsync`, `ImportScriptAsync` |
| Playing the script | `UpdateMix`, `OnPlayMix`, `SkipTo`, `FollowMix`, `ShowMixBusy`, `ShowNotes` |
| Help, the key and updates | `ShowHelpAsync`, `UseKey`, `CheckForUpdatesQuietlyAsync` |

A change goes like this: a control or a method changes the `ScriptDocument`, its `Changed` event has `RefreshSoon` call `Refresh`, once for however many things changed together. `Refresh` has `history` record the change, `ScriptDocumentChecker` look for mistakes and `LiveMix` bring the mix up to date, and shows it all. So a new feature mostly changes the document, and leaves the rest to `Refresh`.

## After every letter

- `MainWindow.Refresh` runs after every letter that is typed, so what it calls neither throws for a mistake that the user is still typing, which is why `SoundSampler` has `TryRead`, nor looks at the disk each time. It asks `FileStates` about the files of sounds, which remembers them until the window is activated again or a change is seen in the folder of one that is there. A GUI test that writes a sound file after the window has opened does it with `WriteSound`, which comes back to the window as the user would.

## Rows and scrolling

- Only the window's thread can make rows, and each takes some milliseconds, so `MainWindow.ShowRows` fills the window when a script opens and adds the rest in short slices. `RowList` is the entries that have a row so far, and follows every change to `ScriptDocument.Entries`. So an entry may not have a row yet, and whatever needs one has to call `RowList.GrowTo` first, as `GoToEntry` does.
- Whatever scrolls the script to an entry does it with `MainWindow.ShowRow`, which leaves room for the entries around it, and not with `BringIntoView`, which would put it at the very edge. Only headings go to the top, with `ScrollToTop`.

## Recipes that are hidden

- `MainWindow.folded` has the sounds whose recipes are hidden, which all those of several lines are when a script opens. It is only about the window, so it isn't in the document, the file or the history. The box of such a sound is still in its row, but hidden, so it can't get the focus. `GoToEntry` calls `Unfold` before it puts the cursor in one, and anything else that needs the text to be seen or typed in has to do the same. Clicking the comment or the name does it in `OnFoldedTextPressed` without `GoToEntry`, which would scroll to make room for the recipe. What only goes past, such as the arrow keys and Back, leaves it hidden. The tutorial opens like any script, and `TutorialGuide.Start` then shows `Tutorial.ShownRecipe`. The others stay hidden, so no tip can be about anything in the other recipes but the name.
- The rows of Sounds have a template of their own, `SoundText`, so that the thousands of rows that a script can have don't each make a button. A change to `EntryText` can be needed there too.

## Blank lines

- While `MainWindow.IsShowingBlanks` is true, `blanks` has the `BlankLines` of the document, and is null otherwise. The blank lines above an entry are a `BlankRows` in the row of that entry, so that the lists still have one row for each entry, and those at the end of a section are in `sectionBlanks`. A blank line isn't an entry, so nothing is current while the cursor is in one: `lastBlank` says which has it, for **Append** and **Paste**.
- Going to a blank line, or making an entry of one, has to put the cursor there at once, and not later as `GoToEntry` does, or the next letter that is typed would start another entry.
- An empty entry would look like a blank line that isn't in the file. So while the blank lines are shown, `SplitEntry` and `MakeBlank` make a real one of it, `FinishLine` takes away any that is left in the script, and the line for options is hidden until it has some.

## The size of the text

- `TextSizes.Show` sets resources of the whole app, which the styles of every `TextBox` and `ComboBox` use, so a new one follows the size by itself unless it has a `FontSize` of its own. Text that takes the place of a box, or goes with it, needs `{DynamicResource TextSize}` or one of the others there. So does the text of the navigation pane, and the name and description of the voice in the panel. Labels and buttons keep their size.
- What is beside an entry is placed for text of 15 pixels, and `MarkShift` moves it down to be level with the first line of larger text. A new mark needs to be in that style in `GuiApp.axaml`.
- A dialog where a lot is typed has to pass its keys on to `MainWindow.ChangeTextSize`, as `SynthWindow` does, because it can't use the View menu.

## The size and place of windows

- `PlaceKeeper` puts the main window back before it opens, and notes its size and place whenever they change, but only while it is neither maximized nor minimized. Windows says that a window has another size before it says that it was maximized, so `PlaceKeeper` looks a moment later. A place is in the pixels of the screen and a size is scaled, so `WindowPlace` needs the `ScreenArea` of a screen, with its scaling, to compare the two. Try a change on two screens with different scalings, as the tests have only one.
- A new dialog that is worth resizing needs `PlaceKeeper.FollowSize` before it is shown. The size is remembered under the name of its class, and only if the user changed it, so that another size in the XAML still reaches everyone else.

## Nothing moves under the pointer

- Nothing that can be clicked in the panel moves because of what was clicked. What can't be used is dimmed in its place, not hidden, and a note that varies always has some text. **Delete take** is beside the take, in a row of its own, so that it is never where **Play** was, nor under the open list of takes, where the second click of a double-click would delete one. It deletes paid speech without asking, so keep it so.

## Notes that light up

- `MainWindow.ShowNotes` lights up the notes that can be heard, with `NoteLights` for the whole page and a `RecipeMarks` over the box in the panel. A recipe in a cue lights up whatever plays it, even a later cue that carries on its loop. One in Sounds only lights up when it is played there, and never for a cue. While an edited recipe is prepared, the old one is still heard, so nothing lights up unless `SynthRecipe.AreSame` says that the recipe on the page is the one that is playing.

## Undo and redo

- `ScriptHistory` is undo and redo, for the whole document. It compares the document with how it last was, so a change doesn't have to say what it is, and `ScriptChange` describes the difference for the menu and the History window. A checkpoint is a name on one of its steps, so it goes when the step does. If an entry gains a setting, add it to `ScriptChange.ReadSettings`. In `MainWindow`, wrap a change of several things in `history.Do`, to be undone in one step, and anything that only tidies up after the user in `history.Amend`, or it would wipe out what can be redone.

## Find and replace

- `ScriptSearch` is find and replace. It searches `TextEntry.Text`, so that a `SearchMatch` is in the same place in the entry's text box. `SearchScope.Dialog` leaves out names and everything in square brackets. In a dialog, a blank also matches a new line, so a match can be longer than the text to find. `ReplaceAll` works out every new text first, and changes the script before the lists, because a character's new name goes into the script by itself, and could otherwise be replaced twice. `FindBar` only says what the user wants, and `MainWindow` shows the match, selected in its box while the focus stays in the bar.

## Back, forward and recent places

- `PlaceTrail` is where the user has been, for Back, Forward and Recent Places in the Navigate menu. It never changes the script. `MainWindow.ShowInPanel` tells it of every move, and what only takes the user through the script, such as playback, the arrow keys, find, and undo and redo, isn't a place to come back to. So anything new that moves the selection by itself has to do it in `Pass`. `OnTrailKeyDown` is on the window's content and not on the window, or letting go of Alt would open the menu. A `HistoryPlace` also has how far down the window its entry was, which `MainWindow.NoteSpot` notes, so that going back puts it exactly there.

## Starting

- `MainWindow.StartAsync` is what happens first when the app opens, in an order that keeps the dialogs out of each other's way: changes to recover, then the script that was named, or else the splash screen. The splash screen can't be used until GitHub has answered, or `WelcomeCheckLimit` has passed, and any update has been dealt with, because installing one closes the app. It says that it checks for at least `WelcomeCheckTime`, unless there is an update to offer, so that this doesn't flash by, which tests make shorter. Without the splash screen, the check is in the background. `WindowSettings` remembers if the splash screen isn't wanted, which the GUI's argument `--welcome` overrides, to try it out. An update isn't offered over any other dialog, and is then left for the next start.

## Help for F1

- `HelpLink` sees F1 before any window or control does, also in a list that is open, and goes out from what has the focus to the nearest thing that says what it is about: `m:HelpLink.Topic` in the XAML, which is a heading in the help or, as in `MUSIC_NOTATION.md#rubato`, in another document, or the text of an entry or a recipe, for which `HelpTopic` looks at the word that the cursor touches. A dialog goes on to the window that it is over.
- A ? is about the nearest thing around it that has a topic, which in the panel is the entry that it shows. A new dialog needs a `Topic` on its window and an `m:HelpButton` at the bottom left, and a new field, option or word of the notation its own topic, if the help has a heading about it. `HelpPagesTests` finds the headings that aren't there, but not a topic that is missing.

## The examples and the tutorial

- `MainWindow.OpenFileAsync` opens an example where it is installed, with `IsReadOnly` set. The tutorial also has `IsTutorial`, for the tour. Help > Examples lists whatever scripts are in `docs/example`, each time the menu opens, so a new one there needs nothing else but its speech. `IsModified` is never true for an example. Save As makes a copy with `ExampleScript.SaveCopy`, and opens that as an ordinary script.
- The tutorial is `example_script.s2a`, opened by `MainWindow.OpenTutorialAsync`. Its folder is never shown. `Tutorial` has the explanations, each under the exact text of its line, or its start for a long block, so a change to the example needs them changed too, here and on the script2audio page on modsoftman.com. `TutorialTests` names the ones that aren't found. `TutorialGuide` shows them, in `Balloon` and `TipMarks`, and hides the balloon while anything plays.
- Nothing in an example can change the script or ask TaskAGI for speech. In the tutorial, no text gets the cursor either, but in the others text can be selected, copied and searched. So a new button or menu item that changes something needs the class `changes`, a new key or shortcut has to check `IsReadOnly`, and a control whose `IsEnabled` is bound has to include it, because a style can't. No test checks this, so try it in the tutorial and in another example after adding one.
