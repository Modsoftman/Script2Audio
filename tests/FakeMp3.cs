// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Makes MP3s for the tests: silent 128 kbps MPEG-1 Layer III audio at 48 kHz.

using System.Linq;

static class FakeMp3 {
    const int FrameLength = 384; // what the bit rate and sample rate come to

    // Returns an MP3 of this many mono frames, with no tags or headers.
    public static byte[] Clip(int frames) {
        return Enumerable.Repeat(Frame(), frames).SelectMany(frame => frame).ToArray();
    }

    // Returns one frame: a 4-byte header, then zeros, which are silence.
    public static byte[] Frame(bool mono = true) {
        var frame = new byte[FrameLength];
        byte[] header = [0xFF, 0xFB, 0x94, (byte)(mono ? 0xC4 : 0x04)];
        header.CopyTo(frame, 0);
        return frame;
    }
}
