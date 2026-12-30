// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Edits the text of a recipe for a synthesized sound, for the dialog with a piano. That is without
// the square brackets that it has in a script, and is all that there is: every setting is read from
// it, and changing one changes only that part of it.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;


// SYNTH KIND
// One of the sounds that can be synthesized, as the dialog shows it. "Name" is the one in recipes,
// and "Title" the one in the lists. "About" explains it.
//
public record SynthKind(string Name, string Title, string About) {
    // Those that have a line of their own in the list of sounds. After them come one for all the
    // simple effects, and one for Music, with all the instruments.
    public static IReadOnlyList<SynthKind> Single { get; } = [
        new(SynthRecipe.TbdName, "Nothing yet",
            "Silence, for a sound that you still have to find. It keeps its place in the " +
            "script until then."),
        new(SynthRecipe.FoleyName, "Foley (footsteps, doors)",
            "Footsteps on wood and stone, a door that opens and shuts, knocks, slaps, and " +
            "a man who says eww or yuck, from recordings. Set the force for how hard they " +
            "are, and make them uneven, as a person would be."),
        new(SynthRecipe.WeatherName, "Weather (rain, storms)",
            "Rain, wind and thunder, together or alone. Set the force for how strong each " +
            "is: from a drizzle to a downpour, and from a far rumble to a crack of lightning."),
    ];

    // The simple effects, under their headings.
    public static IReadOnlyList<(string Heading, IReadOnlyList<SynthKind> Kinds)> Simple { get; } =
    [
        ("In the background", [
            new("wind", "Wind",
                "Wind that rises and falls. Loop it under a scene."),
            new("surf", "Surf",
                "Waves that break on a beach. Loop it under a scene."),
            new("static", "Radio static",
                "The hiss and crackle of a radio between stations. Loop it under a voice."),
            new("drone", "Drone",
                "A low, uneasy hum. Loop it under a scene where something is wrong."),
        ]),
        ("Signals and machines", [
            new("phone", "Old telephone",
                "Two rings of an old bell, in the room."),
            new("ringing", "Ringing, heard in the phone",
                "What a caller hears. Loop it until somebody answers."),
            new("monitor", "Heart monitor",
                "The beep of a monitor beside a hospital bed. Loop it, to keep the patient alive."),
            new("heartbeat", "Heartbeat",
                "A heart, heard from inside. Loop it, and use the sound's tempo to make it race."),
            new("morse", "Morse code",
                "Beeps the words that you type, which can have letters, digits and most " +
                "punctuation."),
        ]),
    ];

    // All the instruments, by family. This is the only place that has these.
    public static IReadOnlyList<(string Heading, IReadOnlyList<SynthKind> Kinds)> Families {
        get;
    } = [
        ("Keyboards", [
            new("piano", "Piano",
                "A real grand piano, with all of its 88 keys. A note is held for as long as you " +
                "say, and then stops. The lower the volume, the softer the touch."),
            new("organ", "Church organ",
                "Pipes in a big church. The notes are held for as long as you say."),
        ]),
        ("Plucked", [
            new("harp", "Harp",
                "Plucked strings that ring on. Good for stings, dreams and changes of scene."),
            new("guitar", "Guitar",
                "Nylon strings. A chord is strummed, and stops at its end. Single notes ring on."),
        ]),
        ("Bowed", [
            new(SynthRecipe.ViolinName, "Violin",
                "A real violin, sweet and bright, held for as long as you say. Tie notes to play " +
                "them with one stroke of the bow."),
            new(SynthRecipe.ViolaName, "Viola",
                "A real viola, darker and warmer than the violin, held for as long as you say. " +
                "Tie notes to play them with one stroke of the bow."),
            new(SynthRecipe.CelloName, "Cello",
                "A real cello, warm and close to a voice, held for as long as you say. Tie notes to " +
                "play them with one stroke of the bow."),
            new(SynthRecipe.BassName, "Double bass",
                "A real double bass, bowed, deep and heavy, held for as long as you say. Tie notes " +
                "to play them with one stroke of the bow."),
            new("strings", "Strings",
                "The violins, cellos and basses of an orchestra, held for as long as you say. " +
                "Let them swell for drama, or repeat short notes for suspense."),
        ]),
        ("Woodwinds", [
            new("flute", "Flute",
                "Soft and breathy, for a lonely tune. It sounds best from C4 up. Tie the notes " +
                "to play them in one breath."),
            new("clarinet", "Clarinet",
                "Hollow and smooth, dark on low notes and clear on high ones. It can be wistful " +
                "or sly."),
            new("oboe", "Oboe",
                "Thin, nasal and plaintive, for a tune that has to be heard over everything " +
                "else. It sounds best from C4 to C6."),
            new("bassoon", "Bassoon",
                "Low, dry and a little comical. Short notes are a clumsy walk, and long ones " +
                "are grave. It sounds best from C2 to C4."),
        ]),
        ("Brass", [
            new(SynthRecipe.TrumpetName, "Trumpet",
                "A real trumpet, bright and bold when it is loud, and mellow when it is soft. A " +
                "chord is several trumpets."),
            new("horn", "French horn",
                "Round, dark and far away, for something noble, or a call across a valley. " +
                "Chords of them are warm."),
            new("trombone", "Trombone",
                "Broad and heavy, below the trumpet. Tie two notes to slide from one to the " +
                "other."),
            new("tuba", "Tuba",
                "The lowest of the brass, round and weighty. It sounds best from C2 to C4."),
        ]),
        ("Percussion", [
            new(SynthRecipe.DrumsName, "Drum machine",
                "Drums and cymbals. Each note is the name of a drum, and a chord is several that " +
                "are hit together. Repeat a bar for a beat."),
            new(SynthRecipe.TimpaniName, "Timpani (kettledrums)",
                "Real kettledrums, deep and with a pitch, for a big moment, from C2 to C4. " +
                "Repeat short notes for a roll."),
            new("bell", "Church bell",
                "A big bell that rings for a long time. Low notes, such as E3, sound the " +
                "largest. Repeat one for a bell that tolls."),
            new("chime", "Doorbell chime",
                "Soft metal bars. Two notes make a doorbell, and more an announcement."),
            new("music box", "Music box",
                "Small, bright and a little eerie. It sounds best from C5 up."),
            new("marimba", "Marimba",
                "Wooden bars, warm and light. Repeat short notes quickly for a roll."),
        ]),
        ("Voices and pads", [
            new("choir", "Choir, aah",
                "Voices that sing without words, held for as long as you say. The low notes are " +
                "men and the high ones women."),
            new("choir ooh", "Choir, ooh",
                "The same voices with their mouths nearly closed, which is softer and further " +
                "away."),
            new("pad", "Pad (soft chords)",
                "Smooth, soft chords, to put under a scene. They are held for as long as you say, " +
                "and start slowly. Let the volume swell for a change of mood."),
        ]),
    ];

