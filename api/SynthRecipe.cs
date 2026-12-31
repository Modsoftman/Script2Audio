// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Reads the recipes of sounds that the app makes by itself, such as [bell, C4 E4]. A script has one
// in place of the path of a sound's file. It can go over several lines.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;


// SYNTH RECIPE
// What to synthesize. This is the only thing that decides what is a recipe and what is wrong with
// one, so that both ways of reading a script agree.
//
public class SynthRecipe {
    const string MorseName = "morse";
    const char Open = '[', Close = ']';
    const double MostSeconds = 120;

    // How long a dot of Morse code is, in seconds. The rest is counted in dots.
    internal const double DotSeconds = 0.08;
    const int LetterGap = 3, WordGap = 7;

    public static IReadOnlyList<string> Instruments { get; } =
        ["harp", PianoName, "music box", "bell", "chime", "pad", "guitar", "marimba", "flute",
         "organ", "choir", "choir ooh", "strings", ViolinName, ViolaName, CelloName, BassName,
         TimpaniName, TrumpetName, "horn", "trombone", "tuba", "clarinet", "oboe", "bassoon",
         DrumsName, FoleyName, WeatherName];

    public const string PianoName = "piano", ViolinName = "violin", ViolaName = "viola",
                        CelloName = "cello", BassName = "double bass",
                        TimpaniName = "timpani", TrumpetName = "trumpet";

    // What a recipe starts with in place of an instrument if it has none until an i=.
    public const string MusicName = "music";

    // What comes after i= to go back to the instrument that it starts with.
    public const string DefaultName = "default";

    // The instrument that has drums to hit in place of notes.
    public const string DrumsName = "drums";

    // What its notes are called. Each has its index here as its key.
    public static IReadOnlyList<string> Drums { get; } =
        ["kick", "snare", "hat", "open", "clap", "high", "mid", "low", "ride", "crash"];

    // What can come after i=, to go on with another instrument. A name with a blank has a hyphen
    // there. Those with a force aren't, as how loud they are has rules of its own.
    public static IReadOnlyList<string> Mixable { get; } =
        [..Instruments.Where(name => !HasForce(name)).Select(name => name.Replace(' ', '-'))];

    // The one that has footsteps, doors, voices and the like, in the same way. Each needs its
    // recordings.
    // FoleyExperimental can add more, but only as the app starts, before anything reads them.
    public const string FoleyName = "foley";
    public static IReadOnlyList<string> Foley => foley;
    static readonly List<string> foley =
        ["woodstep", "stonestep", "slap", "dooropen", "doorshut", "knock", "eww", "yuck"];

    // Those to offer to the user. The others still play in the scripts that have them.
    public static IEnumerable<string> ShownFoley =>
        Foley.Where(name => !FoleyExperimental.IsHidden(name));

    // The hits of foley that have a voice, which are the only ones that s= changes.
    public static IEnumerable<string> Voices => Foley.Where(name => FindVoice(name) is not null);

    // The one that has the weather, in the same way. Rain and wind go on for as long as they are
    // held, and thunder is only struck.
    public const string WeatherName = "weather";
    public static IReadOnlyList<string> Weather { get; } = ["rain", "wind", "thunder"];

    // The one that is still to be found. It is silent, and SoundSampler sees to that.
    public const string TbdName = "tbd";

    // Those that only have a name.
    static readonly string[] Plain = [
        "monitor", "ringing", "phone", "wind", "surf", "static", "drone", "heartbeat", TbdName,
    ];

    // What a recipe can start with.
    public static IReadOnlyList<string> Names { get; } =
        [MusicName, ..Instruments, MorseName, ..Plain];

    // The range that nearly all of the instruments sound good in, C2 to C7, that of a whole piano,
    // A0 to C8, which only that has, and those of the recordings of the violin, G3 to E7, the viola,
    // C3 to G6, the cello, C2 to A5, and the double bass, E1 to G4. Real timpani only go from about
    // C2 to C4, and a trumpet from E3 to Eb6.
    static readonly SynthRange Usual = new(12 * 2, 12 * 7), Whole = new(9, 12 * 8),
                               Violin = new(12 * 3 + 7, 12 * 7 + 4),
                               Viola = new(12 * 3, 12 * 6 + 7),
                               Cello = new(12 * 2, 12 * 5 + 9), Bass = new(12 + 4, 12 * 4 + 7),
                               Timpani = new(12 * 2, 12 * 4),
                               Trumpet = new(12 * 3 + 4, 12 * 6 + 3);

