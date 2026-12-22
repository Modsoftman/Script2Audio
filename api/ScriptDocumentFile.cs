// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Turns a script file into a ScriptDocument, and back. Reading is forgiving, so that a file
// with mistakes in it can be opened and put right: what it doesn't recognize, it keeps. What is
// written is laid out as in docs/SCRIPT_FORMAT.md, with a blank line between blocks.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;


// SCRIPT DOCUMENT FILE
// Reads and writes the bytes of script files.
//
public static class ScriptDocumentFile {
    // A whole entry that is a sound cue, even if it has no name or closing brace yet.
    static readonly Regex Cue = new Regex(@"^\s*\{([^{}:;\[\]\n]*)(;[^{}\n]*)?\}?\s*$");

    // The settings that can be in the directions of a dialog.
    static readonly string[] DirectionNames =
        ["speed", "tempo", "pitch", "volume", "language", "delay", "pause", "take"];

    // Names that a block of text might start with. Anything longer is probably a sentence with
    // a colon in it, after a stray blank line.
    static readonly Regex LikelyName =
        new Regex(@"^[^\s,;!?""\[\]{}]+( [^\s,;!?""\[\]{}]+){0,3}$");


    // READ
    // Returns the document in "file", the bytes of a script file. Characters who speak and
    // sounds that are cued, but aren't listed, are added to the lists, without a voice or a
    // path. Throws if the file isn't valid UTF-8.
    //
    public static ScriptDocument Read(byte[] file) {
        var problems = new List<Problem>();
        List<string> lines = ScriptParser.DecodeLines(file, problems);
        if(lines is null) throw new InvalidDataException(problems[0].ToString());

        var document = new ScriptDocument {
            NewLine          = file.AsSpan().IndexOf("\r\n"u8) >= 0 ? "\r\n" : "\n",
            HasByteOrderMark = file.AsSpan().StartsWith(Encoding.UTF8.Preamble),
        };
        bool hasTitle = !ScriptParser.IsAnyHeading(lines[0]);
        if(hasTitle) document.Title = lines[0];

        // The lists have to be complete before the script is read, so collect its blocks first.
        // Text that comes before any heading is treated as part of the script.
        string section = "Script";
        var blocks = new List<List<string>>();
        int start = hasTitle ? 1 : 0;

        // The options can only come straight after the title. Anywhere else they are a mistake to
        // keep.
        int second = lines.FindIndex(start, line => line != "");
        if(hasTitle && second > 0 && IsOptionsLine(lines[second])) {
            document.Options.Text = lines[second];
            document.Options.Finish();
            start = second + 1;
        }
        for(int i = start; i < lines.Count; i++) {
            if(lines[i] == "") continue;
            if(ScriptParser.IsAnyHeading(lines[i])) {
                section = lines[i];
            } else if(ScriptParser.IsHeading(section, "Details")) {
                document.Details.Add(new DetailEntry { Text = lines[i] });
            } else if(ScriptParser.IsHeading(section, "Voices") && IsOptionsLine(lines[i]) &&
                      document.Voices.Count == 0 && document.VoiceOptions.Text == "") {
                document.VoiceOptions.Text = lines[i];
                document.VoiceOptions.Finish();
            } else if(ScriptParser.IsHeading(section, "Voices")) {
                document.Voices.Add(new VoiceEntry { Text = lines[i] });
            } else if(ScriptParser.IsHeading(section, "Sounds") && IsOptionsLine(lines[i]) &&
                      document.Sounds.Count == 0 && document.SoundOptions.Text == "") {
                document.SoundOptions.Text = lines[i];
                document.SoundOptions.Finish();
            } else if(ScriptParser.IsHeading(section, "Sounds")) {
                document.Sounds.Add(new SoundEntry { Text = lines[i] });
            } else if(ScriptParser.IsHeading(section, "Pronunciations")) {
                document.Pronunciations.Add(new PronunciationEntry { Text = lines[i] });
            } else {
                int first = i;
                // Nothing else can be in a block with a heading, so what is under it is another.
                bool isDivision =
                    ScriptParser.SplitDivision(lines[i]) is (not DivisionLevel.None, _);
                while(!isDivision && i + 1 < lines.Count && lines[i + 1] != "") i++;
                blocks.Add(lines.GetRange(first, i - first + 1));
            }
        }
        foreach(List<string> block in blocks) {
            document.Entries.Add(new ScriptEntry(document, string.Join('\n', block)));
        }
        foreach(ScriptEntry entry in document.Entries) entry.Finish();
        document.AddMissing();
        return document;
    }


