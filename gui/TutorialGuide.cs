// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Runs the tutorial in the main window: the tour with its balloon, and the phrases that can be
// clicked. MainWindow keeps the script from being changed meanwhile.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

public class TutorialGuide {
    // How much of the page to show under what the balloon is about, so that there is room for it.
    const double Room = 190;

    readonly MainWindow window;
    readonly Canvas layer;
    readonly Balloon balloon;
    readonly Border outline;
    readonly TipMarks marks;
    readonly ScrollViewer scroller;
    readonly Button continueButton;

    // The tutorial, or null unless the example is open, and what the balloon is about, or was
    // before it was closed.
    Tutorial tutorial;
    TutorialTip current;

    // Whether the user has a balloon open, and whether something plays, which hides it.
    bool isOpen, isPlaying;

    public TutorialGuide(MainWindow window) {
        this.window = window;
        layer = window.FindControl<Canvas>("TutorialLayer");
        balloon = window.FindControl<Balloon>("TutorialBalloon");
        outline = window.FindControl<Border>("TutorialOutline");
        marks = window.FindControl<TipMarks>("TutorialMarks");
        scroller = window.FindControl<ScrollViewer>("ScriptScroller");
        continueButton = window.FindControl<Button>("ContinueTourButton");
        continueButton.Click += (_, _) => GoTo(current);
        balloon.Closed += Close;
        balloon.PreviousChosen += () => GoTo(tutorial.StopBefore(current));
        balloon.NextChosen += () => {
            if(tutorial.StopAfter(current) is TutorialTip next) {
                GoTo(next);
            } else {
                Finished?.Invoke();
            }
        };
        // The text boxes handle these themselves.
        ((Control)scroller.Content).AddHandler(InputElement.PointerReleasedEvent, OnReleased,
                                               RoutingStrategies.Bubble, handledEventsToo: true);
        scroller.ScrollChanged += (_, _) => Place();
        window.LayoutUpdated += (_, _) => {
            if(tutorial is null) return;
            marks.InvalidateVisual();
            Place();
        };
    }

    // Raised when the user goes on from the last stop.
    public event Action Finished;

    // Whether there is a balloon, which may be scrolled out of sight.
    public bool IsOpen => isOpen && !isPlaying;

    // Starts the tour of the document, which is the example script, or ends it if that is null.
    public void Start(ScriptDocument document) {
        Close();
        tutorial = document is null ? null : new Tutorial(document);
        marks.FindPhrases = tutorial is null ? null : () => tutorial.Tips
            .Where(tip => tip.Part == TutorialPart.Text)
            .Select(tip => (FindPlaces(tip, marks), IsOpen && tip == current));
        marks.InvalidateVisual();
        if(tutorial is null) return;
        window.Unfold(document.Sounds.FirstOrDefault(sound => sound.Name == Tutorial.ShownRecipe));
        GoTo(tutorial.Stops[0]);
    }

    // Goes to what the tip is about, and shows its balloon there. That gets the focus, so that
    // Enter goes on.
    void GoTo(TutorialTip tip) {
        window.SelectForTutorial(tip);
        Show(tip);
        // This is once the row has been made and selected.
        Dispatcher.UIThread.Post(() => {
            if(!IsOpen || tip != current) return;
            ScrollToCurrent();
            balloon.Next.Focus();
        }, DispatcherPriority.Background);
    }

    // Scrolls to what the balloon is about, unless it can be seen already with room for that.
    void ScrollToCurrent() {
        scroller.UpdateLayout();
        if(IsOnPage(current)) {
            foreach(Rect place in FindPlaces(current, (Visual)scroller.Content).Take(1)) {
                double top = scroller.Offset.Y, height = scroller.Viewport.Height;
                double room = Math.Min(Room, height / 3);
                if(place.Top < top + 20 || place.Bottom > top + height - room) {
                    scroller.Offset = scroller.Offset.WithY(Math.Max(0, place.Top - height / 3));
                }
            }
        }
        // Until this has been done, everything is still where it was before scrolling, and the
        // balloon could stay hidden, when it can't get the focus.
        scroller.UpdateLayout();
        Place();
    }

    void Show(TutorialTip tip) {
        current = tip;
        isOpen = true;
        int number = tutorial.NumberOf(tip);
        balloon.Show(tip.Text, number == 0 ? "" : $"{number} of {tutorial.Stops.Count}",
                     tutorial.StopBefore(tip) is not null, tutorial.StopAfter(tip) is null);
        marks.InvalidateVisual();
        Place();
    }

    // Closes the balloon. Continue Tour opens it again.
    public void Close() {
        bool hadFocus = balloon.IsKeyboardFocusWithin;
        isOpen = false;
        Hide();
        if(hadFocus) window.FocusCurrent();
    }

    void Hide() {
        balloon.IsVisible = outline.IsVisible = false;
        continueButton.IsEnabled = true;
        marks.InvalidateVisual();
    }

    // Hides the balloon while something plays, as the script scrolls away from it, and brings it
    // back after that. If "scrollsBack" is true, this scrolls to where it was. What is selected
    // stays, so that Play goes on from where it was paused.
    public void SetPlaying(bool isPlaying, bool scrollsBack) {
        if(isPlaying == this.isPlaying) return;
        this.isPlaying = isPlaying;
        if(tutorial is null) return;
        if(isPlaying) {
            Hide();
            return;
        }
        marks.InvalidateVisual();
        Place();
        if(!isOpen || !scrollsBack) return;
        // This is once the part that it was paused at has been selected, which scrolls to that.
        Dispatcher.UIThread.Post(() => {
            if(IsOpen) ScrollToCurrent();
        }, DispatcherPriority.Background);
    }

