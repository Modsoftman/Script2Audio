// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Packs the recordings of Foley Experimental, the FLACs in the folder "foleyx", which Git ignores,
// into api/foley/experimental.bin. Those of a hit are numbered from the softest to the hardest, as
// in name-01.flac. It also packs levels.txt, voices.txt and categories.txt, if they are there. The
// key is the one in the user's own file. Run it from the top folder:
//
//   dotnet run installer/pack-foley.cs

#:project ../api/Script2Audio.Api.csproj
#:property PublishAot=false
#:property ImplicitUsings=disable
#:property Nullable=disable

using System;
using System.IO;
using System.IO.Compression;

string key = FoleyExperimental.ReadKey(FoleyExperimental.DefaultFolder);
if(key is null) {
    Console.Error.WriteLine($"There is no key in {FoleyExperimental.KeyFile}.");
    return 1;
}
string[] files = Directory.GetFiles("foleyx", "*.flac");
if(files.Length == 0) {
    Console.Error.WriteLine("There are no recordings in foleyx.");
    return 1;
}
using var bytes = new MemoryStream();
using(var zip = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true)) {
    // FLACs don't get any smaller.
    foreach(string file in files) {
        zip.CreateEntryFromFile(file, Path.GetFileName(file), CompressionLevel.NoCompression);
    }
    foreach(string name in new[] { FoleyExperimental.LevelsFile, FoleyExperimental.VoicesFile,
                                   FoleyExperimental.CategoriesFile }) {
        string list = Path.Combine("foleyx", name);
        if(File.Exists(list)) zip.CreateEntryFromFile(list, name);
    }
}
File.WriteAllBytes(Path.Combine("api", "foley", "experimental.bin"),
                   FoleyExperimental.Encrypt(bytes.ToArray(), key));
Console.WriteLine($"Packed {files.Length} recordings.");
return 0;
