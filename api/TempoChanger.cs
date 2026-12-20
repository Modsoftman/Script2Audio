// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Makes audio faster or slower without changing its pitch, as playing it at another rate would. For
// speech, it can change the pitch too. TaskAGI has a speed of its own, which changes how the words
// are spoken, and nothing for the pitch. This is done to the audio afterwards, so it costs nothing
// to change.

using System;
using System.IO;
using System.Runtime.InteropServices;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;


// TEMPO CHANGER
// Uses the method known as WSOLA: short pieces of the audio are put closer together or further
// apart than they were, and each fades into the next. A piece is taken from near its place,
// wherever it best follows on from the one before, so that the waves of a voice line up and
// nothing is heard of the joins. That suits a single voice best. Music and noises have no one wave
// to line up, and can have deeper notes, so the pieces for a sound are longer.
//
public static class TempoChanger {
    // How long each piece takes to fade into the next, and how far from its place it can be taken.
    // Both ways together, that is more than one wave of the lowest voices, at about 70 Hz.
    const double FadeSeconds = 0.015, SearchSeconds = 0.008;

    // The same for a sound, for waves of 40 Hz. Longer ones would make a knock heard twice.
    const double SoundFadeSeconds = 0.03, SoundSearchSeconds = 0.0125;

    // Only every so many places and samples are compared at first, which is many times faster.
    const int Coarse = 4;


    // CHANGE
    // Returns "samples", which have "channels" channels and "rate" samples a second of each, at
    // "tempo" times the speed. That must be above 0, and 1 leaves them as they are. "isSpeech" is
    // false for a sound, which can be anything. There is always something left.
    //
    public static short[] Change(ReadOnlySpan<short> samples, int channels, int rate,
                                 double tempo, bool isSpeech = true) {
        if(tempo == 1 || samples.Length < channels) return samples.ToArray();
        int count = samples.Length / channels;
        // A file can have any rate, even one that is too low for this to be a sample.
        int fade = Math.Max(1, (int)(rate * (isSpeech ? FadeSeconds : SoundFadeSeconds)));
        int search = (int)(rate * (isSpeech ? SearchSeconds : SoundSearchSeconds));
        float[] mono = MakeMono(samples, channels, fade + search);
        var output = new short[Math.Max(1, (int)Math.Round(count / tempo)) * channels];

        // Each time around, "last" is where the piece before would go on from, and "next" is where
        // the one that it fades into starts.
        int last = 0;
        for(int start = 0; start < output.Length / channels; start += fade) {
            int place = (int)Math.Min(Math.Round(start * tempo), count);
            int next = start == 0 ? 0 : FindNext(mono, last, place, fade, search);
            int length = Math.Min(fade, output.Length / channels - start);
            for(int i = 0; i < length; i++) {
                double part = 0.5 - 0.5 * Math.Cos(Math.PI * i / fade);
                for(int c = 0; c < channels; c++) {
                    double from = Sample(samples, (last + i) * channels + c);
                    double to = Sample(samples, (next + i) * channels + c);
                    output[(start + i) * channels + c] =
                        (short)Math.Round(from + (to - from) * part);
                }
            }
            last = next + fade;
        }
        return output;
    }


    // CHANGE SPEECH
    // Does the same for speech, and makes its pitch "pitch" semitones higher, or lower if that is
    // negative. The other parameters are as for Change. The whole voice goes up or down, as if the
    // speaker were smaller or larger. 0 leaves the pitch as it is.
    //
    public static short[] ChangeSpeech(ReadOnlySpan<short> samples, int channels, int rate,
                                       double tempo, double pitch) {
        if(pitch == 0 || samples.Length < channels) return Change(samples, channels, rate, tempo);

        // Playing audio at another rate changes its pitch and its length together. So it is made
        // longer or shorter first, by as much as that will undo. Doing it along with the tempo
        // means that the speech is only cut into pieces once.
        double ratio = Math.Pow(2, pitch / 12);
        short[] stretched = Change(samples, channels, rate, tempo / ratio);
        var format = new WaveFormat((int)Math.Round(rate * ratio), 16, channels);
        using var stream = new RawSourceWaveStream(
            new MemoryStream(MemoryMarshal.AsBytes(stretched.AsSpan()).ToArray()), format);
        var resampled = new WdlResamplingSampleProvider(stream.ToSampleProvider(), rate);

        int count = samples.Length / channels;
        var output = new short[Math.Max(1, (int)Math.Round(count / tempo)) * channels];
        var buffer = new float[4096 * channels];
        int done = 0, read;
        while((read = resampled.Read(
                   buffer.AsSpan(0, Math.Min(buffer.Length, output.Length - done)))) > 0) {
            for(int i = 0; i < read; i++) {
                // The loudest waves can come out a little louder than a sample can be.
                output[done++] = (short)Math.Clamp(Math.Round(buffer[i] * 32768.0),
                                                   short.MinValue, short.MaxValue);
            }
        }
        return output;
    }


    // SAMPLE
    // Returns the one at "index" in "samples", or silence after the end of them.
    //
    static short Sample(ReadOnlySpan<short> samples, int index) {
        return index < samples.Length ? samples[index] : (short)0;
    }


    // MAKE MONO
    // Returns "samples", which have "channels" channels, with those added together, and enough
    // silence after them for a piece that starts at the end to be compared. "extra" is how many
    // samples that takes after the place where it starts, and as many again can follow a piece.
    //
    static float[] MakeMono(ReadOnlySpan<short> samples, int channels, int extra) {
        int count = samples.Length / channels;
        var mono = new float[count + 2 * extra];
        for(int i = 0; i < count * channels; i++) mono[i / channels] += samples[i];
        return mono;
    }


    // FIND NEXT
    // Returns where in "samples" to take the next piece from: the place within "search" of "place"
    // whose next "fade" samples are most like those at "last", where the piece before goes on.
    //
    static int FindNext(float[] samples, int last, int place, int fade, int search) {
        ReadOnlySpan<float> wanted = samples.AsSpan(last, fade);
        int first = Math.Max(0, place - search), end = place + search;

        // If nothing is better, as in silence, this stays where it should be.
        int best = place;
        double most = Compare(wanted, samples.AsSpan(place, fade), Coarse);
        for(int i = first; i <= end; i += Coarse) Try(wanted, i, Coarse);

        int near = best;
        most = Compare(wanted, samples.AsSpan(near, fade), 1);
        (first, end) = (Math.Max(first, near - Coarse + 1), Math.Min(end, near + Coarse - 1));
        for(int i = first; i <= end; i++) Try(wanted, i, 1);
        return best;

        void Try(ReadOnlySpan<float> wanted, int start, int step) {
            double likeness = Compare(wanted, samples.AsSpan(start, fade), step);
            if(likeness > most) (best, most) = (start, likeness);
        }
    }


    // COMPARE
    // Returns how alike the shapes of "a" and "b" are, however loud they are, going by every
    // "step"th sample. It is higher the more alike they are, and 0 if "b" is silent.
    //
    static double Compare(ReadOnlySpan<float> a, ReadOnlySpan<float> b, int step) {
        float product = 0, power = 0;
        for(int i = 0; i < a.Length; i += step) {
            product += a[i] * b[i];
            power += b[i] * b[i];
        }
        return power == 0 ? 0 : product / Math.Sqrt(power);
    }
}
