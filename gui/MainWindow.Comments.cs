// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Connects the selected comment and its editor to the script, the history and the text layout.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Avalonia.VisualTree;

public partial class MainWindow {
    CommentWrapMode commentWrapMode;
    int commentWrapCharacters = 72;
    bool commentMeasureQueued;

    CommentPanel SelectedComment => entryPanel?.Content as CommentPanel;
    CommentEditor CommentEditor => entryPanel?.GetVisualDescendants().OfType<CommentEditor>()
        .FirstOrDefault(editor => editor.IsVisible && ReferenceEquals(editor.DataContext,
                                                                     SelectedComment));

    CommentText? CommentForPanel(TextEntry entry, int position) {
        if(entry is null) return null;
        CommentText? comment = CommentText.At(entry.Text, position);
        if(comment is null && entry.IsComment && !CommentTyping.IsUnderComment(entry, position)) {
            comment = CommentText.Find(entry.Text).LastOrDefault();
        }
        if(comment is CommentText range && range.Length > 0 && !entry.IsRecipeComment(range) &&
           (!IsFolded(entry) || ((SoundEntry)entry).Folded.Shows(range.Start, range.Length) ||
            entry.IsComment)) {
            return range;
        }
        return null;
    }

    void FollowCommentAt(TextEntry entry, int position) {
        if(entry != current || entry is null || CommentEditor?.Editor.IsFocused == true) return;
        if(CommentForPanel(entry, position) is CommentText range) {
            if(SelectedComment is not { } shown || shown.Entry != entry ||
               shown.Comment.Start != range.Start || shown.Comment.IsBlock != range.IsBlock) {
                entryPanel.Content = new CommentPanel(entry, range);
                ShowPanelTop();
                ShowTakesSoon();
                QueueCommentMeasure();
            }
        } else if(SelectedComment is not null) {
            entryPanel.Content = entry is MetadataEntry
                ? new MetadataForm(Document, history.DoTyping) : entry;
            FollowMetadata();
            ShowPanelTop();
            ShowTakesSoon();
        }
    }

    bool TryMoveCommentSelection(TextEntry entry, int direction) {
        List<CommentText> comments = CommentText.Find(entry.Text);
        comments.RemoveAll(entry.IsRecipeComment);
        if(IsFolded(entry) && entry is SoundEntry { Folded: { } folded }) {
            comments.RemoveAll(comment => !folded.Shows(comment.Start, comment.Length));
        }
        if(comments.Count == 0) return false;
        var stops = new List<int>();
        int next = 0;
        foreach(CommentText comment in comments) {
            if(next < comment.Start) stops.Add(next);
            stops.Add(comment.Start);
            next = comment.End + 1;
        }
        if(next < entry.Text.Length) stops.Add(next);
        int from = stops.FindLastIndex(stop => stop <= currentPosition);
        int to = from + direction;
        if(to < 0 || to >= stops.Count) return false;
        Pass(() => GoToEntry(entry, stops[to], hasCursor: false));
        return true;
    }

    // The range may have grown while the user was typing in either editor.
    CommentPanel CurrentComment() {
        if(SelectedComment is not { } panel ||
           !Document.ListOf(panel.Entry).Contains(panel.Entry) ||
           CommentText.At(panel.Entry.Text, panel.Comment.Start) is not { } comment) return null;
        panel.Comment = comment;
        return panel;
    }

    internal void RefreshCommentEditor(bool resetText = false) {
        if(CommentEditor is not CommentEditor editor || CurrentComment() is not { } selected) {
            return;
        }
        BlankLines lines = blanks ?? new BlankLines(Document);
        CommentGap above = lines.Around(selected.Entry, selected.Comment, above: true);
        CommentGap below = lines.Around(selected.Entry, selected.Comment, above: false);
        int count = commentWrapMode == CommentWrapMode.Characters ? commentWrapCharacters :
            ApproximateCharacters(MeasureComment(selected.Entry,
                commentWrapMode == CommentWrapMode.PanelWidth ? editor.Editor : null));
        editor.Show(selected, above, below, IsReadOnly, CanUncomment(selected), commentWrapMode,
                    count, resetText);
    }

    internal void QueueCommentMeasure() {
        if(commentMeasureQueued || SelectedComment is null) return;
        commentMeasureQueued = true;
        Dispatcher.UIThread.Post(() => {
            commentMeasureQueued = false;
            RefreshCommentEditor();
        }, DispatcherPriority.Loaded);
    }

    internal bool ApplyCommentText(string text) {
        if(IsReadOnly || CurrentComment() is not { } panel) return false;
        text = text.ReplaceLineEndings("\n");
        if(!panel.Comment.Replace(panel.Entry, text, FoldedForComment(panel.Entry))) return false;
        if(CurrentComment() is { } edited && edited.Comment.Read(edited.Entry) != text) {
            RefreshCommentEditor(resetText: true);
        }
        return true;
    }

    static bool CanUncomment(CommentPanel panel) => panel.Entry.IsComment;

    FoldedSound FoldedForComment(TextEntry entry) =>
        IsFolded(entry) ? ((SoundEntry)entry).Folded : null;

