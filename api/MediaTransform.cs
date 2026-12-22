// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Uses the codecs that come with Windows, in Media Foundation, straight from its COM interfaces, so
// that no package is needed. It is only for Windows, and AacEncoder uses it.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;


// MEDIA FORMAT
// What goes into a codec or comes out of it. Kind is the number that Windows has for the format.
// BytesPerSecond is on average, and Extra is what the format needs to be told besides the rest, or
// null.
//
public record MediaFormat(Guid Kind, int Channels, int BytesPerSecond, byte[] Extra = null);


// MEDIA TRANSFORM
// One codec at work. What is added comes out of it converted, in the pieces that it makes.
//
public sealed unsafe class MediaTransform: IDisposable {
    // The encoder and the decoder of AAC, and the formats, as the headers of Windows have them.
    public static readonly Guid AacEncoder = new("93AF0C51-2275-45D2-A35B-F2BA21CAED00");
    public static readonly Guid AacDecoder = new("32D186A7-218F-4C75-8876-DD77273A8999");
    public static readonly Guid Pcm = new("00000001-0000-0010-8000-00AA00389B71");
    public static readonly Guid Float = new("00000003-0000-0010-8000-00AA00389B71");
    public static readonly Guid Aac = new("00001610-0000-0010-8000-00AA00389B71");

    static readonly Guid TransformInterface = new("BF94C121-5B05-4E6F-8000-BA598961414D");
    static readonly Guid Audio = new("73647561-0000-0010-8000-00AA00389B71");

    // The settings of a format.
    static readonly Guid MajorType = new("48EBA18E-F8C9-4687-BF11-0A74C9F96A8F");
    static readonly Guid Subtype = new("F7E34C9A-42E8-4714-B74B-CB29D72C35E5");
    static readonly Guid ChannelCount = new("37E48BF5-645E-4C5B-89DE-ADA9E29B696A");
    static readonly Guid SampleRate = new("5FAEEAE7-0290-4C31-9E8A-C534F68D9DBA");
    static readonly Guid AverageBytes = new("1AAB75C8-CFEF-451C-AB95-AC034B8E1731");
    static readonly Guid BlockAlignment = new("322DE230-9EEB-43BD-AB7A-FF412251541D");
    static readonly Guid SampleBits = new("F2DEB57F-40FA-4764-AA33-ED4F2D1FF669");
    static readonly Guid AllIndependent = new("C9173739-5E56-461C-B713-46FB995CB95F");
    static readonly Guid PreferSimple = new("A901AABA-E037-458A-BDF6-545BE2074042");
    static readonly Guid UserData = new("B6BC765F-4C3B-40A4-BD51-2535B66FE09D");

    // Where each method is in the table of its interface, counting those that it inherits.
    const int Release = 2;
    const int SetNumber = 21, SetId = 24, SetBytes = 26; // IMFAttributes
    const int SetTime = 36, SetDuration = 38, AddBuffer = 42; // IMFSample
    const int Lock = 3, Unlock = 4, SetLength = 6; // IMFMediaBuffer
    const int GetOutputInfo = 7, SetInputType = 15, SetOutputType = 16, SendMessage = 23,
              ProcessInput = 24, ProcessOutput = 25; // IMFTransform

    // The version of Media Foundation, and what can be told to a codec.
    const uint Version = 0x20070;
    const uint Drain = 1, BeginStreaming = 0x10000000, EndOfStream = 0x10000002,
               StartOfStream = 0x10000003;

    // What a codec answers when it has nothing to give until more is added.
    const int NeedsMore = unchecked((int)0xC00D6D72);

    // Windows counts time in these.
    const long TicksPerSecond = 10_000_000;

    readonly bool isStarted;
    readonly int outputSize;
    void* transform;

    // How many samples of each channel have been added.
    long position;

    [StructLayout(LayoutKind.Sequential)]
    struct OutputInfo {
        public uint Flags, Size, Alignment;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct OutputBuffer {
        public uint Stream;
        public void* Sample;
        public uint Status;
        public void* Events;
    }

    [DllImport("mfplat.dll")]
    static extern int MFStartup(uint version, uint flags);

