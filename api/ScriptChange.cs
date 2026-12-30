// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The difference between a document at two moments: what to call it in the history, and where in
// the document it is.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;


// SCRIPT CHANGE
// Compares two states of one document.
//
public class ScriptChange {
    const string TrimStart = "trim start", TrimEnd = "trim end", Bookmark = "bookmark",
                 BookmarkName = "bookmark name";
    const int LongestQuote = 40;

    // How a setting is written in a description.
    enum Unit { Text, Number, Percent, Seconds, Flag, Words }

    // One setting of an entry. Flags are empty if they are off.
    record Setting(string Name, string Value, Unit Unit = Unit.Text);

    readonly DocumentState before, after;

    // The entries that are only in one of the states, and those that are in both but have changed,
    // as they are in both.
    readonly List<EntryState> added, removed;
    readonly List<(EntryState Before, EntryState After)> changed;

    bool IsTitleChanged => before.Title != after.Title;

    // Whether a chapter went to a file of its own, or came back from one.
    bool IsFileChanged => changed.Exists(pair => pair.Before.File != pair.After.File);

    // Whether only one thing changed, and what: an entry, or null for the title.
    readonly bool isSingle;
    readonly TextEntry subject;

    // The entry that was added or taken out, if that is all that changed, or null.
    readonly TextEntry started, ended;

    // The entry that the user moved, or null if that isn't known. Swapping two entries looks the
    // same whichever of them it was.
    readonly TextEntry moved;

    // The settings of the subject that changed, as they are in both states. This is null if it
    // changed from a dialog to a cue or a heading, or back.
    readonly List<(Setting Before, Setting After)> settings;

    // What to call it, as in "Change volume from 50% to 75% for character “Mara”".
    public string Description { get; }

    // Whether a letter was typed, or could have been, so that the next can be added to it.
    public bool IsTyping { get; }


    // CONSTRUCTOR
    // Both must be of the same document. "moved" is the entry that the user moved, or null if that
    // isn't known or none was.
    //
    public ScriptChange(DocumentState before, DocumentState after, TextEntry moved = null) {
        this.before = before;
        this.after = after;
        this.moved = moved;
        Dictionary<TextEntry, EntryState> old = before.All.ToDictionary(state => state.Entry);
        HashSet<TextEntry> now = after.All.Select(state => state.Entry).ToHashSet();
        added = after.All.Where(state => !old.ContainsKey(state.Entry)).ToList();
        removed = before.All.Where(state => !now.Contains(state.Entry)).ToList();
        changed = after.All.Where(state => old.TryGetValue(state.Entry, out EntryState last) &&
                                           (last.Text, last.File) != (state.Text, state.File))
                           .Select(state => (old[state.Entry], state)).ToList();

        // Changing a name changes it in the script too, which doesn't need to be said.
        HashSet<TextEntry> lines = changed.Select(pair => pair.After.Entry)
                                          .Where(entry => entry is not ScriptEntry).ToHashSet();
        changed.RemoveAll(pair => lines.Contains(pair.After.Speaker) ||
                                  lines.Contains(pair.After.Sound));

        isSingle = added.Count == 0 && removed.Count == 0 &&
                   changed.Count + (IsTitleChanged ? 1 : 0) == 1;
        if(isSingle && changed.Count == 1) {
            subject = changed[0].After.Entry;
            settings = CompareSettings(changed[0].Before, changed[0].After);
        }
        if(added.Count == 1 && removed.Count == 0 && changed.Count == 0 && !IsTitleChanged) {
            started = added[0].Entry;
        }
        if(removed.Count == 1 && added.Count == 0 && changed.Count == 0 && !IsTitleChanged) {
            ended = removed[0].Entry;
        }
        if(added.Count == 1 && removed.Count == 1 && changed.Count == 0 && !IsTitleChanged) {
            if(IsWithout(removed[0], added[0])) ended = removed[0].Entry;
            if(IsWithout(added[0], removed[0])) started = added[0].Entry;
        }
        IsTyping = isSingle && !IsFileChanged && ListTexts().Any(texts => {
            (_, _, string come) = Compare(texts.Before, texts.After);
            return CountLetters(come) <= 1 && come != "\n";
        });
        Description = Describe();
    }


