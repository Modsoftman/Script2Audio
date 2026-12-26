// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Writes FLAC files, as RFC 9639 describes them. They have exactly the same samples as a WAV, in
// much less room, and silence takes next to none. This only uses the simplest of the ways to
// predict a sample that FLAC has, so its files are a little bigger than those of the best encoders.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;


// FLAC ENCODER
// Makes one file with 16 bits a sample.
//
sealed class FlacEncoder: AudioEncoder {
    const int Bits = 16;

    // How many samples of each channel go in a frame, which is a part that is encoded by itself.
    const int FrameLength = 4096;

    // The file starts with what it is, the size of the first header and then that, which ends with
    // the checksum of the samples.
    const int HeaderLength = 34, ChecksumPlace = 4 + 4 + 18;

    // How both channels of a frame can be stored: as they are, or one of them as the difference
    // between them, with the left, the right or the average of the two.
    const int LeftRight = 1, LeftSide = 8, SideRight = 9, MidSide = 10;

    readonly Stream output;
    readonly long start;
    readonly int channels;
    readonly IncrementalHash checksum = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
    readonly FlacBits bits = new();

    // The samples of the frame that isn't full yet, how many there are of each channel, and how
    // many frames there were before it.
    readonly short[] samples;
    int count, frame;

    // The same samples, a channel at a time, with the average and the difference if there are two.
    readonly FlacChannel[] parts;


    // CONSTRUCTOR
    // "channels" is 1 or 2, "length" is in samples of each channel, and "tags" may be null. "more"
    // are other comments for the file, or null. Throws if there are too many chapters.
    //
    public FlacEncoder(Stream output, int channels, long length,
                       IReadOnlyList<MixChapter> chapters, FileTags tags,
                       IReadOnlyList<(string Name, string Value)> more = null) {
        this.output = output;
        this.channels = channels;
        start = output.CanSeek ? output.Position : 0;
        samples = new short[FrameLength * channels];
        parts = new FlacChannel[channels == 1 ? 1 : 4];
        for(int i = 0; i < parts.Length; i++) {
            // The difference between two samples needs one bit more.
            parts[i] = new FlacChannel(FrameLength, i == 3 ? Bits + 1 : Bits);
        }

        List<(string, string)> comments = [
            .. tags?.MakeComments(withCover: false) ?? [], .. ChapterMarks.MakeComments(chapters),
            .. more ?? [],
        ];
        byte[] picture = tags?.MakeFlacPicture();
        bits.Write(0x664C6143, 32); // "fLaC"
        // The first header, which is also the last one if there is nothing else.
        bits.Write(comments.Count == 0 && picture is null ? 0x80u : 0, 8);
        bits.Write(HeaderLength, 24);
        bits.Write(FrameLength, 16); // the least, and then the most, in a frame
        bits.Write(FrameLength, 16);
        bits.Write(0, 24); // how few and how many bytes a frame has, which isn't known
        bits.Write(0, 24);
        bits.Write(MixLayout.Rate, 20);
        bits.Write((uint)channels - 1, 3);
        bits.Write(Bits - 1, 5);
        bits.Write((uint)(length >> 32), 4);
        bits.Write((uint)length, 32);
        for(int i = 0; i < 4; i++) bits.Write(0, 32); // the checksum, which Finish writes
        output.Write(bits.Bytes);
        if(comments.Count > 0) WriteComments(comments, isLast: picture is null);
        if(picture is not null) WriteHeader(6, picture, isLast: true);
    }

    void WriteComments(IReadOnlyList<(string Name, string Value)> comments, bool isLast) {
        using var block = new MemoryStream();
        // Unlike the rest of the file, its numbers start with the lowest byte, as this does.
        using var writer = new BinaryWriter(block);
        void WriteText(string text) {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            writer.Write(bytes.Length);
            writer.Write(bytes);
        }
        WriteText("script2audio");
        writer.Write(comments.Count);
        foreach((string name, string value) in comments) WriteText($"{name}={value}");
        writer.Flush();
        WriteHeader(4, block.ToArray(), isLast);
    }

    void WriteHeader(uint type, byte[] content, bool isLast) {
        bits.Clear();
        bits.Write(isLast ? 0x80 | type : type, 8);
        bits.Write((uint)content.Length, 24);
        output.Write(bits.Bytes);
        output.Write(content);
    }

    public override void Write(ReadOnlySpan<float> added) {
        foreach(float sample in added) {
            // This is how WaveFileWriter rounds, so that the samples are the same as a WAV's.
            samples[count++] = (short)(sample * short.MaxValue);
            if(count == samples.Length) WriteFrame();
        }
    }

    // Does the same with 16-bit samples, which stay exactly as they are.
    public void Write(ReadOnlySpan<short> added) {
        foreach(short sample in added) {
            samples[count++] = sample;
            if(count == samples.Length) WriteFrame();
        }
    }

    public override void Finish() {
        if(count > 0) WriteFrame();
        // Without it, the file only says that the checksum isn't known.
        if(!output.CanSeek) return;
        long end = output.Position;
        output.Position = start + ChecksumPlace;
        output.Write(checksum.GetHashAndReset());
        output.Position = end;
    }

