# Long stories

How to turn a story with chapters into a script, for an AI agent. Read this only if the story is too long to write in one go, after [STORY_TO_SCRIPT.md](STORY_TO_SCRIPT.md).

Work on one chapter at a time, so that you never need the whole story and the whole script at once:

1. Read the story through once, or a chapter at a time if it is too long for that, and keep a short list of the characters: their names, who they are, and how they speak.
2. Write the script's file first, with every character in `Voices`, and a link for each chapter.
3. Write each chapter in a file of its own, check it, and correct it before you start the next.
4. When you meet a new character, add them to `Voices` in the script. Keep the voices that you have chosen.

If you can't write files, use one script, and give the user a chapter at a time, with the same characters and voices in each.

## Chapters in files of their own

This is `book.s2a`. Each link is `##` and the path of the chapter's file in square brackets, on a line of its own:

```text
The Visitor

Voices

Narrator: Amina

Script

## [chapters/01-storm.s2b]

## [chapters/02-morning.s2b]
```

And this is `chapters/01-storm.s2b`. Line 1 is the title of the chapter, and line 2 is the path back to the script:

```text
## Chapter #: The Storm
[../book.s2a]

Narrator: [##title].

Narrator: It was a little after midnight.
```

- **A chapter's file has only what goes under `Script`,** without that heading. `Metadata`, `Voices`, `Sounds` and `Pronunciations` stay in `book.s2a`.
- **Paths of chapters** are relative to the file that they are in. Paths of sounds are always relative to the script.
- **A file has one chapter.** It can have sections, with `###`, but no other `##` and no links.
- **After a link, only another chapter can come.** Before the first one, there can be an opening, such as the title.

To check the whole script from any of its chapters, which says which file each mistake is in and uses none of the account's minutes:

```text
script2audio --check chapters/01-storm.s2b
```

[Chapters in files of their own](../SCRIPT_FORMAT.md#chapters-in-files-of-their-own) has every rule.

---

End of LONG_STORIES.md