    // CONTINUES
    // Returns whether this is more of the same as "last", the change before it, so that they are
    // one step for the user: the next letter in the same place, if it came soon enough after it,
    // which "isSoon" says. The last can also be one that added the entry. Deleting the last letter
    // of a field of the metadata takes its line out, which is more of the same too.
    //
    public bool Continues(ScriptChange last, bool isSoon) {
        if(isSoon && ended is MetadataEntry && (last.subject ?? last.started) == ended) {
            return new MetadataEntry { Text = removed[0].Text }.Value.Length <= 1;
        }
        bool isSame = last.started is not null ? subject == last.started
                                               : last.isSingle && subject == last.subject;
        if(!isSoon || !isSingle || !isSame) return false;
        return ListTexts().Any(texts => {
            (_, string gone, string come) = Compare(texts.Before, texts.After);
            return CountLetters(gone) + CountLetters(come) == 1 && come != "\n";
        });
    }

    // A blank at the end of a setting isn't in the script until a letter comes after it, so the two
    // are one.
    static int CountLetters(string text) => text.Trim(' ') == "" ? text.Length
                                                                 : text.TrimStart(' ').Length;


    // IS WITHOUT
    // Returns whether "comments" is all that MetadataForm leaves of "line" when that is taken out.
    //
    static bool IsWithout(EntryState line, EntryState comments) {
        return line.Entry is MetadataEntry && comments.Entry is MetadataEntry &&
               !ScriptComments.IsComment(line.Text) && comments.Text != "" &&
               comments.Text == string.Join(
                   '\n', ScriptComments.Separate(line.Text).Comments.Select(line => line.Text));
    }


    // LIST TEXTS
    // Returns the texts that could have been typed in for a single change: the whole text of the
    // entry or the title, and the setting if only one changed. A letter in the box of a
    // setting can change more than a letter of the text.
    //
    List<(string Before, string After)> ListTexts() {
        if(IsTitleChanged) return [(before.Title, after.Title)];
        var texts = new List<(string, string)> { (changed[0].Before.Text, changed[0].After.Text) };
        if(settings is [({ Unit: not Unit.Flag } old, Setting now)]) {
            texts.Add((old.Value, now.Value));
        }
        return texts;
    }


    // PLACE
    // Where the document changed, for the user to look at now that it is "after": in the first
    // entry that changed or was added, or next to one that was removed.
    //
    public HistoryPlace Place {
        get {
            // A sound or character that was added along with a change to part of the script is only
            // there for it.
            bool isForScript = added.TrueForAll(state => state.Entry is not ScriptEntry) &&
                               changed.Exists(pair => pair.After.Entry is ScriptEntry);
            if(added.Count > 0 && !isForScript) {
                EntryState shown = added.Find(state => state.Entry is ScriptEntry) ?? added[0];
                return new HistoryPlace(shown.Entry, shown.Text.Length);
            }
            if(changed.Count > 0) {
                (EntryState Before, EntryState After) shown = changed[^1];
                return new HistoryPlace(shown.After.Entry,
                                        FindEnd(shown.Before.Text, shown.After.Text));
            }
            if(removed.Count > 0) {
                EntryState gone = removed.Find(state => state.Entry is ScriptEntry) ?? removed[0];
                IReadOnlyList<EntryState> old = ListOf(before, gone), now = ListOf(after, gone);
                int index = Math.Min(old.ToList().IndexOf(gone), now.Count - 1);
                return new HistoryPlace(index < 0 ? null : now[index].Entry, 0);
            }
            if(IsTitleChanged) {
                return new HistoryPlace(null, FindEnd(before.Title, after.Title));
            }
            if(IsOnlyLayout) {
                // Next to the blank lines that were added or taken away, or under the heading.
                EntryState near = before.All.Zip(after.All)
                    .FirstOrDefault(pair => !pair.First.HasBlanksOf(pair.Second)).Second;
                string section = ChangedHeading.Key ??
                    after.SectionBlanks.Except(before.SectionBlanks).FirstOrDefault().Key;
                near ??= section?.ToLowerInvariant() switch {
                    "metadata"       => after.Metadata.FirstOrDefault(),
                    "voices"         => after.Voices.FirstOrDefault(),
                    "sounds"         => after.Sounds.FirstOrDefault(),
                    "pronunciations" => after.Pronunciations.FirstOrDefault(),
                    "script"         => after.Entries.FirstOrDefault(),
                    _                => after.All.LastOrDefault(),
                };
                return new HistoryPlace(near?.Entry, 0);
            }
            EntryState moved = before.All.Zip(after.All)
                .FirstOrDefault(pair => pair.First.Entry != pair.Second.Entry).Second;
            return new HistoryPlace(moved?.Entry, 0);

            static int FindEnd(string old, string now) {
                (int start, _, string come) = Compare(old, now);
                return start + come.Length;
            }
        }
    }