    [DllImport("mfplat.dll")]
    static extern int MFShutdown();

    [DllImport("mfplat.dll")]
    static extern int MFCreateMediaType(void** type);

    [DllImport("mfplat.dll")]
    static extern int MFCreateSample(void** sample);

    [DllImport("mfplat.dll")]
    static extern int MFCreateMemoryBuffer(uint size, void** buffer);

    [DllImport("ole32.dll")]
    static extern int CoCreateInstance(Guid* codec, void* outer, uint context, Guid* wanted,
                                       void** made);


    // CONSTRUCTOR
    // Starts "codec", which turns "input" into "output". Throws if this system doesn't have it, or
    // if it can't do that.
    //
    public MediaTransform(Guid codec, MediaFormat input, MediaFormat output) {
        try {
            Check(MFStartup(Version, 0));
            isStarted = true;
            Guid wanted = TransformInterface;
            fixed(void** made = &transform) {
                Check(CoCreateInstance(&codec, null, 1, &wanted, made));
            }
            SetFormat(SetInputType, input);
            SetFormat(SetOutputType, output);
            OutputInfo info;
            Check(((delegate* unmanaged<void*, uint, OutputInfo*, int>)
                   Method(transform, GetOutputInfo))(transform, 0, &info));
            outputSize = (int)info.Size;
            Tell(BeginStreaming);
            Tell(StartOfStream);
        } catch(Exception ex) {
            Dispose();
            if(ex is DllNotFoundException or EntryPointNotFoundException or COMException) {
                throw new InvalidDataException(
                    "Windows' own AAC encoder, which an M4B needs, isn't there or doesn't work. " +
                    "The N editions of Windows only have it once the Media Feature Pack is " +
                    "installed.", ex);
            }
            throw;
        }
    }


    // ADD
    // Converts "data", which has "samples" samples of each channel, and returns whatever is ready.
    // Throws if the codec fails.
    //
    public IReadOnlyList<byte[]> Add(ReadOnlySpan<byte> data, int samples) {
        void* sample = MakeSample(data.Length, data);
        try {
            long start = position * TicksPerSecond / MixLayout.Rate;
            position += samples;
            long end = position * TicksPerSecond / MixLayout.Rate;
            Check(((delegate* unmanaged<void*, long, int>)Method(sample, SetTime))(sample, start));
            Check(((delegate* unmanaged<void*, long, int>)
                   Method(sample, SetDuration))(sample, end - start));
            Check(((delegate* unmanaged<void*, uint, void*, uint, int>)
                   Method(transform, ProcessInput))(transform, 0, sample, 0));
        } finally {
            Free(sample);
        }
        return TakeOutput();
    }


    // FINISH
    // Returns what is left once nothing more will be added. Throws if the codec fails.
    //
    public IReadOnlyList<byte[]> Finish() {
        Tell(EndOfStream);
        Tell(Drain);
        return TakeOutput();
    }

    public void Dispose() {
        Free(transform);
        transform = null;
        if(isStarted) MFShutdown();
    }


    // TAKE OUTPUT
    // Returns all that the codec has ready. Throws if it fails.
    //
    List<byte[]> TakeOutput() {
        var pieces = new List<byte[]>();
        while(true) {
            void* sample = MakeSample(outputSize, default);
            try {
                var output = new OutputBuffer { Sample = sample };
                uint status;
                int result = ((delegate* unmanaged<void*, uint, uint, OutputBuffer*, uint*, int>)
                              Method(transform, ProcessOutput))(transform, 0, 1, &output, &status);
                Free(output.Events);
                if(result == NeedsMore) return pieces;
                Check(result);
                pieces.Add(Read(sample));
            } finally {
                Free(sample);
            }
        }
    }


