// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Paints the visible columns of the score. Bravura uses four spaces to the em, with each
// music sign on the baseline where it belongs on the staff.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Media;

public partial class ScoreView {
    static readonly Typeface Music = new("avares://script2audio-gui/Bravura.otf#Bravura");
    readonly Dictionary<(string, IBrush, double, bool), FormattedText> letters = [];
    PenCase pens = new();

    double Left => across.Value;
    double Right => Left + across.ViewportSize;
    static string StaffName(ScoreRow row) =>
        char.ToUpperInvariant(row.Staff.Instrument[0]) + row.Staff.Instrument[1..];

    PlacedBar Here(ScoreRow row) =>
        row.Bars.LastOrDefault(b => b.X <= Left) ?? row.Bars.FirstOrDefault();

    void Draw(DrawingContext ctx) {
        ctx.FillRectangle(Background, new Rect(paper.Bounds.Size));
        if(layout is null) return;
        if(layout.Rows.Count == 0) {
            Text(ctx, "All staves are hidden", 2, 2, QuietBrush);
            return;
        }
        double offset = top - down.Value;
        using(ctx.PushTransform(Matrix.CreateTranslation(0, offset * space))) {
            DrawNames(ctx);
            double x = margin * space;
            if(x >= paper.Bounds.Width) return;
            var music = new Rect(x, -offset * space, paper.Bounds.Width - x, paper.Bounds.Height);
            using(ctx.PushClip(music)) {
                using(Translate(ctx, margin - Left, 0)) {
                    DrawMusic(ctx, false);
                    if(loop && Right > layout.Width + 1) {
                        using(Translate(ctx, layout.Width + 1, 0)) DrawMusic(ctx, true);
                    }
                }
            }
        }
    }

    void DrawNames(DrawingContext ctx) {
        double left = margin - 6.3 - layout.KeyWidth;
        // Pick up a change as the bar line passes the margin. A new clef is just before
        // that line, a new signature just after it.
        PlacedKey key = layout.Keys.LastOrDefault(k => k.X - 1 <= Left);
        ScoreRow firstFree = layout.Rows.FirstOrDefault(row => row.Staff.IsFree);
        if(firstFree is not null) {
            ScoreRow last = layout.Rows.LastOrDefault(row => !row.Staff.IsFree);
            double y = layout.FreeHeading;
            string label = "Free timing" + (score.Seed is int seed ? $", seed={seed}" : "");
            Text(ctx, label, 0.6, y, QuietBrush);
            if(last is not null) Line(ctx, 0.6, y - 1.2, Right - Left + margin, y - 1.2, LineBrush);
        }
        foreach(var group in layout.Rows.GroupBy(row => row.Staff.Group)) {
            ScoreRow first = group.First(), last = group.Last();
            double y = (first.Centre + last.Centre) / 2;
            Text(ctx, StaffName(first), left - 1.7, y, InkBrush, 1.4, align: 1);
            if(first != last) {
                double a = first.Centre - 2, b = last.Centre + 2;
                Line(ctx, left, a, left, b, InkBrush, 0.14);
                if(first.Staff.Name.Contains(", upper")) {
                    Brace(ctx, left - 0.25, a, b);
                } else {
                    Line(ctx, left - 0.5, a, left - 0.5, b, InkBrush, 0.4);
                    Line(ctx, left - 0.6, a, left, a, InkBrush, 0.2);
                    Line(ctx, left - 0.6, b, left, b, InkBrush, 0.2);
                }
            }
            foreach(ScoreRow row in group) {
                double mid = row.Centre;
                Staff(ctx, left, margin, mid);
                ScoreClef clef = row.Clefs.LastOrDefault(c => c.BarX <= Left)?.Clef
                                 ?? row.Staff.Clef;
                DrawClef(ctx, clef, left + 1.75, mid, InkBrush, 4);
                if(key is not null && clef != ScoreClef.Drums) {
                    DrawKey(ctx, clef, key, left + 3.8, mid, InkBrush, false);
                }
                if(!row.Staff.IsFree) Signature(ctx, Here(row)?.Bar, margin - 1.45, mid);
            }
        }
    }

