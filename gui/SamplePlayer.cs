// SPDX-License-Identifier: MIT
//
// Plays the samples of voices, and sample dialogs. Avalonia can't play sound, so this uses the
// player that is part of Windows, and elsewhere opens the sample in whatever app plays MP3 files.

using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

// The tests replace this, so that they make no sound.
public class SamplePlayer {
    string path;

    // Starts playing "mp3", the contents of a file, in place of anything that is playing. Throws
    // an IOException if it can't be played. This and Stop must be called from the same thread,
    // because Windows only lets the thread that opened a sound control it.
    public virtual void Play(byte[] mp3) {
        Stop();
        path = Path.Combine(Path.GetTempPath(), $"script2audio-{Guid.NewGuid():N}.mp3");
        File.WriteAllBytes(path, mp3);
        if(OperatingSystem.IsWindows()) {
            Send($"open \"{path}\" type mpegvideo alias sample");
            Send("play sample");
            return;
        }
        try {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        } catch(Exception ex) when(ex is not IOException) {
            throw new IOException($"No app could play the sample. {ex.Message}", ex);
        }
    }

    // Stops the sample, if one is playing, and deletes its file.
    public virtual void Stop() {
        if(path is null) return;
        if(OperatingSystem.IsWindows()) mciSendString("close sample", null, 0, 0);
        try {
            File.Delete(path);
        } catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException) {
            // It is in the temporary folder, so it does no harm there.
        }
        path = null;
    }

    static void Send(string command) {
        int error = mciSendString(command, null, 0, 0);
        if(error != 0) throw new IOException($"Windows couldn't play the sample (error {error}).");
    }

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern int mciSendString(string command, char[] reply, int replyLength, nint window);
}
