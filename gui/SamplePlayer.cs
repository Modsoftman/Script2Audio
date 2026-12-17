// SPDX-License-Identifier: MIT
//
// Plays the samples of voices, sample dialogs and sounds. Avalonia can't play sound, so this uses
// the player that is part of Windows, and elsewhere opens the sample in whatever app plays it.

using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia.Threading;

// The tests replace this, so that they make no sound. Everything in it must be called from the
// GUI's thread, because Windows only lets the thread that opened a sound control it.
public class SamplePlayer {
    string path;

    // What plays the sample if it is a WAV, or null.
    QueuePlayer queuePlayer;

    // Windows doesn't say when a sound ends, so this looks.
    DispatcherTimer timer;

    // Raised when a sample comes to its end by itself, after it has been cleared away. Another
    // app's sample never raises this.
    public event Action Finished;

    // Whether samples can be paused, repeated and stopped. Another app's can't.
    public virtual bool CanControl => OperatingSystem.IsWindows();

    // Starts playing "audio", the contents of an MP3 file or a WAV with 16-bit samples, in place of
    // anything that is playing. If "loop" is true it has to be a WAV, and repeats, for "seconds" in
    // total, or until Stop if that is null. Throws an IOException if it can't be played.
    public virtual void Play(byte[] audio, bool loop = false, double? seconds = null) {
        Stop();
        bool isWav = SoundSampler.IsWav(audio);
        if(isWav && OperatingSystem.IsWindows()) {
            queuePlayer = new QueuePlayer(new SoundQueue(audio, loop, seconds));
            StartTimer();
            return;
        }
        string extension = isWav ? "wav" : "mp3";
        path = Path.Combine(Path.GetTempPath(), $"script2audio-{Guid.NewGuid():N}.{extension}");
        File.WriteAllBytes(path, audio);
        if(OperatingSystem.IsWindows()) {
            Send($"open \"{path}\" type mpegvideo alias sample");
            Send("play sample");
            StartTimer();
            return;
        }
        try {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        } catch(Exception ex) when(ex is not IOException) {
            throw new IOException($"No app could play the sample. {ex.Message}", ex);
        }
    }

    void StartTimer() {
        timer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(30),
                                      DispatcherPriority.Normal, (_, _) => CheckForEnd());
        timer.Start();
    }

    // Holds the sample where it is, until Resume. Throws an IOException if it can't.
    public virtual void Pause() {
        if(queuePlayer is null) {
            Send("pause sample");
        } else {
            queuePlayer.Pause();
        }
        timer.Stop();
    }

    // Goes on from where Pause held the sample. Throws an IOException if it can't.
    public virtual void Resume() {
        if(queuePlayer is null) {
            Send("resume sample");
        } else {
            queuePlayer.Resume();
        }
        timer.Start();
    }

    // Stops the sample, if one is playing or paused, and deletes its file.
    public virtual void Stop() {
        timer?.Stop();
        queuePlayer?.Dispose();
        queuePlayer = null;
        if(path is null) return;
        if(OperatingSystem.IsWindows()) mciSendString("close sample", null, 0, 0);
        try {
            File.Delete(path);
        } catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException) {
            // It is in the temporary folder, so it does no harm there.
        }
        path = null;
    }

    void CheckForEnd() {
        if(!(queuePlayer?.HasEnded ?? Mode() == "stopped")) return;
        Stop();
        RaiseFinished();
    }

    protected void RaiseFinished() => Finished?.Invoke();

    // Returns what Windows says the sample is doing, such as "playing".
    static string Mode() {
        var reply = new char[64];
        mciSendString("status sample mode", reply, reply.Length, 0);
        return new string(reply).TrimEnd('\0');
    }

    static void Send(string command) {
        int error = mciSendString(command, null, 0, 0);
        if(error != 0) throw new IOException($"Windows couldn't play the sample (error {error}).");
    }

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern int mciSendString(string command, [Out] char[] reply, int replyLength,
                                    nint window);
}
