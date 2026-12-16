# AGENTS.md

script2audio turns a script, a plain text file with the extension `.s2a`, into audio with the TaskAGI text-to-speech API. It is a command line app in C# (.NET 10), and will have a GUI later.

## Use the real TaskAGI API as little as possible

**Every real request can use up the account's quota. Test with `dotnet test`, which never touches the network, and call the real API only to learn something that `tests/FakeTaskAgi.cs` can't show.**

When a real call is needed:

- Test one thing, with the smallest script that shows it: one character and one dialog of a word or two, unless the thing being tested needs more. Don't use `docs/simple_script.s2a` or `docs/example_script.s2a` for this.
- Run it once. Keep the audio and examine that, rather than generating it again.
- Write the script and its audio in a temporary folder, not in the repository.

The smallest script makes one speech request:

```text
T

Voices

A: Amina

Script

A: Hi.
```

## Documents

Read what the task needs, when it needs it:

- [docs/conventions.md](docs/conventions.md): how code is written (C# style, class and method comments, files, formatters). Read it before you write or change any code.
- [docs/SCRIPT_FORMAT.md](docs/SCRIPT_FORMAT.md): the script file format, and the mistakes to report. It describes the whole format; the comment at the top of `api/ScriptParser.cs` says what isn't supported yet.
- [docs/TASKAGI_API.md](docs/TASKAGI_API.md): how the TaskAGI API behaves. Read it before you change `api/TaskAgiClient.cs`.

## Rules

- All the logic goes in `api`, which targets plain `net10.0` and has no console or window code, so that the GUI can use it too. `cli` only handles arguments, files and messages.
- A part of the script format that isn't supported yet is reported as an error with its line number, never ignored.
- After a change, run `dotnet test`. The tests replace only the network, with `tests/FakeTaskAgi.cs`, so they need no key.
- The TaskAGI key is in `env.dev` in the top folder, which Git ignores, or in the `HYPERVOICE_KEY` environment variable, which wins if both are set. Don't print the key or put it in any other file.