    static readonly string[] KeyNames =
        ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    // How the path of a file ends.
    static readonly Regex SoundFile = new(@"\.(mp3|ogg|oga|flac|wav)$", RegexOptions.IgnoreCase);

    static readonly Regex Tone = new("^([A-G])([#b]?)([0-9])$");

    // What gives a sound other random numbers. It goes right after the comma behind its name.
    public const string SeedStart = "seed=";
    static readonly Regex SeedWord = new($@"\G\s*{SeedStart}([0-9]{{1,9}})(?!\S)");

    // The most that Reseed picks, so that recipes stay short. Any that is typed can be longer.
    const int MostPicked = 9999;

    // What TryParse found for the recipes that it read last, with room for that many characters.
    // Nothing changes a recipe once it has been read, so everyone can have the same one.
    static readonly RecentValues<string, (SynthRecipe Recipe, string Mistake)> known =
        new(200_000);

    // Those with nothing random. The words of Morse code can also look like a seed.
    static readonly string[] Unvaried = ["monitor", "ringing", "heartbeat", MorseName, TbdName];

    // Those that are plainly different with another seed, whatever their recipe says. In the
    // others, such as the instruments, only what is left to chance is.
    static readonly string[] Varied = [FoleyName, WeatherName, "wind", "static", "drone"];

    static readonly Dictionary<char, string> MorseCode = new() {
        ['A'] = ".-",     ['B'] = "-...",   ['C'] = "-.-.",   ['D'] = "-..",    ['E'] = ".",
        ['F'] = "..-.",   ['G'] = "--.",    ['H'] = "....",   ['I'] = "..",     ['J'] = ".---",
        ['K'] = "-.-",    ['L'] = ".-..",   ['M'] = "--",     ['N'] = "-.",     ['O'] = "---",
        ['P'] = ".--.",   ['Q'] = "--.-",   ['R'] = ".-.",    ['S'] = "...",    ['T'] = "-",
        ['U'] = "..-",    ['V'] = "...-",   ['W'] = ".--",    ['X'] = "-..-",   ['Y'] = "-.--",
        ['Z'] = "--..",   ['0'] = "-----",  ['1'] = ".----",  ['2'] = "..---",  ['3'] = "...--",
        ['4'] = "....-",  ['5'] = ".....",  ['6'] = "-....",  ['7'] = "--...",  ['8'] = "---..",
        ['9'] = "----.",  ['.'] = ".-.-.-", [','] = "--..--", ['?'] = "..--..", ['\''] = ".----.",
        ['!'] = "-.-.--", ['/'] = "-..-.",  ['('] = "-.--.",  [')'] = "-.--.-", ['&'] = ".-...",
        [':'] = "---...", ['='] = "-...-",  ['+'] = ".-.-.",  ['-'] = "-....-", ['"'] = ".-..-.",
        ['@'] = ".--.-.",
    };

    // One of Names.
    public string Name { get; }

    // What its random numbers come from, or null for those that it has without any.
    public int? Seed { get; private init; }

    // What an instrument plays, or null for the other sounds.
    public SynthTune Tune { get; private set; }

    // For Morse code, where each dot or dash starts and how long it is, in dots, and how long all
    // of it takes, with the gap after a word.
    public IReadOnlyList<(int Start, int Length)> Signals { get; private set; } = [];
    public int Dots { get; private set; }

    // The names that it has in place of notes, or null if it has notes.
    public IReadOnlyList<string> Hits => FindHits(Name);

    // How long the notes or the words take, without what goes on ringing, or 0 for the other
    // sounds.
    public double Seconds => Tune?.Seconds ?? Dots * DotSeconds;


    // CONSTRUCTOR
    // Starts without any notes.
    //
    SynthRecipe(string name) {
        Name = name;
    }


    // HAS TUNE
    // Returns whether notes, or hits in place of them, come after the name.
    //
    public static bool HasTune(string name) => name == MusicName || Instruments.Contains(name);


    // FIND HITS
    // Returns the names of what the instrument can hit, or null if it plays notes.
    //
    public static IReadOnlyList<string> FindHits(string name) => name switch {
        DrumsName   => Drums,
        FoleyName   => Foley,
        WeatherName => Weather,
        _           => null,
    };

    // Returns whether the instrument has f=, which then decides how loud it is.
    public static bool HasForce(string name) => name is FoleyName or WeatherName;

    // Returns whether the lengths are in ticks, which are beats of the tempo, and not note lengths,
    // as these aren't music.
    public static bool HasTicks(string name) => HasForce(name);


