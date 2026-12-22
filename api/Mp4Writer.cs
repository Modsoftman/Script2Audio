// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Writes the file around audio that has been encoded as AAC: an MP4, as ISO/IEC 14496-12 and -14
// describe it. Its chapters and tags are as Apple has them, and as other players have learned to
// read them. It knows nothing about the encoder, so another could be used on another system.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;


// MP4 WRITER
// Makes one M4B. Such a file is made of boxes, each with its size, its name and what is in it,
// which can be more boxes. The index, "moov", comes before the audio, so that a player can start
// before it has all of the file. How big it is only depends on what is known at the start, so
// WriteStart leaves room for it, and Finish fills it in.
//
sealed class Mp4Writer {
    // How many samples of each channel a frame of AAC has.
    public const int FrameLength = 1024;

    // How many frames go together, which is about a second. The index says where each lot is.
    const int ChunkLength = 48;

    // The list of chapters that Nero has counts them with one byte, and so the length of a title.
    const int MostInNero = 255;

    // The numbers of the tracks.
    const int AudioTrack = 1, ChapterTrack = 2;

    // "It isn't said", in the five bits for each letter that a track has for its language.
    const ushort NoLanguage = 0x55C4;

    readonly Stream output;
    readonly long start;
    readonly int channels, kilobits;
    readonly uint length;
    readonly IReadOnlyList<MixChapter> chapters;
    readonly FileTags tags;

    // How many bytes each frame has, as far as they have been written, and the chapters' texts.
    readonly uint[] sizes;
    readonly List<byte[]> titles;
    int written;


    // CONSTRUCTOR
    // Is for a file in "output" from where that is now, with "channels" channels, "length" samples
    // of each, about "kilobits" kilobits a second, "chapters" and "tags", which may be null. Throws
    // if it would be too long.
    //
    public Mp4Writer(Stream output, int channels, long length, int kilobits,
                     IReadOnlyList<MixChapter> chapters, FileTags tags) {
        // The times are in samples, with 32 bits. It is far below 4 GB by then.
        if(length + 2 * FrameLength > uint.MaxValue) {
            throw new InvalidDataException("The audio is too long for an M4B file, which can't " +
                                           "be longer than 24 hours. Choose another format.");
        }
        this.output = output;
        this.channels = channels;
        this.length = (uint)length;
        this.kilobits = kilobits;
        this.chapters = chapters;
        this.tags = tags;
        // One more, for the silence at the start.
        sizes = new uint[1 + (length + FrameLength - 1) / FrameLength];
        titles = chapters.Select(chapter => MakeTitle(chapter.Title)).ToList();
        start = output.Position;
    }


    // WRITE START
    // Writes all that comes before the first frame. Throws if it can't be written.
    //
    public void WriteStart() {
        output.Write(MakeIndex());
        foreach(byte[] title in titles) output.Write(title);
    }


    // WRITE FRAME
    // Adds the next frame, which is "bytes". Throws if there are more than there should be.
    //
    public void WriteFrame(ReadOnlySpan<byte> bytes) {
        if(written == sizes.Length) throw new InvalidDataException("The audio is too long.");
        sizes[written++] = (uint)bytes.Length;
        output.Write(bytes);
    }


    // FINISH
    // Fills in the index, now that it is known where everything is. Throws if there are fewer
    // frames than there should be.
    //
    public void Finish() {
        if(written != sizes.Length) {
            throw new InvalidDataException("The encoder didn't encode all of the audio.");
        }
        long end = output.Position;
        output.Position = start;
        output.Write(MakeIndex());
        output.Position = end;
    }


