// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// A script file as something to edit. Unlike Script, which is only for scripts that are ready
// to turn into audio, this holds the whole format that docs/SCRIPT_FORMAT.md describes, and
// anything written wrongly is kept for the user to put right. Values are text, exactly as in
// the file, and are empty rather than null when the file leaves them out. Every change raises
// an event, so that a GUI can show these objects directly.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;


// EDITABLE
// Something in a document that tells the GUI when one of its properties changes.
//
public abstract class Editable: INotifyPropertyChanged {
    public event PropertyChangedEventHandler PropertyChanged;


    // SET
    // Gives "field" the new "value", and tells any listeners if that changed it. "name" is the
    // property's name, which the compiler fills in.
    //
    protected void Set<T>(ref T field, T value, [CallerMemberName] string name = null) {
        if(EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Raise(name);
    }


    // SET TEXT
    // Does the same as Set for text, where a null "value", which an empty text box can give,
    // counts as empty. "field" and "name" are as for Set.
    //
    protected void SetText(ref string field, string value, [CallerMemberName] string name = null) {
        Set(ref field, value ?? "", name);
    }


    // RAISE
    // Tells any listeners that the property called "name" has changed.
    //
    protected void Raise(string name) {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}


// EDITABLE LIST
// A list that also reports changes to the things in it.
//
public class EditableList<T>: ObservableCollection<T> where T: Editable {
    // Raised when the list changes, or anything in it does.
    public event Action Changed;


    // CLEAR ITEMS
    // Empties the list. The event for this doesn't say what was removed, so it is done here.
    //
    protected override void ClearItems() {
        foreach(T item in this) item.PropertyChanged -= OnItemChanged;
        base.ClearItems();
    }


    // ON COLLECTION CHANGED
    // Starts or stops listening to the items that "e" says were added or removed.
    //
    protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e) {
        foreach(T item in e.OldItems ?? Array.Empty<T>()) item.PropertyChanged -= OnItemChanged;
        foreach(T item in e.NewItems ?? Array.Empty<T>()) item.PropertyChanged += OnItemChanged;
        base.OnCollectionChanged(e);
        Changed?.Invoke();
    }

    void OnItemChanged(object sender, PropertyChangedEventArgs e) {
        Changed?.Invoke();
    }
}


// BOOKMARK
// An entry of the script that has a bookmark. "Name" is what to call it in a list.
//
public record Bookmark(ScriptEntry Entry, string Name);


// SCRIPT DOCUMENT
// A whole script file.
//
public class ScriptDocument: Editable {
    static readonly Regex BlankLines = new Regex(@"\n([ \t]*\n)+");
    static readonly Regex LineBreaks = new Regex(@"[ \t]*\n\s*");

    string title = "";

    // Raised when anything in the document changes.
    public event Action Changed;

    public string Title { get => title; set => SetText(ref title, value); }

    // The line under the title, which is always here, although a file leaves it out if it is empty.
    // OptionsList has only this in it, so that it can be shown as the other sections are. The
    // others are the same for the lines under the headings of the Voices and Sounds sections.
    public OptionsEntry Options { get; } = new();
    public EditableList<OptionsEntry> OptionsList { get; } = new();
    public VoiceOptionsEntry VoiceOptions { get; } = new();
    public EditableList<OptionsEntry> VoiceOptionsList { get; } = new();
    public SoundOptionsEntry SoundOptions { get; } = new();
    public EditableList<OptionsEntry> SoundOptionsList { get; } = new();

    public EditableList<VoiceEntry> Voices { get; } = new();
    public EditableList<SoundEntry> Sounds { get; } = new();
    public EditableList<ScriptEntry> Entries { get; } = new();

    // The entries with a bookmark, in order.
    public IReadOnlyList<Bookmark> Bookmarks => Entries
        .Where(entry => entry.IsMarked)
        .Select(entry => new Bookmark(
            entry, entry.BookmarkName.Trim() == "" ? entry.Summary : entry.BookmarkName.Trim()))
        .ToList();

    // How the file was written, so that saving it doesn't change every line.
    public string NewLine { get; init; } = "\n";
    public bool HasByteOrderMark { get; init; }


