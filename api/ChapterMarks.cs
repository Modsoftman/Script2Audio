// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The marks in an audio file that let a player show its chapters and go from one to another. An MP3
// has them in an ID3 tag, as "ID3v2 Chapter Frame Addendum" describes, and an Ogg Vorbis file or a
// FLAC in its comments, as most programs that know chapters write and read them there. The ID3 tag
// also has the frames of FileTags, as a file has only one.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;


// CHAPTER MARKS
// Makes them for a list of chapters.
//
static class ChapterMarks {
    // An ID3 tag counts them with one byte, and the names of comments have three digits.
    const int MostInId3 = 255, MostInComments = 999;

    // "This isn't known", for where the audio of a chapter is in the file. Players go by its time.
    const uint NoPlace = 0xFFFFFFFF;


    // MAKE ID3
    // Returns an ID3 tag with "chapters" and the frames of "tags", which may be null, to go before
    // the audio of an MP3. Throws if there are too many chapters for one.
    //
    public static byte[] MakeId3(IReadOnlyList<MixChapter> chapters, FileTags tags = null) {
        Check(chapters, MostInId3, "an MP3", "a FLAC or an Ogg Vorbis file");
        string[] names = Enumerable.Range(1, chapters.Count).Select(i => $"chapter{i}\0").ToArray();
        IEnumerable<byte> all = tags?.MakeId3Frames() ?? [];
        // The list of them is the first of its kind, and they are in order.
        if(chapters.Count > 0) {
            all = all.Concat(Frame("CTOC", [.. "chapters\0"u8, 3, (byte)chapters.Count,
                                            .. Encoding.ASCII.GetBytes(string.Concat(names))]));
        }
        all = all.Concat(chapters.Zip(names).SelectMany(pair => {
            (MixChapter chapter, string name) = pair;
            return Frame("CHAP", [
                .. Encoding.ASCII.GetBytes(name),
                .. Number((uint)Milliseconds(chapter.Start)),
                .. Number((uint)Milliseconds(chapter.End)), .. Number(NoPlace), .. Number(NoPlace),
                .. TextFrame("TIT2", chapter.Title),
            ]);
        }));
        byte[] tag = all.ToArray();
        // The size only has seven bits in each byte, so that it can't look like the start of audio.
        byte[] size = [(byte)(tag.Length >> 21 & 127), (byte)(tag.Length >> 14 & 127),
                       (byte)(tag.Length >> 7 & 127), (byte)(tag.Length & 127)];
        return [.. "ID3"u8, 3, 0, 0, .. size, .. tag];
    }


    // TEXT FRAME
    // Returns the part of an ID3 tag that is called "name" and has "text", in UTF-16, which the 1
    // at its start says.
    //
    internal static byte[] TextFrame(string name, string text) {
        return Frame(name, [1, .. FileTags.Utf16(text)]);
    }


    // FRAME
    // Returns the part of an ID3 tag that is called "name" and has "content".
    //
    internal static byte[] Frame(string name, byte[] content) {
        return [.. Encoding.ASCII.GetBytes(name), .. Number((uint)content.Length), 0, 0,
                .. content];
    }

    static byte[] Number(uint value) {
        var bytes = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return bytes;
    }


    // MAKE COMMENTS
    // Returns the comments for "chapters", each with a name and a value. Throws if there are too
    // many.
    //
    public static IReadOnlyList<(string Name, string Value)> MakeComments(
        IReadOnlyList<MixChapter> chapters) {
        Check(chapters, MostInComments, "a file", "fewer chapters, or export them one by one");
        var comments = new List<(string, string)>();
        for(int i = 0; i < chapters.Count; i++) {
            long time = Milliseconds(chapters[i].Start);
            string name = $"CHAPTER{i + 1:000}";
            comments.Add((name, $"{time / 3600000:00}:{time / 60000 % 60:00}:" +
                                $"{time / 1000 % 60:00}.{time % 1000:000}"));
            comments.Add((name + "NAME", chapters[i].Title));
        }
        return comments;
    }


    // CHECK
    // Throws if there are more than "most" "chapters", which is as many as "kind" can have. The
    // message says to choose "instead".
    //
    static void Check(IReadOnlyList<MixChapter> chapters, int most, string kind, string instead) {
        if(chapters.Count <= most) return;
        throw new InvalidDataException(
            $"The script has {chapters.Count} chapters, but {kind} can only have marks for " +
            $"{most}. Choose {instead}, or leave out the chapter marks.");
    }

    static long Milliseconds(long samples) {
        return (long)Math.Round(samples * 1000.0 / MixLayout.Rate);
    }
}