    internal void UncommentInPanel() {
        if(!IsReadOnly && CurrentComment() is { } panel && CanUncomment(panel)) ToggleComment();
    }

    internal void SetCommentGap(bool above, int count) {
        if(IsReadOnly || CurrentComment() is not { } panel) return;
        var gaps = new BlankLines(Document);
        CommentGap existing = gaps.Around(panel.Entry, panel.Comment, above);
        if(!existing.HasNeighbor || count == existing.Count || count < existing.Least ||
           count > existing.Count && (!existing.CanOpen ||
                                      count > CommentGap.MaxEnteredCount)) return;
        (TextEntry entry, int position) = (panel.Entry, panel.Comment.Start);
        history.Do(() => (entry, position) =
                       gaps.SetAround(panel.Entry, panel.Comment, above, count),
                   description: above ? "Change the gap above a comment"
                                      : "Change the gap below a comment");
        // Blank lines aren't text, so the document doesn't say that they changed.
        ShowBlanks();
        RefreshSoon();
        if(entry != panel.Entry || position != panel.Comment.Start || CurrentComment() is null) {
            GoToEntry(entry, position);
        } else {
            RefreshCommentEditor();
        }
    }

    internal void SetCommentWrap(CommentWrapMode mode, int count) {
        if(IsReadOnly) return;
        if(mode == CommentWrapMode.Characters && count > 0) commentWrapCharacters = count;
        commentWrapMode = mode;
        WindowSettings?.WriteCommentWrap(mode, commentWrapCharacters);
        RefreshCommentEditor();
    }

    internal void RewrapComment() {
        if(IsReadOnly || CurrentComment() is not { Comment.IsBlock: false } panel) return;
        UpdateLayout();
        Func<string, bool> fits = commentWrapMode == CommentWrapMode.Characters
            ? line => new StringInfo(line).LengthInTextElements <= commentWrapCharacters
            : MeasureComment(panel.Entry,
                commentWrapMode == CommentWrapMode.PanelWidth ? CommentEditor?.Editor : null);
        string original = panel.Comment.Read(panel.Entry);
        string wrapped = CommentText.Rewrap(original, fits);
        if(wrapped == original) return;
        history.Do(() => panel.Comment.Replace(panel.Entry, wrapped, FoldedForComment(panel.Entry)),
                   description: "Rewrap comment");
        RefreshCommentEditor(resetText: true);
    }

    bool HasLineComments() => Document.Page.Any(entry =>
        CommentText.Find(entry.Text).Exists(comment => !comment.IsBlock &&
                                                       !entry.IsRecipeComment(comment)));

    void OnWrapComments(object sender, RoutedEventArgs e) {
        if(IsReadOnly || !HasLineComments()) return;
        UpdateLayout();
        CommentPanel panel = CurrentComment();
        int index = panel is null ? -1 : CommentText.Find(panel.Entry.Text).IndexOf(panel.Comment);
        int changed = 0, skipped = 0;
        var measures = Document.Page.Where(entry => entry.AttachedComments.Count > 0)
            .ToDictionary(entry => entry, entry => MeasureComment(entry));
        history.Do(() => (changed, skipped) = Document.WrapComments(
                       (entry, line) => measures[entry](line)),
                   description: "Wrap all comments");
        if(index >= 0) panel.Comment = CommentText.Find(panel.Entry.Text)[index];
        RefreshCommentEditor(resetText: true);
        status.Text = $"Comments wrapped: {changed}. Skipped for script or layout: {skipped}.";
    }

    Func<string, bool> MeasureComment(TextEntry entry, TextBox panelBox = null) {
        Control row = RowOf(entry);
        TextBox box = panelBox;
        if(box is null && row is { IsEffectivelyVisible: true }) {
            box = IsFolded(entry)
                ? row.GetVisualDescendants().OfType<FoldedBox>()
                     .FirstOrDefault(part => !part.IsName && part.IsEffectivelyVisible)
                : BoxIn(row);
        }
        TextPresenter presenter =
            box?.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault();
        double width = CommentWidth(entry, box, panelBox is not null);
        Typeface typeface;
        double size;
        FontFeatureCollection features = null;
        if(panelBox is not null) {
            typeface = new Typeface(panelBox.FontFamily, panelBox.FontStyle, panelBox.FontWeight,
                                    panelBox.FontStretch);
            size = panelBox.FontSize;
        } else {
            LineStyle whole = box is FoldedBox ? LineStyle.Remark : entry.Look.Style;
            LineStyle part = entry.IsComment ? LineStyle.Comment : LineStyle.Remark;
            LineStyles styles = presenter is null
                ? LineStyles.Of(this, textSize) : LineStyles.Of(presenter);
            var props = styles.Get(part, whole, false);
            typeface = props.Typeface;
            size = props.FontRenderingEmSize;
            features = props.FontFeatures;
        }
        double spacing = presenter?.LetterSpacing ?? 0;
        FlowDirection direction = presenter?.FlowDirection ?? FlowDirection;
        return line => {
            using var layout = new TextLayout(line, typeface, size, Brushes.Black,
                flowDirection: direction, letterSpacing: spacing, fontFeatures: features);
            return layout.WidthIncludingTrailingWhitespace <= width;
        };
    }

