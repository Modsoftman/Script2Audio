// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// A rhythm over a grid, in the dialog for tapping one: as sheet music, and under that as a line of
// blocks, which show how long each note is held. Drums have no blocks, as only where they are hit
// can be heard. It draws the rhythm, and says what the user does to it with the mouse or the keys.
// The window decides what comes of that.

using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;

public class RhythmLine: Control {
    // What the blocks are filled with and their edges, one that is selected or played, the notes,
    // what matters less, the label of what is selected or played, the beats and the bars, the steps
    // between them, what is tapped now, and what is behind all of it.
    public static readonly StyledProperty<IBrush> BlockBrushProperty =
        AvaloniaProperty.Register<RhythmLine, IBrush>(nameof(BlockBrush));
    public static readonly StyledProperty<IBrush> BlockEdgeBrushProperty =
        AvaloniaProperty.Register<RhythmLine, IBrush>(nameof(BlockEdgeBrush));
    public static readonly StyledProperty<IBrush> LitBrushProperty =
        AvaloniaProperty.Register<RhythmLine, IBrush>(nameof(LitBrush));
    public static readonly StyledProperty<IBrush> InkBrushProperty =
        AvaloniaProperty.Register<RhythmLine, IBrush>(nameof(InkBrush));
    public static readonly StyledProperty<IBrush> QuietBrushProperty =
        AvaloniaProperty.Register<RhythmLine, IBrush>(nameof(QuietBrush));
    public static readonly StyledProperty<IBrush> ChosenBrushProperty =
        AvaloniaProperty.Register<RhythmLine, IBrush>(nameof(ChosenBrush));
    public static readonly StyledProperty<IBrush> LineBrushProperty =
        AvaloniaProperty.Register<RhythmLine, IBrush>(nameof(LineBrush));
    public static readonly StyledProperty<IBrush> StepBrushProperty =
        AvaloniaProperty.Register<RhythmLine, IBrush>(nameof(StepBrush));
    public static readonly StyledProperty<IBrush> LiveBrushProperty =
        AvaloniaProperty.Register<RhythmLine, IBrush>(nameof(LiveBrush));
    public static readonly StyledProperty<IBrush> BackBrushProperty =
        AvaloniaProperty.Register<RhythmLine, IBrush>(nameof(BackBrush));

    // How wide a quarter note is, how far the start is from the left, and how close to the end of a
    // block the pointer has to be to move that. All grow with the text.
    const double QuarterWidth = 72, Side = 14, Handle = 7;

    // The marks where a key was pressed, over the blocks, and let go, under them.
    const double ArrowLength = 12;

    // The parts of the height where the blocks end, and that they have if there is room for the
    // notes over them, and the height that they always have.
    const double BlockBottom = 0.68, BlockPart = 0.3, LeastBlock = 20;

    const double LabelPart = 13.0 / 14;

    static readonly Typeface Heavy = new(FontFamily.Default, weight: FontWeight.SemiBold);

    readonly PenCase pens = new();

    Rhythm rhythm = new([]);
    RhythmGrid grid = RhythmGrid.Plain(new Fraction(1, 2));
    IReadOnlyList<double> beats = [];
    IReadOnlyList<(double Start, double End)> taps = [];
    double? now, heldUntil;
    int selected = -1;

    // What is being dragged: the rhythm before that, the note, whether it is its end, and how far
    // from its start the pointer took hold of it.
    (Rhythm Before, int Note, bool IsEnd, double Hold)? drag;
    bool hasDragged;

    // Where the button was pressed. Up to so many pixels from there, it is only a click.
    double pressedAt;
    const double Tremble = 4;

    static RhythmLine() {
        AffectsRender<RhythmLine>(BlockBrushProperty, BlockEdgeBrushProperty, LitBrushProperty,
                                  InkBrushProperty, QuietBrushProperty, ChosenBrushProperty,
                                  LineBrushProperty, StepBrushProperty, LiveBrushProperty,
                                  BackBrushProperty, IsFocusedProperty,
                                  TextElement.FontSizeProperty);
        FocusableProperty.OverrideDefaultValue<RhythmLine>(true);
    }

    // Raised when the user has changed the rhythm, with what it is then, and the note that is
    // selected.
    public event Action<Rhythm, int> Changed;

    // Raised when the user selects another note.
    public event Action SelectionChanged;

    // How many pixels there are at least after where the time has got to, so that what comes next
    // can be scrolled into sight.
    public double RoomAhead { get; set; }

