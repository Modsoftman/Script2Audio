// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Stands in for the player of whole scripts, so that the tests make no sound. They say how far it
// has got.

sealed class FakeMixPlayer: IMixPlayer {
    public double Position { get; set; }
    public bool HasEnded { get; set; }

    // The file that is open, or null.
    public string Path { get; private set; }

    public bool IsPaused { get; private set; } = true;

    public void Play(string path, double position) {
        (Path, Position, IsPaused, HasEnded) = (path, position, false, false);
    }

    public void Pause() => IsPaused = true;

    public void Close() => (Path, IsPaused) = (null, true);
}