    // LIST OF
    // Returns the section of the document that the state is for.
    //
    static IReadOnlyList<EntryState> ListOf(DocumentState document, EntryState state) {
        return state.Entry switch {
            MetadataEntry      => document.Metadata,
            VoiceEntry         => document.Voices,
            SoundEntry         => document.Sounds,
            PronunciationEntry => document.Pronunciations,
            _                  => document.Entries,
        };
    }


    // COMPARE
    // Returns the one part that differs between the texts: where it starts, what was there and what
    // is there instead.
    //
    static (int Start, string Removed, string Added) Compare(string old, string now) {
        int start = old.AsSpan().CommonPrefixLength(now);
        int end = 0, most = Math.Min(old.Length, now.Length) - start;
        while(end < most && old[^(end + 1)] == now[^(end + 1)]) end++;
        return (start, old[start..^end], now[start..^end]);
    }

    // The heading of a section whose capitals changed, by its name, or nulls.
    KeyValuePair<string, string> ChangedHeading =>
        after.SectionHeadings.Except(before.SectionHeadings)
             .Concat(before.SectionHeadings.Except(after.SectionHeadings)).FirstOrDefault();

    // Whether nothing but the blank lines or the headings of the sections changed.
    bool IsOnlyLayout =>
        added.Count == 0 && removed.Count == 0 && changed.Count == 0 && !IsTitleChanged &&
        before.All.Select(state => state.Entry).SequenceEqual(
            after.All.Select(state => state.Entry));

    string Describe() {
        if(added.Count > 0 && removed.Count > 0) {
            return started is not null ? $"Add {Name(added[0], after)}"
                : ended is not null ? $"Delete {Name(removed[0], before)}"
                : "Change several entries";
        }
        if(added.Count > 0) return DescribeAdded();
        if(removed.Count > 0) return DescribeRemoved();
        if(IsOnlyLayout) {
            string heading = ChangedHeading.Key;
            return heading is null ? "Change the blank lines"
                                   : $"Change the capitals of {Quote(heading)}";
        }
        if(changed.Count == 0 && !IsTitleChanged) return DescribeMove();
        if(!isSingle) return "Change several entries";
        return IsTitleChanged
            ? DescribeSetting(new Setting("title", before.Title), new Setting("title", after.Title))
            : DescribeChanged();
    }

    string DescribeAdded() {
        // A cue or dialog can be added along with a sound or character for it.
        List<EntryState> main = added.Where(state => state.Entry is ScriptEntry).ToList();
        if(main.Count == 0) main = added;
        List<EntryState> written = main.Where(state => state.Text.Trim() != "").ToList();
        if(written.Count == 0) {
            return main[0].Entry switch {
                MetadataEntry      => "Start a new metadata field",
                VoiceEntry         => "Start a new character",
                SoundEntry         => "Start a new sound",
                PronunciationEntry => "Start a new pronunciation",
                _                  => "Start a new entry",
            };
        }
        bool isSplit = changed.Count == 1 &&
                       written.All(state => changed[0].Before.Text.Contains(Unnamed(state)));
        if(isSplit && ScriptComments.IsComment(changed[0].Before.Text) &&
           !ScriptComments.IsComment(changed[0].After.Text)) {
            return $"Uncomment {written.Count + 1} entries";
        }
        if(isSplit) return $"Split {Name(changed[0].Before, before)}";
        return written.Count == 1 ? $"Add {Name(written[0], after)}"
                                  : $"Add {written.Count} entries";
    }