    // IS OPTIONS LINE
    // Returns whether "line" is the options of the script or of a section, if it is where those go:
    // something in square brackets, even if they aren't closed.
    //
    static bool IsOptionsLine(string line) {
        int close = line.IndexOf(']');
        return line.StartsWith('[') && (close < 0 || close == line.Length - 1);
    }


    // READ OPTIONS
    // Sets everything in "entry" from "line", the one under the title or the heading of a
    // section. The brackets can be missing while it is typed.
    //
    internal static void ReadOptions(string line, OptionsEntry entry) {
        line = line.Replace('\n', ' ').Trim();
        if(line.StartsWith('[')) line = line[1..];
        if(line.EndsWith(']')) line = line[..^1];

        // Nothing comes before the options here, as a voice does in its section.
        Options options = Options.Read(";" + line);
        entry.Tempo = options.Take("tempo");
        if(entry is VoiceOptionsEntry voices) voices.Pitch = options.Take("pitch");
        entry.Volume = options.Take("volume");
        entry.Unrecognized = options.Rest;
    }


    // READ DETAIL
    // Sets everything in "entry" from "line", a line of the Details section. The value is all that
    // comes after the colon, semicolons and all.
    //
    internal static void ReadDetail(string line, DetailEntry entry) {
        (string field, string value) = ScriptParser.SplitAtColon(OneLine(line));
        entry.Field = field;
        entry.Value = value ?? "";
    }


    // READ VOICE
    // Sets everything in "voice" from "line", a line of the Voices section.
    //
    internal static void ReadVoice(string line, VoiceEntry voice) {
        (string name, string entry) = ScriptParser.SplitAtColon(line.Trim());
        entry ??= "";
        int bracket = entry.IndexOf('[');
        string mood = bracket < 0 ? "" : entry[(bracket + 1)..];
        if(mood.EndsWith(']')) mood = mood[..^1];

        Options options = Options.Read(bracket < 0 ? entry : entry[..bracket],
                                       "speed", "tempo", "pitch", "volume", "language");
        voice.Name = name;
        voice.Voice = options.First;
        voice.Speed = options.Take("speed");
        voice.Tempo = options.Take("tempo");
        voice.Pitch = options.Take("pitch");
        voice.Volume = options.Take("volume");
        voice.Language = options.Take("language");
        voice.Mood = mood.Trim();
        voice.Unrecognized = options.Rest;
    }


    // READ SOUND
    // Sets everything in "sound" from "line", a line of the Sounds section.
    //
    internal static void ReadSound(string line, SoundEntry sound) {
        (string name, string entry) = ScriptParser.SplitAtColon(line.Trim());
        Options options = Options.Read(entry ?? "", "tempo", "volume", "trim-start", "trim-end");
        sound.Name = name;
        sound.Path = options.First;
        sound.Tempo = options.Take("tempo");
        sound.Volume = options.Take("volume");
        sound.TrimStart = options.Take("trim-start");
        sound.TrimEnd = options.Take("trim-end");
        sound.Unrecognized = options.Rest;
    }


