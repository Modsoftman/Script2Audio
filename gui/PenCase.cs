// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Keeps the pens that a control draws with. It would otherwise make the same ones again each time
// that it is drawn, which is many times a second while something plays.

using System.Collections.Generic;
using Avalonia.Media;

public class PenCase {
    static readonly DashStyle Dashes = new([3, 3], 0);

    readonly Dictionary<(IBrush, double, bool, bool), Pen> pens = [];

    // Returns the pen of that kind. The theme has other brushes, and so other pens.
    public Pen Get(IBrush brush, double thickness, bool isRound = false, bool isDashed = false) {
        var kind = (brush, thickness, isRound, isDashed);
        if(pens.TryGetValue(kind, out Pen pen)) return pen;
        pen = new Pen(brush, thickness, isDashed ? Dashes : null,
                      isRound ? PenLineCap.Round : PenLineCap.Flat,
                      isRound ? PenLineJoin.Round : PenLineJoin.Miter);
        pens.Add(kind, pen);
        return pen;
    }
}
