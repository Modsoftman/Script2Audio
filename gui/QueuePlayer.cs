// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Plays a sound on Windows without gaps or clicks. The player that SamplePlayer uses for speech is
// silent for about a tenth of a second each time it goes back to the start. This hands all the
// pieces of the sound to Windows at once, which plays and repeats them by itself.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

sealed class QueuePlayer: IDisposable {
    const int DefaultDevice = -1;
    const int Done = 1, BeginLoop = 4, EndLoop = 8;
    const int Milliseconds = 1, SampleCount = 2, ByteCount = 4;

    static readonly Guid PlainSamples = new("00000001-0000-0010-8000-00aa00389b71");

    static readonly int HeaderSize = Marshal.SizeOf<Header>();

    readonly int sampleRate, bytesPerSecond;

    nint device;

    // One for each piece, with its samples. Windows uses these until the sound is stopped, so they
    // are where .NET won't move them.
    readonly List<(nint Header, nint Samples)> blocks = new();

    // Starts playing "queue". Throws an IOException if it can't be played.
    public QueuePlayer(SoundQueue queue) {
        sampleRate = queue.Format.SampleRate;
        bytesPerSecond = queue.Format.AverageBytesPerSecond;
        // Windows only takes more than two channels in the longer kind of format.
        var format = new Format {
            Tag            = unchecked((short)0xFFFE),
            Channels       = (short)queue.Format.Channels,
            SampleRate     = queue.Format.SampleRate,
            BytesPerSecond = queue.Format.AverageBytesPerSecond,
            BlockAlign     = (short)queue.Format.BlockAlign,
            BitsPerSample  = (short)queue.Format.BitsPerSample,
            ExtraSize      = 22,
            ValidBits      = (short)queue.Format.BitsPerSample,
            Kind           = PlainSamples,
        };
        try {
            Check(waveOutOpen(out device, DefaultDevice, ref format, 0, 0, 0));
            // It is paused until everything is there, so that it can't run out.
            Check(waveOutPause(device));
            foreach(SoundPiece piece in queue.Pieces) Add(piece);
            Check(waveOutRestart(device));
        } catch {
            Dispose();
            throw;
        }
    }

    // Whether everything has been played. A sound that repeats until it is stopped never has.
    public bool HasEnded => blocks.TrueForAll(
        block => (Marshal.PtrToStructure<Header>(block.Header).Flags & Done) != 0);

    // How many seconds have been played, with every repeat, or null if Windows doesn't say. It can
    // answer in other units than it was asked for.
    public double? Position {
        get {
            var time = new Time { Kind = SampleCount };
            if(waveOutGetPosition(device, ref time, Marshal.SizeOf<Time>()) != 0) return null;
            return time.Kind switch {
                SampleCount  => (double)time.Value / sampleRate,
                ByteCount    => (double)time.Value / bytesPerSecond,
                Milliseconds => time.Value / 1000.0,
                _            => null,
            };
        }
    }

    void Add(SoundPiece piece) {
        int length = piece.Samples.Length;
        nint samples = Marshal.AllocHGlobal(length), header = Marshal.AllocHGlobal(HeaderSize);
        blocks.Add((header, samples));
        Marshal.Copy(piece.Samples, 0, samples, length);
        Marshal.StructureToPtr(new Header { Data = samples, Length = length }, header, false);
        Check(waveOutPrepareHeader(device, header, HeaderSize));

        // Preparing it sets a flag that has to stay.
        Header prepared = Marshal.PtrToStructure<Header>(header);
        prepared.Flags |= BeginLoop | EndLoop;
        prepared.Loops = piece.Times ?? -1; // -1 is as many times as it can count to
        Marshal.StructureToPtr(prepared, header, false);
        Check(waveOutWrite(device, header, HeaderSize));
    }

    public void Pause() => Check(waveOutPause(device));

    public void Resume() => Check(waveOutRestart(device));

    public void Dispose() {
        if(device != 0) waveOutReset(device);
        foreach((nint header, nint samples) in blocks) {
            waveOutUnprepareHeader(device, header, HeaderSize);
            Marshal.FreeHGlobal(header);
            Marshal.FreeHGlobal(samples);
        }
        blocks.Clear();
        if(device != 0) waveOutClose(device);
        device = 0;
    }

    static void Check(int error) {
        if(error != 0) throw new IOException($"Windows couldn't play the sound (error {error}).");
    }

    // Windows calls this WAVEFORMATEXTENSIBLE.
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct Format {
        public short Tag, Channels;
        public int SampleRate, BytesPerSecond;
        public short BlockAlign, BitsPerSample, ExtraSize, ValidBits;
        public int Speakers; // 0 leaves it to Windows which channel goes where
        public Guid Kind;
    }

    // Windows calls this WAVEHDR.
    [StructLayout(LayoutKind.Sequential)]
    struct Header {
        public nint Data;
        public int Length, BytesRecorded;
        public nint User;
        public int Flags, Loops;
        public nint Next, Reserved;
    }

    // Windows calls this MMTIME. Some kinds of time use the last part too.
    [StructLayout(LayoutKind.Sequential)]
    struct Time {
        public int Kind;
        public uint Value, Rest;
    }

    [DllImport("winmm.dll")]
    static extern int waveOutGetPosition(nint device, ref Time time, int size);

    [DllImport("winmm.dll")]
    static extern int waveOutOpen(out nint device, int id, ref Format format, nint callback,
                                  nint instance, int flags);

    [DllImport("winmm.dll")]
    static extern int waveOutPrepareHeader(nint device, nint header, int size);

    [DllImport("winmm.dll")]
    static extern int waveOutUnprepareHeader(nint device, nint header, int size);

    [DllImport("winmm.dll")]
    static extern int waveOutWrite(nint device, nint header, int size);

    [DllImport("winmm.dll")]
    static extern int waveOutPause(nint device);

    [DllImport("winmm.dll")]
    static extern int waveOutRestart(nint device);

    [DllImport("winmm.dll")]
    static extern int waveOutReset(nint device);

    [DllImport("winmm.dll")]
    static extern int waveOutClose(nint device);
}
