// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Foley Experimental: more hits for foley, which aren't finished. Their recordings are in
// foley/experimental.bin, an encrypted zip that installer/pack-foley.cs makes, and are only there
// for whoever has its key in a file in the app's own folder.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;


// FOLEY EXPERIMENTAL
// Opens the pack and adds what is in it to SynthRecipe.Foley. The names of the hits are only in the
// pack, as those of its files: the one of "name-01.flac" is "name". "name-room-01.flac" is no hit,
// but the noise of the room that goes on under it. LevelsFile, if it is there, has a line for each
// hit with its name, what FindSqueezed returns for it, the two numbers that FindLevel does,
// and 1 if IsRounded is true for it.
// VoicesFile has one for each hit with a voice, with what FindVoice returns for it.
// CategoriesFile has one for each of Categories: its name, a colon and the names of its hits.
//
public static class FoleyExperimental {
    public const string KeyFile = "foleyx.txt", LevelsFile = "levels.txt",
                        VoicesFile = "voices.txt", CategoriesFile = "categories.txt";

    const string Pack = "foley/experimental.bin";
    const int SaltSize = 16, NonceSize = 12, TagSize = 16, KeySize = 32, Rounds = 100_000;

    static readonly Dictionary<string, List<byte[]>> recordings = [];
    static readonly Dictionary<string, double[]> levels = [];
    static readonly Dictionary<string, (double Least, double Most)> voices = [];

    static readonly List<FoleyCategory> categories = [];

    // In the order of the file. They can leave out some of the hits.
    internal static IReadOnlyList<FoleyCategory> Categories => categories;

    // Where the key is, along with what else the app keeps for the user.
    public static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "script2audio");


    // UNLOCK
    // Adds the hits to foley if the file with the key is in "folder". Without it, or if the key is
    // wrong, nothing happens. This has to come before anything else uses foley.
    //
    public static void Unlock(string folder) {
        if(ReadKey(folder) is not string key) return;
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(Pack);
        var pack = new byte[stream.Length];
        stream.ReadExactly(pack);
        if(Decrypt(pack, key) is not byte[] bytes) return;

        using var zip = new ZipArchive(new MemoryStream(bytes));
        foreach(ZipArchiveEntry entry in zip.Entries.OrderBy(e => e.Name, StringComparer.Ordinal)) {
            using Stream file = entry.Open();
            if(entry.Name == LevelsFile) {
                foreach((string hit, double[] numbers) in ReadLines(file)) {
                    levels[hit] = numbers;
                }
                continue;
            }
            if(entry.Name == VoicesFile) {
                foreach((string hit, double[] numbers) in ReadLines(file)) {
                    voices[hit] = (numbers[0], numbers[1]);
                }
                continue;
            }
            if(entry.Name == CategoriesFile) {
                categories.AddRange(ReadCategories(file));
                continue;
            }
            string name = entry.Name[..entry.Name.LastIndexOf('-')];
            var recording = new byte[entry.Length];
            file.ReadExactly(recording);
            if(!recordings.TryGetValue(name, out List<byte[]> own)) recordings[name] = own = [];
            own.Add(recording);
        }
        foreach(string name in recordings.Keys) {
            if(!name.Contains('-')) SynthRecipe.AddFoley(name);
        }
    }


    // Returns the name of the hit that each line is about, and the numbers after it.
    static IEnumerable<(string Hit, double[] Numbers)> ReadLines(Stream file) {
        using var reader = new StreamReader(file);
        while(reader.ReadLine() is string line) {
            string[] words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if(words.Length == 0) continue;
            yield return (words[0], Array.ConvertAll(
                words[1..], word => double.Parse(word, CultureInfo.InvariantCulture)));
        }
    }

    static IEnumerable<FoleyCategory> ReadCategories(Stream file) {
        using var reader = new StreamReader(file);
        while(reader.ReadLine() is string line) {
            if(line.Split(':') is not [string name, string hits]) continue;
            yield return new FoleyCategory(
                name.Trim(), hits.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }
    }


    // READ KEY
    // Returns null if there is no key that can be read.
    //
    public static string ReadKey(string folder) {
        try {
            string key = File.ReadAllText(Path.Combine(folder, KeyFile)).Trim();
            return key == "" ? null : key;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return null;
        }
    }


    // FIND
    // Returns the recordings of a hit, from the softest to the hardest, or null if it isn't one of
    // these.
    //
    internal static IEnumerable<byte[]> Find(string name) => recordings.GetValueOrDefault(name);


    // FIND SQUEEZED
    // Returns for how many seconds from the start of a hit its peaks are pushed down, or 0 if they
    // aren't.
    //
    internal static double FindSqueezed(string name) {
        return levels.TryGetValue(name, out double[] numbers) ? numbers[0] : 0;
    }


    // FIND LEVEL
    // Returns the same as for a hit that is built in.
    //
    internal static (double Level, double Range) FindLevel(string name) {
        return levels.TryGetValue(name, out double[] numbers) && numbers.Length >= 3
            ? (numbers[1], numbers[2]) : (0, Synthesizer.FoleyRange);
    }


    // IS ROUNDED
    // Returns the same as for a hit that is built in.
    //
    internal static bool IsRounded(string name) {
        return levels.TryGetValue(name, out double[] numbers) && numbers is [_, _, _, 1];
    }


    // FIND VOICE
    // Returns the fewest and the most semitones higher that the voice in a hit can be, or null if
    // it has none.
    //
    internal static (double Least, double Most)? FindVoice(string name) {
        return voices.TryGetValue(name, out (double, double) limits) ? limits : null;
    }


    // ENCRYPT
    // Returns a pack that only the key opens. What it needs to be opened comes first: the salt, the
    // nonce and the tag.
    //
    public static byte[] Encrypt(byte[] bytes, string key) {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
        byte[] nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var tag = new byte[TagSize];
        var hidden = new byte[bytes.Length];
        using var aes = new AesGcm(MakeKey(key, salt), TagSize);
        aes.Encrypt(nonce, bytes, hidden, tag);
        return [..salt, ..nonce, ..tag, ..hidden];
    }


    // DECRYPT
    // Returns what is in the pack, or null if the key isn't its key or it is damaged.
    //
    public static byte[] Decrypt(byte[] pack, string key) {
        const int start = SaltSize + NonceSize + TagSize;
        if(pack.Length < start) return null;
        ReadOnlySpan<byte> all = pack;
        var bytes = new byte[pack.Length - start];
        using var aes = new AesGcm(MakeKey(key, pack[..SaltSize]), TagSize);
        try {
            aes.Decrypt(all.Slice(SaltSize, NonceSize), all[start..],
                        all.Slice(SaltSize + NonceSize, TagSize), bytes);
            return bytes;
        } catch(AuthenticationTagMismatchException) {
            return null;
        }
    }

    static byte[] MakeKey(string key, byte[] salt) {
        return Rfc2898DeriveBytes.Pbkdf2(key, salt, Rounds, HashAlgorithmName.SHA256, KeySize);
    }
}
