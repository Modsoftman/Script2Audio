// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The settings panel for one comment, with an as-written editor and the gap and wrap controls.

using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

public class CommentPanel(TextEntry entry, CommentText comment) {
    public TextEntry Entry { get; } = entry;
    public CommentText Comment { get; set; } = comment;
}

public class CommentEditor: StackPanel {
    readonly GapRow above, below;
    readonly ComboBox mode = new() {
        ItemsSource = new[] { "Script width", "Panel width", "Number of characters" },
    };
    readonly TextBox characters = new();
    readonly Button rewrap = new() { Content = "Rewrap" };
    readonly Button uncomment = new() { Content = "Uncomment", Name = "UncommentButton" };
    readonly TextBlock invalid = new() {
        Text = "Enter one complete comment to apply the edit.",
        TextWrapping = TextWrapping.Wrap,
        IsVisible = false,
    };
    bool showing;

    // The comment as the script last had it, to tell when something else has changed it.
    string known;

    internal TextBox Editor { get; } = new() {
        Name = "CommentTextBox", AcceptsReturn = true, NewLine = "\n",
        TextWrapping = TextWrapping.Wrap, Classes = { "long" },
        IsUndoEnabled = false,
    };

    MainWindow Window => this.FindAncestorOfType<MainWindow>();

    public CommentEditor() {
        Spacing = 6;
        ScrollViewer.SetVerticalScrollBarVisibility(Editor, ScrollBarVisibility.Auto);
        TextSizes.SetMinWidth(characters, 52);
        above = new GapRow("Gap above", count => Window?.SetCommentGap(true, count));
        below = new GapRow("Gap below", count => Window?.SetCommentGap(false, count));
        invalid.Classes.Add("note");
        AutomationProperties.SetName(Editor, "Comment as written");
        AutomationProperties.SetName(mode, "Wrap to");
        AutomationProperties.SetName(characters, "Wrap width in characters");
        var width = new StackPanel {
            Orientation = Orientation.Horizontal, Spacing = 5,
            Children = { characters, Label("chars") },
        };
        var wrap = new WrapPanel {
            ItemSpacing = 5, LineSpacing = 4, Children = { Label("Wrap to"), mode, width, rewrap },
        };
        uncomment.HorizontalAlignment = HorizontalAlignment.Left;
        Children.Add(above);
        Children.Add(new StackPanel {
            Children = { Editor, new SizeHandle { Box = Editor, Kind = "Comment" } },
        });
        Children.Add(below);
        Children.Add(invalid);
        Children.Add(wrap);
        Children.Add(uncomment);

        Editor.PropertyChanged += (_, change) => {
            if(change.Property != TextBox.TextProperty || showing) return;
            string text = Editor.Text ?? "";
            invalid.IsVisible = Window?.ApplyCommentText(text) == false;
            if(!invalid.IsVisible) known = text.ReplaceLineEndings("\n");
            rewrap.IsEnabled = !invalid.IsVisible && mode.IsEnabled;
        };
        mode.SelectionChanged += (_, _) => {
            if(!showing && mode.IsEnabled && mode.SelectedIndex >= 0) {
                int.TryParse(characters.Text, out int count);
                Window?.SetCommentWrap((CommentWrapMode)mode.SelectedIndex, count);
            }
        };
        CommitNumber(characters,
                     count => Window?.SetCommentWrap(CommentWrapMode.Characters, count));
        rewrap.Click += (_, _) => Window?.RewrapComment();
        uncomment.Click += (_, _) => Window?.UncommentInPanel();
        // The script may have changed a moment ago, and a draft can't replace what it has now.
        Editor.GotFocus += (_, _) => Window?.RefreshCommentEditor();
        Editor.SizeChanged += (_, _) => Window?.QueueCommentMeasure();
    }

