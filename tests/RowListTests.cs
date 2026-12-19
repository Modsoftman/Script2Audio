// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests that the rows of a long script follow its changes, also while only some have been added.

using System;
using System.Collections.ObjectModel;
using System.Linq;
using Xunit;

public class RowListTests {
    [Fact]
    public void AddsALittleAtATime() {
        var rows = new RowList<int>(new ObservableCollection<int>(Enumerable.Range(0, 10)));
        Assert.Equal((false, 0), (rows.IsComplete, rows.Progress));
        rows.Grow(4);
        Assert.Equal([0, 1, 2, 3], rows);
        Assert.Equal((false, 0.4), (rows.IsComplete, rows.Progress));
        rows.GrowTo(2);
        Assert.Equal(4, rows.Count);
        rows.GrowTo(7);
        Assert.Equal(7, rows.Count);
        rows.Grow(4);
        Assert.Equal(Enumerable.Range(0, 10), rows);
        Assert.Equal((true, 1), (rows.IsComplete, rows.Progress));
    }

    [Fact]
    public void AnEmptyListIsComplete() {
        var source = new ObservableCollection<int>();
        var rows = new RowList<int>(source);
        Assert.Equal((true, 1), (rows.IsComplete, rows.Progress));
        source.Add(5);
        Assert.Equal([5], rows);
        source.Clear();
        Assert.Empty(rows);
        Assert.True(rows.IsComplete);
    }

    // Whatever is changed, and whenever, the rows are the start of the list, and all of it once
    // they have all been added.
    [Fact]
    public void FollowsEveryChange() {
        var random = new Random(1);
        for(int run = 0; run < 300; run++) {
            var source = new ObservableCollection<int>(Enumerable.Range(0, random.Next(12)));
            var rows = new RowList<int>(source);
            bool wasComplete = rows.IsComplete;
            for(int next = 100; next < 140; next++) {
                int count = source.Count;
                switch(random.Next(6)) {
                    case 0:
                    case 1:
                        source.Insert(random.Next(count + 1), next);
                        break;
                    case 2 when count > 0:
                        source.RemoveAt(random.Next(count));
                        break;
                    case 3 when count > 0:
                        source[random.Next(count)] = next;
                        break;
                    case 4 when count > 0:
                        source.Move(random.Next(count), random.Next(count));
                        break;
                    case 5:
                        rows.Grow(random.Next(3));
                        break;
                }
                Assert.Equal(source.Take(rows.Count), rows);
                Assert.Equal(rows.Count == source.Count, rows.IsComplete);
                Assert.True(rows.IsComplete || !wasComplete);
                wasComplete = rows.IsComplete;
            }
        }
    }
}
