// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Decodes FLAC files, to check what FlacEncoder makes. It is written from RFC 9639 and not from the
// encoder, and checks every checksum. It only knows what the encoder uses, and fails on the rest.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Xunit;

sealed class FlacReader {
    readonly byte[] file;
    long place; // in bits
    readonly List<string> comments = new();
    byte[] picture;

    FlacReader(byte[] file) {
        this.file = file;
    }

    // Returns all of the samples in "file", with those of each moment together, and how many
    // channels it has.
    public static (short[] Samples, int Channels) Read(byte[] file) {
        return new FlacReader(file).Read();
    }

    // Returns the comments in "file", such as "NAME=value".
    public static IReadOnlyList<string> ReadComments(byte[] file) {
        var reader = new FlacReader(file);
        reader.Read();
        return reader.comments;
    }

    // Returns what the block of the picture in "file" has in it, after its header, or null if
    // there is none.
    public static byte[] ReadPicture(byte[] file) {
        var reader = new FlacReader(file);
        reader.Read();
        return reader.picture;
    }

    long Bits(int count) {
        long value = 0;
        for(; count > 0; count--, place++) {
            value = value << 1 | (uint)(file[place / 8] >> (int)(7 - place % 8) & 1);
        }
        return value;
    }

    int Signed(int count) => (int)(Bits(count) << (64 - count) >> (64 - count));

    (short[], int) Read() {
        Assert.Equal("fLaC"u8.ToArray(), file[..4]);
        place = 32;
        bool isLast = Bits(1) == 1;
        Assert.Equal((0, 34), (Bits(7), Bits(24)));
        Assert.Equal((4096, 4096), (Bits(16), Bits(16)));
        Bits(48);
        Assert.Equal(48000, Bits(20));
        int channels = (int)Bits(3) + 1;
        Assert.Equal(16, Bits(5) + 1);
        long length = Bits(36);
        byte[] checksum = file[(int)(place / 8)..(int)(place / 8 + 16)];
        place += 128;
        // The other blocks can be the comments and a picture, once each.
        while(!isLast) {
            isLast = Bits(1) == 1;
            long type = Bits(7), size = Bits(24), end = size * 8 + place;
            if(type == 4) {
                Assert.Empty(comments);
                ReadText(); // the encoder's name
                for(long left = ReadLittleNumber(); left > 0; left--) comments.Add(ReadText());
            } else {
                Assert.Equal(6, type);
                Assert.Null(picture);
                picture = file[(int)(place / 8)..(int)(end / 8)];
                place = end;
            }
            Assert.Equal(end, place);
        }
        var samples = new List<short>();
        for(int frame = 0; place / 8 < file.Length; frame++) ReadFrame(frame, channels, samples);
        Assert.Equal(length * channels, samples.Count);
        short[] all = samples.ToArray();
        Assert.Equal(checksum, MD5.HashData(MemoryMarshal.AsBytes(all.AsSpan())));
        return (all, channels);
    }

    // Only the numbers in the comments have the lowest byte first.
    long ReadLittleNumber() => Bits(8) | Bits(8) << 8 | Bits(8) << 16 | Bits(8) << 24;

    string ReadText() {
        int length = (int)ReadLittleNumber(), start = (int)(place / 8);
        place += length * 8L;
        return Encoding.UTF8.GetString(file.AsSpan(start, length));
    }

    void ReadFrame(int number, int channels, List<short> samples) {
        int start = (int)(place / 8);
        Assert.Equal(0xFFF8, Bits(16));
        long sizeCode = Bits(4);
        Assert.Equal(10, Bits(4));
        int kind = (int)Bits(4);
        Assert.Equal((4, 0), (Bits(3), Bits(1)));
        Assert.Equal(number, ReadNumber());
        int size = sizeCode == 12 ? 4096 : (int)Bits(16) + 1;
        Assert.True(sizeCode is 12 or 7);
        Assert.Equal(Checksum(start, 8, 0x07), Bits(8));

        Assert.Equal(channels, kind == 0 ? 1 : 2);
        int[][] parts = Enumerable.Range(0, channels).Select(
            c => ReadChannel(size, (kind, c) is (8, 1) or (9, 0) or (10, 1) ? 17 : 16)).ToArray();
        while(place % 8 != 0) Assert.Equal(0, Bits(1));
        Assert.Equal(Checksum(start, 16, 0x8005), Bits(16));
        for(int i = 0; i < size; i++) {
            int a = parts[0][i], b = channels == 2 ? parts[1][i] : 0, twice = 2 * a + (b & 1);
            (int left, int right) = kind switch {
                8  => (a, a - b),
                9  => (a + b, b),
                10 => ((twice + b) / 2, (twice - b) / 2),
                _  => (a, b),
            };
            samples.Add(checked((short)left));
            if(channels == 2) samples.Add(checked((short)right));
        }
    }

    long ReadNumber() {
        long first = Bits(8);
        if(first < 0x80) return first;
        int more = 0;
        while((first >> (6 - more) & 1) == 1) more++;
        long value = first & ((1 << (6 - more)) - 1);
        for(; more > 0; more--) {
            Assert.Equal(2, Bits(2));
            value = value << 6 | Bits(6);
        }
        return value;
    }

    int[] ReadChannel(int size, int bits) {
        Assert.Equal(0, Bits(1));
        int kind = (int)Bits(6);
        Assert.Equal(0, Bits(1));
        var samples = new int[size];
        if(kind == 0) {
            Array.Fill(samples, Signed(bits));
            return samples;
        }
        int order = kind == 1 ? size : kind - 8;
        Assert.True(kind is 1 or >= 8 and <= 12);
        for(int i = 0; i < order; i++) samples[i] = Signed(bits);
        if(kind == 1) return samples;

        int[][] weights = [[], [1], [2, -1], [3, -3, 1], [4, -6, 4, -1]];
        Assert.Equal(0, Bits(2));
        int parts = 1 << (int)Bits(4);
        Assert.Equal(0, size % parts);
        for(int part = 0, i = order; part < parts; part++) {
            int parameter = (int)Bits(4);
            Assert.NotEqual(15, parameter);
            for(; i < size / parts * (part + 1); i++) {
                long high = 0;
                while(Bits(1) == 0) high++;
                long folded = high << parameter | Bits(parameter);
                int error = (int)(folded % 2 == 0 ? folded / 2 : -(folded + 1) / 2);
                samples[i] = error + weights[order].Select((w, j) => w * samples[i - 1 - j]).Sum();
            }
        }
        return samples;
    }

    // The checksum of the bytes from "start" to here, a bit at a time.
    long Checksum(int start, int size, int polynomial) {
        int value = 0;
        foreach(byte next in file.AsSpan(start, (int)(place / 8) - start)) {
            value ^= next << (size - 8);
            for(int i = 0; i < 8; i++) {
                value = value << 1 ^ ((value >> (size - 1) & 1) * polynomial);
                value &= (1 << size) - 1;
            }
        }
        return value;
    }
}