    void DrawClef(DrawingContext ctx, ScoreClef clef, double x, double y, IBrush ink, double em) {
        (int glyph, double dy) = clef switch {
            ScoreClef.Treble8 => (0xE052, 1),
            ScoreClef.Bass    => (0xE062, -1),
            ScoreClef.Bass8   => (0xE064, -1),
            ScoreClef.Alto    => (0xE05C, 0),
            ScoreClef.Tenor   => (0xE05C, -1),
            ScoreClef.Drums   => (0xE069, 0),
            _                 => (0xE050, 1),
        };
        Symbol(ctx, glyph, x, y + dy, ink, em);
    }

    void Staff(DrawingContext ctx, double from, double to, double y) {
        for(int i = -2; i <= 2; i++) Line(ctx, from, y + i, to, y + i, QuietBrush, 0.085);
    }

    // The order of sharps and flats is the same in each clef, but the octaves are
    // conventional. A small 8 on a clef doesn't move them.
    void DrawKey(DrawingContext ctx, ScoreClef clef, PlacedKey key, double x, double y,
                 IBrush ink, bool change) {
        if(key.Key.Inferred) ink = QuietBrush;
        int offset = clef switch {
            ScoreClef.Bass or ScoreClef.Bass8 => 2,
            ScoreClef.Alto                     => 1,
            ScoreClef.Tenor                    => -1,
            _                                  => 0,
        };
        double width = change ? key.Width - 1 : layout.KeyWidth;
        double centre = x + (width - ScoreLayout.KeySpacing) / 2;
        if(key.Label.Length > 0) Text(ctx, key.Label, centre, y - 4.9, ink, 1.25, 0.5);
        x += (width - key.SignsWidth(change)) / 2;
        if(change) {
            Draw(key.Cancel, key.Skip, 0xE261);
            x += key.Gap;
        }
        int fifths = key.Key.Signature.Fifths;
        Draw(fifths, 0, fifths < 0 ? 0xE260 : 0xE262);

        void Draw(int count, int skip, int glyph) {
            ReadOnlySpan<int> steps = count < 0 ? [4, 7, 3, 6, 2, 5, 1] : [8, 5, 9, 6, 3, 7, 4];
            for(int i = skip; i < Math.Abs(count); i++) {
                // In tenor the F and G sharps go an octave lower.
                bool lower = clef == ScoreClef.Tenor && count > 0 && i is 0 or 2;
                int step = steps[i] - offset - (lower ? 7 : 0);
                Symbol(ctx, glyph, x, y + (4 - step) / 2.0, ink);
                x += ScoreLayout.KeySpacing;
            }
        }
    }

    void Signature(DrawingContext ctx, ScoreBar bar, double x, double y) {
        Meter meter = bar?.Meter ?? Meter.Common;
        IBrush ink = bar?.IsImplicit != false ? QuietBrush : InkBrush;
        Number(meter.Beats, y - 1);
        Number(meter.Unit, y + 1);

        void Number(int n, double at) {
            string digits = n.ToString(CultureInfo.InvariantCulture);
            for(int i = 0; i < digits.Length; i++) {
                Symbol(ctx, 0xE080 + digits[i] - '0', x + 1.35 * (i - (digits.Length - 1) / 2.0),
                       at, ink);
            }
        }
    }

    void Brace(DrawingContext ctx, double x, double a, double b) {
        double mid = (a + b) / 2, quarter = (b - a) / 4;
        var shape = new StreamGeometry();
        using(StreamGeometryContext path = shape.Open()) {
            path.BeginFigure(PointAt(x, a), true);
            path.CubicBezierTo(PointAt(x - 1.7, a + quarter), PointAt(x + 0.7, mid - quarter),
                               PointAt(x - 1.1, mid));
            path.CubicBezierTo(PointAt(x + 0.7, mid + quarter), PointAt(x - 1.7, b - quarter),
                               PointAt(x, b));
            path.CubicBezierTo(PointAt(x - 0.9, b - quarter), PointAt(x + 1, mid + quarter),
                               PointAt(x - 0.8, mid));
            path.CubicBezierTo(PointAt(x + 1, mid - quarter), PointAt(x - 0.9, a + quarter),
                               PointAt(x, a));
            path.EndFigure(true);
        }
        ctx.DrawGeometry(InkBrush, null, shape);
    }

