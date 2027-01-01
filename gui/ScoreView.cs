// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The part of a score in sight, with the names and clefs always at the left. The window
// supplies the time. Nothing here has a player or changes the recipe.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

public partial class ScoreView: Grid {
    public static readonly StyledProperty<IBrush> InkBrushProperty =
        AvaloniaProperty.Register<ScoreView, IBrush>(nameof(InkBrush));
    public static readonly StyledProperty<IBrush> QuietBrushProperty =
        AvaloniaProperty.Register<ScoreView, IBrush>(nameof(QuietBrush));
    public static readonly StyledProperty<IBrush> LineBrushProperty =
        AvaloniaProperty.Register<ScoreView, IBrush>(nameof(LineBrush));
    public static readonly StyledProperty<IBrush> LitBrushProperty =
        AvaloniaProperty.Register<ScoreView, IBrush>(nameof(LitBrush));
    public static readonly StyledProperty<IBrush> LitInkBrushProperty =
        AvaloniaProperty.Register<ScoreView, IBrush>(nameof(LitInkBrush));
    public static readonly StyledProperty<IBrush> MarkBrushProperty =
        AvaloniaProperty.Register<ScoreView, IBrush>(nameof(MarkBrush));

    public IBrush InkBrush {
        get => GetValue(InkBrushProperty);
        set => SetValue(InkBrushProperty, value);
    }
    public IBrush QuietBrush {
        get => GetValue(QuietBrushProperty);
        set => SetValue(QuietBrushProperty, value);
    }
    public IBrush LineBrush {
        get => GetValue(LineBrushProperty);
        set => SetValue(LineBrushProperty, value);
    }
    public IBrush LitBrush {
        get => GetValue(LitBrushProperty);
        set => SetValue(LitBrushProperty, value);
    }
    public IBrush LitInkBrush {
        get => GetValue(LitInkBrushProperty);
        set => SetValue(LitInkBrushProperty, value);
    }
    public IBrush MarkBrush {
        get => GetValue(MarkBrushProperty);
        set => SetValue(MarkBrushProperty, value);
    }

    sealed class Paper(ScoreView view): Control {
        public override void Render(DrawingContext context) => view.Draw(context);
    }

    readonly Paper paper;
    readonly ScrollBar across = new() {
        Orientation = Orientation.Horizontal,
        AllowAutoHide = false,
        Visibility = ScrollBarVisibility.Visible,
    };
    readonly ScrollBar down = new() {
        AllowAutoHide = false,
        Visibility = ScrollBarVisibility.Auto,
    };

    Score score;
    ScoreLayout layout;
    ScoreRepeat hovered;
    double size, space = 10, margin, top, time;
    bool playing, loop;
    long resume;

    public ScoreSign Mark { get; private set; }
    public event Action<ScoreSign> Marked;

    public ScoreView() {
        RowDefinitions = new RowDefinitions("*,Auto");
        ColumnDefinitions = new ColumnDefinitions("*,Auto");
        paper = new Paper(this) { ClipToBounds = true, Focusable = true };
        AutomationProperties.SetName(paper, "Score");
        AutomationProperties.SetName(across, "Along the music");
        AutomationProperties.SetName(down, "Up and down the staves");
        SetRow(across, 1);
        SetColumn(down, 1);
        Children.Add(paper);
        Children.Add(across);
        Children.Add(down);
        paper.SizeChanged += (_, _) => Resize();
        paper.PointerWheelChanged += Wheel;
        paper.PointerPressed += Press;
        paper.PointerMoved += Move;
        paper.PointerExited += (_, _) => Hover(null, null);
        across.Scroll += (_, _) => LookAround();
        down.Scroll += (_, _) => LookAround();
        across.ValueChanged += (_, _) => paper.InvalidateVisual();
        down.ValueChanged += (_, _) => paper.InvalidateVisual();
        ActualThemeVariantChanged += (_, _) => Redraw();
        ToolTip.SetServiceEnabled(paper, true);
    }

    public void ResetPlace(bool keepScroll) {
        Mark = null;
        layout = null;
        score = null;
        Hover(null, null);
        resume = 0;
        time = 0;
        if(!keepScroll) across.Value = down.Value = 0;
        playing = false;
        AutomationProperties.SetName(paper, "Score");
    }

    public void ShowScore(Score score, IReadOnlySet<int> hidden, double size) {
        double? before = layout?.FindX(time) - across.Value;
        (this.score, this.size) = (score, size);
        layout = new ScoreLayout(score, hidden);
        Hover(null, null);
        if(Mark is not null) {
            Mark = layout.Selectable.FirstOrDefault(s => s.Staff == Mark.Staff &&
                s.Word.Token.Start == Mark.Word.Token.Start && s.Start == Mark.Start);
        }
        Resize();
        if(before.HasValue) across.Value = layout.FindX(time) - before.Value;
        Redraw();
    }

    void Redraw() {
        letters.Clear();
        pens = new PenCase();
        paper.InvalidateVisual();
    }

    void Resize() {
        if(layout is null || paper.Bounds.Height == 0) return;
        double height = paper.Bounds.Height;
        double next = size > 0 ? size : Math.Clamp(height / (layout.Height + 1), 6, 16);
        if(space != next) Redraw();
        space = next;
        margin = 8.7 + layout.KeyWidth + layout.Rows.Select(row =>
            Format(StaffName(row), InkBrush, 1.4, false).Width / space).DefaultIfEmpty().Max();
        top = Math.Max(0.5, (height / space - layout.Height) / 2);
        double width = Math.Max(0, paper.Bounds.Width / space - margin);
        SetRange(across, layout.Width + 1 + (loop ? 0.75 * width : 0), width);
        SetRange(down, layout.Height + 1, height / space);
        if(playing) Follow();

        static void SetRange(ScrollBar bar, double total, double view) {
            bar.Maximum = Math.Max(0, total - view);
            bar.ViewportSize = view;
            bar.LargeChange = view * 0.8;
            bar.SmallChange = 2;
        }
    }

