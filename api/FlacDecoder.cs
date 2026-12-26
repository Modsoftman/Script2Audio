// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Reads FLAC files, as RFC 9639 describes them, for sounds. Other programs make them, so this knows
// all the ways to store samples that FLAC has, and not only those that FlacEncoder uses.

using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using NAudio.Wave;


// FLAC DECODER
// Decodes one file. It checks the checksum of every frame, so that damage is never played.
//
sealed class FlacDecoder {
    // How both channels of a frame can be stored. See FlacEncoder. Less than these is how many
    // channels there are, less one, each stored as it is.
    const int LeftSide = 8, SideRight = 9, MidSide = 10;

    // The weights of the samples before one, from the nearest, for the ways to predict it that have
    // no weights of their own in the file.
    static readonly int[][] FixedWeights = [[], [1], [2, -1], [3, -3, 1], [4, -6, 4, -1]];

    readonly FlacBitReader bits;
    int channels, sampleBits, rate;

    // How many samples of each channel there should be, or 0 if the file doesn't say.
    long length;

    // The samples of a frame, for each channel. Those of a file with 32 bits can need 33.
    long[][] parts;


    // CONSTRUCTOR
    // "start" is where the FLAC starts in the file.
    //
    FlacDecoder(byte[] file, int start) {
        bits = new FlacBitReader(file, start);
    }


    // FIND START
    // Returns where the FLAC starts in the contents of a file, or -1 if it isn't one. Some programs
    // put an ID3 tag before it, as in an MP3.
    //
    public static int FindStart(ReadOnlySpan<byte> file) {
        const int tagHeader = 10;
        int start = 0;
        if(file.Length >= tagHeader && file.StartsWith("ID3"u8)) {
            // The size has 7 bits in each byte.
            start = tagHeader + (file[6] << 21 | file[7] << 14 | file[8] << 7 | file[9]);
        }
        return start >= 0 && start < file.Length && file[start..].StartsWith("fLaC"u8) ? start : -1;
    }


    // FIND COMMENT
    // Returns the value of a comment that our own encoder wrote, or null if it isn't there. "file"
    // only has to be the start of the file, as far as the end of its comments.
    //
    public static string FindComment(ReadOnlySpan<byte> file, string name) {
        const int commentsAt = 4 + 4 + 34, commentsKind = 4;
        if(FindStart(file) != 0 || file.Length < commentsAt + 4 ||
           (file[commentsAt] & 0x7F) != commentsKind) {
            return null;
        }
        ReadOnlySpan<byte> rest = file[(commentsAt + 4)..];
        // The first text is the name of the encoder, and then comes how many comments there are.
        if(!TryReadText(ref rest, out _) || rest.Length < sizeof(int)) return null;
        rest = rest[sizeof(int)..];
        while(TryReadText(ref rest, out string comment)) {
            if(comment.StartsWith(name + "=", StringComparison.Ordinal)) {
                return comment[(name.Length + 1)..];
            }
        }
        return null;

        static bool TryReadText(ref ReadOnlySpan<byte> rest, out string text) {
            text = null;
            if(!BinaryPrimitives.TryReadInt32LittleEndian(rest, out int length) || length < 0 ||
               length > rest.Length - sizeof(int)) {
                return false;
            }
            text = Encoding.UTF8.GetString(rest.Slice(sizeof(int), length));
            rest = rest[(sizeof(int) + length)..];
            return true;
        }
    }


    // DECODE
    // Returns the audio as a WAV with 16-bit samples. "start" is where the FLAC starts in the file.
    // Throws if any of it is damaged or missing, or if it has several recordings.
    //
    public static byte[] Decode(byte[] file, int start) {
        try {
            return new FlacDecoder(file, start).Decode();
        } catch(EndOfStreamException ex) {
            throw new InvalidDataException(
                "The FLAC file can't be used, because it isn't complete.", ex);
        }
    }