    // Shows the tip of the phrase that is clicked, unless some text was selected. While the script
    // plays, a click only moves the audio.
    void OnReleased(object sender, PointerReleasedEventArgs e) {
        if(tutorial is null || isPlaying || e.InitialPressMouseButton != MouseButton.Left) return;
        var box = (e.Source as Visual)?.FindAncestorOfType<TextBox>(includeSelf: true);
        if(box is not null && box.SelectionStart != box.SelectionEnd) return;
        Point point = e.GetPosition(marks);
        TutorialTip clicked = tutorial.Tips.FirstOrDefault(
            tip => tip.Part == TutorialPart.Text &&
                   FindPlaces(tip, marks).Any(place => place.Contains(point)));
        if(clicked is not null) Show(clicked);
    }

    static bool IsOnPage(TutorialTip tip) {
        return tip.Part is TutorialPart.Text or TutorialPart.Loudness or TutorialPart.Bar;
    }

    // Puts the balloon beside what it is about, or hides it while that is scrolled out of sight.
    void Place() {
        if(!IsOpen) return;
        IReadOnlyList<Rect> places = FindPlaces(current, layer);
        bool isShown = places.Count > 0;
        if(isShown && IsOnPage(current)) {
            Rect page = PlaceOf(scroller, layer);
            isShown = places[0].Bottom > page.Top && places[0].Top < page.Bottom;
        }
        balloon.IsVisible = isShown;
        continueButton.IsEnabled = !isShown;
        outline.IsVisible = isShown && current.Part != TutorialPart.Text;
        if(!isShown) return;
        balloon.PointAt(places[0], layer.Bounds.Size);
        Rect around = places[0].Inflate(2);
        if(Canvas.GetLeft(outline) != around.X) Canvas.SetLeft(outline, around.X);
        if(Canvas.GetTop(outline) != around.Y) Canvas.SetTop(outline, around.Y);
        (outline.Width, outline.Height) = (around.Width, around.Height);
    }

    // Returns where on "on" the words or the part of the window that the tip is about are, with a
    // rectangle for each line of text. There are none if it isn't on screen yet.
    IReadOnlyList<Rect> FindPlaces(TutorialTip tip, Visual on) {
        Control row = tip.Entry is null ? null : window.RowOf(tip.Entry);
        Control part = tip.Part switch {
            TutorialPart.Text       => tip.Entry is null ? window.HeadingOf(tip.Heading) : row,
            TutorialPart.Loudness   => FindIn<TextBlock>(row, "loudness"),
            TutorialPart.Bar        => FindIn<Border>(row, "bar"),
            TutorialPart.Takes      => FindTakes(tip.Entry),
            TutorialPart.Panel      => window.FindControl<DockPanel>("PanelFrame"),
            TutorialPart.Transport  => window.FindControl<Border>("Transport"),
            TutorialPart.Navigation => window.FindControl<Control>("NavigationButton"),
            TutorialPart.AudioMenu  => window.FindControl<MenuItem>("AudioMenu"),
            TutorialPart.HelpMenu   => window.FindControl<MenuItem>("HelpMenu"),
            _                       => window.FindControl<MenuItem>("FileMenu"),
        };
        if(part?.IsEffectivelyVisible != true) return [];
        if(tip.Part != TutorialPart.Text) return [PlaceOf(part, on)];

        // A heading may be covered by the same one with its number, and is only marked as a whole.
        if(FindIn<TextBlock>(row, "numbered") is { IsVisible: true } numbered) {
            return TipMarks.FindLines(numbered, numbered.TextLayout, 0, numbered.Text.Length, on);
        }
        if(part is TextBlock heading) {
            return TipMarks.FindLines(heading, heading.TextLayout, tip.Start, tip.Length, on);
        }
        // While a recipe is hidden, only the comment and the name of its sound are there.
        int start = tip.Start;
        if(FindIn<StackPanel>(row, "folded") is { IsVisible: true } folded) {
            if(tip.Entry is not SoundEntry { Folded: FoldedSound shown } ||
               !shown.Shows(tip.Start, tip.Length)) {
                return [];
            }
            FoldedBox box = folded.GetVisualDescendants().OfType<FoldedBox>()
                                  .First(found => found.IsName == start >= shown.NameStart);
            part = box;
            start -= box.Start;
        }
        TextPresenter words =
            part.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault();
        return words is null ? []
            : TipMarks.FindLines(words, words.TextLayout, start,
                                 Math.Min(tip.Length, words.Text.Length - start), on);
    }

    // Returns the row with the entry's takes, or null if the panel has something else.
    Control FindTakes(TextEntry entry) {
        return window.FindControl<ContentControl>("PlayStrip").GetVisualDescendants()
                     .OfType<TakesRow>().FirstOrDefault(row => row.DataContext == entry);
    }

    static T FindIn<T>(Control row, string name) where T: Control {
        return row?.GetVisualDescendants().OfType<T>()
                  .FirstOrDefault(control => control.Classes.Contains(name));
    }

    static Rect PlaceOf(Visual part, Visual on) {
        return new Rect(part.Bounds.Size).TransformToAABB(
            part.TransformToVisual(on) ?? Matrix.Identity);
    }
}
