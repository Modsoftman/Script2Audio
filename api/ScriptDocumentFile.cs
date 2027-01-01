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

public static class ScriptDocumentFile {
    // A whole entry that is a sound cue, even if it has no name or closing brace yet.
    static readonly Regex Cue = new Regex(@"^\s*\{([^{}:;\[\]\n]*)(;[^{}\n]*)?\}?\s*$");

    // The settings that can be in the directions of a dialog.
    static readonly string[] DirectionNames =
        ["speed", "tempo", "pitch", "pan", "effect", "volume", "language", "delay", "pause",
         "take"];

    // Names that a block of text might start with. Anything longer is probably a sentence with
    // a colon in it, after a stray blank line.
    static readonly Regex LikelyName =
        new Regex(@"^[^\s,;!?""\[\]{}]+( [^\s,;!?""\[\]{}]+){0,3}$");


    // READ
    // Characters who speak and sounds that are cued, but aren't listed, are added to the lists,
    // without a voice or a path. Throws if the file isn't valid UTF-8.
    //
    public static ScriptDocument Read(byte[] file) => Read(file, null);


    // READ FILES
    // Does the same for a script and the files that its chapters are in. "read" returns the bytes
    // of a file, and throws if it can't be read. A link that can't be followed stays as it is.
    // Returns the document, and the files that something has to be moved to or from or put right
    // in, which have to be saved even if nothing else changes: null is the script's own. Throws if
    // that can't be read.
    //
    public static (ScriptDocument Document, IReadOnlySet<ChapterFile> Unsettled) ReadFiles(
        string scriptPath, Func<string, byte[]> read) {
        var unsettled = new HashSet<ChapterFile>();
        var used = new HashSet<string>();
        ScriptDocument document = Read(read(scriptPath), (document, blocks) => AddLinked(
            document, blocks, unsettled,
            link => ChapterLinks.Open(scriptPath, link, read, used)));
        return (document, unsettled);
    }


    // READ
    // Does the work of both. "addBlocks" adds the blocks of the script to the document, or is null
    // to add them as they are.
    //
    static ScriptDocument Read(byte[] file, Action<ScriptDocument, List<Block>> addBlocks) {
        var problems = new List<Problem>();
        List<string> lines = ScriptParser.DecodeLines(file, problems);
        if(lines is null) throw new InvalidDataException(problems[0].ToString());

        var document = new ScriptDocument {
            NewLine          = NewLineOf(file),
            HasByteOrderMark = file.AsSpan().StartsWith(Encoding.UTF8.Preamble),
        };
        bool hasTitle = !ScriptParser.IsAnyHeading(lines[0]);
        if(hasTitle) document.Title = lines[0];
        List<string> indented = ScriptParser.DecodeLines(file, problems, keepsIndents: true,
                                                        keepsTrailingSpaces: true);
        var reader = new Reader(document, lines, indented, hasTitle ? 1 : 0);
        reader.Read();
        addBlocks ??= (document, blocks) => {
            foreach(Block block in blocks) document.Entries.Add(block.MakeEntry(document));
        };
        addBlocks(document, reader.Blocks);
        document.BlanksAtEnd = reader.BlanksAtEnd;
        document.Options.Finish();
        document.VoiceOptions.Finish();
        document.SoundOptions.Finish();
        foreach(ScriptEntry entry in document.Entries) entry.Finish();
        document.AddMissing();
        return document;
    }


    // BLOCK
    // The text of a block of the script, with the blank lines around it, as TextEntry has them.
    //
    class Block {
        public string Text { get; init; }
        public int? BlanksBefore { get; set; }
        public int? BlanksAfter { get; set; }
        public int Place { get; set; }

        public ScriptEntry MakeEntry(ScriptDocument document) => new(document, Text) {
            BlanksBefore = BlanksBefore, BlanksAfter = BlanksAfter, Place = Place,
        };
    }


    // ADD LINKED
    // Adds the blocks of the script's own file, with each chapter in place of the link to it, which
    // "open" follows. Adds the files that have to be saved to "unsettled".
    //
    static void AddLinked(ScriptDocument document, List<Block> blocks,
                          HashSet<ChapterFile> unsettled, Func<string, ChapterText> open) {
        // The file of the last chapter so far, if the last thing in the script's was its link.
        ChapterFile last = null;
        foreach(Block block in blocks) {
            ScriptEntry entry = block.MakeEntry(document);
            if(entry.UnfollowedLink is string link) {
                ChapterText chapter = open(link);
                if(chapter.Mistake is null) {
                    last = AddChapter(document, document.Entries.Count, entry, chapter, unsettled);
                    continue;
                }
                if(chapter.Bytes is not null) entry.LinkMistake = (link, chapter.Mistake);
            }
            if(entry.StartsChapter) {
                last = null;
            } else if(last is not null && entry.IsComment) {
                entry.IsInScript = true;
            } else if(last is not null) {
                // It is part of the chapter, so saving moves it to the chapter's file.
                unsettled.UnionWith([null, last]);
            }
            document.Entries.Add(entry);
        }
    }


