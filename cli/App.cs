// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The command line app: reads the arguments and the script, has the api project do the work,
// and saves the audio. Everything it needs from outside is passed in, so the tests can run it
// whole.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;


// APP
// One run of script2audio.
//
public static class App {
    const string Usage = """
        Usage: script2audio <script.s2a> [-o <output>] [--mono] [--quality <quality>]
                            [--loudness <loudness>] [--chapters] [--no-chapter-marks]
                            [--subtitles] [--speaker-names] [--unnamed <character>]
                            [--force]
               script2audio --check <script.s2a or chapter.s2b>
               script2audio --keep-sounds <script.s2a> [-o <folder>]
               script2audio --keep-all-sounds <script.s2a> [-o <folder>]
               script2audio --list-voices
               script2audio --set-key [<key>]
               script2audio --test-key

          -o, --output   Where to save the audio. Its name says what kind of file to make: .mp3
                         or .m4b, an audiobook in one file (both on Windows only), .ogg, .flac
                         or .wav. The default is the script's name with .mp3 on Windows, and
                         .ogg on other systems.
          --mono         Use one channel, even if a sound is in stereo or has a pan.
          --quality      How good an .mp3, .m4b or .ogg sounds: smaller, standard or high. The
                         better it is, the bigger the file. The default is standard.
          --loudness     Bring the audio to a level: podcast (-16 LUFS), youtube (-14 LUFS),
                         audiobook (-20 dB RMS, for ACX), or a number from -30 to -10, which
                         is in LUFS, such as --loudness -18. Without this, it is as loud as
                         when the GUI plays it.
          --chapters     Make a file for each chapter, in a folder where the output would be.
                         For visitor.mp3, that is visitor-Chapters. The files are tracks of
                         an audiobook, with the cover and a playlist beside them. They can't
                         be .m4b, which has all the chapters in one file.
          --no-chapter-marks
                         Leave out the marks that let a player show the chapters. An .mp3, .m4b,
                         .ogg or .flac has them if the script has chapters.
          --subtitles    Also make a file of subtitles, beside the audio and with the same name,
                         but ending in .srt. With --chapters, there is one for each chapter.
          --speaker-names
                         The same, and have the subtitles say who speaks when that changes.
          --unnamed      The same, but never name this character, such as --unnamed Narrator.
          --force        Replace the output file, or the files in the folder of chapters, if
                         they already exist.
          --check        List the mistakes in the script, and say how much speech it still needs,
                         without making any audio. For a chapter's file, this checks the whole
                         script that it is in. This uses none of your quota. Without a
                         key, it can't check that TaskAGI has the voices.
          --keep-sounds  Synthesize the sounds of the script that take a while, such as music,
                         and keep them, so that it is ready sooner when the GUI opens it. They
                         go where speech is kept, or in the folder after -o. This uses none of
                         your quota, and needs no key.
          --keep-all-sounds
                         The same, but with the quick sounds too.
          --list-voices  List the voices that a script can use, one on each line, with tabs
                         between what is known about each. This uses none of your quota.
          --set-key      Save your TaskAGI key, or ask for it if you leave it out. It is only
                         saved if it works, and you are asked before it replaces another key
                         that works.
          --test-key     Check that TaskAGI can be reached and accepts your key. This uses none
                         of your quota.

        The key is shared with the GUI, so you can also set it there, in the Audio menu. If the
        environment variable HYPERVOICE_KEY is set, it is used instead.

        Speech is kept once it is generated, here or by Play in the GUI, so only what is new or
        has changed uses your quota.

        Once a day, this looks on GitHub for a newer version, and tells you where to get it.
        """;

    // How long to wait for GitHub, so that a bad connection doesn't hold up the user's work.
    static readonly TimeSpan UpdateTimeout = TimeSpan.FromSeconds(3);


