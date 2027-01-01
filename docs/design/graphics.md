# Daylight and Walnut

The agreed designs are [the main window](graphics.html), [the main window panels](panels.html), [editable script and recipe text](editing.html), [Synthesize](synthesize.html), [Tap Rhythm](tap-rhythm.html), [Voices](voices.html), [Trim & Level](trim.html), [Generate Speech](generate.html), [Export](export.html) and the [dialog gallery](dialogs.html). All ten mock-ups open locally in a browser. The controls above the windows are for comparing designs only.

## How to use this guide during implementation

**Preserve the existing app by default. Only change details explicitly called out in this guide or subsequently approved by the user.** The mock-ups illustrate the written decisions. Keep the current Avalonia implementation and Help as the reference for clearly incidental differences and details the design does not address.

**If it is unclear whether a difference in a screenshot or HTML mock-up was intentional, ask the user.** Identify the screen and the specific detail, describe how the app and preview differ, and ask which version to keep. Wait for the answer before deciding that detail. Continue with unrelated work where the design is clear.

Before changing a screen, compare it with the current app and identify the intended differences. Reuse the existing icons, grips, templates and controls wherever possible. Preserve their geometry, scaling, hit areas, hover and drag effects, keyboard behaviour and accessibility unless a specific change is documented. A missing control, abbreviated example, simulated action or preview-only selector does not change the app’s features.