    // MAKE INDEX
    // Returns the start of the file, up to the chapters' titles and the frames, for the sizes that
    // are known so far.
    //
    byte[] MakeIndex() {
        byte[] type = Box("ftyp", Text("M4B "), U32(0), Text("M4B "), Text("M4A "), Text("mp42"),
                          Text("isom"));
        // How long this is doesn't depend on where the audio starts.
        int before = type.Length + MakeMovie(0).Length + 8;
        uint content = (uint)(titles.Sum(title => title.Length) + sizes.Sum(size => (long)size));
        return [.. type, .. MakeMovie((uint)before), .. U32(8 + content), .. Text("mdat")];
    }


    // MAKE MOVIE
    // Returns the index itself. "first" is where the first of the content is, from the start of the
    // file.
    //
    byte[] MakeMovie(uint first) {
        bool hasChapters = chapters.Count > 0;
        byte[] header = FullBox("mvhd", 0, U32(0), U32(0), U32(MixLayout.Rate), U32(length),
                                U32(0x10000), U16(0x100), new byte[10], Matrix, new byte[24],
                                U32(hasChapters ? 3u : 2u));
        var user = new List<byte>();
        if(tags is not null) user.AddRange(MakeTags());
        if(chapters.Count is > 0 and <= MostInNero) user.AddRange(MakeNeroChapters());
        return Box("moov", header,
                   MakeAudioTrack(first + (uint)titles.Sum(title => title.Length)),
                   hasChapters ? MakeChapterTrack(first) : [],
                   user.Count > 0 ? Box("udta", user.ToArray()) : []);
    }


    // MAKE AUDIO TRACK
    // Returns the track of the audio, whose first frame is at "first".
    //
    byte[] MakeAudioTrack(uint first) {
        // The kind of AAC, "low complexity", then the number for 48 kHz, and the channels.
        byte[] config = U16((ushort)(2 << 11 | 3 << 7 | channels << 3));
        uint bits = (uint)kilobits * 1000;
        byte[] decoder = Descriptor(4, [0x40, 0x15], new byte[3], U32(bits), U32(bits),
                                    Descriptor(5, config));
        byte[] stream = FullBox("esds", 0, Descriptor(3, U16(0), [0], decoder,
                                                      Descriptor(6, [2])));
        byte[] entry = Box("mp4a", new byte[6], U16(1), new byte[8], U16((ushort)channels), U16(16),
                           new byte[4], U32((uint)MixLayout.Rate << 16), stream);

        int chunks = (sizes.Length + ChunkLength - 1) / ChunkLength;
        int inLast = sizes.Length - (chunks - 1) * ChunkLength;
        var places = new uint[chunks];
        uint place = first;
        for(int i = 0; i < sizes.Length; i++) {
            if(i % ChunkLength == 0) places[i / ChunkLength] = place;
            place += sizes[i];
        }
        // A run of chunks with the same number of frames has one entry.
        List<(uint, uint)> runs = [(1, (uint)(chunks > 1 ? ChunkLength : inLast))];
        if(chunks > 1 && inLast < ChunkLength) runs.Add(((uint)chunks, (uint)inLast));

        // Only what comes after the silence is played, up to the end of the last chapter.
        byte[] edits = Box("edts", FullBox("elst", 0, U32(1), U32(length), U32(FrameLength),
                                           U32(0x10000)));
        byte[] links = chapters.Count == 0 ? []
            : Box("tref", Box("chap", U32(ChapterTrack)));
        return Box("trak", MakeTrackHeader(AudioTrack, isShown: true), edits, links,
                   MakeMedia("soun", (uint)sizes.Length * FrameLength,
                             FullBox("smhd", 0, new byte[4]), entry,
                             [((uint)sizes.Length, FrameLength)], runs, sizes, places));
    }