    // READ PRONUNCIATION
    // Sets everything in "entry" from "line", a line of the Pronunciations section.
    //
    internal static void ReadPronunciation(string line, PronunciationEntry entry) {
        (string word, string rest) = ScriptParser.SplitAtColon(line.Trim());
        Options options = Options.Read(rest ?? "", "language");
        entry.Word = word;
        entry.Replacement = options.First;
        entry.MatchCase = options.TakeFlag(ScriptParser.MatchCaseOption);
        entry.Language = options.Take("language");
        entry.Unrecognized = options.Rest;
    }


    // READ ENTRY
    // Sets everything in "entry" from "text", one block of the Script section. A speaker or sound
    // that isn't listed in "document" is made, but not added to it.
    //
    internal static void ReadEntry(string text, ScriptEntry entry, ScriptDocument document) {
        // This comes first, because a title can have a colon in it. Text with too many number signs
        // isn't a heading, but doesn't start with a character's name either.
        string start = text.TrimStart().Split('\n')[0];
        (DivisionLevel Level, string Title)? division = ScriptParser.SplitDivision(start);
        entry.Level = division?.Level ?? DivisionLevel.None;
        entry.Title = entry.IsDivision ? OneLine(text.TrimStart().TrimStart('#')) : "";

        // The same cue is kept while it is typed, so that the GUI's controls for it are too.
        Match match = Cue.Match(text);
        SoundCue cue = match.Success ? entry.Cue ?? new SoundCue() : null;
        string bookmark = cue is null ? null : ReadCue(match, cue, document);
        entry.Cue = cue;

        (string name, string firstWords) = ScriptParser.SplitAtColon(start);
        VoiceEntry speaker = document.FindVoice(name);
        if(firstWords is null || name == "" || division is not null) {
            speaker = null;
        } else if(speaker is null && LikelyName.IsMatch(name)) {
            // While the rest of the entry is typed, keep the one made before.
            bool isSame = entry.Speaker is not null && SameName(entry.Speaker.Name, name);
            speaker = isSame ? entry.Speaker : new VoiceEntry { Name = name };
        }
        entry.SetSpeaker(speaker);

        string directions = "", words = entry.IsDialog ? text : "";
        if(speaker is not null) {
            (directions, words) = SplitDirections(text[(text.IndexOf(':') + 1)..]);
        }
        bookmark = ReadDirections(directions, entry) ?? bookmark;
        entry.IsMarked = bookmark is not null;
        entry.BookmarkName = bookmark ?? "";
        entry.Words = words.Trim();
    }


    // SPLIT DIRECTIONS
    // Divides "text", a dialog without its character's name, into the directions for the whole of
    // it, without their brackets, and the words, with any other moods still among them. Settings
    // mean the same wherever the first brackets are, so they are taken out from among the words.
    // What isn't recognized there stays where it is, and so do brackets that aren't closed.
    //
    static (string Directions, string Words) SplitDirections(string text) {
        Match first = ScriptParser.Direction.Match(text);
        if(!first.Success) return ("", text);
        string before = text[..first.Index], after = text[(first.Index + first.Length)..];
        string directions = first.Groups["text"].Value;
        Options options = Options.Read(ScriptParser.SplitMark(directions).Options, DirectionNames);
        bool hasMood = options.First != "" && !options.First.Contains('=');

        if(before.Trim() == "") {
            // If the mood is in brackets of its own after the settings, it belongs with them.
            Match next = ScriptParser.Direction.Match(after);
            if(hasMood || !next.Success || after[..next.Index].Trim() != "" ||
               !ScriptParser.IsOnlyMood(next.Groups["text"].Value)) {
                return (directions, after);
            }
            return ($"{next.Groups["text"].Value}; {directions}",
                    after[(next.Index + next.Length)..]);
        }

        if(ScriptParser.IsOnlyMood(directions)) return ("", text);
        foreach(string name in DirectionNames) options.Take(name);
        if(options.Rest != "" || options.First != "" && !hasMood) return ("", text);
        return (hasMood ? directions[(directions.IndexOf(';') + 1)..] : directions,
                ScriptParser.JoinAround(before, options.First, after));
    }


