// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The command line app: reads the arguments and the script, has the api project do the work,
// and saves the audio. Everything it needs from outside is passed in, so the tests can run it
// whole.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;


// APP
// One run of script2audio.
//
public static class App {
    const string Usage = """
        Usage: script2audio <script.s2a> [-o <output.mp3>] [--force]

          -o, --output   Where to save the audio. The default is the script's name with .mp3.
          --force        Replace the output file if it already exists.

        Set your TaskAGI key in the Help menu of the GUI. Without one there, it is read from a
        file named env.dev in the folder you run this from, as HYPERVOICE_KEY=<your key>. An
        environment variable of that name is used instead of either if set.

        Speech is kept once it is generated, here or by Play in the GUI, so only what is new or
        has changed uses your quota.
        """;


    // RUN ASYNC
    // Runs the app with the command line "args". Requests go through "http" with the TaskAGI
    // key "apiKey", which is null if there isn't one. Speech is kept in "speechFolder". Progress
    // is written to "output", and mistakes and failures to "error". Returns the exit code: 0 if
    // it worked, 1 if it failed, or 2 if the command line was wrong.
    //
    public static async Task<int> RunAsync(string[]   args,
                                           HttpClient http,
                                           string     apiKey,
                                           string     speechFolder,
                                           TextWriter output,
                                           TextWriter error) {
        if(args is ["-h" or "--help"]) {
            output.WriteLine(Usage);
            return 0;
        }

        string scriptPath = null, audioPath = null;
        bool force = false, valid = true;
        for(int i = 0; i < args.Length; i++) {
            if(args[i] is "-o" or "--output" && i + 1 < args.Length) {
                audioPath = args[++i];
            } else if(args[i] == "--force") {
                force = true;
            } else if(scriptPath is null && !args[i].StartsWith('-')) {
                scriptPath = args[i];
            } else {
                valid = false;
            }
        }
        if(!valid || string.IsNullOrEmpty(scriptPath) || audioPath == "") {
            error.WriteLine(Usage);
            return 2;
        }

        try {
            return await ConvertAsync(scriptPath,
                                      audioPath ?? Path.ChangeExtension(scriptPath, ".mp3"),
                                      force, http, apiKey, speechFolder, output, error);
        } catch(Exception ex) when(ex is TaskAgiException || ex is IOException ||
                                   ex is InvalidDataException || ex is ScriptException ||
                                   ex is UnauthorizedAccessException) {
            error.WriteLine(ex.Message);
            return 1;
        }
    }


    // CONVERT ASYNC
    // Turns the script at "scriptPath" into an MP3 at "audioPath", replacing a file that is
    // already there only if "force" is true. The other parameters are as for RunAsync. Returns
    // the exit code. Throws if the script's name has the wrong extension, a file can't be used,
    // there is no key, TaskAGI fails, or the audio can't be mixed.
    //
    static async Task<int> ConvertAsync(string     scriptPath,
                                        string     audioPath,
                                        bool       force,
                                        HttpClient http,
                                        string     apiKey,
                                        string     speechFolder,
                                        TextWriter output,
                                        TextWriter error) {
        if(!Path.GetExtension(scriptPath).Equals(ScriptParser.FileExtension,
                                                 StringComparison.OrdinalIgnoreCase)) {
            throw new IOException($"{scriptPath} isn't a script file. Its name must end in " +
                                  $"{ScriptParser.FileExtension}.");
        }
        byte[] file = await File.ReadAllBytesAsync(scriptPath);
        string folder = Path.GetDirectoryName(Path.GetFullPath(scriptPath));
        CheckAudioPath(scriptPath, audioPath, force);

        if(string.IsNullOrWhiteSpace(apiKey)) {
            // The file can still be checked for most mistakes without a key.
            WriteProblems(ScriptParser.Parse(file, folder), scriptPath, error);
            throw new TaskAgiException(ApiKey.Missing);
        }

        var client = new TaskAgiClient(http, apiKey);
        var converter = new ScriptConverter(client, new SpeechCache(client, speechFolder));
        CheckResult check = await converter.CheckAsync(file, folder);
        WriteProblems(check, scriptPath, error);
        if(check.Script is null) return 1;
        ScriptConverter.CheckAudioPath(check.Script.Sounds.Select(s => (s.Name, s.Path)), folder,
                                       audioPath);

        IReadOnlyList<byte[]> speech = await converter.GenerateAsync(check.Script, progress => {
            if(progress.Next is null) return;
            output.WriteLine($"[{progress.Number}/{progress.Count}] " +
                             progress.Next.Character.Name);
        });
        output.WriteLine("Mixing");
        MixedScript mix = Mixer.Mix(check.Script, speech, folder);
        await File.WriteAllBytesAsync(audioPath, mix.Audio);
        output.WriteLine($"Saved {audioPath}");
        return 0;
    }


    // CHECK AUDIO PATH
    // Finds problems with the output file before any speech is paid for. Throws if "audioPath"
    // is the script itself, at "scriptPath", if its folder doesn't exist, or if the file does
    // and "force" is false.
    //
    static void CheckAudioPath(string scriptPath, string audioPath, bool force) {
        string fullPath = Path.GetFullPath(audioPath);
        if(fullPath.Equals(Path.GetFullPath(scriptPath), StringComparison.OrdinalIgnoreCase)) {
            throw new IOException("The output file can't be the script itself.");
        }
        if(!Directory.Exists(Path.GetDirectoryName(fullPath))) {
            throw new IOException($"The folder for {audioPath} doesn't exist.");
        }
        if(File.Exists(fullPath) && !force) {
            throw new IOException($"{audioPath} already exists. Use --force to replace it, or " +
                                  "-o to choose another name.");
        }
    }


    // WRITE PROBLEMS
    // Writes each problem in "check" to "error", after "scriptPath", the file it is in.
    //
    static void WriteProblems(CheckResult check, string scriptPath, TextWriter error) {
        foreach(Problem problem in check.Problems) error.WriteLine($"{scriptPath}: {problem}");
    }
}