    // MAKE CHAPTER TRACK
    // Returns the track of the chapters, which Apple's players read: each is a text, from "first"
    // on, that is shown for as long as the chapter lasts.
    //
    byte[] MakeChapterTrack(uint first) {
        // How the text would look, if anything showed it: plain, with no box or colour of its own.
        byte[] entry = Box("text", new byte[6], U16(1), U32(0), U32(1), new byte[6], new byte[8],
                           new byte[8], new byte[4], new byte[3], new byte[6], [0]);
        // What QuickTime wants for any track that is neither a picture nor a sound.
        byte[] header = Box("gmhd",
            FullBox("gmin", 0, U16(0x40), U16(0x8000), U16(0x8000), U16(0x8000), new byte[4]),
            Box("text", Matrix));
        return Box("trak", MakeTrackHeader(ChapterTrack, isShown: false),
                   MakeMedia("text", length, header, entry,
                             chapters.Select(c => (1u, (uint)(c.End - c.Start))).ToList(),
                             [(1, (uint)chapters.Count)],
                             titles.Select(title => (uint)title.Length).ToArray(), [first]));
    }


    // MAKE TRACK HEADER
    // Returns the header of track "number", which is heard or seen if "isShown".
    //
    byte[] MakeTrackHeader(uint number, bool isShown) {
        return FullBox("tkhd", isShown ? 7u : 2u, U32(0), U32(0), U32(number), U32(0), U32(length),
                       new byte[12], U16((ushort)(isShown ? 0x100 : 0)), U16(0), Matrix,
                       new byte[8]);
    }


    // MAKE MEDIA
    // Returns what is in a track of the kind "handler", which lasts "duration" samples. "header" is
    // the one for its kind, and "entry" says how it is encoded. "times" has how many pieces in a
    // row last for how long, "runs" from which chunk on there are how many pieces in each, "sizes"
    // the bytes of each piece, and "places" where each chunk is in the file.
    //
    static byte[] MakeMedia(string                      handler,
                            uint                        duration,
                            byte[]                      header,
                            byte[]                      entry,
                            IReadOnlyList<(uint, uint)> times,
                            IReadOnlyList<(uint, uint)> runs,
                            uint[]                      sizes,
                            uint[]                      places) {
        byte[] table = Box("stbl",
            FullBox("stsd", 0, U32(1), entry),
            FullBox("stts", 0, U32((uint)times.Count),
                    U32s(times.SelectMany(time => new[] { time.Item1, time.Item2 }))),
            // The last number is which entry above says how it is encoded.
            FullBox("stsc", 0, U32((uint)runs.Count),
                    U32s(runs.SelectMany(run => new[] { run.Item1, run.Item2, 1u }))),
            FullBox("stsz", 0, U32(0), U32((uint)sizes.Length), U32s(sizes)),
            FullBox("stco", 0, U32((uint)places.Length), U32s(places)));
        // The flag says that the content is in this file.
        byte[] source = Box("dinf", FullBox("dref", 0, U32(1), FullBox("url ", 1)));
        return Box("mdia",
                   FullBox("mdhd", 0, U32(0), U32(0), U32(MixLayout.Rate), U32(duration),
                           U16(NoLanguage), U16(0)),
                   FullBox("hdlr", 0, U32(0), Text(handler), new byte[13]),
                   Box("minf", header, source, table));
    }


    // MAKE TITLE
    // Returns "title" as it is in the track of the chapters: its length, its text, and a box that
    // says that it is in UTF-8.
    //
    static byte[] MakeTitle(string title) {
        byte[] text = Shorten(title, ushort.MaxValue);
        return [.. U16((ushort)text.Length), .. text, .. Box("encd", U32(0x100))];
    }


    // MAKE NERO CHAPTERS
    // Returns the other list of chapters, which was Nero's, and which some players read instead.
    // Its times are in ten millionths of a second.
    //
    byte[] MakeNeroChapters() {
        var list = new List<byte>();
        foreach(MixChapter chapter in chapters) {
            byte[] text = Shorten(chapter.Title, byte.MaxValue);
            ulong time = (ulong)(chapter.Start * 10_000_000m / MixLayout.Rate);
            list.AddRange([.. U32((uint)(time >> 32)), .. U32((uint)time), (byte)text.Length,
                           .. text]);
        }
        return Box("chpl", U32(0x1000000), U32(0), [(byte)chapters.Count], list.ToArray());
    }