Review the result against the app as it was before the change, including wrapped text, larger text and both themes. Correct unintended differences. If an approved visual change would require changing behaviour or compromising performance, explain the trade-off and ask before proceeding. Start with the [script line prototype and measurements](#performance-requirements-for-implementation).

### Deliberate changes and what stays

Use this table to find the approved changes. The linked sections give the details and take precedence over earlier mock-ups. In particular, use the panel gallery for paired fields and the editable text preview for script rows and recipe marks, even where the full-window previews differ.

| Area | Deliberate change | Keep from the app |
|---|---|---|
| [Daylight and Walnut](#shared-colours-and-main-window-measurements) | Apply the warm palettes, type hierarchy, fine rules and compact control spacing throughout. | Text scaling, font fallback, keyboard access, focus feedback and usable hit areas. |
| [Script and navigation](#the-script-and-navigation) | Use the accent for the selected chapter and bookmark ribbon. Use the approved yellow for ready rows and teal for audio marks. | The slender ribbon beside the note, continuous readiness bar, existing mark meanings and navigation behaviour. |
| [Editable text](#editable-script-and-recipe-text) | Keep names, directions, spoken words and cues visually distinct while editing. Use stronger entry rules in Walnut and a separate teal text selection. | The text itself, normal selection and caret behaviour, where separators appear with Blank Lines on or off, and the [row performance requirements](#performance-requirements-for-implementation). |
| [Playback](#the-dialog-panel) | Give Play script the strongest highlight. Use the quieter local Play colours in the panel, with a deeper teal in Walnut. Keep both labels regular weight. | Which action plays what, whether it costs minutes, and the availability and placement of the playback strips while scrolling. |
| [Panels](#main-window-panels) | Compact ordinary rows with labels on the left. Put labels above the [four pairs](#paired-fields), including the newly paired trim Start and End. Distinguish inherited values from overrides. | Related controls stay together. Preserve the app’s rules for what is available, resettable or disabled. |
| [Problems and grips](#problems-and-grips) | Give the count a conspicuous rose background and extend the red left edge down the entire open list. Adapt grip colours to the themes. | The bottom-right warning, upward animation, remembered height, double-click fitting, grip geometry, hover glow and moving light bands. |
| [Synthesize](#synthesize) and [Tap Rhythm](#tap-rhythm) | Use honey or bronze for selected settings, separate frames for pending values and amber for playback. Colour instruments, parameters and notes distinctly. | Clicking a note auditions it. Note frames belong to Fill In. Choosing a setting leaves matching recipe text alone. Preserve timing, tapping and calibration. |
| [Voices](#voices) and [Trim & Level](#trim--level) | Give voice descriptions a full line and the selected voice a distinct details pane. Use coral and sea glass for the two envelopes and copper trim tabs. | Voice filtering, selection and playback, the existing waveform drawing method, limiter and trim behaviour. |
| [Generate Speech](#generate-speech) and [Export](#export) | Put estimated usage beside the balance. Give Export a cover and title header, aligned fields and an estimate beside the actions. | Quota confirmation, retry and cancellation, available formats, conditional options and destination picker. |
| [Remaining dialogs](#dialog-gallery) | Give Welcome and About the shared waveform and wordmark. Follow the individual dialog layouts, including independently scrolling update notes and clearly distinguished destructive actions. | The original logo, tutorial flow, update decisions, safe defaults, warnings and the exact scope of each destructive operation. |

## The main window

[Open the interactive mock-up](graphics.html) in a browser. It starts with the two themes side by side. Choose **Daylight** or **Walnut** to see one at a time. The left and right arrow keys switch between them. Click **3 problems** to fold or unfold the list. Drag the grip at the top of the list to resize it and double-click to fit.

This is the agreed design for the main window with the **Dialog** panel. It uses the Editorial look with the compact panel (A2). The two themes share the same layout, type and controls. Daylight has the warmth of ivory paper and copper. Walnut pairs warm charcoal with cream lettering and amber names.

The example is [The Keeper of Gull Rock](../example/example_script.s2a), at normal text size with navigation open. In Chapter 2, Caoimhe says “Tom. They buried you in the spring.” The selected line shows the mood, pan, pause and second take together. The times, readiness and three problems are illustrative. The mock-up is a self-contained design reference. It does not edit the script or play or generate audio.

## The script and navigation

Give the story room. Set the spoken words in a serif face, the speaker's name in bold in the accent colour and the directions in a quieter italic. Keep sound cues distinct in a sans serif face. Leave the script punctuation visible. Keep the fine separators between Script entries, including consecutive sound cues. Follow the [editable text preview](editing.html) for spacing, separators and styling during editing.

Indent the chapters, sections and bookmarks in navigation. Use the same selection colour for the current chapter and the selected script entry, with a narrow accent at the left of the chapter.

Keep the [bookmark ribbon beside the music note](editing.html#1-1) in the right margin of the script, aligned with the first line even when the entry wraps. The ribbon sits on the left and the note on the right. Reserve both positions so adding a bookmark never moves the note or makes the row taller. During playback the play marker takes the note’s place.

**Only the bookmark colour changes.** Keep the original filled ribbon in the script and navigation, 7 × 11 at normal text size, with no outline. Its path is `M0,0 H7 V11 L3.5,8 L0,11 Z`. Preserve the separate panel button path `M0,0 H8 V12 L4,8.5 L0,12 Z`, outlined when unmarked and filled when marked. Use the existing paths and margins in [MainWindow.axaml](../../gui/MainWindow.axaml) and the scaling in [TextSizes.cs](../../gui/TextSizes.cs). The clickable margin stays wider than the ribbon.

**The yellow bar must be continuous.** It should be possible to glance down the edge of the script and see whether a whole passage is ready. Run the colour right to the ends of adjoining ready rows, including their padding. Leave no decorative breaks at selections, rules or headings. A real change in readiness must still show. Keep the existing meanings of yellow, blue, red and no bar as described in [What the colors mean](../help/HELP.md#what-the-colors-mean).

## The Dialog panel

Save vertical space here first. Align ordinary fields in one column with labels on the left. For **Delay before** and **Pause after**, follow the [updated Dialog panel](panels.html#13) in the gallery. Put the two fields side by side with labels above. Use short gaps between rows and a little more room before **Speech**, **Mix** and **Timing**. Keep the warning about minutes beside Speech and the free-to-change labels beside Mix and Timing. Inherited values appear in muted italics. Show overrides in the accent colour with the reset arrow. Keep the delete actions red and at the far end.

At the size shown, folding Problems should leave everything through **Pause after** in view. If there is less height, scroll the settings between the two playback areas. Keep both sets of playback controls in place.

**Play script** is the main playback action. Give the dialog **Play** a quieter highlight. Use regular-weight lettering on both. In Daylight, use two strengths of sea glass. In Walnut, use light lettering on deep teal for the dialog and a lighter grey-green for the whole script. The darker dialog button was chosen after comparing the two colours in place. Copper fills competed with the warning.

## Main window panels

[Open the interactive panel gallery](panels.html). Choose a numbered entry and use the menu below the list to try its other examples. The 13 panels share 38 examples between Daylight and Walnut. Change the width or choose **Short** to check the fit. Edits and scrolling are shared between the themes. The excerpts are illustrative and playback is simulated.

Keep the panel title in Georgia at 21 in the accent colour. Show only the actions that apply to that kind of entry. Keep the title, entry playback strip where present and whole-script controls fixed. Scroll the settings between them. Use the quieter Dialog Play colours for local playback. Keep the cost or **♪ Free** visible beside the relevant controls.

### Paired fields

**Use labels above paired fields.** The gallery opens with **Paired labels** set to **Above**. **Beside** is retained for comparison only. Keep ordinary labels on the left.

| Panel | Left field | Right field |
|---|---|---|
| [Sound](panels.html#2) · Trim | Start | End |
| [Sound cue](panels.html#3) · Timing | Delay | Pause |
| Sound cue · Timing, second row | Start ramp | End ramp |
| [Dialog](panels.html#13) · Timing | Delay before | Pause after |

Give each field half the available row, with a small gap between them. Put “seconds” in smaller, quieter type beside each label. Reserve room for each reset arrow so the fields stay aligned when one value changes. Keep a disabled partner visible in its usual position. Preserve the pairs at normal text size even at the gallery’s narrowest width of 300.

### Characters, sounds and speech

**[01 · Character](panels.html#1)** keeps the selected voice, sample playback and **Change…** together. Put the voice summary and short serif description below them. Follow with **Speech**, **Mix** and **Try a line**. Let the mood buttons wrap and dim the mood controls for a [cloned voice](panels.html#1-2). Keep the cost beside **Try a line** and its Play button beside the text.

**[02 · Sound](panels.html#2)** identifies the source as a file, a synthesized sound or a sound still to be found. Give the source the full width and put **Browse…**, **Synthesize…** and **Regenerate** below its grip. Enable regeneration for synthesized sounds. Follow Mix with the paired trim fields and **Trim & Level…**. Keep the reminder that trimming leaves the file unchanged.

**[03 · Sound cue](panels.html#3)** keeps **Edit** beside the sound selector. For an [inline sound](panels.html#3-4), show the optional name, resizable recipe and actions including **Move to Sounds**. Group **Play**, **Stop** and **Wait for its end** as one choice with the honey or bronze selection colour. Keep **Under the script**, loop duration, Mix and both Timing pairs in place as the action changes. Dim unavailable settings and allow existing overrides to be cleared. Give [unrecognized settings](panels.html#3-6) an editable field with the rose warning and red left edge.

**[04 · Pronunciation](panels.html#4)** aligns **Word**, **Say it as** and **Language**, with **Match case** below. Keep sample playback and its cost at the top. Explain that the spelling in the script stays the same and affected lines may need new speech.

**[05 · Pause](panels.html#5)** needs just **Length** in seconds. Keep the bookmark action available here, on sound cues and on dialogs. The [bookmark pop-up](panels.html#5-1) opens below the title strip. Fill the ribbon when marked. Show the name, the Enter hint and **Remove bookmark** in red.

### Structure and defaults

**[06 · Heading](panels.html#6)** puts **Chapter** and **Section** together under the title. Explain how the number replaces the # sign. Keep chapter file actions in a vertical list. Show the path and **Bring Back into Script** for a [linked chapter](panels.html#6-2). Enable linking or importing into an empty chapter and offer **Load Chapter** for an unloaded link.

**[07 · Metadata](panels.html#7)** shows the script title, cover when available and a reminder that tags affect export only. Align Author, Narrator, Cover, Year, Genre, Description, Copyright and Publisher. Keep **Browse…** beside the cover path. Let the description wrap and give it a resize grip.

Use the existing [raised grips and effects](#problems-and-grips) below the [sound source](panels.html#2-1), inline recipe and metadata description. Centre the horizontal grip beneath its own box. Dragging resizes that box alone. Double-clicking fits the text with a minimum of two lines. Keep separate heights for file paths, sound recipes, inline recipes and descriptions.

**[08 · Script options](panels.html#8)** shows Volume and Tempo. **[09 · Options of all voices](panels.html#9)** and **[10 · Options of all sounds](panels.html#10)** also show Pitch. Use the same Mix rows and reset arrows throughout. Explain the scope below the fields.

**[11 · Comment](panels.html#11)** explains that comments are silent and stay out of TaskAGI requests. Put **Uncomment** immediately below. **[12 · Settings](panels.html#12)** shows a short selection hint when nothing is selected. Keep whole-script playback available in both.

**[13 · Dialog](panels.html#13)** follows the [Dialog panel design](#the-dialog-panel) with the paired timing fields above. The gallery also shows a [named bookmark](panels.html#13-1) and [missing speech](panels.html#13-2).

## Problems and grips

Keep the problem count conspicuous at the far right of the one-line status bar. Use a contrasting rose block with a red left edge, warning triangle, bold count and fold arrow. The open list spans the window above the status bar. Run a single red bar down its entire left edge, from the top of the heading to the bottom of the list, at any height.

Keep the existing behaviour. The count toggles the list, which slides up from the bottom in about 180 ms. The triangle at the right of the heading folds it. Clicking a problem goes to it. Typing alone never opens the list. A problem blocking generation or export can open it.

Keep the grip centred on the top edge. Fit up to five problems by default and scroll for the rest. Remember the height the user drags it to. Double-clicking restores automatic fitting.

Preserve the existing [grips and their effects](../architecture/gui.md#the-grips) on both vertical dividers and the list. Keep their size, cut corners, raised edges, diagonal grooves, local amber glow on hover and moving bands of light while held. Only the colours need adapting. The browser preview approximates the effects.

## Shared colours and main window measurements

These are the final colours visible in the mock-up, but for three that [step 2](#step-2-the-shared-colors) made darker. Earlier alternatives remain in its style sheet. Use this table when translating the design to Avalonia.

| Use | Daylight | Walnut |
|---|---|---|
| Script background | `#FFFCF6` | `#26211E` |
| Navigation, panel and status | `#F5EFE4` | `#1D1917` |
| Main text | `#302A26` | `#F4E8D9` |
| Secondary text | `#746455` | `#C2AFA0` |
| Speaker, current chapter and overrides | `#974523` | `#FFB47E` |
| Selected background | `#F6E5D5` | `#503729` |
| Sound cues | `#80613F` | `#D4B48E` |
| Audio marks | `#326F7C` | `#95D3C6` |
| Ready bar | `#F5C400` | `#F1C341` |
| Fields and ordinary buttons | `#FFFDF9` | `#322B26` |
| Rules and ordinary borders | `#DFD6C7` | `#493F37` |
| Dialog Play fill / border | `#D6EAE3` / `#9BB8A8` | `#233E37` / `#416E62` |
| Dialog Play text / icon | `#203531` / `#246965` | `#F2FAF7` / `#F2FAF7` |
| Play script fill / border | `#ACD6CC` / `#579889` | `#555D5A` / `#818E89` |
| Play script text and icon | `#123F39` | `#FFFFFF` |
| Problem count fill / text | `#F4D4CB` / `#8B3029` | `#633639` / `#FFDFD9` |
| Count and foldout left edge | `#B04B41` | `#ED8B80` |

The preview uses a 1360 × 800 window with 252 for navigation, 344 for the panel and 7 for each divider. The readiness and Problems bars are 4 wide. The two side panes remain resizable in the app.

At normal size the preview uses Georgia at 16 with 24 line spacing for speech, 15 italic for directions, and 22 for chapter and section headings, where the app has [19 for sections](#decided-before-building). It uses Segoe UI at 15 for cues and field values, 14 for most controls and 13 for secondary labels. Panel rows are 30 high with 26-high controls and a corner radius of 5. These are browser measurements for comparison. Keep the app's text scaling and use native Avalonia styles and resources where possible.

## Editable script and recipe text

[Open the interactive text mock-up](editing.html). The agreed choice is **Proposed · styled**. Type in either theme, select text across a name and a direction, or change the text size. The two panes share edits. **Plain while editing** and **Current app (approx.)** are comparison views only. The 14 examples use excerpts and simulated states. Playback is silent. The browser preview cannot establish Avalonia editing behaviour or performance.

**Keep the fonts, weights, italics and colours in place during editing.** Clicking into a line must leave its words, wrapping and height where they were. Keep ordinary caret and selection behaviour. Styling must preserve every character of the underlying text, including punctuation, spaces and line breaks. Preserve existing heading numbering and recipe folding.

### Script, definitions and sounds

- **[Script](editing.html#1)** uses Georgia at 16 with 24 line spacing for dialog. Set the speaker and colon in bold copper or amber and the bracketed directions in muted Georgia italic at 15. Use Segoe UI at 15 in the sound cue colour for braces and cues. Keep consecutive cues compact. Use Georgia at 26 for the title, 22 for chapters and 19 for sections. Quieten the heading marks.
- **[Definitions](editing.html#2)** use the interface face. Emphasise field and character names through the colon. Keep values easy to read and quieten settings. Preserve the dotted underline and hover explanation for [pronunciations in dialog](editing.html#1-2).
- **[Sounds](editing.html#3)** use the same name treatment and recipe colours. Keep the existing **+** and **−** controls. Editing the name or comment of a folded sound must leave its hidden recipe intact. Keep standalone comments muted and italic and preserve shading within entries.

Use the [shared colours](#shared-colours-and-main-window-measurements) for the selected entry. Distinguish text selected within it with a teal background, `#BDDED8` in Daylight and `#305C56` in Walnut, and legible foreground text across all styles.

**With blank lines hidden, only Script has separators between entries.** With [View › Blank Lines](../help/HELP.md#blank-lines) on, show the blank rows and rules across the other entry lists too. The preview calls this **Show Blanks**. Use a one-pixel rule in the main text colour at 16% opacity in Daylight and 20% in Walnut. End it at the readiness bar. Adjoining ready entries must keep one continuous yellow strip, including at the selected entry. Preserve the existing [readiness meanings](editing.html#1-3).

### Recipe text

The [recipe preview](editing.html#4) shows part of **Synthesize**. Keep the existing window and controls. Use Segoe UI at 16 with 24 line spacing, accent the instrument names, mute settings and punctuation, and leave notes and sound names in the main text colour. Apply the same distinctions to recipes in the Sounds list. Keep the duration or error beside the heading and the existing grip under the box.

Clicking a note still auditions it. **Only [Fill In](editing.html#4-3) frames notes**, with a heavier frame for the next one. Amber shows what is playing. Keep the red tint and underline on the [offending text](editing.html#4-4). Choosing Volume, Pan or another setting still selects the setting for editing and shows its value at the cursor. Leave matching words elsewhere in the recipe unhighlighted.

### Performance requirements for implementation

The visual design is agreed. [The prototype of the script lines](#step-1-the-lines-of-the-script) met these requirements, which also hold for the text in step 5. Read [AGENTS.md](../../AGENTS.md), [conventions](../conventions.md) and [Rows and scrolling](../architecture/gui.md#rows-and-scrolling) before changing code. Prototype **only script line styling first**, measure it and review the result before extending it to recipes or the rest of the redesign.

Rows are created on the window thread without virtualisation. A jump near the end during opening waits for preceding rows. Earlier profiling found most of the cost in creating, styling and attaching controls. Commit `1fc5550` reduced an ordinary row from 38 controls to 15 and the observed freeze from 6.9 seconds to about 2.7.

- **Keep one text box and 15 controls per ordinary row.** Put the styles in its text layout. Keep the lightweight `LineBox` template, including the transparent panel that lets a click to the right of the text place the caret. Use the existing `Border.entry` and `Border.bar` padding, margins and borders for spacing and separators.
- Add no per-row controls, separate `TextBlock`s, `Run`s, panels, spacers or styled copies over the editor. Avoid a rich text editor or the standard text box template. Keep occasional controls in the existing `Later` with class `rare`. Minimise selectors evaluated on every row.
- Try one row with a small subclass replacing the existing `TextPresenter` in `LineBox`. Avalonia 12.2.2 exposes a virtual `CreateTextLayout()` and accepts `ValueSpan<TextRunProperties>` through `TextLayout`’s `textStyleOverrides`. Its internal layout helper, constraint and run cache are private. Prove that the replacement preserves layout and editing. If it fails, stop and report the obstacle before considering another approach.
- Determine text ranges in `api` using the existing entry parser. Cache ranges until the text changes and share typefaces and brushes across rows. A keystroke may restyle only the edited row. Handle malformed and half-typed input without throwing. Leave undecided text plain while a name or bracket is incomplete. Avoid flicker and repeated changes of row height.
- Refresh fonts and colours in existing layouts when the theme or text size changes. Respect the transparent foreground behind an unfocused numbered heading so its underlying text cannot show through.

### Measurement and editing checks

Compare the unchanged build with the line-styling prototype on the same computer. Use identical Release builds with identical `PublishReadyToRun` settings and run each at least twice. Restrict the process to four processors with process affinity. Setting `DOTNET_PROCESSOR_COUNT` alone is insufficient. Use temporary copies of the 532-entry script and its speech. Never use the original working files or call TaskAGI.

| Measure | Earlier four-processor, ReadyToRun reference |
|---|---:|
| Controls in an ordinary row | 15 |
| Window frozen after jumping near the end 0.3 seconds after opening | 2.6–2.8 s |
| Time from opening until all rows exist | 3.8–3.9 s |

Compare the new timings against the freshly measured baseline. The table records previous measurements, not results for this design. **Stop if the control count increases or either time grows by more than about 10%.** Identify and report the cost before proceeding.

Compare both builds in both themes at normal and large text sizes. Include wrapped text, a word wider than the line, a heading, a comment, a cue and a mistaken entry.

- Check clicks in and beside text, double-clicks, dragging, Home, End, Page Up, Page Down, Shift selection, typing, undo, Find and Replace.
- Check selection foreground across styles, underlined input-method composition, alignment, wrapping, line height, letter spacing and caret position and height at font boundaries and wrapped line ends.
- Check that comment shading, pronunciation marks and Find matches stay aligned after edits and changes of theme or size.

Report before-and-after timings, control counts, checks completed and anything unverified. Remove temporary tests and benchmarks. Record any lasting implementation constraints briefly and once in [the GUI architecture notes](../architecture/gui.md).

## Synthesize

[Open the interactive Synthesize mock-up](synthesize.html). Choose Daylight, Walnut or both side by side. The five examples show Music, Drums, Foley, Weather and Simple effects. Drums is a shortcut to Music with the drum machine selected. Try a key or pad, switch between Pan and Tempo, change a value, or drag the grip below the recipe. The preview is silent. Play demonstrates the highlight. Editing, playback and saving are simulated or unavailable.

### Recipe and tools

Keep the sound and default instrument selectors above the recipe. Put the duration beside the Recipe heading. Give the recipe the spare height until the user sizes it with the existing grip. Resizing the recipe must leave the piano the same height.

Follow the [editable recipe design](#recipe-text) for the text and its marks. Use the serif face for the heading and the interface face for the recipe. Reserve note and chord frames for Fill In. Use amber to show what is sounding in the recipe and on the keys or pads.

Group the note tools with small gaps and fine dividers. Keep unavailable actions dimmed in place. Show the current instrument beside its reset arrow, with the instrument families alongside and shortcuts for instruments in the recipe below. Keep **Audition** at the right above the keys or pads.

### Keys, pads and effects

Keep the piano recognisable in both themes. Walnut has warm ivory keys against dark brown sharps and flats. Dim keys outside the instrument's range. Drums use two rows of five pads. Keep that pad size for Foley and Weather even if only a few sounds are present. Simple effects use grouped choices below the recipe, with the words and their dots and dashes visible for Morse code.

### Settings and playback

Keep the settings and their values on one line. Three details show what is happening in the Music example.

- **Pan is selected.** The whole button has a soft honey fill in Daylight or muted bronze in Walnut, a fine border and a heavier label. The earlier copper fill looked too much like a warning.
- **−40 is pending.** Frame the value inside the button. Keep that frame when another setting is selected. When editing Pan, frame the value box and reset arrow together below. The arrow clears the pending change.
- **The chord is lit.** Amber shows the three keys together and stays distinct from the softer setting highlight.

Keep the playback controls centred in a fixed strip at the bottom, with help on the left and **Use This Sound** and **Cancel** on the right. Use the main window's **Play script** colours for **Play** here. Give **Use This Sound** a fine accent outline. Reserve red lettering for **Delete Note**.

| Synthesize colours | Daylight | Walnut |
|---|---|---|
| Selected setting fill | `#F0DFBB` | `#55462E` |
| Selected setting text and reset arrow | `#503E21` | `#FFE6B3` |
| Selected border and pending value frame | `#B99A62` | `#AC8D56` |
| Lit key, pad or recipe note | `#ECC077` | `#ECAE55` |
| White keys / black keys | `#FFFDF7` / `#352E29` | `#D7CBB9` / `#231E1B` |
| Key outlines | `#B8AC99` | `#776B5D` |

The preview uses a 1040 × 776 window, a 19 Georgia heading and a 16 Segoe UI recipe with 24 line spacing. At normal text size the piano or pad area is 154 high, the setting buttons 34 and the bottom strip 58. Keep the app's text scaling, scrolling and [Synthesize behaviour](../help/HELP.md#synthesize-a-sound).

## Tap Rhythm

[Open the interactive Tap Rhythm mock-up](tap-rhythm.html). Both themes start with the same two bars in 4/4 at 120, rounded to eighth notes. Drag a note or its end, edit **Durations**, or choose **Drums** to compare the two kinds of rhythm. **Play Back** shows the beat and playback position. Choose **Do Over** to tap on the keyboard or the line, then press Esc to stop. **Reset example** restores the starting rhythm.

The preview is silent. It demonstrates the visual states and a subset of editing and tapping. For timing, notation, calibration and what goes into the recipe, keep the existing [rhythm design](rhythm.md) and [Tap a rhythm behaviour](../help/HELP.md#tap-a-rhythm).

### Metronome and count-in

Keep time signature, bars, rounding and tapping tempo together at the top. Show the recipe tempo in quieter text beside the reset arrow. Use the honey and bronze selection colours from Synthesize for the chosen metronome speed and strong beats. Frame the beat being heard so the user can follow it without losing sight of which beats are strong.

Reserve two lines for instructions and feedback so the rhythm stays put. Centre the large count-in over the line. While tapping, dim unavailable controls in place and change the recording button to **Stop**.

### Reading and editing the rhythm

Draw the notes on a single line in the main text colour. Keep subdivisions faint, beats clearer and bar lines the strongest. Align each notehead with the start of its duration block. Centre the duration label below the block. Leave a gap for a rest and show its symbol and muted label. Drums show the hits and their spacing without held-note blocks.

Use soft honey blocks in Daylight and bronze in Walnut. Outline the selected block in the main text colour and fill it with the same amber as a lit piano key. During playback, move a fine red line through the grid and highlight the current duration both on the line and in the text below. While a key is held, show the growing red mark.

| Tap Rhythm colours | Daylight | Walnut |
|---|---|---|
| Duration block fill / edge | `#EFD09A` / `#D9AF67` | `#8A6238` / `#B78449` |
| Selected block fill / outline | `#ECC077` / `#302A26` | `#ECAE55` / `#F4E8D9` |
| Unaccented beat | `#EEE4D2` | `#40352D` |
| Live tap and playback position | `#C34836` | `#FF9486` |

Put the bar count beside **Durations**. Keep the playback and recording controls centred in the bottom strip. Match **Play Back** to **Play** in Synthesize and give **Use This Rhythm** the same fine outline as **Use This Sound**.

The preview uses an 860 × 590 window at normal text size. A quarter note spans 72 units. The Durations heading and count-in use Georgia at 19 and 64 respectively. The editable durations use Segoe UI at 16. Keep text scaling and horizontal scrolling for longer rhythms.

## Voices

[Open the interactive Voices mock-up](voices.html). It starts with Amina selected among 173 English voices. Search for `warm` or `British`, try the filters and use the up and down arrows to compare voices. In the side-by-side view both themes share the filters, selection and scroll position.

The preview uses the 373 names and abbreviated descriptions in the [library voice list](../agents/voices/VOICES.md) at the time of the design. Types and tags are illustrative. It contains no personal clones. Sample playback is silent and choosing a voice leaves the script untouched. Keep the app's existing [voice selection and playback behaviour](../help/HELP.md#choose-a-voice).

### Finding a voice

Keep **Type**, **Gender**, **Age**, **Language**, **Search** and **Clear** in one strip. Give Search extra width. Each filter choice shows how many voices would match with the other filters and search still applied. Clear returns to all English voices. Keep the result count above the scrolling list.

Use two lines for a typical entry. Put the name in semibold at the left, followed by gender, age and language in quieter text separated by middle dots. Align the type at the right. Give the description the full width below and let longer descriptions wrap. Omit missing details. Separate rows with fine rules.

Use the main editor's selection background, a 4-wide accent down the left edge and the accent colour for the selected name and type. If a filter hides the selected voice, keep its details visible so the user can still choose it.

### Comparing and choosing

Give the details pane a slightly deeper background than the list in Walnut and a warm ivory tint in Daylight. Set the selected name and description in Georgia. Place the sample controls between them. Use the **Play script** colours for **Play** and **Pause**, with honey or bronze for an active repeat button.

Below a fine rule, line up the labels and values in two columns. Set each tag on a softly rounded background and let the tags wrap. Keep help and status at the left of the bottom strip. Give **Use This Voice** the same fine accent outline as **Use This Sound**, with **Cancel** beside it.

The preview uses a 1000 × 700 window with 60% of the width for the list and 40% for details. At normal size the name in the list is 16, the summary and type 13 and the description 14, all in Segoe UI. The details pane uses Georgia at 28 for the name and 17 for the description. Keep both panes independently scrollable as text grows.

## Trim & Level

[Open the interactive Trim & Level mock-up](trim.html). It includes a stereo copy of [knocking.mp3](../example/sounds/knocking.mp3) from the example script. **Play** lets you hear the part between the handles. Both themes share the trims, zoom, volume and playback position. The preview starts at 135% so the limiter is visible. Try lowering the volume to 95% to see the warning disappear. **OK** only reports the selection. It saves nothing.

### Waveform and handles

Keep the app's existing envelope drawing method. Take the lowest and highest samples across all channels in 800 intervals per second. For each pixel across the view, find the range it covers. Join the upper points from left to right and the lower points on the way back to make one filled shape. Keep a fine line through silence. The [Help screenshot](../help/screenshots/trim.png) has smoother peaks because it uses three synthetic knocks.

Draw the original envelope at the chosen volume in coral, then draw the limited envelope over it in sea glass. The exposed coral shows how much the limiter takes away. Keep the dotted guides at 95% of full scale. Fade the discarded ends with a 75% opaque overlay so the whole recording remains visible.

Give each handle a copper tab with two fine grooves and a point aligned with the cut. Darken it in Daylight and lighten it in Walnut on hover or focus. Keep the moving playback line distinct from both handles.

| Trim & Level colours | Daylight | Walnut |
|---|---|---|
| Waveform | `#357F76` | `#88C8B6` |
| Removed by the limiter | `#D76856` | `#EF9385` |
| Overlay on trimmed ends | `#F3ECDF` | `#201B18` |
| Dotted guides | `#978979` | `#9E8F80` |
| Handles and cut lines | `#99542C` | `#F0B47D` |
| Playback position | `#CB581E` | `#FFBB55` |

### Times, volume and playback

Show the time removed at each end directly below the waveform. Centre the kept and total durations in Georgia at 17. Beside **Volume %**, use a quiet rose warning with the same red left edge as Problems. Emphasise **Too loud** and the highest volume that avoids limiting. Reserve the space so the controls stay put when the warning clears.

Keep help, **Reset** and zoom on the left of the bottom strip, playback in the centre, and **OK** and **Cancel** on the right. Use the **Play script** colours for **Play** and **Pause**, the Synthesize selection colours for repeat and a fine accent outline for **OK**.

The preview uses a 900 × 400 window. Drag either tab or its line, or use the arrow keys to move the focused handle by 0.01 seconds. The wheel zooms at the pointer and Shift with the wheel scrolls. The browser approximates the app's rendering and audio processing. Keep the existing [trimming, playback and limiter behaviour](../help/HELP.md#trim-and-level-a-sound).

## Generate Speech

[Open the interactive Generate Speech mock-up](generate.html). Press **Generate** to watch both themes progress together. Choose **In progress** under **Preview** to pause for comparison, or **Interrupted request** to try **Try Again**. The figures are illustrative. The mock-up makes no requests and spends no TaskAGI minutes.

### Estimate and confirmation

Keep the window 560 wide and let its height follow the contents. Lead with the number of dialogs that need speech in Georgia at 22. Put the character count in quieter text at the right. Below a fine rule, show **Estimated TaskAGI usage** and **Remaining this month** side by side with a thin divider. Use the accent colour for the estimate and ordinary text colour for the balance. Set both numbers in semibold Segoe UI at 19 with smaller, regular-weight units.

If the balance is unavailable, show just the estimate. If the estimate exceeds the balance, call out the balance in red and add a rose warning with a red left edge. Leave **Generate** available in both cases.

Keep help at the left of the bottom strip and **Generate** and **Cancel** at the right. Give **Generate** a fine accent outline. Keep the existing [confirmation and cancellation behaviour](../help/HELP.md#generate-the-whole-script). Ask for confirmation only when speech is missing.

### Warnings, progress and retry

Show script warnings below the estimate on a soft honey background. For blocking errors, replace the estimate with the problems and disable **Generate**. Use the rose background and red left edge from Problems. Set each script excerpt in Georgia italics above its explanation. Let long lists scroll within the window so the buttons stay visible.

During generation, keep the estimate visible and disable **Generate**. Show the current dialog number, total and speaker on the left and the percentage on the right. Below them, use a 7-high sea glass progress bar (`#34786B` in Daylight and `#95D3C6` in Walnut). Advance it by the number of characters completed.

Keep completed speech after cancellation or failure. After an interruption, show the revised estimate for the remaining dialogs, explain what was kept and offer **Try Again** in place of **Generate**. On completion, close the dialog and show the result in the main window's status line.

## Export

[Open the interactive Export mock-up](export.html). Choose **Export Audio** or **Export Chapters** under **Preview**. Both themes share the settings. Change the quality to see the size estimate update, choose **Custom** under **Loudness** or turn on **Subtitles** to see the speaker options. The preview uses the [example script’s cover](../example/art/cover.jpg) and illustrative times, levels and sizes. **Export…** simulates progress and cancellation without writing files.

### Script and audio settings

Use the same layout in both modes. Place the 60 × 60 cover beside the title in Georgia at 22. Below the title, show the duration, chapter count and whether the export makes a single file or separate files. Keep the window compact by lining up the labels on the left and giving the controls and their notes the remaining width. The preview is 494 wide with 20 on each side and 31-high fields.

Keep **Format**, **Channels**, **Quality** and **Loudness** together. Explain the selected format directly below the field. Hide Quality for FLAC and WAV. Show the current mix’s LUFS, RMS and peak together in the audio mark colour below the loudness guidance. For **Custom**, show the level field with its LUFS unit. If the value is outside −30 to −10 or isn’t a number, show the correction in red and disable **Export…**.

### Chapters, subtitles and tags

Separate the checkboxes from the audio settings with a fine rule. For [Export Audio](../help/HELP.md#export-the-audio), keep **Chapter marks** visible but disabled for WAV and explain why. For [Export Chapters](../help/HELP.md#export-a-file-for-each-chapter), omit Chapter marks and remove M4B from the format choices.

Indent the speaker option beneath **Subtitles** when selected. Show **Except for** only when speaker names are on. Below a fine rule, list the tags in muted text and indicate when the chapter folder also includes the cover and a playlist.

### Estimate and actions

Keep the bottom strip visible while the settings scroll. Place help at the left, followed by the estimated size in semibold with the file count and subtitle information beneath it. Update the estimate as the settings change. Give **Export…** the same fine accent outline as **Generate**, with **Cancel** at the right. Keep the app’s existing destination picker and cancellable progress window.

## Dialog gallery

[Open the interactive gallery](dialogs.html). Use the arrows or the numbered index to browse 19 designs. The second menu, where present, shows different states of the same dialog. Both themes share the selection and settings. The gallery simulates actions locally. The key, usage figures, updates and release notes are examples.

Use the [shared colours and type](#shared-colours-and-main-window-measurements). Keep the body on the script background and separate the bottom strip with a fine rule. Leave help at the left and group actions at the right unless noted below. Use a fine accent outline for the main action. Reserve rose and red for trouble and destructive actions. Let long content scroll while the actions stay in reach.

### Welcome and About

Give [01 · Welcome](dialogs.html#1) and [02 · About](dialogs.html#2) the same centred heading. Keep the [existing logo](../../gui/logo.svg) in its original colours at 86 × 86. Flank it with mirrored groups of thin, rounded waveform bars in the accent colour, fading towards the outer edges. Set **script2audio** in Georgia at 39 with just the **2** italic and in the accent colour. Fade the background gently from the script colour to the panel colour. End the heading with a fine rule.

**Welcome** is the splash screen and the invitation to take the tutorial. At 470 wide, put the update status directly below the wordmark. Reserve room for the animated dots so the text stays still. Keep both actions disabled during the [version check](dialogs.html#1-1). Show the result in the same place, including when the check fails.

Pair the 80 × 80 [cover](../example/art/cover.jpg) with *The Keeper of Gull Rock* in Georgia at 20. Explain that the included speech lets the reader listen without a TaskAGI key. Give the Help menu paths quieter text. Separate **Don’t show me this again** with a fine rule. Put **Open the Tutorial** beside **Not Now**.

**About** is narrower at 406. Show the installed version in place of the update status. Centre the description, credit to David A. Penny and **Third-party licenses** link. Show the [experimental features option](dialogs.html#2-1) and restart note below a rule only when available. Centre **OK** in the bottom strip.

### Tutorial, account and updates

**[03 · Tutorial balloon](dialogs.html#3)** points to the part of the script it explains. Use a soft honey or bronze tint with a fine border and a matching pointer. Keep close at the top right, the step count at the bottom left and **Prev** and **Next** at the bottom right. The gallery shows three sample stops.

**[04 · Set TaskAGI Key](dialogs.html#4)** keeps the masked field, validation and storage explanation together. Call out an environment override near the field. Separate the affiliate signup link and setup instructions from the monthly reset day. Show the shorter-month rule under the selector. Disable **Save** for an invalid key.

**[05 · Update](dialogs.html#5)** leads with the available version and shows the installed version underneath. **Only the release notes under What’s new scroll when the list is long.** Keep the heading, versions, installation explanation, progress or error and actions visible. Let short notes take only the space they need. Try the [long notes example](dialogs.html#5-4) in both themes. Keep **Install Now** or **Open Release Page**, **Skip This Version** and **Later** together. During a download, keep **Cancel** available.

**[06 · Release Notes](dialogs.html#6)** gives the full list its own scrolling area. Put the newest release first, mark the installed version in the audio mark colour and use quiet dates and fine rules between releases. Keep the GitHub link and **Close** in the bottom strip. Use the list area for loading, empty and offline messages.

### History, names and files

**[07 · History](dialogs.html#7)** lists the oldest step first. Use the editor selection colour and a narrow accent edge for the current step. Put each flagged checkpoint under its step in the same selectable row. Dim undone steps and set them in italics. Keep **Undo** and **Redo** below the list.

**[08 · Add Checkpoint](dialogs.html#8)** and **[10 · Move to Sounds](dialogs.html#10)** share a short explanation and a full-width name field. Show a duplicate-name warning below the field and disable the main action for a blank or invalid name.

**[09 · Delete Checkpoints](dialogs.html#9)** lets each row toggle independently. Mark selected rows with a tick and the selection colour. Show the count beside help and enable **Delete** only when something is selected. Make clear that the script and its history stay intact.

**[11 · Import from Script File](dialogs.html#11)** aligns the two definitions under the conflicting name. Put the choices below a rule. Offer renaming only where possible and enable the name field when a rename option is chosen. Explain any effect on speech. Show the conflict count in the bottom strip and change **Next** to **Import** on the last one.

**[12 · Save As Directory](dialogs.html#12)** puts the chosen destination beside **Choose Directory…**. Align the editable subdirectory fields and the generated speech selector below. Explain what a blank field means and when to copy speech. Show a destination error beside the choice it affects and disable **Save** until the destination and names are valid.

### Audio files and deletion

**[13 · Multi-Track Export](dialogs.html#13)** pairs the lossless format with a short explanation. Give the temporary volume adjustment its own checkbox and explain how it affects limiting. Put the estimated total size above the track count and duration beside help.

**[14 · Export progress](dialogs.html#14)** uses the same sea glass bar as Generate Speech. Align the export mode and percentage above it, show the estimated time left below and keep **Cancel** visible for all three export modes.

**[15 · Delete Takes](dialogs.html#15)** compares used and unused takes in a table. Right-align the counts, disk space and estimated minutes to generate again. Keep the three speech choices together and the separate synthesized sounds checkbox below a rule. Explain which takes are excluded because of errors. Use red for the all-takes choice and the destructive button.

**[16 · Delete All Takes](dialogs.html#16)** and **[17 · Delete across all scripts](dialogs.html#17)** open with a rose warning and a red left edge. Include the scope, number of takes, disk space and estimated TaskAGI minutes. Explain that the same performances cannot be recreated. Give **Cancel** the default outline and keep the destructive action explicitly labelled.

For the current script, warn that identical dialogs in other scripts lose their speech too and that Undo lasts only until the script closes. For all scripts, make clear that deletion cannot be undone. When available, start with **Keep the takes of the script that is open** checked. Update the totals and warning when it changes. Mention any takes that cannot be identified and any synthesized sounds that will be deleted.

### Messages and search

**[18 · Messages](dialogs.html#18)** uses a short heading, the affected file or explanation and plainly named actions. Keep ordinary questions quiet. Use the red-edged warning for errors and consequences such as discarding recovery data or overwriting another edit.

**[19 · Find and Replace](dialogs.html#19)** shows the editor bar with sample text. Keep the match count and previous, next and close buttons on the search row. Put scope, case and whole-word options together, then the replacement field and both replacement actions. Highlight all matches in the selection tint and outline the current one in the accent colour.

## Decided before building

The design was compared with the app before building it, and the user decided these:

- **The problem count** is the rose block of the mock-up, with the red bar at its left edge, which draws the eye. When the list is open, the same red bar runs down its left margin and ties the two together.
- **Headings in the script** are 22 for chapters and 19 for sections, so that a section looks smaller than a chapter. The mock-ups have 22 for both.
- **The words in the dialogs** were rewritten in nearly all of the mock-ups. Use your judgement for each dialog, and ask the user if in doubt. Never lose an explanation that somebody needs, such as the hint in Export to add a Metadata section.
- **The navigation pane** gets the icons of the mock-up for Metadata, Voices, Sounds, Pronunciations and Script, which tell these five from the chapters.
- **The accent color** is for every value in the panel that has ↺, typed or chosen, and for no other value. So Character, Sound and Take have ordinary text, unlike in the panel gallery.

These were chosen without asking the user, so point them out when they can be seen in the app:

- **The digits in directions** are lining figures (`lnum`). Georgia's usual ones go above and below the line, so `volume=150` and `delay=1.2` are hard to read, and its 1 looks like a small capital I.
- **Three shades in Daylight** are a little darker, as they have a contrast of less than 4.5 to 1 on the selected entry: secondary text `#746455`, sound cues `#80613F` and audio marks `#326F7C`.
- **Text that is selected** has the main text color, whatever its style, as the others have only 3.5 to 4.6 to 1 on the teal.
- **The blue and the red bar,** which the table of colors leaves out, keep their colors. The entry that is playing gets a tint of sea glass in place of green, and a sound that can be heard one of honey.
- **Check boxes and radio buttons** are teal when they are on, as in all the mock-ups.
- **Fields for numbers** keep the arrow that opens their list, which the panel gallery leaves out.
- **The themes** follow Windows, unless the user chooses one in **View > Theme**, where they are Light and Dark. Their names, Daylight and Walnut, are only for this document.
- **The first sizes** of the window and the panes stay as they are.

## Building it

Each step is built in a new session, one at a time, because nearly all of them change the same files. A step is done once the user has tried it in the app, in both themes. Then mark it here, and change whatever in this document turned out differently, in the same commit.

| Step | What | Size | Needs | Done |
|---|---|---|---|---|
| 1 | The lines of the script, styled while they are edited: the prototype, with its [measurements and checks](#performance-requirements-for-implementation). If it is too slow or breaks editing, stop here and decide again | Large | | Yes |
| 2 | The shared colors, type, corners, buttons and fields in both themes, for every window, with the two strengths of Play and the colors of the grips. The marks no longer follow the accent color of Windows | Medium | 1 | Yes |
| 3 | The main window around the script: navigation, the bars and the ribbon, the separators, the problems, and Find and Replace | Medium | 2 | Yes |
| 4 | The panels: compact rows, the pairs, the values that are set, and each kind of entry | Large | 2 | Yes |
| 5 | The styled text of the lists above the script, and of recipes there, in the panel and in Synthesize | Medium | 1, 2 | Yes |
| 6 | The rest of Synthesize, and Tap Rhythm | Medium | 2, 5 | Yes |
| 7 | Voices, and Trim & Level | Medium | 2 | Yes |
| 8 | Generate Speech, Export, Multi-Track Export and their progress | Medium | 2 | Yes |
| 9 | The other dialogs, with Welcome, About and the tutorial's balloon | Medium | 2 | Yes |
| 10 | The screenshots and the text of the help, and a last look at everything with small windows and large text | Small | All | Yes |

What to look out for:

- **Nothing drawn over the text may shift:** the shades of comments, the marks of pronunciations, the lights of notes and the matches of Find all ask the `TextPresenter` where the text is.
- **From step 2 on,** the windows that aren't done yet have the new colors in their old layout, so each step can be released.
- **Read-only:** whatever is new and changes something needs the class `changes`, as in [the GUI architecture notes](../architecture/gui.md#the-examples-and-the-tutorial).
- **Foley Experimental** stays out of the pictures and the help.

### Step 1, the lines of the script

A subclass of `TextPresenter` works, and keeps layout and editing as they were. In five runs of each build, the freeze was 2.58 s before and 2.59 s after, and all rows were there after 3.74 s and 3.76 s, with 15 controls in an ordinary row. These things were settled while building it:

- **Cues** have a padding of 4 above and below, as in the mock-up. Headings and comments kept the app's 10 until step 3.
- **References to headings,** such as `[##title]`, look like directions, as in the mock-up.
- **The names in the lists above the script** wait for step 5, although their rows use the new control already.
- **A theme can be chosen** in the View menu, which the user asked for on seeing this.

### Step 2, the shared colors

All the colors are in `GuiApp.axaml`, with the rules for them in [the GUI architecture notes](../architecture/gui.md#colors). These things were settled while building it:

- **Three colors of the light theme are a little darker** than in the mock-ups, so that secondary text, cues and audio marks have a contrast of 4.5 on every background of an entry.
- **States:** what is under the mouse has the tint of the selected entry, and what is pressed a stronger one. Rows of lists have a faint neutral shade instead. What is disabled has only an outline and dim text. The keyboard focus is teal.
- **Playing** has a sea glass tint and **sounding** a honey one. The play arrow covers the place of the note, and neither touches the ribbon.
- **The main button of a dialog** has only the accent outline, and ordinary lettering, where the mock-ups color that too.
- **Teal** is also for loudness figures, links, progress, check boxes and selected text. The mark of the limiter stays amber.
- **The bar of the line that you are in,** in the lists above the script, is a quiet brown, as copper looked like the red of a mistake.
- **The text of fields** stays at 16 until step 4, and the problem count kept its red until step 3.

### Step 3, the main window around the script

These things were settled while building it:

- **The yellow bar** had a gap at every heading and comment, as those are silent. Now they have it if what is on both sides does, and so do the blank lines while they are shown.
- **The icons in the navigation pane** are in the secondary color, and stay so on the current line. What is current has the accent color and the bar at its left, whether it is a chapter or another line, but isn't bold, as its name would then be cut off sooner.
- **The chapters** keep the app's indent, where the mock-up has them level with the title.
- **Find and Replace** has the search and the options on one line where there is room, and on two in a narrow window, as in the mock-up.
- **All the matches** on screen are marked, where the app only had the current one. Their tint is paler than that of selected text, as cues and directions couldn't be read well on that.
- **Headings** have more room above them, 16 and not 10, as in the mock-up. Comments keep the app's spacing, which the user chose from pictures of both.
- **The text in empty fields** is italic in every window, and dimmer too if it only says what to type or choose, such as **Replace with**. Later steps have to do the same for new fields, as in [the GUI architecture notes](../architecture/gui.md#colors).

### Step 4, the panels

These things were settled while building it:

- **Values that are set** have the accent color, but aren't bold, and ↺ has that color too.
- **Language and Effect** are at most as wide as the fields for numbers can get, so that their longest values fit, and **Vocal sound** is as wide as its text, where the mock-up has them reach the right edge.
- **The pairs** go under each other in a panel narrower than 300, as it can be as narrow as 200. Room for ↺ is always kept, where the mock-up makes some fields shorter once they are set.
- **The three actions of a cue** go under their label in a panel of 300, and get a little smaller in one of 200, where the app cut them off.
- **The boxes for long text** keep the heights that they had, which are more than in the mock-up.
- **The sample of a voice** stays right after its name, where the mock-up has it at the right.
- **The metadata** has the same height at the top with and without a cover, so that nothing under it moves. The picture is read in the background, and left out if it is missing or broken.
- **A cloned voice** has a line that says that it reads moods aloud, in place of a description.
- **The lists in an example** are dimmed less, as the accent color couldn't be read well on them.
- **Tab** goes to a field before the button beside it.

### Step 5, the text of the lists and of recipes

`LineText` shows all of these too, so a row still has 15 controls, and a long script opens as fast as before. These things were settled while building it:

- **The lists above the script** have text of 15 with a line height of 22, as in the mock-up. They keep the app's padding of 4, where the mock-up has 6.
- **Settings** are muted from the first semicolon on, with the semicolon, and so are the brackets of moods and options once they are closed. The value of a field of the metadata is never muted, as it has no settings.
- **What a recipe starts with** has the accent color whether it is an instrument or another sound, such as `static`, `morse` or `tbd`, and so has `i=trumpet` as a whole. A name that isn't known yet is plain, but the notes after it keep their look.
- **Cues with a recipe of their own** keep the one color of cues, as in the mock-up, so that they stay behind the story. Their recipe has its colors in the panel.
- **Comments inside an entry** are muted in the text itself, upright and in the font of the entry, in place of a shade over it, which was a pale box while the entry was selected.
- **The amber of a note that is played** is a little fainter, with the letters drawn on top of it, as they had a contrast of only 3.1 to 3.8. The red tint of a mistake is about half as strong, with the same underline, as muted settings couldn't be read through it.
- **The source of a sound in the panel** keeps its size and line height.

### Step 6, Synthesize and Tap Rhythm

The top and the strip with the buttons are the classes `header` and `footer`, and the headings `caption`, for the dialogs of the later steps too. These things were settled while building it:

- **The piano** keeps the shape of real keys over the whole width, so it is 179 high in a window of the first size, where the mock-up has 154. The recipe is about a line shorter for it than it was.
- **The pads of foley and weather** are as large as those of the drums, which takes height from the recipe.
- **Tie and Glide** stay hidden for foley and weather, where the mock-up dims them, and the chosen instrument isn't marked among those of the recipe, as their color only means that they play.
- **The simple effects** keep their descriptions, which the mock-up leaves out.
- **While a rhythm is played,** only what is heard is amber, and the selected note keeps its outline. A drum that is selected has a copper frame, as amber was too faint in Daylight.
- **Strong beats** stay honey while a rhythm is tapped. The beats go on in a second row if there are too many, as with 12/8 in double time, where the app cut them off.
- **Stop** has ordinary lettering, where the mock-up has red, and check boxes stay teal.
- **The smallest window of Tap Rhythm** is 560 high and not 520, so that the notes fit.
- **The red line** is hard to see in Walnut where it crosses the block that is lit, as the two colors are nearly as light.

### Step 7, Voices and Trim & Level

The list of voices makes only the rows that can be seen, as before, and is as quick. These things were settled while building it:

- **The filters** had the numbers already. Language is a little wider than the others, so that its number fits in the smallest window.
- **Without results,** the list is empty under **0 of 376 voices**, where the mock-up has a sentence too.
- **The messages at the bottom of Voices** have room for three lines. A longer one is cut off, and its tooltip has all of it.
- **Tab** goes past the tags, as there can be many. In Trim & Level it goes from the handles to the volume and then to the buttons.
- **The handles** keep their size of 13 by 20, where the mock-up has 14 by 22, and the one that is used is on top of the other.
- **The times that are kept** have lining figures, as the directions in the script do.
- **The red edge of the warning** is 4 wide, like that of the problems, where the mock-up has 3. Its room is kept for the longest text at any width.

### Step 8, Generate Speech and the exports

What these dialogs share, such as the rose and honey boxes and the progress bar, has classes in `GuiApp.axaml`, listed in [the GUI architecture notes](../architecture/gui.md#the-size-and-place-of-windows). These things were settled while building it:

- **The remaining minutes** are updated after an interruption, as in the mock-up, which the user asked for. While speech is generated they stay as they were, to go with the estimate.
- **After an interruption,** the window says what went wrong, at which dialog, and how many dialogs were generated and kept. If there were none, it says nothing about that.
- **Enter** counts once until it is let go. Held down after a failure, it used to try again with every repeat of the key.
- **The height of Generate Speech** changes when the progress takes the place of the warnings, as in the mock-up.
- **The notes under Format and Loudness** have one line, so that a choice moves nothing. Only FLAC and WAV do, as they hide Quality and have two lines.
- **The words** are mostly those of the app, such as in Multi-Track Export, where the mock-ups leave things out. The hint to add a Metadata section stays.
- **The levels** have an ordinary `-`, as it is typed, where the mock-up has a minus sign.
- **Without a cover,** or with one that can't be read, the title starts at the left edge, and the height stays the same.

### Step 9, the other dialogs

The classes that these dialogs use are in [the GUI architecture notes](../architecture/gui.md#the-size-and-place-of-windows) too. These things were settled while building it:

- **Two things in the mock-ups would be new,** so they weren't built: a link in Welcome from "Version … is available" to the update, and how long the download of an update still takes.
- **The words** are mostly those of the app, as the mock-ups leave things out. Messages got a heading, and what would be lost is in the rose box.
- **Red buttons** are only those that lose something, such as **Don't Save**, **Discard** and **Replace**.
- **What went wrong** is in ordinary letters in the rose box, because it is often a long sentence from Windows. Only warnings are bold.
- **Room for a mistake** is kept while there is none, so that the buttons don't move. The mock-ups grow instead. Only Save As Directory still gets higher for a name that can't be used, as before.
- **Update** gives the notes a height of at least 116, even if they are shorter, as the progress or an error takes its room from them.
- **The release that you have** is marked with "You have this one", as before, not "Installed".
- **The balloon** has no title, and keeps the ◀ and ▶ of its buttons.
- **Delete All Takes** for one script also says which synthesized sounds are deleted with them, if that was chosen.
- **The cover in Welcome** is read in the background, so that the window opens without waiting for it. It opens about 20 ms later than before.
- **The History window** opens at 446 × 520.

### Step 10, the last look

Every window was looked at in both themes, also small and with large text, and all the screenshots of the help were taken again in the light theme. These things changed on the way, some of them because the user asked for more while trying the app:

- **The red line of Tap Rhythm** has edges in the color of what is behind it, so that it can be seen on the block that is lit, also in Walnut.
- **Check boxes and radio buttons** have a frame around their text too when they have the keyboard focus.
- **The part of the script that a balloon is about** has a frame.
- **The tooltips of the buttons that play the script** open above all of them, as they could cover the ones beside their own. **Help > Show Tooltips** turns off all but those that the user can't do without, as in [the GUI architecture notes](../architecture/gui.md#tooltips).
- **Generate Speech** stays open if there is nothing to generate, and says so.
- **Set TaskAGI Key** has no day for the reset any more, as the minutes always reset at the start of a month in UTC.
- **Save As Directory** takes any name for the folder of the speech.
- **Calibrate** in Tap Rhythm is a mode with a honey frame, as in [the rhythm design](rhythm.md).
- **The two things that step 9 left out,** a link in Welcome to the update and how long its download still takes, are still left out.

## Still to review

These couldn't be checked without a person and real devices:

- the lines of the script with a real input method
- a screen with display scaling
- fonts that are used in place of ones that are missing
- a real failure of TaskAGI while speech is generated
