// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Sends samples to the speakers with SDL, which works the same on every system, and goes on with
// another device if the one that it uses is taken away.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SDL;

// It starts paused. Everything throws an IOException if there is no device, or it doesn't work.
public sealed unsafe class AudioOutput: IDisposable {
    // Held while a device is opened, as SDL can only be started by one thread at a time.
    static readonly Lock Opening = new();

    readonly int frameSize;
    readonly SDL_AudioStream* stream;

    // How many samples of each channel it has been given.
    long added;

    // How many samples of each channel the device takes at once. Those can still be heard after
    // they have been taken.
    readonly int taken;

    // Takes samples from -1 to 1, with "channels" channels and "rate" samples a second of each.
    public AudioOutput(int channels, int rate) {
        frameSize = channels * sizeof(float);
        var format = new SDL_AudioSpec {
            format = SDL3.SDL_AUDIO_F32, channels = channels, freq = rate,
        };
        lock(Opening) {
            Check(SDL3.SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO));
            stream = SDL3.SDL_OpenAudioDeviceStream(SDL3.SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, &format,
                                                    null, 0);
            Check(stream is not null);
        }
        SDL_AudioSpec device;
        int size = 0;
        if(SDL3.SDL_GetAudioDeviceFormat(SDL3.SDL_GetAudioStreamDevice(stream), &device, &size)) {
            taken = (int)((long)size * rate / Math.Max(1, device.freq));
        }
    }

    // Opens a device once in the background, without a sound. The first time takes more than a
    // second, and the first sound that the user plays would otherwise be that late.
    public static Task PrepareAsync() => Task.Run(() => {
        try {
            new AudioOutput(MixPlayer.Channels, MixLayout.Rate).Dispose();
        } catch(IOException) {
            // The user is told when they play something.
        }
    });

    // How many samples of each channel haven't been taken by the device yet.
    public long Queued => Math.Max(0, SDL3.SDL_GetAudioStreamQueued(stream) / frameSize);

    // How many samples of each channel have been heard since the start, or since Clear.
    public long Played => Math.Max(0, added - Queued - taken);

    public void Add(ReadOnlySpan<float> samples) {
        fixed(float* first = samples) {
            Check(SDL3.SDL_PutAudioStreamData(stream, (nint)first,
                                              samples.Length * sizeof(float)));
        }
        added += samples.Length * sizeof(float) / frameSize;
    }

    // Says that nothing more is coming for now. A device with another rate would otherwise never
    // take the last few samples, as it waits for those that follow.
    public void Finish() => Check(SDL3.SDL_FlushAudioStream(stream));

    // Forgets whatever hasn't been played.
    public void Clear() {
        Check(SDL3.SDL_ClearAudioStream(stream));
        added = 0;
    }

    public void Pause() => Check(SDL3.SDL_PauseAudioStreamDevice(stream));

    public void Resume() => Check(SDL3.SDL_ResumeAudioStreamDevice(stream));

    public void Dispose() => SDL3.SDL_DestroyAudioStream(stream);

    static void Check(bool isRight) {
        if(isRight) return;
        throw new IOException($"The sound can't be played ({SDL3.SDL_GetError()}).");
    }
}
