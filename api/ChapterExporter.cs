// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Makes a script of its own from one chapter of a script. It is a copy: neither has a link to the
// other. ScriptImporter does the opposite.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;


// CHAPTER EXPORTER
// Copies a chapter, with everything in the other sections that it uses.
//
public static class ChapterExporter {
    // EXPORT
    // Returns a script file, to go at "newPath", with the chapter of "document" that "heading"
    // starts. It has the title, the options and the metadata of the script, and only the
    // characters, sounds and pronunciations that the chapter uses. If the chapter is in a file of
    // its own, it is in this one instead. "folder" is where the script is, or null if it has never
    // been saved. The loops that are already playing where the chapter starts are cued in front of
    // its heading, which shows where they come from. Throws if the result couldn't be read back as
    // the same script.
    //
    public static byte[] Export(ScriptDocument document, ScriptEntry heading, string folder,
                                string newPath) {
        string newFolder = Path.GetDirectoryName(Path.GetFullPath(newPath));
        IReadOnlyList<ScriptEntry> chapter =
            document.FindChapter(document.Entries.IndexOf(heading));
        List<ScriptEntry> playing =
            document.FindPlaying(heading).Where(entry => entry.Cue.IsEndless).ToList();
        List<ScriptEntry> blocks = [.. playing, .. chapter];
        var used = new HashSet<TextEntry>();
        foreach(ScriptEntry entry in blocks) {
            if(entry.Speaker is not null) used.Add(entry.Speaker);
            if(entry.Cue is { IsPause: false } cue) used.Add(cue.Sound);
            used.UnionWith(DialogSampler.FindPronunciations(entry));
        }

        var copy = new ScriptDocument {
            Title            = document.Title,
            NewLine          = document.NewLine,
            HasByteOrderMark = document.HasByteOrderMark,
        };
        // The comments on these are about the whole script.
        copy.Options.Text = document.Options.Content;
        copy.VoiceOptions.Text = document.VoiceOptions.Content;
        copy.SoundOptions.Text = document.SoundOptions.Content;
        foreach(MetadataEntry entry in document.Metadata) {
            copy.Metadata.Add(new MetadataEntry { Text = entry.Text });
        }
        foreach(VoiceEntry voice in document.Voices.Where(used.Contains)) {
            copy.Voices.Add(new VoiceEntry { Text = voice.Text });
        }
        foreach(SoundEntry sound in document.Sounds.Where(used.Contains)) {
            copy.Sounds.Add(new SoundEntry { Text = sound.Text });
        }
        // Those that another chapter has in a cue.
        IEnumerable<SoundEntry> left = document.InlineSounds.Where(used.Contains).Except(
            blocks.Where(entry => entry.Cue is { IsInline: true }).Select(e => e.Cue.Sound));
        foreach(SoundEntry sound in left) copy.Sounds.Add(new SoundEntry { Text = sound.Text });
        foreach(PronunciationEntry entry in document.Pronunciations.Where(used.Contains)) {
            copy.Pronunciations.Add(new PronunciationEntry { Text = entry.Text });
        }
        MovePaths(copy, folder, newFolder);
        foreach(ScriptEntry entry in playing) {
            // Its comments and its bookmark are about where it is in the whole script, and it has
            // got to its volume by now.
            var cue = new ScriptEntry(copy, entry.Content);
            copy.Entries.Add(cue);
            cue.IsMarked = false;
            cue.Cue.RampStart = "";
        }
        foreach(ScriptEntry entry in chapter) {
            copy.Entries.Add(new ScriptEntry(copy, entry.Text));
        }

        List<string> mistakes = ScriptDocumentChecker.Check(copy, newFolder)
            .Where(problem => problem.BlocksSaving).Select(problem => problem.Message).ToList();
        if(copy.CleanTitle == "") mistakes.Insert(0, "Title: the script needs one.");
        if(mistakes.Count > 0) {
            throw new InvalidDataException(
                "These have to be put right first, because they would be read back as something " +
                "else:\n\n" + string.Join('\n', mistakes));
        }
        return ScriptDocumentFile.Write(copy);
    }


    // FIND LEFT OUT
    // Returns what to call the sounds that may still be playing where the chapter of "document"
    // that "heading" starts begins, but that Export leaves out, because they end by themselves.
    // "mix" is the mix of the document, or null. If it has everything up to there, these are only
    // the sounds that can really be heard then.
    //
    public static IReadOnlyList<string> FindLeftOut(ScriptDocument document, ScriptEntry heading,
                                                    ScriptMix mix) {
        IEnumerable<ScriptEntry> left =
            document.FindPlaying(heading).Where(entry => !entry.Cue.IsEndless);
        bool isKnown = mix is not null && mix.IsReady(heading) &&
            document.Entries.TakeWhile(entry => entry != heading)
                    .All(entry => entry.Text.Trim() == "" || mix.IsReady(entry));
        if(isKnown) left = left.Intersect(mix.SoundsAt(mix.StartOf(heading)));
        return left.Select(entry => entry.Cue.Label).Distinct().ToList();
    }


    // MOVE PATHS
    // Changes the paths of the sounds and the cover in "document", which are relative to "from", to
    // lead to the same files from "to". Either folder is null for a script that has never been
    // saved.
    //
    internal static void MovePaths(ScriptDocument document, string from, string to) {
        foreach(SoundEntry sound in document.Sounds) {
            if(SoundSampler.IsFile(sound.Path)) sound.Path = Rebase(sound.Path, from, to);
        }
        foreach(MetadataEntry entry in document.Metadata) {
            if(IsCover(entry)) entry.Value = Rebase(entry.Value, from, to);
        }
    }

    internal static bool IsCover(MetadataEntry entry) {
        return BookMetadata.FindField(entry.Field) == "Cover";
    }


    // REBASE
    // Returns "path", which is relative to the folder "from", as it is from the folder "to": the
    // full path if there is no other, as on another drive. Either folder can be null, as for
    // MovePaths.
    //
    static string Rebase(string path, string from, string to) {
        if(path.Trim() == "" || from is null || Path.IsPathRooted(path.Trim()) ||
           to is not null && ChapterLinks.IsSameFile(from, to)) {
            return path;
        }
        string full = Path.GetFullPath(Path.Combine(from, path.Trim()));
        // Scripts use forward slashes, which work on every system.
        return (to is null ? full : Path.GetRelativePath(to, full))
            .Replace(Path.DirectorySeparatorChar, '/');
    }
}
