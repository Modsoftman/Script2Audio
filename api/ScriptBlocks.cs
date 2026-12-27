// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Where each block of the Script section ends. Both ways of reading a script, what divides an entry
// that is typed, and what writes the blank lines all ask this, so that they always agree.

using System.Collections.Generic;
using System.Linq;


// SCRIPT BLOCKS
// A dialog goes on to the next blank line, sound cue or heading. A cue and a heading end by
// themselves, so anything can come straight after one. Two dialogs need a blank line between them,
// because the second would otherwise be read out by the first character if its name were misspelled
// or no longer listed.
//
// The lines are without the blanks around them, and "isComment" is what ScriptComments.Mark
// returns for them.
//
public static class ScriptBlocks {
    // FIND LAST
    // Returns the index of the last line of the block that starts at the index "first", which isn't
    // blank. A block has the comments that touch it. One between two blocks belongs to the one
    // below, unless it is straight under a heading.
    //
    public static int FindLast(IReadOnlyList<string> lines, bool[] isComment, int first) {
        // The index of the first line from "i" on that isn't a comment, or of the end.
        int SkipComments(int i) {
            while(i < lines.Count && isComment[i]) i++;
            return i;
        }
        bool IsEnd(int i) => i >= lines.Count || lines[i] == "";

        int last = SkipComments(first);
        if(IsEnd(last)) return last - 1;
        if(ScriptParser.SplitDivision(lines[last]) is (not DivisionLevel.None, _)) {
            return SkipComments(last + 1) - 1;
        }
        bool isCue = StartsCue(lines[last]);
        if(isCue) last = InlineSound.FindLast(lines, isComment, last, isEntry: false);
        while(true) {
            int next = SkipComments(last + 1);
            if(IsEnd(next)) return next - 1;
            if(isCue || StartsBlock(lines[next])) return last;
            last = next;
        }
    }

    static bool StartsCue(string line) => line.StartsWith('{');

    // Whether a line of a dialog is really the start of something else.
    static bool StartsBlock(string line) {
        return StartsCue(line) || ScriptParser.IsDivisionInDialog(line);
    }


    // FIND STARTS
    // Returns the indexes of the lines that the blocks start on.
    //
    public static List<int> FindStarts(IReadOnlyList<string> lines, bool[] isComment) {
        var starts = new List<int>();
        for(int i = 0; i < lines.Count; i++) {
            if(lines[i] == "") continue;
            starts.Add(i);
            i = FindLast(lines, isComment, i);
        }
        return starts;
    }


    // CAN TOUCH
    // Returns whether two blocks are still read as two if there is no blank line between them.
    //
    public static bool CanTouch(string above, string below) {
        List<string> lines = above.Split('\n').Select(line => line.Trim()).ToList();
        int start = lines.Count;
        lines.AddRange(below.Split('\n').Select(line => line.Trim()));
        bool[] isComment =
            ScriptComments.Mark(lines, ScriptComments.Find(lines, 0, isEntry: false));
        return FindStarts(lines, isComment).Contains(start);
    }
}
