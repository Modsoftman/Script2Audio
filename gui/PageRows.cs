// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Finds the rows of the main window that are on screen, for what is drawn over them. It looks at
// few others, so that a long script is as fast as a short one.

using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;

public static class PageRows {
    // Returns the rows of the lists that are on screen. The lists are in order, and the last is the
    // long one of the script.
    public static IEnumerable<Control> FindShown(ScrollViewer scroller,
                                                 IReadOnlyList<ItemsControl> lists) {
        foreach(ItemsControl list in lists) {
            int count = list.ItemCount;
            for(int i = FindFirstRow(scroller, list, count); i < count; i++) {
                Control row = list.ContainerFromIndex(i);
                if(row is null) continue;
                if(TopOf(scroller, row) > scroller.Viewport.Height) break;
                yield return row;
            }
        }
    }

    // Returns the index of the first of the "count" rows that can be seen, or "count" if there is
    // none. They are in order from the top of the page down.
    static int FindFirstRow(ScrollViewer scroller, ItemsControl list, int count) {
        int first = 0, end = count;
        while(first < end) {
            int middle = (first + end) / 2;
            Control row = list.ContainerFromIndex(middle);
            if(row is not null && TopOf(scroller, row) + row.Bounds.Height < 0) {
                first = middle + 1;
            } else {
                end = middle;
            }
        }
        return first;
    }

    // Returns how far the top of the row is below the top of what can be seen of the page.
    static double TopOf(ScrollViewer scroller, Control row) =>
        row.TranslatePoint(default, scroller)?.Y ?? 0;
}
