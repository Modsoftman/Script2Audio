// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for changing the volume of MP3 frames: that each gain changes by the right number of
// steps, and nothing else does.

using Xunit;

public class Mp3VolumeTests {
    // Where the gains of a mono frame are, in bits from its start: after the 32-bit header, 18
    // bits for the whole frame, and 21 bits of each granule's 59.
    static readonly int[] MonoGains = [71, 130];

    // The same for a stereo frame, with 20 bits for the whole frame and four blocks.
    static readonly int[] StereoGains = [73, 132, 191, 250];

    // Returns a frame whose gains, at the bit positions "gains", are all "value".
    static byte[] FrameWithGain(int[] gains, int value, bool mono) {
        byte[] frame = FakeMp3.Frame(mono);
        foreach(int start in gains) {
            for(int i = 0; i < 8; i++) {
                int position = start + i;
                int bit = value >> (7 - i) & 1;
                frame[position / 8] |= (byte)(bit << (7 - position % 8));
            }
        }
        return frame;
    }

    static byte[] AtVolume(byte[] mp3, double volume) {
        var joiner = new Mp3Joiner();
        joiner.Add(mp3, volume);
        return joiner.ToArray();
    }

    // Four steps double or halve the samples, and about seven how loud they sound. Gains stop at 0 and 255.
    [Theory]
    [InlineData(100, 180, 180)]
    [InlineData(95, 180, 180)]
    [InlineData(80, 180, 178)]
    [InlineData(50, 180, 173)]
    [InlineData(200, 180, 187)]
    [InlineData(0, 180, 0)]
    [InlineData(0, 0, 0)]
    [InlineData(50, 2, 0)]
    [InlineData(200, 253, 255)]
    public void ChangesOnlyTheGains(double volume, int before, int after) {
        Assert.Equal(FrameWithGain(MonoGains, after, mono: true),
                     AtVolume(FrameWithGain(MonoGains, before, mono: true), volume));
        Assert.Equal(FrameWithGain(StereoGains, after, mono: false),
                     AtVolume(FrameWithGain(StereoGains, before, mono: false), volume));
    }
}
