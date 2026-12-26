// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Foley Experimental: more hits for foley, which aren't finished. Their recordings are in
// foley/experimental.bin, an encrypted zip that installer/pack-foley.cs makes, and are only there
// for whoever has its key in a file in the app's own folder.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;


// FOLEY EXPERIMENTAL
// Opens the pack and adds what is in it to SynthRecipe.Foley. The names of the hits are only in the
// pack, as those of its files: the one of "name-01.flac" is "name". "name-room-01.flac" is no hit,
// but the noise of the room that goes on under it.
//
public static class FoleyExperimental {
    public const string KeyFile = "foleyx.txt";

    const string Pack = "foley/experimental.bin";
    const int SaltSize = 16, NonceSize = 12, TagSize = 16, KeySize = 32, Rounds = 100_000;

    static readonly Dictionary<string, List<byte[]>> recordings = [];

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
            string name = entry.Name[..entry.Name.LastIndexOf('-')];
            using Stream file = entry.Open();
            var recording = new byte[entry.Length];
            file.ReadExactly(recording);
            if(!recordings.TryGetValue(name, out List<byte[]> own)) recordings[name] = own = [];
            own.Add(recording);
        }
        foreach(string name in recordings.Keys) {
            if(!name.Contains('-')) SynthRecipe.AddFoley(name);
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