    // How many quarter notes the notes last that a beam joins, from the start of a bar on.
    public double BeamLength { get; set; } = 1;

    // While this is true, the mouse taps, which is what these are raised for.
    public bool IsTapping { get; set; }
    public event Action Pressed, Released;

    public IBrush BlockBrush {
        get => GetValue(BlockBrushProperty);
        set => SetValue(BlockBrushProperty, value);
    }

    public IBrush BlockEdgeBrush {
        get => GetValue(BlockEdgeBrushProperty);
        set => SetValue(BlockEdgeBrushProperty, value);
    }

    public IBrush LitBrush {
        get => GetValue(LitBrushProperty);
        set => SetValue(LitBrushProperty, value);
    }

    public IBrush InkBrush {
        get => GetValue(InkBrushProperty);
        set => SetValue(InkBrushProperty, value);
    }

    public IBrush QuietBrush {
        get => GetValue(QuietBrushProperty);
        set => SetValue(QuietBrushProperty, value);
    }

    public IBrush ChosenBrush {
        get => GetValue(ChosenBrushProperty);
        set => SetValue(ChosenBrushProperty, value);
    }

    public IBrush LineBrush {
        get => GetValue(LineBrushProperty);
        set => SetValue(LineBrushProperty, value);
    }

    public IBrush StepBrush {
        get => GetValue(StepBrushProperty);
        set => SetValue(StepBrushProperty, value);
    }

    public IBrush LiveBrush {
        get => GetValue(LiveBrushProperty);
        set => SetValue(LiveBrushProperty, value);
    }

    public IBrush BackBrush {
        get => GetValue(BackBrushProperty);
        set => SetValue(BackBrushProperty, value);
    }

    // The note that is selected, or -1.
    public int Selected {
        get => selected;
        set {
            int note = value < rhythm.Notes.Count ? value : -1;
            if(note == selected) return;
            selected = note;
            InvalidateVisual();
        }
    }

    public bool IsDragging => drag is not null;

    // Where the time is while the rhythm is played back, or null.
    double? PlayedAt => IsTapping ? null : now;

    // How wide a quarter note is now.
    static double Scale => QuarterWidth * TextSizes.Growth;


    // SHOW
    // "beats" are where the beats of a bar are, in quarter notes from its start, and "taps" where
    // the keys were really pressed and let go. "now" is how far the time has got, or null, and
    // "heldUntil" how far the last note goes while its key is held, or null.
    //
    public void Show(Rhythm rhythm, RhythmGrid grid, IReadOnlyList<double> beats,
                     IReadOnlyList<(double Start, double End)> taps, double? now = null,
                     double? heldUntil = null) {
        double old = FindWidth();
        (this.rhythm, this.grid, this.beats) = (rhythm, grid, beats);
        (this.taps, this.now, this.heldUntil) = (taps, now, heldUntil);
        if(selected >= rhythm.Notes.Count) selected = -1;
        if(FindWidth() != old) InvalidateMeasure();
        InvalidateVisual();
    }

    // Returns how far from the left the place is, in quarter notes.
    public double FindX(double place) => Side + place * Scale;

    double FindPlace(double x) => (x - Side) / Scale;

    // There is always some room after the end, to add a note there.
    double FindWidth() {
        double end = Math.Max(rhythm.Length.ToDouble(), Math.Max(now ?? 0, heldUntil ?? 0));
        if(taps.Count > 0) end = Math.Max(end, taps[^1].Start);
        double bar = grid.Bar.ToDouble();
        double width = FindX((Math.Floor(end / bar) + 1) * bar) + Side;
        return now is double time ? Math.Max(width, FindX(time) + RoomAhead) : width;
    }

    protected override Size MeasureOverride(Size available) {
        double width = FindWidth();
        return new Size(width, double.IsInfinity(available.Height) ? 100 : available.Height);
    }


    // Drawing

