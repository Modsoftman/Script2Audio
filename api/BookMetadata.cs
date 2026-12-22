// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The Metadata section of a script: who wrote and narrated it, its cover, and the like. It is
// only for the tags of the files that are exported, so it never changes the audio or what TaskAGI
// is sent.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;


// BOOK METADATA
// The metadata of a script. A field that the script leaves out is null. Cover is the path of the
// picture as the script has it, relative to the script's folder.
//
public record BookMetadata {
    // The fields, in the order that they are suggested and written in tags.
    public static readonly string[] Fields = [
        "Author", "Narrator", "Cover", "Year", "Genre", "Description", "Copyright", "Publisher",
    ];

    // The biggest picture to put in every file.
    public const long MostCoverBytes = 10_000_000;

    // How the files of pictures start.
    static readonly byte[] JpegStart = [0xFF, 0xD8, 0xFF],
                           PngStart  = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public string Author { get; init; }
    public string Narrator { get; init; }
    public string Cover { get; init; }
    public string Year { get; init; }
    public string Genre { get; init; }
    public string Description { get; init; }
    public string Copyright { get; init; }
    public string Publisher { get; init; }

    public static BookMetadata None { get; } = new();


    // FIND FIELD
    // Returns the field called "name", in upper or lower case, as Fields has it, or null if there
    // is none.
    //
    public static string FindField(string name) {
        return Fields.FirstOrDefault(
            field => field.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
    }


    // GET
    // Returns the value of "field", which is one of Fields, or null if it isn't given.
    //
    public string Get(string field) {
        return field switch {
            "Author"      => Author,
            "Narrator"    => Narrator,
            "Cover"       => Cover,
            "Year"        => Year,
            "Genre"       => Genre,
            "Description" => Description,
            "Copyright"   => Copyright,
            _             => Publisher,
        };
    }


    // WITH
    // Returns this metadata with "value" for "field", which is one of Fields.
    //
    public BookMetadata With(string field, string value) {
        return field switch {
            "Author"      => this with { Author = value },
            "Narrator"    => this with { Narrator = value },
            "Cover"       => this with { Cover = value },
            "Year"        => this with { Year = value },
            "Genre"       => this with { Genre = value },
            "Description" => this with { Description = value },
            "Copyright"   => this with { Copyright = value },
            _             => this with { Publisher = value },
        };
    }


    // DESCRIBE MISTAKE
    // Returns what is wrong with "value" for the field called "name", as a sentence that starts in
    // lower case, or null if nothing is. A cover's path is relative to "folder"; if that is null,
    // because the script hasn't been saved, only a full path is checked. Both ScriptParser and
    // ScriptDocumentChecker ask this, so that they agree.
    //
    public static string DescribeMistake(string name, string value, string folder) {
        string field = FindField(name);
        if(field is null) {
            return name.Trim() == ""
                ? "expected 'Field: value', such as 'Author: Jane Doe'."
                : $"'{name.Trim()}' isn't a metadata field. The fields are " +
                  $"{string.Join(", ", Fields[..^1])} and {Fields[^1]}.";
        }
        value = value.Trim();
        if(value == "") return "it is empty.";
        if(field == "Year" && !IsYear(value)) {
            return "it must be a year, such as 2026, or a date, such as 2026-12-21.";
        }
        if(field == "Cover" && (folder is not null || Path.IsPathRooted(value))) {
            try {
                ReadCover(Path.Combine(folder ?? "", value));
            } catch(Exception ex) when(ex is IOException or InvalidDataException or
                                       UnauthorizedAccessException) {
                return $"the picture can't be used. {ex.Message}";
            }
        }
        return null;
    }


    // IS YEAR
    // Returns whether "value" is a year of four digits or a date as year-month-day.
    //
    static bool IsYear(string value) {
        return value.Length == 4 && value.All(char.IsAsciiDigit) ||
               DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                      DateTimeStyles.None, out _);
    }


    // READ COVER
    // Returns the bytes of the picture at "path" and its MIME type. Throws if it can't be read, is
    // too big, or isn't a JPEG or a PNG.
    //
    public static (byte[] Bytes, string MimeType) ReadCover(string path) {
        var info = new FileInfo(path);
        if(!info.Exists) throw new FileNotFoundException($"'{path}' isn't there.");
        if(info.Length > MostCoverBytes) {
            throw new InvalidDataException($"It is bigger than {MostCoverBytes / 1_000_000} MB, " +
                                           "and every file would have it.");
        }
        byte[] bytes = File.ReadAllBytes(path);
        return (bytes, MimeTypeOf(bytes) ?? throw new InvalidDataException(
            "It must be a JPEG or a PNG picture."));
    }


    // MIME TYPE OF
    // Returns the MIME type of the picture in "bytes", going by how it starts, or null if it isn't
    // a JPEG or a PNG.
    //
    internal static string MimeTypeOf(byte[] bytes) {
        ReadOnlySpan<byte> start = bytes;
        if(start.StartsWith(JpegStart)) return "image/jpeg";
        if(start.StartsWith(PngStart)) return "image/png";
        return null;
    }


    // FROM
    // Returns the metadata of "lines", the fields and values of a script's Metadata section,
    // leaving out any that has a mistake, as DescribeMistake finds it with "folder".
    //
    public static BookMetadata From(IEnumerable<(string Field, string Value)> lines,
                                    string folder) {
        BookMetadata metadata = None;
        foreach((string name, string value) in lines) {
            string field = FindField(name);
            if(field is null || metadata.Get(field) is not null ||
               DescribeMistake(name, value, folder) is not null) continue;
            metadata = metadata.With(field, value.Trim());
        }
        return metadata;
    }
}