    // DECODE
    // Does that, but throws something else if the file ends too soon.
    //
    byte[] Decode() {
        ReadHeaders();
        using var output = new MemoryStream();
        using(var writer = new WaveFileWriter(output, new WaveFormat(rate, 16, channels))) {
            var samples = new short[0];
            long count = 0;
            while(length > 0 ? count < length : !bits.IsAtEnd) {
                int size = ReadFrame();
                if(samples.Length < size * channels) samples = new short[size * channels];
                for(int channel = 0; channel < channels; channel++) {
                    long[] part = parts[channel];
                    for(int i = 0; i < size; i++) {
                        samples[i * channels + channel] = Make16Bit(part[i]);
                    }
                }
                writer.Write(MemoryMarshal.AsBytes(samples.AsSpan(0, size * channels)));
                count += size;
            }
            if(count == 0 || length > 0 && count > length) throw Damaged();
        }
        // Anything else after the end is a tag.
        if(bits.Rest.StartsWith("fLaC"u8)) {
            throw new InvalidDataException("The FLAC file can't be used, because it has several " +
                                           "recordings in it.");
        }
        return output.ToArray();
    }


    // DAMAGED
    // Returns what to throw for a file that says something that can't be right.
    //
    static InvalidDataException Damaged() {
        return new InvalidDataException("The FLAC file can't be used, because it is damaged.");
    }


    // MAKE 16 BIT
    // Returns the nearest 16-bit sample to one that has as many bits as the file says.
    //
    short Make16Bit(long sample) {
        int extra = sampleBits - 16;
        if(extra <= 0) return (short)(sample << -extra);
        return (short)Math.Min(sample + (1L << (extra - 1)) >> extra, short.MaxValue);
    }


    // READ HEADERS
    // Reads what is before the first frame. Only the first header matters, as the others are about
    // things like its title and its cover. Throws if it can't be right.
    //
    void ReadHeaders() {
        const int firstHeader = 0, firstLength = 34;
        bits.SkipBytes(4); // "fLaC"
        bool isLast = bits.Read(1) == 1;
        if(bits.Read(7) != firstHeader || bits.Read(24) != firstLength) throw Damaged();
        bits.SkipBytes(10); // how long frames are, which each says itself
        rate = (int)bits.Read(20);
        channels = (int)bits.Read(3) + 1;
        sampleBits = (int)bits.Read(5) + 1;
        length = bits.Read(36);
        bits.SkipBytes(16); // the checksum of all the samples, as each frame has its own
        if(rate == 0 || sampleBits < 4) throw Damaged();
        while(!isLast) {
            isLast = bits.Read(1) == 1;
            bits.Read(7); // what it is
            bits.SkipBytes((int)bits.Read(24));
        }
        // No frame can be longer than this.
        parts = Enumerable.Range(0, channels).Select(_ => new long[1 << 16]).ToArray();
    }


    // READ FRAME
    // Reads the next frame into "parts". Returns how many samples of each channel it has. Throws if
    // it is damaged, or isn't like the rest of the file.
    //
    int ReadFrame() {
        int start = bits.Place;
        // The last of these bits is whether frames can have different lengths, which is no matter.
        if(bits.Read(16) >> 1 != 0xFFF8 >> 1) throw Damaged();
        int sizeCode = (int)bits.Read(4), rateCode = (int)bits.Read(4);
        int kind = (int)bits.Read(4), bitsCode = (int)bits.Read(3);
        bits.Read(1);
        // The number of the frame is as long as the ones that its first byte starts with say.
        int ones = BitOperations.LeadingZeroCount(~((uint)bits.Read(8) << 24));
        if(ones > 1) bits.SkipBytes(ones - 1);
        int size = sizeCode switch {
            0   => throw Damaged(),
            1   => 192,
            < 6 => 144 << sizeCode,
            6   => (int)bits.Read(8) + 1,
            7   => (int)bits.Read(16) + 1,
            _   => 1 << sizeCode,
        };
        if(rateCode is >= 12 and < 15) bits.SkipBytes(rateCode == 12 ? 1 : 2);
        CheckChecksum(start, 8);

        int frameBits = bitsCode switch {
            0 => sampleBits,
            1 => 8,
            2 => 12,
            4 => 16,
            5 => 20,
            6 => 24,
            7 => 32,
            _ => 0,
        };
        int frameChannels = kind < LeftSide ? kind + 1 : kind <= MidSide ? 2 : 0;
        if(frameBits != sampleBits || frameChannels != channels) throw Damaged();
        for(int i = 0; i < channels; i++) {
            // The difference between two samples needs one bit more.
            bool isSide = kind == SideRight ? i == 0 : kind is LeftSide or MidSide && i == 1;
            ReadChannel(parts[i].AsSpan(0, size), isSide ? sampleBits + 1 : sampleBits);
        }
        bits.Align();
        CheckChecksum(start, 16);
        if(kind >= LeftSide) JoinChannels(kind, parts[0].AsSpan(0, size), parts[1]);
        return size;
    }