    void DrawMusic(DrawingContext ctx, bool ghost) {
        double left = ghost ? 0 : Left, right = ghost ? Right - layout.Width - 1 : Right;
        IBrush ink = ghost ? QuietBrush : InkBrush;
        ScoreRow previous = null;
        foreach(ScoreRow row in layout.Rows) {
            using(Translate(ctx, 0, row.Centre)) {
                Staff(ctx, left, Math.Min(layout.Width, right), 0);
                if(!ghost && playing) {
                    double x = layout.FindX(time);
                    Line(ctx, x, -3, x, 3, MarkBrush, 0.12);
                }
                DrawBars(ctx, row, previous, left, right, ink);
                foreach(PlacedNote note in row.Notes) {
                    if(note.X + note.Right < left || note.X + note.Left > right) continue;
                    DrawNote(ctx, note, ghost);
                }
                foreach(ScoreStroke beam in row.Beams) {
                    if(beam.End < left || beam.X > right) continue;
                    Line(ctx, beam.X - 0.06, beam.Y, beam.End + 0.06, beam.Y, ink, 0.48);
                }
                foreach(ScoreTuplet t in row.Tuplets) {
                    if(t.End < left || t.X > right) continue;
                    double x = (t.X + t.End) / 2;
                    Text(ctx, t.Count.ToString(), x, t.Y, ink, 1.35, 0.5);
                    if(!t.Bracket) continue;
                    Line(ctx, t.X, t.Y, x - 0.6, t.Y, ink);
                    Line(ctx, x + 0.6, t.Y, t.End, t.Y, ink);
                    Line(ctx, t.X, t.Y, t.X, t.Y + 0.4 * t.Direction, ink);
                    Line(ctx, t.End, t.Y, t.End, t.Y + 0.4 * t.Direction, ink);
                }
                DrawLabels(ctx, row, left, right, ink);
            }
            previous = row;
        }
        foreach(ScoreTie tie in layout.Ties) {
            if(tie.End < left || tie.X > right) continue;
            double middle = (tie.X + tie.End) / 2;
            double y = (tie.Y + tie.To) / 2 + tie.Direction;
            var curve = new StreamGeometry();
            using(StreamGeometryContext path = curve.Open()) {
                path.BeginFigure(PointAt(tie.X, tie.Y), true);
                path.QuadraticBezierTo(PointAt(middle, y), PointAt(tie.End, tie.To));
                path.QuadraticBezierTo(PointAt(middle, y + 0.35 * tie.Direction),
                                       PointAt(tie.X, tie.Y));
                path.EndFigure(true);
            }
            ctx.DrawGeometry(ink, null, curve);
        }
    }

    void DrawBars(DrawingContext ctx, ScoreRow row, ScoreRow previous, double left,
                  double right, IBrush ink) {
        if(row.Staff.Clef != ScoreClef.Drums) {
            foreach(PlacedClef change in row.Clefs) {
                if(change.X + 1.5 < left || change.X - 1.5 > right) continue;
                DrawClef(ctx, change.Clef, change.X, 0, ink, 3.2);
            }
            foreach(PlacedKey key in layout.Keys) {
                if(key.Width == 0 || key.X + key.Width < left || key.X > right) continue;
                DrawKey(ctx, row.Staff.ClefAt(key.Key.Start), key, key.X, 0, ink, true);
            }
        }
        if(row.Staff.IsFree) return;
        foreach(PlacedBar line in row.Bars) {
            if(line.X + line.KeyWidth + 5 < left || line.X > right) continue;
            ScoreBar bar = line.Bar;
            if(previous is null && bar.Number > 0) {
                Text(ctx, bar.Number.ToString(), line.X + 0.3, row.Numbers, QuietBrush, 1.3);
            }
            if(line.X == 0) continue;
            double from = bar.Stem < 0 ? 0.2 : -2;
            if(bar.Stem == 0 && previous?.Staff.Group == row.Staff.Group &&
               previous.Bars.Any(b => b.X == line.X && b.Bar.Stem == 0)) {
                from = previous.Centre - row.Centre + 2;
            }
            Line(ctx, line.X, from, line.X, bar.Stem > 0 ? -0.2 : 2, ink, 0.14);
            if(line.Changed) Signature(ctx, bar, line.X + line.KeyWidth + 2.1, 0);
        }
        Line(ctx, layout.Width - 0.5, -2, layout.Width - 0.5, 2, ink);
        Line(ctx, layout.Width - 0.13, -2, layout.Width - 0.13, 2, ink, 0.26);
    }