    // ADD CHAPTER
    // Adds the chapter at "index" in the document's entries. "link" is the entry that links to it,
    // which isn't added. Adds its file to "unsettled" if it has to be saved.
    //
    static ChapterFile AddChapter(ScriptDocument document, int index, ScriptEntry link,
                                  ChapterText chapter, HashSet<ChapterFile> unsettled) {
        // The link back to the script isn't shown, as it is written again whenever this is saved.
        List<string> WithoutLink(IReadOnlyList<string> lines) {
            return lines.Where((_, i) => i != 1 || !chapter.HasBackLink).ToList();
        }
        var reader = new Reader(document, WithoutLink(chapter.Lines), WithoutLink(
            ScriptParser.DecodeLines(chapter.Bytes, new List<Problem>(), keepsIndents: true,
                                     keepsTrailingSpaces: true)));
        reader.Read();

        ILookup<bool, string> comments =
            link.AttachedComments.ToLookup(line => line.Before == 0, line => line.Text);
        var file = new ChapterFile {
            Path             = link.UnfollowedLink.Replace('\\', '/'),
            NewLine          = NewLineOf(chapter.Bytes),
            HasByteOrderMark = chapter.Bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble),
            CommentsBefore   = comments[true].ToList(),
            CommentsAfter    = comments[false].ToList(),
            BlanksBefore     = link.BlanksBefore,
            BlanksAfter      = link.BlanksAfter,
            Place            = link.Place,
            BlanksAtEnd      = reader.BlanksAtEnd,
        };
        document.ChapterFiles.Add(file);
        if(chapter.BackMistake is not null) unsettled.Add(file);

