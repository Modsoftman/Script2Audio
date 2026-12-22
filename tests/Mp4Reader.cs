// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Reads M4Bs, as ISO/IEC 14496-12 and Apple's descriptions of its chapters and tags have them, and
// not as Mp4Writer writes them. Windows decodes the audio.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Xunit;

sealed class Mp4Reader {
    readonly byte[] file;

    Mp4Reader(byte[] file) {
        this.file = file;
    }

    uint Number(int place) => BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(place));

    // Returns the boxes from "start" to "end", which they have to fill exactly.
    List<(string Name, int Start, int End)> Boxes(int start, int end) {
        var boxes = new List<(string, int, int)>();
        while(start < end) {
            int size = (int)Number(start);
            Assert.InRange(size, 8, end - start);
            boxes.Add((Encoding.Latin1.GetString(file, start + 4, 4), start + 8, start + size));
            start += size;
        }
        Assert.Equal(end, start);
        return boxes;
    }

    // Returns where the box is that "path" leads to from "from", or null if it isn't there.
    (int Start, int End)? Find((int Start, int End) from, string path) {
        foreach(string name in path.Split('/')) {
            var found = Boxes(from.Start, from.End).Where(box => box.Name == name).ToList();
            if(found.Count == 0) return null;
            Assert.Single(found);
            from = (found[0].Start, found[0].End);
        }
        return from;
    }

    (int Start, int End) Movie => Find((0, file.Length), "moov").Value;

    // Returns the tracks, by their numbers.
    Dictionary<uint, (int Start, int End)> Tracks() {
        return Boxes(Movie.Start, Movie.End).Where(box => box.Name == "trak")
            .Select(box => (box.Start, box.End))
            .ToDictionary(track => Number(Find(track, "tkhd").Value.Start + 12));
    }

    // Returns the numbers in the table called "name" of "track", from "skip" bytes into it.
    uint[] Table((int Start, int End) track, string name, int skip = 4) {
        (int start, int end) = Find(track, "mdia/minf/stbl/" + name).Value;
        start += skip;
        int count = (int)Number(start);
        int each = (end - start - 4) / 4 / count;
        Assert.Equal(end, start + 4 + count * each * 4);
        return Enumerable.Range(0, count * each).Select(i => Number(start + 4 + i * 4)).ToArray();
    }

    // Returns the pieces of "track": the frames of the audio, or the texts of the chapters.
    List<byte[]> Pieces((int Start, int End) track) {
        uint[] sizes = Table(track, "stsz", 8), places = Table(track, "stco"),
               runs = Table(track, "stsc");
        (int start, int end) = Boxes(0, file.Length).Where(box => box.Name == "mdat")
                                                    .Select(box => (box.Start, box.End)).Single();
        var pieces = new List<byte[]>();
        for(int chunk = 1; chunk <= places.Length; chunk++) {
            int run = runs.Length - 3;
            while(runs[run] > chunk) run -= 3;
            int place = (int)places[chunk - 1];
            for(int i = 0; i < runs[run + 1]; i++) {
                int size = (int)sizes[pieces.Count];
                Assert.True(place >= start && place + size <= end);
                pieces.Add(file[place..(place + size)]);
                place += size;
            }
        }
        Assert.Equal(sizes.Length, pieces.Count);
        return pieces;
    }

    // Returns all of the samples in "file" that a player plays, from -1 to 1 or further, with those
    // of each moment together, and how many channels it has.
    public static (float[] Samples, int Channels) Read(byte[] file) {
        var reader = new Mp4Reader(file);
        // The index comes first, so that it can be played while it is downloaded.
        Assert.Equal(["ftyp", "moov", "mdat"],
                     reader.Boxes(0, file.Length).Select(box => box.Name));
        (int, int) track = reader.Tracks()[1];
        (int entry, int end) = reader.Find(track, "mdia/minf/stbl/stsd").Value;
        entry += 8; // its version and how many there are
        Assert.Equal("mp4a", Encoding.ASCII.GetString(file, entry + 4, 4));
        int channels = file[entry + 25];
        // What the decoder has to know is after a 5 and its length.
        int config = Array.LastIndexOf(file, (byte)5, end - 1, 9);
        Assert.Equal(2, file[config + 1]);

        // Windows wants that after 12 bytes, which are 0 for AAC without any wrapping.
        byte[] extra = [.. new byte[12], .. file[(config + 2)..(config + 4)]];
        using var decoder = new MediaTransform(
            MediaTransform.AacDecoder,
            new MediaFormat(MediaTransform.Aac, channels, 16000, extra),
            new MediaFormat(MediaTransform.Float, channels, 48000 * channels * sizeof(float)));
        var decoded = new List<byte[]>();
        List<byte[]> frames = reader.Pieces(track);
        foreach(byte[] frame in frames) decoded.AddRange(decoder.Add(frame, 1024));
        decoded.AddRange(decoder.Finish());
        float[] samples = MemoryMarshal.Cast<byte, float>(
            decoded.SelectMany(piece => piece).ToArray()).ToArray();
        Assert.Equal([(uint)frames.Count, 1024], reader.Table(track, "stts"));

        // The edit says which part of it to play.
        int edit = reader.Find(track, "edts/elst").Value.Start;
        Assert.Equal(1u, reader.Number(edit + 4));
        int length = (int)reader.Number(edit + 8), skipped = (int)reader.Number(edit + 12);
        return (samples[(skipped * channels)..((skipped + length) * channels)], channels);
    }

    // Returns the chapters in the track that the audio's refers to, with where each starts in
    // samples, or none if there is no such track.
    public static List<(long Start, string Title)> ReadChapters(byte[] file) {
        var reader = new Mp4Reader(file);
        var tracks = reader.Tracks();
        var chapters = new List<(long, string)>();
        if(reader.Find(tracks[1], "tref/chap") is not (int link, _)) {
            Assert.Single(tracks);
            return chapters;
        }
        (int, int) track = tracks[reader.Number(link)];
        uint[] times = reader.Table(track, "stts");
        long start = 0;
        foreach((byte[] piece, int i) in reader.Pieces(track).Select((piece, i) => (piece, i))) {
            int length = BinaryPrimitives.ReadUInt16BigEndian(piece);
            chapters.Add((start, Encoding.UTF8.GetString(piece, 2, length)));
            Assert.Equal("encd"u8, piece.AsSpan(2 + length + 4, 4));
            Assert.Equal(1u, times[2 * i]);
            start += times[2 * i + 1];
        }
        int header = reader.Find(track, "mdia/mdhd").Value.Start;
        Assert.Equal((48000u, (uint)start),
                     (reader.Number(header + 12), reader.Number(header + 16)));
        return chapters;
    }

    // Returns the chapters in the list that Nero's players read, with where each starts in ten
    // millionths of a second, or null if there is no list.
    public static List<(long Start, string Title)> ReadNeroChapters(byte[] file) {
        var reader = new Mp4Reader(file);
        if(reader.Find(reader.Movie, "udta/chpl") is not (int place, int end)) return null;
        var chapters = new List<(long, string)>();
        int count = file[place + 8];
        place += 9;
        for(int i = 0; i < count; i++) {
            long start = BinaryPrimitives.ReadInt64BigEndian(file.AsSpan(place));
            int length = file[place + 8];
            chapters.Add((start, Encoding.UTF8.GetString(file, place + 9, length)));
            place += 9 + length;
        }
        Assert.Equal(end, place);
        return chapters;
    }

    // Returns the tags by name, each with its type and its value.
    public static Dictionary<string, (uint Type, byte[] Value)> ReadTags(byte[] file) {
        var reader = new Mp4Reader(file);
        (int start, int end) = reader.Find(reader.Movie, "udta/meta").Value;
        (int, int) list = reader.Find((start + 4, end), "ilst").Value;
        return reader.Boxes(list.Item1, list.Item2).ToDictionary(box => box.Name, box => {
            (int from, int to) = reader.Find((box.Start, box.End), "data").Value;
            return (reader.Number(from), file[(from + 8)..to]);
        });
    }
}