    void DrawLabels(DrawingContext ctx, ScoreRow row, double left, double right, IBrush ink) {
        foreach(PlacedPedal pedal in row.Pedals) {
            if(pedal.End < left || pedal.X > right) continue;
            double x = pedal.X, y = pedal.Y;
            // Leave the first change clear even on a very short note. In place of Ped.
            // use the conventional downstroke if there isn't room for the word.
            double width = Format("\uE650", ink, 3.5, true).Width / space + 0.35;
            if(x + width < pedal.Changes.FirstOrDefault(pedal.End) - 0.6) {
                Symbol(ctx, 0xE650, x, y, ink, 3.5, centered: false);
                x += width;
            } else {
                Line(ctx, x, y - 0.85, x, y, ink);
            }
            foreach(double change in pedal.Changes) {
                double half = Math.Min(0.55, Math.Min(change - x, pedal.End - change) / 2);
                if(half <= 0) continue;
                Line(ctx, x, y, change - half, y, ink);
                Line(ctx, change - half, y, change, y - 0.85, ink);
                Line(ctx, change, y - 0.85, change + half, y, ink);
                x = change + half;
            }
            Line(ctx, x, y, pedal.End, y, ink);
            Line(ctx, pedal.End, y, pedal.End, y - 0.85, ink);
        }
        foreach(ScoreOctave octave in row.Octaves) {
            if(octave.End < left || octave.X > right) continue;
            string text = octave.Shift switch { 7 => "8va", 14 => "15ma", _ => "8vb" };
            double x = octave.X, y = octave.Y, end = octave.End;
            Text(ctx, text, x, y, ink, 1.3);
            x += 0.85 * text.Length;
            if(end <= x) continue;
            Line(ctx, x, y, end, y, ink, dashed: true);
            Line(ctx, end, y, end, y + Math.Sign(octave.Shift) * 0.45, ink);
        }
        foreach(PlacedSetting label in row.Settings) {
            if(label.End < left || label.X > right) continue;
            double x = label.X, y = label.Y, end = label.End;
            ScoreSetting setting = label.Setting;
            switch(setting.Ramp) {
            case 'v':
                double wide = setting.Opens ? end : x, narrow = setting.Opens ? x : end;
                Line(ctx, narrow, y, wide, y - 0.5, ink);
                Line(ctx, narrow, y, wide, y + 0.5, ink);
                break;
            case 'p':
                Line(ctx, x, y, end, y, ink);
                Line(ctx, end, y, end - 0.55, y - 0.3, ink);
                Line(ctx, end, y, end - 0.55, y + 0.3, ink);
                break;
            case 't':
                Line(ctx, x, y, end, y, ink, dashed: true);
                break;
            default:
                string text = setting.Text;
                if(text.StartsWith("t=")) {
                    Symbol(ctx, 0xE1D5, x + 0.35, y + 0.6, ink, 1.95);
                    text = " = " + text[2..];
                    x += 0.7;
                }
                Text(ctx, text, x, y, ink);
                break;
            }
        }
        foreach(PlacedRepeat bracket in row.Repeats) {
            if(bracket.End < left || bracket.X > right) continue;
            var repeat = bracket.Repeat;
            IBrush color = repeat == hovered ? MarkBrush : ink;
            // Keep the line continuous, with the count and numbers on the staff side
            // of it. Otherwise the opening tick stands alone in front of the count.
            double x = Math.Max(left, bracket.X), end = bracket.End;
            int side = repeat.Below ? 1 : -1;
            double line = bracket.Y + side * 0.8, y = bracket.Y - side * 0.15;
            Line(ctx, x, line, end, line, color);
            Line(ctx, bracket.X, line, bracket.X, y, color);
            Line(ctx, end, line, end, y, color);
            double width = Format(repeat.Text, color, 1.45, false).Width / space + 0.6;
            if(x + width >= end) continue;
            Text(ctx, repeat.Text, x + 0.3, y, color, 1.45);
            x += width;
            for(int i = 0; i < repeat.Times.Count; i++) {
                double at = layout.FindX(repeat.Times[i]) - 0.7;
                double next = i + 1 == repeat.Times.Count
                    ? end : layout.FindX(repeat.Times[i + 1]) - 0.7;
                if(at >= x) {
                    Line(ctx, at, line, at, y, color);
                    x = at;
                }
                if(next - x < 4 || at < left || at > right) continue;
                string number = (i + 1).ToString();
                double room = Format(number, color, 1.2, false).Width / space + 0.5;
                if(next - x < room + 1) continue;
                Text(ctx, number, x + 0.25, y, color, 1.2);
                x += room;
            }
        }
    }

