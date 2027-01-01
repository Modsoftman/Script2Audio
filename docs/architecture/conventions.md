# Conventions

How code is written in script2audio. They are adapted from minihax's. The project's own rules, such as which code goes in which project, are in [AGENTS.md](../../AGENTS.md), and those for each area in [the other pages here](overview.md). Follow all of them for every change.

## Principles

- Keep it small and readable. Clarity matters more than features. Don't add abstractions or extra files unless the change needs them.
- Comments explain why, in plain sentences. Never write one that only repeats what the code or its names already say.
- When behavior changes, update the tests and the documents that describe it. Add a permanent test only if it meets the bar in [AGENTS.md](../../AGENTS.md).
- A test should fail for a mistake that someone could make. Don't repeat a constant or a message from the code, or add a row that takes the same branch as another.
- A test must pass however slow or busy the computer is. Wait for what should happen, with `WaitFor` or `WaitForTimer` in the GUI's tests, which fail if it never does, and not for a length of time. Never check that something in the background hasn't finished yet, unless the test itself holds it up, nor how fast something is.

## C#

- `ImplicitUsings` and `Nullable` are disabled on purpose. Write explicit `using` lines and don't add nullable annotations.
- Types go in the global namespace, with no `namespace` line. In a small app that is not a library others build on, a namespace would only be one more thing between the reader and the code. `.editorconfig` turns off the warning (CA1050) about it.
- Every source file starts with an SPDX license line, `// SPDX-License-Identifier: LicenseRef-MIT-modified`, which stands for the terms in `LICENSE`. A short comment under it says what the file is for.
- Indent with 4 spaces.
- An opening brace goes on the same line as what it opens, whether a type, a method, a statement or an initializer, as in `void Clear() {`. `else`, `catch` and `finally` follow the closing brace: `} else {`.
- Write `if(`, `for(`, `foreach(`, `while(`, `using(` and `catch(` with no space before the parenthesis.
- When the body of an `if`, `for`, `foreach` or `while` is a single statement and the whole thing fits on one line (100 characters), write it on that line without braces, as in `if(x) return;` or `while(i < n) i++;`. A body on a line of its own takes braces, and so does an `if` with an `else`, and its `else`.
- A base class or interface follows the type's name with no space before the colon, as in `class Cache: IDisposable {`, and so does a constructor's call to `base(…)` or `this(…)`, as in `Reader(): this(path) {`.
- Line up like things in columns when there are several of them together: the types and names of a parameter list that runs over several lines, and the `=` of an initializer's keys.
- `case` labels line up with their `switch`.
- Test for null with `is null` and `is not null`, not `== null` and `!= null`. They read as words, and they always mean a null test, since a type cannot change what they do.

## Class and method comments

In `api`, a class or a method has a comment of this shape above it, unless its name, its parameters and what it returns already say everything that the comment would. Then it has none. Elsewhere such a comment is welcome but not required.

```csharp
    (two blank lines)
    // LOAD SETTINGS
    // A missing file is not an error: it gives the defaults, so a first run needs no setup. Throws
    // if the file is there but cannot be read or parsed.
    //
    Settings LoadSettings(string path, out bool found) {
```

- Two blank lines go before the comment, except when it comes right after a class's opening brace. A method without one has a single blank line before it.
- The comment starts with the class's or method's name in capitals, its words separated by spaces, on a line of its own, as in `// LOAD SETTINGS`.
- It ends with an empty `//` line of its own, which leads into the definition.
- It says what the class or method does and, where it is not obvious, why. It leaves out whatever is obvious from the names.

For a method, also:

- It mentions a parameter only if its name and type leave something out that a caller has to know, such as its unit, whether it can be null, or what it is relative to. It then has its name in double quotes, as in "path".
- It says what the method returns, unless that is obvious.
- If the method can throw, it says so, and in what general conditions: not which exception, nor its message. That is never obvious from the names, so a method that throws on purpose keeps its comment.

## Files

- Lines in source files are at most 100 characters. `.vscode/settings.json` shows a guide there in VS Code.
- Markdown files are the exception: write each paragraph and each list item on one line, and let the editor or viewer wrap it, so it reflows when the window is resized. Code blocks, tables and diagrams keep their own lines.
- Lines end with LF, in the repository and on disk; `.gitattributes` makes Git keep them so. Files end with a newline and have no trailing spaces.
- Files are committed as mode 644, and build output (`bin/`, `obj/`) is not committed.

## Formatters

`.editorconfig` holds the C# and file rules above, so VS Code's formatter and `dotnet format whitespace` follow them. Two things have to be kept by hand, because the formatter undoes them: it collapses the columns in parameter lists and `switch` expressions, and it puts back the space in `): base(` and `): this(`. So use `dotnet format whitespace --verify-no-changes` to list what it would change, and fix only the rest. If you let it change files, put those two things back afterwards.