    public override void Render(DrawingContext context) {
        double bottom = FindBottom(), top = FindBlockTop(), staff = FindStaff();
        double tip = FindStemTip(), size = TextSizes.Growth;
        // Without a background, it wouldn't get the pointer between the blocks.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        DrawGrid(context, bottom);
        context.DrawLine(pens.Get(LineBrush, 1.5), new Point(0, staff),
                         new Point(Bounds.Width, staff));
        // A key that is down doesn't have a length yet. For a drum, that means nothing.
        int held = heldUntil is null || rhythm.AreDrums ? -1 : rhythm.Notes.Count - 1;
        List<WrittenNote> written = WrittenNote.Write(rhythm, grid.Bar);
        if(held >= 0) written.RemoveAll(sign => sign.Note == held);
        var notes = new RhythmStaff(context, pens, InkBrush, QuietBrush, staff, tip, FindX);
        notes.Draw(written, grid.Bar.ToDouble(), BeamLength);
        if(held >= 0) {
            notes.DrawHeld(rhythm.Notes[held].Start.ToDouble(), heldUntil.Value, LiveBrush);
        }
        Fraction place = Fraction.Zero;
        int note = 0;
        foreach(RhythmPart part in rhythm.Parts) {
            double left = FindX(place.ToDouble()), right = left + part.Length.ToDouble() * Scale;
            place += part.Length;
            int own = part.IsRest ? -1 : note++;
            bool isPlayed = PlayedAt is double at && at >= (left - Side) / Scale &&
                            at < place.ToDouble();
            if(own >= 0 && own == held) continue;
            if(own >= 0 && rhythm.AreDrums) {
                if(own == selected) DrawFrame(context, left, staff, tip);
                // The label is under the head, if there is room for it before the next.
                (left, right) = (left - (right - left) / 2, left + (right - left) / 2);
                if(heldUntil is not null && own == rhythm.Notes.Count - 1) continue;
            } else if(own >= 0) {
                DrawNote(context, new Rect(left + 1, top, Math.Max(2, right - left - 2),
                                           bottom - top), own == selected, isPlayed);
            }
            // While it is played, only what is heard stands out.
            bool isChosen = PlayedAt is null ? own >= 0 && own == selected : isPlayed;
            DrawLabel(context, part, left, right, bottom, isChosen);
        }
        // Over drums, there is room for the 3 of triplets.
        double arrowTip = rhythm.AreDrums ? tip - RhythmStaff.ThreeRoom * size : top - 1;
        for(int i = 0; i < taps.Count; i++) {
            DrawArrow(context, FindX(taps[i].Start), arrowTip, -1);
            // A key that is still down has none yet, and how long one is held means nothing for a
            // drum.
            bool isHeld = heldUntil is not null && i == taps.Count - 1;
            if(!isHeld && !rhythm.AreDrums) DrawArrow(context, FindX(taps[i].End), bottom + 1, 1);
        }
        if(now is double time) {
            // The edges part it from a block that is lit, which can be nearly as light. Elsewhere,
            // they have the color of what is behind them.
            Point start = new(FindX(time), 0), end = new(FindX(time), bottom + 4);
            context.DrawLine(pens.Get(BackBrush, 5), start, end);
            context.DrawLine(pens.Get(LiveBrush, 2), start, end);
        }
    }

    // How far down the parts are: the blocks, the staff line over them, and the ends of its stems.
    // What isn't high enough for all of them has shorter stems.
    double FindBottom() => Bounds.Height * BlockBottom;

    double FindBlockTop() {
        double size = TextSizes.Growth, bottom = FindBottom();
        double least = (RhythmStaff.ThreeRoom + RhythmStaff.StemLength + UnderStaff) * size;
        return Math.Min(Math.Max(least, bottom - Bounds.Height * BlockPart),
                        bottom - LeastBlock * size);
    }

    // The arrows are between the staff and the blocks.
    const double UnderStaff = RhythmStaff.HeadHeight + ArrowLength + 5;

    double FindStaff() => rhythm.AreDrums
        ? FindBottom() - 2 * RhythmStaff.HeadHeight * TextSizes.Growth
        : FindBlockTop() - UnderStaff * TextSizes.Growth;

    double FindStemTip() {
        double size = TextSizes.Growth, staff = FindStaff();
        return Math.Min(Math.Max(RhythmStaff.ThreeRoom * size,
                                 staff - RhythmStaff.StemLength * size), staff - 15 * size);
    }

    // Draws an arrow whose tip is there. "side" is where the rest of it is: 1 for under the tip,
    // and -1 for over it.
    void DrawArrow(DrawingContext context, double x, double tip, int side) {
        double length = ArrowLength * TextSizes.Growth, half = length / 3;
        Pen pen = pens.Get(InkBrush, 1.5);
        context.DrawLine(pen, new Point(x, tip), new Point(x, tip + side * length));
        context.DrawLine(pen, new Point(x, tip), new Point(x - half, tip + side * half));
        context.DrawLine(pen, new Point(x, tip), new Point(x + half, tip + side * half));
    }