    // FIND INSTRUMENT
    // Returns the name of the instrument that "value", one of Mixable, is for, or null if it isn't
    // one.
    //
    internal static string FindInstrument(string value) {
        return Mixable.Contains(value) ? value.Replace('-', ' ') : null;
    }


    // TAKE PART
    // Returns the recipe for only the notes of this that "instrument" plays. It takes as long as all
    // of them.
    //
    internal SynthRecipe TakePart(string instrument) {
        return new SynthRecipe(instrument) { Tune = Tune.TakePart(instrument), Seed = Seed };
    }


    // FIND VOICE
    // Returns the recommended maximum range of the voice in a hit of foley, as the fewest and the
    // most semitones higher that it can be, or null if it has none.
    //
    internal static (double Least, double Most)? FindVoice(string hit) {
        return hit is "eww" or "yuck" ? (-6, 12) : FoleyExperimental.FindVoice(hit);
    }


    // ADD FOLEY
    // The recordings of the hit have to be there already.
    //
    internal static void AddFoley(string name) {
        if(!foley.Contains(name)) foley.Add(name);
    }


    // IS RECIPE
    // Returns whether the path of a sound is a recipe and not a file, even if the recipe has a
    // mistake. All of it is in square brackets, or would be if they were closed.
    //
    public static bool IsRecipe(string path) {
        path = path.Trim();
        if(!path.StartsWith(Open)) return false;
        int close = path.IndexOf(Close);
        return close == path.Length - 1 || close < 0 && !SoundFile.IsMatch(path);
    }


    // SPLIT
    // Divides what comes after a sound's name into the path or the recipe, and what comes after the
    // semicolon behind that, or null if there is none.
    //
    internal static (string Path, string Settings) Split(string entry) {
        entry = entry.Trim();
        int close = entry.StartsWith(Open) ? entry.IndexOf(Close) : -1;
        int end = entry.IndexOf(';', Math.Max(0, close));
        return end < 0 ? (entry, null) : (entry[..end].Trim(), entry[(end + 1)..]);
    }


    // FIND LAST
    // Returns the index of the last line of the sound that starts at the index "first", as a recipe
    // goes on until its bracket is closed. If the bracket is never closed, it goes on to the next
    // blank line, heading or sound, so that everything after it is still read. If "isEntry" is
    // true, the lines are only those of one entry, which is being typed, and the last of them can
    // be blank so far.
    //
    internal static int FindLast(IReadOnlyList<string> lines, bool[] isComment, int first,
                                 bool isEntry) {
        return FindLast(lines, isComment, first, ScriptParser.SplitAtColon(lines[first]).After,
                        isEntry);
    }

    // Does the same for a sound that starts with "start" on its first line, or null.
    internal static int FindLast(IReadOnlyList<string> lines, bool[] isComment, int first,
                                 string start, bool isEntry) {
        if(start is null || start.Contains(Close) || !IsRecipe(Split(start).Path)) return first;
        int last = first;
        for(int i = first + 1; i < lines.Count; i++) {
            if(isComment[i]) continue;
            string line = lines[i].Trim();
            if(line == "") return isEntry && i == lines.Count - 1 ? i : last;
            if(ScriptParser.IsAnyHeading(line) || line.Contains(Open) ||
               line.Contains(':') && SoundFile.IsMatch(Split(line).Path)) {
                return last;
            }
            last = i;
            if(line.Contains(Close)) return last;
        }
        return last;
    }


    // WRAP
    // Returns the text in brackets, as a recipe goes in a script.
    //
    public static string Wrap(string text) {
        return Tidy(Open + text.Trim(' ', '\t') + Close);
    }


    // UNWRAP
    // Returns what is in the brackets of a path for which IsRecipe is true.
    //
    public static string Unwrap(string path) => path.Trim().TrimStart(Open).TrimEnd(Close);


    // TIDY
    // Returns the recipe without blank lines, which would end it, or blanks at the ends of its
    // lines. The others stay, so that it can be laid out.
    //
    internal static string Tidy(string path) {
        return string.Join('\n', path.Trim().ReplaceLineEndings("\n").Split('\n')
                                      .Select(line => line.TrimEnd()).Where(line => line != ""));
    }


    // ARE SAME
    // Returns whether two recipes are the same, however they are laid out over lines.
    //
    public static bool AreSame(string first, string second) {
        return first == second || JoinWords(first) == JoinWords(second);
    }


