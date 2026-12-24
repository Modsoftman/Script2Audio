// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for the trail of places that Back, Forward and Recent Places go to.

using Xunit;

public class PlaceTrailTests {
    readonly ScriptDocument document = new();
    readonly PlaceTrail trail;

    public PlaceTrailTests() {
        document.Title = "Title";
        for(int i = 0; i < 100; i++) {
            document.Entries.Add(new ScriptEntry(document, $"Line {i:00}"));
        }
        trail = new PlaceTrail(document);
    }

    HistoryPlace At(int entry, int position = 0) => new(document.Entries[entry], position);

    // Goes to each of "entries" in turn, as clicking them does.
    void Click(params int[] entries) {
        foreach(int entry in entries) trail.Move(null, At(entry), false);
    }

    [Fact]
    public void GoesBackAndForwardToTheSamePosition() {
        Click(50);
        // The cursor was moved before leaving.
        trail.Move(At(50, 4), new HistoryPlace(null, 0), false);

        Assert.Equal(At(50, 4), trail.GoBack(false));
        Assert.Null(trail.FindBack(false));
        Assert.Equal(new HistoryPlace(null, 0), trail.GoForward());
        Assert.Null(trail.FindForward());
    }

    [Fact]
    public void KeepsOnlyTheEndsOfWhatIsPassedThrough() {
        Click(5);
        for(int i = 5; i < 80; i++) trail.Move(At(i, 2), At(i + 1), true);
        trail.Move(At(80), At(30), false);

        Assert.Equal(At(80), trail.GoBack(false));
        Assert.Equal(At(5, 2), trail.GoBack(false));
        Assert.Null(trail.FindBack(false));
    }

    [Fact]
    public void SkipsAnEntryWhileItIsDeleted() {
        Click(10, 50, 90);
        ScriptEntry entry = document.Entries[50];
        document.Entries.RemoveAt(50);
        Assert.Equal(At(10), trail.FindBack(false));

        document.Entries.Insert(50, entry);
        Assert.Equal(At(50), trail.FindBack(false));
    }
}
