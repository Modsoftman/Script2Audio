// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// What the script scrolls in. It says when its width is about to change, while everything in it is
// still where the user last saw it, so that the window can keep it there.

using System;
using Avalonia;
using Avalonia.Controls;

public class ScriptScroller: ScrollViewer {
    double lastWidth = double.NaN;

    public event Action WidthChanging;

    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    protected override Size MeasureOverride(Size availableSize) {
        if(availableSize.Width != lastWidth) {
            lastWidth = availableSize.Width;
            WidthChanging?.Invoke();
        }
        return base.MeasureOverride(availableSize);
    }
}