    // CHECK CHECKSUM
    // Reads a checksum with "size" bits, 8 or 16, and throws if it isn't that of what is between
    // "start" and here.
    //
    void CheckChecksum(int start, int size) {
        uint expected = FlacEncoder.Checksum(bits.Since(start), size);
        if(bits.Read(size) != expected) throw Damaged();
    }


    // JOIN CHANNELS
    // Turns two channels, which are stored as "kind" says, into the left and the right.
    //
    static void JoinChannels(int kind, Span<long> first, Span<long> second) {
        for(int i = 0; i < first.Length; i++) {
            (long a, long b) = (first[i], second[i]);
            // The average was rounded down, if the difference is odd.
            long twice = 2 * a + (b & 1);
            (first[i], second[i]) = kind switch {
                LeftSide  => (a, a - b),
                SideRight => (a + b, b),
                _         => (twice + b >> 1, twice - b >> 1),
            };
        }
    }


    // READ CHANNEL
    // Fills "samples" with those of one channel of a frame, which have "size" bits. Throws if they
    // are stored in a way that there isn't.
    //
    void ReadChannel(Span<long> samples, int size) {
        if(bits.Read(1) != 0) throw Damaged();
        int kind = (int)bits.Read(6);
        // Zeros that every sample ends with are left out.
        int zeros = bits.Read(1) == 1 ? (int)Math.Min(bits.ReadZeros() + 1, size) : 0;
        size -= zeros;
        if(size == 0) throw Damaged();

        if(kind == 0) { // all the same
            samples.Fill(bits.ReadSigned(size));
        } else if(kind == 1) { // as they are
            foreach(ref long sample in samples) sample = bits.ReadSigned(size);
        } else if(kind is >= 8 and <= 12) {
            ReadPredicted(samples, size, kind - 8, hasWeights: false);
        } else if(kind >= 32) {
            ReadPredicted(samples, size, kind - 31, hasWeights: true);
        } else {
            throw Damaged();
        }
        if(zeros > 0) foreach(ref long sample in samples) sample <<= zeros;
    }


    // READ PREDICTED
    // Fills "samples", which have "size" bits, where each is predicted from the "order" before it,
    // and only how wrong that is was stored. The weights of those are in the file if "hasWeights"
    // is true. Throws if that can't be right.
    //
    void ReadPredicted(Span<long> samples, int size, int order, bool hasWeights) {
        if(order > samples.Length) throw Damaged();
        for(int i = 0; i < order; i++) samples[i] = bits.ReadSigned(size);
        int[] weights = hasWeights ? new int[order] : FixedWeights[order];
        int shift = 0;
        if(hasWeights) {
            int weightBits = (int)bits.Read(4) + 1;
            shift = (int)bits.ReadSigned(5);
            if(weightBits == 16 || shift < 0) throw Damaged();
            for(int i = 0; i < order; i++) weights[i] = (int)bits.ReadSigned(weightBits);
        }
        ReadErrors(samples, order);
        // From the furthest, as the samples are.
        Array.Reverse(weights = (int[])weights.Clone());
        for(int i = order; i < samples.Length; i++) {
            ReadOnlySpan<long> before = samples.Slice(i - order, order);
            long sum = 0;
            for(int j = 0; j < before.Length; j++) sum += weights[j] * before[j];
            samples[i] += sum >> shift;
        }
    }


