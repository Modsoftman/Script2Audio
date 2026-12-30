# Design: a clearer, steadier window

The user has agreed to this design. Steps 1 to 13 are built, and step 14, the guides and the examples for [music](#music), is still to come. [Building it](#building-it) says what turned out differently. It reviews the whole GUI, not only the things that were noticed, and suggests one layout that fixes most of them together.

The pictures under **The design** are mock-ups, drawn by `ux/mockups.html`. To change one, edit that, and run `python docs/design/ux/render.py`. The two pictures under **What is wrong** are of the app as it is.

## In short

Most of the problems have the same four causes, so four changes fix most of them:

1. **The panel gets a frame that never moves.** Play, the takes, move, bookmark and delete are at the top, and the controls for the whole script stay at the bottom, where they are now. Only the settings between them scroll.
2. **The settings are in one column, in named groups, in the same order everywhere:** Volume, Tempo, Pitch, Pan, Effect.
3. **The app remembers how it was left:** the size and place of the window, the width of the panel, and the height of every box that can be resized.
4. **One text size for everything:** menus, labels and buttons too.

## What is wrong

I went through the main window, every panel and the main dialogs in the code and the screenshots, and measured the panels in the real window, at its default size and with the smallest and largest text that matter here (16, the default, and 24, the largest). **You** marks what you noticed.

### Things move under the pointer

![The panel before and after Play, with the pointer in the same place](ux/now-play-moves.png)

This is the most serious one. The first time that a dialog is played, two things appear above the Play button, which moves down by 50 pixels. If the panel is wide enough for three columns, as in the picture, **Delete take** then appears exactly where **Play** was. So a second click, meant as Pause, deletes the take that was just paid for. It asks nothing first, although Undo brings the take back. **(You: "disconcerting")**

- Turning on **Loop** in a cue puts a new field first, so all nine fields after it change places.
- **Regenerate** comes and goes with the kind of source, and can add a row that moves everything under it.
- The description of a voice has as many lines as it needs, so the fields under it are at another height for every character.
- The list of problems appears above the status line while you type, and takes that height from the script. A long message in the status line does the same.

### What is needed most is out of sight

The panel shows 604 pixels at the default window size. **(You: "useful stuff is scrolled off the bottom")**

| Panel | Height, text 16 | Height, text 24 | What is out of sight |
|---|---|---|---|
| Dialog with a take | 669 | 736 | Move and Delete. With large text, Play too |
| Character | 641 | 733 | Most of Move and Delete. With large text, Play too |
| Synthesized sound | 709 | 759 | **Play**, at any size |
| Sound from a file | fits | fits | |
| Cue | fits | 648 | With large text, Move and Delete |

- The window always opens at 1060 by 740, whatever the screen, and never remembers its size, its place or the width of the panel. The navigation pane and the text size are remembered. The Synthesize, Trim, Voices and History windows forget their sizes too. **(You)**
- Voices, Sounds and Pronunciations are always open above the script. With many sounds, the script itself starts far down, and the navigation pane has no line for any of the three.

### There is no order to find things by

- **The order of the fields follows no rule.** Volume is the setting used most, and is third under Voices and Sounds, last for a sound, sixth for a character and a dialog, and second for a cue that loops. **(You)**
- **They wrap like words,** so the same field is on the left or the right depending on the width of the panel. **(You)**
- **The one difference that costs money isn't shown.** Speed and Language use minutes, and Tempo, Pitch, Pan, Effect and Volume are free. They are all mixed together, and only the tooltips say which is which. Speed and Tempo side by side look like the same thing twice.
- **Buttons aren't grouped.** For a sound, those that choose a source, edit it and remake it are in one row that wraps. Play, Bookmark, Move and Delete are at the end, below all the settings. **(You)**
- **The same thing has several names:** "Delay before, in seconds" and "Delay, in seconds", "Pitch (semitones)" and "Pitch, semitones".
- **An empty field doesn't say what applies.** Tempo shows a gray 1, but Speed, Pan, Effect and Language are blank in a dialog if the character has none.
- **A cue offers what it can't have.** Stop, Wait and Loop are separate boxes, though only one of them makes sense at a time. With **Stop** on, volume, tempo, pitch, pan, effect, delay, pause and loop can still be filled in, and each is then reported as a mistake.

### Boxes are the wrong size

- **The value of a Description is one line**, which shows about 40 characters, for what is usually two or three sentences. **(You)**
- **Source has two fixed heights,** 96 or 220 pixels. That is too much for a path, and too little for a long recipe. It can't be changed, and neither can the Recipe box of Synthesize. **(You)**

### Text sizes don't match

![The app now, with the largest text](ux/now-large-text.png)

- **Menus, labels, buttons and tooltips stay small** when the text is made larger. The labels of the fields are 11 pixels, the smallest text in the app. **(You)**
- **The fields don't get wider,** so with large text there is room for only a few characters in each.
- **The labels are faint:** their contrast with the panel is 3.7 to 1 in the light theme. The usual minimum for small text (WCAG AA) is 4.5.

### Commands are hard to find or guess

- **There are two Play buttons,** one for the entry and one for the whole script, with the same label, often close together.
- **Go to the start of this entry gets stuck.** Pressing it again never goes to the one before, whether the script is playing or not. **(You)**
- **There is no way to skip within an entry,** so to hear the end of a long sound again, all of it has to be played. **(You)**
- **Play has no keyboard shortcut**, neither for an entry nor for the script. Neither do Move and Delete.
- **File has 14 commands,** with takes and speech among them, and the TaskAGI key is under Help.
- **Nothing shows that the margin of an entry adds a bookmark.** The help says so itself.
- **An entry has no right-click menu** for playing, moving, commenting out or deleting it.
- **Nothing shows that the dividers can be dragged,** beside the navigation pane and the panel. **(You)**

### Foley and weather are hard to get at

- **They are 28th and 29th in the list of sounds,** below every instrument, so the list has to be scrolled for them each time. **(You)**
- **There are too many buttons, in no groups.** For foley, there are 7 **Insert** and 5 **Start … Ramp** buttons, 5 for the notes, and a pad for every sound, with nothing to show which belong together. **(You)**
- **The pads always have the same height in all,** so each new sound makes them smaller. With those of Foley Experimental, each is only 18 pixels high.

## Rules for the new design

Each of these can be checked, for this work and for whatever is added later:

1. **Nothing that you can click moves because of what you clicked.** What can't be used is dimmed in its place, not hidden. Text that varies has a fixed space.
2. **Play never scrolls away** for a dialog, a sound or a cue, and is in the same place for each.
3. **Volume, Tempo, Pitch, Pan, Effect,** in that order, in every panel, dialog and hint.
4. **One column.** Labels line up on the left, and so do the fields.
5. **What costs minutes is apart from what is free,** and says so.
6. **Deleting is always red, at the far end, and never beside what is pressed often.**
7. **Whatever the user resizes stays that way.**
8. **An empty field shows, in gray, the value that applies.**

## The design

### The main window

![Mock-up of the main window](ux/main-window.png)

1. **The top of the panel** has the kind of entry, and what can be done with it: bookmark, move up, move down, delete. They are icons with tooltips. The ribbon is also where a [bookmark is named](#bookmarks).
2. **The play strip** has Play for this entry, whether that is free, and its takes. Neither this nor the top ever scrolls or changes height.
3. **The settings,** in groups. Only this part scrolls.
4. **The controls for the whole script** stay at the bottom right, so that they are close to the settings while you listen and adjust. The button says **Play script**, the time is new, and [going back and skipping](#going-back-and-skipping) work better. **Generate…** is seldom used, so it is only in the menu, with Ctrl+G. The two Play buttons are now at opposite ends of the panel.
5. **What is left to generate, and the problems,** are counted in the status line. A click on the problems opens the list. It never opens by itself while you type. The status line always has one line, with all of a longer message in its tooltip.
6. **The sections fold.** Click the triangle, and only the heading is left, with how many entries it has. The navigation pane lists the sections as well.

When the app is first opened, the window takes most of the screen: 90% of its width and height, but no more than 1400 by 1000. After that, it opens as it was left, maximized or not. If that screen isn't there any more, it goes back to the first size.

The dividers beside the navigation pane and the panel both have a raised grip in their middle, long, with its corners cut off and diagonal grooves across it, in nearly the color of what is around it, so that it can be found but doesn't stand out. The handles of the text boxes have the same one, lying down. Only the grip can be dragged, and a little around it. Under the pointer it turns a pale amber, with a glow that fades out along the line, or on both sides of a handle under a text box. The line is 7 pixels wide, the grip sticks out by one on each side, and the area that can be grabbed is 10 by 61. A double-click on the grip gives the pane or the panel its normal width again.

### Going back and skipping

- **⏮ goes back step by step.** More than one second into an entry, it goes to the start of that entry. In the first second, or if the audio is paused at the start, it goes to the entry before. So each quick press goes one further back. There is a second for the next press after each one, however short the entry is, even if the next one has started by then.
- **While the script plays, it passes over what takes no time,** such as a sound that starts under the next dialog. Otherwise it would go to that sound, the script would be in the next dialog again at once, and the next press would go back to the same sound for ever. The arrow keys pass over these already.
- **−5 s and +5 s** skip through the audio, beside both Play buttons. For the whole script, they go through its time, and into the next or the last entry if that is where 5 seconds end up. For a single entry, they stay in it: back stops at its start, and forward past its end ends it, or starts it again if it repeats. If it is paused, it stays paused.
- **Synthesize has them too,** as its sounds can be long. Trim doesn't need them, as it has the waveform.

### Bookmarks

![Mock-up of naming a bookmark](ux/bookmark.png)

- **A click on the ribbon** in the panel adds the bookmark at once, and opens a small box over the panel with the cursor in its name. Type one and press Enter, or just click elsewhere to leave it without. It is then called by how the entry starts, as now.
- **Another click** opens the same box, to change the name or remove the bookmark.
- **In the navigation pane,** a right-click on a bookmark has Rename and Remove.
- The margin of an entry, and typing `#mark The knock` in the text, work as before.

### The panel for a dialog

![Mock-up of the panel for a dialog, before and after Play](ux/dialog-steady.png)

- **What Play will cost** is beside it, in few words: **♪ Free**, or about how many minutes. The tooltip says the rest.
- **The takes are part of the play strip,** as they are about hearing the dialog. They are there from the start, dimmed, so nothing moves.
- **New take** does what choosing the next number did, which few would guess. It uses minutes, and its tooltip says so. Choosing a number then only goes between takes that there are.
- **Speech and Mix** are apart, so Speed and Tempo are no longer neighbors: Speed is how TaskAGI speaks, and Tempo is what the app does afterwards.
- **↺** takes a setting out again. Its space is always there.

One column is a little taller than two: about 690 pixels in all for a dialog, against 669 now. All of it fits in a window that is at least about 860 pixels high. In a smaller one, as on many laptops, it is the end of the settings that scrolls away, and never Play.

### Characters and sounds

![Mock-up of the panels for a character and a sound](ux/character-and-sound.png)

- **The handle under Source** resizes it, from two lines to as far as you like. The height is remembered, one for recipes and one for files. A double-click on the handle fits the box to the text.
- **The same handle** goes under every box for long text: the recipe in a cue, Description, and the Recipe of Synthesize.
- **The buttons under Source** are all about where the sound comes from. Regenerate is dimmed for a file. **Trim & Level…** is with the trims.
- **A sound has Play at the top,** like a dialog, as it is pressed all the time. It no longer scrolls away under a long recipe.
- **A character has no play strip.** The sample dialog is seldom needed, so it is one line at the end, **Try a line**, with a Play button of its own. **Sample**, which is TaskAGI's own and free, stays at the top, beside the voice.
- **What is known about a voice** is shown in full, in at least four lines.

### Sound cues

![Mock-up of the panel for a cue](ux/cue.png)

- **Action** is one choice: play the sound, stop it, or wait for its end.
- **What the action can't have is dimmed,** so the panel can't make those mistakes. If the text of the script has such a setting, its field stays usable, to take it out. The mood of a cloned voice works like that already.
- **Loop for** is on one line with its box, which is always there.

Pauses, headings, pronunciations and comments get the same frame. A pause has only its length. A pronunciation has Play in the strip.

### Options and metadata

![Mock-up of the panels for options and metadata](ux/options-and-metadata.png)

- **The options** under the title, Voices and Sounds are in one column: Volume, Tempo, Pitch. The title has no pitch, as the format has none for the whole script. The gray hints in the script change to the same order. The order in files that exist stays as it is.
- **Metadata becomes one form** with all eight fields, whichever line you click. Filling in an empty one adds its line, and clearing it takes the line out. A description is still one line in the file, so Enter does nothing there, but it wraps in the box.

### The size of the text

![Mock-up of the main window with large text](ux/large-text.png)

**View > Larger Text** makes everything larger: menus, labels, buttons, tooltips and dialogs. The fields, the panel and the dialogs grow with it, so that as many characters fit as before. The widths and sizes that you chose are remembered for text of the default size. With text smaller than that, they stay as they are, as the buttons wouldn't fit otherwise. Labels go from 11 to 13 pixels at the default size, and get darker, to a contrast of 5.3 to 1. Dialogs that would get higher than the screen scroll, with their buttons staying in sight.

### Synthesize

![Mock-up of the Synthesize dialog](ux/synthesize.png)

- **Notes come first.** The piano or the pads, and the tools for notes, are straight under the recipe. The settings that are inserted now and then are below.
- **The settings share one line.** Choose which in the row of names, and the line under it has its value, **Insert** and **Start ramp**. That is 2 buttons in place of up to 12, always in the same place. Start ramp is dimmed for a setting that can't have one. The dialog opens with the setting that was used last. The price is one more click to go from one setting to another.
- **The recipe has the handle,** gets the room that this saves, and the window remembers its size.

#### Foley and weather

![Mock-up of the list of sounds, now and in the new order](ux/sound-list.png)

- **They are the first two in the list,** under **Sound effects**, and the instruments come after all the effects.
- **Append > Foley…** and **Append > Weather…** are new, and open the dialog with that sound chosen, without the list.

![Mock-up of the Synthesize dialog for foley](ux/synthesize-foley.png)

- **A menu for each category,** such as Steps, Doors, Hits and Voices, in place of a pad for every sound. Choosing a sound adds it at the cursor, as a pad did. More sounds make a menu longer, and move nothing.
- **In this recipe** has a pad for each sound that the recipe has already, so the second and all later hits of it still take one click. The pads light up as they are played. A new one goes after the others, and none goes away until the dialog is closed, so they stay where they are. There is room for two rows of five, and more of them scroll.
- **For** is on the line of the setting, as it is part of what is inserted: force, 70, for the knocks. It is dimmed for the tempo, the duration and the unevenness, which are always for everything.
- **Weather** has only three sounds, so it keeps its pads, and has no menus. The drum machine keeps its ten too.
- **Foley Experimental** gets its categories from its own pack, like the levels, so that none of its names, nor those of its categories, are in the code.

#### Music

The user asked for this once steps 8 and 9 were built. Steps 10 to 14 are about it.

![Mock-up of the Synthesize dialog for music](ux/synthesize-music.png)

- **All the instruments are one choice in the list,** called **Music**, with a **Default instrument** beside it. The signals and machines join the **Simple effects**.
- **The default instrument is the word before the comma,** as in `harp, C4 E4`. Choosing another one always changes that word, and nothing else. An `i=` stays as it is, even if it now says the same as the default, as in `cello, i=cello D3`, which is right but not needed.
- **`music,` means that there is no default.** A new recipe starts with it. Then there has to be an `i=` before the first note, as in `music, i=piano D3`, and `music, D3` is a mistake that says so. *No default*, in italics, is the first choice in the list for the default instrument. It is what a new recipe shows, and choosing it writes `music,` again.
- **A menu for each family of instruments** is above the piano: Keyboards (piano, organ), Plucked (harp, guitar), Bowed (violin, viola, cello, double bass, strings), Woodwinds (flute, clarinet, oboe, bassoon), Brass (trumpet, horn, trombone, tuba), Percussion (drums, timpani, church bell, doorbell chime, music box, marimba), and Voices and pads (both choirs, pad). The list for the default has the same groups.
- **In this recipe** has a button for each instrument that the recipe has, as for foley. They light up while they play, and that is all that their color means.
- **The chosen instrument is named in bold** at the start of the row of menus, always in the same place, whether the recipe has it yet or not. It is the one for the piano and for the next note. Choosing one, from a menu or from those in the recipe, adds nothing by itself. If it is the drums, their pads take the place of the piano.
- **The instrument and the settings are those at the cursor,** and follow it. The row of names shows the value of each, so that all of them can be seen although they share one line. A value that is changed there stands out until it is used. It stays while the cursor moves, so that it can be taken to another place, and ↺ gives it up.
- **Adding a note first adds whatever was changed,** the instrument too, and nothing that applies there already. As with **Insert**, that is then for the notes after it as well, up to the next change or the end of the part.
- **Audition** makes the piano and the pads only play, with the chosen instrument and all the values that are shown, also those that aren't in the recipe yet. So settings can be tried with an instrument before they are used.
- **There is only one duration,** the **Note duration** above the piano. It is what a key plays, with **Audition** or without it, and what the next note gets. The first choice is **Default (8)**, with whatever the default is at the cursor. A note that is added with it doesn't say its duration, as in `C4`, and changes along with the default. Any other choice is written in the note, as in `C4:8`, even if it is the same as the default, so that the note keeps it. With the cursor in a note, the box shows which of the two that one has, and choosing Default takes its own duration out. **Set as default** adds the `d=` that **Duration** in the line did, for the notes from the cursor on that don't say their own, and the box then says Default. It is dimmed on Default, and when it would change nothing. So Duration leaves the line, for foley and weather too, where it is in ticks.
- **Each setting has a short explanation** beside **Start Ramp**, with its range, and all of it in the tooltip. It ends by saying that a value can be typed too.
- **Foley and weather** work in the same way: the values at the cursor, what was changed is added with the next sound, **Audition**, and the explanations. With **For**, the values are those of the sound that it names.
- **`{ }` without a number** plays once. With a `|` in it, it is still parts that are played together.
- **Whatever is set in any `{ }` is only for that,** each time in a repeat too. After the `}`, everything is as it was before the `{`.

Older versions of the app can't read a recipe with `music,` or with a plain `{ }`.

#### Other dialogs

The other dialogs need less: Trim, Voices and History remember their sizes, the zoom buttons of Trim go beside the waveform, and **Proceed** in Generate Speech becomes **Generate**.

### Menus and keys

| Menu | What is in it |
|---|---|
| File | New, Open, Open Recent, Close, Save, Save As, Save As Directory, the three exports, Exit |
| Edit | As now, with Move Up, Move Down and Delete Entry |
| View | As now, with Problems, and Fold All Sections |
| Append | As now, with Foley… and Weather… |
| **Audio** (new) | Play Entry, Play Script, New Take, Generate Speech, Delete Takes, Delete ALL Takes, Set TaskAGI Key |
| Navigate | As now |
| Help | As now, without the key |

| Key | What it does |
|---|---|
| F5 | Play or pause the entry |
| Shift+F5 | Play or pause the script from here |
| Alt+Up, Alt+Down | Move the entry |

F5 is as good as Play: it can use minutes if the entry has no speech. Space can't be used, since it types a space.

A right-click on an entry gives the same commands: Play Entry, Play Script from Here, Append, Bookmark, Comment Out, Move and Delete, after Cut, Copy and Paste.

## What stays as it is

- The script as text, and the panel that follows it. Nothing changes in the file format.
- The look: paper, brown and amber, in light and dark.
- The meaning of the colored bars. Yellow for "ready" is unusual, but it was chosen so that nobody has to tell green from red.
- What uses minutes, and when it asks.
- Everything that is read-only in the tutorial and the examples.

## Building it

Each step is useful by itself, and can be released by itself. They are built one at a time, each in a new session, because nearly all of them change `gui/MainWindow.axaml`. A step is done once the user has tried it in the app. Then mark it here, and change whatever in this document turned out differently, in the same commit.

| Step | What | Size | Needs | Done |
|---|---|---|---|---|
| 1 | Keep the takes and Delete take from moving Play. Window and panel sizes remembered, and a larger first size. Description with several lines. Options in one column | Small | | Yes |
| 2 | One text size for everything, and darker labels | Medium | | Yes |
| 3 | The panel's frame: the icons at the top, naming a bookmark, the play strip with the takes, and the controls for the whole script without Generate | Medium | | Yes |
| 4 | The settings in groups, in one column, for characters, dialogs and sounds | Medium | | Yes |
| 5 | The cue's Action, and the metadata form | Medium | | Yes |
| 6 | The handles, also on the dividers, going back step by step, and skipping by 5 seconds | Medium | The time for ⏮, by trying it | Yes |
| 7 | Foley and weather: first in the list, in the Append menu, and the menus for the categories. The order of the parts of Synthesize | Medium | | Yes |
| 8 | The rest of Synthesize: its settings share one line | Small | | Yes |
| 9 | Problems in the status line, folding sections, menus, keys and right-click | Medium | | Yes |
| 10 | The notation: `music,` and `{ }` without a number | Small | | Yes |
| 11 | The list of sounds: Music with its default instrument, and the signals and machines in Simple effects. **Proceed** in Generate Speech becomes **Generate** | Medium | 10 | Yes |
| 12 | The instruments: a menu for each family, and those in the recipe, in place of Instrument in the line | Medium | 11 | Yes |
| 13 | The settings: one duration, the values at the cursor, adding what was changed with the next note, Audition, and the short explanations. Also for foley and weather | Large | 12 | Yes |
| 14 | The guides for agents, the examples, and all the pictures of Synthesize | Small | 13 | Yes |

**Between steps 7 and 8,** the user asked for one more thing: a sound whose recipe is hidden stays so when its comment or its name is clicked or typed in. Both can be changed in place, and only the **+** opens it, or Find for a match in the recipe.

How step 1 differs from the rest of this document, until later steps change it:

- **The box for a Description** always has eight lines, until step 6 gives it a handle.
- **The panel** can't be made narrower than 200 pixels, so that it is never remembered as out of sight.

How step 3 differs from the mock-ups:

- **Sounds and cues** say **♪ Free** too, as nothing about them uses minutes.
- **In a narrow panel,** New take and Delete take go on a line above the takes, and not under them, where the open list would cover them.
- **Before the first take,** the box is empty, beside "of 0".
- **The time of the whole script** is at the right of the upper row, beside repeat. How long the script is isn't known until all its speech has been generated, so until then only the first time is there.
- **A comment** can be moved and deleted at the top of the panel too.
- **Going back step by step and skipping** aren't there until step 6. ⏮ and ⏭ work as before.

How step 4 differs from the mock-ups:

- **The sample button** is small and green, and always right after the name of the voice. Change… is at the right end of that line. If there isn't enough room, as for a long name at the normal width of the panel, Change… goes to the next line, under the sample button. A name that still doesn't fit is cut off, with all of it in its tooltip.
- **The description of a voice** is shown in full, instead of two lines with the rest in a tooltip, and the name of the voice is larger than the other text.
- **In a narrow panel,** below about 305 pixels, the label of each setting goes above its field, as the three don't fit beside each other.
- **Language and Effect** have no unit, so their fields are a little wider than the others in a panel of the normal width. The longest effects wouldn't fit otherwise.
- **The mood has ↺ too,** and so have the options, cues and the language of a pronunciation, so that it is the same everywhere.
- **The options** under the title, Voices and Sounds have a Mix group like the others.
- **Cues** have ↺ beside each label. The two ramps are always a pair on a line of their own, and so are Delay and Pause. In a narrow panel, the two go under each other. How long a loop lasts is beside Loop, and dimmed without Loop, so that nothing moves. Step 5 has to keep that.
- **The heading of Try a line** says what this line will cost, like the play strip, and not only that it uses minutes.
- **The gray values** are in italics, in cues too, so that a 1 that is set never looks like one that isn't. They show whenever a field is empty, also while the cursor is in it.
- **A dialog** fits in a window of about 810 pixels.

How step 5 differs from the mock-ups:

- **Changing the action** takes the settings that the new one can't have out of the script, and the status line names them. Going back to **Play** brings them back, and so does Undo, in one step.
- **In a cue,** the delay and the pause are a pair, and so are the ramps, as step 4 left them. **Under the script** and **Loop for** start at the left edge, as the seconds wouldn't fit beside **Loop for** otherwise in a panel of the normal width.
- **A cue with its own sound** can only play it, so **Stop** and **Wait for its end** are dimmed.
- **The metadata has ↺** beside every field that is filled in, like all the other settings.
- **Clicking a line of the metadata** leaves the cursor in the script, or nothing could be typed there. The form shows its field with an amber line around it.
- **A field that is there twice** shows the line that you are in, or else the first.
- **Description** still has eight lines, until step 6.
- **A pronunciation** has its language before **Match case**, and its first field is called **Word**, as **Word or phrase** doesn't fit beside it.

How step 6 differs from the mock-ups:

- **In a narrow panel,** below about 300 pixels, what a dialog costs goes on a line under its buttons. In the controls for the whole script, ⏮, Play script and ⏭ stay on the first line, and −5 s and +5 s are on a second, between the buttons that go to the start and the end. Below about 225 pixels, −5 s and +5 s of a single entry go on a second line too. All of this depends only on the width.
- **A raised grip with diagonal grooves** marks the handles and the dividers, and is no wider than it has to be. They were plain bars, amber under the boxes, which looked like warnings and like a scroll bar. Only the one under the pointer is amber now, and a pale one. The whole line of a divider lit up at first, which was too much, and it could be dragged anywhere along it.
- **⏮ gives a full second for the next press,** also in a short entry. Half the length of an entry was tried for those of less than two seconds, and was too little time to press again.
- **−5 s and +5 s for the whole script** also work before it has been played, from where Play script would start. They pass over dialogs that have no speech.
- **After skipping to the very end** while paused, Play script starts the last entry again.
- **The grip of a divider** can be grabbed a little to the right of the line, and not to its left, where the scroll bars are.
- **The recipe of Synthesize** takes the room that is left, as before, until its handle is dragged. Then it keeps its height, and the piano stays as it is.

How step 7 differs from the mock-ups:

- **The order of the parts** came with this step: the recipe, the buttons for notes, the menus or the piano, the pads, and the settings last. **Note duration** has its label above it.
- **All the settings could be seen,** each in a thin box with its buttons, until step 8 had them share one line.
- **The voice** is called **Semitone voice shift**, and all the ramps have a button called **Start Ramp**.
- **How long the sound is, or what is wrong with it,** is straight after the label of the recipe, and not at the right. It always has one line.
- **Insert example** is gone, along with the examples.
- **Wind, surf, radio static and the drone** share one line in the list, **Simple effects**, with a radio button for each. Wind was in the list twice before, by itself and in Weather.
- **The menus** are all as wide as each other, but narrower than the pads, so that they fit on one line, also with Foley Experimental. In a narrow window they wrap.
- **The pads** are a little lower than those of the drums, and there are always two rows of places. More of them don't scroll into sight by themselves, as that would move the others.
- **The description of a sound** is the tooltip of the list, and not beside it. Only the sounds without notes show it, as they have room for it.
- **The window** opens 40 pixels higher than before.

How step 8 differs from the mock-ups:

- **The settings that every sound has** come first, so they are always in the same place: volume, tempo, pan and duration. After them, in a group of their own, are those for music, or for foley and weather.
- **The setting that was used last** is remembered apart for music, for foley and for weather. Before there is one, it is the tempo, or the force.
- **Each setting keeps its value** while another one is shown, and Enter in its box inserts it.
- **Instrument** is in the row too, but only for now: the user likes the line, and wants the instruments to get buttons of their own above it, as foley has.

How step 9 differs from the mock-ups:

- **The number of problems** is a red block in the status line. With its first color, it was too easy to miss.
- **The heading of a folded section** has a red bar and the number of problems if there are any in it, so that folding never hides them without a trace.
- **The list of problems** is as high as the problems in it, up to five, and scrolls if there are more. It has a handle, and the height that is dragged is remembered. A double-click makes it fit again.
- **The list slides up and down,** and a triangle folds it, as an ✕ looked as if it dismissed the problems.

What step 10 decided, and left for later:

- **A rest needs no instrument,** so `music, R` is right, and silent. A `music,` with nothing after it is a mistake, as for any instrument.
- **All braces are a scope,** also those of a repeat, whose settings used to go on after it. The user decided this when they tried the step. A ramp has to end in the braces that it starts in, but a tie can cross the ends of a repeat, as it isn't a setting.
- **An `i=` isn't counted when what is left to chance is picked,** so no change of the default instrument changes the rests.
- **A key that is pressed where there is no instrument** added its note, without a sound. Since step 13, the piano is blank there.

How step 11 differs from the mock-ups:

- **The labels** of Sound and Default instrument are above their boxes, like the others in the dialog. In a narrow window, the second box goes under the first.
- **The list of sounds** has no headings any more, as only five lines are left: Nothing yet, Foley, Weather, Simple effects and Music.
- **The simple effects** are in two groups, In the background, and Signals and machines. The box for the words of Morse code is under its button, which is the last, so that nothing moves.
- **The recipe is lower** for all the sounds without notes, as the nine simple effects need the room.
- **Each kind of sound gets back all of its text,** so Music has its default instrument again after a look at Foley. If the name in front of the comma has a mistake in it, what comes after it is kept too.
- **The families** are in `SynthKind.Families`, for the menus of step 12.

How step 12 differs from the mock-up:

- **What is chosen but not in the recipe yet** has an amber frame around its name, with ↺ in it, which goes back to the one at the cursor. `SynthEditor.ChooseNext` is made for the other settings of step 13 too.
- **The notes after a new one** get its instrument too. Only if they can't be played by it, as when a harp is put in the middle of drums, they get an `i=` with their own.
- **An `i=` without a note after it** is replaced, and not followed by another.
- **In a chord,** another instrument starts a new note. **A tie** in front of the new note is taken away. **A rest** leaves what is chosen for the next note. While **a glide** waits for its second key, the instruments are dimmed.
- **The buttons in the recipe** are as wide as their names and in one row, which scrolls to the side.
- **The piano and the drums** have the same height, which only the size of the window changes. The piano with all 88 keys is a little lower, with room under it.
- **Tie and Glide** stay in their places for the drums, but are dimmed.
- **The help above the piano** is one shorter text, the same for keys and pads.

How step 13 differs from the mock-up:

- **Try without adding** is called **Audition**, and is just above the right end of the piano or the pads, as the user asked once they saw it. It is off whenever the dialog opens. **Shift** is its sustain pedal, which the user asked for later, and a second click on a note that it holds takes that out. Turning Audition off while it holds notes adds those to the recipe.
- **A changed value** has the frame of the chosen instrument, around the value beside its name and around the box, with ↺ in it.
- **What isn't allowed at the cursor waits,** and the explanation says why. So does what the next note doesn't need: a rest takes only the tempo, the time signature and the rubato, and the voice shift and what is for a single sound wait for a sound that they are for.
- **In a chord,** other settings than the instrument wait for the next note, and the tone joins the chord. **In a glide** that waits for its second key, all of them are dimmed. **A tie** stays.
- **In a ramp that has an end,** another value ends the ramp in front of the new note, where it has got to, so that the notes before it stay as they were, as in `v=50 v=20 D4`. One without an end yet ends with the new value. Straight after its start, the ramp starts from the new value.
- **Start Ramp** starts from the value that is shown, and writes that too if it was changed.
- **A setting that would make a mistake further on,** as a shorter bar can for accents, waits too.
- **Set as default** also takes the duration out of the notes that are selected, if it is the same, so that the box says Default.
- **For** has nothing to do with the duration, which is always for everything. With a single sound chosen there, the values are those of that sound, and the short explanations say what a percentage does.
- **A note that is added** is still played at full volume, or a crescendo from silence would be written without hearing it. Only Audition has the volume.
- **The explanation** goes under the line in a narrow window. It always has room for two lines.
- **Without an instrument,** neither a default one nor an `i=` nor one chosen for the next note, the piano is blank and says to choose one first, as the user asked. A typed note without one is a mistake as before, and the line above the recipe is now red for any mistake that has a place in it.
- **Chord** starts a new chord with the first key, and no longer adds to the note before the cursor. Audition builds one up too, without adding it.
- **Scope** is a new button that adds `{ }`, or puts it around the notes that are selected. The order is Scope, Repeat, Parallel.
- **`i=default`** is new in the notation, as the user asked for a way back to the default instrument. ↺ beside the instrument chooses it if nothing else is chosen.
- **Insert** beside the instrument writes its `i=` at the cursor without a note, for changing notes that are there already.
- **The Append menu** has the four kinds of sounds with the names of the list in the dialog, and no Synthesized Sound any more.
- **A click on a key** plays the note for its duration, and a key that is held sounds until it is let go, with Audition on or off. What is written always has the chosen duration. Drums, foley and thunder can't be held.

What step 14 found, and what the website needs:

- **The pictures** were right already, as step 13 had taken them again. Only the number of the instrument was moved, as it seemed to belong to **Set as default**.
- **`i=default` and `music,`** need an example each, as `music,` has no default instrument to go back to. They are under Several instruments in `synthesized_sounds.s2a`.
- **The Wedding March** in The Ring starts with `music,` too, as each of its parts names its instrument. It sounds exactly the same.
- **Only the sound cheat sheet** has the notation, so `SCRIPT_SOUNDS.md`, which sends agents there, didn't have to change.
- **The website** gets the documents, the agents' files, the examples and the pictures by itself with a release. The list of features on modsoftman.com needs nothing for this step, as `docs/FEATURES.md` didn't change.

What to look out for in steps 13 and 14:

- **Nobody relies on old recipes yet,** the user said, so they may change if there is a reason. What is left to chance is picked by the number of each word, not counting an `i=`. `music, i=piano D3` has to sound exactly like `piano, D3`.
- **Nothing is written by itself.** Opening a recipe, moving the cursor or trying a key never changes it.
- **In a ramp,** the value at the cursor is the one that it has reached there. It counts as changed only if the user changes it, so a note that is added in a ramp doesn't end it.
- **A note at the start of a ramp from silence** can't be heard. When a key is tried at volume 0, the status should say so.

What to look out for:

- **The tutorial** points at the panel, the takes and the controls for the whole script, so its stops have to find them in their new places.
- **The help** has numbered screenshots of every panel, whose numbers and lists change with steps 3 to 5, 7 and 8. `docs/FEATURES.md` has lines about the text size and the remembered window, which the website still needs.
- **Foley Experimental:** its categories are in its pack, and `foleyx/CLAUDE.md` says that a new sound needs one. A sound without a category goes in one called Other. The names stay out of the code, the help and the screenshots.
- **Read-only:** the new buttons and menu items need the class `changes`, and the new keys have to check `IsReadOnly`.

## Decided

- **The settings of Synthesize share one line,** and aren't all in sight in boxes, as they were in step 7. The instruments leave it in step 12.
- **`music,` is only for a recipe without a default instrument.** Changing the default always changes the word before the comma, and only that.
- **Trying a key uses what the settings are showing,** and not only what is in the recipe, and a new note takes along what was changed.
- **There is one duration in Synthesize,** and not one for the next note and another for the default, which were easy to mix up.
- **Bells and mallets are percussion.**
- **There is one text size for everything,** not one for the script and another for the rest.
- **The controls for the whole script stay at the bottom right.** You often go between Play and the panel with the mouse. The first draft had them along the bottom of the window.
- **Generate is only in the menu,** as you rarely use it. The status line still says how much speech is missing.
- **⏮ goes further back with each press,** if that comes within one second, and 5 seconds can be skipped either way. Music players use about three seconds, but many dialogs are shorter than that.
- **Append keeps its name.** What it adds goes after the entry that you are in, and Insert would suggest before it.
- **The sample dialog of a character is out of the way,** and Play for a sound is at the top.
- **Foley and weather come first,** and foley has menus by category.
- **Bookmark, Move and Delete are icons with tooltips,** without words, which would need a row of their own.
- **The metadata is one form.** It is the only panel that isn't about a single line.
- **The public foley has the categories Steps, Doors, Hits and Voices.** Those of Foley Experimental are decided too, and are only in its pack.
- **Folded sections are remembered for each script,** on this computer and not in the file.
- **There is an Audio menu,** for what is about speech and is now in File and Help.
- **F5 and Shift+F5** play the entry and the script.
- **The dividers have grips that can always be seen,** not only under the pointer, since they would have to be found first.
