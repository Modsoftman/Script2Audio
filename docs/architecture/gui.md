# The GUI

Read this before you change anything in `gui`. The dialogs that belong to one area are in the page about it, but what is here is for them too. [design.md](design.md) says why the windows are laid out and look as they do, so read that too before you change either.

| File | What it does |
|---|---|
| `gui/MainWindow.axaml` | The window: the script as text on the left, and a `DataTemplate` for the settings of each kind of entry on the right |
| `gui/MainWindow.axaml.cs` | Everything that it does, in about 5,000 lines. Its parts are listed below |
| `gui/MainWindow.Comments.cs`, `gui/CommentEditor.cs` | The comment that is selected, and its panel |
| `gui/GuiApp.axaml`, `gui/Program.cs` | The start of the app, and its styles |
| `api/ScriptHistory.cs`, `api/ScriptChange.cs`, `api/DocumentState.cs` | Undo, what each change is called, and what the document was |
| `api/ScriptSearch.cs`, `gui/FindBar` | Find and replace |
| `api/PlaceTrail.cs` | Back and Forward |
| `api/RowList.cs` | Fills the window a little at a time |
| `api/WindowSettings.cs` | What the window remembers. See [files.md](files.md) |
| `gui/PlaceKeeper.cs` | Puts the window back as it was |
| `gui/DialogSizes.cs` | Makes the dialogs larger with the text, keeps them on the screen, and remembers the sizes of the larger ones |
| `gui/TextSizes.cs` | The size of all the text, and of what grows with it |
| `gui/TakesRow.cs` | The row with the takes in the play strip |
| `gui/PlayRow.cs` | The buttons that play something, on one line or two |
| `gui/Grip.cs` | The raised grip in the middle of the dividers and the handles, with its glow |
| `gui/SizeHandle.cs` | The handle under a box for long text, and the heights that it remembers |
| `gui/ListHandle.cs` | The handle over the list of problems, whose height is remembered with those of the boxes |
| `gui/SlidePanel.cs` | Slides the list of problems up and down |
| `gui/KeptPanels.cs` | Makes the panel of each kind of entry once, and fills it in for the next |
| `gui/SettingRow.cs` | One setting in the panel, with its label, unit and ↺ |
| `gui/PairRow.cs` | Two settings of the panel side by side, or under each other in a narrow panel |
| `gui/ButtonRow.cs` | Buttons that share the width of the panel, such as those under the source of a sound |
| `gui/CoverHeader.cs` | The small picture of the cover over the metadata, which it reads in the background |
| `gui/VoiceLine.cs` | The name of a character's voice in the panel, with its two buttons, level with each other by the middle of their letters |
| `gui/FoldedBox.cs` | The comment or the name of a sound whose recipe is hidden |
| `gui/Later.cs` | A part of a row that is only made once it is needed |
| `gui/LineText.cs` | The text of an entry or a recipe, with a font and a color for each part of it |
| `gui/BlankRows.cs` | The blank lines in one place, while they are shown |
| `gui/PageRows.cs` | Finds the rows that are on screen |
| `gui/PenCase.cs` | Keeps the pens of a control that draws by itself |
| `gui/NoteLights.cs`, `gui/PronunciationMarks.cs`, `gui/TipMarks.cs`, `gui/MatchMarks.cs` | What is drawn over the text |
| `api/Tutorial.cs`, `gui/TutorialGuide.cs`, `gui/Balloon` | The tutorial |
| `gui/HistoryWindow`, `gui/AddCheckpointWindow`, `gui/DeleteCheckpointWindow` | The history |
| `gui/PlayButtons`, `gui/Choices.cs`, `gui/MessageWindow.cs` | Parts that are shared: the buttons to play something, the suggested values, and a message box |
| `gui/WelcomeWindow`, `gui/AboutWindow`, `gui/AppHeading.cs` | The splash screen and About, and the heading with the logo that both have |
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
| Keys and menus | `OnKeyDown`, `OnTrailKeyDown`, `ShowEntryCommands`, `OnEntryMenuRequested` |
| Find and replace | `OpenFind`, `GoToMatch`, `ReplaceAll` |
| Undo, history and checkpoints | `MakeStep`, `GoToCheckpoint`, `ShowHistory` |
| Back, forward and navigation | `NoteSpot`, `Pass`, `GoToPlace`, `ShowOutline`, `ChooseItem`, `FollowOutline`, `ShowBookmark` |
| The selection and the panel | `ShowInPanel`, `PanelContentOf`, `FollowMetadata`, `ShowPanelTop` |
| Takes and the marks beside the entries | `ShowTakes`, `ChooseTake`, `OnNewTake`, `ShowPlayCost`, `MarkReadiness`, `MarkLimit`, `MarkLoudness` |
| Typing: splitting, joining and the list that completes a name | `OnEntryKeyDown`, `SplitEntry`, `JoinEntries`, `ShowCompletions` |
| The blank lines | `ShowBlanks`, `OnBlankKeyDown`, `GoToBlank`, `StartEntry`, `MakeBlank` |
| Adding, deleting and moving entries | `InsertEntry`, `OnDeleteEntry`, `CanMoveCurrent`, `MoveCurrent` |
| Voices, and playing samples | `OnChangeVoice`, `OnChooseAction`, `PlayEntryAsync`, `PlaySpeechAsync`, `PlaySoundAsync` |
| Chapters in files, importing and exporting | `LinkToFileAsync`, `MoveToFileAsync`, `ImportScriptAsync` |
| Playing the script | `UpdateMix`, `ShowMissingSoon`, `PlayMix`, `SkipTo`, `SkipSeconds`, `FollowMix`, `ShowMixTime`, `ShowMixBusy`, `ShowNotes` |
| Folding the sections | `FoldSections`, `OpenSection`, `LeaveSections`, `ShowFolding` |
| The status line and the problems | `IsStatusCut`, `OnGoToProblem` |
| Help, the key and updates | `ShowHelpAsync`, `UseKey`, `CheckForUpdatesQuietlyAsync` |

