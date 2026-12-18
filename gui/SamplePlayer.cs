// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Plays the samples of voices, sample dialogs and sounds. Avalonia can't play sound, so this uses
// the player that is part of Windows, and elsewhere opens the sample in whatever app plays it.

using System;
using System.Diagnostics;
using System.IO;
using Avalonia.Threading;

// The tests replace this, so that they make no sound. Everything in it must be called from the
// GUI's thread, because Windows only lets the thread that opened a sound control it.
public class SamplePlayer {
    string path;

    // What the sample is if it is a WAV, or null, and what plays that. There is no player after
    // Rewind during a pause.
    SoundQueue queue;
    QueuePlayer queuePlayer;

    // Windows doesn't say when a sound ends, so this looks.
    DispatcherTimer timer;

    // Whether a sample starts again when it comes to its end, until this is changed.
    public bool IsLooping { get; set; }

    // Raised when a sample comes to its end by itself, after it has been cleared away. Another
    // app's sample never raises this.
    public event Action Finished;

    // Whether samples can be paused, repeated and stopped. Another app's can't.
    public virtual bool CanControl => OperatingSystem.IsWindows();

    // How many seconds of the sample have been played since its start, or null if that isn't known.
    // It only is for a WAV, on Windows.
    public virtual double? Position =>
        queue is null ? null : queuePlayer is null ? 0 : queuePlayer.Position;

    // Starts playing "audio", the contents of an MP3 file or a WAV with 16-bit samples, in place of
    // anything that is playing. If "loop" is true it has to be a WAV, and repeats, for "seconds" in
    // total, or until Stop if that is null. Throws an IOException if it can't be played.
    public virtual void Play(byte[] audio, bool loop = false, double? seconds = null) {
        Stop();
        bool isWav = SoundSampler.IsWav(audio);
        if(isWav && OperatingSystem.IsWindows()) {
            queue = new SoundQueue(audio, loop, seconds);
            queuePlayer = new QueuePlayer(queue);
            StartTimer();
            return;
        }
        string extension = isWav ? "wav" : "mp3";
        path = Path.Combine(Path.GetTempPath(), $"script2audio-{Guid.NewGuid():N}.{extension}");
        File.WriteAllBytes(path, audio);
        if(OperatingSystem.IsWindows()) {
            Mci.Send($"open \"{path}\" type mpegvideo alias sample");
            Mci.Send("play sample");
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
        if(queue is null) {
            Mci.Send("pause sample");
        } else {
            queuePlayer.Pause();
        }
        timer.Stop();
    }

    // Goes on from where Pause held the sample. Throws an IOException if it can't.
    public virtual void Resume() {
        if(queue is null) {
            Mci.Send("play sample"); // "resume" wouldn't do after Rewind
        } else if(queuePlayer is null) {
            queuePlayer = new QueuePlayer(queue);
        } else {
            queuePlayer.Resume();
        }
        timer.Start();
    }

    // Goes back to the start of the sample, which has been started. If it is paused, it stays so.
    // Throws an IOException if it can't.
    public virtual void Rewind() {
        bool isPlaying = timer.IsEnabled;
        if(queue is null) {
            Mci.Send("seek sample to start");
            if(isPlaying) Mci.Send("play sample");
            return;
        }
        queuePlayer?.Dispose();
        queuePlayer = null;
        if(isPlaying) queuePlayer = new QueuePlayer(queue);
    }

    // Stops the sample, if one is playing or paused, and deletes its file.
    public virtual void Stop() {
        timer?.Stop();
        queuePlayer?.Dispose();
        (queue, queuePlayer) = (null, null);
        if(path is null) return;
        if(OperatingSystem.IsWindows()) Mci.Ask("close sample");
        try {
            File.Delete(path);
        } catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException) {
            // It is in the temporary folder, so it does no harm there.
        }
        path = null;
    }

    void CheckForEnd() {
        if(queuePlayer?.HasEnded ?? Mci.Ask("status sample mode") == "stopped") End();
    }

    // Does what has to happen at the end of the sample.
    protected void End() {
        try {
            if(IsLooping) {
                Rewind();
                return;
            }
        } catch(IOException) {
            // It can't be played any more, so this is the end of it after all.
        }
        Stop();
        Finished?.Invoke();
    }
}
