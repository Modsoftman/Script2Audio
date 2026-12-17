// SPDX-License-Identifier: MIT
//
// Reads the script format that docs/SCRIPT_FORMAT.md describes. These parts of it aren't
// supported yet, and are reported as errors rather than ignored:
//
// - the Sounds section, and sound cues such as {knock}
// - the delay and pause in a dialog's directions, such as [pause=1]

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;


// SCRIPT PARSER
// Turns the bytes of a script file into a Script, and finds the mistakes that can be found
// without asking TaskAGI anything.
//
public static class ScriptParser {
    // What a script file's name must end in, in upper or lower case. Parse only sees the file's
    // contents, so the front ends check the name.
    public const string FileExtension = ".s2a";

    const int MaxRequestCharacters = 2000;

    static readonly string[] Headings = ["Voices", "Sounds", "Script"];

    public static readonly string[] Languages = [
        "en", "fr", "de", "es", "it", "pt", "ja", "zh", "ko",
    ];

    // The tags that change how a whole line is spoken, rather than adding a sound to it.
    public static readonly string[] LastingTags = [
        "happy", "sad", "angry", "fearful", "disgusted", "surprised", "whispering", "awe",
    ];

    // The moods that work for every library voice.
    public static readonly string[] Tags = [
        .. LastingTags, "laugh", "sigh", "yawn", "cough", "breathe",
    ];

    // A comma where a semicolon was probably meant, as in "Amina, speed=0.9".
    static readonly Regex CommaBeforeSetting =
        new Regex(@",\s*(speed|volume|language|delay|pause)\s*=", RegexOptions.IgnoreCase);


    // PARSE
    // Reads a script from "file", the bytes of the whole file. Returns the script and every
    // problem found, in line order. Mistakes in the file never throw.
    //
    public static CheckResult Parse(byte[] file) {
        var problems = new List<Problem>();
        List<string> lines = DecodeLines(file, problems);
        Script script = lines is null ? null : ParseLines(lines, problems);

        if(problems.Any(p => p.Severity == Severity.Error)) script = null;
        return new CheckResult(script, problems.OrderBy(p => p.Line).ToList());
    }


    // DECODE LINES
    // Splits "file" into lines, without the spaces at their ends. Each line is decoded
    // separately, so that invalid UTF-8 can be reported with its line number. Returns null if
    // there is any, after adding the error to "problems".
    //
    internal static List<string> DecodeLines(byte[] file, List<Problem> problems) {
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false,
                                    throwOnInvalidBytes: true);
        ReadOnlySpan<byte> bytes = file;
        ReadOnlySpan<byte> byteOrderMark = Encoding.UTF8.Preamble;
        if(bytes.StartsWith(byteOrderMark)) bytes = bytes[byteOrderMark.Length..];