    // RUN ASYNC
    // "updates" looks for a newer version, or is null not to look. Answers to questions are read
    // from "input". Progress, questions and news of an update are written to "output", and mistakes
    // and failures to "error". Returns the exit code: 0 if it worked, 1 if it failed or the user
    // said no, or 2 if the command line was wrong.
    //
    public static async Task<int> RunAsync(string[]    args,
                                           HttpClient  http,
                                           ApiKey      apiKey,
                                           UpdateCheck updates,
                                           string      speechFolder,
                                           TextReader  input,
                                           TextWriter  output,
                                           TextWriter  error) {
        if(args is ["-h" or "--help"]) {
            output.WriteLine(Usage);
            return 0;
        }
        await ReportUpdateAsync(updates, output);

        try {
            if(args is ["--test-key"]) return await TestKeyAsync(http, apiKey, output);
            if(args is ["--list-voices"]) return await ListVoicesAsync(http, apiKey, output);
            if((args is ["--check", string path] && !path.StartsWith('-')) ||
               (args is [string first, "--check"] && !first.StartsWith('-'))) {
                return await CheckAsync(args.First(arg => arg != "--check"), http, apiKey.Find(),
                                        speechFolder, output, error);
            }
            if(args is ["--keep-sounds" or "--keep-all-sounds", string script] &&
               !script.StartsWith('-')) {
                return KeepSounds(script, speechFolder, args[0] == "--keep-all-sounds", output,
                                  error);
            }
            if(args is ["--keep-sounds" or "--keep-all-sounds", string from,
                        "-o" or "--output", string to] &&
               !from.StartsWith('-') && to != "") {
                return KeepSounds(from, to, args[0] == "--keep-all-sounds", output, error);
            }
            if(args is ["--set-key"]) {
                output.Write("TaskAGI key: ");
                return await SetKeyAsync(input.ReadLine() ?? "", http, apiKey, input, output,
                                         error);
            }
            // A key that starts with a dash is more likely to be another option.
            if(args is ["--set-key", string key] && !key.StartsWith('-')) {
                return await SetKeyAsync(key, http, apiKey, input, output, error);
            }
        } catch(Exception ex) when(IsExpected(ex)) {
            error.WriteLine(ex.Message);
            return 1;
        }

        string scriptPath = null, audioPath = null;
        bool force = false, mono = false, marks = true, byChapter = false, valid = true;
        bool subtitles = false, names = false;
        string unnamed = null;
        AudioQuality quality = AudioQuality.Standard;
        var loudness = (Choice: LoudnessChoice.Off, Level: LoudnessTarget.FirstCustom);
        string mistake = null;
        for(int i = 0; i < args.Length; i++) {
            if(args[i] is "-o" or "--output" && i + 1 < args.Length) {
                audioPath = args[++i];
            } else if(args[i] == "--force") {
                force = true;
            } else if(args[i] == "--mono") {
                mono = true;
            } else if(args[i] == "--chapters") {
                byChapter = true;
            } else if(args[i] == "--no-chapter-marks") {
                marks = false;
            } else if(args[i] == "--subtitles") {
                subtitles = true;
            } else if(args[i] == "--speaker-names") {
                subtitles = names = true;
            } else if(args[i] == "--unnamed" && i + 1 < args.Length) {
                subtitles = names = true;
                if(unnamed is not null) mistake = "Only one character can be left unnamed.";
                unnamed = args[++i].Trim();
            } else if(args[i] == "--quality" && i + 1 < args.Length &&
                      FindQuality(args[i + 1]) is AudioQuality found) {
                quality = found;
                i++;
            } else if(args[i] == "--loudness" && i + 1 < args.Length) {
                // This takes whatever comes next, as a level starts with a minus sign.
                if(FindLoudness(args[++i]) is (LoudnessChoice, double) level) {
                    loudness = level;
                } else {
                    mistake = $"The loudness can't be '{args[i]}'. It has to be podcast, youtube, " +
                              "audiobook or a number from -30 to -10.";
                }
            } else if(scriptPath is null && !args[i].StartsWith('-')) {
                scriptPath = args[i];
            } else {
                valid = false;
            }
        }
        if(!valid || mistake is not null || string.IsNullOrEmpty(scriptPath) || audioPath == "") {
            error.WriteLine(Usage);
            if(mistake is not null) error.WriteLine($"\n{mistake}");
            return 2;
        }

        try {
            audioPath ??= Path.ChangeExtension(scriptPath, ExportOptions.Default.Extension);
            var options = new ExportOptions(ExportOptions.FindFormat(audioPath), mono, quality,
                                            marks, loudness.Choice, loudness.Level) {
                Subtitles    = subtitles,
                SpeakerNames = names,
                Unnamed      = unnamed ?? "",
            };
            if(byChapter) ChapterMixer.CheckFormat(options.Format);
            return await ConvertAsync(scriptPath, audioPath, options, byChapter, force, http,
                                      apiKey.Find(), speechFolder, output, error);
        } catch(Exception ex) when(IsExpected(ex)) {
            error.WriteLine(ex.Message);
            return 1;
        }
    }