    // UNNAMED
    // Returns the text without its character's name and its settings, which a dialog split off
    // another is given, and loses when it is joined back.
    //
    static string Unnamed(EntryState state) {
        string text = state.Text;
        if(state.Speaker is null) return text.Trim();
        text = text[(text.IndexOf(':') + 1)..].Trim();
        Match settings = ScriptParser.Direction.Match(text);
        string words = settings.Success && settings.Index == 0
            ? text[settings.Length..].Trim() : "";
        return words == "" ? text : words;
    }

    string DescribeRemoved() {
        List<EntryState> written = removed.Where(state => state.Text.Trim() != "").ToList();
        if(written.Count == 0 || changed.Count == 1 && changed[0].Before.Text.Trim() == "") {
            return "Delete an empty entry";
        }
        // A chapter in a file of its own goes as a whole.
        if(written.Count > 1 && written[0].File is not null &&
           written.Count(state => state.File is not null) == 1) {
            return $"Delete {Name(written[0], before)} and all that is in it";
        }
        if(written.Count > 1) return $"Delete {written.Count} entries";
        bool isJoined = changed.Count == 1 &&
                        changed[0].After.Text.Contains(Unnamed(written[0]));
        return isJoined
            ? $"Join {Name(written[0], before)} to {Name(changed[0].Before, before)}"
            : $"Delete {Name(written[0], before)}";
    }

    string DescribeMove() {
        EntryState state = before.All.FirstOrDefault(state => state.Entry == moved);
        if(state is null) return "Change the order";
        int from = before.All.ToList().FindIndex(state => state.Entry == moved);
        int to = after.All.ToList().FindIndex(state => state.Entry == moved);
        return $"Move {Name(state, before)} {(to < from ? "up" : "down")}";
    }

    string DescribeChanged() {
        (EntryState old, EntryState now) = changed[0];
        if(old.File != now.File) {
            return now.File is null ? $"Bring {Name(now, after)} back into the script"
                                    : $"Move {Name(now, after)} to a file";
        }
        bool wasComment = ScriptComments.IsComment(old.Text);
        bool isComment = ScriptComments.IsComment(now.Text);
        if(old.Text.Trim() != "" && now.Text.Trim() != "") {
            if(isComment && !wasComment) return $"Comment out {Name(old, before)}";
            if(wasComment && !isComment) return $"Uncomment {Name(now, after)}";
            if(isComment) return $"Change {Name(old, before)}";
        }
        if(now.Entry is OptionsEntry) {
            // This line is always there, so it isn't added or cleared.
            if(settings.Count == 0) return $"Change the options of {Name(now, after)}";
        } else if(old.Text.Trim() == "") {
            return $"Add {Name(now, after)}";
        } else if(now.Text.Trim() == "") {
            return $"Clear {Name(old, before)}";
        }
        if(settings is null) return $"Change {Quote(old.Text)} to {Quote(now.Text)}";

        string name = Name(now, after);
        if(settings.Count == 0) {
            int added = ScriptComments.Separate(now.Text).Comments.Count -
                        ScriptComments.Separate(old.Text).Comments.Count;
            if(added != 0) {
                return added > 0 ? $"Add a comment to {name}" : $"Remove a comment from {name}";
            }
            if(ScriptComments.Separate(now.Text).Content ==
               ScriptComments.Separate(old.Text).Content) {
                return $"Change a comment of {name}";
            }
            bool hasNewLine = now.Text.Count(c => c == '\n') > old.Text.Count(c => c == '\n');
            return hasNewLine ? $"Add a new line to {name}" : $"Change the spacing of {name}";
        }

        // Choosing a voice also sets what the voice can do.
        List<(Setting Before, Setting After)> shown =
            settings.Where(pair => pair.After.Name == "voice").ToList();
        if(shown.Count == 0) shown = settings;
        // The name of a bookmark comes and goes with it.
        if(shown.Any(pair => pair.After.Name == Bookmark)) {
            shown = shown.Where(pair => pair.After.Name != BookmarkName).ToList();
        }

        (Setting first, Setting second) = shown[0];
        if(shown.Count == 1 && first.Unit == Unit.Words) {
            return DescribeWords(first.Value, second.Value, name);
        }
        if(shown.Count == 1 && first is { Name: "name" or "title", Value: not "" } &&
           second.Value != "") {
            return $"Rename {Name(old, before)} to {Quote(second.Value)}";
        }
        if(shown.Count == 1 && second.Name == Bookmark) {
            string link = second.Value == "" ? "from" : "to";
            return $"{DescribeSetting(first, second)} {link} {name}";
        }
        if(shown.Count > 2 || shown.Count > 1 && shown.Any(pair => pair.After.Unit == Unit.Words)) {
            return $"Edit {name}";
        }
        string description = string.Join(" and ", shown.Select((pair, i) => {
            string part = DescribeSetting(pair.Before, pair.After);
            return i == 0 ? part : char.ToLowerInvariant(part[0]) + part[1..];
        }));
        return $"{description} for {name}";
    }


