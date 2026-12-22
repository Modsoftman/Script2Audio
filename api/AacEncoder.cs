// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Writes the samples as an M4B, the one file that a whole audiobook is in. Windows encodes them as
// AAC, and Mp4Writer puts that in the file, with the chapters and the tags.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;


// AAC ENCODER
// Uses the encoder that comes with Windows, through MediaTransform.
//
sealed class AacEncoder: AudioEncoder {
    readonly Mp4Writer writer;
    readonly MediaTransform encoder;
    readonly int channels;

    // The samples of the frame that isn't full yet, and how many there are, in all the channels.
    readonly short[] frame;
    int count;


    // CONSTRUCTOR
    // Writes to "output", which has to be one that can go back, with "channels" channels, "length"
    // samples of each, "kilobits" kilobits a second, marks for "chapters" and "tags", which may be
    // null. Throws if this system has no encoder, or if the file would be too long.
    //
    public AacEncoder(Stream output, int channels, long length, int kilobits,
                      IReadOnlyList<MixChapter> chapters, FileTags tags) {
        this.channels = channels;
        frame = new short[Mp4Writer.FrameLength * channels];
        int bytes = kilobits * 1000 / 8;
        writer = new Mp4Writer(output, channels, length, kilobits, chapters, tags);
        encoder = new MediaTransform(
            MediaTransform.AacEncoder,
            new MediaFormat(MediaTransform.Pcm, channels,
                            MixLayout.Rate * channels * sizeof(short)),
            new MediaFormat(MediaTransform.Aac, channels, bytes));
        try {
            writer.WriteStart();
            // The first frame can't be decoded well, as nothing is before it. So it is silence, and
            // the file tells players to leave it out.
            Encode();
        } catch {
            encoder.Dispose();
            throw;
        }
    }

    public override void Write(ReadOnlySpan<float> samples) {
        foreach(float sample in samples) {
            frame[count++] = (short)(sample * short.MaxValue);
            if(count == frame.Length) Encode();
        }
    }

    public override void Finish() {
        // The rest of the last frame is silence.
        if(count > 0) Encode();
        foreach(byte[] piece in encoder.Finish()) writer.WriteFrame(piece);
        writer.Finish();
    }

    public override void Dispose() => encoder.Dispose();


    // ENCODE
    // Encodes the frame as it is, and starts an empty one.
    //
    void Encode() {
        ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(frame.AsSpan());
        foreach(byte[] piece in encoder.Add(bytes, Mp4Writer.FrameLength)) {
            writer.WriteFrame(piece);
        }
        Array.Clear(frame);
        count = 0;
    }
}
