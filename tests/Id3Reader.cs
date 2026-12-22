// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Reads the ID3 tag at the start of an MP3, to check what the encoder writes. It is written from
// "ID3 tag version 2.3.0" and not from the encoder, and only knows that version.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Xunit;

static class Id3Reader {
    // Returns the frames of the tag at the start of "file", in order, each with its name and what
    // it has in it, and how many bytes the whole tag has. There are none if it has no tag.
    public static (List<(string Name, byte[] Content)> Frames, int Length) Read(byte[] file) {
        var frames = new List<(string, byte[])>();
        if(!file.AsSpan().StartsWith("ID3"u8)) return (frames, 0);
        Assert.Equal(3, file[3]); // the version
        Assert.Equal(0, file[5]); // no flags, so no unsynchronisation and no extended header
        // The size has seven bits in each byte, and doesn't count the header.
        Assert.All(file[6..10], part => Assert.InRange(part, 0, 127));
        int size = file[6] << 21 | file[7] << 14 | file[8] << 7 | file[9];
        int end = 10 + size;
        for(int place = 10; place + 10 <= end && file[place] != 0;) {
            string name = Encoding.ASCII.GetString(file, place, 4);
            Assert.Matches("^[A-Z0-9]{4}$", name);
            // In this version, unlike the size of the tag, this has all eight bits of each byte.
            int length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(place + 4));
            frames.Add((name, file[(place + 10)..(place + 10 + length)]));
            place += 10 + length;
            Assert.InRange(place, 0, end);
        }
        return (frames, end);
    }

    // Returns the content of the only frame in "frames" that is called "name".
    public static byte[] Content(IEnumerable<(string Name, byte[] Content)> frames, string name) {
        return Assert.Single(frames, frame => frame.Name == name).Content;
    }

    // Returns the text of the only text frame in "frames" that is called "name".
    public static string Text(IEnumerable<(string Name, byte[] Content)> frames, string name) {
        byte[] content = Content(frames, name);
        return ReadString(content[0], content[1..], out _);
    }

    // Returns the first string in "bytes", in the encoding that "encoding" stands for, 0 for
    // ISO-8859-1 and 1 for UTF-16 with a byte order mark, and sets "next" to where what comes
    // after it starts. It ends at a terminator, which is one 0 or two in UTF-16, or else at the
    // end of "bytes".
    public static string ReadString(byte encoding, byte[] bytes, out int next) {
        Assert.InRange(encoding, 0, 1);
        int width = encoding == 0 ? 1 : 2, end = 0;
        while(end + width <= bytes.Length && bytes.Skip(end).Take(width).Any(b => b != 0)) {
            end += width;
        }
        next = Math.Min(bytes.Length, end + width);
        if(encoding == 0) return Encoding.Latin1.GetString(bytes, 0, end);
        Assert.Equal([0xFF, 0xFE], bytes[..2]);
        return Encoding.Unicode.GetString(bytes, 2, end - 2);
    }
}