    // DESCRIBE SETTING
    // Returns what happened to a setting, without saying whose it is.
    //
    static string DescribeSetting(Setting old, Setting now) {
        if(now.Name == Bookmark) return now.Value == "" ? "Remove the bookmark" : "Add a bookmark";
        if(now.Unit == Unit.Flag) return $"Turn {(now.Value == "" ? "off" : "on")} {now.Name}";
        if(old.Value == "") return $"Set {now.Name} to {Write(now)}";
        if(now.Value == "") return $"Clear {now.Name} (it was {Write(old)})";
        return $"Change {now.Name} from {Write(old)} to {Write(now)}";
    }


    // WRITE
    // Returns the setting's value, with its unit if it is a number.
    //
    static string Write(Setting setting) {
        string value = setting.Value;
        double number = SoundSampler.ReadNumber(value) ?? double.NaN;
        if(setting.Unit == Unit.Text || double.IsNaN(number)) return Quote(value);
        return setting.Unit switch {
            Unit.Percent => $"{value}%",
            Unit.Seconds => number == 1 ? $"{value} second" : $"{value} seconds",
            _            => value,
        };
    }


    // DESCRIBE WORDS
    // Returns what happened to the words of a dialog. "name" is what to call the dialog.
    //
    static string DescribeWords(string old, string now, string name) {
        (int start, string gone, string come) = Compare(old, now);
        if(gone == "") return $"Add {WriteText(come)} to {name}";
        if(come == "") return $"Delete {WriteText(gone)} from {name}";

        // Part of a word says little, so this takes in the rest of it.
        int end = old.Length - start - gone.Length;
        while(start > 0 && !char.IsWhiteSpace(now[start - 1])) start--;
        while(end > 0 && !char.IsWhiteSpace(now[^end])) end--;
        return $"Change {Quote(old[start..^end])} to {Quote(now[start..^end])} in {name}";

        static string WriteText(string text) {
            if(text.Trim() != "") return Quote(text);
            return text.Contains('\n') ? "a new line" : "a space";
        }
    }