    // SHORTEN
    // Returns as much of "text" in UTF-8 as fits in "most" bytes, without cutting a letter in two.
    //
    static byte[] Shorten(string text, int most) {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        if(bytes.Length <= most) return bytes;
        // Any byte after the first of a letter starts with the bits 10.
        while((bytes[most] & 0xC0) == 0x80) most--;
        return bytes[..most];
    }


    // MAKE TAGS
    // Returns the box with the tags, in the form that iTunes made up.
    //
    byte[] MakeTags() {
        var list = new List<byte>();
        void Add(string name, uint type, byte[] value) {
            list.AddRange(Box(name, Box("data", U32(type), U32(0), value)));
        }
        void AddText(string name, string text) {
            if(!string.IsNullOrEmpty(text)) Add(name, 1, Encoding.UTF8.GetBytes(text));
        }
        BookMetadata metadata = tags.Metadata;
        AddText("©nam", tags.Title);
        AddText("©alb", tags.Album);
        AddText("©ART", metadata.Author);
        AddText("aART", metadata.Author);
        // Audiobook players take the composer to be the narrator, but some look for the other.
        AddText("©wrt", metadata.Narrator);
        AddText("©nrt", metadata.Narrator);
        AddText("©day", metadata.Year);
        AddText("©gen", metadata.Genre);
        // Some players show the comment, and others one of the descriptions.
        AddText("©cmt", metadata.Description);
        AddText("desc", metadata.Description);
        AddText("ldes", metadata.Description);
        AddText("cprt", metadata.Copyright);
        AddText("©pub", metadata.Publisher);
        Add("stik", 21, [2]); // an audiobook, and not music
        if(tags.Cover is not null) {
            Add("covr", tags.CoverType == "image/png" ? 14u : 13u, tags.Cover);
        }
        return FullBox("meta", 0,
                       FullBox("hdlr", 0, U32(0), Text("mdir"), Text("appl"), new byte[9]),
                       Box("ilst", list.ToArray()));
    }


    // BOX
    // Returns a box called "name" with "parts" in it, one after another.
    //
    static byte[] Box(string name, params byte[][] parts) {
        int size = 8 + parts.Sum(part => part.Length);
        var box = new byte[size];
        BinaryPrimitives.WriteUInt32BigEndian(box, (uint)size);
        Text(name).CopyTo(box, 4);
        int place = 8;
        foreach(byte[] part in parts) {
            part.CopyTo(box, place);
            place += part.Length;
        }
        return box;
    }


    // FULL BOX
    // Returns a box that starts with a version, which is 0, and "flags", as many do.
    //
    static byte[] FullBox(string name, uint flags, params byte[][] parts) {
        return Box(name, [U32(flags), .. parts]);
    }


    // DESCRIPTOR
    // Returns a part of the description of a stream, of the kind numbered "type". All of them are
    // short, so their length fits in one byte.
    //
    static byte[] Descriptor(byte type, params byte[][] parts) {
        byte[] content = parts.SelectMany(part => part).ToArray();
        return [type, (byte)content.Length, .. content];
    }

    // The matrix that leaves a picture as it is, which even a sound has to have.
    static byte[] Matrix => U32s([0x10000, 0, 0, 0, 0x10000, 0, 0, 0, 0x40000000]);

    // Names are in ISO-8859-1, as some start with a ©.
    static byte[] Text(string text) => Encoding.Latin1.GetBytes(text);

    static byte[] U16(ushort value) => [(byte)(value >> 8), (byte)value];

    static byte[] U32(uint value) => U32s([value]);

    static byte[] U32s(IEnumerable<uint> values) {
        uint[] all = values.ToArray();
        var bytes = new byte[all.Length * sizeof(uint)];
        for(int i = 0; i < all.Length; i++) {
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(i * sizeof(uint)), all[i]);
        }
        return bytes;
    }
}