    // Left-aligned boxes can be shorter than the room they were given, particularly the comments
    // outside folded sounds. Use the room allocated by the row, including when rejoining lines.
    double CommentWidth(TextEntry entry, TextBox box, bool inPanel) {
        if(inPanel && box.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault()
               is { Viewport.Width: > 0 } scroll) return scroll.Viewport.Width;
        if(box is not null) {
            double slot = box is FoldedBox && box.GetVisualParent() is StackPanel parent
                ? parent.Bounds.Width - box.Margin.Left - box.Margin.Right : box.Bounds.Width;
            double width = slot - box.Padding.Left - box.Padding.Right -
                           box.BorderThickness.Left - box.BorderThickness.Right;
            if(width > 0 && double.IsFinite(width)) return width;
        }
        // Rows not made yet have the pane's viewport minus the bar and the normal row padding.
        string key = entry is ScriptEntry ? "EntryPadding" :
                     IsFolded(entry) ? "FoldedMargin" : "LinePadding";
        var padding = (Thickness)this.FindResource(ActualThemeVariant, key);
        return Math.Max(1, scroller.Viewport.Width - 4 - padding.Left - padding.Right);
    }

    static int ApproximateCharacters(Func<string, bool> fits) {
        const string sample = "The quick brown fox jumps over the lazy dog. ";
        string text = string.Concat(Enumerable.Repeat(sample, 64));
        int low = 1, high = text.Length;
        while(low < high) {
            int middle = (low + high + 1) / 2;
            if(fits(text[..middle])) low = middle;
            else high = middle - 1;
        }
        return low;
    }

    bool CanMoveSelectedComment(int direction) {
        return !IsReadOnly && CurrentComment() is { } selected &&
               BlankLines.CanMoveComment(Document, selected.Entry, selected.Comment, direction);
    }

    void MoveSelectedComment(int direction) {
        if(CurrentComment() is not { } selected) return;
        PauseMix(goToEntry: false);
        (TextEntry entry, int position) = (selected.Entry, selected.Comment.Start);
        bool hasCursor = lastTextBox is { IsFocused: true } && IsEntryBox(lastTextBox) &&
                         lastTextBox.DataContext == entry;
        int offset = Math.Clamp(FindCursor() - position, 0, selected.Comment.Length);
        // As in MoveCurrent, leaving the text has to be before this step.
        if(hasCursor) RowOf(entry).Focus();
        var gaps = new BlankLines(Document);
        history.Do(() => (entry, position) = gaps.MoveComment(
                       selected.Entry, selected.Comment, direction),
                   description: "Move comment");
        GoToEntry(entry, hasCursor ? position + offset : position, hasCursor: hasCursor);
    }

    void DeleteSelectedComment() {
        if(CurrentComment() is not { } selected) return;
        TextEntry entry = selected.Entry;
        var list = Document.ListOf(entry);
        int index = list.IndexOf(entry);
        history.Do(() => Document.DeleteComment(entry, selected.Comment),
                   description: "Delete comment");
        ShowInPanel(null);
        if(list.Contains(entry)) {
            GoToEntry(entry, Math.Min(selected.Comment.Start, entry.Text.Length));
        } else if(list.Count > 0) {
            SelectEntry((TextEntry)list[Math.Min(index, list.Count - 1)]);
        }
    }

    // Goes to what comes after the comment that has the cursor, and makes room for it if there is
    // nothing yet in the section. Returns false if the cursor isn't in a comment.
    bool ExitComment(TextBox box, TextEntry entry) {
        if(!CanEditAtCaret(box, entry) ||
           CommentText.At(entry.Text, CaretOf(box)) is not { } range) {
            return false;
        }
        // Everything under it would be part of it.
        if(!range.IsClosed) return true;
        if(range.End + 1 < entry.Text.Length) {
            PutCursor(box, entry, range.End + 1);
            return true;
        }
        TextEntry next = Document.Page.SkipWhile(row => row != entry).Skip(1)
            .FirstOrDefault(row => row.Text != "" && !IsInFolded(row));
        if(entry is OptionsEntry ||
           next is not null && BlankLines.SectionOf(next) == BlankLines.SectionOf(entry)) {
            if(next is not null) GoToEntry(next, 0);
            return true;
        }
        if(entry.IsComment) {
            return Retype(box, entry, (entry.Text + "\n", entry.Text.Length + 1));
        }
        AddUnderComment(entry);
        return true;
    }

    // Puts the cursor on a line of its own under an entry that ends with a comment.
    void AddUnderComment(TextEntry entry) {
        BlankGap gap = blanks?.After(entry);
        if(gap is not null && blanks.CountAt(gap) > 0) {
            GoToBlank(gap, 0);
            return;
        }
        TextEntry added = null;
        history.Do(() => added = Document.AddEmptyAfter(entry));
        GoToEntry(added, 0);
    }
}
