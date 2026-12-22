// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The tags of an exported file: its title, the script's metadata and its cover, as an MP3 has them
// in its ID3 tag, as "ID3 tag version 2.3.0" describes, and an Ogg Vorbis file or a FLAC in its
// comments, as "Ogg Vorbis I format specification: comment field and header specification" and the
// usual names for them describe. A FLAC has its cover in a block of its own, as RFC 9639 describes,
// and an Ogg Vorbis file in a comment, as that block encoded in base64.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;


// FILE TAGS
// What one file is tagged with. Title is its own, which is the chapter's for a file of a chapter,
// and Album is the script's. Track is the number of the file among TrackCount, counting from 1, or
// 0 if it isn't one of several. Cover is the bytes of the picture, or null.
//
public record FileTags(string Title, string Album, BookMetadata Metadata) {
    // "The front cover", among the kinds of picture that ID3 and FLAC have.
    const byte FrontCover = 3;

    public int Track { get; init; }
    public int TrackCount { get; init; }
    public byte[] Cover { get; init; }
    public string CoverType { get; init; }

    // What the name of the cover's file ends in.
    public string CoverExtension => CoverType == "image/png" ? ".png" : ".jpg";


    // CREATE
    // Returns the tags of a whole script called "title", with "metadata". The path of the cover is
    // relative to "folder". Throws if the cover can't be read or used.
    //
    public static FileTags Create(string title, BookMetadata metadata, string folder) {
        metadata ??= BookMetadata.None;
        var tags = new FileTags(title, title, metadata);
        if(metadata.Cover is null) return tags;
        (byte[] bytes, string type) =
            BookMetadata.ReadCover(Path.Combine(folder ?? "", metadata.Cover));
        return tags with { Cover = bytes, CoverType = type };
    }


    // FOR TRACK
    // Returns these tags for file number "track" of "count", counting from 1, which is called
    // "title".
    //
    public FileTags ForTrack(string title, int track, int count) {
        return this with { Title = title, Track = track, TrackCount = count };
    }


    // MAKE ID3 FRAMES
    // Returns the frames of an ID3 tag, version 2.3, for these tags. ChapterMarks puts them in the
    // tag, along with those of the chapters.
    //
    internal byte[] MakeId3Frames() {
        var frames = new List<byte>();
        void Add(string name, string text) {
            if(!string.IsNullOrEmpty(text)) frames.AddRange(ChapterMarks.TextFrame(name, text));
        }
        Add("TIT2", Title);
        Add("TALB", Album);
        Add("TPE1", Metadata.Author);
        Add("TPE2", Metadata.Author);
        // Audiobook players take the composer to be the narrator, but some look for this instead.
        Add("TCOM", Metadata.Narrator);
        if(Metadata.Narrator is not null) {
            frames.AddRange(ChapterMarks.Frame("TXXX", [
                1, .. Utf16("NARRATOR"), 0, 0, .. Utf16(Metadata.Narrator),
            ]));
        }
        // Version 2.3 has the year and the day and month apart.
        if(Metadata.Year is string year) {
            Add("TYER", year[..4]);
            if(year.Length > 4) Add("TDAT", year[8..10] + year[5..7]);
        }
        Add("TCON", Metadata.Genre);
        if(Metadata.Description is not null) {
            // It is in English, and has no short description of its own.
            frames.AddRange(ChapterMarks.Frame("COMM", [
                1, .. "eng"u8, .. Utf16(""), 0, 0, .. Utf16(Metadata.Description),
            ]));
        }
        Add("TCOP", Metadata.Copyright);
        Add("TPUB", Metadata.Publisher);
        if(Track > 0) Add("TRCK", $"{Track}/{TrackCount}");
        if(Cover is not null) {
            // The description is empty, in ISO-8859-1, which the 0 at the start says.
            frames.AddRange(ChapterMarks.Frame("APIC", [
                0, .. Encoding.ASCII.GetBytes(CoverType), 0, FrontCover, 0, .. Cover,
            ]));
        }
        return frames.ToArray();
    }


    // UTF 16
    // Returns "text" in UTF-16, after the mark that says which way round its bytes are.
    //
    internal static byte[] Utf16(string text) => [0xFF, 0xFE, .. Encoding.Unicode.GetBytes(text)];


