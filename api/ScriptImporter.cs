// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Puts a copy of another script in place of an empty chapter. What is in both scripts under the
// same name, but isn't the same, is a conflict, which the user has to settle first. The other
// script and the files of its chapters are only read. ChapterExporter does the opposite.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

public enum ImportKind { Option, Metadata, Voice, Sound, Pronunciation }


// IMPORT CHOICE
// What to do about a conflict: have only one of the two for both scripts, or have both, with
// another name for one of them.
//
public enum ImportChoice { KeepOwn, UseImported, RenameImported, RenameOwn }


// IMPORT CONFLICT
// Something that both scripts have, but not the same. "Name" is what it is called in both, and
// "OwnText" and "ImportedText" are what it is in each, which is empty for an option that isn't set.
//
public sealed record ImportConflict(ImportKind Kind, string Name, string OwnText,
                                    string ImportedText) {
    // The two entries, or the two lines of options that the option is in.
    internal TextEntry Own { get; init; }
    internal TextEntry Imported { get; init; }

    // Takes over an imported option. It is null for everything else.
    internal Action UseOption { get; init; }

    // Only the script refers to these by name.
    public bool CanRename => Kind is ImportKind.Voice or ImportKind.Sound;

    // What the user has chosen, and the new name if that is to rename one.
    public ImportChoice Choice { get; set; } = ImportChoice.KeepOwn;
    public string NewName { get; set; } = "";

    internal bool IsRename => Choice is ImportChoice.RenameImported or ImportChoice.RenameOwn;
}


// SCRIPT IMPORTER
// Imports one script once. Open reads it, FindConflicts compares it with the script that it goes
// in, and Apply puts it there.
//
public sealed class ScriptImporter {
    // The script to import, which is changed here to fit in the other, but never saved.
    readonly ScriptDocument source;
    readonly string sourceFolder;

    // The script that it goes in, and its folder, once FindConflicts has been called.
    ScriptDocument document;
    string folder;
    readonly List<ImportConflict> conflicts = new();

    // The entries of the script that it goes in that are for the same thing as one of these.
    readonly Dictionary<TextEntry, TextEntry> matches = new();

    // The loops that the script has in front of its first chapter, if there is nothing else there,
    // as ChapterExporter writes those that were already playing.
    List<ScriptEntry> leading = new();

    // What to call the loops that it has started, and that go on into the chapter after it. This is
    // known once Apply has been called.
    public IReadOnlyList<string> StillPlaying { get; private set; } = [];

    // Whether it has chapters in files of their own. The script that it goes in then needs a
    // folder for its copies of them.
    public bool HasLinks => source.Entries.Any(entry => entry.IsLinked);

    ScriptImporter(ScriptDocument source, string sourceFolder) {
        this.source = source;
        this.sourceFolder = sourceFolder;
    }


    // OPEN
    // Reads the script and the files of its chapters. Throws if one of them can't be read, or if
    // the script has no title or a mistake that would make it unclear what is what.
    //
    public static ScriptImporter Open(string path) {
        path = Path.GetFullPath(path);
        string folder = Path.GetDirectoryName(path);
        (ScriptDocument source, _) = ScriptDocumentFile.ReadFiles(path, File.ReadAllBytes);
        if(source.CleanTitle == "") {
            throw new InvalidDataException("It has no title, which line 1 of a script has to be.");
        }
        List<string> mistakes = source.Entries
            .Where(entry => entry.UnfollowedLink is not null)
            .Select(entry => $"The chapter's file '{entry.UnfollowedLink}' can't be used. " +
                             (entry.LinkMistake?.Mistake ?? "It doesn't exist, or can't be read."))
            .Concat(ScriptDocumentChecker.Check(source, folder)
                .Where(problem => problem.BlocksSaving).Select(problem => problem.Message))
            .ToList();
        if(mistakes.Count > 0) {
            throw new InvalidDataException("These have to be put right in it first:\n\n" +
                                           string.Join('\n', mistakes));
        }
        return new ScriptImporter(source, folder);
    }


