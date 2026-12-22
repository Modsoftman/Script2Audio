// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Says words and phrases differently from how TaskAGI would by itself, by sending it another
// spelling. The script keeps the usual one. Everything that needs to know which words those are
// asks this, so that what is sent, what is marked and what is out of date always agree.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;


// PRONUNCIATION
// One line of the Pronunciations section: "Word", which can be a phrase, is sent to TaskAGI as
// "Replacement". Line is where it is in the file, if it was read from one to turn into audio, and
// Entry is what it is in a document that is being edited, or null.
//
public record Pronunciation(string Word, string Replacement) {
    // Whether capitals and small letters have to be the same as in Word.
    public bool MatchCase { get; init; }

    // The language of the dialogs that it is for, or empty for all of them.
    public string Language { get; init; } = "";

    public int Line { get; init; }
    public PronunciationEntry Entry { get; init; }
}


// PRONOUNCED WORD
// A place in a text where a pronunciation is used.
//
public record PronouncedWord(int Start, int Length, Pronunciation Pronunciation);


// PRONOUNCER
// Finds the words of a list of pronunciations, and replaces them.
//
public class Pronouncer {
    // What finds the words for a dialog in one language. Group number i + 1 of Pattern is number i
    // of Lines. A text without any of Parts, in upper or lower case, can't match, and looking for
    // those is much faster. That is what most dialogs are, and all of them are looked through after
    // each letter that is typed.
    record Finder(Regex Pattern, List<Pronunciation> Lines, SearchValues<string> Parts);

    // What makes a word go on. Chinese, Japanese and Korean aren't here, because the first two have
    // no blanks between words, and Korean adds endings to them.
    const string InWord = @"[\p{L}\p{N}\p{M}_-[\p{IsHiragana}\p{IsKatakana}" +
                          @"\p{IsCJKUnifiedIdeographs}\p{IsHangulSyllables}]]";

    static readonly Regex StartsInWord = new Regex("^" + InWord);
    static readonly Regex EndsInWord = new Regex(InWord + "$");

    readonly List<Pronunciation> pronunciations = new();

    // The one for each language, made when it is first needed.
    readonly Dictionary<string, Finder> finders = new();


    // CONSTRUCTOR
    // Uses "pronunciations", without any that have a mistake, or are listed already.
    //
    public Pronouncer(IEnumerable<Pronunciation> pronunciations) {
        var keys = new HashSet<object>();
        foreach(Pronunciation line in pronunciations) {
            if(DescribeMistake(line) is null && keys.Add(KeyOf(line))) {
                this.pronunciations.Add(line);
            }
        }
    }


    // DESCRIBE MISTAKE
    // Returns what is wrong with "line", as a sentence without a capital letter, or null if nothing
    // is. This doesn't look for others like it.
    //
    internal static string DescribeMistake(Pronunciation line) {
        const string forbidden = ";[]{}";
        if(line.Word.Trim() == "") return "it needs a word or a phrase before the colon.";
        int index = line.Word.AsSpan().IndexOfAny(":" + forbidden);
        if(index >= 0) return $"the word or phrase can't contain '{line.Word[index]}'.";
        if(line.Replacement.Trim() == "") {
            return "it has no pronunciation. Write how to say it after the colon.";
        }
        index = line.Replacement.AsSpan().IndexOfAny(forbidden);
        if(index >= 0) return $"the pronunciation can't contain '{line.Replacement[index]}'.";
        if(!ScriptParser.HasWords(line.Replacement)) return "the pronunciation has nothing to say.";
        string language = Clean(line.Language);
        return language == "" || ScriptParser.Languages.Contains(language)
            ? null : $"the language must be one of {string.Join(", ", ScriptParser.Languages)}.";
    }


    // READ WORD
    // Returns the part of the text of "entry" from "start" to "end", if that is something that a
    // pronunciation can be for, or else null. It has to be in what a dialog says.
    //
    public static string ReadWord(ScriptEntry entry, int start, int end) {
        string said = ScriptComments.Mask(entry.Text);
        if(!entry.IsDialog || entry.Speaker is null || end > entry.Text.Length ||
           start <= said.IndexOf(':') || said[start..end] != entry.Text[start..end]) {
            return null;
        }
        bool isInBrackets = ScriptSearch.Brackets.Matches(said).Any(
            brackets => brackets.Index < end && brackets.Index + brackets.Length > start);
        string word = string.Join(' ', SplitWords(entry.Text[start..end]));
        bool isWord = DescribeMistake(new Pronunciation(word, "a")) is null;
        return !isInBrackets && isWord && ScriptParser.HasWords(word) ? word : null;
    }