    void DrawGrid(DrawingContext context, double bottom) {
        double bar = grid.Bar.ToDouble(), step = grid.Step.ToDouble();
        double end = FindPlace(Bounds.Width);
        Pen strong = pens.Get(LineBrush, 2), beatPen = pens.Get(LineBrush, 1);
        Pen faint = pens.Get(StepBrush, 1);
        for(double start = 0; start < end; start += bar) {
            for(double at = step; at < bar - 1e-9; at += step) Draw(start + at, faint, 0.2);
            foreach(double beat in beats) Draw(start + beat, beatPen, 0.1);
            Draw(start, strong, 0);
        }

        void Draw(double place, Pen pen, double from) {
            if(place < -1e-9 || place > end) return;
            context.DrawLine(pen, new Point(FindX(place), Bounds.Height * from),
                             new Point(FindX(place), bottom + 4));
        }
    }

    // The selected one has a thick frame, so that it doesn't depend on a color. While the rhythm is
    // played, only the one that is heard is lit.
    void DrawNote(DrawingContext context, Rect area, bool isSelected, bool isPlayed) {
        bool isLit = PlayedAt is null ? isSelected : isPlayed;
        context.DrawRectangle(isLit ? LitBrush : BlockBrush, pens.Get(BlockEdgeBrush, 1),
                              area.Deflate(0.5), 3, 3);
        if(!isSelected) return;
        context.DrawRectangle(null, pens.Get(InkBrush, IsFocused ? 3 : 2), area.Deflate(1), 3, 3);
    }

    // Shows that a drum is selected.
    void DrawFrame(DrawingContext context, double x, double staff, double tip) {
        double width = RhythmStaff.HeadWidth * TextSizes.Growth + 4;
        double height = RhythmStaff.HeadHeight * TextSizes.Growth + 8;
        var area = new Rect(x - width, tip - 4, 2 * width, staff + height - tip);
        context.DrawRectangle(null, pens.Get(ChosenBrush, IsFocused ? 3 : 2), area, 4, 4);
    }

    // The label of one that is too narrow for it is left out.
    void DrawLabel(DrawingContext context, RhythmPart part, double left, double right,
                   double bottom, bool isChosen) {
        string length = Rhythm.WriteLength(part.Length);
        var label = new FormattedText(
            part.IsRest ? $"R:{length}" : length, CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, isChosen ? Heavy : Typeface.Default,
            GetValue(TextElement.FontSizeProperty) * LabelPart,
            isChosen ? ChosenBrush : part.IsRest ? QuietBrush : InkBrush);
        if(label.Width > right - left + 6) return;
        context.DrawText(label, new Point((left + right - label.Width) / 2,
                                          bottom + 4 + ArrowLength * TextSizes.Growth));
    }


    // The mouse

    // Returns the note at this place, or -1, and whether it is at its end.
    (int Note, bool IsEnd) FindNote(Point at) {
        double x = at.X, handle = Handle * TextSizes.Growth;
        // On the staff, it is the one whose head is there.
        if(rhythm.AreDrums || at.Y < FindBlockTop()) {
            int nearest = -1;
            double least = RhythmStaff.HeadWidth * TextSizes.Growth +
                           (rhythm.AreDrums ? handle : 0);
            for(int i = 0; i < rhythm.Notes.Count; i++) {
                double distance = Math.Abs(x - FindX(rhythm.Notes[i].Start.ToDouble()));
                if(distance < least) (nearest, least) = (i, distance);
            }
            if(rhythm.AreDrums || nearest >= 0) return (nearest, false);
        }
        // At the line between two blocks, it is the end of the first.
        for(int i = 0; i < rhythm.Notes.Count; i++) {
            (Fraction start, Fraction end) = rhythm.Notes[i];
            double left = FindX(start.ToDouble()), right = FindX(end.ToDouble());
            double inside = Math.Min(handle, (right - left) / 3);
            if(x >= right - inside && x <= right + handle) return (i, true);
            if(x >= left && x < right) return (i, false);
        }
        return (-1, false);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e) {
        base.OnPointerPressed(e);
        if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        if(IsTapping) {
            Pressed?.Invoke();
            return;
        }
        Focus();
        double x = e.GetPosition(this).X, place = FindPlace(x);
        if(place < 0) return;
        pressedAt = x;
        (int note, bool isEnd) = FindNote(e.GetPosition(this));
        if(note >= 0 && !isEnd && e.ClickCount == 2 && !rhythm.AreDrums) {
            Finish(rhythm.Divide(note, place, grid), note);
            return;
        }
        Rhythm before = rhythm;
        hasDragged = false;
        if(note < 0) {
            rhythm = rhythm.Add(place, grid, out note);
            // There can be a hit that is nearer to the step than to the pointer.
            if(note < 0) return;
            isEnd = !rhythm.AreDrums;
            hasDragged = true;
        }
        Select(note);
        drag = (before, note, isEnd, place - rhythm.Notes[note].Start.ToDouble());
        // What is dragged starts from the note that was added, if there is one.
        if(hasDragged) drag = drag.Value with { Before = rhythm };
        added = hasDragged ? before : null;
        InvalidateMeasure();
        InvalidateVisual();
    }

