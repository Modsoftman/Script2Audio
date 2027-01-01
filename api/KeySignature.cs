// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// A key signature is shared by a major key and its relative minor.

using System;
using System.Collections.Generic;
using System.Linq;


// KEY SIGNATURE
// Fifths above C give sharps and those below give flats. The name distinguishes relative
// keys and is null when the recipe leaves the key open.
//
public readonly record struct KeySignature(int Fifths, string Name) {
    static readonly string[] major =
        ["Cb", "Gb", "Db", "Ab", "Eb", "Bb", "F", "C", "G", "D", "A", "E", "B", "F#", "C#"];
    static readonly string[] minor =
        ["Ab", "Eb", "Bb", "F", "C", "G", "D", "A", "E", "B", "F#", "C#", "G#", "D#", "A#"];

    public static IReadOnlyList<string> Names { get; } =
        [..major, ..minor.Select(name => name + "-")];

    public static KeySignature? Read(string name) {
        if(string.IsNullOrEmpty(name)) return null;
        bool isMinor = name.EndsWith('-');
        if(isMinor || name.EndsWith('+')) name = name[..^1];
        int index = Array.IndexOf(isMinor ? minor : major, name);
        if(index < 0) return null;
        string label = name.Replace('b', '♭').Replace('#', '♯');
        return new KeySignature(index - 7, isMinor ? label + "-" : label);
    }

    // Returns the accidental of this letter in every octave, or null for a natural.
    public string Accidental(char letter) {
        string order = Fifths < 0 ? "BEADGCF" : "FCGDAEB";
        int index = order.IndexOf(letter);
        return index < 0 || index >= Math.Abs(Fifths) ? null : Fifths < 0 ? "b" : "#";
    }

    // Spell a key pressed on the piano. On the white keys, C flat and B sharp also
    // cross an octave boundary. A note typed in the recipe keeps its own spelling.
    public string Spell(int key) {
        string name = SynthRecipe.NameKey(key);
        if(Fifths < 0 && name.Contains('#')) {
            return $"{SynthRecipe.NameKey(key + 1)[0]}b{key / 12}";
        }
        return (key % 12, Fifths) switch {
            (11, <= -6) => $"Cb{key / 12 + 1}",
            (4, -7)     => $"Fb{key / 12}",
            (5, >= 6)   => $"E#{key / 12}",
            (0, 7)      => $"B#{key / 12 - 1}",
            _           => name,
        };
    }
}
