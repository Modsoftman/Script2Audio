// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Stands in for the player of whole scripts, so that the tests make no sound. They say how far it
// has got.

using System;

sealed class FakeMixPlayer: IMixPlayer {
    public double Position { get; set; }
    public bool HasEnded { get; set; }

    // What is playing or paused, or null.
    public MixLayout Mix { get; private set; }

    public bool IsPaused { get; private set; } = true;

    // How many times the mix was replaced while it played.
    public int Replacements { get; private set; }

    public void Play(MixLayout mix, double position) {
        (Mix, Position, IsPaused, HasEnded) = (mix, position, false, false);
    }

    public void Replace(MixLayout mix, Func<double, double> findTime) {
        (Mix, Position, HasEnded) = (mix, findTime(Position), false);
        Replacements++;
    }

    public void Pause() => IsPaused = true;

    public void Close() => (Mix, IsPaused) = (null, true);
}