    // The rhythm before a note was added by pressing the button, or null.
    Rhythm added;

    protected override void OnPointerMoved(PointerEventArgs e) {
        base.OnPointerMoved(e);
        double x = e.GetPosition(this).X;
        if(drag is not (Rhythm before, int note, bool isEnd, double hold)) {
            bool canResize = !IsTapping && FindNote(e.GetPosition(this)).IsEnd;
            Cursor = canResize ? new Cursor(StandardCursorType.SizeWestEast) : Cursor.Default;
            return;
        }
        double place = FindPlace(x);
        if(!hasDragged && Math.Abs(x - pressedAt) < Tremble) return;
        // One that was added doesn't get shorter than it was then.
        if(added is not null && isEnd) place = Math.Max(place, before.Notes[note].End.ToDouble());
        Rhythm next = isEnd ? before.MoveEnd(note, place, grid)
                            : before.Move(note, place - hold, grid);
        if(next.Text == rhythm.Text) return;
        rhythm = next;
        hasDragged = true;
        InvalidateMeasure();
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) {
        base.OnPointerReleased(e);
        if(e.InitialPressMouseButton == MouseButton.Left) EndDrag();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) {
        base.OnPointerCaptureLost(e);
        EndDrag();
    }

    void EndDrag() {
        if(IsTapping) Released?.Invoke();
        if(drag is not (Rhythm before, int note, _, _)) return;
        drag = null;
        string old = (added ?? before).Text;
        added = null;
        if(hasDragged && rhythm.Text != old) Changed?.Invoke(rhythm, note);
    }

    void Finish(Rhythm next, int note) {
        if(next.Text != rhythm.Text) Changed?.Invoke(next, note);
    }

    void Select(int note) {
        if(note == selected) return;
        Selected = note;
        SelectionChanged?.Invoke();
    }


    // The arrows select a note, with Shift they change where it ends, and with Ctrl they move it.
    protected override void OnKeyDown(KeyEventArgs e) {
        base.OnKeyDown(e);
        int count = rhythm.Notes.Count;
        if(e.Handled || IsTapping || count == 0) return;
        if(e.Key is Key.Delete or Key.Back && selected >= 0) {
            e.Handled = true;
            Finish(rhythm.Delete(selected), Math.Min(selected, count - 2));
            return;
        }
        if(e.Key is not (Key.Left or Key.Right)) return;
        e.Handled = true;
        bool isRight = e.Key == Key.Right;
        if(e.KeyModifiers == KeyModifiers.None || selected < 0) {
            Select(selected < 0 ? (isRight ? 0 : count - 1)
                                : Math.Clamp(selected + (isRight ? 1 : -1), 0, count - 1));
            BringSelectedIntoView();
            return;
        }
        (Fraction start, Fraction end) = rhythm.Notes[selected];
        if(e.KeyModifiers == KeyModifiers.Shift) {
            if(rhythm.AreDrums) return;
            Finish(rhythm.MoveEnd(selected, Step(end), grid), selected);
        } else if(e.KeyModifiers == KeyModifiers.Control) {
            Finish(rhythm.Move(selected, Step(start), grid), selected);
        }

        double Step(Fraction place) => (isRight ? grid.Next(place)
            : Fraction.Zero < place ? grid.Previous(place) : place).ToDouble();
    }

    void BringSelectedIntoView() {
        (Fraction start, Fraction end) = rhythm.Notes[selected];
        double left = FindX(start.ToDouble());
        this.BringIntoView(new Rect(left - Side, 0, FindX(end.ToDouble()) - left + 2 * Side, 1));
    }
}