    // READ
    // Returns the bytes in "sample", which has one buffer. Throws if they can't be read.
    //
    static byte[] Read(void* sample) {
        const int GetBuffer = 40;
        void* buffer;
        Check(((delegate* unmanaged<void*, uint, void**, int>)
               Method(sample, GetBuffer))(sample, 0, &buffer));
        try {
            byte* start;
            uint length;
            Check(((delegate* unmanaged<void*, byte**, uint*, uint*, int>)
                   Method(buffer, Lock))(buffer, &start, null, &length));
            byte[] bytes = new ReadOnlySpan<byte>(start, (int)length).ToArray();
            ((delegate* unmanaged<void*, int>)Method(buffer, Unlock))(buffer);
            return bytes;
        } finally {
            Free(buffer);
        }
    }


    // MAKE SAMPLE
    // Returns what a codec is given or fills: a sample with room for "size" bytes, which starts
    // with "data". The caller has to free it. Throws if there is no memory.
    //
    static void* MakeSample(int size, ReadOnlySpan<byte> data) {
        void* sample = null;
        void* buffer = null;
        try {
            Check(MFCreateSample(&sample));
            Check(MFCreateMemoryBuffer((uint)size, &buffer));
            byte* start;
            Check(((delegate* unmanaged<void*, byte**, uint*, uint*, int>)
                   Method(buffer, Lock))(buffer, &start, null, null));
            data.CopyTo(new Span<byte>(start, size));
            Check(((delegate* unmanaged<void*, int>)Method(buffer, Unlock))(buffer));
            Check(((delegate* unmanaged<void*, uint, int>)
                   Method(buffer, SetLength))(buffer, (uint)data.Length));
            Check(((delegate* unmanaged<void*, void*, int>)
                   Method(sample, AddBuffer))(sample, buffer));
        } catch {
            Free(sample);
            throw;
        } finally {
            // The sample keeps it for as long as it needs it.
            Free(buffer);
        }
        return sample;
    }


    // SET FORMAT
    // Tells the codec about "format", with "method", which is for what goes in or what comes out.
    // Throws if the codec can't use it.
    //
    void SetFormat(int method, MediaFormat format) {
        void* made;
        Check(MFCreateMediaType(&made));
        void* type = made; // the functions below can only use one that nothing points to
        try {
            void SetGuid(Guid name, Guid value) {
                Check(((delegate* unmanaged<void*, Guid*, Guid*, int>)
                       Method(type, SetId))(type, &name, &value));
            }
            void Set(Guid name, int value) {
                Check(((delegate* unmanaged<void*, Guid*, uint, int>)
                       Method(type, SetNumber))(type, &name, (uint)value));
            }
            int bits = format.Kind == Float ? 32 : 16;
            SetGuid(MajorType, Audio);
            SetGuid(Subtype, format.Kind);
            Set(ChannelCount, format.Channels);
            Set(SampleRate, MixLayout.Rate);
            Set(SampleBits, bits);
            Set(AverageBytes, format.BytesPerSecond);
            if(format.Kind != Aac) {
                Set(BlockAlignment, format.Channels * bits / 8);
                // The decoder refuses a format that doesn't have these two.
                Set(AllIndependent, 1);
                Set(PreferSimple, 1);
            }
            if(format.Extra is not null) {
                Guid name = UserData;
                fixed(byte* bytes = format.Extra) {
                    Check(((delegate* unmanaged<void*, Guid*, byte*, uint, int>)
                           Method(type, SetBytes))(type, &name, bytes, (uint)format.Extra.Length));
                }
            }
            Check(((delegate* unmanaged<void*, uint, void*, uint, int>)
                   Method(transform, method))(transform, 0, type, 0));
        } finally {
            Free(type);
        }
    }


    // TELL
    // Sends "message" to the codec. Throws if it fails.
    //
    void Tell(uint message) {
        Check(((delegate* unmanaged<void*, uint, nuint, int>)
               Method(transform, SendMessage))(transform, message, 0));
    }

    // Returns the method at "place" in the table of "item".
    static void* Method(void* item, int place) => (*(void***)item)[place];

    static void Free(void* item) {
        if(item is not null) ((delegate* unmanaged<void*, uint>)Method(item, Release))(item);
    }


    // CHECK
    // Throws if "result", which Windows returned, says that something failed.
    //
    static void Check(int result) {
        if(result < 0) {
            throw new COMException($"A codec of Windows failed with 0x{result:X8}.", result);
        }
    }
}