A change goes like this: a control or a method changes the `ScriptDocument`, its `Changed` event has `RefreshSoon` call `Refresh`, once for however many things changed together. `Refresh` has `history` record the change, `ScriptDocumentChecker` look for mistakes and `LiveMix` bring the mix up to date, and shows it all. So a new feature mostly changes the document, and leaves the rest to `Refresh`.

## After every letter

- Typing should take about as long in a long script as in a short one. So `Refresh` may go through every entry, but not do anything slow for each, such as looking at the disk, or go through them all again for each. `RecentValues` is for remembering what hardly ever changes.
- `MainWindow.Refresh` runs after every letter that is typed, so what it calls neither throws for a mistake that the user is still typing, which is why `SoundSampler` has `TryRead`, nor looks at the disk each time. It asks `FileStates` about the files of sounds, which remembers them until the window is activated again or a change is seen in the folder of one that is there. A GUI test that writes a sound file after the window has opened does it with `WriteSound`, which comes back to the window as the user would.

## Rows and scrolling

- Only the window's thread can make rows, and each takes some milliseconds, so `MainWindow.ShowRows` fills the window when a script opens and adds the rest in short slices. `RowList` is the entries that have a row so far, and follows every change to `ScriptDocument.Entries`. So an entry may not have a row yet, and whatever needs one has to call `RowList.GrowTo` first, as `GoToEntry` does.
- A row has to have as few controls as possible, as a jump to the end of a long script that is still opening waits for all of them. So what few rows show, such as the mark of the limiter, is in a `Later`, which makes it once a style has the `Later` itself visible, and the text box has the theme `LineBox` instead of its usual 22 controls. That has no `ScrollViewer`, and its panel needs a background, or a click beside the text wouldn't move the cursor.
- An ordinary row has 15 controls. In December 2026, a jump near the end of a 532-entry script, 0.3 seconds after opening it, froze the window for about 2.6 seconds, and all the rows were there after 3.8. After a change to the rows, count the controls, and time it before and after on the same computer, one after the other, with a copy of a long script. Use Release builds with the same `PublishReadyToRun`, held to four processors with the affinity of the process, as `DOTNET_PROCESSOR_COUNT` alone isn't enough. More than 10% slower is too much.
- The look of the text of an entry, and of a recipe in the panel and in **Synthesize…**, is in the layout that each box has anyway, which `LineText` makes in place of a `TextPresenter`, so it costs no controls and next to no time. `LineLook` in `api` says which part is what, and `LineText.Kind`, set on the box, what kind of text it is. The theme `LineBox` has a `LineText` for the rows, and the style of `TextBox.source` and `TextBox.recipe` in `GuiApp.axaml` for the others. A box without either has the usual presenter, and so only one color. Sizes and line heights of the script are in `LineStyles` and not in the XAML, so that a heading and the same one with its number over it can't differ. A `TextPresenter` keeps its constraint and its cache of shapes to itself, so `LineText` keeps its own of both, which has to stay in step with Avalonia's: compare them after an update of Avalonia, where `TextRunCache` is still marked as unstable. The brush for selected text has to be set, or Avalonia doesn't have the layout made again when the selection changes.
- A comment that is part of an entry is dimmed in the same layout, in the font of the entry, so that no line changes its width or height as the `//` is typed. It used to be a shade over the box, which showed on every background but the usual one.
- `MainWindow.Comments.cs` selects a `CommentText` range within the host row. The caret and row arrow keys follow those ranges, so no extra controls or separators are needed in the script. The panel uses `CommentEditor` for the selected range and keeps its draft while playback advances. `KeptPanels` uses the same editor for the next comment, so it has to be emptied first, and a draft is dropped once the comment is changed anywhere else, or finishing it would replace that. Script-width wrapping uses the row's allocated text area and the same layout as the script. A folded comment box can be narrower than that area because it is left-aligned. Rows that have yet to be made use the viewport and their normal padding.
- The comment panel shows the comment as written, with its marks, so that the user can lay out a block as they like, such as in a box of `*`. So while the text in the editor isn't exactly one whole comment, as when a `*/` is being moved, the script keeps the last one that was. Only looking at a comment never changes it. While the editor has the focus, it stays on its comment, even as playback goes on.
- Whatever changes how the text of an entry looks has to end in `InvalidateTextLayout`, as a change of its text, size or theme does. The line height is that of the whole entry, so that nothing moves as its parts change.
- Whatever scrolls the script to an entry does it with `MainWindow.ShowRow`, which leaves room for the entries around it, and not with `BringIntoView`, which would put it at the very edge. Only headings go to the top, with `ScrollToTop`.
- When the lines wrap in other places, `FindKept` and `PutBack` keep the current entry where it was. For a new width, `FindKept` has to run before the rows are laid out again, as `SizeChanged` comes too late to say where anything was, so `ScriptScroller` raises `WidthChanging` as it is measured.