    public override void Dispose() => checksum.Dispose();


    // WRITE FRAME
    // Writes the samples that there are, which are a full frame except at the end.
    //
    void WriteFrame() {
        int length = count / channels;
        if(!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException();
        checksum.AppendData(MemoryMarshal.AsBytes(samples.AsSpan(0, count)));
        for(int i = 0; i < length; i++) {
            if(channels == 1) {
                parts[0].Samples[i] = samples[i];
                continue;
            }
            int left = samples[2 * i], right = samples[2 * i + 1];
            parts[0].Samples[i] = left;
            parts[1].Samples[i] = right;
            parts[2].Samples[i] = (left + right) >> 1;
            parts[3].Samples[i] = left - right;
        }
        foreach(FlacChannel part in parts) part.Plan(length);
        (int kind, FlacChannel first, FlacChannel second) = channels == 1
            ? (0, parts[0], null)
            : new[] {
                (LeftRight, parts[0], parts[1]), (LeftSide, parts[0], parts[3]),
                (SideRight, parts[3], parts[1]), (MidSide, parts[2], parts[3]),
            }.MinBy(pair => pair.Item2.Size + pair.Item3.Size);

        bits.Clear();
        bits.Write(0xFFF8, 16); // the start of a frame, of which all but the last are as long
        bits.Write(length == FrameLength ? 12u : 7u, 4); // 4096, or the length is written below
        bits.Write(10, 4); // 48000 samples a second
        bits.Write((uint)kind, 4);
        bits.Write(4, 3); // 16 bits
        bits.Write(0, 1);
        WriteNumber((uint)frame++);
        if(length != FrameLength) bits.Write((uint)length - 1, 16);
        bits.Write(Checksum(bits.Bytes, 8), 8);
        first.Write(bits, length);
        second?.Write(bits, length);
        bits.Align();
        bits.Write(Checksum(bits.Bytes, 16), 16);
        output.Write(bits.Bytes);
        count = 0;
    }


    // WRITE NUMBER
    // Writes the number in as few bytes as it needs, as UTF-8 does with a character.
    //
    void WriteNumber(uint number) {
        if(number < 0x80) {
            bits.Write(number, 8);
            return;
        }
        int more = 1;
        while(more < 5 && number >> (6 * more + 6 - more) != 0) more++;
        uint mark = 0xFFu << (7 - more) & 0xFF;
        bits.Write(mark | number >> (6 * more), 8);
        while(more-- > 0) bits.Write(0x80 | number >> (6 * more) & 0x3F, 8);
    }


    // CHECKSUM
    // "size" is in bits, 8 or 16. FlacDecoder uses it too.
    //
    internal static uint Checksum(ReadOnlySpan<byte> bytes, int size) {
        uint[] table = size == 8 ? Table8 : Table16;
        uint result = 0;
        foreach(byte value in bytes) {
            result = (result << 8 ^ table[(result >> (size - 8) ^ value) & 0xFF]) &
                     ((1u << size) - 1);
        }
        return result;
    }

    static readonly uint[] Table8 = MakeTable(0x07, 8), Table16 = MakeTable(0x8005, 16);


    // MAKE TABLE
    // Returns what each byte does to a checksum with "size" bits.
    //
    static uint[] MakeTable(uint polynomial, int size) {
        var table = new uint[256];
        for(uint i = 0; i < table.Length; i++) {
            uint value = i << (size - 8);
            for(int bit = 0; bit < 8; bit++) {
                value = value << 1 ^ ((value >> (size - 1) & 1) * polynomial);
            }
            table[i] = value & ((1u << size) - 1);
        }
        return table;
    }
}


// FLAC CHANNEL
// One channel of a frame. Each sample is predicted from up to four before it, and only how far off
// that was is stored, as those numbers are usually small.
//
sealed class FlacChannel {
    const int MostOrder = 4, MostPartitions = 6, MostParameter = 14;

    // The bits before the samples: what kind of channel this is, and how the rest is divided up.
    const int KindBits = 8, DivisionBits = 6, ParameterBits = 4;

    enum Kind { Constant, AsIs, Predicted }

    readonly int bits;

    // How far off each prediction is, for every order.
    readonly int[][] errors = new int[MostOrder + 1][];

    // The sums of the errors in each part, and the parameters for the best way to divide them up so
    // far and for the one that is being tried.
    readonly long[] sums = new long[1 << MostPartitions];
    int[] best = new int[1 << MostPartitions], tried = new int[1 << MostPartitions];

    Kind kind;
    int order, partitions;

    public int[] Samples { get; }

    // At most how many bits Write writes.
    public long Size { get; private set; }


    // CONSTRUCTOR
    // "length" is the most samples that there can be, and "bits" how many bits they have.
    //
    public FlacChannel(int length, int bits) {
        this.bits = bits;
        Samples = new int[length];
        errors[0] = Samples;
        for(int i = 1; i < errors.Length; i++) errors[i] = new int[length];
    }


