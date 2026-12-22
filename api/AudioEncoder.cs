// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Writes samples as an MP3, an M4B, an Ogg Vorbis file, a FLAC or a WAV, as they come. Only MP3s
// and M4Bs need Windows. AacEncoder, for M4Bs, and FlacEncoder have files of their own.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.Lame;
using NAudio.Wave;
using OggVorbisEncoder;
using Encoding = System.Text.Encoding; // OggVorbisEncoder has one too


// AUDIO ENCODER
// Makes one file at the rate of the mix. The file is only complete after Finish and then Dispose.
//
public abstract class AudioEncoder: IDisposable {
    // CREATE
    // Returns an encoder that writes a file to "output", which stays open, as "options" says. For
    // an M4B, "output" has to be able to go back.
    // "channels" is how many channels the samples have, and "length" is how many samples of each
    // there will be. "cancellation" stops it waiting for another encoder. Unless it is a WAV, the
    // file gets a mark for each of "chapters" and is tagged with "tags"; either can be null.
    // Throws if there is no encoder for this system, or if the file would be too long or have too
    // many marks for its format.
    //
    public static AudioEncoder Create(Stream                    output,
                                      ExportOptions             options,
                                      int                       channels,
                                      long                      length,
                                      CancellationToken         cancellation,
                                      IReadOnlyList<MixChapter> chapters = null,
                                      FileTags                  tags = null) {
        chapters ??= [];
        return options.Format switch {
            AudioFormat.Mp3  => new Mp3Encoder(output, channels, options.Mp3Kilobits(channels),
                                               chapters, tags),
            AudioFormat.M4b  => new AacEncoder(output, channels, length,
                                               options.AacKilobits(channels), chapters, tags),
            AudioFormat.Ogg  => new OggEncoder(output, channels, options.Quality, chapters, tags,
                                               cancellation),
            AudioFormat.Flac => new FlacEncoder(output, channels, length, chapters, tags),
            _                => new WavEncoder(output, channels, length),
        };
    }


    // WRITE
    // Adds "samples", which are from -1 to 1, with the channels of each moment together.
    //
    public abstract void Write(ReadOnlySpan<float> samples);


    // FINISH
    // Adds whatever has to come after the last of the samples.
    //
    public virtual void Finish() { }

    public abstract void Dispose();
}


// MP3 ENCODER
// Uses LAME, which the NAudio.Lame package only has for Windows.
//
sealed class Mp3Encoder: AudioEncoder {
    readonly LameMP3FileWriter writer;


    // CONSTRUCTOR
    // Writes to "output", with "channels" channels, "kilobits" kilobits a second, marks for
    // "chapters" and "tags", which may be null. Throws if LAME isn't there for this system, or if
    // there are too many chapters.
    //
    public Mp3Encoder(Stream output, int channels, int kilobits,
                      IReadOnlyList<MixChapter> chapters, FileTags tags) {
        // The last thing that LAME does is to change its first frame, which it finds after the tag.
        if(chapters.Count > 0 || tags is not null) {
            output.Write(ChapterMarks.MakeId3(chapters, tags));
        }
        var format = WaveFormat.CreateIeeeFloatWaveFormat(MixLayout.Rate, channels);
        // LAME makes everything quieter by this much, which depends on the bit rate, unless it is
        // told to make it louder by as much.
        float volume = kilobits switch {
            < 192 => 0.95f,
            < 256 => 0.97f,
            _     => 1,
        };
        try {
            writer = new LameMP3FileWriter(output, format, new LameConfig {
                BitRate = kilobits,
                Scale   = 1 / volume,
            });
        } catch(Exception ex) when(ex is DllNotFoundException or TypeInitializationException or
                                   BadImageFormatException) {
            throw new InvalidDataException(
                "The MP3 encoder that script2audio uses only works on Windows.", ex);
        }
    }

    public override void Write(ReadOnlySpan<float> samples) {
        writer.Write(MemoryMarshal.AsBytes(samples).ToArray(), 0, samples.Length * sizeof(float));
    }

    public override void Dispose() => writer.Dispose();
}


// OGG ENCODER
// Uses OggVorbisEncoder, which is all C#. In version 1.2.2, files with one channel can be broken or
// full of noise, depending on the quality, so this always makes two. If both are the same, that
// sounds the same and takes little more room. It also spoils any text that isn't in ASCII.
//
sealed class OggEncoder: AudioEncoder {
    const int Channels = 2;