    // CONSTRUCTOR
    // Makes an empty document.
    //
    public ScriptDocument() {
        PropertyChanged += (_, _) => Changed?.Invoke();
        OptionsList.Add(Options);
        OptionsList.Changed += () => Changed?.Invoke();
        VoiceOptionsList.Add(VoiceOptions);
        VoiceOptionsList.Changed += () => Changed?.Invoke();
        SoundOptionsList.Add(SoundOptions);
        SoundOptionsList.Changed += () => Changed?.Invoke();
        Voices.Changed += OnListChanged;
        Sounds.Changed += OnListChanged;
        Entries.Changed += () => Changed?.Invoke();
    }


    // ON LIST CHANGED
    // Puts any new name of a character or sound into the text of the entries that use it.
    //
    void OnListChanged() {
        foreach(ScriptEntry entry in Entries) entry.UpdateText();
        Changed?.Invoke();
    }


    // ADD MISSING
    // Lists the characters and sounds that the entries name but the document doesn't list. This
    // isn't done as an entry is typed, or it would list every half-typed name.
    //
    public void AddMissing() {
        foreach(ScriptEntry entry in Entries.Where(entry => !entry.IsUnfinished).ToList()) {
            if(entry.Speaker is not null && !Voices.Contains(entry.Speaker)) {
                VoiceEntry listed = FindVoice(entry.Speaker.Name);
                if(listed is null) Voices.Add(entry.Speaker);
                entry.Speaker = listed ?? entry.Speaker;
            }
            if(entry.Cue is SoundCue { IsPause: false } cue && cue.Sound.Name != "" &&
               !Sounds.Contains(cue.Sound)) {
                SoundEntry listed = FindSound(cue.Sound.Name);
                if(listed is null) Sounds.Add(cue.Sound);
                cue.Sound = listed ?? cue.Sound;
            }
        }
    }