## The bars and the lines between entries

- The yellow bar runs through a passage that is ready, so that a glance down the edge shows how far it goes. `LiveMix.FindReadyRuns` gives comments in the script a yellow bar because they need no audio. Headings follow the readiness of the audio around them. `BlankRows` carry the bar between two yellow entries. A mistake breaks the yellow bar and is shown in red. The bar covers the line under its entry with a margin of -1.
- The line under an entry starts after the bar, whether there is one or not. `SeparatorBrush` sees to that, as a gradient whose first 4 pixels are transparent, so that it needs no control of its own. If the bar gets another width, change that too.

## Recipes that are hidden

- `MainWindow.folded` has the sounds whose recipes are hidden, which all those of several lines are when a script opens. It is only about the window, so it isn't in the document, the file or the history. The full text box is hidden. The name and the comments above and below the recipe have separate `FoldedBox` controls, so the recipe and its internal comments fold together.
- The user never wants one to open by itself. Only the **+** does it, Find for a match that is in what is hidden, and joining the next line to the end of a recipe. `GoToEntry` never does: it puts the cursor at the nearest place in the comment or the name. Undo and Back, for which that would be wrong, ask `IsHidden` and select the row instead, and the panel then shows the recipe. The tutorial opens like any script, and `TutorialGuide.Start` then shows `Tutorial.ShownRecipe`, and a tip about a hidden part shows that.
- A comment inside a recipe stays in the recipe editor. The Source box shows the written recipe, and its playback marks use positions in that same text.
- Positions, such as those of the cursor in the history and of a match, are always in the whole text of the entry. The name's box starts further on in that, so go through `BoxAt`, `StartOf`, `CaretOf` and `RangeIn`, and never use the `CaretIndex` of a box for an entry as it is.
- What is typed in a `FoldedBox` isn't bound to the entry. `ChangeFolded` has `FoldedSound` replace only the selected comment or the name. It accepts the edit only when the hidden recipe text is preserved. Keys in and around comment marks go through `CommentTyping`, as in any other box.
- The rows of Sounds have a template of their own, `SoundText`, so that the thousands of rows that a script can have don't each make a button. A change to `EntryText` can be needed there too.