    // READ DIRECTIONS
    // Sets the directions of "entry" from "text", as SplitDirections returns them, apart from its
    // bookmark. Returns the name of that, which can be empty, or null if it has none.
    //
    static string ReadDirections(string text, ScriptEntry entry) {
        (text, string bookmark, _) = ScriptParser.SplitMark(text.Replace('\n', ' '));
        Options options = Options.Read(text, DirectionNames);
        // A misspelled setting isn't a mood.
        bool isMood = !options.First.Contains('=');
        entry.Mood = isMood ? options.First : "";
        entry.Speed = options.Take("speed");
        entry.Tempo = options.Take("tempo");
        entry.Pitch = options.Take("pitch");
        entry.Volume = options.Take("volume");
        entry.Language = options.Take("language");
        entry.Delay = options.Take("delay");
        entry.Pause = options.Take("pause");
        entry.Take = options.Take("take");
        entry.Unrecognized = isMood || options.Rest == ""
            ? (isMood ? options.Rest : options.First)
            : $"{options.First}; {options.Rest}";
        return bookmark;
    }


    // READ CUE
    // Sets everything in "cue" from "match", which is what Cue found. Its sound is a new one if
    // "document" doesn't list it, or if it is a pause. A pause has only its seconds, which come
    // straight after the word pause, so none of its options are recognized, and nor are seconds
    // in anything else. Returns the name of its bookmark, as ReadDirections does, because that is
    // the entry's and not the cue's.
    //
    static string ReadCue(Match match, SoundCue cue, ScriptDocument document) {
        (string text, string bookmark, _) = ScriptParser.SplitMark(match.Groups[2].Value);
        Options options = Options.Read(text);
        string name = match.Groups[1].Value.Trim();
        (string Word, string Seconds)? pause = ScriptParser.SplitPause(name);
        bool isPause = pause is not null;
        string loopSeconds = isPause ? "" : options.Take("loop");
        cue.Sound = isPause ? new SoundEntry { Name = pause.Value.Word }
                            : (name == "" ? null : document.FindSound(name)) ??
                              new SoundEntry { Name = name };
        cue.Seconds = isPause ? pause.Value.Seconds : "";
        cue.Stop = !isPause && options.TakeFlag("stop");
        cue.Wait = !isPause && options.TakeFlag("wait");
        cue.Under = !isPause && options.TakeFlag("under");
        cue.Loop = !isPause && (loopSeconds != "" || options.TakeFlag("loop"));
        cue.LoopSeconds = loopSeconds;
        cue.Volume = isPause ? "" : options.Take("volume");
        cue.RampStart = isPause ? "" : options.Take("ramp-start");
        cue.RampEnd = isPause ? "" : options.Take("ramp-end");
        cue.Unrecognized = options.Rest;
        return bookmark;
    }


    // WRITE
    // Returns "document" as the bytes of a script file. Entries with nothing in them are left
    // out. ScriptDocumentChecker finds the values that can't be written without being read back
    // as something else.
    //
    public static byte[] Write(ScriptDocument document) {
        var blocks = new List<string>();
        string details = WriteLines(document.Details.Select(WriteDetail));
        if(details != "") blocks.AddRange(["Details", details]);
        blocks.AddRange([WriteLines(["Voices", WriteOptionsLine(document.VoiceOptions)]),
                         WriteLines(document.Voices.Select(WriteVoice))]);
        string soundOptions = WriteOptionsLine(document.SoundOptions);
        string sounds = WriteLines(document.Sounds.Select(WriteSound));
        if(soundOptions != "" || sounds != "") {
            blocks.AddRange([WriteLines(["Sounds", soundOptions]), sounds]);
        }
        string pronunciations = WriteLines(document.Pronunciations.Select(WritePronunciation));
        if(pronunciations != "") blocks.AddRange(["Pronunciations", pronunciations]);
        blocks.Add("Script");
        blocks.AddRange(document.Entries.Select(WriteEntry));

        // Line 1 is the title's, even if it is missing.
        string options = WriteOptionsLine(document.Options);
        if(options != "") options += "\n";
        string text = OneLine(document.Title) + "\n" + options + "\n" +
                      string.Join("\n\n", blocks.Where(block => block != "")) + "\n";
        byte[] bytes = Encoding.UTF8.GetBytes(text.Replace("\n", document.NewLine));
        return document.HasByteOrderMark ? [.. Encoding.UTF8.Preamble, .. bytes] : bytes;
    }


