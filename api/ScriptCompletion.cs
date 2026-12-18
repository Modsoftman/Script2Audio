// SPDX-License-Identifier: MIT
//
// What a new block of the script can start with, for the list that the GUI shows as it is typed:
// the characters, the sounds and a pause.

using System;
using System.Collections.Generic;
using System.Linq;


// SCRIPT COMPLETION
// One thing that a new block can be. "Name" is what the list shows, and "Kind" what it is.
// Choosing it makes "Text" the whole text of the block, with the cursor at "Position" and the
// "Selected" characters before it selected, ready to be typed over.
//
public record ScriptCompletion(string Name, string Kind, string Text, int Position,
                               int Selected) {


    // FIND
    // Returns what "typed", all the text of a block of the script in "document" so far, can
    // become, in the order of the file: the characters, the sounds and then a pause. Each one's
    // name starts with what was typed, in upper or lower case, after an opening brace if there is
    // one, which leaves only the sounds and the pause. Nothing is returned once the block is more
    // than a name, as when it has a colon, a line break or a closing brace, or when nothing fits.
    //
    public static IReadOnlyList<ScriptCompletion> Find(ScriptDocument document, string typed) {
        string start = typed.TrimStart();
        bool isCue = start.StartsWith('{');
        if(isCue) start = start[1..];
        if(start.IndexOfAny([':', '\n', '[', ']', '{', '}', ';']) >= 0) return [];

        var found = new List<ScriptCompletion>();
        if(!isCue) {
            found.AddRange(document.Voices.Select(voice => voice.Name.Trim())
                .Select(name => new ScriptCompletion(name, "character", name + ": ",
                                                     name.Length + 2, 0)));
        }
        found.AddRange(document.Sounds.Select(sound => sound.Name.Trim())
            .Where(name => !ScriptParser.IsPause(name))
            .Select(name => new ScriptCompletion(name, "sound", "{" + name + "}",
                                                 name.Length + 2, 0)));
        // The number of seconds is selected, to be typed over.
        found.Add(new ScriptCompletion("pause", "pause", "{pause 1}", 8, 1));

        return found.Where(c => c.Name != "")
                    .Where(c => c.Name.StartsWith(start, StringComparison.OrdinalIgnoreCase))
                    .DistinctBy(c => (c.Name.ToUpperInvariant(), c.Kind))
                    .ToList();
    }
}
