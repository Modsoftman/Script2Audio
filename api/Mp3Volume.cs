// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Changes how loud an MP3 is without decoding it. Every frame says, in a value called the
// global gain, how much to multiply its audio by: each step of it is a quarter of a doubling,
// or about 1.5 decibels. Changing only that loses no quality and needs no encoder. The price is
// that a volume is rounded to the nearest step, which is at most 0.75 decibels away, less than
// people usually notice.
//
// It can also silence a frame without touching the audio data in it, which later frames can need.
//
// The places of the values in a frame are from the MP3 standard, ISO/IEC 11172-3, and its
// extension to lower sample rates, 13818-3.

using System;
using NAudio.Wave;


// MP3 VOLUME
// Works on one frame at a time, for Mp3Joiner and SpeechDivider.
//
public static class Mp3Volume {
    const int HeaderBytes = 4;


    // CHANGE
    // Changes the audio in "frame" to "volume", a percentage of how loud it is now. At 0 it is
    // silent, and 100 leaves it exactly as it was.
    //
    public static void Change(Mp3Frame frame, double volume) {
        // At 0 this is minus infinity, which the clamp below turns into the lowest gain.
        double steps = Math.Round(4 * Math.Log2(Loudness.ToGain(volume)));
        if(steps == 0) return;

        // After the header, and a checksum if there is one, comes the side information: first
        // a few values for the whole frame, then a block for each channel of each granule.
        // Version 1 frames have two granules, and the others one.
        bool version1 = frame.MpegVersion == MpegVersion.Version1;
        bool mono = frame.ChannelMode == ChannelMode.Mono;
        int sideStart = HeaderBytes + (frame.CrcPresent ? 2 : 0);
        int firstBlock = version1 ? (mono ? 18 : 20) : (mono ? 9 : 10);
        int blockBits = version1 ? 59 : 63;
        int blocks = (version1 ? 2 : 1) * (mono ? 1 : 2);

        for(int i = 0; i < blocks; i++) {
            // The gain is 8 bits, after two other values of 12 and 9 bits.
            int position = sideStart * 8 + firstBlock + i * blockBits + 21;
            double gain = ReadByte(frame.RawData, position) + steps;
            WriteByte(frame.RawData, position, (byte)Math.Clamp(gain, 0, 255));
        }

        if(frame.CrcPresent) {
            int sideBytes = (firstBlock + blocks * blockBits) / 8;
            UpdateChecksum(frame.RawData, sideStart, sideBytes);
        }
    }


    // SILENCE
    // Makes "frame" silent by itself, by clearing its side information. Its audio data stays, as
    // that of the frames after it can start in there.
    //
    public static void Silence(Mp3Frame frame) {
        (int start, int length) = FindSide(frame);
        Array.Clear(frame.RawData, start, length);
        if(frame.CrcPresent) UpdateChecksum(frame.RawData, start, length);
    }


    // MEASURE DATA
    // Returns how many bytes of audio data there are in "frame", and how many bytes before those
    // its own audio starts, in the frames that come before it.
    //
    public static (int Bytes, int Before) MeasureData(Mp3Frame frame) {
        (int start, int length) = FindSide(frame);
        // That is the first value of the side information, with 9 bits in version 1, or else 8.
        int before = frame.RawData[start];
        if(frame.MpegVersion == MpegVersion.Version1) {
            before = before << 1 | frame.RawData[start + 1] >> 7;
        }
        return (frame.FrameLength - start - length, before);
    }


    // FIND SIDE
    // Returns where the side information of "frame" starts, and how many bytes long it is.
    //
    static (int Start, int Length) FindSide(Mp3Frame frame) {
        bool mono = frame.ChannelMode == ChannelMode.Mono;
        return (HeaderBytes + (frame.CrcPresent ? 2 : 0),
                frame.MpegVersion == MpegVersion.Version1 ? (mono ? 17 : 32) : (mono ? 9 : 17));
    }


    // READ BYTE
    // Returns the 8 bits of "data" that start at bit number "position", which can be partway
    // through a byte.
    //
    static int ReadByte(byte[] data, int position) {
        int shift = 8 - position % 8;
        int pair = data[position / 8] << 8 | data[position / 8 + 1];
        return pair >> shift & 0xFF;
    }


    // WRITE BYTE
    // Replaces the 8 bits of "data" that start at bit number "position" with "value".
    //
    static void WriteByte(byte[] data, int position, byte value) {
        int shift = 8 - position % 8;
        int pair = data[position / 8] << 8 | data[position / 8 + 1];
        pair = pair & ~(0xFF << shift) | value << shift;
        data[position / 8] = (byte)(pair >> 8);
        data[position / 8 + 1] = (byte)pair;
    }


    // UPDATE CHECKSUM
    // Makes the checksum of the frame in "data" right again, since some players skip a frame
    // whose checksum is wrong. It is a CRC-16 of the last two bytes of the header and the side
    // information, which is "sideBytes" long from "sideStart", just after the checksum.
    //
    static void UpdateChecksum(byte[] data, int sideStart, int sideBytes) {
        int crc = 0xFFFF;
        for(int i = 2; i < sideStart + sideBytes; i++) {
            if(i >= HeaderBytes && i < sideStart) continue; // the checksum itself

            crc ^= data[i] << 8;
            for(int bit = 0; bit < 8; bit++) {
                crc = (crc & 0x8000) != 0 ? crc << 1 ^ 0x8005 : crc << 1;
            }
            crc &= 0xFFFF;
        }
        data[HeaderBytes] = (byte)(crc >> 8);
        data[HeaderBytes + 1] = (byte)crc;
    }
}