    // WRITE SOME
    // Returns a script file with only the entries of "document" that "include" returns true for,
    // from any section, and the numbers of the lines that those start on. If there is no title that
    // can be used, the file has another. An option of the script, or of a whole section, is left
    // out if it has a mistake or isn't recognized. The details are always left out, as they can't
    // be heard.
    //
    internal static (byte[] File, SortedList<int, TextEntry> Lines) WriteSome(
        ScriptDocument document, Func<TextEntry, bool> include) {
        static string WriteGood<T>(T options) where T: OptionsEntry, new() {
            var good = new T();
            CopyGood(options, good);
            return WriteOptionsLine(good);
        }
        string title = OneLine(document.Title);
        bool isGood = ScriptParser.CleanTitle(title) != "" && !ScriptParser.IsAnyHeading(title);
        var lines = new List<string> { isGood ? title : "Untitled", WriteGood(document.Options) };
        var starts = new SortedList<int, TextEntry>();
        void Add(TextEntry entry, string text) {
            if(text == "" || !include(entry)) return;
            starts.Add(lines.Count + 1, entry);
            lines.AddRange(text.Split('\n'));
        }
        lines.AddRange(["Voices", WriteGood(document.VoiceOptions)]);
        foreach(VoiceEntry voice in document.Voices) Add(voice, WriteVoice(voice));
        lines.AddRange(["", "Sounds", WriteGood(document.SoundOptions)]);
        foreach(SoundEntry sound in document.Sounds) Add(sound, WriteSound(sound));
        lines.AddRange(["", "Pronunciations"]);
        foreach(PronunciationEntry entry in document.Pronunciations) {
            Add(entry, WritePronunciation(entry));
        }
        lines.AddRange(["", "Script"]);
        foreach(ScriptEntry entry in document.Entries) {
            lines.Add("");
            Add(entry, WriteEntry(entry));
        }
        return (Encoding.UTF8.GetBytes(string.Join('\n', lines)), starts);
    }


    // COPY GOOD
    // Sets the options of "to" to those of "from", which is the same kind, that can be used, and
    // leaves the others empty.
    //
    internal static void CopyGood(OptionsEntry from, OptionsEntry to) {
        to.Tempo = ScriptParser.ReadTempo(from.Tempo) is null ? "" : from.Tempo;
        to.Volume = ScriptParser.ReadVolume(from.Volume) is null ? "" : from.Volume;
        if(from is VoiceOptionsEntry voices && to is VoiceOptionsEntry toVoices) {
            toVoices.Pitch = ScriptParser.ReadPitch(voices.Pitch) is null ? "" : voices.Pitch;
        }
    }


    // WRITE LINES
    // Returns "lines" joined together, without any that are empty.
    //
    static string WriteLines(IEnumerable<string> lines) {
        return string.Join('\n', lines.Where(line => line != ""));
    }


    // WRITE OPTIONS LINE
    // Returns the line for "entry", or an empty string if it has nothing in it.
    //
    internal static string WriteOptionsLine(OptionsEntry entry) {
        string text = string.Join("; ", new[] {
            Setting("tempo", entry.Tempo),
            Setting("pitch", entry is VoiceOptionsEntry voices ? voices.Pitch : ""),
            Setting("volume", entry.Volume), OneLine(entry.Unrecognized),
        }.Where(option => option != ""));
        return text == "" ? "" : $"[{text}]";
    }