    // MAKE COMMENTS
    // Returns the comments of an Ogg Vorbis file or a FLAC for these tags, each with a name and a
    // value. The cover is one of them only if "withCover", as a FLAC has a block for it instead.
    //
    internal IReadOnlyList<(string Name, string Value)> MakeComments(bool withCover) {
        var comments = new List<(string, string)>();
        void Add(string name, string value) {
            if(!string.IsNullOrEmpty(value)) comments.Add((name, value));
        }
        Add("TITLE", Title);
        Add("ALBUM", Album);
        Add("ARTIST", Metadata.Author);
        Add("ALBUMARTIST", Metadata.Author);
        Add("PERFORMER", Metadata.Narrator);
        Add("COMPOSER", Metadata.Narrator);
        Add("DATE", Metadata.Year);
        Add("GENRE", Metadata.Genre);
        Add("DESCRIPTION", Metadata.Description);
        Add("COMMENT", Metadata.Description);
        Add("COPYRIGHT", Metadata.Copyright);
        Add("ORGANIZATION", Metadata.Publisher);
        if(Track > 0) {
            Add("TRACKNUMBER", Track.ToString());
            Add("TRACKTOTAL", TrackCount.ToString());
        }
        if(withCover && Cover is not null) {
            Add("METADATA_BLOCK_PICTURE", Convert.ToBase64String(MakeFlacPicture()));
        }
        return comments;
    }


    // MAKE FLAC PICTURE
    // Returns what a FLAC's block for the cover has in it, without its header, or null if there is
    // no cover. Its numbers start with the highest byte.
    //
    internal byte[] MakeFlacPicture() {
        if(Cover is null) return null;
        (int width, int height, int depth) = MeasurePicture(Cover);
        byte[] type = Encoding.ASCII.GetBytes(CoverType);
        return [
            .. Number(FrontCover), .. Number(type.Length), .. type,
            .. Number(0), // the description, which is empty
            .. Number(width), .. Number(height), .. Number(depth),
            .. Number(0), // how many colours, which is only for a picture with a palette
            .. Number(Cover.Length), .. Cover,
        ];

        static byte[] Number(int value) {
            var bytes = new byte[sizeof(int)];
            BinaryPrimitives.WriteInt32BigEndian(bytes, value);
            return bytes;
        }
    }


    // MEASURE PICTURE
    // Returns how wide and high the JPEG or PNG in "bytes" is, in pixels, and how many bits each
    // pixel has. They are 0 if that can't be found, as some programs write them when it isn't
    // known.
    //
    public static (int Width, int Height, int Depth) MeasurePicture(byte[] bytes) {
        ReadOnlySpan<byte> data = bytes;
        if(BookMetadata.MimeTypeOf(bytes) == "image/png") {
            // The first chunk is always the header, with the size, the bits of each channel and
            // which channels there are.
            if(data.Length < 26) return (0, 0, 0);
            int channels = data[25] switch {
                0 => 1, // grey
                2 => 3, // red, green and blue
                3 => 1, // from a palette
                4 => 2, // grey and how opaque it is
                _ => 4, // red, green, blue and how opaque it is
            };
            return (BinaryPrimitives.ReadInt32BigEndian(data[16..]),
                    BinaryPrimitives.ReadInt32BigEndian(data[20..]), data[24] * channels);
        }

        // A JPEG is a series of parts, each with its kind and then its length. The size is in the
        // one that starts the frame, which is any of C0 to CF apart from C4, C8 and CC.
        int place = 2;
        while(place + 9 < data.Length && data[place] == 0xFF) {
            byte kind = data[place + 1];
            int length = BinaryPrimitives.ReadUInt16BigEndian(data[(place + 2)..]);
            if(kind is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC) {
                return (BinaryPrimitives.ReadUInt16BigEndian(data[(place + 7)..]),
                        BinaryPrimitives.ReadUInt16BigEndian(data[(place + 5)..]),
                        data[place + 4] * data[place + 9]);
            }
            place += 2 + length;
        }
        return (0, 0, 0);
    }
}
