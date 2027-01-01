// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Writes a rhythm on one staff line, as sheet music for drums has it, for the dialog for tapping
// one. Each note is where it starts in time, and not where a printer would put it.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Media;

// "pens" keeps the pens from one time to the next, and "quiet" is for the rests. "y" is how far
// down the staff line is, and "tip" where the stems end. "findX" returns how far from the left a
// place is.
public class RhythmStaff(DrawingContext context, PenCase pens, IBrush ink, IBrush quiet, double y,
                         double tip, Func<double, double> findX) {
    // Half the width and the height of the head of a note, how long its stem is, how thick a beam
    // is, how far it is from one to the next, and the size of the 3 of triplets.
    public const double HeadWidth = 6.5, HeadHeight = 4.5, StemLength = 40;
    const double BeamHeight = 4, BeamGap = 7, ThreeSize = 11;

    // How much room the 3 needs over the stems.
    public const double ThreeRoom = ThreeSize * 1.4;

    // How far after its start a rest is, as it would be on a line of the grid otherwise.
    const double RestAfter = 13;

    readonly double size = TextSizes.Growth;
    readonly Pen pen = pens.Get(ink, 1.5 * TextSizes.Growth);


    // DRAW
    // "bar" is how long a bar is, and "beamLength" how much of it a beam can join, in quarter
    // notes.
    //
    public void Draw(IReadOnlyList<WrittenNote> written, double bar, double beamLength) {
        foreach(WrittenNote one in written) {
            if(one.IsRest) DrawRest(one); else DrawNote(one);
        }
        for(int i = 0; i + 1 < written.Count; i++) {
            if(written[i].IsTied) DrawTie(written[i], written[i + 1]);
        }
        var beams = new List<(int First, int Last)>();
        for(int first = 0; first < written.Count;) {
            int last = first;
            while(last + 1 < written.Count && AreJoined(last, last + 1)) last++;
            if(!written[first].IsRest) DrawBeams(written, first, last);
            beams.Add((first, last));
            first = last + 1;
        }
        DrawThrees(written, beams);

        bool AreJoined(int one, int next) {
            return HasFlags(written[one]) && HasFlags(written[next]) &&
                   FindGroup(one) == FindGroup(next);
        }

        (double, double) FindGroup(int one) {
            double at = written[one].Start.ToDouble() + 1e-9;
            return (Math.Floor(at / bar), Math.Floor(at % bar / beamLength));
        }

        static bool HasFlags(WrittenNote one) => !one.IsRest && one.Sign.Flags > 0;
    }

    // Draws a note whose key is still down, as a dot with a tail up to where the time is.
    public void DrawHeld(double start, double end, IBrush brush) {
        double left = findX(start), right = Math.Max(left, findX(end));
        context.DrawLine(pens.Get(brush, 5 * size, isRound: true), new Point(left, y),
                         new Point(right, y));
        context.DrawEllipse(brush, null, new Point(left, y), HeadWidth * size, HeadWidth * size);
    }

    void DrawNote(WrittenNote note) {
        NoteSign sign = note.Sign;
        double x = findX(note.Start.ToDouble());
        double width = HeadWidth * size, height = HeadHeight * size;
        // Heads lean a little.
        using(context.PushTransform(Matrix.CreateTranslation(-x, -y) *
                                    Matrix.CreateRotation(-0.35) *
                                    Matrix.CreateTranslation(x, y))) {
            context.DrawEllipse(sign.IsHollow ? null : ink, pen, new Point(x, y), width - 1,
                                height - 0.5);
        }
        if(sign.Dots > 0) DrawDot(x + width + 5 * size, ink);
        if(!sign.HasStem) return;
        context.DrawLine(pen, new Point(FindStem(note), y - 1), new Point(FindStem(note), tip));
    }

    void DrawDot(double x, IBrush brush) => context.DrawEllipse(
        brush, null, new Point(x, y - HeadHeight * size), 1.8 * size, 1.8 * size);

    double FindStem(WrittenNote note) => findX(note.Start.ToDouble()) + HeadWidth * size - 1;

    // A short one is in the middle of its time.
    double FindRest(WrittenNote rest) {
        double left = findX(rest.Start.ToDouble()), right = findX(rest.End.ToDouble());
        return Math.Min(left + RestAfter * size, (left + right) / 2);
    }

    void DrawRest(WrittenNote rest) {
        NoteSign sign = rest.Sign;
        double x = FindRest(rest);
        if(sign.Dots > 0) DrawDot(x + 11 * size, quiet);
        if(sign.IsHollow) {
            // A whole one hangs from the line, and a half one lies on it.
            double height = 5 * size, half = 6.5 * size;
            context.FillRectangle(quiet, new Rect(x - half, sign.HasStem ? y - height : y, 2 * half,
                                                height));
            return;
        }
        var shape = new StreamGeometry();
        using(StreamGeometryContext path = shape.Open()) {
            if(sign.Flags == 0) {
                path.BeginFigure(At(-3, -11), false);
                path.LineTo(At(3.5, -3.5));
                path.CubicBezierTo(At(-1, 0), At(-1, 1), At(3.8, 6));
                path.CubicBezierTo(At(-1.5, 3.5), At(-5, 6.5), At(0, 11));
                path.EndFigure(false);
            } else {
                // The hooks go down along a slanting stem.
                double top = -3 - 3 * sign.Flags, bottom = 5 + 3 * sign.Flags;
                path.BeginFigure(At(4, top), false);
                path.LineTo(At(4 - (bottom - top) * Slant, bottom));
                path.EndFigure(false);
                for(int flag = 0; flag < sign.Flags; flag++) {
                    double down = top + 6 * flag, right = 4 - 6 * flag * Slant;
                    path.BeginFigure(At(right - 7.5, down + 1), false);
                    path.QuadraticBezierTo(At(right - 3, down + 4.5), At(right, down));
                    path.EndFigure(false);
                    context.DrawEllipse(quiet, null, At(right - 7, down + 0.5), 2.2 * size,
                                        2.2 * size);
                }
            }
        }
        double thick = sign.Flags == 0 ? 2.4 : 1.6;
        context.DrawGeometry(null, pens.Get(quiet, thick * size, isRound: true), shape);

        Point At(double right, double down) => new(x + right * size, y + down * size);
    }

    const double Slant = 0.28;

    // Under the heads, as the stems are over them.
    void DrawTie(WrittenNote note, WrittenNote next) {
        double left = findX(note.Start.ToDouble()) + 3 * size, down = y + (HeadHeight + 2) * size;
        double right = findX(next.Start.ToDouble()) - 3 * size, middle = (left + right) / 2;
        var arc = new StreamGeometry();
        using(StreamGeometryContext path = arc.Open()) {
            path.BeginFigure(new Point(left, down), false);
            path.QuadraticBezierTo(new Point(middle, down + 9 * size), new Point(right, down));
            path.EndFigure(false);
        }
        context.DrawGeometry(null, pen, arc);
    }

    // Draws the flags of one note, or the beams of several.
    void DrawBeams(IReadOnlyList<WrittenNote> written, int first, int last) {
        double gap = BeamGap * size, stub = HeadWidth * size;
        if(first == last) {
            for(int flag = 0; flag < written[first].Sign.Flags; flag++) {
                double x = FindStem(written[first]), down = tip + flag * gap;
                context.DrawLine(pens.Get(ink, 2.2 * size), new Point(x, down),
                                 new Point(x + 1.2 * stub, down + 2 * gap));
            }
            return;
        }
        int most = written.Skip(first).Take(last - first + 1).Max(note => note.Sign.Flags);
        for(int level = 0; level < most; level++) {
            for(int i = first; i <= last; i++) {
                if(!Has(i, level)) continue;
                double x = FindStem(written[i]);
                if(Has(i + 1, level)) {
                    DrawBeam(x, FindStem(written[i + 1]), level);
                } else if(!Has(i - 1, level)) {
                    // None beside it has as many, so it only gets a short one.
                    if(i > first) DrawBeam(x - stub, x, level); else DrawBeam(x, x + stub, level);
                }
            }
        }

        bool Has(int i, int level) =>
            i >= first && i <= last && written[i].Sign.Flags > level;

        void DrawBeam(double from, double to, int level) => context.FillRectangle(
            ink, new Rect(from - 0.75 * size, tip + level * gap, to - from + 1.5 * size,
                          BeamHeight * size));
    }

    // Draws a 3 over the triplets that fill up whole beats together, with a bracket if there isn't
    // one beam that joins exactly them.
    void DrawThrees(IReadOnlyList<WrittenNote> written, List<(int First, int Last)> beams) {
        for(int first = 0; first < written.Count; first++) {
            if(written[first].Sign.Tuplet != 3) continue;
            int last = first;
            while(!written[last].End.Bottom.IsOne && last + 1 < written.Count &&
                  written[last + 1].Sign.Tuplet == 3) {
                last++;
            }
            var three = new FormattedText("3", CultureInfo.InvariantCulture,
                                          FlowDirection.LeftToRight, Typeface.Default,
                                          ThreeSize * size, ink);
            double left = FindSide(written[first]), right = FindSide(written[last]);
            double middle = (left + right) / 2, top = tip - three.Height;
            context.DrawText(three, new Point(middle - three.Width / 2, top));
            if(first < last && !beams.Contains((first, last))) {
                double line = tip - three.Height / 2, room = three.Width / 2 + 3 * size;
                Pen thin = pens.Get(ink, size);
                (left, right) = (left - 4 * size, right + 4 * size);
                context.DrawLine(thin, new Point(left, line), new Point(middle - room, line));
                context.DrawLine(thin, new Point(middle + room, line), new Point(right, line));
                context.DrawLine(thin, new Point(left, line), new Point(left, line + 4 * size));
                context.DrawLine(thin, new Point(right, line), new Point(right, line + 4 * size));
            }
            first = last;
        }

        double FindSide(WrittenNote one) => one.IsRest ? FindRest(one) : FindStem(one);
    }
}