    // FIND CONFLICTS
    // Compares it with the document that it is to go in, in place of the chapter that "heading"
    // starts, and returns what the user has to decide. "folder" is where that script is, or null if
    // it has never been saved. This can only be called once.
    //
    public IReadOnlyList<ImportConflict> FindConflicts(ScriptDocument document, string folder,
                                                       ScriptEntry heading) {
        this.document = document;
        this.folder = folder;
        ChapterExporter.MovePaths(source, sourceFolder, folder);
        leading = FindLeading();

        // One in a cue that is playing here already isn't needed, so its name can't clash either.
        List<SoundEntry> playing = FindEndless(heading);
        foreach(ScriptEntry entry in leading.Where(entry => entry.Cue.IsInline).ToList()) {
            SoundEntry sound = entry.Cue.Sound;
            if(!playing.Exists(own => IsSame(own, sound) && own.Name.Trim().Equals(
                                   sound.Name.Trim(), StringComparison.OrdinalIgnoreCase))) {
                continue;
            }
            leading.Remove(entry);
            source.Entries.Remove(entry);
        }

        // A name that both have is settled as for any others, once the one here is listed.
        foreach(ScriptEntry entry in source.Entries.ToList()) {
            if(entry.Cue is not { IsInline: true }) continue;
            string name = entry.Cue.Sound.Name;
            if(name != "" && document.FindSound(name) is not null) source.NameSound(entry, name);
        }
        // So is one here that is the same as one in a cue there, which Apply lists.
        List<SoundEntry> own = [
            .. document.Sounds, .. document.InlineSounds.Where(sound => sound.Name != ""),
        ];

        const string script = "the whole script", voices = "all the voices",
                     sounds = "all the sounds";
        CompareOption($"Tempo of {script}", document.Options, source.Options, o => o.Tempo,
                      (o, value) => o.Tempo = value, 1);
        CompareOption($"Volume of {script}", document.Options, source.Options, o => o.Volume,
                      (o, value) => o.Volume = value, 100);
        CompareOption($"Tempo of {voices}", document.VoiceOptions, source.VoiceOptions,
                      o => o.Tempo, (o, value) => o.Tempo = value, 1);
        CompareOption($"Pitch of {voices}", document.VoiceOptions, source.VoiceOptions,
                      o => o.Pitch, (o, value) => o.Pitch = value, 0);
        CompareOption($"Volume of {voices}", document.VoiceOptions, source.VoiceOptions,
                      o => o.Volume, (o, value) => o.Volume = value, 100);
        CompareOption($"Tempo of {sounds}", document.SoundOptions, source.SoundOptions,
                      o => o.Tempo, (o, value) => o.Tempo = value, 1);
        CompareOption($"Pitch of {sounds}", document.SoundOptions, source.SoundOptions,
                      o => o.Pitch, (o, value) => o.Pitch = value, 0);
        CompareOption($"Volume of {sounds}", document.SoundOptions, source.SoundOptions,
                      o => o.Volume, (o, value) => o.Volume = value, 100);

        Compare(ImportKind.Metadata, document.Metadata, source.Metadata, entry => entry.Field,
                entry => BookMetadata.FindField(entry.Field) ?? entry.Field.ToUpperInvariant(),
                IsSame);
        Compare(ImportKind.Voice, document.Voices, source.Voices, voice => voice.Name,
                voice => voice.Name.ToUpperInvariant(), IsSame);
        Compare(ImportKind.Sound, own, source.Sounds, sound => sound.Name,
                sound => sound.Name.ToUpperInvariant(), IsSame);
        Compare(ImportKind.Pronunciation, document.Pronunciations, source.Pronunciations,
                entry => entry.Word, entry => Pronouncer.KeyOf(entry.Pronunciation), IsSame);
        return conflicts;
    }