    // WRITE DETAIL
    // Returns the line of the Details section for "entry", or an empty string if it has nothing in
    // it.
    //
    internal static string WriteDetail(DetailEntry entry) {
        string field = OneLine(entry.Field).Trim(), value = OneLine(entry.Value).Trim();
        return field == "" && value == "" ? "" : $"{field}: {value}".TrimEnd();
    }


    // WRITE VOICE
    // Returns the line of the Voices section for "voice", or an empty string if it has nothing
    // in it.
    //
    internal static string WriteVoice(VoiceEntry voice) {
        string options = WriteOptions(voice.Voice, Setting("speed", voice.Speed),
                                      Setting("tempo", voice.Tempo),
                                      Setting("pitch", voice.Pitch),
                                      Setting("volume", voice.Volume),
                                      Setting("language", voice.Language), voice.Unrecognized);
        string mood = OneLine(voice.Mood);
        if(mood != "") options += $" [{mood}]";
        return WriteNamed(voice.Name, options);
    }


    // WRITE SOUND
    // Returns the line of the Sounds section for "sound", or an empty string if it has nothing in
    // it.
    //
    internal static string WriteSound(SoundEntry sound) {
        string options = WriteOptions(sound.Path, Setting("tempo", sound.Tempo),
                                      Setting("volume", sound.Volume),
                                      Setting("trim-start", sound.TrimStart),
                                      Setting("trim-end", sound.TrimEnd), sound.Unrecognized);
        return WriteNamed(sound.Name, options);
    }


    // WRITE PRONUNCIATION
    // Returns the line of the Pronunciations section for "entry", or an empty string if it has
    // nothing in it.
    //
    internal static string WritePronunciation(PronunciationEntry entry) {
        string options = WriteOptions(entry.Replacement,
                                      entry.MatchCase ? ScriptParser.MatchCaseOption : "",
                                      Setting("language", entry.Language), entry.Unrecognized);
        return WriteNamed(entry.Word, options);
    }


    // WRITE NAMED
    // Returns "name", a colon and "options", or an empty string if both are empty.
    //
    static string WriteNamed(string name, string options) {
        name = OneLine(name);
        return name == "" && options == "" ? "" : $"{name}: {options}".TrimEnd();
    }


    // WRITE ENTRY
    // Returns the block of the Script section for "entry", or an empty string if it has nothing
    // in it.
    //
    internal static string WriteEntry(ScriptEntry entry) {
        string mark = !entry.IsMarked ? ""
            : $"{ScriptParser.MarkOption} {OneLine(entry.BookmarkName)}".TrimEnd();
        if(entry.Cue is not null) return WriteCue(entry.Cue, mark);
        if(entry.IsDivision) {
            return $"{ScriptParser.SignsOf(entry.Level)} {OneLine(entry.Title)}".TrimEnd();
        }
        string words = WriteWords(entry.Words);
        if(entry.Speaker is null) return words;

        // An empty mood is left out here, unlike a missing voice or path, which has to keep its
        // place in front of the options.
        string directions = string.Join("; ", new[] {
            OneLine(entry.Mood), Setting("speed", entry.Speed), Setting("tempo", entry.Tempo),
            Setting("pitch", entry.Pitch), Setting("volume", entry.Volume),
            Setting("language", entry.Language), Setting("delay", entry.Delay),
            Setting("pause", entry.Pause), Setting("take", entry.Take),
            OneLine(entry.Unrecognized), mark,
        }.Where(option => option != ""));
        if(directions != "") directions = $"[{directions}] ";
        return $"{OneLine(entry.Speaker.Name)}: {directions}{words}".TrimEnd();
    }