    // Notes for any instruments, and a recipe that starts without a default one.
    public static SynthKind Music { get; } = new(SynthRecipe.MusicName, "Music",
        "Notes for one instrument, or for several together. The default instrument plays them, " +
        "until another one is chosen.");

    public static IReadOnlyList<SynthKind> All { get; } =
        [..Single, ..Simple.Concat(Families).SelectMany(group => group.Kinds), Music];

    // Returns the one with this name in recipes, or null if there is none.
    public static SynthKind Find(string name) => All.FirstOrDefault(kind => kind.Name == name);

    // What the list of sounds has in place of the simple effects, and explains them.
    public const string SimpleTitle = "Simple effects (wind, telephone)",
        SimpleAbout = "One sound with nothing to set, except for the words of Morse code. Those " +
                      "in the background are made to be looped, and so is any other that says " +
                      "so. For several sounds together, or to say when each one comes and how " +
                      "strong it is, choose Foley, or Weather, which has a wind of its own.";

    // What stands for no default instrument, and explains that.
    public const string NoDefaultTitle = "No default",
        NoDefaultAbout = "The recipe says which instrument plays, with an i= in front of the " +
                         "first note, as in i=piano C4.";

    // The title without the explanation in it, for where there is less room.
    public string ShortTitle => Title.Split(" (")[0];

    public bool IsSimple => Simple.Any(group => group.Kinds.Contains(this));
    public bool HasTune => SynthRecipe.HasTune(Name);

    // Whether it is Music or one of the instruments that can be the default in it.
    public bool IsMusic => HasTune && !SynthRecipe.HasForce(Name);

    // Whether notes or words come after its name.
    public bool HasNotes => HasTune || Name == "morse";

    // The names that it has in place of notes, or null if it has notes.
    public IReadOnlyList<string> Hits => SynthRecipe.FindHits(Name);
}


// FOLEY CATEGORY
// Some of the sounds of foley, which have a menu together in the dialog. "Sounds" has their names
// in recipes.
//
public record FoleyCategory(string Name, IReadOnlyList<string> Sounds) {
    const string Other = "Other";

    static readonly FoleyCategory[] builtIn = [
        new("Steps", ["woodstep", "stonestep"]),
        new("Doors", ["dooropen", "doorshut"]),
        new("Hits", ["knock", "slap"]),
        new("Voices", ["eww", "yuck"]),
    ];

    // Those of all the sounds that there are, in the order of the app.
    public static IReadOnlyList<FoleyCategory> All =>
        Sort(SynthRecipe.Foley, [..builtIn, ..FoleyExperimental.Categories]);


    // SORT
    // Returns "categories" with only those of their sounds that are in "sounds". Whatever is in
    // none of them goes in one called Other, at the end, so that no sound is ever missing.
    //
    internal static IReadOnlyList<FoleyCategory> Sort(IReadOnlyList<string> sounds,
                                                      IReadOnlyList<FoleyCategory> categories) {
        IEnumerable<string> rest = sounds.Except(categories.SelectMany(own => own.Sounds));
        return categories.Append(new FoleyCategory(Other, [..rest]))
            .Select(own => own with { Sounds = [..own.Sounds.Where(sounds.Contains)] })
            .Where(own => own.Sounds.Count > 0).ToList();
    }
}


// SYNTH EDITOR
// Has the text of a recipe, which can still have mistakes in it, and what is selected in it.
//
public class SynthEditor {
    // What starts each setting that holds from where it is on.
    public const string Tempo = "t=", Duration = "d=", Volume = "v=", Pan = "p=",
                        Force = "f=", Uneven = "u=", Meter = "m=", Rubato = "r=",
                        Accent = "a=", Instrument = "i=", Voice = "s=";

    // A note, a chord or a rest in the text, from the index "Start" up to "End". "Tones" are the
    // names in it, and "Length" is its own, which is empty if it isn't given. A glide has only one
    // tone, which is both of its notes with a / between them.
    record Note(int Start, int End, IReadOnlyList<string> Tones, string Length, bool IsTied) {
        public bool IsRest => Tones is [SynthTune.Rest] || IsWait;
        public bool IsWait => Tones is [SynthTune.Wait];
        public bool IsGlide => Tones is [string tone] && tone.Contains(SynthTune.Glide);

        // Whether it still needs the note that it glides to.
        public bool IsOpenGlide => Tones is [string tone] && tone.EndsWith(SynthTune.Glide);
        public bool CanBeChord => !IsRest && !IsGlide;
    }

    // The text that each sound had last, so that choosing another one for a moment doesn't lose
    // it. All the instruments share the one of Music.
    readonly Dictionary<SynthKind, string> remembered = new();

    // The last sound that the text named, or null if it never has.
    SynthKind lastKind;

    // The length of the notes to add, or null for the one that is in effect where they go.
    string nextLength;

    // What was chosen for the notes to come and isn't in the recipe yet, as it is written there, by
    // its setting. It stays while the cursor moves, also where the recipe has the same anyway.
    readonly Dictionary<string, string> chosen = [];

    public string Text { get; private set; } = "";

    // What is selected. Without a selection, both are where the cursor is.
    public int SelectionStart { get; private set; }
    public int SelectionEnd { get; private set; }


    // SET
    // Takes over the text, which the user has changed, or the ends of what they have selected in
    // it, in either order.
    //
    public void Set(string text, int start, int end) {
        bool isChanged = text != Text;
        Text = text;
        SelectionStart = Math.Clamp(Math.Min(start, end), 0, text.Length);
        SelectionEnd = Math.Clamp(Math.Max(start, end), 0, text.Length);
        if(Kind is not SynthKind kind) return;
        lastKind = kind;
        if(isChanged) Remember(kind, text);
    }


