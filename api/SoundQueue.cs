// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Lays out a sound as the pieces that a player needs, one after another, to play it once or repeat
// it. A wave that starts or stops suddenly makes a click, so the first and last pieces fade.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using NAudio.Wave;


// SOUND PIECE
// Samples in the format of the sound they came from, to play "Times" times, or until the sound is
// stopped if that is null. They can be part of the audio of a whole sound, so that a long one isn't
// copied for every place that it is played from.
//
public record SoundPiece(ReadOnlyMemory<byte> Samples, int? Times = 1);


// SOUND QUEUE
// Every piece of a sound, and the format of the samples in them.
//
public class SoundQueue {
    // The fade at the start is short, so that a knock still sounds like one.
    internal const double FadeInSeconds = 0.003;
    const double FadeOutSeconds = 0.01;

    // Anything this much quieter than the loudest sample counts as silence at the end of a sound.
    const double Quiet = 0.002;

    // This follows the sound, because a player can say it has finished just before the last of it
    // is heard, and closing the player then would cut that off.
    const double SilenceSeconds = 0.1;

    readonly ReadOnlyMemory<byte> sound;
    readonly List<SoundPiece> pieces = new List<SoundPiece>();

    public WaveFormat Format { get; }
    public IReadOnlyList<SoundPiece> Pieces => pieces;

    // How its volume changes, or null if it doesn't. The pieces are as they are without it.
    public Ramp Ramp { get; private set; }

    // How many samples of each channel the sound lasts for, without the silence after it, or null
    // if it repeats until it is stopped.
    public long? Length { get; private set; } = 0;


    // CONSTRUCTOR
    // Lays out a WAV with 16-bit samples. It plays once, unless "loop" is true: then it repeats,
    // for "seconds" in total, or until it is stopped if that is null. "start" is how many samples
    // of each channel into the sound it begins, which lets a loop carry on where another left off.
    // "fadeIn" and "fadeOut" are whether it fades at its start and its end, which it doesn't where
    // it joins another loop. The pieces can use "wav" itself, so nothing may change that. Throws if
    // it isn't a WAV.
    //
    public SoundQueue(byte[] wav, bool loop, double? seconds, long start = 0, bool fadeIn = true,
                      bool fadeOut = true) {
        using var stream = new MemoryStream(wav);
        using var reader = new WaveFileReader(stream);
        Format = reader.WaveFormat;
        // The reader has gone to where the samples start.
        sound = wav.AsMemory((int)stream.Position, (int)reader.Length);

        // These are in samples for each channel. A loop too long to count is as good as endless.
        long once = sound.Length / Format.BlockAlign;
        double wanted = !loop ? once : Math.Round((seconds ?? double.MaxValue) * Format.SampleRate);
        if(once == 0) return;

        int skip = (int)(start % once * Format.BlockAlign);
        if(wanted / once >= int.MaxValue) {
            AddEndless(skip, fadeIn);
            Length = null;
            return;
        }
        // Starting partway in is the same as repeating the sound from there.
        if(skip > 0) sound = (byte[])[..sound.Span[skip..], ..sound.Span[..skip]];

        // The last piece has at least one whole repeat in it, so that there is room to fade out.
        long total = Math.Max(1, (long)wanted);
        Length = total;
        int middle = (int)(total / once) - 2;
        if(middle > 0) {
            pieces.Add(new SoundPiece(Cut(once, fadeIn, fadeOut: false)));
            pieces.Add(new SoundPiece(sound, middle));
            pieces.Add(new SoundPiece(Cut(total - (middle + 1) * once, fadeIn: false, fadeOut)));
        } else {
            pieces.Add(new SoundPiece(Cut(total, fadeIn, fadeOut)));
        }
        int silence = (int)(SilenceSeconds * Format.SampleRate);
        pieces.Add(new SoundPiece(new byte[silence * Format.BlockAlign]));
    }