    // FIND QUALITY
    // Returns null if there is no such quality.
    //
    static AudioQuality? FindQuality(string name) {
        return name.ToLowerInvariant() switch {
            "smaller"  => AudioQuality.Smaller,
            "standard" => AudioQuality.Standard,
            "high"     => AudioQuality.High,
            _          => null,
        };
    }


    // FIND LOUDNESS
    // Returns the choice that has this name, or Custom and the level if it is a number, or null if
    // it is neither.
    //
    static (LoudnessChoice Choice, double Level)? FindLoudness(string text) {
        double level = LoudnessTarget.FirstCustom;
        switch(text.ToLowerInvariant()) {
        case "podcast":
            return (LoudnessChoice.Podcast, level);
        case "youtube":
            return (LoudnessChoice.YouTube, level);
        case "audiobook":
            return (LoudnessChoice.Audiobook, level);
        default:
            return LoudnessTarget.ReadCustom(text) is double custom
                ? (LoudnessChoice.Custom, custom) : null;
        }
    }


    // REPORT UPDATE ASYNC
    // Writes where to get a newer version, if "updates" isn't null, hasn't looked today and finds
    // one that the user didn't skip in the GUI. Not being able to look is no reason to bother the
    // user, so it says nothing then.
    //
    static async Task ReportUpdateAsync(UpdateCheck updates, TextWriter output) {
        if(updates is null || !updates.IsDue(DateTime.UtcNow)) return;
        try {
            using var timeout = new CancellationTokenSource(UpdateTimeout);
            Update update = await updates.CheckAsync(timeout.Token);
            updates.MarkChecked(DateTime.UtcNow);
            if(update is null || updates.IsSkipped(update)) return;
            output.WriteLine($"script2audio {update.Version.ToString(3)} is available. You have " +
                             $"{updates.Current.ToString(3)}. Get it from {update.Page}");
        } catch(Exception ex) when(UpdateCheck.IsFailure(ex) || ex is OperationCanceledException) {
            // It looks again the next time.
        }
    }


    // IS EXPECTED
    // Returns whether this is a failure whose message is for the user, and not a bug.
    //
    static bool IsExpected(Exception ex) {
        return ex is TaskAgiException or IOException or InvalidDataException or ScriptException
                  or UnauthorizedAccessException;
    }


    // TEST KEY ASYNC
    // Asks TaskAGI about the account, and writes that it worked. Returns the exit code. Throws if
    // there is no key, TaskAGI can't be reached or it refuses the key.
    //
    static async Task<int> TestKeyAsync(HttpClient http, ApiKey apiKey, TextWriter output) {
        string key = apiKey.Find() ?? throw new TaskAgiException(ApiKey.Missing);
        await new TaskAgiClient(http, key).GetUsageAsync();
        output.WriteLine("TaskAGI was reached, and the key works.");
        return 0;
    }


    // LIST VOICES ASYNC
    // Writes every voice that a script can use. Each is on a line of its own, with its name first,
    // as a script has it, and tabs between the columns, so that a program can read it. Returns the
    // exit code. Throws if there is no key, or TaskAGI can't list its voices.
    //
    static async Task<int> ListVoicesAsync(HttpClient http, ApiKey apiKey, TextWriter output) {
        string key = apiKey.Find() ?? throw new TaskAgiException(ApiKey.Missing);
        VoiceList list = await new TaskAgiClient(http, key).GetVoicesAsync();
        void WriteRow(params string[] columns) {
            // A tab or a new line in a description would look like another column or voice.
            output.WriteLine(string.Join('\t', columns.Select(column => string.Join(
                ' ', (column ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries)))));
        }

        WriteRow("Voice", "Kind", "Gender", "Age", "Language", "Description");
        foreach(LibraryVoice voice in list.Voices) {
            WriteRow(voice.Name, "library", voice.Gender, voice.Age, voice.Language,
                     voice.Description);
        }
        foreach(ClonedVoice clone in list.Clones ?? []) {
            WriteRow(clone.Voice, "clone", "", "", string.Join(", ", clone.Languages ?? []),
                     "Can't be given moods");
        }
        return 0;
    }


