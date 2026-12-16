// SPDX-License-Identifier: MIT
//
// Joins the clips TaskAGI returns into one MP3. An MP3 is a series of short frames of audio,
// so clips in the same format can be joined by copying their frames one after another, which
// loses no quality, as decoding and encoding them again would.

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


    // ADD
    // Adds "mp3", the contents of an MP3 file, to the end, at "volume", a percentage of how loud
    // it is. Throws if it isn't an MP3, or if its format differs from the earlier clips'.
    //
    public void Add(byte[] mp3, double volume = 100) {
        using var input = new MemoryStream(mp3);
        Id3v2Tag.ReadTag(input); // moves past the tag, if there is one

        int frames = 0;
        while(ReadFrame(input) is Mp3Frame frame) {
            frames++;
            if(frames == 1 && XingHeader.LoadXingHeader(frame) is not null) continue;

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


    // READ FRAME
    // Returns the next frame from "input", or null if there are no more. An incomplete last
    // frame counts as the end, as it does for players.
    //
    static Mp3Frame ReadFrame(Stream input) {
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