    // ADD ENDLESS
    // Adds the pieces of a loop that has no end and begins "skip" bytes into the sound. The window
    // lays out the script again after every change, and each loop in it can begin somewhere else
    // then, so only what fades is copied.
    //
    void AddEndless(int skip, bool fadeIn) {
        int once = sound.Length / Format.BlockAlign;
        var fading = new byte[fadeIn ? CountFadeIn(once) * Format.BlockAlign : 0];
        for(int i = 0; i < fading.Length; i++) fading[i] = sound.Span[(skip + i) % sound.Length];
        if(fading.Length > 0) {
            FadeIn(MemoryMarshal.Cast<byte, short>(fading.AsSpan()), once);
            pieces.Add(new SoundPiece(fading));
        }
        int rest = (skip + fading.Length) % sound.Length;
        if(rest > 0) pieces.Add(new SoundPiece(sound[rest..]));
        pieces.Add(new SoundPiece(sound, Times: null));
    }

    // Returns how many samples of each channel fade in if there are "length" of them.
    int CountFadeIn(long length) {
        return (int)Math.Min(length / 2, FadeInSeconds * Format.SampleRate);
    }

    void FadeIn(Span<short> samples, long length) {
        (int channels, int count) = (Format.Channels, CountFadeIn(length));
        for(int i = 0; i < count * channels; i++) {
            samples[i] = (short)(samples[i] * (i / channels) / count);
        }
    }


    // ADD RAMPS
    // Has it rise from silence for its first "start" seconds, and fall to silence for its last
    // "end" seconds, if it has an end. If it is too short for both, they are shortened.
    //
    public void AddRamps(double start, double end) {
        (long first, long last) = Ramp.Shorten(start * Format.SampleRate,
                                               Length is null ? 0 : end * Format.SampleRate,
                                               Length ?? long.MaxValue);
        if(first > 0) Ramp = new Ramp(null, 0, first, 0, 1);
        if(last > 0) Ramp = new Ramp(Ramp, Length.Value - last, last, 1, 0);
    }


    // PIECES FROM
    // Returns what is left to play from "place" on, which is in samples of each channel with every
    // repeat counted, exactly as it would be heard after playing up to there. Ramp still goes by
    // the place from the start. There is nothing left if "place" is after the end.
    //
    public IEnumerable<SoundPiece> PiecesFrom(long place) {
        foreach(SoundPiece piece in pieces) {
            long length = piece.Samples.Length / Format.BlockAlign, passed = place / length;
            if(piece.Times <= passed) {
                place -= length * piece.Times.Value;
                continue;
            }
            int part = (int)(place % length) * Format.BlockAlign;
            place = 0;
            if(part > 0) {
                yield return new SoundPiece(piece.Samples[part..]);
                passed++;
            }
            if(piece.Times is null) {
                yield return piece;
            } else if(piece.Times > passed) {
                yield return piece with { Times = (int)(piece.Times - passed) };
            }
        }
    }


    // CUT
    // Returns the first "length" samples of each channel, repeating the sound if it is shorter than
    // that. The end that is faded is where the sound stops, which can be before some silence.
    //
    byte[] Cut(long length, bool fadeIn, bool fadeOut) {
        var piece = new byte[length * Format.BlockAlign];
        for(int i = 0; i < piece.Length; i += sound.Length) {
            sound.Span[..Math.Min(sound.Length, piece.Length - i)].CopyTo(piece.AsSpan(i));
        }
        Span<short> samples = MemoryMarshal.Cast<byte, short>(piece.AsSpan());
        if(fadeIn) FadeIn(samples, length);
        if(!fadeOut) return piece;

        int channels = Format.Channels;
        int loudest = 0;
        foreach(short sample in samples) loudest = Math.Max(loudest, Math.Abs((int)sample));
        int last = samples.Length - 1;
        while(last > 0 && Math.Abs((int)samples[last]) <= loudest * Quiet) last--;
        int count = last / channels + 1;
        samples[(count * channels)..].Clear();
        int end = (int)Math.Min(count / 2, FadeOutSeconds * Format.SampleRate);
        for(int i = 0; i < end * channels; i++) {
            int index = count * channels - 1 - i;
            samples[index] = (short)(samples[index] * (i / channels) / end);
        }
        return piece;
    }
}
