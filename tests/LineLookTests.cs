// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests that the parts of a line are found, and that no text, however odd, breaks that. The rows of
// the window are laid out from them after each letter, so one that throws would close the app.

using System;
using System.Linq;
using Xunit;

public class LineLookTests {
    static readonly ScriptDocument Document = new();

    static readonly Func<TextEntry>[] Kinds = [
        () => new OptionsEntry(), () => new MetadataEntry(), () => new VoiceEntry(),
        () => new SoundEntry(), () => new PronunciationEntry(), () => new ScriptEntry(Document, ""),
    ];

    static readonly string[] Odd = [
        "[volume=45]", "Ann: Nadia; effect=room [wry; tired]",
        "// one\nstorm: [organ, seed=3 t=120\n// two\n { v=75 (C4 E4):2. 3{ G4 }\n | i=trumpet " +
            "f=50/slap A4 } ]; volume=95 // no",
        "/* a: [b\n*/\nhit: [foley, t=60 3?{ knock }", "a: b.mp3; pan=5;;]", " [ ; ] : [ , ] ; [",
        "Ann: [sad\n// c\n; pan=-5] Hi [laugh] there.", "## A #: [b]", "{x: [wind, seed=3]; under}",
        ":[];,", "a\nb: [morse, SOS]", "\u00e9\ud83d\ude00: [bell, \ud83d\ude00 C4\t\r\n]",
    ];


    [Fact]
    public void FindsThePartsOfASound() {
        var sound = new SoundEntry {
            Text = "// Old\nhorn: [organ, t=90 C4 { i=flute (E4 G4):2 | R }]; pan=5",
        };
        string text = sound.Text;
        Assert.Equal([
            ("// Old", LineStyle.Remark), ("horn:", LineStyle.Name), ("[", LineStyle.Settings),
            ("organ", LineStyle.Instrument), (",", LineStyle.Settings),
            ("t=90", LineStyle.Settings), ("{", LineStyle.Settings),
            ("i=flute", LineStyle.Instrument), ("|", LineStyle.Settings),
            ("}]; pan=5", LineStyle.Settings),
        ], sound.Look.Parts.Select(part => (text.Substring(part.Start, part.Length), part.Style)));
    }

    [Fact]
    public void OddTextNeverBreaksIt() {
        foreach(string text in Odd) {
            for(int i = 0; i <= text.Length; i++) {
                foreach(string typed in new[] {
                    text[..i], text[i..], text[..i] + text[Math.Min(i + 1, text.Length)..],
                }) {
                    foreach(Func<TextEntry> make in Kinds) {
                        TextEntry entry = make();
                        // The box can have other text than the entry for a moment.
                        Check(LineLook.Read(entry, typed), typed);
                        entry.Text = typed;
                        Check(entry.Look, entry.Text);
                        Check(LineLook.Read(entry, text), text);
                    }
                    Check(LineLook.ReadSource(typed), typed);
                    Check(LineLook.ReadRecipe(typed), typed);
                }
            }
        }
    }

    static void Check(LineLook look, string text) {
        int end = 0;
        foreach(LinePart part in look.Parts) {
            Assert.True(part.Start >= end && part.Length > 0, text);
            end = part.Start + part.Length;
        }
        Assert.True(end <= text.Length, text);
    }
}