    public void ShowTime(double seconds, bool playing, bool loop) {
        if(layout is null) return;
        bool seek = !this.playing && time != seconds;
        bool changed = this.loop != loop;
        (time, this.playing, this.loop) = (seconds, playing, loop);
        if(changed) Resize();
        if(playing || seek) Follow();
        paper.InvalidateVisual();
    }

    void LookAround() {
        if(playing) resume = Environment.TickCount64 + 3000;
    }

    void Follow() {
        if(Environment.TickCount64 >= resume) {
            across.Value = layout.FindX(time) - across.ViewportSize / 4;
        }
    }

    void Wheel(object sender, PointerWheelEventArgs e) {
        LookAround();
        ScrollBar bar = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? down : across;
        bar.Value -= 6 * (e.Delta.X + e.Delta.Y);
        e.Handled = true;
    }

    public void MoveMark(int direction) {
        if(layout is null || layout.Selectable.Count == 0) return;
        var signs = layout.Selectable;
        int index = 0;
        if(Mark is null) {
            while(index < signs.Count && signs[index].Start < time) index++;
            if(direction < 0) index--;
        } else {
            while(index < signs.Count && signs[index] != Mark) index++;
            index += direction;
        }
        Select(signs[Math.Clamp(index, 0, signs.Count - 1)]);
    }

    void Select(ScoreSign sign) {
        Mark = sign;
        ScoreRow row = layout.Rows.First(r => r.Staff.Id == sign.Staff);
        var note = row.Notes.First(n => n.Sign == sign);
        Reveal(across, note.X + note.Left, note.X + note.Right);
        Reveal(down, row.Centre + top + note.Top, row.Centre + top + note.Bottom);
        string bar = row.Staff.IsFree ? "free timing"
                   : sign.Bar == 0 ? "pickup" : $"bar {sign.Bar}";
        AutomationProperties.SetName(paper, $"{row.Staff.Name}, {bar}, {sign.Word.Token.Text}");
        paper.Focus();
        resume = 0;
        paper.InvalidateVisual();
        Marked?.Invoke(sign);

        static void Reveal(ScrollBar bar, double left, double right) {
            if(left < bar.Value || right > bar.Value + bar.ViewportSize) {
                bar.Value = left - bar.ViewportSize / 4;
            }
        }
    }

    void Press(object sender, PointerPressedEventArgs e) {
        if(layout is null || !e.GetCurrentPoint(paper).Properties.IsLeftButtonPressed) return;
        ScoreSign sign = Hit(e.GetPosition(paper), out _, out _);
        if(sign?.Word is null) return;
        Select(sign);
        e.Handled = true;
    }

    void Move(object sender, PointerEventArgs e) {
        if(layout is null) return;
        Hit(e.GetPosition(paper), out ScoreRepeat repeat, out string tip);
        Hover(repeat, tip);
    }

    void Hover(ScoreRepeat repeat, string text) {
        if(hovered != repeat) {
            hovered = repeat;
            paper.InvalidateVisual();
        }
        if(ToolTip.GetTip(paper) as string != text) ToolTip.SetTip(paper, text);
    }

    ScoreSign Hit(Point point, out ScoreRepeat repeat, out string tip) {
        repeat = null;
        tip = null;
        double x = point.X / space - margin + across.Value;
        double y = point.Y / space - top + down.Value;
        bool header = x < across.Value;
        if(!header && loop && x > layout.Width) x -= layout.Width + 1;
        foreach(ScoreRow row in layout.Rows) {
            double dy = y - row.Centre;
            if(header) {
                if(!row.Staff.IsFree && Math.Abs(dy) < 2.2 &&
                   Here(row)?.Bar.IsImplicit == true && x > across.Value - 3.4) {
                    tip = "4/4 is assumed. Set the time signature with m=.";
                }
                continue;
            }
            foreach(PlacedRepeat r in row.Repeats) {
                if(x < r.X || x > r.End || Math.Abs(dy - r.Y) > 0.9) continue;
                repeat = r.Repeat;
                tip = repeat.Token.Text;
                return null;
            }
            foreach(PlacedSetting s in row.Settings) {
                if(x >= s.X && x <= s.End && Math.Abs(dy - s.Y) < 0.9) {
                    tip = s.Setting.Text;
                    return null;
                }
            }
            foreach(PlacedPedal p in row.Pedals) {
                if(x >= p.X && x <= p.End && dy >= p.Y - 1.6 && dy <= p.Y + 0.3) {
                    tip = p.Pedal.Token.Text;
                    return null;
                }
            }
            PlacedNote best = null;
            double distance = double.MaxValue;
            foreach(PlacedNote note in row.Notes) {
                double dx = x - note.X;
                if(dx < note.Left - 0.3 || dx > note.Right + 0.3 ||
                   dy < note.Top - 0.3 || dy > note.Bottom + 0.3) continue;
                double away = note.Heads.Count == 0 ? Math.Abs(dy - note.Rest) :
                    note.Heads.Min(h => Math.Abs(dy - h.Y) + Math.Abs(dx - h.X));
                if(away >= distance) continue;
                best = note;
                distance = away;
            }
            if(best is null) continue;
            tip = best.Sign.Word?.Token.Text;
            return best.Sign;
        }
        return null;
    }
}