## Sections that are folded

- `foldedSections` has them, by the names that `BlankLines.SectionOf` gives. It is only about the window, like `folded`, so it is never in the document, the file or the history. `WindowSettings` remembers it by the path of the script, but not for an example, which always opens with everything shown.
- The rows of a folded section are still there, but hidden, and their positions are stale. So whatever measures or scrolls to a row has to ask `IsInFolded` first, and whatever goes to something has to call `OpenSection`, as `GoToEntry` does. That leaves the section alone while playback moves the selection, for someone who has folded the script while it plays. What only passes, such as the arrow keys, skips the section.
- `ShowFolding` puts the red bar and the number of problems on the heading of a folded section, so that a mistake is never hidden without a trace.
- Nothing hidden may have the cursor, or typing and pasting would change what the user can't see. `LeaveSections` takes away the focus, `lastTextBox`, the match and the current entry before a section is folded.

## Playing, moving and deleting from a menu or a key

- The same commands are in Edit, Audio and the menu of an entry, `EntryMenu`. `ShowEntryCommands` finds them by their `Tag`, and says what they are called and whether they are dimmed. The keys need the same checks, as `CanPlayEntry` and `CanMoveCurrent` do, because a key works even where a menu item is dimmed.
- **F5** may pay for speech exactly when Play above the settings would, and no more. A key that is held down is sent again and again, so `PlayByKey` ignores it until it is let go, and `PlayCurrentAsync` does nothing while speech is generated.
- A menu takes the focus, which pauses the script, and gives it back once it has closed. So what a menu item starts or opens is posted at `Background`, or that would pause or close it again.
- `EntryMenu` has to be the `ContextFlyout` of the text box itself, not only of the row, or the box would lose its selection when the menu opens, and Cut and Copy would have nothing.

## The status line

- It always has one line, and the list of problems never opens by itself while the user types, so that neither takes height from the script. All of a longer message is in the tooltip, so a message has to make sense from its start. Once it is open, `ListHandle` makes it as high as the problems in it, up to five, or as high as the user last dragged it, which they asked for. Only `FinishScriptAsync` opens the list, when mistakes are in the way of what the user asked for.
- `ShowMissingSoon` counts what still needs speech after every change to the mix. It asks only about entries without speech, and never generates any.

## Blank lines

- While `MainWindow.IsShowingBlanks` is true, `blanks` has the `BlankLines` of the document, and is null otherwise. The blank lines above an entry are a `BlankRows` in the row of that entry, so that the lists still have one row for each entry, and those at the end of a section are in `sectionBlanks`. A blank line isn't an entry, so nothing is current while the cursor is in one: `lastBlank` says which has it, for **Append** and **Paste**.
- Going to a blank line, or making an entry of one, has to put the cursor there at once, and not later as `GoToEntry` does, or the next letter that is typed would start another entry.
- The comment panel can change both gaps even when the blank lines are hidden. Its matching steppers stay beside the corresponding edges of the editor, which has a `SizeHandle` with its own saved height. It uses the same `BlankLines` operations as the script, including reattaching a comment when the last blank line is removed.
- An empty entry would look like a blank line that isn't in the file. So while the blank lines are shown, `SplitEntry` and `MakeBlank` make a real one of it, `FinishLine` takes away any that is left in the script, and the line for options is hidden until it has some.