    void DrawNote(DrawingContext ctx, PlacedNote note, bool ghost) {
        ScoreSign sign = note.Sign;
        NoteSign symbol = sign.Sign;
        bool heard = !ghost && playing && sign.Word is not null &&
                     time >= sign.Start && time < sign.End;
        bool selected = Mark is not null && Mark.Word.Token == sign.Word?.Token;
        bool over = hovered is not null &&
                    sign.Word?.Repeats.Any(r => r.Group == hovered.Group) == true;
        IBrush ink = ghost || sign.Word is null ? QuietBrush : over ? MarkBrush : InkBrush;
        using(Translate(ctx, note.X, 0)) {
            if(selected && !ghost) {
                var rect = new Rect(PointAt(note.Left - 0.2, note.Top - 0.2),
                                    PointAt(note.Right + 0.2, note.Bottom + 0.2));
                double edge = Mark.Word == sign.Word ? 0.24 : 0.1;
                ctx.DrawRectangle(null, pens.Get(MarkBrush, edge * space), rect,
                                  0.3 * space, 0.3 * space);
            }
            if(sign.Wait is not null) {
                var box = new Rect(PointAt(-0.6, -1.85), PointAt(note.Right, 1.85));
                ctx.DrawRectangle(heard ? LitBrush : Background,
                    heard ? pens.Get(ink, 0.14 * space) : null, box, 3, 3);
                Text(ctx, sign.Wait, -0.4, 0, heard ? LitInkBrush : ink);
                return;
            }
            if(note.Heads.Count == 0) {
                double y = note.Rest;
                if(heard) Light(ctx, 0, y, 1.8);
                if(note.WholeBar) {
                    Symbol(ctx, 0xE4E3, 0, y - 1, heard ? LitInkBrush : ink);
                    return;
                }
                int rest = !symbol.HasStem ? 0xE4E3 : symbol.IsHollow ? 0xE4E4
                                                                    : 0xE4E5 + symbol.Flags;
                Symbol(ctx, rest, 0, symbol.HasStem ? y : y - 1, heard ? LitInkBrush : ink);
                Dots(ctx, note, y - 0.5, ink);
                return;
            }
            if(note.ArticulationY is double mark) {
                if(sign.Word.Articulation == 1) {
                    ctx.DrawEllipse(ink, null, PointAt(0, mark), 0.19 * space, 0.19 * space);
                } else {
                    double edge = 0.34 * note.Direction;
                    var wedge = new StreamGeometry();
                    using(StreamGeometryContext path = wedge.Open()) {
                        path.BeginFigure(PointAt(0, mark - edge), true);
                        path.LineTo(PointAt(-0.22, mark + edge));
                        path.LineTo(PointAt(0.22, mark + edge));
                        path.EndFigure(true);
                    }
                    ctx.DrawGeometry(ink, null, wedge);
                }
            }
            double stem = note.Stem - note.X;
            if(symbol.HasStem) {
                double from = note.Direction > 0 ? note.Heads.Max(h => h.Y)
                                                 : note.Heads.Min(h => h.Y);
                Line(ctx, stem, from, stem, note.Tip, ink, 0.13);
                if(symbol.Flags > 0 && !note.Beamed) {
                    int flag = 0xE240 + 2 * (symbol.Flags - 1) + (note.Direction < 0 ? 1 : 0);
                    Symbol(ctx, flag, stem - 0.065, note.Tip, ink, centered: false);
                }
            }
            foreach(PlacedHead h in note.Heads) {
                double x = h.X, y = h.Y;
                Ledgers(ctx, x, y, ink);
                if(heard) Light(ctx, x, y, 0.78);
                bool cross = h.Head.Name is "open" or "hat" or "crash" or "ride" or "clap";
                int head = cross ? 0xE0A9 : !symbol.HasStem ? 0xE0A2 :
                    symbol.IsHollow ? 0xE0A3 : 0xE0A4;
                Symbol(ctx, head, x, y, heard ? LitInkBrush : ink);
                if(h.Head.Name == "open") {
                    ctx.DrawEllipse(null, pens.Get(ink, 0.12 * space), PointAt(x, y - 1.1),
                                    0.33 * space, 0.33 * space);
                }
                if(h.Head.Accidental is string change) {
                    Symbol(ctx, Accidental(change), h.Alter, y, ink);
                }
                Dots(ctx, note, y == Math.Floor(y) ? y - 0.5 : y, ink);
                if(h.Glide is double to) {
                    double end = note.End - note.X - 1.6;
                    double stop = end - 0.5;
                    if(h.Head.GlideAccidental is string target) {
                        Symbol(ctx, Accidental(target), end - 1, to, ink, 2.8);
                        stop -= 1;
                    }
                    Line(ctx, x + 0.75, y, stop, to, ink, 0.14);
                    Ledgers(ctx, end, to, ink);
                    Symbol(ctx, 0xE0A4, end, to, ink, 2.8);
                }
            }
        }

        static int Accidental(string change) =>
            change switch { "b" => 0xE260, "#" => 0xE262, _ => 0xE261 };
    }

