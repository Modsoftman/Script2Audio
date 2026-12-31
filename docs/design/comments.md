# Design: comments

Comments should be easy to attach to what they are about, easy to get out of, and editable in the panel. This changes what a few keys do, adds a control that joins a comment to the entry under it, and makes the comment panel an editor.

The user has agreed to the main points: the way out of a `//` comment, a control in place of a mode, a panel that follows the cursor, and the layouts of `/* */`. The details that were filled in while writing this are in [To confirm](#to-confirm). Nothing is built yet. It is to be built as one piece of work.

The script format doesn't change, nor does anything that is heard or sent.

## What is wrong now

- **Enter never ends a `//` comment.** It adds another `//` line even when the one that the cursor is in is empty. The way out is Backspace straight afterwards, which only the help says.
- **The last blank line between a comment and an entry can't be deleted** while the blank lines are shown. `BlankLines.LeastAt` keeps it, as without it the two would be read as one. That is right for two dialogs, but for a comment it is what the user wants. Backspace at the start of the entry does join them.
- **The panel of a comment** has only **Uncomment**, and nothing shows that a comment can be attached.

## Keys

| Key | Where | What it does |
|---|---|---|
| **Enter** | A `//` line with text | Goes on with another `//` line, as now |
| **Enter** | An empty `//` line that ends the comment | Ends the comment. The `//` goes, and the cursor is on a plain line that is attached to the comment. If there is something under it already, the empty line goes and the cursor moves there |
| **Enter** | That plain line | Separates the two, as now |
| **Shift+Enter** | A `//` line, even an empty one | Adds another `//` line, for a gap between paragraphs |
| **Enter** | An empty `/* */` | Puts each mark on a line of its own, with the cursor on an empty line between them |
| **Enter** | A `/* */` with text | Starts a line with the same indent as this one. After the first line of `/* stuff`, that is three spaces, to line up with the text |
| **Ctrl+Enter** | Anywhere in either kind | Ends the comment, as Enter does on an empty `//` line, wherever the cursor is in it. It keeps the layout |
| **Backspace**, **Delete** | The last blank line beside a comment | Joins the comment to what is on the other side. The last one between two dialogs still has to stay |

- **An empty `//` in the middle of a comment** isn't its end, so Enter goes on with the comment there.
- **A comment that is only an empty `//`** becomes an empty line with Enter.
- **Beside the options of the script, the voices or the sounds,** nothing can be attached under a comment, so ending it goes to the next entry.

## Joined or separate

A small link icon is at the edge of a comment, on the border between it and the entry under it. It is whole if they are joined and broken if they are separate. A click changes that, as one step to undo, and the tooltip says which it will do.

- It is shown while the cursor or the mouse is in the comment, so a script with many comments stays calm.
- It takes no room, so that nothing moves when it appears.
- It isn't there if there is nothing under the comment to join it to, or if `ScriptDocument.JoinComment` would refuse, as for the link to a chapter's file. A comment between the lines of a dialog has none either.

It shows a state of the script, and isn't a mode: what the keys do never depends on it.

## The panel

```text
┌ Comment ──────────────────────────────┐
│ [Comment | Dialog]                    │
│ ┌───────────────────────────────────┐ │
│ │ She has just come in from the     │ │
│ │ rain, so she is out of breath.    │ │
│ └───────────────────────────────────┘ │
│ Style      [Both marks apart ▾]       │
│ Placement  [On its own|With the next] │
│ Wrap to    [Script width ▾] [Rewrap]  │
│ [Uncomment]                           │
│ Not spoken, and not sent to TaskAGI.  │
└───────────────────────────────────────┘
```

**The text** is without the marks, and without the indent that all the lines have in common. Lines that are indented further keep the rest. What is typed changes the script at once, and undo treats it as typing. `//` lines that follow each other are one comment here. If an entry has several comments, the panel has the one that the cursor is in.

**Placement** is the same choice as the link icon, and is dimmed where that is missing.

**Uncomment** is only for a comment by itself, as now.

### An attached comment

The panel follows the cursor: it shows the comment while the cursor is in one, and the entry's settings while it is in the rest. A switch at the top, **Comment** and the kind of the entry, such as **Dialog** or **Cue**, shows the other one.

- **A choice made with the switch** lasts until the cursor goes to another entry, or crosses the edge of the comment.
- **The buttons and the play strip above the settings stay,** as they are about the whole entry. So only what is under them changes as the arrow keys pass through a comment.
- **Only the cursor changes it.** Playback, which selects entries as it goes, shows their settings.
- **While the cursor is in the panel,** it stays on the comment that is being edited.
- **An entry without a comment** has the switch too. **Comment** then has an empty box, and typing in it adds a comment above the entry.

### Styles

| Style | What it looks like | Indent |
|---|---|---|
| **//** | `// comment` on every line | None |
| **Compact** | `/* comment`, more lines, and `*/` at the end of the last | Three spaces from the second line |
| **Closing mark apart** | `/* comment`, more lines, and `*/` on a line of its own | Three spaces from the second line |
| **Both marks apart** | `/*`, the lines, and `*/`, each on lines of their own | None |

This is **Both marks apart**, which is the user's choice for new comments of several lines:

```text
/*
comment
*/
```

- **A comment keeps its layout and its indent** when its text is changed. Only choosing another style changes them, and gives it the indent of that style.
- **One that fits none of these,** such as one with a `*` down its left side, has the style **As written**. Its box has the lines just as they are between the marks, and it stays so until another style is chosen.
- **A comment of one line** stays on one line, `/* comment */`, in **Compact** and **Closing mark apart**. The two look the same then, and the panel says **Compact**.
- **A new comment from the panel** is a `//` while it has one line. With a second, it gets the style that was last chosen, at first **Both marks apart**. The app remembers that, along with the width.
- **A blank line** is a `//` alone in the first style, and stays blank in the others. An attached `/* */` can have one, as a comment never divides an entry.
- **A `/*` without its `*/`,** as a file can have, gets one with the first change in the panel.
- **`*/` at the end of a line** would close a `/* */` too early. So the styles with marks are dimmed while a `//` comment has one, and in the box of a `/* */` it gets a space, `* /`, and the status line says why.

### Wrapping

**Rewrap** divides the lines again so that each fits the width of the script as it is now, with the marks and the indent. So the file gets the line breaks that are on screen, whatever the size of the window and the text. This is the user's idea. A word that is too long stays whole. It is one step to undo.

- **Script width is the default.** The list also has 60, 72, 80 and 100 characters, for those who read the file in another editor, and any number from 30 to 200 can be typed. The app remembers the choice.
- **Script width is measured, not counted,** as the letters of the script's font differ in width. It is the room for text in the box that the comment is in, and a line has to fit both in the slanting letters of a comment by itself and in the upright ones of an attached comment, so that joining or separating them doesn't wrap it again. In a very narrow window, a line still gets at least 30 characters.
- **A comment stays as it was wrapped** when the window or the text changes size. Press **Rewrap** again to fit it to the new width, or [wrap all of them](#all-comments-at-once).
- It never happens by itself. A comment can be a part of the script that is turned off, and wrapping that would spoil it.
- Blank lines divide paragraphs, which are never joined. A line that is indented further, or starts with `-`, `*` or a number and a dot, starts one too, and its next lines line up with its text.
- Long lines wrap on screen anyway, so this is for having the breaks in the file as well.

### All comments at once

**Edit > Wrap All Comments,** under **Comment Out**, does what **Rewrap** does to every comment of the script, those that stand alone and those that are attached, in all sections and chapters. It always wraps to the script's width, whatever the panel has. This is the user's idea too, for after the window or the text has changed size.

- **It leaves out comments that look like script that is turned off,** as new line breaks could spoil what **Uncomment** gives back, and nobody looks at each one here. Those are comments with a line that would be a cue, a heading, or a dialog of a character of the script, and in the lists, a line that would be an entry of that list. If in doubt, a comment is left out. **Rewrap** in the panel still wraps any of them.
- **It leaves out those with the style As written,** whose signs would end up among the words.
- **The status line says what it did,** such as "Wrapped 12 comments. 3 were left as they are, because they look like script." Only those that changed are counted.
- **It is one step to undo,** and changes nothing if the lines are already where it would put them. In a wider window, it joins lines that have room for more.
- It is dimmed if the script has no comments, and in an example that can't be changed.

## What must never happen

- **A comment never takes in the name of a character or a sound that the script uses,** nor gives away a line as one. The keys are safe because of `CommentTyping`, and the panel has to be as well: whatever is typed or pasted in it is only ever a comment.
- **The entry object stays with the name** when a comment is joined or separated, or every use of it in the script would lose its name. `JoinComment` and `FindKept` see to that.
- **Nothing that is hidden is changed.** The comment of a sound whose recipe is hidden is edited through `FoldedSound`, and the recipe stays hidden.
- **Script that is turned off can be turned on again.** So nothing wraps by itself, and wrapping all comments leaves it alone.
- **Speech that was paid for stays,** as a comment changes nothing that is sent.
- **Opening or looking at a comment changes nothing.** Only an edit writes it again, and that leaves the rest of the entry exactly as it was.

## Building it

| Where | What |
|---|---|
| `api/CommentTyping.cs` | The keys. Enter on an empty `//` line does what `Backspace` does there already |
| `api/CommentText.cs`, new | Reads one comment of an entry as its text, style and indent, writes it back, and wraps it. For that, it is given a function that says whether a line fits, so that it needs no window to measure text. It asks `ScriptComments` what is a comment |
| `api/ScriptDocument.cs` | Separates a comment from the entry under it, as the opposite of `JoinComment`, and wraps all comments |
| `api/WindowSettings.cs` | Remembers the style, and what to wrap to |
| `gui/MainWindow.axaml.cs` | Joins in `OnBlankKeyDown` if `ChangeBlanks` refuses and `JoinComment` doesn't. Lets Shift+Enter and Ctrl+Enter through in `OnEntryKeyDown`, which ignores keys with modifiers. Has the panel follow the cursor, where `ShowPanelKind` now asks only whether the whole entry is a comment |
| `gui/MainWindow.axaml`, `CommentPanel` | The panel |
| `gui/CommentLink.cs`, new | The link icon, drawn over the text as `CommentShades` is |

The keys, the blank line and the icon are small. Most of the work is the panel of an attached comment, because until now a panel was always for a whole entry. Build it last.

**An example that can't be changed** shows all of this, but dimmed.

**Tests to keep:** that wrapping all comments leaves script that is turned off as it was, that editing in the panel, joining and separating never lose a name that the script uses, and that reading a comment and writing it back gives the same text in every style. Others are temporary.

**Documents to change:** Comments, Blank lines and the list of keys in `docs/help/HELP.md`, with the screenshot of the comments, `docs/FEATURES.md`, and `script.md` and `gui.md` in `docs/architecture`. The website needs the change of the features at the next release.

## To confirm

These weren't discussed, or differ from what was said:

1. **Ctrl+Enter keeps the layout.** An earlier idea was that it could move `*/` to a line of its own.
2. **An entry without a comment has the switch,** so that one can be added from the panel.
3. **A new comment from the panel starts as `//`,** and changes to the chosen style with its second line.
4. **Wrapping all comments leaves out script that is turned off.**