    // PLAN
    // Works out how to write the first "length" of Samples in the least room.
    //
    public void Plan(int length) {
        if(!Samples.AsSpan(0, length).ContainsAnyExcept(Samples[0])) {
            (kind, Size) = (Kind.Constant, KindBits + bits);
            return;
        }
        (kind, Size) = (Kind.AsIs, KindBits + (long)bits * length);

        // The errors of each order are the differences between those of the one before.
        long least = long.MaxValue;
        int chosen = 0;
        for(int i = 0; i <= MostOrder && i < length; i++) {
            int[] own = errors[i];
            if(i > 0) {
                int[] before = errors[i - 1];
                for(int j = length - 1; j >= i; j--) own[j] = before[j] - before[j - 1];
            }
            long sum = 0;
            for(int j = i; j < length; j++) sum += Math.Abs(own[j]);
            if(sum < least) (least, chosen) = (sum, i);
        }
        PlanDivision(length, chosen);
    }


    // PLAN DIVISION
    // Finds the best way to divide up the errors of "order" for "length" samples, if any is better
    // than storing the samples as they are. Each part has a parameter, which is how many bits of
    // each error are written as they are. The rest is written as that many zeros and a one.
    //
    void PlanDivision(int length, int order) {
        int most = 0;
        while(most < MostPartitions && length % (2 << most) == 0 &&
              length >> (most + 1) > order) {
            most++;
        }
        int size = length >> most;
        for(int part = 0; part < 1 << most; part++) {
            long sum = 0;
            for(int i = Math.Max(order, part * size); i < (part + 1) * size; i++) {
                sum += Fold(errors[order][i]);
            }
            sums[part] = sum;
        }
        for(int division = most; division >= 0; division--) {
            int parts = 1 << division;
            long total = KindBits + (long)bits * order + DivisionBits;
            for(int part = 0; part < parts; part++) {
                int count = (length >> division) - (part == 0 ? order : 0);
                // Dividing the sum instead of each number can only give more.
                int parameter = sums[part] <= count ? 0
                    : Math.Min(MostParameter, BitOperations.Log2((ulong)(sums[part] / count)));
                tried[part] = parameter;
                total += ParameterBits + (long)count * (parameter + 1) + (sums[part] >> parameter);
            }
            if(total < Size) {
                (kind, Size, this.order, partitions) = (Kind.Predicted, total, order, division);
                (best, tried) = (tried, best);
            }
            for(int part = 0; part < parts / 2; part++) {
                sums[part] = sums[2 * part] + sums[2 * part + 1];
            }
        }
    }


    // WRITE
    // Adds the first "length" of Samples to "output", in the way that Plan found.
    //
    public void Write(FlacBits output, int length) {
        if(kind == Kind.Constant) {
            output.Write(0, KindBits);
            output.Write((uint)Samples[0], bits);
            return;
        }
        if(kind == Kind.AsIs) {
            output.Write(1 << 1, KindBits);
            for(int i = 0; i < length; i++) output.Write((uint)Samples[i], bits);
            return;
        }
        output.Write((uint)(8 | order) << 1, KindBits);
        for(int i = 0; i < order; i++) output.Write((uint)Samples[i], bits);
        output.Write((uint)partitions, DivisionBits);
        int size = length >> partitions;
        for(int part = 0; part < 1 << partitions; part++) {
            int parameter = best[part];
            output.Write((uint)parameter, ParameterBits);
            for(int i = Math.Max(order, part * size); i < (part + 1) * size; i++) {
                uint error = Fold(errors[order][i]);
                output.WriteZeros((int)(error >> parameter));
                // The one that ends the zeros goes in front of the bits that are written as is.
                output.Write(1u << parameter | error & ((1u << parameter) - 1), parameter + 1);
            }
        }
    }


    // FOLD
    // Returns "error" as a number that isn't negative: 0, -1, 1, -2 and 2 are 0, 1, 2, 3 and 4.
    //
    static uint Fold(int error) {
        return (uint)(error << 1 ^ error >> 31);
    }
}


// FLAC BITS
// Puts numbers of any number of bits after each other, with the highest bit first.
//
sealed class FlacBits {
    byte[] bytes = new byte[1 << 15];
    int count;

    // What doesn't fill a byte yet, in the lowest bits, and how many of them there are.
    ulong pending;
    int pendingBits;

    // All of it, up to the last full byte.
    public ReadOnlySpan<byte> Bytes => bytes.AsSpan(0, count);

    public void Clear() => (count, pending, pendingBits) = (0, 0, 0);


    // WRITE
    // Adds the lowest "size" bits of the value, which are at most 32.
    //
    public void Write(uint value, int size) {
        pending = pending << size | value & (uint)((1ul << size) - 1);
        pendingBits += size;
        if(count + sizeof(ulong) > bytes.Length) Array.Resize(ref bytes, bytes.Length * 2);
        while(pendingBits >= 8) {
            pendingBits -= 8;
            bytes[count++] = (byte)(pending >> pendingBits);
        }
    }

    public void WriteZeros(int size) {
        for(; size > 32; size -= 32) Write(0, 32);
        Write(0, size);
    }


    // ALIGN
    // Fills the last byte with zeros.
    //
    public void Align() {
        if(pendingBits > 0) Write(0, 8 - pendingBits);
    }
}