    // KeptPanels uses this again for the next comment, where a draft of the last one could replace
    // what that says.
    protected override void OnDataContextChanged(EventArgs e) {
        base.OnDataContextChanged(e);
        showing = true;
        Editor.Text = known = null;
        invalid.IsVisible = false;
        showing = false;
    }

    // An unfinished draft stays until the comment is changed elsewhere, or "resetText" is true.
    internal void Show(CommentPanel panel, CommentGap upper, CommentGap lower, bool isReadOnly,
                       bool canUncomment, CommentWrapMode wrapMode, int count, bool resetText) {
        showing = true;
        string text = panel.Comment.Read(panel.Entry);
        if(resetText || text != known) {
            invalid.IsVisible = false;
            if(Editor.Text != text) Editor.Text = text;
            known = text;
        }
        Editor.IsReadOnly = isReadOnly;
        above.Show(upper, isReadOnly);
        below.Show(lower, isReadOnly);
        mode.IsEnabled = !isReadOnly && !panel.Comment.IsBlock;
        mode.SelectedIndex = (int)wrapMode;
        characters.IsEnabled = mode.IsEnabled && wrapMode == CommentWrapMode.Characters;
        if(!characters.IsFocused || !characters.IsEnabled) characters.Text = count.ToString();
        rewrap.IsEnabled = mode.IsEnabled && !invalid.IsVisible;
        uncomment.IsEnabled = !isReadOnly && canUncomment;
        showing = false;
    }

    static TextBlock Label(string text) => new() {
        Text = text, VerticalAlignment = VerticalAlignment.Center, Classes = { "label" },
    };

    static void CommitNumber(TextBox box, Action<int> commit) {
        void Apply() {
            if(box.IsEnabled) commit(int.TryParse(box.Text, out int number) ? number : -1);
        }
        box.LostFocus += (_, _) => Apply();
        box.KeyDown += (_, e) => {
            if(e.Key != Key.Enter) return;
            e.Handled = true;
            Apply();
        };
    }

    sealed class GapRow: DockPanel {
        readonly Button less = new() {
            Content = "−", CornerRadius = new CornerRadius(5, 0, 0, 5),
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        readonly Button more = new() {
            Content = "+", CornerRadius = new CornerRadius(0, 5, 5, 0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        readonly TextBox count = new() {
            CornerRadius = new CornerRadius(0), TextAlignment = TextAlignment.Center,
            BorderThickness = new Thickness(0, 1), Padding = new Thickness(4, 2),
        };
        int shown;

        public GapRow(string label, Action<int> change) {
            Classes.Add("comment-gap");
            TextSizes.SetWidth(count, 46);
            TextSizes.SetWidth(less, 27);
            TextSizes.SetWidth(more, 27);
            var controls = new StackPanel {
                Orientation = Orientation.Horizontal, Children = { less, count, more },
            };
            SetDock(controls, Dock.Right);
            Children.Add(controls);
            Children.Add(Label(label));
            AutomationProperties.SetName(less, $"Decrease {label.ToLowerInvariant()}");
            AutomationProperties.SetName(more, $"Increase {label.ToLowerInvariant()}");
            AutomationProperties.SetName(count, $"{label} in blank lines");
            ToolTip.SetTip(count, "Number of blank lines. Type a count and press Enter.");
            less.Click += (_, _) => change(shown - 1);
            more.Click += (_, _) => change(shown + 1);
            CommitNumber(count, value => {
                if(value != shown) change(value);
                count.Text = shown.ToString();
            });
        }

        public void Show(CommentGap gap, bool isReadOnly) {
            shown = gap.Count;
            IsEnabled = gap.HasNeighbor && !isReadOnly;
            count.IsEnabled = gap.Count > gap.Least || gap.CanOpen;
            if(!count.IsFocused || !count.IsEffectivelyEnabled) count.Text = shown.ToString();
            less.IsEnabled = gap.Count > gap.Least;
            more.IsEnabled = gap.CanOpen && gap.Count < CommentGap.MaxEnteredCount;
        }
    }
}
