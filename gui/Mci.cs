// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The player that is part of Windows, which takes commands as text. SamplePlayer and MixPlayer use
// it for MP3s. Only the thread that opened a file can control it.

using System.IO;
using System.Runtime.InteropServices;

static class Mci {
    // Does what "command" says. Throws an IOException if it can't.
    public static void Send(string command) {
        int error = mciSendString(command, null, 0, 0);
        if(error != 0) throw new IOException($"Windows couldn't play the audio (error {error}).");
    }

    // Returns the answer to "command", such as "playing", which is empty if it can't be done.
    public static string Ask(string command) {
        var reply = new char[64];
        mciSendString(command, reply, reply.Length, 0);
        return new string(reply).TrimEnd('\0');
    }

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern int mciSendString(string command, [Out] char[] reply, int replyLength,
                                    nint window);
}
