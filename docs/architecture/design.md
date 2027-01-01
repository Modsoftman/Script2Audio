# How the app is laid out and looks, and why

Read this before you add a window, a panel or a control, or change where something is or how it looks. [gui.md](gui.md) says how all of it is built. This page has what the user decided, mostly by trying it, and what was tried and turned down, so that neither is undone by accident. The layout was redesigned in December 2026, and then the look. The designs and their mock-ups are in the history of Git, in `docs/design` of commit `ebaba07`.

## Rules for anything new

1. **Nothing that can be clicked moves because of what was clicked.** What can't be used is dimmed in its place, not hidden. Text that varies has a fixed space. Before this rule, the first Play of a dialog put **Delete take** under the pointer, so a second click deleted the take that was just paid for.
2. **Play never scrolls away** for a dialog, a sound or a cue, and is in the same place for each.
3. **Volume, Tempo, Pitch, Pan, Effect,** in that order, in every panel, dialog and hint.
4. **One column of settings,** with the labels on the left. Only the few pairs are side by side.
5. **What costs minutes is apart from what is free,** and says so. That is why Speed is under Speech and Tempo under Mix.
6. **Deleting is red, at the far end, and never beside what is pressed often.**
7. **Whatever the user resizes stays that way.**
8. **An empty field shows the value that applies,** in italics.
9. **Nothing opens or is written by itself.** The list of problems stays closed while the user types, a hidden recipe stays hidden, and opening a recipe or trying a key never changes it.
10. **An explanation that somebody needs is never cut to make a window look tidier.** Shorten it, or put it in a tooltip that stays when tooltips are turned off.

## The layout

- **The controls for the whole script are at the bottom right,** as the user often goes between Play and the panel with the mouse. The first draft had them along the bottom of the window.
- **Generate Speech is only in the menu,** as it is seldom used. The status line says how much speech is missing.
- **Bookmark, move and delete are icons** at the top of the panel, without words, which would need a row of their own.
- **Try a line** is at the end of a character's panel, as it is seldom needed. A sound has Play at the top, as that is pressed all the time.
- **⏮ goes one further back with each press** within a second. Music players use about three seconds, but many dialogs are shorter than that. Half the length of a short entry was tried, and was too little time to press again.
- **The metadata is one form,** the only panel that isn't about a single line.
- **Append keeps its name.** What it adds goes after the current entry, and Insert would suggest before it.
- **F5 plays the entry and Shift+F5 the script,** as Space types a space.
- **The dividers have grips that can always be seen,** since they would have to be found first. [The grips](gui.md#the-grips) says how they look.
- **The list of problems folds with a triangle.** An ✕ looked as if it dismissed the problems.

## Synthesize

[sounds.md](sounds.md#the-dialog) says how the dialog works. These are the user's decisions:

- **Foley and weather come first** in the list of sounds, and all the instruments are one choice, Music. Foley has a menu for each category, as a pad for every sound made each of them too small.
- **The settings share one line.** With each in a box of its own there were too many buttons. The price is one more click to go from one to another.
- **There is one duration,** and not one for the next note and another for the default, which were easy to mix up.
- **Trying a key uses what the settings show,** not only what is in the recipe, and a new note takes along whatever was changed.
- **Choosing a default instrument changes only the word in front of the comma.** `music,` is only for a recipe without a default.
- **Bells and mallets are percussion.**

## The look

There are two themes, which the user knows as Light and Dark, and which the design called Daylight and Walnut: warm paper, and dark brown wood. They follow Windows, unless one is chosen in **View > Theme**. The story comes first, and everything around it is quiet.

- **Georgia is for what is read:** the spoken words, the directions, headings, the description of a voice, and what a dialog is about. Segoe UI is for what is used: cues, the lists above the script, recipes, fields, buttons and labels.
- **Sizes at normal text size:** speech has 16 with lines 24 high, directions 15 and italic, cues and the lists 15, chapters 22 and sections 19. The mock-up had 22 for both, but a section should look smaller than a chapter.
- **Directions have lining digits.** Georgia's usual ones go above and below the line, so `volume=150` was hard to read, and its 1 looks like a small capital I.
- **Corners are 5 round,** lines are fine, and only what pops up over the window has a shadow.

What the colors mean is in [Colors](gui.md#colors). These were chosen with care:

- **Play script stands out the most,** and the other Play buttons are quieter, so that the two aren't mixed up.
- **The main button of a dialog** has an accent outline and ordinary letters. Red letters are only for what loses something, so **Stop** has ordinary ones.
- **The number of problems** is a rose block with a red bar at its left edge, and the same bar runs down the open list and ties the two together. It has to draw the eye: an earlier color was too easy to miss. A warning or a mistake in a dialog looks the same. One that loses nothing is honey.
- **Yellow means ready.** That is unusual, but nobody has to tell green from red.
- **A setting that is chosen is honey.** Copper was tried, and looked like a warning.
- **The bar of the current line in the lists above the script is a quiet brown,** as copper looked like the red of a mistake.
- **A setting that has ↺ has its value in the accent color,** and nothing else in the panel does. It isn't bold.
- **Text that is selected** has the main color whatever its style, as the others can't be read well on teal.
- **A cue with its own recipe** has the one color of cues, so that it stays behind the story. The recipe has its colors in the panel.
- **Comments** are quiet, and keep less room around them than the mock-up had. The user chose that from pictures of both.

**Welcome** doesn't link to an update, and a download doesn't say how long it still takes. Both were in the mock-ups, and were left out because the app offers the update by itself and shows a percentage.

## Changing it

- Look at a change in both themes, with normal and large text, and in a small window. Look at it under the mouse, pressed, disabled and with the keyboard in it.
- A mock-up shows a direction. Where it differs from the app and nobody has said why, keep the app, or ask the user which they want.
- Let the user try anything that they will see before it is committed.

## Never tried

Nobody has looked at the styled text with a real input method, such as for Japanese, at the app on a screen with display scaling, at the fonts that Windows uses when Georgia or Segoe UI is missing, or at Generate Speech after a real failure of TaskAGI. Take a line out once somebody has.