    // CHECK ASYNC
    // Checks the script, or the one that it is a chapter of, without generating anything, and
    // writes how much speech it still needs. The key is null if there isn't one, and then the
    // voices aren't looked up. Returns the exit code, which is 1 if the script has errors. Throws
    // if the script can't be read or has the wrong extension, or TaskAGI can't list its voices.
    //
    static async Task<int> CheckAsync(string     scriptPath,
                                      HttpClient http,
                                      string     apiKey,
                                      string     speechFolder,
                                      TextWriter output,
                                      TextWriter error) {
        if(ChapterLinks.IsChapterFile(scriptPath)) {
            scriptPath = ChapterLinks.FindScript(scriptPath);
            output.WriteLine($"This is a chapter, so the whole script is checked: {scriptPath}");
        }
        CheckExtension(scriptPath);
        ScriptSource source = ScriptSource.Load(scriptPath);
        bool hasKey = !string.IsNullOrWhiteSpace(apiKey);
        TaskAgiClient client = hasKey ? new TaskAgiClient(http, apiKey) : null;
        var speeches = new SpeechCache(client, speechFolder);
        foreach(string beside in SpeechCache.FindPortable(source.Folder)) speeches.Add(beside);
        CheckResult check = hasKey
            ? await new ScriptConverter(client, speeches).CheckAsync(source)
            : ScriptParser.Parse(source);
        WriteProblems(check, scriptPath, error);
        if(check.Script is null) return 1;

        output.WriteLine("The script has no errors.");
        if(check.Script.Dialogs.Count == 0) {
            output.WriteLine("It has no dialogs, so it needs no speech.");
            return 0;
        }
        IReadOnlyList<Dialog> missing = speeches.FindMissing(check.Script.Dialogs);
        if(missing.Count == 0) {
            output.WriteLine("All its speech has been generated already.");
            return 0;
        }
        double minutes = UsageMeter.EstimateMinutes(missing.Sum(dialog => dialog.RequestLength));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Dialogs that need speech: {missing.Count}. That will use about {minutes:0.00} " +
            $"minutes of your TaskAGI quota."));
        if(!hasKey) output.WriteLine($"The voices weren't checked. {ApiKey.Missing}");
        return 0;
    }


    // KEEP SOUNDS
    // Synthesizes what the script plays, and keeps what was slow to make in the folder, or all of
    // it if "all" is true. Returns the exit code. Throws if the script can't be read, or a sound
    // can't be kept.
    //
    static int KeepSounds(string     scriptPath,
                          string     folder,
                          bool       all,
                          TextWriter output,
                          TextWriter error) {
        CheckExtension(scriptPath);
        CheckResult check = ScriptParser.Parse(ScriptSource.Load(scriptPath));
        WriteProblems(check, scriptPath, error);
        if(check.Script is null) return 1;

        var store = new SynthStore(folder);
        var sounds = new SoundCache(store: store);
        int count = 0;
        foreach(SoundSample sample in check.Script.Blocks.OfType<Cue>()
                    .Where(cue => !cue.Stop && !cue.Wait).Select(cue => Mixer.ReadSample(cue, null))
                    .Where(sample => !SoundSampler.IsFile(sample.Path) &&
                                     !SoundSampler.IsTbd(sample.Path))
                    .DistinctBy(sample => SynthStore.FileName(sample.Path, sample.Loop))) {
            if(!sounds.Get(sample.Path, sample.Loop).IsSlow && !all) continue;
            sounds.Keep([sample.Path], all);
            if(!store.Contains(sample.Path, sample.Loop)) {
                throw new IOException($"A sound couldn't be saved in {folder}.");
            }
            count++;
        }
        output.WriteLine($"Synthesized sounds kept in {folder}: {count}");
        return 0;
    }


    // SET KEY ASYNC
    // Saves the key, where the GUI finds it too, if TaskAGI accepts it. If another one is saved,
    // and TaskAGI doesn't say that it is wrong, the user has to agree first. Returns the exit code.
    // Throws if the key doesn't work or can't be checked, or the file of the saved key can't be
    // read or changed.
    //
    static async Task<int> SetKeyAsync(string     key,
                                       HttpClient http,
                                       ApiKey     apiKey,
                                       TextReader input,
                                       TextWriter output,
                                       TextWriter error) {
        key = key.Trim();
        if(!ApiKey.IsValid(key)) {
            error.WriteLine("That isn't a key. It can't be empty, or have spaces, quotes or " +
                            "special characters in it.");
            return 1;
        }
        await ApiKey.CheckAsync(http, key);

        string saved = apiKey.FindSaved();
        if(saved is not null && saved != key) {
            string question = await DescribeSavedKeyAsync(new TaskAgiClient(http, saved));
            if(question is not null) {
                output.Write($"{question} Replace it? [y/N] ");
                string answer = (input.ReadLine() ?? "").Trim().ToLowerInvariant();
                if(answer is not ("y" or "yes")) {
                    output.WriteLine("The key wasn't changed.");
                    return 1;
                }
            }
        }

        apiKey.Save(key);
        output.WriteLine("The key works, and is saved.");
        if(apiKey.IsFromEnvironment) {
            output.WriteLine($"The environment variable {ApiKey.Variable} is set, and is used " +
                             "instead of this key.");
        }
        return 0;
    }


    // DESCRIBE SAVED KEY ASYNC
    // Returns what to tell the user about the saved key, which the client uses, before it is
    // replaced, or null if TaskAGI says that it is wrong, so that nothing would be lost. If that
    // can't be found out, such as without a connection, the key may still be a good one.
    //
    static async Task<string> DescribeSavedKeyAsync(TaskAgiClient client) {
        try {
            await client.GetUsageAsync();
            return "A key that works is already saved.";
        } catch(TaskAgiException ex) {
            return ex.IsWrongKey
                ? null
                : $"A key is already saved, and may work, but it couldn't be checked. {ex.Message}";
        }
    }


    // CONVERT ASYNC
    // Turns the script into a file at "audioPath", or, if "byChapter" is true, into a file for each
    // chapter, in a folder beside that. It replaces what is already there only if "force" is true.
    // The key is null if there isn't one. Returns the exit code. Throws if the script's name has
    // the wrong extension, a file can't be used, there is no key, TaskAGI fails, the script has no
    // chapters to make files for, or the audio can't be mixed.
    //
    static async Task<int> ConvertAsync(string        scriptPath,
                                        string        audioPath,
                                        ExportOptions options,
                                        bool          byChapter,
                                        bool          force,
                                        HttpClient    http,
                                        string        apiKey,
                                        string        speechFolder,
                                        TextWriter    output,
                                        TextWriter    error) {
        if(ChapterLinks.IsChapterFile(scriptPath)) {
            throw new IOException($"{scriptPath} is only a chapter. Make the audio from its " +
                                  $"script, {ChapterLinks.FindScript(scriptPath)}.");
        }
        CheckExtension(scriptPath);
        ScriptSource source = ScriptSource.Load(scriptPath);
        string folder = source.Folder;
        string chaptersFolder = !byChapter ? null : Path.Combine(
            Path.GetDirectoryName(audioPath),
            ChapterMixer.FindFolderName(Path.GetFileNameWithoutExtension(audioPath)));
        CheckAudioPath(scriptPath, audioPath, options, chaptersFolder, force);

        bool hasKey = !string.IsNullOrWhiteSpace(apiKey);
        if(!hasKey && ScriptParser.Parse(source) is var parsed &&
           parsed.Script?.Dialogs.Count != 0) {
            // The file can still be checked for most mistakes without a key.
            WriteProblems(parsed, scriptPath, error);
            throw new TaskAgiException(ApiKey.Missing);
        }

        TaskAgiClient client = hasKey ? new TaskAgiClient(http, apiKey) : null;
        var speeches = new SpeechCache(client, speechFolder);
        IReadOnlyList<string> portable = SpeechCache.FindPortable(folder);
        foreach(string beside in portable) speeches.Add(beside);
        // A saved copy of an example can still use the sounds installed with the app.
        string examples = ExampleScript.SpeechIn(ExampleScript.InstalledFolder);
        var sounds = new SoundCache(store: new SynthStore([speechFolder, ..portable, examples]));
        var converter = new ScriptConverter(client, speeches);
        CheckResult check = await converter.CheckAsync(source);
        WriteProblems(check, scriptPath, error);
        if(check.Script is null) return 1;
        if(byChapter && !check.Script.Blocks.Any(
            block => block is Division { Level: DivisionLevel.Chapter })) {
            throw new InvalidDataException(
                "The script has no chapters. One starts with a line such as '## The Storm'.");
        }
        if(options.Unnamed != "" && !check.Script.Characters.Any(character =>
               character.Name.Equals(options.Unnamed, StringComparison.OrdinalIgnoreCase))) {
            throw new InvalidDataException(
                $"The script has no character called '{options.Unnamed}'.");
        }
        void CheckSounds(string path) {
            ScriptConverter.CheckAudioPath(check.Script.Sounds.Select(s => (s.Name, s.Path)),
                                           folder, path);
        }
        if(!byChapter) CheckSounds(audioPath);

        try {
            await MakeAsync();
        } catch(ScriptException ex) {
            // Its line is that of the script with its chapters in it.
            throw new InvalidDataException($"{source.DescribeLine(ex.Line)}: {ex.Reason}", ex);
        }
        return 0;

        async Task MakeAsync() {
            IReadOnlyList<byte[]> speech = await converter.GenerateAsync(check.Script, progress => {
                if(progress.Next is null) return;
                output.WriteLine($"[{progress.Number}/{progress.Count}] " +
                                 progress.Next.Character.Name);
            });
            output.WriteLine("Mixing");
            if(byChapter) {
                MixLayout layout = Mixer.LayOut(check.Script, speech, folder,
                                                sounds: sounds);
                var tags = FileTags.Create(check.Script.Title, check.Script.Metadata, folder);
                // How many there are depends on which have any audio.
                foreach(string name in ChapterMixer.FindFileNames(layout, options, tags)) {
                    CheckSounds(Path.Combine(chaptersFolder, name));
                }
                LoudnessPlan plan = ChapterMixer.WriteFiles(layout, options, chaptersFolder,
                                                            tags: tags);
                int count = layout.Chapters.Count;
                output.WriteLine(options.Subtitles
                    ? $"Saved {count} files and their subtitles in {chaptersFolder}"
                    : $"Saved {count} files in {chaptersFolder}");
                output.WriteLine(plan.Describe());
                if(plan.DescribeChapters() is string outside) output.WriteLine(outside);
                return;
            }
            LoudnessPlan loudness = null;
            Mixer.WriteFile(audioPath, file => {
                (MixLayout layout, loudness) =
                    Mixer.Mix(check.Script, speech, folder, options, file, sounds: sounds);
                Subtitles.WriteFile(layout, options, audioPath);
            });
            output.WriteLine($"Saved {audioPath}");
            if(options.Subtitles) output.WriteLine($"Saved {Subtitles.PathFor(audioPath)}");
            output.WriteLine(loudness.Describe());
        }
    }


    // CHECK EXTENSION
    // Throws if the file's name doesn't end as a script's does.
    //
    static void CheckExtension(string scriptPath) {
        if(Path.GetExtension(scriptPath).Equals(ScriptParser.FileExtension,
                                                StringComparison.OrdinalIgnoreCase)) {
            return;
        }
        throw new IOException($"{scriptPath} isn't a script file. Its name must end in " +
                              $"{ScriptParser.FileExtension}.");
    }


    // CHECK AUDIO PATH
    // Finds problems with the output file, or with the folder of chapters, if it isn't null, before
    // any speech is paid for. Throws if "audioPath" is the script itself, if its folder doesn't
    // exist, or if what would be made does and "force" is false.
    //
    static void CheckAudioPath(string scriptPath, string audioPath, ExportOptions options,
                               string chaptersFolder, bool force) {
        string fullPath = Path.GetFullPath(audioPath);
        if(fullPath.Equals(Path.GetFullPath(scriptPath), StringComparison.OrdinalIgnoreCase)) {
            throw new IOException("The output file can't be the script itself.");
        }
        if(!Directory.Exists(Path.GetDirectoryName(fullPath))) {
            throw new IOException($"The folder for {audioPath} doesn't exist.");
        }
        if(chaptersFolder is not null) {
            if(!Directory.Exists(chaptersFolder) || force) return;
            throw new IOException($"The folder {chaptersFolder} already exists. Use --force to " +
                                  "replace the chapters in it, or -o to choose another name.");
        }
        string[] paths = options.Subtitles ? [audioPath, Subtitles.PathFor(audioPath)]
                                           : [audioPath];
        if(paths.FirstOrDefault(File.Exists) is string existing && !force) {
            throw new IOException($"{existing} already exists. Use --force to replace it, or " +
                                  "-o to choose another name.");
        }
    }


    // WRITE PROBLEMS
    // Writes each problem after the file it is in, which is the script or one of its chapters.
    //
    static void WriteProblems(CheckResult check, string scriptPath, TextWriter error) {
        string folder = Path.GetDirectoryName(scriptPath) ?? "";
        foreach(Problem problem in check.Problems) {
            string path = problem.File is null ? scriptPath : Path.Combine(folder, problem.File);
            error.WriteLine($"{path}: {problem}");
        }
    }
}