    // WRITE CUE
    // Returns "cue" as it is written in a script, in braces. "mark" is the option for its bookmark,
    // or an empty string if it has none.
    //
    static string WriteCue(SoundCue cue, string mark) {
        if(cue.IsPause) {
            string pause = $"{OneLine(cue.Sound.Name)} {OneLine(cue.Seconds)}".TrimEnd();
            return "{" + WriteOptions(pause, cue.Unrecognized, mark) + "}";
        }
        string seconds = OneLine(cue.LoopSeconds);
        string loop = !cue.Loop ? "" : seconds == "" ? "loop" : $"loop={seconds}";
        return "{" + WriteOptions(cue.Sound.Name, cue.Stop ? "stop" : "", cue.Wait ? "wait" : "",
                                  cue.Under ? "under" : "", loop,
                                  Setting("volume", cue.Volume),
                                  Setting("ramp-start", cue.RampStart),
                                  Setting("ramp-end", cue.RampEnd), cue.Unrecognized, mark) + "}";
    }


    // WRITE WORDS
    // Returns "words" without blank lines, which would end the dialog. Line breaks make no
    // difference to the speech, so that doesn't change it.
    //
    static string WriteWords(string words) {
        return string.Join('\n', words.ReplaceLineEndings("\n")
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
    }


    // WRITE OPTIONS
    // Returns "first", which is written even if it is empty, and then each of "options" that
    // isn't empty, with semicolons between them.
    //
    static string WriteOptions(string first, params string[] options) {
        return string.Join("; ", options.Select(OneLine).Where(option => option != "")
                                        .Prepend(OneLine(first)));
    }


    // SETTING
    // Returns the option that gives "key" the value "value", or an empty string if it has none.
    //
    static string Setting(string key, string value) {
        value = OneLine(value);
        return value == "" ? "" : $"{key}={value}";
    }


    // ONE LINE
    // Returns "text" without the spaces around it, and with any line breaks made into spaces.
    //
    static string OneLine(string text) {
        return text.ReplaceLineEndings(" ").Trim();
    }


    // SAME NAME
    // Returns true if "a" and "b" are the same but for upper and lower case.
    //
    static bool SameName(string a, string b) {
        return a.Equals(b, StringComparison.OrdinalIgnoreCase);
    }


    // OPTIONS
    // A list of options separated by semicolons. Each one is removed as it is taken, which
    // leaves the ones that aren't in the format.
    //
    class Options {
        readonly List<string> parts;

        // What comes before the options: a voice, a path or a mood.
        public string First { get; private init; }

        // What hasn't been taken, as it was written.
        public string Rest => string.Join("; ", parts);


        // CONSTRUCTOR
        // Holds "parts", the text of each option.
        //
        Options(IEnumerable<string> parts) {
            this.parts = parts.ToList();
        }


        // READ
        // Returns the options in "text". "names" are the options it can have: if the first thing
        // in it is one of those, then what should come before them has been left out, and First
        // is empty.
        //
        public static Options Read(string text, params string[] names) {
            string[] parts = text.Split(';', StringSplitOptions.TrimEntries);
            string[] setting = parts[0].Split('=', 2, StringSplitOptions.TrimEntries);

            // A word on its own could be a mood.
            bool isOption = setting.Length == 2 &&
                            names.Contains(setting[0], StringComparer.OrdinalIgnoreCase);
            IEnumerable<string> options = isOption ? parts : parts.Skip(1);
            return new Options(options.Where(part => part != "")) {
                First = isOption ? "" : parts[0],
            };
        }


        // TAKE
        // Removes the first setting called "key" and returns its value, or an empty string if
        // there isn't one. A setting without a value stays, to be reported.
        //
        public string Take(string key) {
            foreach(string part in parts) {
                string[] setting = part.Split('=', 2, StringSplitOptions.TrimEntries);
                if(setting.Length < 2 || setting[1] == "" || !SameName(setting[0], key)) continue;
                parts.Remove(part);
                return setting[1];
            }
            return "";
        }


        // TAKE FLAG
        // Removes the option "flag", which has no value. Returns whether it was there.
        //
        public bool TakeFlag(string flag) {
            return parts.RemoveAll(part => SameName(part, flag)) > 0;
        }
    }
}