    // JOIN WORDS
    // Returns the recipe on one line, with one blank between its words. It makes the same sound,
    // and is equal for two recipes that are the same.
    //
    internal static string JoinWords(string recipe) {
        return string.Join(' ', recipe.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
    }


    // CAN HAVE SEED
    // Returns whether the sound of that name has anything random in it, however little.
    //
    static bool CanHaveSeed(string name) => Names.Contains(name) && !Unvaried.Contains(name);


    // FIND SEED
    // Reads the seed at the index "start" of the text, which is right after the comma behind
    // "name". Returns it, or null if there is none, and where what comes after it starts.
    //
    internal static (int? Seed, int End) FindSeed(string text, int start, string name) {
        Match match = CanHaveSeed(name) ? SeedWord.Match(text, start) : Match.Empty;
        return match.Success ? (int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
                                match.Index + match.Length)
                             : (null, start);
    }


    // RESEED
    // Returns the recipe with another seed, and the rest as it is written. One without a seed only
    // gets one if that makes a difference that is easy to hear. Otherwise, or if it has a mistake,
    // this returns it unchanged.
    //
    public static string Reseed(string path) {
        if(TryParse(path, out _) is not SynthRecipe recipe ||
           recipe is { Seed: null, Tune: not { HasChance: true } } &&
           !Varied.Contains(recipe.Name)) {
            return path;
        }
        int seed;
        do {
            seed = Random.Shared.Next(1, MostPicked + 1);
        } while(seed == recipe.Seed);
        path = path.Trim();
        int comma = path.IndexOf(',');
        int end = comma < 0 ? path.Length - 1 : FindSeed(path[..^1], comma + 1, recipe.Name).End;
        string name = path[..(comma < 0 ? end : comma)].TrimEnd(), rest = path[end..];
        string blank = rest[0] == Close || char.IsWhiteSpace(rest[0]) ? "" : " ";
        return $"{name}, {SeedStart}{seed}{blank}{rest}";
    }


    // PARSE
    // Reads a path for which IsRecipe is true. Throws if it has a mistake.
    //
    public static SynthRecipe Parse(string path) {
        return TryParse(path, out string mistake) ?? throw new InvalidDataException(mistake);
    }


    // TRY PARSE
    // Does the same, but returns null if there is a mistake, and sets "mistake" to a sentence that
    // says what it is, or to null if there is none. The GUI asks this several times about every
    // recipe of the script after every letter that is typed, and reading music takes a while, so
    // what was read lately is remembered. It can be used from any thread.
    //
    public static SynthRecipe TryParse(string path, out string mistake) {
        path = path.Trim();
        if(!known.TryGet(path, out (SynthRecipe Recipe, string Mistake) found)) {
            found.Recipe = Read(path, out mistake);
            // It can quote something that goes over the end of a line.
            if(mistake is not null) found.Mistake = Regex.Replace(mistake, @"\s+", " ");
            known.Add(path, found, path.Length);
        }
        mistake = found.Mistake;
        return found.Recipe;
    }

    static SynthRecipe Read(string path, out string mistake) {
        if(!path.EndsWith(Close)) {
            mistake = "The square bracket isn't closed. A ] has to come after what to " +
                      "synthesize, without any blank lines before it, as in [wind].";
            return null;
        }
        if(path.Contains(';')) {
            mistake = "The settings of a sound go after the ], as in [wind]; volume=50.";
            return null;
        }
        string[] parts = Unwrap(path).Split(',', 2, StringSplitOptions.TrimEntries);
        string name = TidyName(parts[0]);
        string rest = parts.Length > 1 ? parts[1] : null;
        if(!Names.Contains(name)) {
            string problem = name == "" ? "Say what to synthesize."
                                        : $"'{parts[0]}' can't be synthesized.";
            mistake = $"{problem} The choices are {string.Join(", ", Names.SkipLast(1))} and " +
                      $"{Names[^1]}, with a comma before anything else.";
            return null;
        }
        (int? seed, int end) = FindSeed(rest ?? "", 0, name);
        var recipe = new SynthRecipe(name) { Seed = seed };
        if(HasTune(name)) {
            recipe.Tune = SynthTune.TryParse(rest ?? "", out mistake, name);
            mistake ??= DescribeLength(recipe.Seconds);
            return mistake is null ? recipe : null;
        }
        mistake = name == MorseName ? recipe.ReadMorse(rest ?? "") :
                  rest is null || seed is not null && rest[end..] == ""
                                    ? null :
                  CanHaveSeed(name) ? $"Only a seed can come after '{name}', a whole number of " +
                                      $"up to 9 digits, as in [{name}, {SeedStart}42]."
                                    : $"Nothing can come after '{name}' in [{name}].";
        return mistake is null ? recipe : null;
    }


    internal static string TidyName(string name) {
        return Regex.Replace(name.Trim(), @"\s+", " ").ToLowerInvariant();
    }


    // READ TUNE
    // Returns the notes of the recipe in the text of an entry, which can have comments in it. Their
    // words are where they are in that text. "start" is where to look for the recipe from, such as
    // after the name of a sound. Returns null if there is none, it isn't for an instrument, or it
    // has a mistake.
    //
    public static SynthTune ReadTune(string text, int start = 0) {
        text = ScriptComments.Mask(text);
        int open = text.IndexOf(Open, start);
        int close = open < 0 ? -1 : text.IndexOf(Close, open);
        if(close < 0) return null;
        int comma = text.IndexOf(',', open, close - open);
        if(comma < 0) return null;
        string name = TidyName(text[(open + 1)..comma]);
        return HasTune(name)
            ? SynthTune.TryParse(text[..close], comma + 1, name, out _, out _) : null;
    }


    // READ KEY
    // Returns how many half steps the note is above C0, or null if there is none, or a piano
    // doesn't have it. FindRange has what an instrument can play of that. If "hits" isn't null, the
    // name is one of those, and this returns its index.
    //
    public static int? ReadKey(string name, IReadOnlyList<string> hits) {
        if(hits is not null) return hits.Contains(name) ? hits.ToList().IndexOf(name) : null;
        return ReadKey(name);
    }

    public static int? ReadKey(string name) {
        Match match = Tone.Match(name);
        if(!match.Success) return null;
        int key = Array.IndexOf(KeyNames, match.Groups[1].Value);
        key += match.Groups[2].Value switch { "" => 0, "#" => 1, _ => -1 };
        key += 12 * (match.Groups[3].Value[0] - '0');
        return Whole.Contains(key) ? key : null;
    }


    // FIND RANGE
    // Returns the notes that the instrument with that name can play.
    //
    public static SynthRange FindRange(string instrument) {
        return instrument switch {
            PianoName   => Whole,
            ViolinName  => Violin,
            ViolaName   => Viola,
            CelloName   => Cello,
            BassName    => Bass,
            TimpaniName => Timpani,
            TrumpetName => Trumpet,
            _           => Usual,
        };
    }


    // NAME KEY
    // Returns the name of the note that is "key" half steps above C0. Those between two letters are
    // written as sharps.
    //
    public static string NameKey(int key) => $"{KeyNames[key % 12]}{key / 12}";

    // Does the same for one of "hits", if that isn't null.
    public static string NameKey(int key, IReadOnlyList<string> hits) => hits?[key] ?? NameKey(key);


    // WRITE MORSE
    // Returns the dots and dashes, to show to the user, with spaces between the letters. What has
    // no code is left out.
    //
    public static string WriteMorse(string words) {
        IEnumerable<string> written = words
            .Split((char[])null, StringSplitOptions.RemoveEmptyEntries)
            .Select(word => string.Join("  ", word.Select(char.ToUpperInvariant)
                                                  .Where(MorseCode.ContainsKey)
                                                  .Select(letter => MorseCode[letter])));
        return string.Join("  /  ", written).Replace('.', '•').Replace('-', '–');
    }


    // Returns whether there is Morse code for "letter".
    internal static bool HasMorse(char letter) {
        return MorseCode.ContainsKey(char.ToUpperInvariant(letter));
    }


    // READ MORSE
    // Reads the words to send. Returns what is wrong with them, or null if nothing is.
    //
    string ReadMorse(string text) {
        var signals = new List<(int, int)>();
        foreach(string word in text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries)) {
            foreach(char letter in word) {
                if(!MorseCode.TryGetValue(char.ToUpperInvariant(letter), out string code)) {
                    return $"There is no Morse code for '{letter}'.";
                }
                foreach(char signal in code) {
                    int length = signal == '.' ? 1 : 3;
                    signals.Add((Dots, length));
                    Dots += length + 1;
                }
                Dots += LetterGap - 1;
            }
            Dots += WordGap - LetterGap;
        }
        if(signals.Count == 0) return "There are no words to send, as in [morse, SOS].";
        Signals = signals;
        return DescribeLength(Dots * DotSeconds);
    }

    static string DescribeLength(double seconds) {
        return seconds <= MostSeconds ? null : string.Create(CultureInfo.InvariantCulture,
            $"It would take {seconds:0} seconds, and the most is {MostSeconds}.");
    }
}