    void Ledgers(DrawingContext ctx, double x, double y, IBrush ink) {
        for(int i = 3; i <= Math.Abs(y); i++) {
            int at = Math.Sign(y) * i;
            Line(ctx, x - 0.93, at, x + 0.93, at, ink, 0.13);
        }
    }

    void Dots(DrawingContext ctx, PlacedNote note, double y, IBrush ink) {
        for(int i = 0; i < note.Sign.Sign.Dots; i++) {
            ctx.DrawEllipse(ink, null, PointAt(note.Dots + 0.6 * i, y), 0.18 * space, 0.18 * space);
        }
    }

    void Light(DrawingContext ctx, double x, double y, double radius) {
        ctx.DrawEllipse(LitBrush, pens.Get(LitInkBrush, 0.12 * space), PointAt(x, y),
                        space, radius * space);
    }

    Point PointAt(double x, double y) => new(x * space, y * space);

    DrawingContext.PushedState Translate(DrawingContext ctx, double x, double y) =>
        ctx.PushTransform(Matrix.CreateTranslation(x * space, y * space));

    void Line(DrawingContext ctx, double x, double y, double end, double to, IBrush brush,
              double thickness = 0.1, bool dashed = false) {
        Pen pen = pens.Get(brush, Math.Max(0.8, thickness * space), isDashed: dashed);
        ctx.DrawLine(pen, PointAt(x, y), PointAt(end, to));
    }

    void Symbol(DrawingContext ctx, int code, double x, double y, IBrush ink,
                double em = 4, bool centered = true) {
        var glyph = Format(((char)code).ToString(), ink, em, true);
        ctx.DrawText(glyph, new Point(x * space - (centered ? glyph.Width / 2 : 0),
                                      y * space - glyph.Baseline));
    }

    void Text(DrawingContext ctx, string text, double x, double y, IBrush ink,
              double em = 1.4, double align = 0) {
        var formatted = Format(text, ink, em, false);
        ctx.DrawText(formatted, new Point(x * space - align * formatted.Width,
                                          y * space - formatted.Height / 2));
    }

    FormattedText Format(string text, IBrush ink, double em, bool glyph) {
        var key = (text, ink, em, glyph);
        if(letters.TryGetValue(key, out var formatted)) return formatted;
        formatted = new FormattedText(text, CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, glyph ? Music : Typeface.Default, em * space, ink);
        return letters[key] = formatted;
    }
}
