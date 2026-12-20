// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Numbers the chapters and sections of a script, for the number signs in their titles, and for the
// dialogs that refer to them.

using System;
using System.Text.RegularExpressions;


// DIVISION COUNTER
// Goes through a script from its start, and knows which chapter and section it has got to. Every
// heading with a title is counted, whether or not its title has the number in it: chapters as 1, 2
// and 3, and the sections of the second chapter as 2.1 and 2.2. Those before any chapter are 1, 2
// and 3 too. A heading without a title is a mistake, which LiveMix leaves out, so it isn't counted
// by anything else either.
//
public class DivisionCounter {
    // What refers to the title of the script, or to the number or the title of the chapter or
    // section that a dialog is in.
    internal const string ReferencePattern = @"\[\s*(#{1,3})\s*(title)?\s*\]";

    // The start of that, or of square brackets that were probably meant as one. A bookmark has the
    // sign too.
    internal const string StartPattern = @"\[\s*#(?!mark)";

    static readonly Regex Reference = new Regex(ReferencePattern, RegexOptions.IgnoreCase);

    static readonly Regex Bracketed =
        new Regex(StartPattern + @"[^\[\]]*\]", RegexOptions.IgnoreCase);

    static readonly Regex Signs = new Regex("#+");

    readonly string title;
    int chapter, section;
    string chapterTitle, sectionTitle;

    string SectionNumber => chapter == 0 ? $"{section}" : $"{chapter}.{section}";


    // CONSTRUCTOR
    // Starts before any headings. "title" is the script's, as its first line has it.
    //
    public DivisionCounter(string title) {
        this.title = ScriptParser.CleanTitle(title);
    }


    // ADD
    // Goes on to the next heading, with its "level" and its title, "heading". Returns that with
    // its number in place of each number sign, or of several together.
    //
    public string Add(DivisionLevel level, string heading) {
        heading = heading.Trim();
        if(level == DivisionLevel.None || heading == "") return heading;
        if(level == DivisionLevel.Chapter) {
            chapter++;
            section = 0;
            sectionTitle = null;
            return chapterTitle = Signs.Replace(heading, $"{chapter}");
        }
        section++;
        return sectionTitle = Signs.Replace(heading, SectionNumber);
    }


    // HAS REFERENCE
    // Returns whether "text", the words of a dialog, has anything for Expand to do.
    //
    public static bool HasReference(string text) => text.Contains('#') && Bracketed.IsMatch(text);


    // EXPAND
    // Returns "text", from a dialog that comes after the headings added so far, with the numbers
    // and titles that it refers to. Calls "report" with the place in "text" and what is wrong, as a
    // sentence without a capital letter, for each one that there is no heading for, or that is
    // misspelled. Those are left out. A title can have brackets and braces, which would mean
    // something else in a dialog, so they become round ones.
    //
    public string Expand(string text, Action<int, string> report) {
        if(!HasReference(text)) return text;
        return Bracketed.Replace(text, match => {
            Match reference = Reference.Match(match.Value);
            if(!reference.Success) {
                report(match.Index, $"'{match.Value}' doesn't refer to a heading. Use [##] or " +
                                    "[###] for the number of the chapter or the section, and " +
                                    "[#title], [##title] or [###title] for the title of the " +
                                    "script, the chapter or the section.");
                return " ";
            }
            int signs = reference.Groups[1].Length;
            bool isTitle = reference.Groups[2].Success;
            string mistake = signs switch {
                1 when !isTitle     => "is for the script, which has no number. Use [#title] for " +
                                       "its title, or [##] for the number of the chapter.",
                1 when title == ""  => "has nothing to refer to, because the script has no title.",
                2 when chapter == 0 => "has nothing to refer to, because there is no chapter " +
                                       "before it.",
                3 when section == 0 => "has nothing to refer to, because there is no section " +
                                       "before it in this chapter.",
                _                   => null,
            };
            if(mistake is not null) {
                report(match.Index, $"'{match.Value}' {mistake}");
                return " ";
            }
            if(!isTitle) return signs == 3 ? SectionNumber : $"{chapter}";
            return (signs == 1 ? title : signs == 2 ? chapterTitle : sectionTitle)
                .Replace('[', '(').Replace(']', ')').Replace('{', '(').Replace('}', ')');
        });
    }
}