    // FIND VOICE
    // Returns the first character called "name", in upper or lower case, or null.
    //
    public VoiceEntry FindVoice(string name) {
        return Voices.FirstOrDefault(
            voice => voice.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }


    // FIND SOUND
    // Returns the first sound called "name", in upper or lower case, or null.
    //
    public SoundEntry FindSound(string name) {
        return Sounds.FirstOrDefault(
            sound => sound.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }


    // LIST OF
    // Returns the list that "entry" belongs in, whether or not it is there.
    //
    public IList ListOf(TextEntry entry) {
        return entry switch {
            VoiceOptionsEntry => VoiceOptionsList,
            SoundOptionsEntry => SoundOptionsList,
            OptionsEntry      => OptionsList,
            VoiceEntry        => Voices,
            SoundEntry        => Sounds,
            _                 => Entries,
        };
    }


    // ENDS OF
    // Returns what finds the places in the text of "entry" where the file format would end it.
    //
    static Regex EndsOf(TextEntry entry) {
        return entry is ScriptEntry { IsDialog: true } ? BlankLines : LineBreaks;
    }


    // CAN SPLIT
    // Returns whether Split would divide "entry". A line of options is only ever one.
    //
    public static bool CanSplit(TextEntry entry) {
        return entry is not OptionsEntry && EndsOf(entry).IsMatch(entry.Text);
    }


    // SPLIT
    // Divides "entry" where the file format would, if its text has got that far: at a blank line
    // after a dialog, or at any new line after a sound cue or in the lists. "entry" itself
    // becomes the first piece that isn't blank, so that whatever uses a character or sound still
    // does. A dialog that is split off with words but no character's name is given the name of
    // the dialog before it. Returns the entries it became, in order, where each one started in
    // its text, and how much was added in front of it.
    //
    public IReadOnlyList<(TextEntry Entry, int Start, int Added)> Split(TextEntry entry) {
        string text = entry.Text;
        var pieces = new List<(string Text, int Start)>();
        int start = 0;
        foreach(Match match in EndsOf(entry).Matches(text)) {
            pieces.Add((text[start..match.Index], start));
            start = match.Index + match.Length;
        }
        pieces.Add((text[start..], start));
        if(pieces.Count == 1) return [(entry, 0, 0)];

        IList list = ListOf(entry);
        int index = list.IndexOf(entry);
        int kept = Math.Max(0, pieces.FindIndex(piece => piece.Text.Trim() != ""));
        var entries = new List<(TextEntry Entry, int Start, int Added)>();
        VoiceEntry speaker = null;
        for(int i = 0; i < pieces.Count; i++) {
            TextEntry piece = i == kept ? entry : entry switch {
                VoiceEntry => new VoiceEntry(),
                SoundEntry => new SoundEntry(),
                _          => new ScriptEntry(this, ""),
            };
            piece.Text = pieces[i].Text;
            string name = "";
            if(piece is ScriptEntry { IsDialog: true } dialog && dialog.Text.Trim() != "") {
                if(dialog.Speaker is null && speaker is not null) {
                    name = speaker.Name + ": ";
                    dialog.Text = name + dialog.Text;
                }
                speaker = dialog.Speaker;
            }
            if(i != kept) list.Insert(index + i, piece);
            entries.Add((piece, pieces[i].Start, name.Length));
        }
        return entries;
    }


    // TEXT TO JOIN
    // Returns the text of "second" to add to the end of "first": without the character's name if
    // both are the same character's dialogs, as Split gives them.
    //
    public static string TextToJoin(TextEntry first, TextEntry second) {
        bool isSame = first is ScriptEntry { IsDialog: true, Speaker: not null } a &&
                      second is ScriptEntry { IsDialog: true, Speaker: not null } b &&
                      b.Speaker.Name.Equals(a.Speaker.Name, StringComparison.OrdinalIgnoreCase);
        string text = second.Text;
        return isSame ? text[(text.IndexOf(':') + 1)..].TrimStart() : text;
    }


    // START CUE
    // Adds a sound cue, with only an opening brace in it, before or after "entry", depending on
    // whether "position" is at the start or the end of its text. Returns the cue, or null if
    // there are words on both sides, because a cue can't go inside a dialog.
    //
    public ScriptEntry StartCue(ScriptEntry entry, int position) {
        bool isBefore = entry.Text[..position].Trim() == "";
        if(!isBefore && entry.Text[position..].Trim() != "") return null;

        var cue = new ScriptEntry(this, "{");
        Entries.Insert(Entries.IndexOf(entry) + (isBefore ? 0 : 1), cue);
        // This leaves out the new line that the brace was typed on.
        if(!isBefore) entry.Text = entry.Text.TrimEnd();
        return cue;
    }


    // IS USED
    // Returns true if "entry" is a character who speaks in the script, or a sound that it cues.
    //
    public bool IsUsed(TextEntry entry) {
        return Entries.Any(e => e.Speaker == entry || e.Cue?.Sound == entry);
    }


    // ADD VOICE
    // Adds a character with a name that isn't taken and a default voice. Returns it.
    //
    public VoiceEntry AddVoice() {
        var voice = new VoiceEntry {
            Name = Voices.Count == 0
                ? "Narrator"
                : UnusedName("Character", Voices.Select(v => v.Name)),
        };
        Voices.Add(voice);
        VoiceDefaults.Apply(this);
        return voice;
    }


    // ADD SOUND
    // Adds a sound with a name that isn't taken, and no file yet. Returns it.
    //
    public SoundEntry AddSound() {
        var sound = new SoundEntry { Name = UnusedName("sound", Sounds.Select(s => s.Name)) };
        Sounds.Add(sound);
        return sound;
    }


    // UNUSED NAME
    // Returns "start" followed by the lowest number that makes a name not in "taken".
    //
    static string UnusedName(string start, IEnumerable<string> taken) {
        var names = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
        int number = 1;
        while(names.Contains($"{start} {number}")) number++;
        return $"{start} {number}";
    }
}


// TEXT ENTRY
// One entry of any section. It can be changed as text, exactly as it is in the file, or through
// the settings that are in that text. Changing either one changes the other. Unrecognized holds
// any options that aren't in the format, so that they aren't lost.
//
public abstract class TextEntry: Editable {
    string text = "", unrecognized = "";

    // What the settings were last written as. Text can be laid out differently from this, so it
    // is only replaced when this changes.
    string written = "";
    bool isReading;


    // CONSTRUCTOR
    // Makes an empty entry.
    //
    protected TextEntry() {
        PropertyChanged += (_, e) => {
            if(e.PropertyName != nameof(Text)) UpdateText();
        };
    }

    // The whole entry, with lines that end in "\n".
    public string Text {
        get => text;
        set {
            value = (value ?? "").ReplaceLineEndings("\n");
            if(value == text) return;
            text = value;
            isReading = true;
            ReadSettings(text);
            isReading = false;
            written = WriteSettings();
            Raise(nameof(Text));
        }
    }

    public string Unrecognized { get => unrecognized; set => SetText(ref unrecognized, value); }


    // READ SETTINGS
    // Sets all the settings from "text".
    //
    protected abstract void ReadSettings(string text);


    // WRITE SETTINGS
    // Returns the entry as it is written in a file.
    //
    protected abstract string WriteSettings();

    // Whether the settings say something else once they are written, and have to be read again.
    protected virtual bool ReadsDifferently => false;


    // UPDATE TEXT
    // Writes the text again if the settings, or the names they use, have changed.
    //
    public void UpdateText() {
        if(isReading) return;
        string now = WriteSettings();
        if(now == written) return;
        written = now;

        // If there is nothing after the name and directions yet, leave a space to type after.
        text = now.EndsWith(':') || now.EndsWith(']') && this is ScriptEntry ? now + " " : now;
        if(ReadsDifferently) {
            isReading = true;
            ReadSettings(text);
            isReading = false;
            written = WriteSettings();
        }
        Raise(nameof(Text));
    }
}


// OPTIONS ENTRY
// The line under the title, such as [tempo=1.2], with the options for the whole script.
//
public class OptionsEntry: TextEntry {
    string tempo = "", volume = "";

    // What every tempo and every volume under this are multiplied by. The volume is a percentage.
    public string Tempo { get => tempo; set => SetText(ref tempo, value); }
    public string Volume { get => volume; set => SetText(ref volume, value); }

    protected override void ReadSettings(string text) => ScriptDocumentFile.ReadOptions(text, this);

    protected override string WriteSettings() => ScriptDocumentFile.WriteOptionsLine(this);


    // FINISH
    // Puts in any brackets that were left out, and makes it one line.
    //
    public void Finish() {
        string now = Text.Trim();
        bool isWhole = now.StartsWith('[') && now.EndsWith(']') && !now.Contains('\n');
        if(!isWhole || WriteSettings() == "") Text = WriteSettings();
    }
}


// VOICE OPTIONS ENTRY
// The same for all the characters. It is the line under the heading of the Voices section.
//
public class VoiceOptionsEntry: OptionsEntry {
    string pitch = "";

    // How many semitones are added to every pitch under this. Sounds have none, so neither does
    // the script.
    public string Pitch { get => pitch; set => SetText(ref pitch, value); }
}


// SOUND OPTIONS ENTRY
// The same for all the sounds. It is the line under the heading of the Sounds section.
//
public class SoundOptionsEntry: OptionsEntry;


// SPEECH ENTRY
// An entry that says how words are spoken: for a character, or for one dialog.
//
public abstract class SpeechEntry: TextEntry {
    string mood = "", speed = "", tempo = "", pitch = "", volume = "";

    public string Mood { get => mood; set => SetText(ref mood, value); }
    public string Speed { get => speed; set => SetText(ref speed, value); }
    public string Tempo { get => tempo; set => SetText(ref tempo, value); }
    public string Pitch { get => pitch; set => SetText(ref pitch, value); }
    public string Volume { get => volume; set => SetText(ref volume, value); }

    // The tags to offer as its mood.
    public virtual IReadOnlyList<string> OfferedTags => ScriptParser.Tags;

    // False if its voice is a clone, which reads moods out instead of following them.
    public abstract bool TakesMoods { get; }
}


// VOICE ENTRY
// One line of the Voices section: a character, and how they sound.
//
public class VoiceEntry: SpeechEntry {
    string name = "", voice = "", language = "";

    public VoiceEntry() {
        PropertyChanged += (_, e) => {
            if(e.PropertyName == nameof(Voice)) Raise(nameof(TakesMoods));
        };
    }

    public string Name { get => name; set => SetText(ref name, value); }
    public string Voice { get => voice; set => SetText(ref voice, value); }
    public string Language { get => language; set => SetText(ref language, value); }

    public override bool TakesMoods => !ScriptParser.IsClone(Voice);

    // Nobody laughs or coughs on every line, so those are only offered for a dialog.
    public override IReadOnlyList<string> OfferedTags => ScriptParser.LastingTags;

    protected override void ReadSettings(string text) => ScriptDocumentFile.ReadVoice(text, this);

    protected override string WriteSettings() => ScriptDocumentFile.WriteVoice(this);
}


// SOUND ENTRY
// One line of the Sounds section. Path is relative to the script's folder.
//
public class SoundEntry: TextEntry {
    string name = "", path = "", tempo = "", volume = "", trimStart = "", trimEnd = "";

    public string Name { get => name; set => SetText(ref name, value); }
    public string Path { get => path; set => SetText(ref path, value); }
    public string Tempo { get => tempo; set => SetText(ref tempo, value); }
    public string Volume { get => volume; set => SetText(ref volume, value); }

    // How many seconds of the file to leave out at each end, whatever the tempo.
    public string TrimStart { get => trimStart; set => SetText(ref trimStart, value); }
    public string TrimEnd { get => trimEnd; set => SetText(ref trimEnd, value); }

    protected override void ReadSettings(string text) => ScriptDocumentFile.ReadSound(text, this);

    protected override string WriteSettings() => ScriptDocumentFile.WriteSound(this);
}


// SCRIPT ENTRY
// One block of the Script section: a dialog, with its directions, or a sound cue or pause.
//
public class ScriptEntry: SpeechEntry {
    readonly ScriptDocument document;
    VoiceEntry speaker;
    string delay = "", pause = "", words = "", bookmarkName = "";
    bool isMarked;
    SoundCue cue;


    // CONSTRUCTOR
    // Makes an entry with "text" as it would be in a file. The names in it are looked up in
    // "document", but the entry isn't added to that.
    //
    public ScriptEntry(ScriptDocument document, string text) {
        this.document = document;
        PropertyChanged += (_, e) => {
            if(e.PropertyName != nameof(Text)) return;
            Raise(nameof(IsDialog));
            Raise(nameof(CanMark));
        };
        Text = text;
    }

    // The document that the names are looked up in.
    internal ScriptDocument Document => document;

    // This isn't raised when the speaker's voice changes, so bind to Speaker.TakesMoods instead.
    public override bool TakesMoods => speaker is null || speaker.TakesMoods;

    // True for a cue that is still being typed, and hasn't got its closing brace.
    public bool IsUnfinished => !IsDialog && !Text.TrimEnd().EndsWith('}');

    // False if the entry is a sound cue or a pause.
    public bool IsDialog => Cue is null;

    // Who speaks. This is null in a sound cue, and in text that isn't given to anyone. Setting it
    // to null does nothing, because a list box does that when it is taken off screen, or when the
    // character isn't listed yet.
    public VoiceEntry Speaker {
        get => speaker;
        set {
            if(value is not null) Set(ref speaker, value);
        }
    }

    public string Delay { get => delay; set => SetText(ref delay, value); }
    public string Pause { get => pause; set => SetText(ref pause, value); }

    // Whether it has a bookmark. This makes no difference to the audio.
    public bool IsMarked {
        get => isMarked;
        set {
            Set(ref isMarked, value);
            if(!value) BookmarkName = "";
        }
    }

    // What the user calls the bookmark, or empty to have Summary as its name.
    public string BookmarkName {
        get => bookmarkName;
        set => SetText(ref bookmarkName, value);
    }

    // False if the text has nowhere to say that it has a bookmark.
    public bool CanMark => IsDialog ? Speaker is not null : !IsUnfinished;

    // True once the entry has had speech, even if it has changed since. It isn't part of the
    // script: DialogSampler uses it to tell speech that is out of date from speech that never was.
    public bool WasGenerated { get; set; }

    // What is said, which can be on several lines, with any moods after the one it starts with.
    public string Words { get => words; set => SetText(ref words, value); }

    // The sound cue or pause, or null if this is a dialog.
    public SoundCue Cue {
        get => cue;
        internal set {
            if(cue is not null) cue.PropertyChanged -= OnCueChanged;
            if(value is not null) value.PropertyChanged += OnCueChanged;
            Set(ref cue, value);
        }
    }

    void OnCueChanged(object sender, PropertyChangedEventArgs e) => Raise(nameof(Cue));


    // SUMMARY
    // What to call the entry in a list: who speaks and what they say, without their moods, or what
    // the cue does. It is on one line, but can be long.
    //
    public string Summary {
        get {
            if(Cue is not null) {
                string sound = Cue.Sound.Name;
                return Cue.IsPause ? Cue.Seconds == "" ? "Pause"
                        : $"Pause {Cue.Seconds} second{(Cue.Seconds == "1" ? "" : "s")}"
                    : Cue.Stop ? $"Stop {sound}"
                    : Cue.Wait ? $"Wait for {sound}"
                    : sound;
            }
            string said = string.Join(' ', ScriptParser.Direction.Replace(Words, " ")
                .Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            return Speaker is null ? said : $"{Speaker.Name}: {said}".TrimEnd();
        }
    }


    // SET SPEAKER
    // Sets Speaker to "value", which can be null, as the text is read.
    //
    internal void SetSpeaker(VoiceEntry value) {
        Set(ref speaker, value, nameof(Speaker));
    }

    protected override void ReadSettings(string text) {
        ScriptDocumentFile.ReadEntry(text, this, document);
    }

    protected override string WriteSettings() => ScriptDocumentFile.WriteEntry(this);

    // Without a mood, one that the words start with takes its place.
    protected override bool ReadsDifferently =>
        IsDialog && Mood.Trim() == "" && Words.TrimStart().StartsWith('[');


    // FINISH
    // Closes a cue that was left without its closing brace.
    //
    public void Finish() {
        if(IsUnfinished) Text = WriteSettings();
    }
}


// SOUND CUE
// What a cue such as {storm; under; loop=20} says. LoopSeconds is empty if it loops until stopped.
// A pause, such as {pause 2}, is one too, as it is written the same way. Its sound is only the word
// pause, which is never listed, and all it has is Seconds, which follows that. Nothing else has it.
//
public class SoundCue: Editable {
    SoundEntry sound;
    bool stop, wait, under, loop;
    string loopSeconds = "", seconds = "", volume = "", unrecognized = "";
    string rampStart = "", rampEnd = "";

    // Setting this to null does nothing, for the same reason as ScriptEntry.Speaker.
    public SoundEntry Sound {
        get => sound;
        set {
            if(value is null) return;
            Set(ref sound, value);
            Raise(nameof(IsPause));
            Raise(nameof(PlaysSound));
        }
    }

    public bool IsPause => ScriptParser.IsPause(Sound.Name);

    // Whether it starts its sound, rather than stopping it, waiting for it, or being a pause.
    public bool PlaysSound => !Stop && !Wait && !IsPause;

    public bool Stop {
        get => stop;
        set {
            Set(ref stop, value);
            Raise(nameof(PlaysSound));
        }
    }

    public bool Wait {
        get => wait;
        set {
            Set(ref wait, value);
            Raise(nameof(PlaysSound));
        }
    }

    public bool Under { get => under; set => Set(ref under, value); }
    public bool Loop { get => loop; set => Set(ref loop, value); }
    public string Seconds { get => seconds; set => SetText(ref seconds, value); }
    public string LoopSeconds { get => loopSeconds; set => SetText(ref loopSeconds, value); }
    public string Volume { get => volume; set => SetText(ref volume, value); }
    public string RampStart { get => rampStart; set => SetText(ref rampStart, value); }
    public string RampEnd { get => rampEnd; set => SetText(ref rampEnd, value); }
    public string Unrecognized { get => unrecognized; set => SetText(ref unrecognized, value); }
}