    // NAME
    // Returns what to call the entry, such as "Mara's dialog “Who's there?”". The state is from
    // "document".
    //
    static string Name(EntryState state, DocumentState document) {
        if(ScriptComments.IsComment(state.Text)) return $"comment {Quote(state.Text)}";
        switch(Parse(state, document)) {
        case VoiceOptionsEntry:
            return "all the voices";
        case SoundOptionsEntry:
            return "all the sounds";
        case OptionsEntry:
            return "the script";
        case MetadataEntry metadata:
            return BookMetadata.FindField(metadata.Field) is string field
                ? $"the {field.ToLowerInvariant()}" : "a metadata field";
        case VoiceEntry voice:
            return voice.Name == "" ? "a character" : $"character {Quote(voice.Name)}";
        case SoundEntry sound:
            return sound.Name == "" ? "a sound" : $"sound {Quote(sound.Name)}";
        case PronunciationEntry pronunciation:
            return pronunciation.Word == "" ? "a pronunciation"
                                            : $"the pronunciation of {Quote(pronunciation.Word)}";
        case ScriptEntry { Cue: SoundCue cue }:
            if(cue.IsPause) return "a pause";
            return cue.Label == "" ? "a sound cue" : $"sound cue {Quote(cue.Label)}";
        case ScriptEntry { IsDivision: true } division:
            string level = LevelName(division);
            return division.Title == "" ? $"a {level}" : $"{level} {Quote(division.Title)}";
        case ScriptEntry entry:
            string name = entry.Speaker is null ? "the text" : $"{entry.Speaker.Name}'s dialog";
            return entry.Words == "" ? name : $"{name} {Quote(entry.Words)}";
        default:
            throw new ArgumentException("It isn't from any section.", nameof(state));
        }
    }

    static string LevelName(ScriptEntry division) {
        return division.Level == DivisionLevel.Chapter ? "chapter" : "section";
    }


