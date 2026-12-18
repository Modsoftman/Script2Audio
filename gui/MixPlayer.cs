// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Plays the audio of the whole script, from any place in it. Mixes can only be made on Windows, so
// this only has to work there.

using System;
using System.Globalization;

// Everything in this must be called from the GUI's thread, as for SamplePlayer.
public sealed class MixPlayer: IMixPlayer {
    // The file that is open, or null.
    string opened;

    public double Position =>
        int.TryParse(Mci.Ask("status mix position"), CultureInfo.InvariantCulture, out int time)
            ? time / 1000.0 : 0;

    public bool HasEnded => Mci.Ask("status mix mode") == "stopped";

    public void Play(string path, double position) {
        if(path != opened) {
            Close();
            Mci.Send($"open \"{path}\" type mpegvideo alias mix");
            opened = path;
            Mci.Send("set mix time format milliseconds");
        }
        int time = (int)Math.Round(position * 1000);
        Mci.Send(string.Create(CultureInfo.InvariantCulture, $"play mix from {time}"));
    }

    public void Pause() {
        if(opened is not null) Mci.Send("pause mix");
    }

    public void Close() {
        if(opened is not null) Mci.Ask("close mix");
        opened = null;
    }
}