    // KEY OF
    // Returns something that is the same for two lines if they are for the same words, so that only
    // one of them could ever be used.
    //
    internal static object KeyOf(Pronunciation line) {
        string word = string.Join(' ', SplitWords(line.Word.Replace('’', '\'')));
        return (line.MatchCase ? word : word.ToUpperInvariant(), line.MatchCase,
                Clean(line.Language));
    }


    // APPLY
    // Returns "text", the words of a dialog in "language", as TaskAGI should be sent them. The
    // language is null or empty if it isn't given. Moods stay as they are. "used" is called with
    // each pronunciation that is found, if it isn't null.
    //
    public string Apply(string text, string language, Action<Pronunciation> used = null) {
        List<PronouncedWord> words = Find(text, language);
        if(words.Count == 0) return text;
        var result = new StringBuilder();
        int start = 0;
        foreach(PronouncedWord word in words) {
            result.Append(text, start, word.Start - start)
                  .Append(word.Pronunciation.Replacement.Trim());
            start = word.Start + word.Length;
            used?.Invoke(word.Pronunciation);
        }
        return result.Append(text, start, text.Length - start).ToString();
    }


    // FIND
    // Returns the places in "text" from "start" on where a pronunciation is used, in order. They
    // don't overlap. "language" is as for Apply. What is in square brackets isn't said, so nothing
    // is found there.
    //
    public List<PronouncedWord> Find(string text, string language, int start = 0) {
        var words = new List<PronouncedWord>();
        if(pronunciations.Count == 0) return words;
        Finder finder = FinderFor(Clean(language));
        if(!text.AsSpan(start).ContainsAny(finder.Parts)) return words;
        foreach(Match brackets in ScriptSearch.Brackets.Matches(text, start)) {
            FindIn(start, brackets.Index);
            start = brackets.Index + brackets.Length;
        }
        FindIn(start, text.Length);
        return words;

        void FindIn(int from, int to) {
            Match match = finder.Pattern.Match(text, from, to - from);
            for(; match.Success; match = match.NextMatch()) {
                int number = 0;
                while(!match.Groups[number + 1].Success) number++;
                words.Add(new PronouncedWord(match.Index, match.Length, finder.Lines[number]));
            }
        }
    }


    // FINDER FOR
    // Returns what finds the words for a dialog in "language", which is empty if it isn't known.
    //
    Finder FinderFor(string language) {
        if(finders.TryGetValue(language, out Finder finder)) return finder;
        // The first of these that fits is the one that is used.
        List<Pronunciation> lines = pronunciations
            .Where(line => Clean(line.Language) == "" || Clean(line.Language) == language)
            .OrderByDescending(line => string.Join(' ', SplitWords(line.Word)).Length)
            .ThenBy(line => Clean(line.Language) == "")
            .ThenBy(line => !line.MatchCase).ToList();
        var pattern = new Regex(string.Join('|', lines.Select(PatternFor)),
                                RegexOptions.CultureInvariant);
        // The longest part without a blank or an apostrophe, as those can be written differently.
        string[] parts = lines.Select(line => SplitWords(line.Word).SelectMany(
            part => part.Split('\'', '’')).MaxBy(part => part.Length)).ToArray();
        return finders[language] = new Finder(
            pattern, lines, SearchValues.Create(parts, StringComparison.OrdinalIgnoreCase));
    }


    // PATTERN FOR
    // Returns what matches the word of "line", as a whole word, in a group of its own. A blank in
    // it can be a new line in the text, and either kind of apostrophe is the same.
    //
    static string PatternFor(Pronunciation line) {
        string word = line.Word.Trim();
        string text = string.Join(@"\s+", SplitWords(word).Select(
            part => Regex.Escape(part).Replace('’', '\'').Replace("'", "['’]")));
        return (StartsInWord.IsMatch(word) ? $"(?<!{InWord})" : "") +
               (line.MatchCase ? $"({text})" : $"((?i:{text}))") +
               (EndsInWord.IsMatch(word) ? $"(?!{InWord})" : "");
    }


    // SPLIT WORDS
    // Returns the parts of "text" between its blanks.
    //
    static string[] SplitWords(string text) {
        return text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
    }


    // CLEAN
    // Returns "language", which can be null, as it is in ScriptParser.Languages.
    //
    static string Clean(string language) => (language ?? "").Trim().ToLowerInvariant();
}