    // FIND LEADING
    // Returns the loops that come before the first chapter, or nothing if there is anything else
    // there. With a comment or a bookmark, they are something of the user's own, which would be
    // lost with a cue that isn't needed.
    //
    List<ScriptEntry> FindLeading() {
        List<ScriptEntry> entries = source.Entries.Where(entry => entry.Text.Trim() != "").ToList();
        int first = entries.FindIndex(entry => entry.StartsChapter);
        List<ScriptEntry> before = entries.Take(Math.Max(first, 0)).ToList();
        return before.All(entry => entry.Cue is { IsEndless: true } && !entry.IsMarked &&
                                   entry.AttachedComments.Count == 0) ? before : [];
    }


    // FIND ENDLESS
    // Returns the sounds that are looping under the script that it goes in at "heading".
    //
    List<SoundEntry> FindEndless(ScriptEntry heading) {
        return document.FindPlaying(heading).Where(entry => entry.Cue.IsEndless)
                       .Select(entry => entry.Cue.Sound).ToList();
    }


    // COMPARE OPTION
    // Adds a conflict if the option that "get" returns isn't the same in both. "name" is what to
    // call it, "set" changes it, and "usual" is what it is if it isn't given.
    //
    void CompareOption<T>(string name, T own, T imported, Func<T, string> get,
                          Action<T, string> set, double usual) where T: OptionsEntry {
        if(IsSameNumber(get(own), get(imported), usual)) return;
        conflicts.Add(new ImportConflict(ImportKind.Option, name, get(own), get(imported)) {
            Own       = own,
            Imported  = imported,
            UseOption = () => set(own, get(imported)),
        });
    }


    // COMPARE
    // Finds which entries of the two lists are for the same thing, which is when "keyOf" returns
    // the same for both. Adds a conflict for each two that "isSame" returns false for. "nameOf"
    // returns what to call one.
    //
    void Compare<T>(ImportKind kind, IEnumerable<T> own, IEnumerable<T> imported,
                    Func<T, string> nameOf, Func<T, object> keyOf,
                    Func<T, T, bool> isSame) where T: TextEntry {
        var byKey = new Dictionary<object, T>();
        foreach(T entry in own.Where(HasContent)) byKey.TryAdd(keyOf(entry), entry);
        foreach(T entry in imported.Where(HasContent)) {
            if(!byKey.TryGetValue(keyOf(entry), out T match)) continue;
            matches[entry] = match;
            if(IsUnset(match) || IsUnset(entry) || isSame(match, entry)) continue;
            conflicts.Add(new ImportConflict(kind, nameOf(match), match.Content.Trim(),
                                             entry.Content.Trim()) {
                Own = match, Imported = entry,
            });
        }
    }

    static bool HasContent(TextEntry entry) => entry.Content.Trim() != "";

    // Whether it is only a name so far, such as that of a character who has no voice yet, so that
    // the other one can be used without asking.
    static bool IsUnset(TextEntry entry) {
        return entry is VoiceEntry voice && voice.Voice.Trim() == "" ||
               entry is SoundEntry sound && sound.Path.Trim() == "" ||
               entry is MetadataEntry metadata && metadata.Value.Trim() == "" ||
               entry is PronunciationEntry word && word.Replacement.Trim() == "";
    }


    // IS SAME
    // Returns whether two that are for the same thing have the same settings, however those are
    // written.
    //
    bool IsSame(MetadataEntry a, MetadataEntry b) {
        return ChapterExporter.IsCover(a) ? IsSamePath(a.Value, b.Value)
                                          : AreSame(a.Value, b.Value);
    }

    static bool IsSame(VoiceEntry a, VoiceEntry b) {
        return AreSame(a.Voice, b.Voice) && AreSame(a.Mood, b.Mood) &&
               IsSameNumber(a.Speed, b.Speed, 1) && IsSameNumber(a.Tempo, b.Tempo, 1) &&
               IsSameNumber(a.Pitch, b.Pitch, 0) && IsSameNumber(a.Pan, b.Pan, 0) &&
               AreSame(a.Effect.ToLowerInvariant(), b.Effect.ToLowerInvariant()) &&
               IsSameNumber(a.Volume, b.Volume, 100) &&
               AreSame(a.Language.ToLowerInvariant(), b.Language.ToLowerInvariant()) &&
               AreSame(a.Unrecognized, b.Unrecognized);
    }