    // Players leave out this much of the start, so it has to be silence.
    const int LeadIn = 1024;

    // What the encoder calls each AudioQuality. It goes up to 1, but from 0.6 on it gets many tones
    // wrong, without any error.
    static readonly float[] Qualities = [0.2f, 0.4f, 0.55f];

    // The encoder shares tables between files, and fails if it makes two at once.
    static readonly SemaphoreSlim Turn = new(1);

    readonly Stream output;
    readonly int sourceChannels;
    readonly ProcessingState state;

    // Every file has only one stream, so its number doesn't matter.
    readonly OggStream stream = new(1);


    // CONSTRUCTOR
    // Writes to "output" at "quality". "sourceChannels" is how many channels the samples have, 1
    // or 2. It has marks for "chapters", and "tags", which may be null. It waits until no other
    // file is being made, unless "cancellation" stops it. Throws if there are too many chapters.
    //
    public OggEncoder(Stream                    output,
                      int                       sourceChannels,
                      AudioQuality              quality,
                      IReadOnlyList<MixChapter> chapters,
                      FileTags                  tags,
                      CancellationToken         cancellation) {
        this.output = output;
        this.sourceChannels = sourceChannels;
        var comments = new Comments();
        foreach((string name, string value) in (tags?.MakeComments(withCover: true) ?? [])
                                               .Concat(ChapterMarks.MakeComments(chapters))) {
            // It only writes the lowest byte of each letter, so each is made to be one of UTF-8's.
            comments.AddTag(name, Encoding.Latin1.GetString(Encoding.UTF8.GetBytes(value)));
        }
        Turn.Wait(cancellation);
        try {
            VorbisInfo info = VorbisInfo.InitVariableBitRate(Channels, MixLayout.Rate,
                                                             Qualities[(int)quality]);
            stream.PacketIn(HeaderPacketBuilder.BuildInfoPacket(info));
            stream.PacketIn(HeaderPacketBuilder.BuildCommentsPacket(comments));
            stream.PacketIn(HeaderPacketBuilder.BuildBooksPacket(info));
            // The audio has to start on a page of its own.
            WritePages(all: true);
            state = ProcessingState.Create(info);
            state.WriteData([new float[LeadIn], new float[LeadIn]], LeadIn);
        } catch {
            Turn.Release();
            throw;
        }
    }

    public override void Write(ReadOnlySpan<float> samples) {
        int count = samples.Length / sourceChannels;
        float[] left = new float[count], right = new float[count];
        for(int i = 0; i < count; i++) {
            left[i] = samples[i * sourceChannels];
            right[i] = samples[(i + 1) * sourceChannels - 1];
        }
        state.WriteData([left, right], count);
        WritePackets();
    }

    public override void Finish() {
        state.WriteEndOfStream();
        WritePackets();
        WritePages(all: true);
    }

    public override void Dispose() => Turn.Release();


    // WRITE PACKETS
    // Writes whatever has been encoded, as far as it fills pages.
    //
    void WritePackets() {
        while(state.PacketOut(out OggPacket packet)) {
            stream.PacketIn(packet);
            WritePages(all: false);
        }
    }


    // WRITE PAGES
    // Writes the pages that are full, and also the last one if "all" is true.
    //
    void WritePages(bool all) {
        while(stream.PageOut(out OggPage page, all)) {
            output.Write(page.Header);
            output.Write(page.Body);
        }
    }
}


// WAV ENCODER
// Writes the samples as they are, with 16 bits each.
//
sealed class WavEncoder: AudioEncoder {
    // A WAV says how long it is with 32 bits. This leaves room for its header.
    const long MostBytes = uint.MaxValue - 1000;

    readonly WaveFileWriter writer;


    // CONSTRUCTOR
    // Writes to "output", with "channels" channels and "length" samples of each. Throws if that is
    // more than a WAV can have.
    //
    public WavEncoder(Stream output, int channels, long length) {
        if(length * channels * sizeof(short) > MostBytes) {
            throw new InvalidDataException("The audio is too long for a WAV file, which can't be " +
                                           "bigger than 4 GB. Choose another format.");
        }
        writer = new WaveFileWriter(output, new WaveFormat(MixLayout.Rate, 16, channels));
    }

    public override void Write(ReadOnlySpan<float> samples) {
        foreach(float sample in samples) writer.WriteSample(sample);
    }

    public override void Dispose() => writer.Dispose();
}
