// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Puts a dotted line under the words of the script that have a pronunciation, and shows how one is
// said while the pointer is over it. It only looks at the dialogs that are on screen, so that a
// long script is as fast as a short one.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

public class PronunciationMarks {
    readonly Func<ScriptDocument> document;
    readonly ScrollViewer scroller;
    readonly ItemsControl entries;
    readonly TipMarks marks;

    // The box with the tooltip, and the word that it is about, or null for both.
    TextBox tipBox;
    PronouncedWord tipWord;

    // "document" returns the one that "window" has open.
    public PronunciationMarks(MainWindow window, Func<ScriptDocument> document) {
        this.document = document;
        scroller = window.FindControl<ScrollViewer>("ScriptScroller");
        entries = window.FindControl<ItemsControl>("EntriesList");
        marks = window.FindControl<TipMarks>("PronunciationMarks");
        marks.FindPhrases = () => FindWords().Select(found => (found.Lines, false));
        window.LayoutUpdated += (_, _) => {
            if(HasAny) marks.InvalidateVisual();
        };
        scroller.ScrollChanged += (_, _) => Update();
        // The text boxes handle these themselves.
        ((Control)scroller.Content).AddHandler(InputElement.PointerMovedEvent, OnMoved,
                                               RoutingStrategies.Bubble, handledEventsToo: true);
    }

    bool HasAny => document()?.Pronunciations.Count > 0;

    // Shows the words again, after any change to the script or to what can be seen of it.
    public void Update() {
        marks.InvalidateVisual();
        ShowTip(null, null);
    }

    // Returns the words on screen that have a pronunciation, with the box that each is in, and
    // where it is on the marks, with a rectangle for each line.
    public IEnumerable<(TextBox Box, PronouncedWord Word, IReadOnlyList<Rect> Lines)>
        FindWords() {
        if(!HasAny) yield break;
        int count = entries.ItemCount;
        for(int i = FindFirstRow(count); i < count; i++) {
            Control row = entries.ContainerFromIndex(i);
            if(row is null || TopOf(row) > scroller.Viewport.Height) yield break;
            // The text can be changed a moment before the box shows it.
            TextBox box = row.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();
            if(row.DataContext is not ScriptEntry entry || box?.Text != entry.Text) continue;
            IReadOnlyList<PronouncedWord> words = entry.PronouncedWords;
            if(words.Count == 0) continue;
            TextPresenter text =
                box.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault();
            if(text is null) continue;
            foreach(PronouncedWord word in words) {
                yield return (box, word, TipMarks.FindLines(text, text.TextLayout, word.Start,
                                                            word.Length, marks));
            }
        }
    }

    // Returns the index of the first of the "count" rows that can be seen, or "count" if there is
    // none. They are in order from the top of the page down.
    int FindFirstRow(int count) {
        int first = 0, end = count;
        while(first < end) {
            int middle = (first + end) / 2;
            Control row = entries.ContainerFromIndex(middle);
            if(row is not null && TopOf(row) + row.Bounds.Height < 0) {
                first = middle + 1;
            } else {
                end = middle;
            }
        }
        return first;
    }

    // Returns how far the top of the row is below the top of what can be seen of the page.
    double TopOf(Control row) => row.TranslatePoint(default, scroller)?.Y ?? 0;

    void OnMoved(object sender, PointerEventArgs e) {
        if(!HasAny) return;
        Point point = e.GetPosition(marks);
        var box = (e.Source as Visual)?.FindAncestorOfType<TextBox>(includeSelf: true);
        if(box?.DataContext is not ScriptEntry) {
            ShowTip(null, null);
            return;
        }
        (TextBox Box, PronouncedWord Word, IReadOnlyList<Rect> Lines) found = FindWords()
            .FirstOrDefault(found => found.Box == box &&
                                     found.Lines.Any(line => line.Contains(point)));
        ShowTip(found.Box, found.Word);
    }

    // Has the box say how the word is said, or nothing if that is null.
    void ShowTip(TextBox box, PronouncedWord word) {
        if(box == tipBox && word == tipWord) return;
        // Without this, the tooltip would stay where it was for the last word.
        if(tipBox is not null) {
            ToolTip.SetIsOpen(tipBox, false);
            tipBox.ClearValue(ToolTip.TipProperty);
            tipBox.ClearValue(ToolTip.ServiceEnabledProperty);
        }
        (tipBox, tipWord) = (box, word);
        if(box is not null) {
            ToolTip.SetServiceEnabled(box, true);
            ToolTip.SetTip(box, $"Said as “{word.Pronunciation.Replacement.Trim()}”");
        }
    }
}