        var lines = new List<string>();
        foreach(Range range in bytes.Split((byte)'\n')) {
            try {
                lines.Add(utf8.GetString(bytes[range]).Trim());
            } catch(DecoderFallbackException) {
                problems.Add(Error(lines.Count + 1,
                    "This isn't valid UTF-8. Save the file with UTF-8 encoding."));
                return null;
            }
        }
        return lines;
    }


    // PARSE LINES
    // Finds the sections in "lines", the whole file, and reads each one, adding any mistakes
    // to "problems". Returns the script, or null if a section is missing or out of place. A
    // script can be returned even if there are errors, and shouldn't be used then.
    //
    static Script ParseLines(List<string> lines, List<Problem> problems) {
        if(lines[0] == "") problems.Add(Error(1, "The title is missing. It must be on line 1."));

        // These are indexes into lines, so line numbers are one higher.
        int voices = lines.FindIndex(1, line => line != "");
        if(voices < 0 || !IsHeading(lines[voices], "Voices")) {
            problems.Add(DescribeMissingVoices(lines, voices));
            return null;
        }
        int script = lines.FindIndex(voices + 1, line => IsHeading(line, "Script"));
        int voicesEnd = lines.FindIndex(voices + 1, line => IsHeading(line, "Sounds") ||
                                                            IsHeading(line, "Script"));
        if(voicesEnd < 0) voicesEnd = lines.Count;

        Dictionary<string, Character> characters =
            ParseVoices(lines, voices + 1, voicesEnd, problems);
        if(voicesEnd < lines.Count && IsHeading(lines[voicesEnd], "Sounds")) {
            problems.Add(Error(voicesEnd + 1, "The Sounds section isn't supported yet."));
        }
        if(script < 0) {
            problems.Add(Error(lines.Count, "The Script section is missing."));
            return null;
        }

        List<Dialog> dialogs = ParseDialogs(lines, script + 1, characters, problems);
        if(dialogs.Count == 0 && problems.All(p => p.Severity != Severity.Error)) {
            problems.Add(Error(script + 1, "The Script section has no dialog."));
        }
        return new Script(lines[0], characters.Values.OrderBy(c => c.Line).ToList(), dialogs);
    }


    // DESCRIBE MISSING VOICES
    // Works out why the Voices section isn't straight after the title. "lines" is the whole
    // file, and "firstContent" is the index of the first line after the title that isn't
    // blank, or negative if there is none. Returns the error that best explains it.
    //
    static Problem DescribeMissingVoices(List<string> lines, int firstContent) {
        if(IsHeading(lines[0], "Voices")) {
            return Error(1, "The title is missing. It must be on line 1, before the Voices " +
                            "section.");
        }

        int voices = lines.FindIndex(1, line => IsHeading(line, "Voices"));
        if(voices < 0) {
            return Error(firstContent < 0 ? lines.Count : firstContent + 1,
                "The Voices section is missing. It must come straight after the title.");
        }
        if(lines.Take(voices).Skip(1).Any(IsAnyHeading)) {
            return Error(voices + 1,
                "The sections are out of order. They must be Voices, then Script.");
        }
        return Error(firstContent + 1,
            "Only blank lines can come between the title and the Voices section.");
    }


    // PARSE VOICES
    // Reads the Voices section: the part of "lines" from index "start" up to, but not
    // including, "end". Adds any mistakes to "problems". Returns the characters by name, in
    // upper or lower case.
    //
    static Dictionary<string, Character> ParseVoices(List<string>  lines,
                                                     int           start,
                                                     int           end,
                                                     List<Problem> problems) {
        var characters = new Dictionary<string, Character>(StringComparer.OrdinalIgnoreCase);
        for(int i = start; i < end; i++) {
            if(lines[i] == "") continue;

            (string name, string voice) = SplitAtColon(lines[i]);
            if(voice is null || name == "") {
                problems.Add(Error(i + 1, "Expected 'Name: voice'."));
                continue;
            }

            if(name.IndexOfAny(['[', ']', '{', '}']) >= 0) {
                problems.Add(Error(i + 1,
                    "A character's name can't contain square brackets or braces."));
            }

            // Keep the character even if its line has errors, so that its dialogs aren't
            // reported as well.
            if(!characters.TryAdd(name, ParseCharacter(name, voice, i + 1, problems))) {
                problems.Add(Error(i + 1,
                    $"'{name}' is already listed on line {characters[name].Line}."));
            }
        }
        return characters;
    }


    // PARSE CHARACTER
    // Reads "entry", the part of a line in the Voices section after the colon: a voice, then
    // options in any order, then a default mood in square brackets. "name" is the character's
    // name, and "line" the line's number. Adds any mistakes to "problems". Returns the
    // character, which is only good for its name if there were any.
    //
    static Character ParseCharacter(string        name,
                                    string        entry,
                                    int           line,
                                    List<Problem> problems) {
        int bracket = entry.IndexOf('[');
        string[] parts = (bracket < 0 ? entry : entry[..bracket])
            .Split(';', StringSplitOptions.TrimEntries);
        var character = new Character(name, parts[0], line);
        int errorsBefore = problems.Count;

        if(parts[0] == "") problems.Add(Error(line, $"'{name}' has no voice."));
        if(CommaBeforeSetting.IsMatch(entry)) {
            problems.Add(Error(line, "Use a semicolon, not a comma, before each setting."));
            return character;
        }

        var seen = new HashSet<string>();
        foreach(string part in parts.Skip(1)) {
            string[] setting = part.Split('=', 2, StringSplitOptions.TrimEntries);
            string key = setting[0].ToLowerInvariant();
            string value = setting.Length == 2 ? setting[1] : null;
            if(!seen.Add(key)) {
                problems.Add(Error(line, $"'{key}' is given more than once."));
                continue;
            }

            if(key == "directable" && value is null) {
                character = character with { Directable = true };
            } else if(key == "speed" && value is not null) {
                character = character with {
                    Speed = ParseNumber(key, value, 0.5, 1.5, line, problems),
                };
            } else if(key == "volume" && value is not null) {
                character = character with {
                    Volume = ParseNumber(key, value, 0, 200, line, problems),
                };
            } else if(key == "language" && value is not null) {
                character = character with { Language = value.ToLowerInvariant() };
                if(!Languages.Contains(character.Language)) {
                    problems.Add(Error(line, $"The language must be one of " +
                                             $"{string.Join(", ", Languages)}, not '{value}'."));
                }
            } else if(part == "") {
                problems.Add(Error(line, "There is a semicolon with no option after it."));
            } else {
                problems.Add(Error(line,
                    $"'{part}' isn't a voice option. They are directable, speed=number, " +
                    "volume=number and language=code."));
            }
        }

        // A misspelled "directable" would make a good mood look wrong, so fix options first.
        if(bracket < 0 || problems.Count > errorsBefore) return character;
        return character with {
            Mood = ParseDefaultMood(entry[bracket..], character.Directable, line, problems),
        };
    }


    // PARSE NUMBER
    // Reads "value", the number given for the setting "key" on line number "line". Returns it,
    // after adding an error to "problems" if it isn't a number from "min" to "max".
    //
    static double ParseNumber(string        key,
                              string        value,
                              double        min,
                              double        max,
                              int           line,
                              List<Problem> problems) {
        if(!double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture,
                            out double number) || number < min || number > max) {
            problems.Add(Error(line, string.Create(CultureInfo.InvariantCulture,
                $"The {key} must be a number from {min} to {max}, not '{value}'.")));
        }
        return number;
    }


    // PARSE DEFAULT MOOD
    // Reads "text", the end of a line in the Voices section from its first square bracket.
    // "directable" is whether the character can have moods other than the tags, and "line" is
    // the line's number. Returns the mood without its brackets, or null after adding an error
    // to "problems".
    //
    static string ParseDefaultMood(string        text,
                                   bool          directable,
                                   int           line,
                                   List<Problem> problems) {
        int close = text.IndexOf(']');
        if(close < 0) {
            problems.Add(Error(line, "The square bracket isn't closed."));
            return null;
        }
        if(close < text.Length - 1) {
            problems.Add(Error(line, "The default mood must come last on the line."));
            return null;
        }

        string mood = text[1..close].Trim();
        if(mood == "") {
            problems.Add(Error(line, "The square brackets have no mood in them."));
        } else if(mood.Contains(';')) {
            problems.Add(Error(line, "Only a mood can go in the square brackets here. Put " +
                                     "other options before them."));
        } else {
            return ParseMood(mood, directable, line, problems);
        }
        return null;
    }


    // PARSE MOOD
    // Checks "mood", from line number "line". "directable" is whether the character can have
    // moods other than the tags. Returns the mood, with a tag in lower case, or null after
    // adding an error to "problems".
    //
    static string ParseMood(string mood, bool directable, int line, List<Problem> problems) {
        string tag = mood.ToLowerInvariant();
        if(mood.IndexOfAny(['[', '{', '}']) >= 0) {
            problems.Add(Error(line, "A mood can't contain brackets or braces."));
        } else if(Tags.Contains(tag)) {
            return tag;
        } else if(!directable) {
            problems.Add(Error(line,
                $"'{mood}' isn't one of the moods every voice has: {string.Join(", ", Tags)}. " +
                "To use your own words, add '; directable' after a directable voice."));
        } else {
            return mood;
        }
        return null;
    }


    // PARSE DIALOGS
    // Reads the Script section: "lines" from index "start" to the end of the file.
    // "characters" are those the Voices section lists. Adds any mistakes to "problems", and a
    // warning for each character who never speaks. Returns the dialogs, in order.
    //
    static List<Dialog> ParseDialogs(List<string>                  lines,
                                     int                           start,
                                     Dictionary<string, Character> characters,
                                     List<Problem>                 problems) {
        var dialogs = new List<Dialog>();
        var used = new HashSet<Character>();
        for(int i = start; i < lines.Count; i++) {
            if(lines[i] == "") continue;

            // A block goes on to the next blank line. Afterwards i is its last line.
            int first = i;
            while(i + 1 < lines.Count && lines[i + 1] != "") i++;
            List<string> block = lines.GetRange(first, i - first + 1);
            for(int j = 0; j < block.Count; j++) {
                CheckDialogLine(block[j], first + j + 1, j == 0, block.Count == 1, characters,
                                problems);
            }

            (string name, string text) = SplitAtColon(block[0]);
            if(text is null || !characters.TryGetValue(name, out Character character)) continue;

            used.Add(character);
            block[0] = text;
            string directions = TakeDirections(block, first + 1, problems);
            string words = string.Join(' ', block.Where(line => line != ""));
            var dialog = new Dialog(character, words, first + 1);
            if(directions is not null) dialog = ParseDirections(directions, dialog, problems);
            int length = dialog.RequestText.EnumerateRunes().Count();
            if(!words.EnumerateRunes().Any(Rune.IsLetterOrDigit)) {
                problems.Add(Error(first + 1, "This dialog has no words to speak."));
            } else if(length > MaxRequestCharacters) {
                problems.Add(Error(first + 1,
                    $"This dialog has {length:N0} characters, including any mood. The limit is " +
                    $"{MaxRequestCharacters:N0}, so split it into several dialogs."));
            }
            dialogs.Add(dialog);
        }

        foreach(Character character in characters.Values.Where(c => !used.Contains(c))) {
            problems.Add(new Problem(Severity.Warning, character.Line,
                $"'{character.Name}' is never used in the script."));
        }
        return dialogs;
    }


    // TAKE DIRECTIONS
    // Removes the directions from the start of "block", the lines of a dialog without its
    // character's name. "firstLine" is the number of the first one. Returns what was in their
    // square brackets, or null if there are none. Adds an error to "problems" if they aren't
    // closed, or for each line with other square brackets.
    //
    static string TakeDirections(List<string> block, int firstLine, List<Problem> problems) {
        string directions = null;
        int start = block.FindIndex(line => line != "");
        if(start >= 0 && block[start].StartsWith('[')) {
            int end = block.FindIndex(start, line => line.Contains(']'));
            if(end < 0) {
                problems.Add(Error(firstLine + start, "The square bracket isn't closed."));
                return null;
            }
            string text = string.Join(' ', block.GetRange(start, end - start + 1));
            int close = text.IndexOf(']');
            directions = text[1..close];
            for(int i = start; i < end; i++) block[i] = "";
            block[end] = text[(close + 1)..].Trim();
        }

        for(int i = 0; i < block.Count; i++) {
            if(block[i].IndexOfAny(['[', ']']) < 0) continue;
            problems.Add(Error(firstLine + i, "Square brackets are only for directions, which " +
                                              "go in one pair, straight after the colon."));
        }
        return directions;
    }


    // PARSE DIRECTIONS
    // Reads "text", what is in the square brackets at the start of "dialog": a mood, then
    // settings in any order. Adds any mistakes to "problems". Returns the dialog with the
    // directions in place of its character's defaults.
    //
    static Dialog ParseDirections(string text, Dialog dialog, List<Problem> problems) {
        int line = dialog.Line;
        if(text.Trim() == "") {
            problems.Add(Error(line, "The square brackets have no directions in them."));
            return dialog;
        }
        if(CommaBeforeSetting.IsMatch(text)) {
            problems.Add(Error(line, "Use a semicolon, not a comma, before each setting."));
            return dialog;
        }

        string[] parts = text.Split(';', StringSplitOptions.TrimEntries);
        bool hasMood = parts[0] != "" && !parts[0].Contains('=');
        if(hasMood) {
            dialog = dialog with {
                Mood = ParseMood(parts[0], dialog.Character.Directable, line, problems),
            };
        }

        var seen = new HashSet<string>();
        foreach(string part in parts.Skip(hasMood ? 1 : 0)) {
            string[] setting = part.Split('=', 2, StringSplitOptions.TrimEntries);
            string key = setting[0].ToLowerInvariant();
            if(part == "") {
                problems.Add(Error(line, "There is a semicolon without a direction on each side."));
            } else if(setting.Length < 2 ||
                      key is not ("speed" or "volume" or "delay" or "pause")) {
                problems.Add(Error(line,
                    $"'{part}' isn't a direction. They are a mood, which comes first, " +
                    "speed=number, volume=number, delay=seconds and pause=seconds."));
            } else if(!seen.Add(key)) {
                problems.Add(Error(line, $"'{key}' is given more than once."));
            } else if(key == "speed") {
                dialog = dialog with {
                    Speed = ParseNumber(key, setting[1], 0.5, 1.5, line, problems),
                };
            } else if(key == "volume") {
                double volume = ParseNumber(key, setting[1], 0, 200, line, problems);
                dialog = dialog with { Volume = dialog.Character.Volume * volume / 100 };
            } else {
                problems.Add(Error(line, $"The {key} of a dialog isn't supported yet."));
            }
        }
        return dialog;
    }


    // CHECK DIALOG LINE
    // Checks "line", one line of a block in the Script section, and adds any mistakes to
    // "problems". "lineNumber" is its place in the file, "isFirst" is whether it starts the
    // block, "isAlone" is whether it is the whole block, and "characters" are those the Voices
    // section lists.
    //
    static void CheckDialogLine(string                        line,
                                int                           lineNumber,
                                bool                          isFirst,
                                bool                          isAlone,
                                Dictionary<string, Character> characters,
                                List<Problem>                 problems) {
        if(line.IndexOfAny(['{', '}']) >= 0) {
            bool isCue = isAlone && line[0] == '{' && line.IndexOf('}') == line.Length - 1;
            problems.Add(Error(lineNumber, isCue
                ? "Sound cues in braces aren't supported yet."
                : "A sound cue in braces must be on a line of its own, with a blank line before " +
                  "and after it."));
        }

        (string name, string text) = SplitAtColon(line);
        bool startsWithCharacter = text is not null && characters.ContainsKey(name);
        if(!isFirst && startsWithCharacter) {
            problems.Add(Error(lineNumber,
                $"A new dialog for '{name}' needs a blank line before it."));
        } else if(isFirst && !startsWithCharacter && IsAnyHeading(line)) {
            problems.Add(Error(lineNumber,
                $"The '{line}' section is repeated or out of order."));
        } else if(isFirst && !startsWithCharacter && !line.StartsWith('{')) {
            problems.Add(Error(lineNumber,
                "This doesn't start with the name of a character listed in Voices and a " +
                "colon. Is there a stray blank line before it?"));
        }
    }


    // SPLIT AT COLON
    // Returns the parts of "line" before and after its first colon, without the spaces around
    // them. The second is null if there is no colon.
    //
    internal static (string Before, string After) SplitAtColon(string line) {
        int colon = line.IndexOf(':');
        return colon < 0 ? (line, null) : (line[..colon].Trim(), line[(colon + 1)..].Trim());
    }


    // IS HEADING
    // Returns true if "line" is the section heading "heading", in upper or lower case.
    //
    internal static bool IsHeading(string line, string heading) {
        return line.Equals(heading, StringComparison.OrdinalIgnoreCase);
    }


    // IS ANY HEADING
    // Returns true if "line" is the heading of any section.
    //
    internal static bool IsAnyHeading(string line) {
        return Headings.Any(heading => IsHeading(line, heading));
    }


    // ERROR
    // Returns an error about line number "line", with "message" to show the user.
    //
    static Problem Error(int line, string message) {
        return new Problem(Severity.Error, line, message);
    }
}