## Tooltips

- **Help > Show Tooltips** turns off those that only explain something, by changing the resource `ShowsTooltips`, which a style in `GuiApp.axaml` gives to every window. Those that the user can't do without stay, with `ToolTip.ServiceEnabled="True"` where they are: the rest of a text that is cut off, what a mark in the script means, and why something is dimmed. So any new tooltip that has something that can be found nowhere else needs that too.
- The tooltips of the buttons that play the script open above all of them, in `KeepTipsOffTransport`. Those buttons are at the bottom of the window, and so often of the screen, where Windows moves a tooltip up until it fits. It was then over the buttons next to its own, and took the clicks that were meant for them. `Bottom` as the placement doesn't help, as it is moved as well.

## Colors

- All the colors are in `GuiApp.axaml`, once for the light theme and once for the dark one, with one brush for each job. Use the one for the job, such as `QuietBrush` for text that matters less, and don't write a color in a window. What draws by itself, such as the piano, the pads and a rhythm, has a property for each brush, which a style there sets, and gets its pens from a `PenCase`, so that it makes none while it draws. `WaveformView` keeps its one dotted pen itself, and `TrimWindow` has the styles for that and for `TrimBar`, as nothing else uses them.
- Nothing may take the accent color of Windows, or a gray or a blue of the Fluent theme. The accent is set in its palettes for that, and the keys that its controls use refer to our brushes. A new kind of control may need more of them, so look at it in both themes, also under the mouse, pressed, disabled and with the keyboard in it. Some of its states can only be changed with a style, as for the frame of a `ComboBox` that has the keyboard.
- Text that can be read needs a contrast of 4.5 on every background that it can have, among them those of an entry that is selected, playing or sounding. Only what is disabled, or shows what applies in an empty field, may have less. To dim text, use `QuietBrush` or `DimBrush`. `Opacity` is for something that is dimmed as a whole, such as a button that is busy or a step that was undone.
- The text in an empty field is always italic, so that it never looks like something that was typed. If it says what to type or choose, as in Find, the field has the class `prompt`, which also makes it dim. If it says what applies, as in the panel, it stays in `QuietBrush` to be easy to read, and a `ComboBox` outside the panel has the class `applies`.
- What has the keyboard gets a frame inside its own bounds, as Avalonia cuts off the rest. So a check box and a radio button have it around their text only, with a little padding at the end for it, or it would cross the box and the last letter.
- What marks a part of the script must not lie over its letters. What the tutorial's balloon is about has a frame, like the buttons that it explains, and no tint.
- Teal is for audio and for the keyboard, copper or amber for what is current or set, honey for a choice that is on, and red only for deleting and for mistakes.

## The size of the text

- There is one text size for everything. `TextSizes.Show` sets resources of the whole app in proportion to it, and those of the Fluent theme for menus, buttons, all other text and tooltips are among them. So never give anything a `FontSize` in pixels: leave it out, use the class `note` for an explanation or a small button, or use one of the resources there. Code that draws text by itself asks for `TextElement.FontSize`.
- All the resources are in one dictionary, which is replaced at once, because every control looks for its own again each time that one changes, and a long script has thousands of rows.
- A field with a width or a height in pixels has `m:TextSizes.Width="136"` and the like, not `Width`, so that as many characters fit in it with larger text. `TextSizes.Growth` is how much larger those, the panel and the dialogs are. It is never less than 1, because the paddings and the piano don't get smaller. The widths of the panel that `WindowSettings` has, the least one too, are for text of the default size.
- The marks beside an entry, and the room for them, grow with the text. The margins and the shifts that keep them level with its first line, and apart from each other, are resources too, so a new mark needs its own in `TextSizes`.
- A dialog where a lot is typed has to pass its keys on to `MainWindow.ChangeTextSize`, as `SynthWindow` does, because it can't use the View menu.

