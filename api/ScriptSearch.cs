// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Find and replace for a document. It searches the text of the entries as it is written, so that
// what it finds is in the same place in the GUI's text boxes.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;


// SEARCH SCOPE
// Which parts of a script to search: only the words that the characters say, everything in the
// Script section, or the whole file.
//
public enum SearchScope { Dialog, Script, Everywhere }


// SEARCH OPTIONS
// What to look for, and where. Nothing matches an empty text.
//
public record SearchOptions(string Text, SearchScope Scope = SearchScope.Everywhere,
                            bool MatchCase = false, bool WholeWords = false);


// SEARCH MATCH
// A place where the text was found. Entry is null if it is in the title.
//
public record SearchMatch(TextEntry Entry, int Start, int Length) {
    public int End => Start + Length;
}


// SCRIPT SEARCH
// Finds text in one document, and replaces it.
//
public class ScriptSearch {
    // Brackets hold directions or refer to a heading, and nobody says what is in them.
    internal static readonly Regex Brackets = new Regex(@"\[[^\[\]]*\]");

    // A new line in a dialog, with any blanks around it, which all sound the same as one blank.
    const string LineBreak = @"[ \t]*\n[ \t]*";

    readonly ScriptDocument document;


    // CONSTRUCTOR
    // Searches "document", as it is each time.
    //
    public ScriptSearch(ScriptDocument document) {
        this.document = document;
    }


    // LIST ENTRIES
    // Returns all the entries in the order that they are shown, after null for the title.
    //
    List<TextEntry> ListEntries() => [
        null, .. document.OptionsList, .. document.Metadata, .. document.VoiceOptionsList,
        .. document.Voices, .. document.SoundOptionsList, .. document.Sounds,
        .. document.Pronunciations,
        .. document.Entries,
    ];

    string TextOf(TextEntry entry) => entry is null ? document.Title : entry.Text;


    // FIND ALL
    // Returns every match for "options", in order. They don't overlap.
    //
    public List<SearchMatch> FindAll(SearchOptions options) {
        return ListEntries().SelectMany(entry => FindIn(entry, options)).ToList();
    }


    // FIND IN
    // Returns the matches for "options" in "entry", or in the title if that is null. In a dialog,
    // a blank also matches a new line, so a match can be longer than the text to find.
    //
    List<SearchMatch> FindIn(TextEntry entry, SearchOptions options) {
        var matches = new List<SearchMatch>();
        if(options.Text == "") return matches;
        string text = TextOf(entry);
        bool isDialog = entry is ScriptEntry { IsDialog: true };
        string blank = isDialog ? $"(?:{LineBreak}| )" : " ";
        var pattern = new Regex(string.Join(blank, options.Text.Split(' ').Select(Regex.Escape)),
                                RegexOptions.CultureInvariant |
                                (options.MatchCase ? RegexOptions.None : RegexOptions.IgnoreCase));
        foreach((int start, int end) in ListParts(entry, text, options.Scope)) {
            int from = start;
            while(true) {
                Match found = pattern.Match(text, from, end - from);
                if(!found.Success) break;
                if(options.WholeWords && !IsWhole(text, found.Index, found.Length)) {
                    from = found.Index + 1;
                    continue;
                }
                matches.Add(new SearchMatch(entry, found.Index, found.Length));
                from = found.Index + found.Length;
            }
        }
        return matches;
    }


    // LIST PARTS
    // Returns where each part of "text" that "scope" includes starts and ends. "text" is that of
    // "entry", or the title if that is null. A match can't go from one part into another.
    //
    static List<(int Start, int End)> ListParts(TextEntry entry, string text, SearchScope scope) {
        if(scope == SearchScope.Everywhere) return [(0, text.Length)];
        if(entry is not ScriptEntry part) return [];
        if(scope == SearchScope.Script) return [(0, text.Length)];
        if(!part.IsDialog) return [];

        // Nobody says a comment either. The masked text has its brackets and colons where they
        // are in the text, without any that are in a comment.
        string said = ScriptComments.Mask(text);
        var parts = new List<(int, int)>();
        int start = part.Speaker is null ? 0 : said.IndexOf(':') + 1;
        foreach(Match brackets in Brackets.Matches(said, start)) {
            parts.Add((start, brackets.Index));
            start = brackets.Index + brackets.Length;
        }
        parts.Add((start, text.Length));
        // The comments are taken out of the parts that they are in.
        foreach((int at, int length) in ScriptComments.FindRanges(text)) {
            int end = at + length;
            parts = parts.SelectMany(p => p.Item2 <= at || p.Item1 >= end
                ? [p]
                : new[] { (p.Item1, Math.Max(p.Item1, at)), (Math.Min(p.Item2, end), p.Item2) }
                      .Where(q => q.Item1 < q.Item2)).ToList();
        }
        return parts;
    }