    // QUOTE
    // Returns the text on one line, in quotation marks, and without its end if it is long.
    //
    internal static string Quote(string text) {
        text = string.Join(' ', text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
        if(text.Length > LongestQuote) {
            // This doesn't cut a character in two, as some, such as emoji, take several chars.
            int length = 0, next = StringInfo.GetNextTextElementLength(text);
            while(length + next < LongestQuote) {
                length += next;
                next = StringInfo.GetNextTextElementLength(text, length);
            }
            text = text[..length].TrimEnd() + "…";
        }
        return $"“{text}”";
    }


    // PARSE
    // Returns a copy of the entry, as it was in "document", to read the settings from.
    //
    static TextEntry Parse(EntryState state, DocumentState document) {
        switch(state.Entry) {
        case VoiceOptionsEntry:
            return new VoiceOptionsEntry { Text = state.Text };
        case SoundOptionsEntry:
            return new SoundOptionsEntry { Text = state.Text };
        case OptionsEntry:
            return new OptionsEntry { Text = state.Text };
        case MetadataEntry:
            return new MetadataEntry { Text = state.Text };
        case VoiceEntry:
            return new VoiceEntry { Text = state.Text };
        case SoundEntry:
            return new SoundEntry { Text = state.Text };
        case PronunciationEntry:
            return new PronunciationEntry { Text = state.Text };
        default:
            // An unusual name only counts as one if it is listed.
            var copy = new ScriptDocument();
            foreach(EntryState voice in document.Voices) {
                copy.Voices.Add(new VoiceEntry { Text = voice.Text });
            }
            return new ScriptEntry(copy, state.Text);
        }
    }


    // COMPARE SETTINGS
    // Returns the settings that differ between two states of the same entry, the first from
    // "before" and the second from "after". This is null if they don't have the same ones.
    //
    List<(Setting Before, Setting After)> CompareSettings(EntryState old, EntryState now) {
        TextEntry first = Parse(old, before), second = Parse(now, after);
        if(first is ScriptEntry a && second is ScriptEntry b &&
           (a.IsDialog != b.IsDialog || a.IsDivision != b.IsDivision)) {
            return null;
        }
        return ReadSettings(first).Zip(ReadSettings(second))
                                  .Where(pair => pair.First != pair.Second).ToList();
    }


    // READ SETTINGS
    // Entries of the same kind have their settings in the same order.
    //
    static Setting[] ReadSettings(TextEntry entry) {
        const string Unrecognized = "what isn't recognized";
        return entry switch {
            SectionOptionsEntry section => [
                new("tempo", section.Tempo, Unit.Number),
                new("pitch", section.Pitch, Unit.Number),
                new("volume", section.Volume, Unit.Percent),
                new(Unrecognized, section.Unrecognized),
            ],
            OptionsEntry options => [
                new("tempo", options.Tempo, Unit.Number),
                new("volume", options.Volume, Unit.Percent),
                new(Unrecognized, options.Unrecognized),
            ],
            MetadataEntry metadata => [
                new("field", metadata.Field),
                new("value", metadata.Value),
            ],
            VoiceEntry voice => [
                new("name", voice.Name),
                new("voice", voice.Voice),
                new("default mood", voice.Mood),
                new("speed", voice.Speed, Unit.Number),
                new("tempo", voice.Tempo, Unit.Number),
                new("pitch", voice.Pitch, Unit.Number),
                new("pan", voice.Pan, Unit.Number),
                new("effect", voice.Effect),
                new("volume", voice.Volume, Unit.Percent),
                new("language", voice.Language),
                new(Unrecognized, voice.Unrecognized),
            ],
            SoundEntry sound => [
                new("name", sound.Name),
                new("file", sound.Path),
                new("tempo", sound.Tempo, Unit.Number),
                new("pitch", sound.Pitch, Unit.Number),
                new("pan", sound.Pan, Unit.Number),
                new("effect", sound.Effect),
                new("volume", sound.Volume, Unit.Percent),
                new(TrimStart, sound.TrimStart, Unit.Seconds),
                new(TrimEnd, sound.TrimEnd, Unit.Seconds),
                new(Unrecognized, sound.Unrecognized),
            ],
            PronunciationEntry pronunciation => [
                new("word", pronunciation.Word),
                new("how to say it", pronunciation.Replacement),
                Flag("“match case”", pronunciation.MatchCase),
                new("language", pronunciation.Language),
                new(Unrecognized, pronunciation.Unrecognized),
            ],
            ScriptEntry { Cue: SoundCue cue } block => [
                new("sound", cue.Sound.Name),
                new("recipe", cue.IsInline ? cue.Sound.Path : ""),
                Flag("“stop”", cue.Stop),
                Flag("“wait”", cue.Wait),
                Flag("“under”", cue.Under),
                Flag("“loop”", cue.Loop),
                new("loop length", cue.LoopSeconds, Unit.Seconds),
                new("volume", cue.Volume, Unit.Percent),
                new("tempo", cue.Tempo, Unit.Number),
                new("pitch", cue.Pitch, Unit.Number),
                new("pan", cue.Pan, Unit.Number),
                new("effect", cue.Effect),
                new("start ramp", cue.RampStart, Unit.Seconds),
                new("end ramp", cue.RampEnd, Unit.Seconds),
                new("delay", cue.Delay, Unit.Seconds),
                new("pause", cue.Pause, Unit.Seconds),
                new("length", cue.Seconds, Unit.Seconds),
                Flag(Bookmark, block.IsMarked),
                new(BookmarkName, block.BookmarkName),
                new(Unrecognized, cue.Unrecognized),
            ],
            ScriptEntry { IsDivision: true } division => [
                new("kind", LevelName(division)),
                new("title", division.Title),
            ],
            ScriptEntry dialog => [
                new("character", dialog.Speaker?.Name ?? ""),
                new("mood", dialog.Mood),
                new("speed", dialog.Speed, Unit.Number),
                new("tempo", dialog.Tempo, Unit.Number),
                new("pitch", dialog.Pitch, Unit.Number),
                new("pan", dialog.Pan, Unit.Number),
                new("effect", dialog.Effect),
                new("volume", dialog.Volume, Unit.Percent),
                new("language", dialog.Language),
                new("delay", dialog.Delay, Unit.Seconds),
                new("pause", dialog.Pause, Unit.Seconds),
                new("take", dialog.Take, Unit.Number),
                Flag(Bookmark, dialog.IsMarked),
                new(BookmarkName, dialog.BookmarkName),
                new(Unrecognized, dialog.Unrecognized),
                new("words", dialog.Words, Unit.Words),
            ],
            _ => [],
        };

        static Setting Flag(string name, bool isOn) => new(name, isOn ? "on" : "", Unit.Flag);
    }
}