## The size and place of windows

- `PlaceKeeper` puts the main window back before it opens, and notes its size and place whenever they change, but only while it is neither maximized nor minimized. Windows says that a window has another size before it says that it was maximized, so `PlaceKeeper` looks a moment later. A place is in the pixels of the screen and a size is scaled, so `WindowPlace` needs the `ScreenArea` of a screen, with its scaling, to compare the two. Try a change on two screens with different scalings, as the tests have only one.
- `DialogSizes` sees to every dialog by itself as it opens: the size in the XAML is for text of the default size, and grows with the text up to the size of the screen. One that is as high as its contents needs those in a `ScrollViewer`, with the buttons in a row of their own under it, so that they stay in sight when it has to scroll. The buttons come last in the XAML, or Tab would go to them first.
- A dialog to work in, such as `SynthWindow`, `TapWindow`, `VoiceWindow` and `TrimWindow`, goes up to the edges of its window: a `Border` of the class `header` at the top, if it has anything there, and one of the class `footer` with the buttons, which never scrolls. The heading of a part has the class `caption`.
- All the other dialogs have the same `footer`, messages too. What such a dialog is about has the class `headline`, explanations `aside`, a line between two parts `partline`, and a bar with its percentage `meter`. A `Border` of the class `warning` is rose, or honey if it is also `mild`. A class in `GuiApp.axaml` reaches every window, so look for its name in all of them before adding one.
- A button of the class `danger` is filled with rose in a `footer`. Only one that loses something has it. In `DeleteAllTakesWindow`, Enter presses **Cancel**, which also has the focus. A list to choose rows from is a `ListBox` of the class `ruled`, with a `Border` of the class `row` for each.
- A mistake in what is typed in a dialog keeps its room while there is none, with an `Opacity` of 0, so that the buttons stay where they are. In `DeleteAllTakesWindow`, `KeepRoom` measures both forms of the warnings as the window opens, and in `UpdateWindow` the notes give up the room for the progress or the error.
- `MessageWindow` has `AskAsync` for a question, `TellAsync` for what there is nothing to decide about and `ShowErrorAsync` for what went wrong. What the user would lose goes in the `warning` of a question, not in its text.
- In `GenerateWindow`, Enter only counts once until it is let go. Otherwise holding it down would try again after every failure, and each could be paid for.
- A new dialog that is worth resizing needs `DialogSizes.Remember` before it is shown. The size is remembered under the name of its class, for text of the default size, and only if the user changed it, so that another size in the XAML still reaches everyone else.
- A box for long text needs a `SizeHandle` under it, with a `Kind`, which is the name that its height is remembered under. The handle gives the box its height through `TextSizes.Height`, so the box has none of its own in the XAML. A click without dragging remembers nothing, so that another height in `SizeHandle.Normal` still reaches everyone else. In `SynthWindow`, `ShareHeight` gives the recipe whatever is left until the user has dragged its handle, and the piano never depends on that height, or it would change while the handle is dragged.
- The dividers beside the navigation pane and the panel can only be dragged by their grip, and a few pixels around it. That area is 10 pixels wide, but the line only 7, which is how wide their columns are. Nothing else in the template may be hit by the pointer, so a `GridSplitter` has no background, and neither has a `SizeHandle`, which is as wide as its box for its glow.

## The grips

The user chose how these look and move by trying them, so a change to the graphic design should keep them unless they ask for something else:

- **At rest** they nearly have the color of what is around them. They were plain bars at first, amber or brown, which looked like warnings and like a scroll bar, and then raised ones that stood out too much. They have to look raised, with cut corners and diagonal grooves. They must stay slim, and all be the same size.
- **Under the pointer** the grip turns a pale amber, with a glow that fades out along the line. A whole divider that turned amber was too much.
- **While one is held,** bands of light run from its middle through the grooves and out along the glow, which pulses. This is an Easter egg that the user is fond of. Never remove it as decoration, and never mention it in the help, `FEATURES.md`, the release notes or on the website. It asks for frames only while the grip is held.

