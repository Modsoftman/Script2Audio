# Design: comments

Comments should be easy to get out of, easy to move, and editable in the panel. Every comment has its own place in the caret order and its own editor. The panel gives both edges of a comment the same controls for opening and closing gaps.

The user has agreed to the way out of a `//` comment, the panel following the caret, editing comments as written, wrapping `//` comments, and how comments move, join, and separate. [To confirm](#to-confirm) has the remaining questions. Nothing is built yet. It is to be built as one piece of work.

The script format doesn't change, nor does anything that is heard or sent.

## What is wrong now

- **The last blank line between a comment and an entry can't be deleted** while the blank lines are shown. `BlankLines.LeastAt` keeps it, as without it the two would be read as one. That is right for two dialogs, but for a comment it is what the user wants. Backspace at the start of the entry does join them.
- **The panel of a comment** has only **Uncomment**, and nothing shows that a comment can be attached.

## Keys

These keys describe typing in the script. In the panel, the user edits the comment as written.

| Key | Where | What it does |
|---|---|---|
| **Enter** | Any `//` line, including one with only the prefix | Starts another line with `// `. A line with only the prefix can be a gap between paragraphs |
| **Backspace** | Just after the prefix on an empty `//` line | Removes both slashes and the space together, leaving a plain line |
| **Enter** | The plain line left by Backspace | Leaves the comment and continues outside it |
| **Enter** | Inside a `/* */` block | Starts a new line without adding indentation. The user types the layout |
| **Enter** | After the closing `*/` | Leaves the comment and continues outside it |
| **Ctrl+Enter** | Anywhere in either kind of comment | Leaves the comment immediately and continues after it. It keeps the comment's text and delimiter layout |
| **Backspace**, **Delete** | A shown blank line beside a comment | Removes one blank line. Removing the last one closes the gap, just as the panel does. A blank needed to keep two dialogs separate stays |

Beside the options of the script, the voices or the sounds, nothing can be attached under a comment, so ending it goes to the next entry.

## Comments as entries

A standalone or attached comment can be selected, edited, moved or deleted on its own. An attached comment is drawn without a separator line between it and the entry it belongs to. Moving that entry carries its attached comments with it. Moving a comment leaves its former entry in place. The script's existing rules decide which entry, if any, the comment belongs to at its new position.

The unit for selection and editing is a run of consecutive `//` lines or one `/* */` block. Moving a `//` comment beside another keeps a blank between them so they are still two comments after saving and reopening. Two block comments, or a block comment and a `//` comment, can touch and keep their own editors.

## Gaps above and below

**Gap above** sits directly above the comment box and **Gap below** sits directly below it. Each control shows the number of blank lines at that edge. **+** adds one blank line and **−** removes one, down to zero. The count can also be entered directly. Setting it from five to zero closes the gap in one undo step, and Undo restores all five. The controls work when blank lines are hidden. When they are shown, removing the blanks one at a time has the same effect when the last one goes.

- **A gap ends at the next row in that direction.** Closing it beside a cue brings the comment up to that cue. The usual script rules determine attachment, including when a run of comments touches a cue. The command never skips another comment to reach a cue.
- **Two `//` comments become one** when their gap closes. Undo restores both comments and the original gap. When a block comment touches another block comment or a `//` comment, each keeps its own editor. A comment can belong to a cue or another script entry. Comments never belong to each other.
- **At zero**, **−** is dimmed. **+** opens a gap by inserting one blank line. Opening the gap between a comment and its cue detaches it from that cue. If two `//` comments have merged, there is no boundary between them to open. Undo restores the split.
- **Only valid counts can be applied.** The control is dimmed if there is no neighboring row. Dim a step button if its next count would break the script's structure. For example, closing a gap must keep two dialogs separate and respect the existing rules for options and linked chapters. Opening a gap between the lines of a dialog must leave the dialog whole.

For example, with a blank between every pair of rows in `cue → comment1 → comment2 → comment3 → cue`, closing the gap above comment2 brings it up to comment1. Closing the gap below brings it down to comment3. The gaps beside the cues stay in place.

## The panel

```text
┌─ Comment ────────────────────────────────────────┐
│ Gap above  [−] [2] [+]                           │
│ ┌──────────────────────────────────────────────┐ │
│ │ // She has just come in from the rain.       │ │
│ │ // Give her a moment to catch her breath.    │ │
│ │ //                                           │ │
│ │ // She tries to sound casual.                │ │
│ └──────────────────────────────────────────────┘ │
│ Gap below  [−] [0] [+]                           │
│                                                  │
│ Wrap to    [Script width ▾] [72] chars [Rewrap]  │
│ [Uncomment]                                      │
└──────────────────────────────────────────────────┘
```

**The editor shows the comment as written,** including its delimiters, indentation and line breaks. The user types the delimiters and chooses their layout directly. A block can have an opening or closing mark on a line of its own, a margin of `*` characters, or a box drawn with `|`, `+`, dashes or other characters.

**The box must contain exactly one complete comment.** A plain blank line is allowed inside a `/* */` block. A paragraph break inside a run of `//` lines uses a line containing just `//` after any indentation. Blank lines outside the comment are made with the gap controls.

**A valid edit changes the script at once,** and undo treats it as typing. An incomplete edit stays in the box while the script keeps the last valid comment. For example, the user can remove `*/` while moving it and put it back where they want it. The edit reaches the script when the box again contains one complete comment. A block that was already unclosed when opened is shown as written so the user can close it.

**The caret chooses the editor.** As it enters a comment, the panel shows that comment. As it enters a dialog, cue or other entry, the panel shows that entry's settings. To start a comment, type `//` or `/*` in the script and the editor appears as soon as the caret is in the comment.

**While focus is in the comment editor,** it stays on the comment being edited even if playback moves the highlight. The caret takes over again when focus returns to the script.

**Uncomment** is available for a standalone comment, as now. [To confirm](#to-confirm) covers how it would work on an attached comment.

### Wrapping

**Rewrap** rewrites the line breaks of the current `//` comment in one undo step. It includes the indentation and `//` prefix in the width and repeats them on the new lines. A bare `//` line keeps its place as a paragraph break. A word that is too long stays whole. The wrapping controls are dimmed for `/* */` comments.

The **Wrap to** chooser has a character-count box beside it in all three modes.

- **Script width** is the default. Measure the text in the script font against the space in the comment's script row. The count box is dimmed and shows the computed approximate number of characters that fit.
- **Panel width** measures the text in the panel editor's font against its available width. The count box is dimmed and shows the computed approximate number of characters that fit there.
- **Number of characters** makes the count box editable. When switching from **Script width** or **Panel width**, keep the computed number that was just displayed as the starting value. Use the chosen count for the whole line, including the indent and the `//` prefix.

The selected mode and custom count belong to the panel. Moving to another comment keeps the last setup, even when passing through a block comment where the controls are dimmed. In a measured mode, the displayed count reflects the available width. The app remembers the selected mode and restores the saved count if the panel opens in **Number of characters** mode.

Changing comments, resizing the window, changing the font, or opening or closing a gap leaves the stored line breaks alone. Press **Rewrap** to write new line breaks into the script. Long lines can still wrap visually on screen.

### All comments at once

**Edit > Wrap All Comments**, under **Comment Out**, wraps eligible standalone and attached `//` comments in all sections and chapters. It always uses **Script width**. The panel's chooser applies only to **Rewrap** in the panel.

- **It skips the whole comment if any line looks like script that is turned off.** Look for cues, headings, dialogs, entries from the surrounding list, and fragments such as a continuation of a dialog or a sound recipe.
- **It skips the whole comment if its layout depends on its line breaks.** Look for extra indentation within the comment, lists, columns, or other deliberately aligned text. A bare `//` between prose paragraphs is fine. If in doubt, leave the comment alone. The panel's **Rewrap** is still available when the user can inspect and wrap an individual `//` comment.
- **The status line reports how many comments changed** and how many `//` comments were skipped because they looked like script or had a layout to keep.
- **It is one step to undo,** and changes nothing if the lines are already where it would put them. In a wider window, it joins lines that have room for more.
- It is dimmed if the script has no `//` comments, and in an example that can't be changed.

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
| `api/CommentTyping.cs` | The keys for continuing and leaving line and block comments |
| `api/CommentText.cs`, new | Reads and replaces one comment as written. Asks `ScriptComments` whether an edit is a single complete comment. Rewraps `//` lines using a function that says whether a line fits. The GUI supplies that function for measured widths |
| `api/ScriptDocument.cs` and `api/BlankLines.cs` | Apply gap changes with the same rules from the panel and the keyboard. Keep an entry with its attached comments when it moves and allow a comment to move on its own. Wrap all comments |
| `api/WindowSettings.cs` | Remembers the panel's wrap mode and its custom character count |
| `gui/MainWindow.axaml.cs` | Routes Ctrl+Enter to the comment key handler. Gives each comment its own selection and caret stops, draws attached comments without a separator, and shows the panel for the current caret or the comment being edited |
| `gui/MainWindow.axaml`, `CommentPanel` | The comment editor and the blank-line counts above and below it |

The keys and gap rules can be worked out before giving attached comments their own selection and panel. In the document, those comments are currently part of the host entry's text.

**An example that can't be changed** shows all of this, but dimmed.

**Tests to keep:** that wrapping all comments leaves disabled script and deliberate layouts as written, that incomplete panel edits cannot change the script, that editing in the panel, joining and separating never lose a name that the script uses, and that reading a comment and writing it back preserves its text, marks and indentation. Others are temporary.

**Documents to change:** Comments, Blank lines and the list of keys in `docs/help/HELP.md`, with the screenshot of the comments, `docs/FEATURES.md`, and `script.md` and `gui.md` in `docs/architecture`. The website needs the change of the features at the next release.

## To confirm

1. **Uncomment on an attached comment.** Decide what happens when restoring its text would change the host entry or divide it.
2. **A preview for Wrap All Comments.** Skipping comments that look like script is the proposed first check. A preview would let the user exclude fragments the check missed before applying the wrap.
