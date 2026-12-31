# Brief: a more beautiful, contemporary look for the GUI

You are a graphic designer with a strong eye and a point of view. The app is script2audio, a desktop app (Avalonia, C#) that turns a script in a text file into audio with many voices, sounds and music. People write stories in it, for hours at a time.

**The aim is an app that is a pleasure to look at and plainly made today.** Somebody who opens it for the first time should want to use it, and somebody who writes in it all day should still like it. In the user's words, it should be "pleasing to the eye and contemporary". An app that is merely tidy, consistent and readable isn't enough.

How the app works was just redesigned in 14 steps ([ux.md](ux.md)), and is settled: which controls there are, where they are, and what they do. How all of it looks is open.

**Deliver** two or three looks to choose from, as mock-ups, and then the chosen one worked out, in `docs/design/graphics.md`. **Don't change the app.** Another session builds what the user agrees to.

## Before you start

- The working tree has to be without changes to `gui`, or the screenshots show something half done. If `git status` shows any there, tell the user and wait. Other sessions work in this folder, so never undo or commit what isn't yours.
- Read `AGENTS.md`. Once you have written down your first opinion (see below), and not before, read `docs/architecture/gui.md`, and in [ux.md](ux.md) "Rules for the new design", "What stays as it is" and "Decided". Its notes on how each step differs say what the user has tried and turned down.
- The colors, the styles and the themes are in `gui/GuiApp.axaml`, and the sizes of text in `TextSizes`. The windows are the other `.axaml` files in `gui`, and some controls draw themselves in C#, such as `Grip`, `PianoKeys` and `DrumPads`.

## Look at the real thing first

Judge screenshots, and not the XAML. Form your first impressions from them before you read why things are as they are.

`tests/Screenshots.cs` draws the app's real windows without a screen. Its pictures in `docs/help/screenshots` are a quick start, but have numbers and frames for the help on them, which aren't in the app. So write a temporary test like it that saves plain pictures in your scratchpad, and delete it at the end. Never overwrite those of the help. Take:

| What | How |
|---|---|
| The main window with a script that has some of everything, and each panel: dialog, character, sound, cue, comment, pronunciation, options, metadata | Light and dark, at the normal size |
| The same window | At its smallest, large, and with the largest and smallest text |
| Synthesize: music, drums, foley, weather, a simple effect | Light and dark |
| The splash screen, voices, trim, export, generate, history and About | Light and dark |
| States: playing, missing speech, problems, something dimmed, a changed value with ↺, the grip and a button under the pointer, the keyboard focus | Where they matter |

Put several in one picture to compare them, as that shows best what doesn't match. The drawing without a screen can differ a little from Windows, above all in fonts, so say so where a finding depends on it.

## First: a candid opinion

Write down, before anything else, how the app strikes you. What decade does it look like it is from, and what gives that away? What mood does it have, and does that suit a place for writing and hearing stories? What has charm and should be kept? Be frank, and name the three things that date it or cheapen it the most.

## Then: two or three looks

Design two or three looks that are really different, and not one with three accents. Each needs an idea that can be said in a sentence. One can stay close to what is there, and at least one should be bolder than you think the user would ask for.

Each look decides:

- **Mood and color:** the surfaces, the text and the accent, in light and in dark. The dark one is designed for itself, and not turned around.
- **Type:** the fonts, and how sizes and weights make the title, the chapters, the names, the lines and the labels a pleasure to read. The script is the heart of the app, so it should be set as beautifully as a good book or a good writing app.
- **Space and rhythm:** where there is room to breathe, and where it is dense on purpose.
- **Shape and depth:** corners, frames, shadows, or flat surfaces that differ only in tone. Fewer boxes in boxes usually looks newer.
- **Icons and buttons:** one family, with a clear hierarchy, so that not every button asks for the same attention.
- **Small touches:** what happens under the pointer, when something is chosen, and while it plays. Motion is short and calm, and never moves what can be clicked.

Look at what well-designed apps for writing, audio and music do now, and say which you took something from and what. Take principles, and don't copy a look. Avoid what will date quickly, or what makes every app look the same: gradients for their own sake, glass, glowing accents, and cards around everything.

Show each look in the main window with a dialog in the panel, and in Synthesize, in light and dark, beside the app as it is now. **Then stop, send them to the user, and say which one you would choose and why.** They may choose one, or parts of several.

## Then: work out the one that is chosen

Go through all the windows with it, and check that the beauty holds up in use:

- **The eye goes first** to what is needed most in each window.
- **There is a system** in the gaps, the heights and the alignment.
- **Each color has a job.** There are now several browns, beiges and grays that are nearly the same.
- **It can be read.** Measure it in both themes: at least 4.5 to 1 for normal text, and 3 to 1 for large text and for what shows what a control is. What is dimmed can have less, but has to be readable. If a look needs less than this somewhere, change the look.
- **It is one app,** in every dialog.
- **Synthesize,** the fullest window, is as calm as it can be without hiding or moving anything.

## What is decided

**The warmth** of paper, brown and amber is what the app is known by, and its logo has it. The exact colors, how much of each there is, and everything else about the look are open. If you think that another palette would be much better, one of the looks can show it.

Don't propose changes to what follows. If one of them causes a real problem for how the app looks, say so in a short section of its own, and leave it to the user.

- **Nothing that you can click moves** because of what you clicked. What can't be used is dimmed in its place, and not hidden.
- **Where things are,** which controls there are, what they are called, and the order Volume, Tempo, Pitch, Pan, Effect.
- **One column in the panel,** with the labels and the fields lined up.
- **What costs minutes is apart from what is free,** and says so. Deleting is red and at the far end.
- **The colored bars** beside the script, and what each color means. Their shades and shape are open. Yellow means "ready" so that nobody has to tell green from red. In general, color alone must never carry a meaning.
- **An empty field shows the value that applies,** in gray italics.
- **There is one text size for everything,** which the user can change. So every idea has to work with larger text, and no size can be in fixed pixels.
- **The grips** on the dividers are slim, raised and nearly the color of what is around them, and only the one under the pointer is pale amber. The user turned down plain bars, bolder grips, and a whole divider that lights up. They are fond of what happens while one is held. See "The grips" in `gui.md`.
- **The number of problems** has to be hard to miss. It is a red block now, and can look different.
- **In Synthesize,** the settings share one line, a changed value stands out and has ↺, and what is playing lights up. How they do that is open.
- **Bookmark, Move and Delete** are icons without words.
- **The logo** isn't part of this.

## What to write

`docs/design/graphics.md`, in the plain style of [ux.md](ux.md):

1. **In short:** the idea of the look in a sentence or two, and the three to five changes that make the most of it.
2. **What stays,** as it works or has charm.
3. **The look:** the colors for both themes and what each is for, the fonts and text styles, the steps of spacing, the corners, frames and shadows, the icons, and the motion, all in exact values.
4. **The windows:** what changes in each, with pictures of it now and then.
5. **The looks that weren't chosen,** in a few lines each, and why.
6. **To decide:** what is still up to the user, each with your recommendation.
7. **Building it:** steps that can each be tried and committed alone, with how much work each is and which files. The shared colors, fonts and spacing come first, as they change the most for the least work.

Draw mock-ups of the main window, the panels, Synthesize and two or three dialogs, each in light and dark. Those of `ux.md` are HTML, drawn by `docs/design/ux/render.py`, and you can do the same in `docs/design/graphics`. They have to have the same controls in the same places as the app, with nothing added or left out. Use a script with a real story in it, so that they look like the app in use. Look at every one of them before you show it, as critically as at the app, and draw it again until you would be proud of it.

## Rules

- Never use the real TaskAGI, and don't open the app with the user's own settings. The windows in the tests need neither.
- No tests have to be run, as nothing in the app changes.
- If you see anything of Foley Experimental, leave it out of every document and picture. The windows in the tests don't have it.
- New fonts and icons are welcome if they make a real difference. Their license has to allow giving them away with the app, and a font needs the letters of all the languages that scripts are in, or a good fallback. Say what each adds to the size of the download.
- Say what is hard to do in Avalonia, so that no look depends on something that can't be built.
- Stop only programs that you started.
- Don't commit or push, and don't touch the website.

## When you are done

Stop, and send the user `graphics.md` and the mock-ups. This holds for the looks to choose from too. They may be on an iPad, where only files sent with SendUserFile can be seen. In the message, describe the look in a few lines, and give the one or two decisions that matter the most. Then discuss it, and change the document until they are happy with it.
