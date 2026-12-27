// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Reads the cues that have the recipe of their sound in them, such as {[wind]} or
// {gale: [wind]; under}, so that a sound that is only used once needs no line in Sounds.

using System;
using System.Collections.Generic;
using System.Linq;


// INLINE SOUND
// What such a cue is made of. This is the only thing that decides which cues are ones, so that both
// ways of reading a script agree. "Name" is empty if it has none. "Path" is a recipe, or whatever
// is in its place, which can't be used. "Settings" is what comes after the semicolon behind that,
// or null if there is none. "IsClosed" is false if the closing brace is missing.
//
public record InlineSound(string Name, string Path, string Settings, bool IsClosed) {
    const char Open = '{', Close = '}';

    // What is wrong with a cue that has something else in place of a recipe.
    internal const string NotARecipe =
        "Only a sound to synthesize can be in a cue, in square brackets, as in {[wind]}. List a " +
        "file in Sounds, and use its name here.";

    // What is wrong with one that has stop or wait as well.
    internal const string StartsIt =
        "This cue starts its sound, so it can't stop it or wait for it too. Give the sound a " +
        "name, as in {gale: [wind]; under}, and use that in a later cue, as in {gale; stop}.";


    // FIND
    // "text" is a whole block of the script without its comments. Returns null if it isn't such a
    // cue. It can be on several lines, but only as far as the end of its recipe. The recipe can
    // have braces in it, so the one that closes the cue is the first after its bracket. If the
    // bracket is never closed, it is the last, unless that belongs to one in the recipe.
    //
    public static InlineSound Find(string text) {
        text = text.Trim();
        int start = FindStart(text);
        if(start < 0) return null;
        string name = text[start] == '[' ? "" : text[1..start].Trim();
        string body = text[(name == "" && text[start] == '[' ? start : start + 1)..].Trim();
        int bracket = body.StartsWith('[') ? body.IndexOf(']') : -1;
        bool isOpen = body.StartsWith('[') && bracket < 0;
        int close = isOpen ? body.LastIndexOf(Close) : body.IndexOf(Close, bracket + 1);
        bool isClosed = close >= 0 && close == body.Length - 1 &&
                        (!isOpen || body.Count(c => c == Close) > body.Count(c => c == Open));
        if(close >= 0 && !isClosed && !isOpen) return null;
        if(isClosed) body = body[..^1].TrimEnd();
        if(!isOpen && body.AsSpan(bracket + 1).IndexOfAny(Open, '\n') >= 0) return null;
        (string path, string settings) = SynthRecipe.Split(body);
        if(settings is not null && settings.Contains('\n')) return null;
        return new InlineSound(name, path, settings, isClosed);
    }


    // FIND START
    // "line" is the one that starts a block. Returns the index in it of the bracket or the colon
    // that makes it such a cue, or -1 if it isn't one. What is before a colon is the name.
    //
    static int FindStart(string line) {
        if(!line.StartsWith(Open)) return -1;
        int start = line.AsSpan(1).IndexOfAny([':', '[', ']', ';', Open, Close, '\n']) + 1;
        if(start == 0 || line[start] is not (':' or '[')) return -1;
        return line[start] == '[' && line[1..start].Trim() != "" ? -1 : start;
    }


    // NAME IN
    // Returns the name that the cue that starts with the line gives its sound, or null if it isn't
    // such a cue or has no name.
    //
    internal static string NameIn(string line) {
        line = line.Trim();
        int start = FindStart(line);
        return start < 0 || line[start] == '[' || line[1..start].Trim() == ""
            ? null : line[1..start].Trim();
    }


    // FIND LAST
    // Returns the index of the last line of the cue that starts at the index "first", which is that
    // of its recipe if it has one. The recipe can start on the line under the name, and the closing
    // brace can be on the line under the recipe. The rest is as for SynthRecipe.FindLast.
    //
    internal static int FindLast(IReadOnlyList<string> lines, bool[] isComment, int first,
                                 bool isEntry) {
        // The index of the next line that isn't a comment, if it starts with "sign", or else "i".
        int GoOn(int i, char sign) {
            int next = i + 1;
            while(next < lines.Count && isComment[next]) next++;
            return next < lines.Count && lines[next].TrimStart().StartsWith(sign) ? next : i;
        }
        string line = lines[first].Trim();
        int start = FindStart(line);
        if(start < 0) return first;
        string recipe = line[(line[start] == '[' ? start : start + 1)..].Trim();
        int last = first;
        if(recipe == "") {
            last = GoOn(first, '[');
            if(last > first) recipe = lines[last].Trim();
        }
        last = SynthRecipe.FindLast(lines, isComment, last, recipe, isEntry);
        string end = lines[last];
        int close = end.IndexOf(']');
        return close >= 0 && !end.AsSpan(close).Contains(Close) ? GoOn(last, Close) : last;
    }


    // DESCRIBE USE
    // Returns what is wrong with a cue that uses the name of a sound that is in another cue, or
    // null if nothing is. "name" is that name, which only lasts as long as what the other cue
    // started. "isPlaying" is whether that is still playing under the script, and "hasEnded"
    // whether it was before. "isStopOrWait" and "isLoop" are what this cue does, and "canCarryOn"
    // is whether the sound loops until it is stopped.
    //
    internal static string DescribeUse(string name, bool isPlaying, bool hasEnded,
                                       bool isStopOrWait, bool isLoop, bool canCarryOn) {
        const string listIt = "To use it anywhere, list it in Sounds, as Move to Sounds does.";
        if(!isPlaying) {
            return hasEnded
                ? $"'{name}' has been stopped or waited for, so its name can't be used any more. " +
                  "It was given in a cue, and only lasts while that plays. " + listIt
                : $"'{name}' isn't playing under the script here. Its name is given in a cue, " +
                  "and can only be used after that, while it plays. " + listIt;
        }
        if(isStopOrWait || isLoop && canCarryOn) return null;
        return $"'{name}' can't be played again, because its name is given in a cue. A cue can " +
               "only stop it, wait for it or, if it loops until it is stopped, carry on its " +
               "loop. " + listIt;
    }
}