    // IS WHOLE
    // Returns whether the "length" characters at "start" in "text" don't begin or end inside a
    // word.
    //
    static bool IsWhole(string text, int start, int length) {
        int end = start + length;
        return !(start > 0 && IsInWord(text[start - 1]) && IsInWord(text[start])) &&
               !(end < text.Length && IsInWord(text[end - 1]) && IsInWord(text[end]));

        static bool IsInWord(char c) => char.IsLetterOrDigit(c) || c == '_';
    }


    // JOIN LINES
    // Returns "text", which is from a dialog, on one line, as it has to be to find it.
    //
    public static string JoinLines(string text) => Regex.Replace(text, LineBreak, " ");


    // FIND NEXT
    // Returns the first match for "options" that starts at "position" in "entry", which is null for
    // the title, or after it. After the last, it goes on from the top. Returns null if there are
    // none.
    //
    public SearchMatch FindNext(SearchOptions options, TextEntry entry, int position) {
        List<SearchMatch> matches = FindAll(options);
        Func<SearchMatch, bool> isBefore = IsBefore(entry, position);
        return matches.Find(match => !isBefore(match)) ?? matches.FirstOrDefault();
    }


    // FIND PREVIOUS
    // Returns the last match for "options" that starts before "position" in "entry", which is null
    // for the title. Before the first, it goes on from the end. Returns null if there are none.
    //
    public SearchMatch FindPrevious(SearchOptions options, TextEntry entry, int position) {
        List<SearchMatch> matches = FindAll(options);
        Func<SearchMatch, bool> isBefore = IsBefore(entry, position);
        return matches.FindLast(match => isBefore(match)) ?? matches.LastOrDefault();
    }


    // IS BEFORE
    // Returns what tells whether a match starts before "position" in "entry".
    //
    Func<SearchMatch, bool> IsBefore(TextEntry entry, int position) {
        // The title is null, which a set can hold too.
        HashSet<TextEntry> before = ListEntries().TakeWhile(other => other != entry).ToHashSet();
        return match => match.Entry == entry ? match.Start < position
                                             : before.Contains(match.Entry);
    }


    // REPLACE
    // Puts "replacement", which is one line, in place of "match", which has to be as it was found.
    // Any new line in the match goes with it.
    // A new name for a character or a sound changes the entries that use it too. A name that this
    // gives to an entry of the script isn't listed until ScriptDocument.AddMissing is called.
    //
    public void Replace(SearchMatch match, string replacement) {
        SetText(match.Entry, ReplaceIn(match.Entry, [match], replacement));
    }


    // REPLACE ALL
    // Does the same with "replacement" for every match for "options". Returns how many there were.
    //
    public int ReplaceAll(SearchOptions options, string replacement) {
        // The new texts are all worked out first, as changing one can change others. The script
        // comes before the lists: the entries that already have a character's new name then stay
        // as they are when the character gets it, instead of having it replaced again.
        List<SearchMatch> found = FindAll(options);
        List<(TextEntry Entry, string Text)> changes = ListEntries()
            .Select(entry => (Entry: entry, Matches: found.Where(m => m.Entry == entry).ToList()))
            .Where(pair => pair.Matches.Count > 0)
            .Select(pair => (pair.Entry, ReplaceIn(pair.Entry, pair.Matches, replacement)))
            .OrderBy(change => change.Entry is ScriptEntry ? 0 : 1).ToList();
        foreach((TextEntry entry, string text) in changes) SetText(entry, text);
        return found.Count;
    }


    // REPLACE IN
    // Returns the text of "entry", or the title if that is null, with "replacement" in place of
    // "matches", which are all in it and in order.
    //
    string ReplaceIn(TextEntry entry, IEnumerable<SearchMatch> matches, string replacement) {
        string text = TextOf(entry);
        var result = new StringBuilder();
        int start = 0;
        foreach(SearchMatch match in matches) {
            result.Append(text, start, match.Start - start).Append(replacement);
            start = match.End;
        }
        result.Append(text, start, text.Length - start);
        // A line that this has emptied would divide the dialog in two.
        return entry is ScriptEntry { IsDialog: true }
            ? ScriptDocument.BlankLines.Replace(result.ToString(), "\n") : result.ToString();
    }

    void SetText(TextEntry entry, string text) {
        if(entry is null) {
            document.Title = text;
        } else {
            entry.Text = text;
        }
    }


    // DESCRIBE
    // Returns what to call replacing every "text" with "replacement" in the history.
    //
    public static string Describe(string text, string replacement) {
        string with = replacement == "" ? "nothing" : ScriptChange.Quote(replacement);
        return $"Replace {ScriptChange.Quote(text)} with {with}";
    }
}