`Grip` has the sizes and the timing as constants, and draws everything. Its colors are the `Grip…Brush` resources of the light and the dark theme in `GuiApp.axaml`, and `GripLitLineBrush` is also the glow. The styles there say when each applies.

## Nothing moves under the pointer

- Nothing that can be clicked in the panel moves because of what was clicked. What can't be used is dimmed in its place, not hidden, and text that varies has a fixed space. In a dialog where the width decides how many lines a text has, an unseen copy of its longest form can keep the room for it, as for the warning in `TrimWindow`.
- `PanelFrame` is the whole panel. Its top (`PanelTop`) and the play strip (`PlayStrip`) are outside the `ScrollViewer`, so they never scroll. `ShowPanelTop` says what the top has for each kind of entry, and whether there is a strip. The strip has templates of its own, by the kind of entry, and never changes height for one entry at one width. A cue that stops a sound keeps it, with **Play** dimmed, or the settings would move when its action is changed. `EntryPanel` has only the settings, so code about the whole panel, such as for the focus, has to use `panelFrame`.
- `PlayRow` puts some of the buttons for playing on a second line in a narrow panel. That may depend only on widths that never change, so text that varies beside them, as the cost does, needs a `PlayRow.Room` that fits the longest.
- The open list of takes must never cover **New take** or **Delete take**, where the second click of a double-click would pay for a take or delete one. So `TakesRow` puts them beside the list, or above it in a narrow panel, and decides that only by widths that don't depend on what the dialog has. **Delete take** deletes paid speech without asking, so keep it so.
- The description of a voice is shown in full, and always has room for three lines, so that a short one moves nothing when the voices arrive. An empty mood says that a cloned voice can't have one.
- `ShowPanelTop` sets `IsEnabled` in code, which a style can't override, so it looks at `IsReadOnly` itself.
- The box for the name of a bookmark is a `Popup` in the overlay layer of the window, for the entry of the panel or for one in the navigation pane. It gives the focus back to whatever had it.

## The settings in the panel

- The settings of a dialog, a character and a sound are in groups, in one column, with Volume, Tempo, Pitch, Pan and Effect in that order. **Speech** has whatever TaskAGI is sent, so a change to it uses minutes, and **Mix** and **Timing** the rest. A new setting has to go in the right one, as its heading says what a change costs.
- Each is a `SettingRow`, which makes the field, the unit and ↺ from its `Value` and `Choices`. One with a field of its own in the XAML gives that all the room, and has ↺ only with `CanReset`, as the mood does. Settings that belong together are in a `PairRow`, side by side down to a panel of 300 for text of the default size, with the label above and the unit beside that: the start and the end of a trim, the delay and the pause of a cue or a dialog, and the ramps. One whose field must not be cut off, as the three actions of a cue, is `IsWhole`. How long a loop lasts is `IsInline`, after the check box, and only dimmed without a loop. When the panel is narrow, the label goes above the field. That may depend only on the width, or the rows wouldn't agree, so `UnitWidth` has to fit the longest unit.
- A value that has ↺ is in the accent color, whether it was typed or chosen, and no other value is. `SettingRow` sees to it with the class `set`, which goes when the value does, so that nothing of it is left for the next entry. So a new setting that can be left out needs no style of its own.
- The rows are 30 high, with fields and buttons of `FieldHeight` in them and text of `FieldTextSize`. Widths in a row have to be whole pixels for any size of text, or the field ends on the next pixel, and its right border is cut off.
- `Empty` is the dimmer text, which has to be what applies while the field is empty. In a dialog, that is the character's own for what is used instead of it, and what changes nothing for the volume, the tempo and the pitch, which are combined with the character's. It is light and italic, so that it never looks like a value that is set. It shows whenever the field is empty, also while the cursor is in it.
- What the action of a cue can't have is dimmed in its place. `SoundCue.Usable` decides that. The `IsEnabled` that is bound to it is that of a `Panel` around each button and check box, as the style that turns them off in an example can't change one that is bound. `OnChooseAction` says in the status line what was taken out or came back.
- The metadata is the only panel that isn't about a single entry. Its content is a `MetadataForm`, which `ShowInPanel` keeps from one line to the next, because the cursor can be in it. `CoverHeader` keeps its height whether there is a picture or not, or ↺ of the cover would move from under the pointer, and leaves out one that is missing or broken. The box that has the cursor makes its line the current one, and the current entry of a field without a line isn't in the document, so Move and Delete are dimmed then. `FollowMetadata` brings the form up to date after every change, and `StayInMetadata` keeps the user in it after undo.
- Every setting that can be left out has ↺, in every panel. It raises `SettingRow.ResetEvent`, and `MainWindow.OnResetSetting` empties the setting in a step of its own, or it would be undone along with what was typed there just before. The button is only made once a row has a value, so that a panel is quicker to make.