        bool isFirst = true;
        foreach(Block block in reader.Blocks) {
            ScriptEntry entry = block.MakeEntry(document);
            if(isFirst) {
                entry.File = file;
            } else if(entry.StartsChapter) {
                // A file has only one chapter, so this one and the rest go to the script's.
                unsettled.UnionWith([null, file]);
            }
            document.Entries.Insert(index++, entry);
            isFirst = false;
        }
        return file;
    }


    // LOAD CHAPTER
    // Puts the chapter, which has no mistakes, in place of the entry that links to it. Returns its
    // heading.
    //
    public static ScriptEntry LoadChapter(ScriptDocument document, ScriptEntry entry,
                                          ChapterText chapter) {
        int index = document.Entries.IndexOf(entry);
        AddChapter(document, index, entry, chapter, new HashSet<ChapterFile>());
        document.Entries.Remove(entry);
        foreach(ScriptEntry added in document.Entries) added.Finish();
        document.AddMissing();
        return document.Entries[index];
    }

    static string NewLineOf(byte[] file) => file.AsSpan().IndexOf("\r\n"u8) >= 0 ? "\r\n" : "\n";


    // READER
    // Reads the lines of a file into a document, after its title. The lists have to be complete
    // before the script is read, so it collects the blocks of that first. Text that comes before
    // any heading is treated as part of the script, apart from the options and the comments
    // straight under the title.
    //
    // A comment that touches an entry is part of it: in the lists, where nothing has blank lines
    // between, that is the one below it if it touches two. One with blank lines around it, or
    // that touches only the title or a heading, stands alone, as an entry of its own.
    //
    class Reader {
        readonly ScriptDocument document;
        readonly List<string> lines, indented;
        readonly int start;
        readonly bool[] isComment;
        readonly Dictionary<int, CommentSpan> spans;
        readonly bool isChapter;

        // The blocks of the script, once it has been read.
        public List<Block> Blocks { get; } = new();

        // How many blank lines there are after everything.
        public int BlanksAtEnd { get; private set; }

        // Where everything is, in the order of the file.
        readonly List<Part> parts = new();

        // The section that the lines are in now, "" before any heading.
        string section = "";

        // Whether the options of the script could still come.
        bool canBeOptions = true;

        // The comments since the last line that wasn't one, in this paragraph, and the index of the
        // first.
        readonly List<string> pending = new();
        int pendingStart;

        // The entry of a list that the last line made, if there has been no blank line or heading
        // since.
        TextEntry last;

        // PART
        // Something that goes from the line with index "First" to "Last": an entry of a list, a
        // block of the script, or if both are null, the heading of a section. IsDivision is whether
        // the block is the heading of a chapter or a section.
        //
        class Part {
            public int First { get; init; }
            public int Last { get; set; }
            public string Section { get; init; }
            public TextEntry Entry { get; init; }
            public Block Block { get; init; }
            public bool IsDivision { get; init; }

            public bool IsHeading => Entry is null && Block is null;
            public bool IsOptions => Entry is OptionsEntry;

            public void SetBefore(int blanks) {
                if(Entry is not null) Entry.BlanksBefore = blanks;
                if(Block is not null) Block.BlanksBefore = blanks;
            }

            public void SetAfter(int blanks) {
                if(Entry is not null) Entry.BlanksAfter = blanks;
                if(Block is not null) Block.BlanksAfter = blanks;
            }

            public void SetPlace(int place) {
                if(Entry is not null) Entry.Place = place;
                if(Block is not null) Block.Place = place;
            }
        }

        // "indented" keeps all spaces for comments, and the leading ones for recipes.
        public Reader(ScriptDocument document, List<string> lines, List<string> indented,
                      int start) {
            this.document = document;
            this.lines = lines;
            this.indented = indented;
            this.start = start;
            List<CommentSpan> found = ScriptComments.Find(lines, start, isEntry: false);
            isComment = ScriptComments.Mark(lines, found);
            spans = found.ToDictionary(span => span.First);
        }

        // Is for the file of a chapter, which has only blocks of the script.
        public Reader(ScriptDocument document, List<string> lines, List<string> indented):
            this(document, lines, indented, 0) {
            isChapter = true;
            section = "Script";
        }


        // READ
        // Reads every paragraph, which is lines with no blank line between them, except in a
        // comment.
        //
        public void Read() {
            for(int i = start; i < lines.Count; i++) {
                if(lines[i] == "") continue;
                var paragraph = new List<int>();
                for(; i < lines.Count && lines[i] != ""; i++) {
                    int end = spans.TryGetValue(i, out CommentSpan span) ? span.Last : i;
                    for(int j = i; j <= end; j++) paragraph.Add(j);
                    i = end;
                }
                ReadParagraph(paragraph);
            }
            KeepBlanks();
        }


        // KEEP BLANKS
        // Notes where the parts are, and how many blank lines there are between them. Those beside
        // a heading are its own, and what is on the other side of them isn't told.
        //
        void KeepBlanks() {
            Part above = null;
            // Nothing in this file is next to anything in the one before.
            document.NextPlace++;
            foreach(Part part in parts) {
                part.SetPlace(document.NextPlace++);
                // The title is on the line before the first. A chapter's file starts with a part.
                int blanks = part.First - (above?.Last ?? start - 1) - 1;
                bool isFirst = !part.IsHeading && !part.IsOptions &&
                               (above is null || above.IsHeading || above.IsOptions);
                if(part.IsHeading) {
                    document.SectionBlanks.TryAdd(part.Section, new SectionSpacing(blanks, null));
                } else if(part.IsOptions) {
                    part.SetBefore(blanks);
                    if(above is { IsOptions: true }) above.SetAfter(blanks);
                } else if(isFirst && !isChapter) {
                    SectionSpacing known = document.SectionBlanks.GetValueOrDefault(part.Section);
                    if(known?.First is null) {
                        document.SectionBlanks[part.Section] =
                            new SectionSpacing(known?.Before, blanks);
                    }
                } else if(!isFirst) {
                    if(above.IsDivision || !part.IsDivision) above.SetAfter(blanks);
                    if(part.IsDivision || !above.IsDivision) part.SetBefore(blanks);
                }
                above = part;
            }
            // The end of the last line is what comes after its new line.
            BlanksAtEnd = Math.Max(0, lines.Count - (above?.Last ?? start - 1) - 2);
        }

        // The name of the section that the lines are in, for SectionBlanks.
        string SectionName => IsScript || section == "" ? "Script" : section;


        // READ PARAGRAPH
        // "paragraph" is the indexes of its lines.
        //
        void ReadParagraph(List<int> paragraph) {
            last = null;
            for(int k = 0; k < paragraph.Count; k++) {
                int i = paragraph[k];
                if(isComment[i]) {
                    if(pending.Count == 0) pendingStart = i;
                    pending.Add(indented[i]);
                } else if(!isChapter && ScriptParser.IsAnyHeading(lines[i]) &&
                          (!IsScript || pending.Count == k)) {
                    EndComments();
                    section = lines[i];
                    document.SectionHeadings.TryAdd(section, section);
                    canBeOptions = false;
                    last = null;
                    parts.Add(new Part { First = i, Last = i, Section = SectionName });
                } else if(section == "" && canBeOptions && IsOptionsLine(lines[i])) {
                    canBeOptions = false;
                    AddTo(document.Options, lines[i], i, i);
                } else if(IsScript || section == "") {
                    canBeOptions = false;
                    section = "Script";
                    ReadBlocks(paragraph.GetRange(k, paragraph.Count - k));
                    return;
                } else {
                    // Only a sound can go over several lines, which can have comments among them.
                    int last = !ScriptParser.IsHeading(section, "Sounds") ? i
                        : SynthRecipe.FindLast(lines, isComment, i, isEntry: false);
                    IEnumerable<string> recipe = Enumerable.Range(i + 1, last - i).Select(
                        j => isComment[j] ? indented[j] : indented[j].TrimEnd());
                    ReadListLine(string.Join('\n', recipe.Prepend(lines[i])), i, last);
                    k += last - i;
                }
            }
            EndComments();
        }

        bool IsScript => ScriptParser.IsHeading(section, "Script") ||
                         section != "" && !IsList;

        bool IsList => ScriptParser.IsHeading(section, "Metadata") ||
                       ScriptParser.IsHeading(section, "Voices") ||
                       ScriptParser.IsHeading(section, "Sounds") ||
                       ScriptParser.IsHeading(section, "Pronunciations");


        // READ LIST LINE
        // Reads a line that is in one of the lists, or all of the lines of a sound, with the
        // comments before it. It goes from the index "first" to "end".
        //
        void ReadListLine(string line, int first, int end) {
            if(ScriptParser.IsHeading(section, "Metadata")) {
                document.Metadata.Add(Add(new MetadataEntry(), line, first, end));
            } else if(ScriptParser.IsHeading(section, "Voices") && IsOptionsLine(line) &&
               document.Voices.All(voice => voice.IsComment) && document.VoiceOptions.Text == "") {
                AddTo(document.VoiceOptions, line, first, end);
            } else if(ScriptParser.IsHeading(section, "Voices")) {
                document.Voices.Add(Add(new VoiceEntry(), line, first, end));
            } else if(ScriptParser.IsHeading(section, "Sounds") && IsOptionsLine(line) &&
                      document.Sounds.All(sound => sound.IsComment) &&
                      document.SoundOptions.Text == "") {
                AddTo(document.SoundOptions, line, first, end);
            } else if(ScriptParser.IsHeading(section, "Sounds")) {
                document.Sounds.Add(Add(new SoundEntry(), line, first, end));
            } else {
                document.Pronunciations.Add(Add(new PronunciationEntry(), line, first, end));
            }
        }


        // ADD
        // Gives the entry the text of the line, with the comments before it. Returns the same
        // entry.
        //
        T Add<T>(T entry, string line, int first, int end) where T: TextEntry {
            AddTo(entry, line, first, end);
            return entry;
        }

        void AddTo(TextEntry entry, string line, int first, int end) {
            if(pending.Count > 0) first = pendingStart;
            parts.Add(new Part { First = first, Last = end, Section = SectionName, Entry = entry });
            pending.Add(line);
            entry.Text = string.Join('\n', pending);
            pending.Clear();
            last = entry;
        }


        // END COMMENTS
        // Puts the comments since the last line somewhere, as a blank line or a heading comes
        // after them: after the entry that they touch, if they touch one, or else in an entry of
        // their own.
        //
        void EndComments() {
            if(pending.Count == 0) return;
            string text = string.Join('\n', pending);
            int end = pendingStart + pending.Count - 1;
            pending.Clear();
            T Alone<T>(T entry) where T: TextEntry {
                entry.Text = text;
                parts.Add(new Part {
                    First = pendingStart, Last = end, Section = SectionName, Entry = entry,
                });
                return entry;
            }
            if(last is not null) {
                last.Text += "\n" + text;
                parts[^1].Last = end;
            } else if(ScriptParser.IsHeading(section, "Metadata")) {
                document.Metadata.Add(Alone(new MetadataEntry()));
            } else if(ScriptParser.IsHeading(section, "Voices")) {
                bool isFirst = document.Voices.All(voice => voice.IsComment) &&
                               document.VoiceOptions.Text == "";
                if(isFirst) {
                    document.VoiceOptionsList.Insert(document.VoiceOptionsList.IndexOf(
                        document.VoiceOptions), Alone(new VoiceOptionsEntry()));
                } else {
                    document.Voices.Add(Alone(new VoiceEntry()));
                }
            } else if(ScriptParser.IsHeading(section, "Sounds")) {
                bool isFirst = document.Sounds.All(sound => sound.IsComment) &&
                               document.SoundOptions.Text == "";
                if(isFirst) {
                    document.SoundOptionsList.Insert(document.SoundOptionsList.IndexOf(
                        document.SoundOptions), Alone(new SoundOptionsEntry()));
                } else {
                    document.Sounds.Add(Alone(new SoundEntry()));
                }
            } else if(ScriptParser.IsHeading(section, "Pronunciations")) {
                document.Pronunciations.Add(Alone(new PronunciationEntry()));
            } else if(section == "") {
                var comment = Alone(new OptionsEntry());
                if(canBeOptions) {
                    document.OptionsList.Insert(document.OptionsList.IndexOf(document.Options),
                                                comment);
                } else {
                    document.OptionsList.Add(comment);
                }
            } else {
                AddBlock(text, pendingStart, end, isDivision: false);
            }
            last = null;
        }


        void AddBlock(string text, int first, int end, bool isDivision) {
            Blocks.Add(new Block { Text = text });
            parts.Add(new Part {
                First      = first,
                Last       = end,
                Section    = SectionName,
                Block      = Blocks[^1],
                IsDivision = isDivision,
            });
        }


        // READ BLOCKS
        // Reads lines of the script, which "paragraph" has the indexes of, with the comments before
        // the first.
        //
        void ReadBlocks(List<int> paragraph) {
            int first = pending.Count > 0 ? pendingStart : paragraph[0], end = paragraph[^1];
            pending.Clear();
            last = null;
            for(int i = first; i <= end; i++) {
                int start = i;
                i = ScriptBlocks.FindLast(lines, isComment, start);
                List<int> content =
                    Enumerable.Range(start, i - start + 1).Where(j => !isComment[j]).ToList();
                // The lines of a recipe can be laid out, and so can the comments among them.
                // Nothing else can.
                bool isInline = content.Count > 1 && InlineSound.Find(
                    string.Join('\n', content.Select(j => lines[j]))) is not null;
                IEnumerable<string> block = Enumerable.Range(start, i - start + 1).Select(
                    j => isComment[j] ? indented[j] :
                         isInline && j > content[0] && j <= content[^1] ? indented[j].TrimEnd() :
                         lines[j]);
                bool isDivision = content.Count > 0 && ScriptParser.SplitDivision(
                    lines[content[0]]) is (not DivisionLevel.None, _);
                AddBlock(string.Join('\n', block), start, i, isDivision);
            }
        }
    }


    // IS OPTIONS LINE
    // Returns whether the line is the options of the script or of a section, if it is where those
    // go: something in square brackets, even if they aren't closed.
    //
    static bool IsOptionsLine(string line) {
        int close = line.IndexOf(']');
        return line.StartsWith('[') && (close < 0 || close == line.Length - 1);
    }


    // READ OPTIONS
    // Sets everything in the entry from the line under the title or the heading of a section. The
    // brackets can be missing while it is typed.
    //
    internal static void ReadOptions(string line, OptionsEntry entry) {
        line = line.Replace('\n', ' ').Trim();
        if(line.StartsWith('[')) line = line[1..];
        if(line.EndsWith(']')) line = line[..^1];

        // Nothing comes before the options here, as a voice does in its section.
        Options options = Options.Read(";" + line);
        entry.Tempo = options.Take("tempo");
        if(entry is SectionOptionsEntry section) section.Pitch = options.Take("pitch");
        entry.Volume = options.Take("volume");
        entry.Unrecognized = options.Rest;
    }


    // READ METADATA
    // The value is all that comes after the colon, semicolons and all.
    //
    internal static void ReadMetadata(string line, MetadataEntry entry) {
        (string field, string value) = ScriptParser.SplitAtColon(OneLine(line));
        entry.Field = field;
        entry.Value = value ?? "";
    }

    internal static void ReadVoice(string line, VoiceEntry voice) {
        (string name, string entry) = ScriptParser.SplitAtColon(line.Trim());
        entry ??= "";
        int bracket = entry.IndexOf('[');
        string mood = bracket < 0 ? "" : entry[(bracket + 1)..];
        if(mood.EndsWith(']')) mood = mood[..^1];

        Options options = Options.Read(bracket < 0 ? entry : entry[..bracket],
                                       "speed", "tempo", "pitch", "pan", "effect", "volume",
                                       "language");
        voice.Name = name;
        voice.Voice = options.First;
        voice.Speed = options.Take("speed");
        voice.Tempo = options.Take("tempo");
        voice.Pitch = options.Take("pitch");
        voice.Pan = options.Take("pan");
        voice.Effect = options.Take("effect");
        voice.Volume = options.Take("volume");
        voice.Language = options.Take("language");
        voice.Mood = mood.Trim();
        voice.Unrecognized = options.Rest;
    }


    // READ SOUND
    // "text" is the sound's line of the Sounds section, or all of its lines.
    //
    internal static void ReadSound(string text, SoundEntry sound) {
        (string name, string entry) = ScriptParser.SplitAtColon(text.Trim());
        (string path, string settings) = SynthRecipe.Split(entry ?? "");
        bool isRecipe = SynthRecipe.IsRecipe(path);
        Options options = isRecipe
            ? Options.Read(";" + settings)
            : Options.Read(entry ?? "", "tempo", "pitch", "pan", "effect", "volume",
                           "trim-start", "trim-end");
        sound.Name = name;
        sound.Path = isRecipe ? path : options.First;
        sound.Tempo = options.Take("tempo");
        sound.Pitch = options.Take("pitch");
        sound.Pan = options.Take("pan");
        sound.Effect = options.Take("effect");
        sound.Volume = options.Take("volume");
        sound.TrimStart = options.Take("trim-start");
        sound.TrimEnd = options.Take("trim-end");
        sound.Unrecognized = options.Rest;
    }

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
    // "text" is one block of the Script section. A speaker or sound that isn't listed in the
    // document is made, but not added to it.
    //
    internal static void ReadEntry(string text, ScriptEntry entry, ScriptDocument document) {
        // This comes first, because a title can have a colon in it. Text with too many number signs
        // isn't a heading, but doesn't start with a character's name either.
        string start = text.TrimStart().Split('\n')[0];
        (DivisionLevel Level, string Title)? division = ScriptParser.SplitDivision(start);
        entry.Level = division?.Level ?? DivisionLevel.None;
        entry.Title = entry.IsDivision ? OneLine(text.TrimStart().TrimStart('#')) : "";

        // The same cue is kept while it is typed, so that the GUI's controls for it are too.
        InlineSound inline = InlineSound.Find(text);
        Match match = Cue.Match(text);
        SoundCue cue = inline is not null || match.Success ? entry.Cue ?? new SoundCue() : null;
        string bookmark = cue is null      ? null
                        : inline is not null ? ReadInline(inline, cue)
                                             : ReadCue(match, cue, document);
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
        bool isOnNewLine = false;
        if(speaker is not null) {
            string said = text[(text.IndexOf(':') + 1)..];
            (directions, words) = SplitDirections(said);
            // A dialog whose words start on the line under its name keeps them there, so that the
            // comments between its lines stay where they are when its settings are written again.
            Match first = ScriptParser.Direction.Match(said);
            string lead = words[..(words.Length - words.TrimStart().Length)];
            isOnNewLine = words.Trim() != "" &&
                          (lead.Contains('\n') ||
                           directions != "" && first.Success && said[..first.Index].Contains('\n'));
        }
        entry.WordsOnNewLine = isOnNewLine;
        bookmark = ReadDirections(directions, entry) ?? bookmark;
        entry.IsMarked = bookmark is not null;
        entry.BookmarkName = bookmark ?? "";
        entry.Words = words.Trim();
    }


    // SPLIT DIRECTIONS
    // Divides a dialog without its character's name into the directions for the whole of it,
    // without their brackets, and the words, with any other moods still among them. Settings mean
    // the same wherever the first brackets are, so they are taken out from among the words. What
    // isn't recognized there stays where it is, and so do brackets that aren't closed.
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
    // Sets the directions of the entry, as SplitDirections returns them, apart from its bookmark.
    // Returns the name of that, which can be empty, or null if it has none.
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
        entry.Pan = options.Take("pan");
        entry.Effect = options.Take("effect");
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
    // Sets everything in the cue from "match", which is what Cue found. Its sound is a new one if
    // the document doesn't list it, or if it is a pause. A pause has only its seconds, which come
    // straight after the word pause, so none of its options are recognized, and nor are seconds in
    // anything else. Returns the name of its bookmark, as ReadDirections does, because that is the
    // entry's and not the cue's.
    //
    static string ReadCue(Match match, SoundCue cue, ScriptDocument document) {
        // If it had a sound of its own, that isn't in it any more, so it can't be found there.
        cue.IsInline = false;
        string name = match.Groups[1].Value.Trim();
        (string Word, string Seconds)? pause = ScriptParser.SplitPause(name);
        bool isPause = pause is not null;
        SoundEntry known = isPause || name == "" ? null : document.FindSound(name);
        // One whose cue has gone is kept, so that it can still be found when that comes back.
        if(known is null && cue.Sound is { IsRecipe: true } last && SameName(last.Name, name)) {
            known = last;
        }
        cue.Sound = isPause ? new SoundEntry { Name = pause.Value.Word }
                            : known ?? new SoundEntry { Name = name };
        cue.Seconds = isPause ? pause.Value.Seconds : "";
        return ReadCueOptions(match.Groups[2].Value, cue, isPause);
    }


    // READ INLINE
    // Sets everything in a cue that has a sound of its own. That stays the same one while it is
    // typed, so that the cues that use its name follow it. Returns the name of the bookmark, as
    // ReadCue does.
    //
    static string ReadInline(InlineSound inline, SoundCue cue) {
        if(!cue.IsInline) cue.Sound = new SoundEntry();
        cue.IsInline = true;
        cue.Sound.Name = inline.Name;
        cue.Sound.Path = inline.Path;
        cue.Seconds = "";
        return ReadCueOptions(";" + inline.Settings, cue, isPause: false);
    }


    // READ CUE OPTIONS
    // Each of the options comes after a semicolon. A pause has none. Returns the name of the
    // bookmark, as ReadCue does.
    //
    static string ReadCueOptions(string text, SoundCue cue, bool isPause) {
        (text, string bookmark, _) = ScriptParser.SplitMark(text);
        Options options = Options.Read(text);
        string loopSeconds = isPause ? "" : options.Take("loop");
        cue.Stop = !isPause && options.TakeFlag("stop");
        cue.Wait = !isPause && options.TakeFlag("wait");
        cue.Under = !isPause && options.TakeFlag("under");
        cue.Loop = !isPause && (loopSeconds != "" || options.TakeFlag("loop"));
        cue.LoopSeconds = loopSeconds;
        cue.Volume = isPause ? "" : options.Take("volume");
        cue.Tempo = isPause ? "" : options.Take("tempo");
        cue.Pitch = isPause ? "" : options.Take("pitch");
        cue.Pan = isPause ? "" : options.Take("pan");
        cue.Effect = isPause ? "" : options.Take("effect");
        cue.RampStart = isPause ? "" : options.Take("ramp-start");
        cue.RampEnd = isPause ? "" : options.Take("ramp-end");
        cue.Delay = isPause ? "" : options.Take("delay");
        cue.Pause = isPause ? "" : options.Take("pause");
        cue.Unrecognized = options.Rest;
        return bookmark;
    }


    // WRITE
    // Returns the bytes of one script file, which has the chapters that are in files of their own
    // too, without the links to them. Entries with nothing in them are left out.
    // ScriptDocumentChecker finds the values that can't be written without being read back as
    // something else.
    //
    public static byte[] Write(ScriptDocument document) {
        return Encode(WriteScript(document, document.Entries.Select(Space)),
                      document.NewLine, document.HasByteOrderMark);
    }


    // WRITE FILES
    // Returns the bytes of the script, whose file is null in what is returned, and of each file
    // that a chapter is in. The script's comes last.
    //
    public static IReadOnlyList<(ChapterFile File, byte[] Contents)> WriteFiles(
        ScriptDocument document, string scriptPath) {
        return WriteFiles(document, scriptPath, null);
    }


    // WRITE FILES
    // Does the same. "note" is given the blank lines of each place in the files, or is null. If
    // "scriptPath" is null, only those are of any use, as the links back to the script aren't.
    //
    internal static IReadOnlyList<(ChapterFile File, byte[] Contents)> WriteFiles(
        ScriptDocument document, string scriptPath, Action<WrittenGap> note) {
        var files = new List<(ChapterFile, byte[])>();
        var script = new List<Spaced>();
        for(int i = 0; i < document.Entries.Count; i++) {
            ScriptEntry entry = document.Entries[i];
            if(!entry.IsLinked) {
                script.Add(Space(entry));
                continue;
            }
            ChapterFile file = entry.File;
            string link = string.Join('\n', [
                .. file.CommentsBefore, $"## [{file.Path}]", .. file.CommentsAfter,
            ]);
            script.Add(Space(entry) with {
                Text   = link,
                Read   = link,
                Before = file.BlanksBefore ?? entry.BlanksBefore,
                After  = file.BlanksAfter,
                Place  = file.Place ?? entry.Place,
                File   = file,
            });
            IReadOnlyList<ScriptEntry> chapter = document.FindChapter(i);

            // The first line has to be the title, so a comment above it goes below.
            string folder = scriptPath is null ? null : Path.GetDirectoryName(
                ChapterLinks.Resolve(Path.GetDirectoryName(scriptPath), file.Path));
            string back = scriptPath is null ? "" : ChapterLinks.Relate(folder, scriptPath);
            string heading = string.Join('\n', [
                WriteEntry(entry), $"[{back}]",
                .. entry.AttachedComments.Select(line => line.Text),
            ]);
            // The link back is taken out before the rest is read, so what comes next can touch
            // the title.
            string title = string.Join('\n', [
                WriteEntry(entry), .. entry.AttachedComments.Select(line => line.Text),
            ]);
            string text = Spacing.Join(chapter.Skip(1).Select(Space).Prepend(
                Space(entry) with { Text = heading, Read = title }), note);
            files.Add((file, Encode(text + Spacing.NewLines(file.BlanksAtEnd), file.NewLine,
                                    file.HasByteOrderMark)));
            i += chapter.Count - 1;
        }
        files.Add((null, Encode(WriteScript(document, script, note), document.NewLine,
                                document.HasByteOrderMark)));
        return files;
    }

    static byte[] Encode(string text, string newLine, bool hasByteOrderMark) {
        byte[] bytes = Encoding.UTF8.GetBytes(text.Replace("\n", newLine));
        return hasByteOrderMark ? [.. Encoding.UTF8.Preamble, .. bytes] : bytes;
    }


    static Spaced Space(TextEntry entry) => Spaced.From(entry, entry.WriteWithComments());


    // WRITE SCRIPT
    // Returns the text of a script file with everything in the document but its entries, for which
    // it has "entries". A section with nothing in it is left out. The entries of the lists are on
    // lines of their own with nothing between them, unless the file had blank lines there, apart
    // from a comment that stands alone, which has a blank line before and after it, and an entry
    // that ends with a comment, which has one after it, or the comment would touch the next and
    // belong to that when the file is read again. "note" is as for WriteFiles.
    //
    static string WriteScript(ScriptDocument document, IEnumerable<Spaced> entries,
                              Action<WrittenGap> note = null) {
        // Line 1 is the title's, even if it is missing.
        var text = new StringBuilder(OneLine(document.Title));
        AddOptions(document.OptionsList);
        AddSection("Metadata", [], document.Metadata.Select(Space));
        AddSection("Voices", document.VoiceOptionsList, document.Voices.Select(Space));
        AddSection("Sounds", document.SoundOptionsList, document.Sounds.Select(Space));
        AddSection("Pronunciations", [], document.Pronunciations.Select(Space));
        AddSection("Script", [], entries);
        note?.Invoke(new WrittenGap(null, null, null, document.BlanksAtEnd));
        return text + Spacing.NewLines(document.BlanksAtEnd);

        // Adds the options and the comments around them, straight under the title or a heading.
        // Returns the last, or null if there are none.
        Spaced? AddOptions(IEnumerable<OptionsEntry> options) {
            Spaced? above = null;
            foreach(Spaced entry in options.Select(Space).Where(entry => entry.Text != "")) {
                int blanks = above is Spaced other ? Spacing.FindGap([other, entry], 1, [])
                    : entry.Before ?? (entry.NeedsBefore ? 1 : 0);
                note?.Invoke(new WrittenGap(above, entry, null, blanks));
                text.Append(Spacing.NewLines(blanks)).Append(entry.Text);
                above = entry;
            }
            return above;
        }

        void AddSection(string heading, IEnumerable<OptionsEntry> options,
                        IEnumerable<Spaced> list) {
            List<Spaced> written = list.Where(entry => entry.Text != "").ToList();
            if(written.Count == 0 && options.All(entry => entry.WriteWithComments() == "")) return;
            SectionSpacing known = document.SectionBlanks.GetValueOrDefault(heading);
            int before = known?.Before ??
                         document.SectionBlanks.Values.Min(section => section.Before) ?? 1;
            note?.Invoke(new WrittenGap(null, null, heading, before));
            text.Append(Spacing.NewLines(before))
                .Append(document.HeadingOf(heading));
            Spaced? above = AddOptions(options);
            if(written.Count == 0) return;
            int first = known?.First ??
                        document.SectionBlanks.Values.Min(section => section.First) ?? 1;
            // A comment would otherwise be read as part of the options, or they as part of it.
            bool needsBlank = written[0].IsNew ||
                              above is Spaced last && (last.NeedsAfter || written[0].NeedsBefore);
            if(needsBlank) first = Math.Max(first, 1);
            note?.Invoke(new WrittenGap(above, written[0], heading, first));
            text.Append(Spacing.NewLines(first)).Append(Spacing.Join(written, note));
        }
    }


    // WRITE SOME
    // Returns a script file with only the entries that "include" returns true for, from any
    // section, and the numbers of the lines that those start on. If there is no title that can be
    // used, the file has another. An option of the script, or of a whole section, is left out if it
    // has a mistake or isn't recognized. The metadata is always left out, as it can't be heard.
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
    // Copies the options that can be used, and leaves the others empty. Both must be the same kind.
    //
    internal static void CopyGood(OptionsEntry from, OptionsEntry to) {
        to.Tempo = ScriptParser.ReadTempo(from.Tempo) is null ? "" : from.Tempo;
        to.Volume = ScriptParser.ReadVolume(from.Volume) is null ? "" : from.Volume;
        if(from is SectionOptionsEntry section && to is SectionOptionsEntry toSection) {
            toSection.Pitch = ScriptParser.ReadPitch(section.Pitch) is null ? "" : section.Pitch;
        }
    }


    // WRITE LINES
    // Leaves out any that are empty.
    //
    static string WriteLines(IEnumerable<string> lines) {
        return string.Join('\n', lines.Where(line => line != ""));
    }


    // WRITE OPTIONS LINE
    // Returns an empty string if the entry has nothing in it.
    //
    internal static string WriteOptionsLine(OptionsEntry entry) {
        string text = string.Join("; ", new[] {
            Setting("tempo", entry.Tempo),
            Setting("pitch", entry is SectionOptionsEntry section ? section.Pitch : ""),
            Setting("volume", entry.Volume), OneLine(entry.Unrecognized),
        }.Where(option => option != ""));
        return text == "" ? "" : $"[{text}]";
    }


    // WRITE METADATA
    // Returns an empty string if the entry has nothing in it.
    //
    internal static string WriteMetadata(MetadataEntry entry) {
        string field = OneLine(entry.Field).Trim(), value = OneLine(entry.Value).Trim();
        return field == "" && value == "" ? "" : $"{field}: {value}".TrimEnd();
    }


    // WRITE VOICE
    // Returns an empty string if the character has nothing in it.
    //
    internal static string WriteVoice(VoiceEntry voice) {
        string options = WriteOptions(voice.Voice, Setting("speed", voice.Speed),
                                      Setting("tempo", voice.Tempo),
                                      Setting("pitch", voice.Pitch),
                                      Setting("pan", voice.Pan),
                                      Setting("effect", voice.Effect),
                                      Setting("volume", voice.Volume),
                                      Setting("language", voice.Language), voice.Unrecognized);
        string mood = OneLine(voice.Mood);
        if(mood != "") options += $" [{mood}]";
        return WriteNamed(voice.Name, options);
    }


    // WRITE SOUND
    // Returns an empty string if the sound has nothing in it.
    //
    internal static string WriteSound(SoundEntry sound) {
        string path = SynthRecipe.IsRecipe(sound.Path) ? SynthRecipe.Tidy(sound.Path)
                                                       : OneLine(sound.Path);
        // With nothing first, it starts with the semicolon.
        string options = WriteOptions("", Setting("tempo", sound.Tempo),
                                      Setting("pitch", sound.Pitch),
                                      Setting("pan", sound.Pan),
                                      Setting("effect", sound.Effect),
                                      Setting("volume", sound.Volume),
                                      Setting("trim-start", sound.TrimStart),
                                      Setting("trim-end", sound.TrimEnd), sound.Unrecognized);
        return WriteNamed(sound.Name, path + options);
    }


    // WRITE PRONUNCIATION
    // Returns an empty string if the entry has nothing in it.
    //
    internal static string WritePronunciation(PronunciationEntry entry) {
        string options = WriteOptions(entry.Replacement,
                                      entry.MatchCase ? ScriptParser.MatchCaseOption : "",
                                      Setting("language", entry.Language), entry.Unrecognized);
        return WriteNamed(entry.Word, options);
    }


    // WRITE NAMED
    // Returns the name, a colon and the options, or an empty string if both are empty.
    //
    static string WriteNamed(string name, string options) {
        name = OneLine(name);
        return name == "" && options == "" ? "" : $"{name}: {options}".TrimEnd();
    }


    // WRITE ENTRY
    // Returns the block of the Script section, or an empty string if the entry has nothing in it.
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
            Setting("pitch", entry.Pitch), Setting("pan", entry.Pan),
            Setting("effect", entry.Effect), Setting("volume", entry.Volume),
            Setting("language", entry.Language), Setting("delay", entry.Delay),
            Setting("pause", entry.Pause), Setting("take", entry.Take),
            OneLine(entry.Unrecognized), mark,
        }.Where(option => option != ""));
        if(directions != "") directions = $"[{directions}] ";
        string named = $"{OneLine(entry.Speaker.Name)}: {directions}";
        if(entry.WordsOnNewLine && words != "") return named.TrimEnd() + "\n" + words;
        return (named + words).TrimEnd();
    }


    // WRITE CUE
    // Returns the cue as it is written in a script, in braces. "mark" is the option for its
    // bookmark, or an empty string if it has none.
    //
    static string WriteCue(SoundCue cue, string mark) {
        if(cue.IsPause) {
            string pause = $"{OneLine(cue.Sound.Name)} {OneLine(cue.Seconds)}".TrimEnd();
            return "{" + WriteOptions(pause, cue.Unrecognized, mark) + "}";
        }
        string seconds = OneLine(cue.LoopSeconds);
        string loop = !cue.Loop ? "" : seconds == "" ? "loop" : $"loop={seconds}";
        // With nothing first, it starts with the semicolon.
        return "{" + (cue.IsInline ? WriteInline(cue.Sound) : OneLine(cue.Sound.Name)) +
               WriteOptions("", cue.Stop ? "stop" : "", cue.Wait ? "wait" : "",
                                  cue.Under ? "under" : "", loop,
                                  Setting("volume", cue.Volume),
                                  Setting("tempo", cue.Tempo), Setting("pitch", cue.Pitch),
                                  Setting("pan", cue.Pan),
                                  Setting("effect", cue.Effect),
                                  Setting("ramp-start", cue.RampStart),
                                  Setting("ramp-end", cue.RampEnd),
                                  Setting("delay", cue.Delay), Setting("pause", cue.Pause),
                                  cue.Unrecognized, mark) + "}";
    }


    // WRITE INLINE
    // Returns a sound that is in a cue as it is written there: its name, if it has one, and its
    // recipe. That always has its brackets, or it would be read back as the name of a sound.
    //
    static string WriteInline(SoundEntry sound) {
        string name = OneLine(sound.Name), path = sound.Path.Trim();
        bool isRecipe = SynthRecipe.IsRecipe(path);
        path = isRecipe ? SynthRecipe.Tidy(path) : OneLine(path);
        if(path == "" || name == "" && !path.StartsWith('[')) path = $"[{path}]";
        return name == "" ? path : $"{name}: {path}";
    }


    // WRITE WORDS
    // Takes out any blank lines, which would end the dialog. Line breaks make no difference to the
    // speech, so that doesn't change it.
    //
    static string WriteWords(string words) {
        return string.Join('\n', words.ReplaceLineEndings("\n")
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
    }


    // WRITE OPTIONS
    // Returns "first", which is written even if it is empty, and then each of the options that
    // isn't empty, with semicolons between them.
    //
    static string WriteOptions(string first, params string[] options) {
        return string.Join("; ", options.Select(OneLine).Where(option => option != "")
                                        .Prepend(OneLine(first)));
    }


    // SETTING
    // Returns the option that gives the key this value, or an empty string if it has none.
    //
    static string Setting(string key, string value) {
        value = OneLine(value);
        return value == "" ? "" : $"{key}={value}";
    }


    // ONE LINE
    // Returns the text without the spaces around it, and with any line breaks made into spaces.
    //
    static string OneLine(string text) {
        return text.ReplaceLineEndings(" ").Trim();
    }


    // SAME NAME
    // Returns whether the names are the same but for upper and lower case.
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

        Options(IEnumerable<string> parts) {
            this.parts = parts.ToList();
        }


        // READ
        // "names" are the options that the text can have: if the first thing in it is one of those,
        // then what should come before them has been left out, and First is empty.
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
        // Removes the first setting that has the key and returns its value, or an empty string if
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
        // Removes an option that has no value. Returns whether it was there.
        //
        public bool TakeFlag(string flag) {
            return parts.RemoveAll(part => SameName(part, flag)) > 0;
        }
    }
}
