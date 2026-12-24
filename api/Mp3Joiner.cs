// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Joins the clips TaskAGI returns into one MP3. An MP3 is a series of short frames of audio,
// so clips in the same format can be joined by copying their frames one after another, which
// loses no quality, as decoding and encoding them again would.

using System;
using System.IO;
using NAudio.Wave;


// MP3 JOINER
// Collects clips, then gives the MP3 of all of them. Only frames of audio are kept: tags and
// Xing/Info headers describe the clip they came from, and would be wrong for the whole.
//
public class Mp3Joiner {
    readonly MemoryStream output = new MemoryStream();

    // The format of the clips so far. The sample rate is 0 until there is one.
    int sampleRate;
    bool mono;

    // How long the clips are in total.
    public double Seconds { get; private set; }

    // How many seconds of silence the encoder added to each end of the last clip, as far as the
    // clip says. With it, a sound has a gap in it each time it repeats, and can stop suddenly
    // before the end, where fading it out does nothing.
    public (double Start, double End) Padding { get; private set; }


    // ADD
    // Adds "mp3", the contents of an MP3 file, to the end, at "volume", a percentage of how loud
    // it is. Throws if it isn't an MP3, or if its format differs from the earlier clips'.
    //
    public void Add(byte[] mp3, double volume = 100) {
        using var input = new MemoryStream(mp3);
        Id3v2Tag.ReadTag(input); // moves past the tag, if there is one

        Padding = default;
        int frames = 0;
        while(ReadFrame(input) is Mp3Frame frame) {
            frames++;
            if(frames == 1 && XingHeader.LoadXingHeader(frame) is not null) {
                Padding = ReadPadding(frame);
                continue;
            }

            bool frameIsMono = frame.ChannelMode == ChannelMode.Mono;
            if(sampleRate == 0) {
                sampleRate = frame.SampleRate;
                mono = frameIsMono;
            }
            if(frame.SampleRate != sampleRate || frameIsMono != mono) {
                throw new InvalidDataException(
                    $"The audio is {Describe(frame.SampleRate, frameIsMono)}, but earlier " +
                    $"audio is {Describe(sampleRate, mono)}. Joining different formats isn't " +
                    "supported yet.");
            }
            Seconds += (double)frame.SampleCount / frame.SampleRate;
            Mp3Volume.Change(frame, volume);
            output.Write(frame.RawData, 0, frame.FrameLength);
        }
        if(frames == 0) throw new InvalidDataException("The audio isn't an MP3.");
    }


    // TO ARRAY
    // Returns the contents of an MP3 file with every clip so far.
    //
    public byte[] ToArray() {
        return output.ToArray();
    }


    // READ PADDING
    // Returns the seconds of silence at each end that "frame", a Xing/Info header, says there are.
    // That is in a part that LAME added to the header, and that other encoders copied. There is
    // none if it is missing.
    //
    static (double Start, double End) ReadPadding(Mp3Frame frame) {
        ReadOnlySpan<byte> data = frame.RawData.AsSpan(0, frame.FrameLength);
        int header = Math.Max(data.IndexOf("Xing"u8), data.IndexOf("Info"u8));

        // The header's other fields can be left out, as its flags say, which moves this part.
        if(header < 0 || data.Length < header + 8) return default;
        int flags = data[header + 7];
        int lame = header + 8 + ((flags & 1) != 0 ? 4 : 0) + ((flags & 2) != 0 ? 4 : 0) +
                   ((flags & 4) != 0 ? 100 : 0) + ((flags & 8) != 0 ? 4 : 0);
        if(data.Length < lame + 24 || data[lame] == 0) return default;

        // Two 12-bit numbers of samples. Decoding delays the audio by 529 more, which moves some of
        // the silence from the end to the start.
        const int decoderDelay = 529;
        int start = data[lame + 21] << 4 | data[lame + 22] >> 4;
        int end = (data[lame + 22] & 15) << 8 | data[lame + 23];
        return ((double)(start + decoderDelay) / frame.SampleRate,
                (double)Math.Max(0, end - decoderDelay) / frame.SampleRate);
    }


    // READ FRAME
    // Returns the next frame from "input", or null if there are no more. An incomplete last
    // frame counts as the end, as it does for players.
    //
    internal static Mp3Frame ReadFrame(Stream input) {
        try {
            return Mp3Frame.LoadFromStream(input);
        } catch(EndOfStreamException) {
            return null;
        }
    }


    // DESCRIBE
    // Returns a format as text, such as "48000 Hz mono", from its sample rate "rate" and
    // whether it "isMono".
    //
    static string Describe(int rate, bool isMono) {
        return $"{rate} Hz {(isMono ? "mono" : "stereo")}";
    }
}