    // READ ERRORS
    // Fills "errors" from "first" on with how wrong each prediction is. They are in parts of the
    // same length, the first of which leaves out the "first" samples. Throws if they can't be.
    //
    void ReadErrors(Span<long> errors, int first) {
        int method = (int)bits.Read(2), parts = 1 << (int)bits.Read(4);
        int length = errors.Length / parts;
        if(method > 1 || length * parts != errors.Length || length < first) throw Damaged();
        int lowSize = method == 0 ? 4 : 5;
        for(int part = 0; part < parts; part++) {
            Span<long> some = errors[(part == 0 ? first : part * length)..((part + 1) * length)];
            int low = (int)bits.Read(lowSize);
            if(low == (1 << lowSize) - 1) { // each has the same number of bits
                int size = (int)bits.Read(5);
                foreach(ref long error in some) error = bits.ReadSigned(size);
                continue;
            }
            foreach(ref long error in some) {
                long folded = bits.ReadZeros() << low | bits.Read(low);
                error = folded >> 1 ^ -(folded & 1);
            }
        }
    }
}


// FLAC BIT READER
// Reads numbers of any number of bits, with the highest bit first. Everything that reads throws an
// EndOfStreamException if there isn't enough left.
//
sealed class FlacBitReader(byte[] file, int start) {
    // How many bits a look at the next ones always has, wherever in a byte they start.
    const int LookBits = 57;

    long place = start * 8L; // in bits

    // Where the next byte is. This and what uses bytes are only right between two of them.
    public int Place => (int)(place / 8);

    public bool IsAtEnd => Place >= file.Length;
    public ReadOnlySpan<byte> Rest => file.AsSpan(Place);
    public ReadOnlySpan<byte> Since(int start) => file.AsSpan(start, Place - start);
    public void SkipBytes(int count) => Move(count * 8L);
    public void Align() => place = (place + 7) / 8 * 8;


    // MOVE
    // Goes past the next "count" bits. Throws if there aren't that many.
    //
    void Move(long count) {
        if(place + count > file.Length * 8L) throw new EndOfStreamException();
        place += count;
    }


    // LOOK
    // Returns the next bits, from the highest one down. After them, and after the end of the file,
    // there are zeros.
    //
    ulong Look() {
        ReadOnlySpan<byte> next = file.AsSpan(Place);
        if(next.Length < sizeof(ulong)) {
            Span<byte> last = stackalloc byte[sizeof(ulong)];
            last.Clear();
            next.CopyTo(last);
            return BinaryPrimitives.ReadUInt64BigEndian(last) << (int)(place % 8);
        }
        return BinaryPrimitives.ReadUInt64BigEndian(next) << (int)(place % 8);
    }


    // READ
    // Reads at most 57 bits.
    //
    public long Read(int size) {
        if(size == 0) return 0;
        ulong next = Look();
        Move(size);
        return (long)(next >> (64 - size));
    }


    // READ SIGNED
    // Does the same for a number that can be negative.
    //
    public long ReadSigned(int size) {
        if(size == 0) return 0;
        long next = (long)Look();
        Move(size);
        return next >> (64 - size);
    }


    // READ ZEROS
    // Goes past the next bit that is 1, and returns how many there were before it that are 0.
    //
    public long ReadZeros() {
        long count = 0;
        while(true) {
            ulong next = Look();
            if(next != 0) {
                int zeros = BitOperations.LeadingZeroCount(next);
                Move(zeros + 1);
                return count + zeros;
            }
            Move(LookBits);
            count += LookBits;
        }
    }
}
