// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for joining MP3s, with silent ones made by FakeMp3.

using System;
using System.IO;
using Xunit;

public class Mp3JoinerTests {
    [Fact]
    public void KeepsOnlyTheAudioFrames() {
        byte[] info = FakeMp3.Frame();
        "Info"u8.CopyTo(info.AsSpan(21)); // after the header and the mono side information
        byte[] id3 = [.. "ID3"u8, 4, 0, 0, 0, 0, 0, 10, .. new byte[10]];

        var joiner = new Mp3Joiner();
        joiner.Add([.. id3, .. info, .. FakeMp3.Clip(2)]);
        joiner.Add([.. id3, .. info, .. FakeMp3.Clip(3)]);

        Assert.Equal(FakeMp3.Clip(5), joiner.ToArray());
    }

    [Fact]
    public void RejectsAudioThatIsNotMp3() {
        byte[] page = "<html>Not found</html>"u8.ToArray();
        Assert.Throws<InvalidDataException>(() => new Mp3Joiner().Add(page));
    }

    [Fact]
    public void RejectsMixedFormats() {
        var joiner = new Mp3Joiner();
        joiner.Add(FakeMp3.Clip(1));
        var ex = Assert.Throws<InvalidDataException>(
            () => joiner.Add(FakeMp3.Frame(mono: false)));
        Assert.Contains("48000 Hz stereo", ex.Message);
    }
}