## The panels are kept

- Making the panel of an entry takes several times as long as filling it in, so `KeptPanels` makes each kind once, for the panel and for the play strip, and keeps it for the next entry of that kind. For a template inside those, use another `KeptPanels`, not a `ContentControl`, which would make its controls again each time.
- Every change of entry has to go through null, as in `ShowInPanel`. `KeptPanels` then takes the `DataContext` away from the panel that it hides. So it doesn't follow that entry any more, can't change it, and starts out empty for the next one.
- If the cursor is in a panel, that panel is thrown away, so that what is typed next can't go into another entry.
- Whatever a control in a panel remembers by itself, and not from its entry, is still there for the next one, such as how far it is scrolled. `KeptPanels` resets that for lists and what scrolls. A new control that remembers anything else has to forget it when its `DataContext` changes, as `RecipeMarks` does.
- Code that looks for a control in the panel can also find those of the hidden panels, which have no `DataContext`.

## Notes that light up

- What lights up a note or marks a mistake covers the text, so only as much of it as `RecipeMarks` says, or the settings can't be read in one of the themes. The letters of a note are drawn again on top of its light.
- `MainWindow.ShowNotes` lights up the notes that can be heard, with `NoteLights` for the whole page and a `RecipeMarks` over the box in the panel. A recipe in a cue lights up whatever plays it, even a later cue that carries on its loop. One in Sounds lights up for its own preview and when Score plays it. While an edited recipe is prepared, the old one is still heard, so nothing lights up unless `SynthRecipe.AreSame` says that the recipe on the page is the one that is playing.
- `MainWindow` keeps one detached `ScoreWindow`. Show it without an owner so it can go behind the editor, and close it explicitly with the main window. Synthesize borrows it for the draft and hands it back on either exit. During script playback follow the last audible music cue in script order, even under speech. Use `SoundRun.PlaceAt` for the same timing as the recipe lights. Opening and closing Score must leave other windows' audio alone. Cancel pending previews before another window takes the sample player.

## Undo and redo

- `ScriptHistory` is undo and redo, for the whole document. It compares the document with how it last was, so a change doesn't have to say what it is, and `ScriptChange` describes the difference for the menu and the History window. A checkpoint is a name on one of its steps, so it goes when the step does. If an entry gains a setting, add it to `ScriptChange.ReadSettings`. In `MainWindow`, wrap a change of several things in `history.Do`, to be undone in one step, and anything that only tidies up after the user in `history.Amend`, or it would wipe out what can be redone.

## Find and replace

- `ScriptSearch` is find and replace. It searches `TextEntry.Text`, so that a `SearchMatch` is in the same place in the entry's text box. `SearchScope.Dialog` leaves out names and everything in square brackets. In a dialog, a blank also matches a new line, so a match can be longer than the text to find. `ReplaceAll` works out every new text first, and changes the script before the lists, because a character's new name goes into the script by itself, and could otherwise be replaced twice. `FindBar` only says what the user wants, and `MainWindow` shows the match, selected in its box while the focus stays in the bar. `MatchMarks` colors all the others that are on screen, from one control over the page. It draws the color solid and the layout of the text on top of it again, as a color over the letters would make them hard to read. Where the cursor is, the color has to let that show through. A match in a heading is marked in the text with the number, which can be longer.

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