    // The sound

    void Remember(SynthKind kind, string text) {
        remembered[kind.IsMusic ? SynthKind.Music : kind] = text;
    }

    // The sound that the text is for, or null if it doesn't name one.
    public SynthKind Kind {
        get {
            string name = Regex.Replace(Text.Split(',')[0].Trim(), @"\s+", " ");
            return SynthKind.All.FirstOrDefault(
                kind => kind.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        }
    }

    // The recipe as it goes in the script.
    public string Recipe => SynthRecipe.Wrap(Text);

    // What is wrong with the text, or null if it can be used.
    public string Mistake {
        get {
            if(Text.Trim() == "") return "Choose a sound.";
            SynthRecipe.TryParse(Recipe, out string mistake);
            return mistake;
        }
    }


    // FIND MISTAKE
    // Returns where in the text what Mistake is about is, or null if there is none, or it isn't
    // about any part of the text.
    //
    public (int Start, int End)? FindMistake() {
        if(Mistake is null) return null;
        int semicolon = Text.IndexOf(';');
        if(semicolon >= 0) return (semicolon, semicolon + 1);
        if(Kind is not SynthKind kind) return FindText(0, Text.Split(',')[0].Length);
        if(kind.HasTune) {
            SynthTune.TryParse(Text, SettingsStart, kind.Name, out _, out SynthToken token);
            return token is null ? null : (token.Start, token.End);
        }
        // Nothing can come after the name of the others.
        if(!kind.HasNotes) return FindText(NotesStart, Text.Length);
        for(int i = NotesStart; i < Text.Length; i++) {
            if(!char.IsWhiteSpace(Text[i]) && !SynthRecipe.HasMorse(Text[i])) return (i, i + 1);
        }
        return null;
    }

    // Returns what is between "start" and "end" without the blanks around it, or null if there is
    // nothing else.
    (int Start, int End)? FindText(int start, int end) {
        while(start < end && char.IsWhiteSpace(Text[start])) start++;
        while(end > start && char.IsWhiteSpace(Text[end - 1])) end--;
        return start < end ? (start, end) : null;
    }


    // READ TUNE
    // Returns the notes, whose words are where they are in the text, or null if it has a mistake or
    // isn't for one that plays any.
    //
    public SynthTune ReadTune() {
        return Kind is { HasTune: true } kind
            ? SynthTune.TryParse(Text, SettingsStart, kind.Name, out _, out _) : null;
    }


    // Everything after the name and its comma.
    public string Settings => Text.Contains(',') ? Text[(Text.IndexOf(',') + 1)..].Trim() : "";


    // CHOOSE
    // Makes the text one for this kind, which is one of the list of sounds or a simple effect. If
    // that sound was chosen before, it gets back what it had, and Music its default instrument too.
    // What comes after a name that isn't right is kept for the sound that it was for.
    //
    public void Choose(SynthKind kind) {
        if(Kind == kind || kind.IsMusic && Kind is { IsMusic: true }) return;
        if(Kind is null && Settings != "") {
            SynthKind owner = lastKind ?? (kind.HasNotes ? kind : SynthKind.Music);
            if(owner.HasNotes) Remember(owner, owner.Name + Text[Text.IndexOf(',')..]);
        }
        // The same number would be another length.
        if(SynthRecipe.HasTicks(kind.Name) != HasTicks) nextLength = null;
        chosen.Clear();
        Write(remembered.GetValueOrDefault(kind, kind.Name + (kind.HasNotes ? ", " : "")));
    }


    // CHOOSE INSTRUMENT
    // Makes this the default instrument, or takes that away if it is Music. It only changes the
    // word in front of the comma. Does nothing if the text isn't for music.
    //
    public void ChooseInstrument(SynthKind kind) {
        if(Kind is not { IsMusic: true } || Kind == kind) return;
        (int start, int end) = FindText(0, Text.Split(',')[0].Length).Value;
        Replace(start, end, kind.Name);
        FinishName();
    }

    // Replaces all of the text, and puts the cursor at its end.
    void Write(string text) => Set(text, text.Length, text.Length);


    // REPLACE
    // Puts the text in place of what is from the index "start" up to "end". What is selected stays
    // so, wherever that moves it.
    //
    void Replace(int start, int end, string text) {
        int Move(int place) {
            return place >= end  ? place + text.Length - (end - start) :
                   place > start ? Math.Min(place, start + text.Length)
                                 : place;
        }
        (int first, int last) = (Move(SelectionStart), Move(SelectionEnd));
        Set(Text[..start] + text + Text[end..], first, last);
    }


    // The words of Morse code

    public string Words {
        get => Settings;
        set {
            if(value.Trim() == Settings) return;
            int comma = Text.IndexOf(',');
            Write($"{(comma < 0 ? Text.TrimEnd() : Text[..comma])}, {value}");
        }
    }


    // What is in effect

    // Adds the comma after the name, if there is none, and a blank after that.
    void FinishName() {
        if(!Text.Contains(',')) Write(Text.TrimEnd() + ", ");
    }

    // Where what comes after the name starts, which can be a seed.
    int SettingsStart => Text.Contains(',') ? Text.IndexOf(',') + 1 : Text.Length;

    // Where the notes start, with whatever is set in front of them. Nothing can go before the seed.
    int NotesStart => SynthRecipe.FindSeed(Text, SettingsStart, Kind?.Name).End;

    // The words after the name, for an instrument.
    List<SynthToken> Tokens => SynthTune.FindTokens(Text, NotesStart);

    // Whether the word sets "what" for everything.
    static bool Sets(SynthToken token, string what) {
        return token.IsControl && !token.IsOwn && token.Text.StartsWith(what);
    }

    // Whether what it sets is for "sound", and maybe others, but not for everything.
    static bool SetsOwn(SynthToken token, string what, string sound) {
        return token.IsOwn && token.Text.StartsWith(what) && token.Sounds.Contains(sound);
    }

    // Where a setting is inserted: where the cursor is, or in front of the first note that is
    // selected, or of a word that the cursor is inside.
    int ControlPlace {
        get {
            int place = SelectionStart < SelectionEnd && Selected is [Note first, ..]
                ? first.Start : SelectionStart;
            SynthToken around = Tokens.Find(token => token.Start < place && place < token.End);
            return Math.Max(around?.Start ?? place, NotesStart);
        }
    }

    // What is set at "place" without any note between them, before and after it.
    (List<SynthToken> Before, List<SynthToken> After) FindControls(int place) {
        List<SynthToken> before = Tokens.Where(token => token.End <= place).Reverse()
                                        .TakeWhile(token => token.IsControl).Reverse().ToList();
        return (before, Tokens.Where(token => token.Start >= place)
                              .TakeWhile(token => token.IsControl).ToList());
    }

    // FIND SETTING
    // Returns the last word before "place" that says what "what" is there, which can be the start
    // of a ramp, or null if there is none. What is set between { and } is only for that, or for one
    // part of it. If "sound" isn't null, this is about what only that has.
    //
    string FindSetting(int place, string what, string sound = null) {
        return Follow(what, sound).TakeWhile(at => at.Token.End <= place).LastOrDefault().Word;
    }

    // Returns every word after the name, with what FindSetting returns straight after it.
    IEnumerable<(SynthToken Token, string Word)> Follow(string what, string sound = null) {
        string current = null;
        // What it is in front of each { that is still open.
        var outer = new Stack<string>();
        foreach(SynthToken token in Tokens) {
            if(token.IsOpen) {
                outer.Push(current);
            } else if(token.Text == SynthTune.Next && outer.Count > 0) {
                current = outer.Peek();
            } else if(token.Text == SynthTune.Close && outer.Count > 0) {
                current = outer.Pop();
            } else if(sound is null ? token is { IsControl: true, IsOwn: false } &&
                                      token.Text[0] == what[0]
                                    : SetsOwn(token, what, sound)) {
                current = token.Text;
            }
            yield return (token, current);
        }
    }

    // Whether "setting" can change little by little.
    static bool HasRamp(string setting) => setting is Tempo or Volume or Pan or Force or Voice;

    // Returns what starts a ramp of "setting", for which HasRamp has to be true.
    static string RampOf(string setting) => setting switch {
        Tempo  => SynthTune.TempoRamp,
        Volume => SynthTune.VolumeRamp,
        Force  => SynthTune.ForceRamp,
        Voice  => SynthTune.ShiftRamp,
        _      => SynthTune.PanRamp,
    };


    // The sounds in the recipe that can have settings of their own, in the order that they come.
    public IReadOnlyList<string> Sounds => Kind?.Name != SynthRecipe.FoleyName ? []
        : Notes.SelectMany(note => note.Tones).Where(SynthRecipe.Foley.Contains).Distinct()
               .ToList();

    // The instruments that the recipe has, in the order that they come. The default one is only
    // there if it has a note.
    public IReadOnlyList<string> Instruments {
        get {
            if(Kind is not { IsMusic: true } kind) return [];
            string first = kind == SynthKind.Music ? null : kind.Name;
            return Follow(Instrument).Select(at => {
                string player = at.Word is null
                    ? first : SynthRecipe.FindInstrument(at.Word[Instrument.Length..]);
                // Whatever is still being typed isn't a note yet.
                return Sets(at.Token, Instrument) || at.Token.IsEvent &&
                       ReadKeys(ReadNote(at.Token), SynthRecipe.FindHits(player)).Count > 0
                    ? player : null;
            }).Where(player => player is not null).Distinct().ToList();
        }
    }

    // The sound of foley or the instrument that the user may still be typing, as its name ends at
    // the cursor and is how another one starts, or null if there is none.
    public string UnfinishedSound {
        get {
            string before = Text[..SelectionEnd];
            bool isFoley = Kind?.Name == SynthRecipe.FoleyName;
            string name = !before.Contains(',') ? before.Trim()
                        : isFoley ? Regex.Match(before, @"\w+$").Value
                        : Regex.Match(before, $@"(?<={Instrument})\S+$").Value.Replace('-', ' ');
            IReadOnlyList<string> names = isFoley ? SynthRecipe.Foley : SynthRecipe.Instruments;
            return names.Contains(name) && names.Any(
                other => other != name && other.StartsWith(name, StringComparison.Ordinal))
                    ? name : null;
        }
    }

    // Returns the word that InsertSetting adds.
    static string WriteSetting(string setting, string value, string sound) {
        return setting + value + (sound is null ? "" : SynthTune.For + sound);
    }


    // CAN INSERT
    // Returns whether the value is a good one for the setting, one of those above. "sound" is as
    // for InsertSetting.
    //
    public bool CanInsert(string setting, string value, string sound = null) {
        if(value.Any(char.IsWhiteSpace)) return false;
        // The user can also type the sounds after the value.
        string word = WriteSetting(setting, value, sound);
        if(Kind?.Name == SynthRecipe.FoleyName && new SynthToken(0, 0, word).IsOwn) {
            return SynthTune.TryParse($"{word} {SynthRecipe.Foley[0]}", out _,
                                      SynthRecipe.FoleyName) is not null;
        }
        // Each voice has its own limits, and which one this is for depends on where it goes.
        if(setting == Voice) {
            return SynthRecipe.Voices.Any(voice => SynthTune.TryParse(
                $"{setting}{value} {voice}", out _, SynthRecipe.FoleyName) is not null);
        }
        // The force is only for foley and weather, and the unevenness for foley. Which beats there
        // are depends on where this goes.
        (string name, string note) = setting switch {
            Force or Uneven        => (SynthRecipe.FoleyName, SynthRecipe.Foley[0]),
            Duration when HasTicks => (SynthRecipe.FoleyName, SynthRecipe.Foley[0]),
            _                      => ("harp", "C4"),
        };
        string before = setting == Accent ? "m=32/4 " : "";
        return SynthTune.TryParse($"{before}{setting}{value} {note}", out _, name) is not null;
    }


    // INSERT SETTING
    // Adds the setting at the cursor, for everything after it, or changes the one that is there
    // already. Those that have ramps can be the end of one. If "sound" isn't null, it is only for
    // that one of Sounds, and without a "value", that sound then has what the others have.
    //
    public void InsertSetting(string setting, string value, string sound = null) {
        FinishName();
        int place = ControlPlace;
        (List<SynthToken> before, List<SynthToken> after) = FindControls(place);
        string word = WriteSetting(setting, value, sound);
        if(new SynthToken(0, 0, word) is { IsOwn: true } own) {
            SynthToken same = after.Concat(before).FirstOrDefault(
                token => token.IsOwn && token.Text.StartsWith(setting) &&
                         token.Sounds.SequenceEqual(own.Sounds));
            // One for several sounds stays, and this then has to come after it to count.
            SynthToken shared = after.FindLast(
                token => own.Sounds.Any(name => SetsOwn(token, setting, name)));
            if(same is not null) {
                Replace(same.Start, same.End, word);
            } else {
                InsertWord(shared?.End ?? place, word);
            }
            return;
        }
        SynthToken old = after.FindLast(token => Sets(token, setting)) ??
                         before.FindLast(token => Sets(token, setting));
        if(old is not null) {
            Replace(old.Start, old.End, setting + value);
        } else {
            // Straight after the start of a ramp, it is where that starts from.
            SynthToken ramp = HasRamp(setting)
                ? before.Find(token => token.Text == RampOf(setting)) : null;
            InsertWord(ramp?.Start ?? place, setting + value);
        }
        // The notes that are added next have the new one.
        if(setting == Duration) nextLength = null;
    }

    // Whether a ramp of "setting", for which HasRamp has to be true, can start where the cursor is.
    public bool CanStartRamp(string setting) {
        return FindSetting(ControlPlace, setting) != RampOf(setting) &&
               FindControls(ControlPlace).After.All(token => token.Text != RampOf(setting));
    }

    // Starts a ramp of "setting" where the cursor is. It ends at the next one that is inserted.
    public void StartRamp(string setting) {
        if(!CanStartRamp(setting)) return;
        FinishName();
        int place = ControlPlace;
        SynthToken old = FindControls(place).After.FindLast(token => Sets(token, setting));
        InsertWord(old?.End ?? place, RampOf(setting));
    }


    // INSERT PARALLEL
    // Adds a { and a }, with room for two parts that are played together. If notes are selected,
    // they become the first of them, and the cursor goes in the second.
    //
    public void InsertParallel() {
        FinishName();
        if(SelectionStart < SelectionEnd && Selected is [Note first, ..] selected) {
            (int start, int end) = (first.Start, selected[^1].End);
            Replace(start, end, $"{{ {Text[start..end]} |  }}");
            int second = start + "{ ".Length + (end - start) + " | ".Length;
            Set(Text, second, second);
            return;
        }
        int place = FindEnd();
        string word = $"{SynthTune.Open}  {SynthTune.Next}  {SynthTune.Close}";
        InsertWord(place, word);
        place = Text.IndexOf(word, place) + "{ ".Length;
        Set(Text, place, place);
    }

    // INSERT REPEAT
    // Adds a 2{ and a }, for notes that are played twice. If notes are selected, they go in it, and
    // then the 2 is selected, to type another number.
    //
    public void InsertRepeat() {
        FinishName();
        string open = "2" + SynthTune.Open;
        if(SelectionStart < SelectionEnd && Selected is [Note first, ..] selected) {
            (int start, int end) = (first.Start, selected[^1].End);
            Replace(start, end, $"{open} {Text[start..end]} {SynthTune.Close}");
            Set(Text, start, start + 1);
            return;
        }
        int place = FindEnd();
        string word = $"{open}  {SynthTune.Close}";
        InsertWord(place, word);
        place = Text.IndexOf(word, place) + open.Length + 1;
        Set(Text, place, place);
    }

    // Adds "word" at "place", with a blank on each side.
    void InsertWord(int place, string word) {
        string before = char.IsWhiteSpace(Text[place - 1]) ? "" : " ";
        string after = place < Text.Length && char.IsWhiteSpace(Text[place]) ? "" : " ";
        Replace(place, place, before + word + after);
    }

    // Takes out what is from the index "start" up to "end", with a blank after it.
    void DeleteWord(int start, int end) {
        bool hasBlank = end < Text.Length && char.IsWhiteSpace(Text[end]);
        Replace(start, end + (hasBlank ? 1 : 0), "");
    }


    // The notes

    // While one is being typed, it can have anything in it.
    List<Note> Notes => Tokens.Where(token => token.IsEvent).Select(ReadNote).ToList();

    static Note ReadNote(SynthToken token) {
        string text = token.Text;
        bool isTied = text.EndsWith(SynthTune.Tie);
        if(isTied) text = text[..^SynthTune.Tie.Length];
        int colon = text.IndexOf(':', Math.Max(0, text.IndexOf(')')));
        string name = colon < 0 ? text : text[..colon];
        string[] tones = name.StartsWith('(')
            ? name[1..].TrimEnd(')').Split((char[])null, StringSplitOptions.RemoveEmptyEntries)
            : [name];
        return new Note(token.Start, token.End, tones, colon < 0 ? "" : text[(colon + 1)..],
                        isTied);
    }

    // Returns the keys of a note that is for one of "hits", or for a piano if that is null.
    static List<int> ReadKeys(Note note, IReadOnlyList<string> hits) {
        return note.Tones.SelectMany(tone => tone.Split(SynthTune.Glide))
                         .Select(tone => SynthRecipe.ReadKey(tone, hits))
                         .Where(key => key is not null).Select(key => key.Value).ToList();
    }

    static string WriteNote(IReadOnlyList<string> tones, string length, bool isTied) {
        string name = tones.Count == 1 ? tones[0] : $"({string.Join(' ', tones)})";
        return name + (length == "" ? "" : $":{length}") + (isTied ? SynthTune.Tie : "");
    }

    // Those that are selected, even in part, or that the cursor touches. It can't touch two, as
    // there is a blank between them. They are only from one part, up to the { or | after it.
    List<Note> Selected {
        get {
            List<Note> notes = Notes.Where(
                note => SelectionStart == SelectionEnd
                    ? note.Start <= SelectionStart && SelectionStart <= note.End
                    : note.Start < SelectionEnd && SelectionStart < note.End).ToList();
            return notes.TakeWhile(note => !IsBracketBetween(notes[0].End, note.Start)).ToList();
        }
    }

    bool IsBracketBetween(int start, int end) {
        return Tokens.Exists(token => token.IsBracket && start <= token.Start && token.End <= end);
    }

    // The note that a tone is added to, or that is deleted: the one that the cursor touches, or
    // else the last one before it in the same part.
    Note Target => Selected.FirstOrDefault() ??
                   Notes.LastOrDefault(note => note.End <= SelectionStart &&
                                               !IsBracketBetween(note.End, SelectionStart));

    // Whether there is anything to delete, and to tie to what comes after it.
    public bool HasTarget => Target is not null;
    public bool CanTie => Target is { IsRest: false } note && HitsOf(note) is null;
    public bool CanGlide => CanTie && Target.Tones.Count == 1;

    // Whether the next key is what the note at the cursor glides to.
    public bool IsGliding => SelectionStart == SelectionEnd && Selected is [{ IsOpenGlide: true }];

    // The name of the instrument that plays where the cursor is, or null if none does, and of the
    // one that the next key or pad is for. That is another one if the user has chosen it, but a
    // glide goes on with its own.
    public string CursorInstrument => InstrumentAt(CursorPlace);
    public string NextInstrument =>
        !IsGliding && Kind is { IsMusic: true } && chosen.TryGetValue(Instrument, out string next)
            ? SynthRecipe.FindInstrument(next) : CursorInstrument;

    // The names that there are in place of notes for that one, or null if there are notes.
    public IReadOnlyList<string> Hits => SynthRecipe.FindHits(NextInstrument);
    int CursorPlace => Selected is [Note first, ..] ? first.Start : FindEnd();

    // What that instrument can play, if it has notes, and what all of those that have notes can,
    // put together.
    public SynthRange Range => SynthRecipe.FindRange(NextInstrument);
    public SynthRange WidestRange => Tokens.Where(token => Sets(token, Instrument))
        .Select(token => SynthRecipe.FindInstrument(token.Text[Instrument.Length..]))
        .Append(Kind?.Name).Append(NextInstrument)
        .Select(SynthRecipe.FindRange).Aggregate((a, b) => a.Join(b));

    IReadOnlyList<string> HitsOf(Note note) => SynthRecipe.FindHits(InstrumentAt(note.Start));

    // Returns the name of the instrument that plays a note at "place", or null if there is none, as
    // before the first i= of "music,". Foley and weather can't change to another.
    string InstrumentAt(int place) {
        if(Kind is not { HasTune: true } kind) return null;
        string setting = SynthRecipe.HasForce(kind.Name) ? null : FindSetting(place, Instrument);
        return SynthRecipe.FindInstrument(setting?[Instrument.Length..] ?? "") ??
               (kind.Name == SynthRecipe.MusicName ? null : kind.Name);
    }


    // What is chosen for the notes to come

    // Returns the value of "setting" at "place", as it is written in the recipe, or null if it has
    // none.
    string ValueAt(string setting, int place) => setting == Instrument
        ? WriteInstrument(InstrumentAt(place)) : FindSetting(place, setting)?[setting.Length..];

    static string WriteInstrument(string name) => name?.Replace(' ', '-');


    // CHOOSE NEXT
    // Has the next note that is added get this value of the setting, which writes nothing until
    // then. The one that the recipe has at the cursor goes back to following that.
    //
    public void ChooseNext(string setting, string value) {
        if(value == ValueAt(setting, CursorPlace)) {
            chosen.Remove(setting);
        } else {
            chosen[setting] = value;
        }
    }

    public void ChooseNextInstrument(string name) {
        ChooseNext(Instrument, WriteInstrument(name));
    }

    // Goes back to what the recipe has at the cursor.
    public void DropNext(string setting) => chosen.Remove(setting);

    // Whether another value than the one at the cursor is chosen for the next note.
    public bool IsChanged(string setting) {
        return !IsGliding && chosen.TryGetValue(setting, out string value) &&
               value != ValueAt(setting, CursorPlace);
    }


    // WRITE CHOSEN
    // Writes whatever was chosen and isn't so at "place" anyway, where a note is about to go, and
    // returns where that is then. What was set there without a note after it gives way.
    //
    int WriteChosen(int place) {
        if(Kind is not { IsMusic: true }) return place;
        foreach((string setting, string value) in chosen) {
            if(value == ValueAt(setting, place)) continue;
            if(setting == Instrument) place = CutTie(place);
            string word = setting + value;
            SynthToken old = FindControls(place).Before.FindLast(token => Sets(token, setting));
            (int start, int end) = old is null ? (place, place) : (old.Start, old.End);
            if(old is null) word = (char.IsWhiteSpace(Text[place - 1]) ? "" : " ") + word + " ";
            Replace(start, end, word);
            place += word.Length - (end - start);
        }
        chosen.Clear();
        return place;
    }

    // Unties the last note before "place", as another instrument can't go on with it. Returns where
    // "place" is then.
    int CutTie(int place) {
        SynthToken last = Tokens.LastOrDefault(token => token.End <= place &&
            (token.IsEvent || token.Text == SynthTune.Next));
        if(last?.Text.EndsWith(SynthTune.Tie) != true) return place;
        Replace(last.End - SynthTune.Tie.Length, last.End, "");
        return place - SynthTune.Tie.Length;
    }

    // Is for after a note was added in front of "place" with another instrument, which then plays
    // the notes after it too. If it can't, as a harp can't play drums, they stay with "player".
    void KeepInstrument(string player, int place) {
        if(player is null || player == InstrumentAt(place) || Mistake is null) return;
        (string text, int start, int end) = (Text, SelectionStart, SelectionEnd);
        InsertWord(place, Instrument + WriteInstrument(player));
        Set(Mistake is null ? Text : text, start, end);
    }


    // Which note the cursor touches, counting from 0, or null if it is in none, to tell whether it
    // has moved to another.
    public int? Place => Selected is [Note first, ..]
        ? Notes.FindIndex(note => note.Start == first.Start) : null;


    // PREVIEW
    // Returns the recipe of a single note, to hear it by itself for as long as it is held: the one
    // that the cursor touches or, if "isBefore" is true and there is none, the last one before it.
    // It is at full volume, or one at the start of a ramp would be silent. Returns null if there is
    // no such note, or it is a rest, has no instrument or has a mistake.
    //
    public SynthRecipe Preview(bool isBefore, out string text) {
        text = null;
        Note note = isBefore ? Target : Selected.FirstOrDefault();
        if(note is null or { IsRest: true } || InstrumentAt(note.Start) is not string player) {
            return null;
        }
        string tempo = FindSetting(note.Start, Tempo), start = $"{player}, ";
        // Where it is heard, unless it is moving.
        if(FindSetting(note.Start, Pan) is string pan && pan != SynthTune.PanRamp) {
            start += pan + " ";
        }
        if(FindSetting(note.Start, Force) is string force && force != SynthTune.ForceRamp) {
            start += force + " ";
        }
        if(FindSetting(note.Start, Voice) is string voice && voice != SynthTune.ShiftRamp &&
           note.Tones.Any(SynthRecipe.Voices.Contains)) {
            start += voice + " ";
        }
        foreach(string sound in note.Tones.Where(SynthRecipe.Foley.Contains)) {
            foreach(string setting in new[] { Pan, Force, Voice }) {
                if(FindSetting(note.Start, setting, sound) is not string own) continue;
                start += own[..own.IndexOf(SynthTune.For)] + SynthTune.For + sound + " ";
            }
        }
        string name = WriteNote(note.Tones, LengthOf(note), isTied: false);
        if(tempo == SynthTune.TempoRamp) {
            // The tempo at which it takes as long as it does there, if that can be told yet.
            tempo = null;
            SynthRecipe atMinute =
                SynthRecipe.TryParse(SynthRecipe.Wrap($"{start}{Tempo}60 {name}"), out _);
            SynthTune tune = SynthTune.TryParse(Text[NotesStart..], out _, Kind.Name);
            if(atMinute is not null && tune is not null) {
                double ratio = atMinute.Seconds / tune.Lengths[note.Start - NotesStart];
                tempo = Tempo + Math.Max(1, (long)Math.Round(60 * ratio));
            }
        }
        text = SynthRecipe.Wrap(start + (tempo is null ? "" : tempo + " ") + name);
        return SynthRecipe.TryParse(text, out _);
    }


    // FIND KEYS
    // Returns the keys to light up, as SynthRecipe.ReadKey numbers them: those of the note that the
    // cursor touches or, if "isChord" is true, of the one that another tone would be added to.
    // There are none if that is a drum and there are notes where the cursor is, or the other way
    // round.
    //
    public IReadOnlyList<int> FindKeys(bool isChord) {
        Note note = isChord ? Target : Selected.FirstOrDefault();
        IReadOnlyList<string> hits = Hits;
        if(note is null || HitsOf(note) != hits || isChord && !CanJoin(note)) return [];
        return ReadKeys(note, hits);
    }

    // Whether the instrument that the next key is for is the one of this note, so that the key can
    // be added to it.
    bool CanJoin(Note note) => InstrumentAt(note.Start) == NextInstrument;


    // LENGTH
    // How long the notes that are selected are, or else the ones that are still to be added, such
    // as 4 for a quarter note or, if HasTicks is true, for 4 ticks. Those are always added with the
    // length that this has at the time.
    //
    public string Length {
        get => Selected is [Note note, ..] ? LengthOf(note)
                                           : nextLength ?? DefaultLengthAt(SelectionStart);
        set {
            value = Regex.Replace(value, @"[\s:~(){|}]", "");
            if(value == "" || value == Length) return;
            List<Note> notes = Selected;
            // In music, that of a rest in ticks would be wrong for a note.
            if(!IsAtOtherLength) nextLength = value;
            // The last comes first, as the places of those after a change move.
            foreach(Note note in Enumerable.Reverse(notes)) {
                Replace(note.Start, note.End,
                        WriteNote(note.Tones, ShortenLength(value, note.Tones, note.Start),
                                  note.IsTied));
            }
        }
    }

    // Whether the lengths are in ticks.
    public bool HasTicks => Kind is SynthKind kind && SynthRecipe.HasTicks(kind.Name);

    // Whether the length of what is selected is in ticks, and those of notes aren't.
    bool IsAtOtherLength => !HasTicks && Selected is [{ IsWait: true }, ..];

    string LengthOf(Note note) {
        return note.Length == "" ? DefaultLengthOf(note.Tones, note.Start) : note.Length;
    }

    string DefaultLengthOf(IReadOnlyList<string> tones, int place) {
        return tones is [SynthTune.Wait] ? SynthTune.DefaultTicks : DefaultLengthAt(place);
    }

    // The length of a note at "place" that doesn't have its own.
    string DefaultLengthAt(int place) {
        return FindSetting(place, Duration)?[Duration.Length..] ??
               (HasTicks ? SynthTune.DefaultTicks : SynthTune.DefaultLength);
    }

    // Returns what to write for "length" of "tones" at "place", which is nothing if they have it
    // anyway.
    string ShortenLength(string length, IReadOnlyList<string> tones, int place) {
        return length == DefaultLengthOf(tones, place) ? "" : length;
    }


    // PRESS
    // Is for a click on "key" of the piano, or on that pad. If "isChord" is true, it adds the
    // tone to the note before the cursor, or takes it out of there. Otherwise it changes the notes
    // that are selected to that one or, if none are, adds it at the cursor. After SwitchGlide, it
    // is what the note glides to. If another instrument was chosen, it goes in front of the note,
    // and is then for those after it too. Returns whether there is a note to hear, which there
    // isn't if its only tone was taken out, or it is a glide, which can't be in a chord.
    //
    public bool Press(int key, bool isChord) {
        IReadOnlyList<string> hits = Hits;
        string name = SynthRecipe.NameKey(key, hits);
        string player = CursorInstrument;
        // A chord has only one instrument, so another one starts a new note. Between ( and ), there
        // may be nothing yet.
        if(isChord && Target is Note last && !CanJoin(last)) {
            if(last.Tones.Count > 0) {
                isChord = false;
                // StartChord may have made it one that would now stay with a single note.
                if(IsInChord && last.Tones.Count == 1) {
                    Replace(last.Start, last.End, WriteNote(last.Tones, last.Length, last.IsTied));
                }
            } else {
                WriteChosen(last.Start);
            }
        }
        if(IsGliding) {
            Note open = Selected[0];
            string glide = WriteNote([open.Tones[0] + name], open.Length, open.IsTied);
            Replace(open.Start, open.End, glide);
            Set(Text, open.Start + glide.Length, open.Start + glide.Length);
        } else if(isChord && Target is { IsGlide: true }) {
            return false;
        } else if(isChord && Target is { IsRest: false } target) {
            List<string> tones = target.Tones.Where(
                tone => SynthRecipe.ReadKey(tone, hits) != key).ToList();
            if(tones.Count == target.Tones.Count) tones.Add(name);
            if(tones.Count == 0) {
                DeleteWord(target.Start, target.End);
                return false;
            }
            string chord = WriteNote(tones, target.Length, target.IsTied);
            // After StartChord or OpenChord, the cursor goes on to the end of it.
            bool isDone = IsInChord;
            Replace(target.Start, target.End, chord);
            int end = target.Start + chord.Length;
            if(isDone) Set(Text, end, end);
            KeepInstrument(player, end);
        } else if(SelectionStart < SelectionEnd && Selected.Count > 0) {
            WriteChosen(Selected[0].Start);
            List<Note> selected = Selected;
            Note first = selected[0];
            // A rest in ticks has a length of its own, which only means the same without notes.
            string length = !first.IsWait ? first.Length
                          : HasTicks ? ShortenLength(LengthOf(first), [name], first.Start) : "";
            string note = WriteNote([name], length, isTied: false);
            Replace(first.Start, selected[^1].End, note);
            // It stays selected, to try another key.
            Set(Text, first.Start, first.Start + note.Length);
            KeepInstrument(player, SelectionEnd);
        } else {
            Insert(name);
            KeepInstrument(player, SelectionEnd);
        }
        return true;
    }

    // Whether the cursor is between the ( and the ) of a chord.
    public bool IsInChord => SelectionStart == SelectionEnd && Tokens.Exists(
        token => token.Text[0] == '(' && token.Start < SelectionStart &&
                 SelectionStart <= token.Start + (token.Text.IndexOf(')') is int end and >= 0
                                                      ? end : token.Text.Length));


    // START CHORD
    // Makes a chord of the note that the cursor touches, or the last one before it, if it isn't one
    // yet, and puts the cursor in it, ready for another tone. Does nothing if there is no such
    // note.
    //
    public void StartChord() {
        if(Target is not { CanBeChord: true } note) return;
        string tones = "(" + string.Concat(note.Tones.Select(tone => tone + " "));
        Replace(note.Start, note.End, tones + WriteNote([")"], note.Length, note.IsTied));
        Set(Text, note.Start + tones.Length, note.Start + tones.Length);
    }


    // OPEN CHORD
    // Is for a ( that the user types. It adds the ) too, and puts the cursor between them.
    //
    public void OpenChord() {
        FinishName();
        int place = Math.Max(SelectionStart, NotesStart);
        Replace(place, Math.Max(SelectionEnd, place), "");
        InsertWord(place, "()");
        place = Text.IndexOf("()", place) + 1;
        Set(Text, place, place);
    }


    // CLOSE CHORD
    // Is for a ) that the user types. If there is one where the cursor is, it only moves past that,
    // and any length, or a blank typed next would cut that off. Returns whether there was.
    //
    public bool CloseChord() {
        if(!IsInChord || SelectionStart == Text.Length || Text[SelectionStart] != ')') return false;
        int end = Tokens.Find(token => token.End > SelectionStart).End;
        Set(Text, end, end);
        return true;
    }

    // Ties the note that the cursor touches, or the last one before it, to the next one, or undoes
    // that.
    public void SwitchTie() {
        if(Target is { IsRest: false } note) {
            Replace(note.Start, note.End, WriteNote(note.Tones, note.Length, !note.IsTied));
        }
    }

    // Has the note that the cursor touches, or the last one before it, glide to the key that is
    // pressed next, or undoes that.
    public void SwitchGlide() {
        if(!CanGlide) return;
        Note note = Target;
        string tone = note.Tones[0];
        tone = note.IsGlide ? tone[..tone.IndexOf(SynthTune.Glide)] : tone + SynthTune.Glide;
        Replace(note.Start, note.End, WriteNote([tone], note.Length, note.IsTied));
        Set(Text, note.Start + tone.Length, note.Start + tone.Length);
    }

    public void InsertRest() => Insert(HasTicks ? SynthTune.Wait : SynthTune.Rest);


    // INSERT
    // Adds "tone" after the word that the cursor is in, or else at the cursor, and moves the cursor
    // past it, to where the next one goes. At the end of the text, that is after a blank, so that
    // the length can be changed for the next one. What was chosen for the next note goes in front
    // of it, but waits for that if this is a rest.
    //
    void Insert(string tone) {
        string length = IsAtOtherLength ? nextLength : Length;
        FinishName();
        int place = FindEnd();
        if(tone is not (SynthTune.Rest or SynthTune.Wait)) place = WriteChosen(place);
        length ??= DefaultLengthAt(place);
        string blank = char.IsWhiteSpace(Text[place - 1]) ? "" : " ";
        string shortest = ShortenLength(length, [tone], place);
        nextLength = length == DefaultLengthAt(place) ? null : length;
        string note = blank + WriteNote([tone], shortest, isTied: false);
        bool isLast = Text[place..].Trim() == "";
        bool hasBlank = place < Text.Length && char.IsWhiteSpace(Text[place]);
        string text = Text[..place] + note + (hasBlank ? "" : " ") + Text[place..];
        // Before another note, it stays with the new one, or it would touch the other.
        place += note.Length + (isLast ? 1 : 0);
        Set(text, place, place);
    }

    // Returns where something is added: at the cursor or, if that is inside a word, after it. At
    // the start of a word, it goes in front of that.
    int FindEnd() {
        int place = SelectionEnd < NotesStart ? Text.Length : SelectionEnd;
        return Tokens.Find(token => token.Start < place && place <= token.End)?.End ?? place;
    }

    // Takes out the note that the cursor touches, or the last one before it.
    public void DeleteNote() {
        if(Target is Note note) DeleteWord(note.Start, note.End);
    }
}
