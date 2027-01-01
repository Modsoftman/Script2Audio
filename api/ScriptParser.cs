// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Reads the script format that docs/SCRIPT_FORMAT.md describes, all of which is supported.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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

    // The word that starts the braces of a pause, which no sound's name can start with.
    const string PauseName = "pause";

    // The option that gives an entry of the script a bookmark. It is only for finding the entry
    // again, so a Script doesn't have it, and it can't be a mood. It comes last, as everything
    // after it is the bookmark's name, which can have semicolons in it.
    internal const string MarkOption = "#mark";

    // Where that option starts, with the semicolon before it if it has one.
    static readonly Regex Mark = new Regex($@"(^|;)\s*{MarkOption}(?=\s|;|$)",
                                           RegexOptions.IgnoreCase);

    // The option of a pronunciation that tells capitals from small letters.
    internal const string MatchCaseOption = "match-case";

    const int MaxRequestCharacters = 2000;

    // How much faster or slower speech can be made after it is generated. The tempos that apply to
    // a dialog are multiplied, and the result has to be in this range too. Beyond it, speech
    // breaks up.
    public const double MinTempo = 0.5, MaxTempo = 2;

    // How many semitones higher or lower speech can be made. The pitches that apply to a dialog are
    // added, and the result has to be in this range too. 12 is an octave.
    public const double MinPitch = -12, MaxPitch = 12;

    // How far to the left or the right speech and sounds can be. Unlike the others, the nearest one
    // counts, as it does for a speed.
    public const double MinPan = -100, MaxPan = 100;

    // The most that any one volume can be, as a percentage. They are multiplied too, and the result
    // can be more than this.
    public const double MaxVolume = 400;

    // Whose tempos are multiplied, for the message when the result is out of range.
    internal const string DialogTempos = "the script, all the voices, the character and the dialog",
                          SoundTempos = "the script, all the sounds and this one",
                          CueTempos = "the script, all the sounds, the sound and the cue";

    // Whose pitches are added, in the same way.
    internal const string DialogPitches = "all the voices, the character and the dialog",
                          SoundPitches = "all the sounds and this one",
                          CuePitches = "all the sounds, the sound and the cue";

    // What the options under the title are for. Only these can't have a pitch.
    const string WholeScript = "the script";

    // The options that everything under them is multiplied by: those of the script, and then also
    // those of a section. Volume is a percentage. Pitch is added instead.
    readonly record struct SharedOptions(double Tempo, double Pitch, double Volume) {
        public SharedOptions(): this(1, 0, 100) {
        }

        public SharedOptions Combine(SharedOptions other) {
            return new SharedOptions(Tempo * other.Tempo, Pitch + other.Pitch,
                                     Volume * other.Volume / 100);
        }
    }

    // The highest number of a take, and what is wrong with one that can't be used.
    public const int MaxTake = 99;
    internal static readonly string TakeRange =
        $"take must be a whole number from 1 to {MaxTake}";

    static readonly string[] Headings =
        ["Metadata", "Voices", "Sounds", "Pronunciations", "Script"];

    public static readonly string[] Languages = [
        "en", "fr", "de", "es", "it", "pt", "ja", "zh", "ko",
    ];

    // The tags that change how a whole line is spoken, rather than adding a sound to it.
    public static readonly string[] LastingTags = [
        "happy", "sad", "angry", "fearful", "disgusted", "surprised", "whispering", "awe",
    ];

    // The tags that make a sound where they are, and leave the words after them as they were.
    public static readonly string[] SoundTags = [
        "laugh", "sigh", "gasp", "breathe", "inhale", "exhale", "cough", "clear_throat", "sniff",
        "yawn",
    ];

    // TaskAGI's own names for moods. Any other words work too.
    public static readonly string[] Tags = [.. LastingTags, .. SoundTags];

    // A comma where a semicolon was probably meant, as in "Amina, speed=0.9".
    static readonly Regex CommaBeforeSetting =
        new Regex(@",\s*(speed|tempo|pitch|pan|effect|volume|language|delay|pause|take|loop|" +
                  @"seconds|trim-start|trim-end|ramp-start|ramp-end)\s*=", RegexOptions.IgnoreCase);

    // A pair of square brackets in a dialog, and what is in them, unless that refers to a heading
    // or was probably meant to.
    internal static readonly Regex Direction = new Regex(
        $@"(?!{DivisionCounter.StartPattern})\[(?<text>[^\[\]]*)\]", RegexOptions.IgnoreCase);

    // Why a clone can't be given a mood, for the messages that report one.
    public const string CloneMoodReason =
        "A clone reads out whatever is in square brackets, instead of following it.";


    // PARSE
    // The paths of the script's sounds are relative to "folder"; if that is null, their files
    // aren't checked. Returns the script and every problem found, in line order. Mistakes in the
    // file never throw.
    //
    public static CheckResult Parse(byte[] file, string folder = null) {
        return Parse(file, folder, line => $"line {line}");
    }


    // PARSE
    // Does the same for a script with its chapters. Each problem says which file it is in, and its
    // line there. The lines in the script are those of the source, whose Locate finds where they
    // came from.
    //
    public static CheckResult Parse(ScriptSource source) {
        CheckResult result = Parse(source.File, source.Folder, source.DescribeLine);
        List<Problem> problems = result.Problems.Concat(source.Problems).OrderBy(p => p.Line)
            .Select(problem => {
                (string path, int line) = source.Locate(problem.Line);
                return problem with { File = path, Line = line };
            }).ToList();
        bool hasError = problems.Any(p => p.Severity == Severity.Error);
        return new CheckResult(hasError ? null : result.Script, problems);
    }


    // PARSE
    // Does the work of both. "describeLine" returns what to call a line that a message mentions.
    //
    static CheckResult Parse(byte[] file, string folder, Func<int, string> describeLine) {
        var problems = new List<Problem>();
        List<string> lines = DecodeLines(file, problems);
        Script script = lines is null
            ? null : ParseLines(lines, folder, problems, describeLine);
        if(script is not null && folder is not null) {
            foreach(Sound sound in script.Sounds) CheckFile(sound, folder, problems);
        }

        if(problems.Any(p => p.Severity == Severity.Error)) script = null;
        return new CheckResult(script, problems.OrderBy(p => p.Line).ToList());
    }


    // DECODE LINES
    // Splits the file into lines, without the spaces at their ends, or only without those after
    // them if "keepsIndents" is true. Each line is decoded separately, so that invalid UTF-8 can be
    // reported with its line number. Returns null if there is any.
    //
    internal static List<string> DecodeLines(byte[] file, List<Problem> problems,
                                             bool keepsIndents = false,
                                             bool keepsTrailingSpaces = false) {
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false,
                                    throwOnInvalidBytes: true);
        ReadOnlySpan<byte> bytes = file;
        ReadOnlySpan<byte> byteOrderMark = Encoding.UTF8.Preamble;
        if(bytes.StartsWith(byteOrderMark)) bytes = bytes[byteOrderMark.Length..];

        var lines = new List<string>();
        foreach(Range range in bytes.Split((byte)'\n')) {
            try {
                string line = utf8.GetString(bytes[range]);
                line = keepsTrailingSpaces ? line.TrimEnd('\r') : line.TrimEnd();
                lines.Add(keepsIndents ? line : line.TrimStart());
            } catch(DecoderFallbackException) {
                problems.Add(Error(lines.Count + 1,
                    "This isn't valid UTF-8. Save the file with UTF-8 encoding."));
                return null;
            }
        }
        return lines;
    }


    // PARSE LINES
    // Finds the sections and reads each one. Returns null if something is out of place. A script
    // can be returned even if there are errors, and shouldn't be used then.
    //
    static Script ParseLines(List<string>      lines,
                             string            folder,
                             List<Problem>     problems,
                             Func<int, string> describeLine) {
        string title = CleanTitle(lines[0]);
        if(title == "") problems.Add(Error(1, "The title is missing. It must be on line 1."));

        // The comments come first, as a /* */ can have anything in it, even a section's heading.
        // Everything else passes over them, and they are never part of the Script.
        List<CommentSpan> spans = ScriptComments.Find(lines, 1, isEntry: false);
        bool[] isComment = ScriptComments.Mark(lines, spans);
        foreach(CommentProblem problem in ScriptComments.FindProblems(spans)) {
            problems.Add(Error(problem.Line + 1, problem.Message));
        }
        int Find(int from, Func<string, bool> isWanted) {
            for(int i = from; i < lines.Count; i++) {
                if(!isComment[i] && isWanted(lines[i])) return i;
            }
            return -1;
        }

        if(IsAnyHeading(lines[0])) {
            problems.Add(Error(1, "The title is missing. It must be on line 1, before the " +
                                  $"{lines[0]} section."));
            return null;
        }

        // These are indexes into lines, so line numbers are one higher.
        int first = Find(1, line => line != "");
        var shared = new SharedOptions();
        if(first > 0 && lines[first].StartsWith('[')) {
            shared = ParseOptions(lines[first], WholeScript, first + 1, problems);
            first = Find(first + 1, line => line != "");
        }
        if(first < 0) first = lines.Count;
        int script = FindSection("Script", lines.Count);
        if(DescribeLayoutMistake(lines, isComment, first, script) is Problem mistake) {
            problems.Add(mistake);
            return null;
        }
        int pronunciations = FindSection("Pronunciations", script);
        int sounds = FindSection("Sounds", pronunciations);
        int voices = FindSection("Voices", sounds);
        int start = FindSection("Metadata", voices);

        // A section that isn't there has nothing in it, and is where the next one is.
        int FindSection(string heading, int next) {
            int index = Find(first, line => IsHeading(line, heading));
            return index < 0 || index > next ? next : index;
        }

        // The lists have no comments in them, in place of which there are blank lines.
        List<string> listed = lines.Select((line, i) => isComment[i] ? "" : line).ToList();
        BookMetadata metadata = start == voices
            ? BookMetadata.None : ParseMetadata(listed, start + 1, voices, folder, problems);
        Dictionary<string, Character> characters =
            ParseVoices(listed, voices + 1, sounds, shared, problems);
        SharedOptions soundOptions = shared;
        Dictionary<string, Sound> listedSounds =
            ParseSounds(listed, isComment, sounds + 1, pronunciations, ref soundOptions,
                        problems);
        List<Pronunciation> pronounced =
            ParsePronunciations(listed, pronunciations + 1, script, problems);
        List<Block> blocks = ParseBlocks(lines, isComment, script + 1, title, characters,
                                         listedSounds, soundOptions, pronounced, describeLine,
                                         problems);
        return new Script(title, characters.Values.OrderBy(c => c.Line).ToList(),
                          listedSounds.Values.OrderBy(s => s.Line).ToList(), blocks) {
            Tempo = shared.Tempo, Volume = shared.Volume, Metadata = metadata,
        };
    }


    // DESCRIBE LAYOUT MISTAKE
    // Finds the first mistake in where the sections are. "first" is the index of the first line
    // after the title and the options that isn't blank or a comment, and "script" that of the
    // heading of the Script section. Both are the number of lines if there is none. The headings
    // after that are left to ParseBlocks. Returns null if there is no mistake.
    //
    static Problem DescribeLayoutMistake(List<string> lines, bool[] isComment, int first,
                                         int script) {
        if(first < lines.Count && !IsAnyHeading(lines[first])) {
            return Error(first + 1,
                "Only blank lines and one line of options, as in [tempo=1.2], can come between " +
                "the title and the first section. The dialogs go under the heading Script.");
        }
        int last = -1;
        for(int i = first; i <= script && i < lines.Count; i++) {
            if(isComment[i]) continue;
            int section = Array.FindIndex(Headings, heading => IsHeading(lines[i], heading));
            if(section < 0) continue;
            if(section <= last) {
                return Error(i + 1,
                    $"The '{lines[i]}' section is repeated or out of order. Those that a script " +
                    "has must be in the order Metadata, Voices, Sounds, Pronunciations, Script.");
            }
            last = section;
        }
        return null;
    }


    // PARSE OPTIONS
    // Reads the options of the whole script or of a section, in square brackets. "whose" says
    // which. Returns them without any that can't be used.
    //
    static SharedOptions ParseOptions(string text, string whose, int line, List<Problem> problems) {
        var options = new SharedOptions();
        int close = text.IndexOf(']');
        if(close < 0) {
            problems.Add(Error(line, "The square bracket isn't closed."));
            return options;
        }
        if(close < text.Length - 1) {
            problems.Add(Error(line, $"Nothing can come after the options of {whose}."));
            return options;
        }
        if(CommaBeforeSetting.IsMatch(text)) {
            problems.Add(Error(line, "Use a semicolon, not a comma, before each setting."));
            return options;
        }

        var seen = new HashSet<string>();
        foreach(string part in text[1..close].Split(';', StringSplitOptions.TrimEntries)) {
            string[] setting = part.Split('=', 2, StringSplitOptions.TrimEntries);
            string key = setting[0].ToLowerInvariant();
            if(part == "") {
                problems.Add(Error(line, $"An option of {whose} is empty."));
            } else if(!seen.Add(key)) {
                problems.Add(Error(line, $"'{key}' is given more than once."));
            } else if(key == "tempo" && setting.Length == 2) {
                options = options with { Tempo = ParseTempo(setting[1], line, problems) };
            } else if(key == "pitch" && setting.Length == 2 && whose != WholeScript) {
                options = options with { Pitch = ParsePitch(setting[1], line, problems) };
            } else if(key == "volume" && setting.Length == 2) {
                ParseNumber(key, setting[1], 0, MaxVolume, line, problems);
                options = options with { Volume = ReadVolume(setting[1]) ?? 100 };
            } else {
                problems.Add(Error(line,
                    $"'{part}' isn't an option of {whose}. They are tempo=number" +
                    (whose != WholeScript ? ", pitch=number" : "") + " and volume=number."));
            }
        }
        return options;
    }


    // PARSE SECTION OPTIONS
    // Reads the line if it is the options of "whose", which have a section of their own. Those can
    // only be on its first line, and "isFirst" says whether this is that; it is false afterwards.
    // Combines "shared" with theirs. Returns whether it was options, or meant to be.
    //
    static bool ParseSectionOptions(string            text,
                                    string            whose,
                                    int               line,
                                    ref bool          isFirst,
                                    ref SharedOptions shared,
                                    List<Problem>     problems) {
        bool isOptions = text.StartsWith('[');
        if(isOptions && isFirst) {
            shared = shared.Combine(ParseOptions(text, whose, line, problems));
        } else if(isOptions) {
            problems.Add(Error(line,
                $"The options of {whose} must be on one line, straight under the heading."));
        }
        isFirst = false;
        return isOptions;
    }


    // PARSE METADATA
    // Reads the section from index "start" up to, but not including, "end". The path of a cover is
    // relative to "folder", as for Parse.
    //
    static BookMetadata ParseMetadata(List<string>  lines,
                                      int           start,
                                      int           end,
                                      string        folder,
                                      List<Problem> problems) {
        BookMetadata metadata = BookMetadata.None;
        var listed = new Dictionary<string, int>();
        for(int i = start; i < end; i++) {
            if(lines[i] == "") continue;
            (string name, string value) = SplitAtColon(lines[i]);
            string mistake = BookMetadata.DescribeMistake(name, value ?? "", folder);
            if(mistake is not null) {
                problems.Add(Error(i + 1, char.ToUpperInvariant(mistake[0]) + mistake[1..]));
                continue;
            }
            string field = BookMetadata.FindField(name);
            if(!listed.TryAdd(field, i + 1)) {
                problems.Add(Error(i + 1, $"{field} is already given on line {listed[field]}."));
                continue;
            }
            metadata = metadata.With(field, value);
        }
        return metadata;
    }


    // PARSE VOICES
    // Reads the section from index "start" up to, but not including, "end". "shared" is the
    // script's options. Returns the characters by name, in upper or lower case.
    //
    static Dictionary<string, Character> ParseVoices(List<string>  lines,
                                                     int           start,
                                                     int           end,
                                                     SharedOptions shared,
                                                     List<Problem> problems) {
        var characters = new Dictionary<string, Character>(StringComparer.OrdinalIgnoreCase);
        bool isFirst = true;
        for(int i = start; i < end; i++) {
            if(lines[i] == "" || ParseSectionOptions(lines[i], "all the voices", i + 1,
                                                     ref isFirst, ref shared, problems)) {
                continue;
            }

            (string name, string voice) = SplitAtColon(lines[i]);
            if(voice is null || name == "") {
                problems.Add(Error(i + 1, "Expected 'Name: voice'."));
                continue;
            }

            if(name.IndexOfAny(['[', ']', '{', '}']) >= 0) {
                problems.Add(Error(i + 1,
                    "A character's name can't contain square brackets or braces."));
            }
            if(StartsLikeDivision(name)) problems.Add(Error(i + 1, $"'{name}' {NameOfDivision}"));

            // Keep the character even if its line has errors, so that its dialogs aren't
            // reported as well.
            if(!characters.TryAdd(name, ParseCharacter(name, voice, i + 1, shared, problems))) {
                problems.Add(Error(i + 1,
                    $"'{name}' is already listed on line {characters[name].Line}."));
            }
        }
        return characters;
    }


    // PARSE CHARACTER
    // Reads the part of a line in the Voices section after the colon: a voice, then options in any
    // order, then a default mood in square brackets. "shared" is the options of all the voices.
    // Returns the character, which is only good for its name if there were any mistakes.
    //
    static Character ParseCharacter(string        name,
                                    string        entry,
                                    int           line,
                                    SharedOptions shared,
                                    List<Problem> problems) {
        int bracket = entry.IndexOf('[');
        string[] parts = (bracket < 0 ? entry : entry[..bracket])
            .Split(';', StringSplitOptions.TrimEntries);
        var character = new Character(name, parts[0], line) {
            Tempo = shared.Tempo, Pitch = shared.Pitch, Volume = shared.Volume,
        };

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

            if(key == "speed" && value is not null) {
                character = character with {
                    Speed = ParseNumber(key, value, 0.5, 1.5, line, problems),
                };
            } else if(key == "tempo" && value is not null) {
                character = character with {
                    Tempo = shared.Tempo * ParseTempo(value, line, problems),
                };
            } else if(key == "pitch" && value is not null) {
                character = character with {
                    Pitch = shared.Pitch + ParsePitch(value, line, problems),
                };
            } else if(key == "pan" && value is not null) {
                character = character with { Pan = ParsePan(value, line, problems) };
            } else if(key == "effect" && value is not null) {
                character = character with { Effect = ParseEffect(value, line, problems) };
            } else if(key == "volume" && value is not null) {
                character = character with {
                    Volume = shared.Volume *
                             ParseNumber(key, value, 0, MaxVolume, line, problems) / 100,
                };
            } else if(key == "language" && value is not null) {
                character = character with { Language = ParseLanguage(value, line, problems) };
            } else if(part == "") {
                problems.Add(Error(line, "There is a semicolon with no option after it."));
            } else {
                problems.Add(Error(line,
                    $"'{part}' isn't a voice option. They are speed=number, tempo=number, " +
                    "pitch=number, pan=number, effect=name, volume=number and language=code."));
            }
        }

        if(bracket < 0) return character;
        character = character with { Mood = ParseDefaultMood(entry[bracket..], line, problems) };
        if(character.Mood is not null && IsClone(character.Voice)) {
            problems.Add(Error(line, $"'{name}' has a cloned voice, so can't have a default " +
                                     $"mood. {CloneMoodReason}"));
        }
        return character;
    }


    // PARSE LANGUAGE
    // Returns the language in lower case, after adding an error if it isn't the code of one that
    // TaskAGI has.
    //
    static string ParseLanguage(string value, int line, List<Problem> problems) {
        string language = value.ToLowerInvariant();
        if(!Languages.Contains(language)) {
            problems.Add(Error(line, $"The language must be one of " +
                                     $"{string.Join(", ", Languages)}, not '{value}'."));
        }
        return language;
    }


    // IS CLONE
    // Returns whether the voice is one of the user's clones, which TaskAGI names with "clone_" in
    // front. A clone doesn't follow moods, but reads them out.
    //
    public static bool IsClone(string voice) {
        return (voice ?? "").Trim().StartsWith("clone_", StringComparison.OrdinalIgnoreCase);
    }


    // PARSE NUMBER
    // Returns the number given for the setting "key", after adding an error if it isn't a number in
    // the range.
    //
    static double ParseNumber(string        key,
                              string        value,
                              double        min,
                              double        max,
                              int           line,
                              List<Problem> problems) {
        const NumberStyles style = NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign;
        // NaN is read as a number, but isn't in any range.
        if(!double.TryParse(value, style, CultureInfo.InvariantCulture, out double number) ||
           !(number >= min && number <= max)) {
            problems.Add(Error(line,
                $"The {key} must be a number {DescribeRange(min, max)}, not '{value}'."));
        }
        return number;
    }


    // PARSE TEMPO
    // Does the same for a tempo, but returns 1 if it isn't a good one, so that nothing that it is
    // multiplied by is reported as well.
    //
    static double ParseTempo(string value, int line, List<Problem> problems) {
        ParseNumber("tempo", value, MinTempo, MaxTempo, line, problems);
        return ReadTempo(value) ?? 1;
    }


    // READ TEMPO
    // Returns null if the text is empty or isn't a tempo that can be used.
    //
    internal static double? ReadTempo(string text) {
        return SoundSampler.ReadNumber(text) is double tempo && IsTempo(tempo) ? tempo : null;
    }


    // READ VOLUME
    // Returns a percentage, or null if the text is empty or isn't one that can be used.
    //
    internal static double? ReadVolume(string text) {
        return SoundSampler.ReadNumber(text) is double volume and >= 0 and <= MaxVolume
            ? volume : null;
    }


    // READ TAKE
    // Returns null if the text is empty or isn't the number of a take that can be used.
    //
    public static int? ReadTake(string text) {
        return int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture,
                            out int take) && take is >= 1 and <= MaxTake ? take : null;
    }


    // IS TEMPO
    // Returns whether the tempo is in range. Multiplying can leave it a tiny bit outside.
    //
    internal static bool IsTempo(double tempo) {
        return tempo >= MinTempo - 1e-9 && tempo <= MaxTempo + 1e-9;
    }


    // PARSE PITCH
    // Reads a pitch as ParseTempo reads a tempo, but returns 0 if it isn't a good one.
    //
    static double ParsePitch(string value, int line, List<Problem> problems) {
        ParseNumber("pitch", value, MinPitch, MaxPitch, line, problems);
        return ReadPitch(value) ?? 0;
    }


    // READ PITCH
    // Returns a number of semitones, or null if the text is empty or isn't a pitch that can be
    // used.
    //
    internal static double? ReadPitch(string text) {
        return SoundSampler.ReadNumber(text) is double and >= MinPitch and <= MaxPitch and var pitch
            ? pitch : null;
    }


    // PARSE PAN
    // Reads a pan as ParsePitch reads a pitch.
    //
    static double ParsePan(string value, int line, List<Problem> problems) {
        ParseNumber("pan", value, MinPan, MaxPan, line, problems);
        return ReadPan(value) ?? 0;
    }


    // What is wrong with an effect that there isn't.
    internal static readonly string WrongEffect =
        $"the effect must be one of {string.Join(", ", VoiceEffect.Names)}";


    // PARSE EFFECT
    // Returns null for no effect, or after adding an error if it isn't the name of one.
    //
    static string ParseEffect(string value, int line, List<Problem> problems) {
        if(value != "" && VoiceEffect.TryRead(value, out string effect)) return effect;
        problems.Add(Error(line, $"T{WrongEffect[1..]}, not '{value}'."));
        return null;
    }


    // READ PAN
    // Returns null if the text is empty or isn't a pan that can be used.
    //
    internal static double? ReadPan(string text) {
        return SoundSampler.ReadNumber(text) is double and >= MinPan and <= MaxPan and var pan
            ? pan : null;
    }


    // IS PITCH
    // Returns whether the pitch is in range. Adding can leave it a tiny bit outside.
    //
    internal static bool IsPitch(double pitch) {
        return pitch >= MinPitch - 1e-9 && pitch <= MaxPitch + 1e-9;
    }


    // DESCRIBE PITCH
    // Returns what is wrong with a pitch, which is those of "whose" added together.
    //
    internal static string DescribePitch(string whose, double pitch) {
        return string.Create(CultureInfo.InvariantCulture,
            $"the pitches of {whose} add up to {pitch:0.###}, which must be from {MinPitch} to " +
            $"{MaxPitch}.");
    }


    // DESCRIBE TEMPO
    // Returns what is wrong with a tempo, which is those of "whose" multiplied.
    //
    internal static string DescribeTempo(string whose, double tempo) {
        return string.Create(CultureInfo.InvariantCulture,
            $"the tempos of {whose} multiply to {tempo:0.###}, which must be from {MinTempo} to " +
            $"{MaxTempo}.");
    }


    // DESCRIBE RANGE
    // Returns the range in words, to follow "a number". Only times have no largest value.
    //
    internal static string DescribeRange(double min, double max) {
        return max < double.MaxValue
            ? string.Create(CultureInfo.InvariantCulture, $"from {min} to {max}")
            : min == 0 ? "of seconds, 0 or more"
            : min > 0  ? "of seconds above 0"
            : "of seconds";
    }


    // Why a character can't have what would be a bookmark in a dialog.
    internal const string DefaultMark =
        "'#mark' can't be a default mood, because it makes a bookmark.";

    // What is wrong with a bookmark that has other options after it.
    const string MarkNotLast =
        "'#mark' has to come last, after any other options. What follows it is the bookmark's " +
        "name, as in #mark The storm starts.";


    // PARSE DEFAULT MOOD
    // Reads the end of a line in the Voices section from its first square bracket. Returns the mood
    // without its brackets, or null after adding an error.
    //
    static string ParseDefaultMood(string text, int line, List<Problem> problems) {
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
        } else if(IsMark(mood)) {
            problems.Add(Error(line, DefaultMark));
        } else if(!IsOnlyMood(mood)) {
            problems.Add(Error(line, "Only a mood can go in the square brackets here. Put " +
                                     "other options before them."));
        } else if(!IsNoMood(mood)) {
            return ParseMood(mood, line, problems);
        }
        return null;
    }


    // PARSE MOOD
    // Returns the mood with single blanks and a tag in lower case, or null after adding an error.
    //
    static string ParseMood(string mood, int line, List<Problem> problems) {
        if(mood.IndexOfAny(['[', '{', '}']) >= 0) {
            problems.Add(Error(line, "A mood can't contain brackets or braces."));
            return null;
        }
        mood = CollapseBlanks(mood);
        string tag = mood.ToLowerInvariant();
        return Tags.Contains(tag) ? tag : mood;
    }


    // IS NO MOOD
    // Returns whether what is in a pair of square brackets says that there is no mood, not even the
    // character's own. It must never be sent, as TaskAGI would take it for a mood.
    //
    internal static bool IsNoMood(string text) {
        return text.Trim().Equals("none", StringComparison.OrdinalIgnoreCase);
    }


    // IS ONLY MOOD
    // Returns whether what is in a pair of square brackets is a mood and nothing else. A setting,
    // or anything that looks like one, isn't a mood. Nor is a bookmark.
    //
    internal static bool IsOnlyMood(string text) {
        return text.Trim() != "" && text.IndexOfAny([';', '=']) < 0 && !IsMark(text);
    }


    // IS MARK
    // Returns whether what is in a pair of square brackets starts with the option that gives an
    // entry a bookmark.
    //
    internal static bool IsMark(string text) {
        Match match = Mark.Match(text);
        return match.Success && match.Groups[1].Value == "";
    }


    // SPLIT MARK
    // Divides the options of an entry of the script into those before its bookmark and the name of
    // that, which is empty if it has none of its own, or null if there is no bookmark. IsLast is
    // false if there are other options after the bookmark, which are then with those before it.
    //
    internal static (string Options, string Name, bool IsLast) SplitMark(string text) {
        Match match = Mark.Match(text);
        if(!match.Success) return (text, null, true);
        string before = text[..match.Index], after = text[(match.Index + match.Length)..].Trim();
        if(!after.StartsWith(';')) return (before, after, true);
        (string options, string name, _) = SplitMark(before + after);
        return (options, name ?? "", false);
    }


    // PARSE SOUNDS
    // Reads the section from index "start" up to, but not including, "end", which has nothing in it
    // if the script has no such section. "shared" is the script's options, which become those with
    // the options of all the sounds. Returns the sounds by name, in upper or lower case.
    //
    static Dictionary<string, Sound> ParseSounds(List<string>      lines,
                                                 bool[]            isComment,
                                                 int               start,
                                                 int               end,
                                                 ref SharedOptions shared,
                                                 List<Problem>     problems) {
        var sounds = new Dictionary<string, Sound>(StringComparer.OrdinalIgnoreCase);
        bool isFirst = true;
        for(int i = start; i < end; i++) {
            if(lines[i] == "" || ParseSectionOptions(lines[i], "all the sounds", i + 1,
                                                     ref isFirst, ref shared, problems)) {
                continue;
            }

            (string name, string entry) = SplitAtColon(lines[i]);
            if(entry is null || name == "") {
                problems.Add(Error(i + 1, "Expected 'name: path to file'."));
                continue;
            }
            // What is synthesized can go over several lines.
            int line = i + 1, last = SynthRecipe.FindLast(lines, isComment, i, isEntry: false);
            while(i < last) {
                if(!isComment[++i]) entry += "\n" + lines[i];
            }
            CheckSoundName(name, line, problems);

            // It is kept even if there are errors, for the same reason as a character.
            if(!sounds.TryAdd(name, ParseSound(name, entry, line, shared, problems))) {
                problems.Add(Error(line,
                    $"'{name}' is already listed on line {sounds[name].Line}."));
            }
        }
        return sounds;
    }


    // CHECK SOUND NAME
    // Adds an error for each thing that is wrong with the name.
    //
    static void CheckSoundName(string name, int line, List<Problem> problems) {
        if(name.IndexOfAny([';', '[', ']', '{', '}']) >= 0) {
            problems.Add(Error(line,
                "A sound's name can't contain semicolons, square brackets or braces."));
        }
        if(IsPause(name)) {
            problems.Add(Error(line,
                $"A sound can't be called '{name}', because a name that starts with " +
                $"'{PauseName}' is for pauses."));
        }
    }


    // PARSE SOUND
    // Reads what comes after the colon of a sound: a path or a recipe, then options in any order.
    // "shared" is the options of all the sounds. Returns the sound, which is only good for its name
    // if there were any mistakes.
    //
    static Sound ParseSound(string        name,
                            string        entry,
                            int           line,
                            SharedOptions shared,
                            List<Problem> problems) {
        (string path, string settings) = SynthRecipe.Split(entry);
        var sound = new Sound(name, path, line) {
            Tempo = shared.Tempo, Pitch = shared.Pitch, Volume = shared.Volume,
        };
        if(path == "") problems.Add(Error(line, $"'{name}' has no file."));
        if(SynthRecipe.IsRecipe(path) && SynthRecipe.TryParse(path, out string mistake) is null) {
            problems.Add(Error(line, mistake));
        }
        if(CommaBeforeSetting.IsMatch(entry)) {
            problems.Add(Error(line, "Use a semicolon, not a comma, before each setting."));
            return sound;
        }

        var seen = new HashSet<string>();
        foreach(string part in settings?.Split(';', StringSplitOptions.TrimEntries) ?? []) {
            string[] setting = part.Split('=', 2, StringSplitOptions.TrimEntries);
            string key = setting[0].ToLowerInvariant();
            if(part == "") {
                problems.Add(Error(line, "There is a semicolon with no option after it."));
            } else if(setting.Length < 2 ||
                      key is not ("tempo" or "pitch" or "pan" or "effect" or "volume" or
                                  "trim-start" or "trim-end")) {
                problems.Add(Error(line,
                    $"'{part}' isn't a sound option. They are tempo=number, pitch=number, " +
                    "pan=number, effect=name, volume=number, trim-start=seconds and " +
                    "trim-end=seconds."));
            } else if(!seen.Add(key)) {
                problems.Add(Error(line, $"'{key}' is given more than once."));
            } else if(key == "tempo") {
                sound = sound with {
                    Tempo = shared.Tempo * ParseTempo(setting[1], line, problems),
                };
            } else if(key == "pitch") {
                sound = sound with {
                    Pitch = shared.Pitch + ParsePitch(setting[1], line, problems),
                };
            } else if(key == "pan") {
                sound = sound with { Pan = ParsePan(setting[1], line, problems) };
            } else if(key == "effect") {
                sound = sound with { Effect = ParseEffect(setting[1], line, problems) };
            } else {
                double max = key == "volume" ? MaxVolume : double.MaxValue;
                double number = ParseNumber(key, setting[1], 0, max, line, problems);
                sound = key switch {
                    "volume"     => sound with { Volume = shared.Volume * number / 100 },
                    "trim-start" => sound with { TrimStart = number },
                    _            => sound with { TrimEnd = number },
                };
            }
        }
        // The ones for the script and all the sounds can be too much by themselves.
        if(!IsTempo(sound.Tempo)) {
            string message = DescribeTempo(SoundTempos, sound.Tempo);
            problems.Add(Error(line, char.ToUpperInvariant(message[0]) + message[1..]));
        }
        if(!IsPitch(sound.Pitch)) {
            string message = DescribePitch(SoundPitches, sound.Pitch);
            problems.Add(Error(line, char.ToUpperInvariant(message[0]) + message[1..]));
        }
        return sound;
    }


    // PARSE PRONUNCIATIONS
    // Reads the section from index "start" up to, but not including, "end", which has nothing in it
    // if the script has no such section. Returns the pronunciations, in order.
    //
    static List<Pronunciation> ParsePronunciations(List<string>  lines,
                                                   int           start,
                                                   int           end,
                                                   List<Problem> problems) {
        var pronunciations = new List<Pronunciation>();
        var listed = new Dictionary<object, int>();
        for(int i = start; i < end; i++) {
            if(lines[i] == "") continue;
            (string word, string rest) = SplitAtColon(lines[i]);
            if(rest is null) {
                problems.Add(Error(i + 1, "Expected 'word or phrase: how to say it'."));
                continue;
            }
            List<string> parts = rest.Split(';', StringSplitOptions.TrimEntries).ToList();
            // This is an option without any pronunciation before it.
            if(IsHeading(parts[0].Split('=')[0].Trim(), "language") && parts[0].Contains('=')) {
                parts.Insert(0, "");
            }
            var line = new Pronunciation(word, parts[0]) { Line = i + 1 };
            var seen = new HashSet<string>();
            foreach(string part in parts.Skip(1)) {
                string[] setting = part.Split('=', 2, StringSplitOptions.TrimEntries);
                string key = setting[0].ToLowerInvariant();
                if(part == "") {
                    problems.Add(Error(i + 1, "There is a semicolon with no option after it."));
                } else if(!seen.Add(key)) {
                    problems.Add(Error(i + 1, $"'{key}' is given more than once."));
                } else if(key == MatchCaseOption && setting.Length == 1) {
                    line = line with { MatchCase = true };
                } else if(key == "language" && setting.Length == 2) {
                    line = line with { Language = ParseLanguage(setting[1], i + 1, problems) };
                } else {
                    problems.Add(Error(i + 1, $"'{part}' isn't an option of a pronunciation. " +
                                              "The options are match-case and language=code."));
                }
            }
            // A mistake in the language has been reported already.
            if(Pronouncer.DescribeMistake(line with { Language = "" }) is string mistake) {
                problems.Add(Error(i + 1, char.ToUpperInvariant(mistake[0]) + mistake[1..]));
            } else if(!listed.TryAdd(Pronouncer.KeyOf(line), i + 1)) {
                problems.Add(Error(i + 1, $"'{word}' is already listed on line " +
                                          $"{listed[Pronouncer.KeyOf(line)]}."));
            }
            pronunciations.Add(line);
        }
        return pronunciations;
    }


    // CHECK FILE
    // Adds an error if the sound's file isn't there or can't be used, or if the trims leave nothing
    // of it. Its path is relative to "folder". One that is still to be found has no file to check,
    // and the mistakes in a recipe have been reported.
    //
    static void CheckFile(Sound sound, string folder, List<Problem> problems) {
        if(sound.Path == "") return; // this has been reported
        if(SoundSampler.IsTbd(sound.Path)) return;
        if(SynthRecipe.IsRecipe(sound.Path)) {
            // Its length is only known once it has been made.
            bool isTrimmed = sound.TrimStart > 0 || sound.TrimEnd > 0;
            if(!isTrimmed || SynthRecipe.TryParse(sound.Path, out _) is null) return;
        }
        try {
            double length = SoundSampler.Measure(SoundSampler.Resolve(folder, sound.Path));
            if(sound.TrimStart + sound.TrimEnd < length) return;
            problems.Add(Error(sound.Line, SoundSampler.NothingLeft(length)));
        } catch(Exception ex) when(ex is IOException or InvalidDataException or
                                   UnauthorizedAccessException) {
            problems.Add(Error(sound.Line, $"'{sound.Name}' can't be played. {ex.Message}"));
        }
    }


    // PARSE BLOCKS
    // Reads the Script section, from index "start" to the end of the file. "shared" is the options
    // of all the sounds, for those that are in a cue, and "describeLine" is as for Parse. Adds a
    // warning for each character, sound and pronunciation that is listed and never used, and each
    // cue that has nothing to stop or wait for. Returns the dialogs, cues, pauses and headings, in
    // order, without the comments, which change nothing that is heard.
    //
    static List<Block> ParseBlocks(List<string>                  lines,
                                   bool[]                        isComment,
                                   int                           start,
                                   string                        title,
                                   Dictionary<string, Character> characters,
                                   Dictionary<string, Sound>     sounds,
                                   SharedOptions                 shared,
                                   List<Pronunciation>           pronunciations,
                                   Func<int, string>             describeLine,
                                   List<Problem>                 problems) {
        var pronouncer = new Pronouncer(pronunciations);
        var blocks = new List<Block>();
        var used = new HashSet<object>();
        // The sounds that can be playing under the script, and the cues that started them.
        var playing = new Dictionary<Sound, Cue>();
        // Those that are in cues are added to a copy of the list as they come. The names that are
        // given further on are only for the message about using one too early.
        sounds = new Dictionary<string, Sound>(sounds, StringComparer.OrdinalIgnoreCase);
        HashSet<string> laterNames = lines.Skip(start)
            .Where((_, j) => !isComment[start + j]).Select(InlineSound.NameIn)
            .Where(name => name is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Those that were, but have been stopped or waited for.
        var ended = new HashSet<Sound>();
        // Whether there is something that a dialog or a sound can overlap.
        bool canOverlap = false;
        var divisions = new DivisionCounter(title);
        for(int i = start; i < lines.Count; i++) {
            if(lines[i] == "") continue;

            // Afterwards i is the last line of the block.
            int top = i;
            i = ScriptBlocks.FindLast(lines, isComment, top);
            // The numbers of the lines that aren't comments. Without any, it is a comment that
            // stands alone.
            List<int> numbers = Enumerable.Range(top, i - top + 1)
                                          .Where(j => !isComment[j]).Select(j => j + 1).ToList();
            if(numbers.Count == 0) continue;
            int first = numbers[0] - 1;
            if(SplitDivision(lines[first]) is (DivisionLevel level, string heading)) {
                if(DescribeDivisionMistake(level, heading) is string wrong) {
                    problems.Add(Error(first + 1, char.ToUpperInvariant(wrong[0]) + wrong[1..]));
                }
                if(level == DivisionLevel.None) continue;
                if(level == DivisionLevel.Chapter) CheckLink(heading, first + 1, problems);
                blocks.Add(new Division(level, divisions.Add(level, heading), first + 1));
                continue;
            }
            List<string> block = numbers.Select(number => lines[number - 1]).ToList();
            InlineSound inline = InlineSound.Find(string.Join('\n', block));
            if(inline is not null) {
                Cue starter = ParseInline(inline, first + 1, sounds, shared, problems);
                if(starter is null) continue;
                CheckDelay(starter.Delay, starter.Line);
                used.Add(starter.Sound);
                if(starter.Under) playing[starter.Sound] = starter;
                canOverlap |= !starter.Under;
                blocks.Add(starter);
                continue;
            }
            bool isNameCommented = Enumerable.Range(top, first - top).Any(
                j => ScriptComments.IsLineComment(lines[j]) &&
                     SplitAtColon(ScriptComments.Uncomment(lines[j])) is (string name, string _) &&
                     characters.ContainsKey(name));
            for(int j = 0; j < block.Count; j++) {
                CheckDialogLine(block[j], numbers[j], j == 0, block.Count == 1, characters,
                                problems, isNameCommented);
            }

            if(IsCue(block[0]) && block.Count == 1) {
                string content = block[0][1..^1];
                if(IsPause(content.Split(';')[0])) {
                    blocks.Add(ParsePause(content, first + 1, problems));
                    continue;
                }
                Cue cue = ParseCue(content, first + 1, sounds, laterNames, problems);
                if(cue is null) continue;
                CheckDelay(cue.Delay, cue.Line);
                used.Add(cue.Sound);
                bool wasPlaying = playing.Remove(cue.Sound, out Cue started);
                string misuse = !cue.Sound.IsInline ? null : InlineSound.DescribeUse(
                    cue.Sound.Name, wasPlaying, ended.Contains(cue.Sound), cue.Stop || cue.Wait,
                    cue.Loop, started is { Stop: false, Loop: true, LoopSeconds: null });
                if(misuse is not null) {
                    problems.Add(Error(cue.Line, misuse));
                    // Later cues are checked as if this one weren't there.
                    if(wasPlaying) playing.Add(cue.Sound, started);
                    continue;
                }
                if((cue.Stop || cue.Wait) && !wasPlaying) {
                    problems.Add(new Problem(Severity.Warning, cue.Line,
                        $"'{cue.Sound.Name}' isn't playing under the script here, so there is " +
                        $"nothing to {(cue.Stop ? "stop" : "wait for")}."));
                } else if(cue.Wait && started.Loop && started.LoopSeconds is null) {
                    problems.Add(Error(cue.Line,
                        $"This would wait forever, because the cue on " +
                        $"{describeLine(started.Line)} loops " +
                        $"'{cue.Sound.Name}' until it is stopped. Give that a number of " +
                        "seconds, as in loop=5, or stop the sound here instead."));
                    // It is still playing, so a later cue can stop it.
                    playing.Add(cue.Sound, started);
                }
                // A sound that a ramp stops can be waited for, and stopped again, until that ends.
                if(cue.Under && (!cue.Stop || wasPlaying && cue.RampStart is not null)) {
                    playing[cue.Sound] = cue;
                }
                // A loop of no length only sets the volume, so what it carries on is still there.
                if(cue.Sound.IsInline && cue.LoopSeconds == 0) playing[cue.Sound] = started;
                if(!playing.ContainsKey(cue.Sound)) ended.Add(cue.Sound);
                bool isHeard = wasPlaying || !cue.Stop && !cue.Wait;
                canOverlap |= isHeard && !cue.Under && !(cue.Stop && !(cue.RampStart > 0));
                blocks.Add(cue);
                continue;
            }

            (string name, string text) = SplitAtColon(block[0]);
            if(text is null || !characters.TryGetValue(name, out Character character)) continue;

            used.Add(character);
            for(int j = 0; j < block.Count; j++) {
                if(ScriptComments.IsInDialog(block[j])) {
                    problems.Add(Error(numbers[j], ScriptComments.InDialog));
                }
            }
            block[0] = text;
            string words = string.Join('\n', block);
            string said = divisions.Expand(words, (index, message) => problems.Add(Error(
                numbers[words.AsSpan(0, index).Count('\n')],
                char.ToUpperInvariant(message[0]) + message[1..])));
            Dialog dialog = ParseWords(said, new Dialog(character, "", first + 1), numbers,
                                       problems);
            string written = CollapseBlanks(dialog.Text);
            // This comes last, as what a pronunciation puts there can have blanks in it too.
            string sent = CollapseBlanks(
                pronouncer.Apply(dialog.Text, dialog.Language, line => used.Add(line)));
            dialog = dialog with { Text = sent, Written = sent == written ? null : written };
            int length = dialog.RequestLength;
            // A mood that is the character's own default is reported on its own line.
            bool hasMood = Direction.IsMatch(dialog.Text) ||
                           (dialog.Mood is not null && dialog.Mood != character.Mood);
            if(hasMood && IsClone(character.Voice)) {
                problems.Add(Error(first + 1,
                    $"'{character.Name}' has a cloned voice, so this dialog can't have a mood. " +
                    $"{CloneMoodReason} Its first square brackets can still have a speed, " +
                    "tempo, pitch, pan, effect, volume, language, delay, pause and take."));
            }
            if(!HasWords(dialog.Text)) {
                problems.Add(Error(first + 1, "This dialog has no words to speak."));
            } else if(length > MaxRequestCharacters) {
                problems.Add(Error(first + 1,
                    $"This dialog has {length:N0} characters, including any moods. The limit is " +
                    $"{MaxRequestCharacters:N0}, so split it into several dialogs."));
            }
            if(!IsTempo(dialog.Tempo)) {
                string message = DescribeTempo(DialogTempos, dialog.Tempo);
                problems.Add(Error(first + 1, char.ToUpperInvariant(message[0]) + message[1..]));
            }
            if(!IsPitch(dialog.Pitch)) {
                string message = DescribePitch(DialogPitches, dialog.Pitch);
                problems.Add(Error(first + 1, char.ToUpperInvariant(message[0]) + message[1..]));
            }
            CheckDelay(dialog.Delay, first + 1);
            canOverlap = true;
            blocks.Add(dialog);
        }

        WarnOfLoneMoments(blocks, problems);
        IEnumerable<(string Name, int Line)> unused =
            characters.Values.Where(c => !used.Contains(c)).Select(c => (c.Name, c.Line))
                .Concat(sounds.Values.Where(s => !used.Contains(s)).Select(s => (s.Name, s.Line)))
                .Concat(pronunciations.Where(p => !used.Contains(p))
                                      .Select(p => (p.Word, p.Line)));
        foreach((string name, int line) in unused) {
            problems.Add(new Problem(Severity.Warning, line,
                                     $"'{name}' is never used in the script."));
        }
        return blocks;

        void CheckDelay(double delay, int line) {
            if(delay >= 0 || canOverlap) return;
            problems.Add(Error(line,
                "The delay can't be negative, because there is no dialog or sound before this " +
                "one to overlap."));
        }
    }


    // CHECK LINK
    // Adds an error if the title of a chapter is a link to a file. ScriptSource puts the chapter in
    // place of one that can be followed, so its words would be missing here.
    //
    static void CheckLink(string title, int line, List<Problem> problems) {
        if(ChapterLinks.Split(title) is string link) {
            problems.Add(Error(line, $"The chapter's file '{link}' isn't in the script yet."));
        } else if(ChapterLinks.IsMiswritten(title)) {
            problems.Add(Error(line, ChapterLinks.Miswritten));
        }
    }


    // CLEAN TITLE
    // Returns the title of the script without the number sign that the first line of the file can
    // have in front of it, as in "# The Visitor". A title can start with one that has no space
    // after it, which is part of it.
    //
    public static string CleanTitle(string line) {
        line = line.Trim();
        bool hasSign = line == "#" || line.StartsWith('#') && char.IsWhiteSpace(line[1]);
        return hasSign ? line[1..].Trim() : line;
    }


    // SIGNS OF
    // Returns the number signs that the heading of a chapter or a section starts with. One by
    // itself is for the title of the script.
    //
    public static string SignsOf(DivisionLevel level) {
        return level == DivisionLevel.Chapter ? "##" : "###";
    }


    // IS SIGNS
    // Returns whether the text is the number signs of a chapter or a section, and nothing else.
    //
    internal static bool IsSigns(string text) => text.Trim() is "##" or "###";


    // SPLIT DIVISION
    // Returns the level and the title of the heading of a chapter, as in "## The Storm", or of a
    // section, which has three of them. The title is empty if it has none. The level is None if it
    // has another number of them. Returns null if the line isn't a heading. A name can start with a
    // number sign too, as in "#1: Hi", so a heading has to have a space after it.
    //
    internal static (DivisionLevel Level, string Title)? SplitDivision(string line) {
        line = line.Trim();
        int count = line.AsSpan().IndexOfAnyExcept('#');
        if(count < 0) count = line.Length;
        if(count == 0 || count < line.Length && !char.IsWhiteSpace(line[count])) return null;
        DivisionLevel level = count switch {
            2 => DivisionLevel.Chapter,
            3 => DivisionLevel.Section,
            _ => DivisionLevel.None,
        };
        return (level, line[count..].Trim());
    }


    // DESCRIBE DIVISION MISTAKE
    // Returns what is wrong with a heading that SplitDivision found, as a sentence without a
    // capital letter, or null if nothing is.
    //
    internal static string DescribeDivisionMistake(DivisionLevel level, string title) {
        if(level == DivisionLevel.None) {
            return "a heading here starts with '##' for a chapter, or '###' for a section. One " +
                   "'#' is for the title of the script, on line 1.";
        }
        if(level == DivisionLevel.Section && ChapterLinks.HasLink(title)) {
            return ChapterLinks.InSection;
        }
        return title != "" ? null
            : level == DivisionLevel.Chapter ? "the chapter needs a title, as in '## The Storm'."
            : "the section needs a title, as in '### Midnight'.";
    }


    // IS DIVISION IN DIALOG
    // Returns whether a line of a dialog after its first was probably meant as a heading.
    //
    internal static bool IsDivisionInDialog(string line) {
        return SplitDivision(line) is (not DivisionLevel.None, not "");
    }


    // STARTS LIKE DIVISION
    // Returns whether the dialogs of a character with this name would be read as headings.
    //
    internal static bool StartsLikeDivision(string name) {
        return SplitDivision(name.Trim() + ":") is not null;
    }


    // What is wrong with such a name, after the name itself.
    internal const string NameOfDivision =
        "can't be a character's name, because a line that starts with '#' and a space is a " +
        "heading.";


    // WARN OF LONE MOMENTS
    // Adds a warning for each cue with loop=0 that does nothing, because its sound has no other
    // loop just before or after it.
    //
    static void WarnOfLoneMoments(List<Block> blocks, List<Problem> problems) {
        foreach(IGrouping<Sound, Cue> group in blocks.OfType<Cue>().GroupBy(cue => cue.Sound)) {
            List<Cue> cues = group.Where(cue => !cue.Wait).ToList();
            for(int i = 0; i < cues.Count; i++) {
                if(cues[i].LoopSeconds != 0) continue;
                // The fade of one that stops it can still be under way.
                bool hasBefore = i > 0 && (cues[i - 1].Loop || cues[i - 1] is
                                               { Stop: true, Under: true, RampStart: not null });
                bool hasAfter = i + 1 < cues.Count && cues[i + 1].Loop;
                if(hasBefore || hasAfter) continue;
                problems.Add(new Problem(Severity.Warning, cues[i].Line,
                    $"A loop of 0 seconds does nothing here, because it only sets the volume " +
                    $"between two loops of '{group.Key.Label}'."));
            }
        }
    }


    // IS CUE
    // Returns whether the line is a sound cue or a pause, and nothing else.
    //
    static bool IsCue(string line) {
        return line.StartsWith('{') && line.IndexOf('}') == line.Length - 1;
    }


    // IS PAUSE
    // Returns whether the first part of the braces of a cue makes it a pause.
    //
    internal static bool IsPause(string name) {
        return SplitPause(name) is not null;
    }


    // SPLIT PAUSE
    // Returns the word pause at the start of "name", in upper or lower case as it is written, and
    // the seconds after it, which are empty if there are none. Returns null if it isn't a pause.
    //
    internal static (string Word, string Seconds)? SplitPause(string name) {
        name = name.Trim();
        if(!name.StartsWith(PauseName, StringComparison.OrdinalIgnoreCase)) return null;
        string seconds = name[PauseName.Length..];
        if(seconds != "" && !char.IsWhiteSpace(seconds[0])) return null;
        return (name[..PauseName.Length], seconds.Trim());
    }


    // PARSE PAUSE
    // Reads what is in the braces of a pause: the word pause and how many seconds it lasts. Returns
    // the pause, which is only good if there were no mistakes.
    //
    static PauseCue ParsePause(string text, int line, List<Problem> problems) {
        string[] parts = TakeMark(text, line, problems).Split(';', StringSplitOptions.TrimEntries);
        foreach(string part in parts.Skip(1)) {
            problems.Add(Error(line, part == ""
                ? "There is a semicolon with no option after it."
                : $"'{part}' isn't a pause option. A pause has only a number of seconds, as in " +
                  "{pause 2.5}, and can have a bookmark, as in {pause 2.5; #mark}."));
        }
        string seconds = SplitPause(parts[0]).Value.Seconds;
        if(seconds == "") {
            problems.Add(Error(line, "A pause needs a number of seconds, as in {pause 2.5}."));
            return new PauseCue(0, line);
        }
        return new PauseCue(ParseNumber("seconds", seconds, 0, double.MaxValue, line, problems),
                            line);
    }


    // TAKE MARK
    // Returns what is in the braces of a cue without its bookmark. Adds a mistake if that isn't
    // last.
    //
    static string TakeMark(string text, int line, List<Problem> problems) {
        // What comes before the options is a name, whatever it is.
        string name = text.Split(';')[0];
        (string options, _, bool isLast) = SplitMark(text[name.Length..]);
        if(!isLast) problems.Add(Error(line, MarkNotLast));
        return name + options;
    }


    // PARSE INLINE
    // Reads a cue that has a sound of its own. If it has a name, adds it to "sounds", which has
    // those that are listed and those of the cues before. "shared" is the options of all the
    // sounds. Returns null if it has no sound that can be used.
    //
    static Cue ParseInline(InlineSound               inline,
                           int                       line,
                           Dictionary<string, Sound> sounds,
                           SharedOptions             shared,
                           List<Problem>             problems) {
        if(!SynthRecipe.IsRecipe(inline.Path)) {
            problems.Add(Error(line, InlineSound.NotARecipe));
            return null;
        }
        // Without its bracket, there is no telling what the last brace was for.
        if(!inline.IsClosed && inline.Path.EndsWith(']')) {
            problems.Add(Error(line, "The brace isn't closed."));
        }
        Sound sound = ParseSound(inline.Name, inline.Path, line, shared, problems) with {
            IsInline = true,
        };
        if(inline.Name != "") {
            CheckSoundName(inline.Name, line, problems);
            if(!sounds.TryAdd(inline.Name, sound)) {
                problems.Add(Error(line,
                    $"There is already a sound called '{inline.Name}', on line " +
                    $"{sounds[inline.Name].Line}. Each needs a name of its own."));
            }
        }
        string options = inline.Settings is null ? "" : ";" + inline.Settings;
        if(CommaBeforeSetting.IsMatch(options)) {
            problems.Add(Error(line, "Use a semicolon, not a comma, before each setting."));
            return null;
        }
        Cue cue = ParseCueOptions(TakeMark(options, line, problems), line, sound, problems);
        if(cue.Stop || cue.Wait) problems.Add(Error(line, InlineSound.StartsIt));
        return cue;
    }


    // PARSE CUE
    // Reads what is in the braces of a cue: the name of a sound, then options in any order.
    // "laterNames" has the names that are given in cues, anywhere in the script. Returns null if
    // there is no such sound.
    //
    static Cue ParseCue(string                    text,
                        int                       line,
                        Dictionary<string, Sound> sounds,
                        HashSet<string>           laterNames,
                        List<Problem>             problems) {
        text = TakeMark(text, line, problems);
        string[] parts = text.Split(';', StringSplitOptions.TrimEntries);
        if(CommaBeforeSetting.IsMatch(text)) {
            problems.Add(Error(line, "Use a semicolon, not a comma, before each setting."));
            return null;
        }
        if(!sounds.TryGetValue(parts[0], out Sound sound)) {
            problems.Add(Error(line, parts[0] == ""
                ? "The braces have no sound in them."
                : laterNames.Contains(parts[0]) ? InlineSound.DescribeUse(
                      parts[0], isPlaying: false, hasEnded: false, isStopOrWait: false,
                      isLoop: false, canCarryOn: false)
                : $"'{parts[0]}' isn't listed in Sounds."));
            return null;
        }
        return ParseCueOptions(text[text.Split(';')[0].Length..], line, sound, problems);
    }


    // PARSE CUE OPTIONS
    // Reads the options of a cue, each after a semicolon.
    //
    static Cue ParseCueOptions(string text, int line, Sound sound, List<Problem> problems) {
        var cue = new Cue(sound, line);
        var seen = new HashSet<string>();
        foreach(string part in text.Split(';', StringSplitOptions.TrimEntries).Skip(1)) {
            string[] setting = part.Split('=', 2, StringSplitOptions.TrimEntries);
            string key = setting[0].ToLowerInvariant();
            string value = setting.Length == 2 ? setting[1] : null;
            if(!seen.Add(key)) {
                problems.Add(Error(line, $"'{key}' is given more than once."));
            } else if(key == "stop" && value is null) {
                cue = cue with { Stop = true };
            } else if(key == "wait" && value is null) {
                cue = cue with { Wait = true };
            } else if(key == "under" && value is null) {
                cue = cue with { Under = true };
            } else if(key == "loop") {
                cue = cue with {
                    Loop        = true,
                    LoopSeconds = value is null ? null : ParseNumber(
                        key, value, 0, double.MaxValue, line, problems),
                };
            } else if(key is "ramp-start" or "ramp-end" && value is not null) {
                double ramp = ParseNumber(key, value, 0, double.MaxValue, line, problems);
                cue = key == "ramp-start" ? cue with { RampStart = ramp }
                                          : cue with { RampEnd = ramp };
            } else if(key == "delay" && value is not null) {
                cue = cue with {
                    Delay = ParseNumber(key, value, double.MinValue, double.MaxValue, line,
                                        problems),
                };
            } else if(key == "pause" && value is not null) {
                cue = cue with {
                    Pause = ParseNumber(key, value, 0, double.MaxValue, line, problems),
                };
            } else if(key == "volume" && value is not null) {
                double volume = ParseNumber(key, value, 0, MaxVolume, line, problems);
                cue = cue with { Volume = sound.Volume * volume / 100 };
            } else if(key == "tempo" && value is not null) {
                cue = cue with { Tempo = sound.Tempo * ParseTempo(value, line, problems) };
            } else if(key == "pitch" && value is not null) {
                cue = cue with { Pitch = sound.Pitch + ParsePitch(value, line, problems) };
            } else if(key == "pan" && value is not null) {
                cue = cue with { Pan = ParsePan(value, line, problems) };
            } else if(key == "effect" && value is not null) {
                cue = cue with { Effect = ParseEffect(value, line, problems) };
            } else if(part == "") {
                problems.Add(Error(line, "There is a semicolon with no option after it."));
            } else {
                problems.Add(Error(line,
                    $"'{part}' isn't a cue option. They are under, loop, loop=seconds, " +
                    "volume=number, tempo=number, pitch=number, pan=number, " +
                    "effect=name, ramp-start=seconds, ramp-end=seconds, delay=seconds, " +
                    "pause=seconds, stop, wait and #mark."));
            }
        }

        string mistake = DescribeRampMistake(cue.Stop, cue.Loop, cue.LoopSeconds, cue.RampStart,
                                             cue.RampEnd);
        if(cue.Wait && seen.Count > 1) {
            problems.Add(Error(line, "A cue that waits for a sound can't have other options."));
        } else if(cue.Stop && seen.Except(["stop", "under", "ramp-start", "ramp-end"]).Any()) {
            problems.Add(Error(line, "A cue that stops a sound can't have other options, except " +
                                     "ramp-start and under."));
        } else if(cue.LoopSeconds == 0 && seen.Overlaps(["tempo", "pitch", "pan", "effect",
                                                         "delay", "pause"])) {
            problems.Add(Error(line, char.ToUpperInvariant(MomentHasNone[0]) +
                                     MomentHasNone[1..]));
        } else if(mistake is not null) {
            problems.Add(Error(line, char.ToUpperInvariant(mistake[0]) + mistake[1..]));
        } else if(cue.Under && seen.Contains("pause")) {
            problems.Add(Error(line, char.ToUpperInvariant(UnderHasNoPause[0]) +
                                     UnderHasNoPause[1..]));
        } else if(cue.Loop && cue.LoopSeconds is null && !cue.Under) {
            problems.Add(Error(line,
                "This would loop forever. Give it a number of seconds, as in loop=5, or add " +
                "'under' to play it under the script."));
        }
        // If the sound's own are too much already, that has been reported.
        if(IsTempo(sound.Tempo) && !IsTempo(cue.Tempo)) {
            string message = DescribeTempo(CueTempos, cue.Tempo);
            problems.Add(Error(line, char.ToUpperInvariant(message[0]) + message[1..]));
        }
        if(IsPitch(sound.Pitch) && !IsPitch(cue.Pitch)) {
            string message = DescribePitch(CuePitches, cue.Pitch);
            problems.Add(Error(line, char.ToUpperInvariant(message[0]) + message[1..]));
        }
        return cue;
    }


    // What is wrong with anything but a volume on a loop that only sets that.
    internal const string MomentHasNone =
        "a loop of 0 seconds can't have a tempo, a pitch, a pan, an effect, a delay or a pause. " +
        "It only sets the volume of the loop beside it.";

    // What is wrong with a pause after a sound that the script doesn't wait for.
    internal const string UnderHasNoPause =
        "a sound under the script can't have a pause, because the script doesn't wait for it. " +
        "For silence before the script goes on, add a pause of its own, as in {pause 2}.";


    // DESCRIBE RAMP MISTAKE
    // Returns what is wrong with the ramps of a cue, as a sentence without a capital letter, or
    // null if nothing is. The times are in seconds, and null if they aren't given.
    //
    internal static string DescribeRampMistake(bool stop, bool loop, double? loopSeconds,
                                               double? rampStart, double? rampEnd) {
        if(stop) {
            return rampEnd is null ? null
                : "a cue that stops a sound can't have a ramp-end. Use ramp-start, as the ramp " +
                  "comes after the cue.";
        }
        double ramps = (rampStart ?? 0) + (rampEnd ?? 0);
        // A length or a ramp below 0 is a mistake of its own.
        if(!loop || loopSeconds is not double seconds || seconds < 0) return null;
        if(!(ramps > seconds)) return null;
        return seconds == 0
            ? "a loop of 0 seconds has no time for a ramp. Put it on the loop before or after."
            : string.Create(CultureInfo.InvariantCulture,
                            $"the ramps take {ramps} seconds, but the loop only {seconds}.");
    }


    // PARSE WORDS
    // Reads the lines of a dialog without its character's name into "dialog", which has no words
    // yet. "numbers" are the numbers of those lines in the file, which needn't follow on, as
    // comments can be between them. The first pair of square brackets can have every kind of
    // direction, and the others only a mood. The Mood of what is returned is how it starts, and the
    // moods that come later stay among the words, for TaskAGI to find there.
    //
    static Dialog ParseWords(string             text,
                             Dialog             dialog,
                             IReadOnlyList<int> numbers,
                             List<Problem>      problems) {
        // This leaves only the brackets that aren't in pairs, without moving anything.
        string[] lines = Direction.Replace(text, " ${text} ").Split('\n');
        bool isPaired = true;
        for(int i = 0; i < lines.Length; i++) {
            int stray = lines[i].IndexOfAny(['[', ']']);
            if(stray < 0) continue;
            isPaired = false;
            problems.Add(Error(numbers[i], lines[i][stray] == '['
                ? "The square bracket isn't closed."
                : "This square bracket closes nothing. Put a '[' before the directions."));
        }
        Match first = Direction.Match(text);
        if(!isPaired || !first.Success) return dialog with { Text = JoinLines(text) };

        dialog = ParseDirections(first.Groups["text"].Value.Replace('\n', ' '), LineAt(first.Index),
                                 dialog, problems, out string mood);
        int end = first.Index + first.Length;
        string before = text[..first.Index];
        bool isAtStart = before.Trim() == "";
        if(mood is null && isAtStart) {
            // It can be in brackets of its own after the settings, as any other mood can.
            Match next = Direction.Match(text, end);
            if(next.Success && text[end..next.Index].Trim() == "" &&
               IsNoMood(next.Groups["text"].Value)) {
                mood = next.Groups["text"].Value;
                end = next.Index + next.Length;
            }
        }
        bool isNone = mood is not null && IsNoMood(mood);
        if(isNone) {
            mood = null;
            if(!isAtStart) problems.Add(Error(LineAt(first.Index), MisplacedNone));
        }
        string after = Direction.Replace(text[end..], match => {
            string later = match.Groups["text"].Value.Replace('\n', ' ').Trim();
            int line = LineAt(end + match.Index);
            if(IsNoMood(later)) {
                problems.Add(Error(line, MisplacedNone));
                return match.Value;
            }
            if(IsOnlyMood(later)) return $"[{ParseMood(later, line, problems)}]";
            problems.Add(Error(line, later == ""
                ? "The square brackets have no mood in them."
                : IsMark(later) ? MisplacedMark
                : "Only the first square brackets in a dialog can have a speed, tempo, pitch, " +
                  "pan, effect, volume, language, delay, pause or take. The others can only have " +
                  "a mood."));
            return match.Value;
        });
        if(!isAtStart) {
            return dialog with { Text = JoinLines(JoinAround(before, mood, after)) };
        }

        // A mood straight after the settings replaces the character's, as one among them would.
        string words = JoinLines(after);
        if(mood is not null || isNone || words.StartsWith('[')) {
            dialog = dialog with { Mood = mood };
        }
        return dialog with { Text = words };

        int LineAt(int index) => numbers[text.AsSpan(0, index).Count('\n')];
    }


    // What is wrong with no mood after words that may have had one.
    internal const string MisplacedNone =
        "'[none]' can only be at the start of a dialog, as a voice can't be told to stop " +
        "following a mood. Start a new dialog with it instead.";


    // What is wrong with a bookmark in square brackets that aren't the first.
    internal const string MisplacedMark =
        "'[#mark]' is a bookmark, not a mood. It can only go in the first square brackets of a " +
        "dialog, after a semicolon if there is anything before it.";


    // JOIN LINES
    // Returns the lines with spaces between them instead.
    //
    static string JoinLines(string text) {
        return string.Join(' ', text.Split('\n', StringSplitOptions.TrimEntries |
                                                 StringSplitOptions.RemoveEmptyEntries));
    }


    // COLLAPSE BLANKS
    // Returns the text with one space in place of each run of spaces and tabs. They make no
    // difference to how it is said, but speech is kept under exactly what TaskAGI is sent, so one
    // more would have it generated, and paid for, again. Other kinds of space, such as those that
    // don't break, are left as they are, because they are there on purpose.
    //
    static string CollapseBlanks(string text) {
        // Nearly every dialog is like this, and looking is much quicker.
        if(!text.Contains("  ") && !text.Contains('\t')) return text;
        return Regex.Replace(text, @"[ \t]+", " ");
    }


    // JOIN AROUND
    // Returns the words before and after a pair of square brackets with only the mood left in them.
    // If that is null or empty, the brackets go too, and if they were at the end or the start of a
    // line, the new line stays, so that the words are on the same lines as before.
    //
    internal static string JoinAround(string before, string mood, string after) {
        if(!string.IsNullOrEmpty(mood)) return $"{before}[{mood}]{after}";
        bool isNewLine = before[before.TrimEnd().Length..].Contains('\n') ||
                         after[..(after.Length - after.TrimStart().Length)].Contains('\n');
        return before.TrimEnd() + (isNewLine ? "\n" : " ") + after.TrimStart();
    }


    // HAS WORDS
    // Returns whether the text of a dialog has anything to speak apart from its moods.
    //
    internal static bool HasWords(string text) {
        return Direction.Replace(text, " ").EnumerateRunes().Any(Rune.IsLetterOrDigit);
    }


    // PARSE DIRECTIONS
    // Reads what is in the first square brackets of a dialog: a mood, then settings in any order.
    // Returns the dialog with the settings in place of its character's defaults. The mood is null
    // if there is none.
    //
    static Dialog ParseDirections(string        text,
                                  int           line,
                                  Dialog        dialog,
                                  List<Problem> problems,
                                  out string    mood) {
        mood = null;
        if(text.Trim() == "") {
            problems.Add(Error(line, "The square brackets have no directions in them."));
            return dialog;
        }
        (text, string markName, bool isLast) = SplitMark(text);
        if(!isLast) {
            problems.Add(Error(line, MarkNotLast));
            return dialog;
        }
        if(markName is not null && text.Trim() == "") return dialog;
        if(CommaBeforeSetting.IsMatch(text)) {
            problems.Add(Error(line, "Use a semicolon, not a comma, before each setting."));
            return dialog;
        }

        string[] parts = text.Split(';', StringSplitOptions.TrimEntries);
        bool hasMood = parts[0] != "" && !parts[0].Contains('=');
        if(hasMood) mood = ParseMood(parts[0], line, problems);

        var seen = new HashSet<string>();
        foreach(string part in parts.Skip(hasMood ? 1 : 0)) {
            string[] setting = part.Split('=', 2, StringSplitOptions.TrimEntries);
            string key = setting[0].ToLowerInvariant();
            if(part == "") {
                problems.Add(Error(line, "There is a semicolon without a direction on each side."));
            } else if(setting.Length < 2 ||
                      key is not ("speed" or "tempo" or "pitch" or "pan" or "effect" or
                                  "volume" or "language" or "delay" or "pause" or "take")) {
                problems.Add(Error(line,
                    $"'{part}' isn't a direction. They are a mood, which comes first, " +
                    "speed=number, tempo=number, pitch=number, pan=number, effect=name, " +
                    "volume=number, language=code, delay=seconds, pause=seconds, " +
                    "take=number and #mark."));
            } else if(!seen.Add(key)) {
                problems.Add(Error(line, $"'{key}' is given more than once."));
            } else if(key == "speed") {
                dialog = dialog with {
                    Speed = ParseNumber(key, setting[1], 0.5, 1.5, line, problems),
                };
            } else if(key == "tempo") {
                double tempo = ParseTempo(setting[1], line, problems);
                dialog = dialog with { Tempo = dialog.Character.Tempo * tempo };
            } else if(key == "pitch") {
                double pitch = ParsePitch(setting[1], line, problems);
                dialog = dialog with { Pitch = dialog.Character.Pitch + pitch };
            } else if(key == "pan") {
                dialog = dialog with { Pan = ParsePan(setting[1], line, problems) };
            } else if(key == "effect") {
                dialog = dialog with { Effect = ParseEffect(setting[1], line, problems) };
            } else if(key == "volume") {
                double volume = ParseNumber(key, setting[1], 0, MaxVolume, line, problems);
                dialog = dialog with { Volume = dialog.Character.Volume * volume / 100 };
            } else if(key == "language") {
                dialog = dialog with { Language = ParseLanguage(setting[1], line, problems) };
            } else if(key == "take") {
                int? take = ReadTake(setting[1]);
                if(take is null) {
                    problems.Add(Error(line, $"The {TakeRange}, not '{setting[1]}'."));
                }
                dialog = dialog with { Take = take ?? 1 };
            } else if(key == "delay") {
                dialog = dialog with {
                    Delay = ParseNumber(key, setting[1], double.MinValue, double.MaxValue, line,
                                        problems),
                };
            } else {
                dialog = dialog with {
                    Pause = ParseNumber(key, setting[1], 0, double.MaxValue, line, problems),
                };
            }
        }
        return dialog;
    }


    // CHECK DIALOG LINE
    // Checks one line of a block in the Script section. "isFirst" is whether it starts the block,
    // and "isAlone" whether it is the whole block. "isNameCommented" is whether a comment before it
    // in the block names a character, which was probably its first line.
    //
    static void CheckDialogLine(string                        line,
                                int                           lineNumber,
                                bool                          isFirst,
                                bool                          isAlone,
                                Dictionary<string, Character> characters,
                                List<Problem>                 problems,
                                bool                          isNameCommented) {
        if(line.IndexOfAny(['{', '}']) >= 0 && !(isAlone && IsCue(line))) {
            problems.Add(Error(lineNumber, isAlone && line[0] == '{' && !line.Contains('}')
                ? "The brace isn't closed."
                : "A sound cue in braces must be on a line of its own."));
        }

        (string name, string text) = SplitAtColon(line);
        bool startsWithCharacter = text is not null && characters.ContainsKey(name);
        if(!isFirst && startsWithCharacter) {
            problems.Add(Error(lineNumber,
                $"A new dialog for '{name}' needs a blank line before it."));
        } else if(isFirst && !startsWithCharacter && IsAnyHeading(line)) {
            problems.Add(Error(lineNumber,
                $"The '{line}' section is repeated or out of order."));
        } else if(isFirst && ChapterLinks.SplitBack(line) is not null) {
            problems.Add(Error(lineNumber, ChapterLinks.Misplaced));
        } else if(isFirst && !startsWithCharacter && !line.StartsWith('{')) {
            problems.Add(Error(lineNumber, isNameCommented ? ScriptComments.NameCommented
                : "This doesn't start with the name of a character listed in Voices and a " +
                  "colon. Has its dialog been ended by a stray blank line, or by a sound or a " +
                  "heading?"));
        }
    }


    // SPLIT AT COLON
    // Returns the parts of the line before and after its first colon, without the spaces around
    // them. The second is null if there is no colon.
    //
    internal static (string Before, string After) SplitAtColon(string line) {
        int colon = line.IndexOf(':');
        return colon < 0 ? (line, null) : (line[..colon].Trim(), line[(colon + 1)..].Trim());
    }


    // IS HEADING
    // The heading can be in upper or lower case.
    //
    internal static bool IsHeading(string line, string heading) {
        return line.Equals(heading, StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsAnyHeading(string line) {
        return Headings.Any(heading => IsHeading(line, heading));
    }

    static Problem Error(int line, string message) {
        return new Problem(Severity.Error, line, message);
    }
}