    bool IsSame(SoundEntry a, SoundEntry b) {
        return IsSamePath(a.Path, b.Path) && IsSameNumber(a.Tempo, b.Tempo, 1) &&
               IsSameNumber(a.Pitch, b.Pitch, 0) && IsSameNumber(a.Pan, b.Pan, 0) &&
               AreSame(a.Effect.ToLowerInvariant(), b.Effect.ToLowerInvariant()) &&
               IsSameNumber(a.Volume, b.Volume, 100) &&
               IsSameNumber(a.TrimStart, b.TrimStart, 0) &&
               IsSameNumber(a.TrimEnd, b.TrimEnd, 0) && AreSame(a.Unrecognized, b.Unrecognized);
    }

    static bool IsSame(PronunciationEntry a, PronunciationEntry b) {
        return AreSame(a.Replacement, b.Replacement) && AreSame(a.Unrecognized, b.Unrecognized);
    }

    static bool AreSame(string a, string b) => a.Trim() == b.Trim();

    // An empty number is "usual".
    static bool IsSameNumber(string a, string b, double usual) {
        double? Read(string text) {
            if(text.Trim() == "") return usual;
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture,
                                   out double number) ? number : null;
        }
        return AreSame(a, b) || Read(a) is double first && first == Read(b);
    }

    bool IsSamePath(string a, string b) {
        string Find(string path) {
            path = path.Trim().Replace('\\', '/');
            return Path.IsPathRooted(path) || folder is not null
                ? Path.GetFullPath(Path.Combine(folder ?? "", path)) : path;
        }
        return ChapterLinks.IsSameFile(Find(a), Find(b));
    }


    // SUGGEST NAME
    // Returns a name that either of the two could have, which nothing else has.
    //
    public string SuggestName(ImportConflict conflict) {
        string start = conflict.Name.Trim();
        int blank = start.LastIndexOf(' ');
        if(blank > 0 && int.TryParse(start[(blank + 1)..], out _)) start = start[..blank];
        int number = 2;
        while(IsTaken(conflict, $"{start} {number}")) number++;
        return $"{start} {number}";
    }


    // DESCRIBE MISTAKE
    // Returns why this can't be the new name of either of the two, or null if it can. It can't be
    // one that is chosen for another conflict.
    //
    public string DescribeMistake(ImportConflict conflict, string name) {
        if(name.Trim() == "") return "It needs a name.";
        if(IsTaken(conflict, name)) return $"There is already one called '{name.Trim()}'.";
        // The checker knows what a name can be.
        var trial = new ScriptDocument { Title = "Title" };
        if(conflict.Kind == ImportKind.Voice) {
            trial.Voices.Add(new VoiceEntry { Name = name, Voice = "Nadia" });
        } else {
            trial.Sounds.Add(new SoundEntry { Name = name, Path = "sound.wav" });
        }
        string mistake = ScriptDocumentChecker.Check(trial, null).FirstOrDefault()?.Message;
        if(mistake is null) return null;
        // It starts with what it is about.
        string reason = mistake[(mistake.IndexOf(name + "': ") + name.Length + 3)..];
        return char.ToUpperInvariant(reason[0]) + reason[1..];
    }

    bool IsTaken(ImportConflict conflict, string name) {
        IEnumerable<string> names = conflict.Kind == ImportKind.Voice
            ? document.Voices.Concat(source.Voices).Select(voice => voice.Name)
            : document.Sounds.Concat(document.InlineSounds).Concat(source.Sounds)
                      .Concat(source.InlineSounds).Select(sound => sound.Name);
        return names.Concat(conflicts.Where(other => other != conflict && other.IsRename &&
                                                     other.Kind == conflict.Kind)
                                     .Select(other => other.NewName))
                    .Any(other => other.Trim().Equals(name.Trim(),
                                                      StringComparison.OrdinalIgnoreCase));
    }


    // APPLY
    // Puts the script in place of the empty chapter that "heading" starts, which CanLinkToFile, as
    // the user has chosen for each conflict. A chapter that is in a file of its own gets another
    // one, which is made when the script is saved. Returns how many chapters there are now instead
    // of the empty one, which "heading" is still the first of.
    //
    public int Apply(ScriptEntry heading) {
        foreach(ImportConflict conflict in conflicts) {
            if(conflict.Choice == ImportChoice.UseImported) conflict.UseOption?.Invoke();
        }
        // A name in a cue is only for that, so what both use has to be listed.
        foreach(SoundEntry sound in matches.Values.OfType<SoundEntry>()) {
            if(document.FindInline(sound) is ScriptEntry entry) {
                document.NameSound(entry, sound.Name);
            }
        }
        Merge(document.Metadata, source.Metadata, () => new MetadataEntry());
        AddComments(document.Voices, source.VoiceOptionsList, () => new VoiceEntry());
        Merge(document.Voices, source.Voices, () => new VoiceEntry());
        AddComments(document.Sounds, source.SoundOptionsList, () => new SoundEntry());
        Merge(document.Sounds, source.Sounds, () => new SoundEntry());
        Merge(document.Pronunciations, source.Pronunciations, () => new PronunciationEntry());
        return AddEntries(heading);
    }


    // MERGE
    // Adds what is imported to the same list of the script that it goes in, or changes what is
    // there, as the user has chosen. "make" returns an empty entry.
    //
    void Merge<T>(EditableList<T> own, EditableList<T> imported, Func<T> make) where T: TextEntry {
        void Add(T entry) {
            T added = make();
            added.Text = entry.Text;
            own.Add(added);
        }
        foreach(T entry in imported.ToList()) {
            if(entry.IsComment) {
                AddComment(own, entry.Text, make);
            } else if(!matches.TryGetValue(entry, out TextEntry match)) {
                if(HasContent(entry)) Add(entry);
            } else {
                ImportConflict conflict = conflicts.Find(conflict => conflict.Imported == entry);
                ImportChoice choice = conflict?.Choice ??
                    (IsUnset(match) ? ImportChoice.UseImported : ImportChoice.KeepOwn);
                if(choice == ImportChoice.RenameImported) {
                    SetName(entry, conflict.NewName.Trim());
                    Add(entry);
                } else if(choice == ImportChoice.RenameOwn) {
                    SetName(match, conflict.NewName.Trim());
                    Add(entry);
                } else {
                    // The capitals stay the same, or every dialog would change with them.
                    SetName(entry, NameOf(match));
                    if(choice == ImportChoice.UseImported) {
                        match.Text = ScriptComments.Weave(entry.Content, match.AttachedComments);
                    }
                }
            }
        }
    }

    static string NameOf(TextEntry entry) => (entry as VoiceEntry)?.Name ??
                                             (entry as SoundEntry)?.Name;

    // Gives a character or a sound another name, which also changes whatever uses it. Nothing
    // refers to the other kinds of entry by name.
    static void SetName(TextEntry entry, string name) {
        if(entry is VoiceEntry voice) voice.Name = name;
        if(entry is SoundEntry sound) sound.Name = name;
    }


    // ADD COMMENTS
    // Adds the comments of an imported section's line of options, and the comments around it, to
    // "own", the entries of the same section of the script that it goes in. "make" returns an empty
    // entry.
    //
    static void AddComments<T>(EditableList<T> own, IEnumerable<OptionsEntry> options,
                               Func<T> make) where T: TextEntry {
        foreach(string comment in CommentsOf(options)) AddComment(own, comment, make);
    }

    static void AddComment<T>(EditableList<T> own, string text, Func<T> make) where T: TextEntry {
        if(own.Any(entry => entry.IsComment && entry.Text.Trim() == text.Trim())) return;
        T comment = make();
        comment.Text = text;
        own.Add(comment);
    }

    static IEnumerable<string> CommentsOf(IEnumerable<OptionsEntry> options) {
        return options.Where(entry => entry.AttachedComments.Count > 0).Select(
            entry => entry.IsComment
                ? entry.Text : string.Join('\n', entry.AttachedComments.Select(line => line.Text)));
    }


    // ADD ENTRIES
    // Puts the chapters in place of the one that "heading" starts, as Apply does. What comes before
    // the first one gets a chapter too, with the title of the script, unless it is only "leading".
    // Those go in the first chapter, without the ones that are playing here already.
    //
    int AddEntries(ScriptEntry heading) {
        List<ScriptEntry> entries = source.Entries.Where(entry => entry.Text.Trim() != "")
                                          .Except(leading).ToList();
        if(entries.FirstOrDefault()?.StartsChapter != true) {
            entries.Insert(0, new ScriptEntry(source, $"## {source.CleanTitle}"));
        }
        // Only now are the names those of the lists that have been merged.
        List<SoundEntry> playing = FindEndless(heading);
        entries.InsertRange(1, leading.Where(
            entry => !playing.Contains(new ScriptEntry(document, entry.Text).Cue.Sound)));
        // These are under the title of the script, so they are about all of it.
        entries.InsertRange(1, CommentsOf(source.OptionsList)
                                   .Select(comment => new ScriptEntry(source, comment)));

        int index = document.Entries.IndexOf(heading), start = index;
        while(index + 1 < document.Entries.Count && !document.Entries[index + 1].StartsChapter) {
            document.Entries.RemoveAt(index + 1);
        }
        int places = document.NextPlace;
        document.NextPlace += source.NextPlace + 1;
        foreach(ScriptEntry entry in entries) {
            // The names are looked up as the text is read, in the lists that have been merged.
            ScriptEntry added = heading;
            if(entry == entries[0]) {
                heading.Text = entry.Text;
            } else {
                added = new ScriptEntry(document, entry.Text);
                added.CopySpacing(entry, places);
            }
            added.IsInScript = entry.IsInScript;
            if(entry.IsLinked) added.File = CopyFile(entry.File);
            if(added != heading) document.Entries.Insert(index, added);
            index++;
        }
        if(index < document.Entries.Count) {
            HashSet<ScriptEntry> imported =
                document.Entries.Skip(start).Take(index - start).ToHashSet();
            StillPlaying = document.FindPlaying(document.Entries[index])
                .Where(entry => entry.Cue.IsEndless && imported.Contains(entry))
                .Select(entry => entry.Cue.Label).Distinct().ToList();
        }
        return entries.Count(entry => entry.StartsChapter);
    }


    // COPY FILE
    // Returns another file for the chapter, at a path that is still free. It has the same place
    // next to this script, unless that would be outside its folder.
    //
    ChapterFile CopyFile(ChapterFile file) {
        string link = file.Path.Split('/').Contains("..") ? Path.GetFileName(file.Path) : file.Path;
        string name = ChapterLinks.FindFreeName(
            link[..^ChapterLinks.FileExtension.Length],
            name => {
                string full = ChapterLinks.Resolve(folder, name + ChapterLinks.FileExtension);
                // Undo can bring back a chapter that isn't in the script now.
                return File.Exists(full) || document.ChapterFiles.Any(
                    other => ChapterLinks.IsSameFile(
                        ChapterLinks.Resolve(folder, other.Path), full));
            });
        var copy = new ChapterFile {
            Path             = name + ChapterLinks.FileExtension,
            NewLine          = file.NewLine,
            HasByteOrderMark = file.HasByteOrderMark,
            CommentsBefore   = file.CommentsBefore,
            CommentsAfter    = file.CommentsAfter,
        };
        document.ChapterFiles.Add(copy);
        return copy;
    }
}
