// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Makes audio out of steady tones, and finds out how loud each of them is at any time in a mix.
// With a tone of its own for each clip, a test can tell what is playing when.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using NAudio.Lame;
using NAudio.Wave;
using NVorbis;

static class Tones {
    const int Rate = 48000;

    // The scale undoes a change to the volume that LAME makes by itself.
    static LameConfig Config => new LameConfig { BitRate = 128, Scale = 1 / 0.95f };

    // Returns an MP3 like TaskAGI's: "seconds" of a tone of "pitch" Hz, then "silence" seconds.
    public static byte[] Mp3(int pitch, double seconds, double silence = 0, double level = 0.25) {
        return Mp3(pitch, seconds, _ => level, silence);
    }

    // Returns the same, with "levelAt" giving how loud it is at each time.
    public static byte[] Mp3(int pitch, double seconds, Func<double, double> levelAt,
                             double silence = 0) {
        using var output = new MemoryStream();
        var format = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 1);
        using(var writer = new LameMP3FileWriter(output, format, Config)) {
            float[] samples = Samples(format, pitch, seconds, silence, levelAt);
            writer.Write(MemoryMarshal.AsBytes(samples.AsSpan()).ToArray(), 0, samples.Length * 4);
        }
        return output.ToArray();
    }

    // Returns the same as a WAV, with "rate" samples a second and "channels" channels.
    public static byte[] Wav(int pitch, double seconds, double level = 0.25, int rate = 44100,
                             int channels = 1) {
        return Wav(pitch, seconds, _ => level, rate, channels);
    }

    // Returns the same, with "levelAt" giving how loud it is at each time.
    public static byte[] Wav(int pitch, double seconds, Func<double, double> levelAt,
                             int rate = 44100, int channels = 1) {
        using var output = new MemoryStream();
        var format = new WaveFormat(rate, 16, channels);
        using(var writer = new WaveFileWriter(output, format)) {
            foreach(float sample in Samples(format, pitch, seconds, 0, levelAt)) {
                writer.WriteSample(sample);
            }
        }
        return output.ToArray();
    }

    static float[] Samples(WaveFormat format, int pitch, double seconds, double silence,
                           Func<double, double> levelAt) {
        int loud = (int)Math.Round(seconds * format.SampleRate) * format.Channels;
        int quiet = (int)Math.Round(silence * format.SampleRate) * format.Channels;
        var samples = new float[loud + quiet];
        for(int i = 0; i < loud; i++) {
            double time = (double)(i / format.Channels) / format.SampleRate;
            samples[i] = (float)(levelAt(time) * Math.Sin(2 * Math.PI * pitch * time));
        }
        return samples;
    }

    // Decodes "mp3", and returns its first channel and how many it has.
    public static (float[] Samples, int Channels) Decode(byte[] mp3) {
        return DecodeWav(SoundSampler.LoadMp3(mp3, new SoundSample(null, 100, false, null)));
    }

    // Does the same for "file", a WAV with 16-bit samples.
    public static (float[] Samples, int Channels) DecodeWav(byte[] file) {
        using var reader = new WaveFileReader(new MemoryStream(file));
        var bytes = new byte[reader.Length];
        reader.ReadExactly(bytes);
        Span<short> all = MemoryMarshal.Cast<byte, short>(bytes.AsSpan());
        int channels = reader.WaveFormat.Channels;
        var samples = new float[all.Length / channels];
        for(int i = 0; i < samples.Length; i++) samples[i] = all[i * channels] / 32768f;
        return (samples, channels);
    }

    // Does the same for "file", an Ogg Vorbis file.
    public static (float[] Samples, int Channels) DecodeOgg(byte[] file) {
        using var reader = new VorbisReader(new MemoryStream(file));
        var samples = new List<float>();
        var buffer = new float[4096 * reader.Channels];
        int count;
        while((count = reader.ReadSamples(buffer, 0, buffer.Length)) > 0) {
            for(int i = 0; i < count; i += reader.Channels) samples.Add(buffer[i]);
        }
        return (samples.ToArray(), reader.Channels);
    }

    // Does the same for "file", a FLAC.
    public static (float[] Samples, int Channels) DecodeFlac(byte[] file) {
        (short[] all, int channels) = FlacReader.Read(file);
        var samples = new float[all.Length / channels];
        for(int i = 0; i < samples.Length; i++) samples[i] = all[i * channels] / 32768f;
        return (samples, channels);
    }

    // Does the same for "file", an M4B.
    public static (float[] Samples, int Channels) DecodeM4b(byte[] file) {
        (float[] all, int channels) = Mp4Reader.Read(file);
        var samples = new float[all.Length / channels];
        for(int i = 0; i < samples.Length; i++) samples[i] = all[i * channels];
        return (samples, channels);
    }

    public static double Length(float[] samples) => (double)samples.Length / Rate;

    // Returns how loud the tone of "pitch" Hz is in the 50 ms of "samples" around "time" seconds.
    public static double Level(float[] samples, int pitch, double time) {
        int count = Rate / 20, start = (int)(time * Rate) - count / 2;
        double x = 0, y = 0;
        for(int i = 0; i < count; i++) {
            double angle = 2 * Math.PI * pitch * i / Rate;
            x += samples[start + i] * Math.Cos(angle);
            y += samples[start + i] * Math.Sin(angle);
        }
        return 2 * Math.Sqrt(x * x + y * y) / count;
    }
}
