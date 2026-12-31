// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Shows its DataContext with the first of its templates that is for it, and keeps the controls for
// the next thing of that kind. Making the panel of an entry takes several times as long as filling
// it in, which made going from one entry to the next slow.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.LogicalTree;
using Avalonia.Metadata;
using Avalonia.VisualTree;

public class KeptPanels: Panel {
    readonly Dictionary<IDataTemplate, Control> kept = new();

    // The one of those that can be seen, or null.
    IDataTemplate shown;

    [Content]
    public List<IDataTemplate> Templates { get; } = [];

    // The only one, for a template that is a resource.
    public IDataTemplate Template {
        init => Templates.Add(value);
    }

    protected override void OnDataContextChanged(EventArgs e) {
        base.OnDataContextChanged(e);
        Show();
    }

    protected override void OnAttachedToLogicalTree(LogicalTreeAttachmentEventArgs e) {
        base.OnAttachedToLogicalTree(e);
        Show();
    }

    void Show() {
        Clear();
        // What is made before this is in the window never finds the window that it is bound to.
        if(!((ILogical)this).IsAttachedToLogicalTree || DataContext is not object data) return;
        shown = Templates.Find(template => template.Match(data));
        if(shown is null) return;
        if(!kept.TryGetValue(shown, out Control panel)) {
            // What the template makes can say itself whether it is there, so this hides a panel
            // around it.
            kept[shown] = panel = new Panel { Children = { shown.Build(data) } };
            Children.Add(panel);
        }
        panel.DataContext = data;
        panel.IsVisible = true;
    }

    // Hides what is shown, and leaves nothing of what it was about in it, so that it neither follows
    // that nor can change it while nobody sees it, and starts out empty for what is next.
    void Clear() {
        if(shown is null) return;
        Control panel = kept[shown];
        if(panel.IsKeyboardFocusWithin) {
            // What is typed next would otherwise go into another entry.
            Children.Remove(panel);
            kept.Remove(shown);
        } else {
            foreach(Visual part in panel.GetVisualDescendants()) {
                if(part is ComboBox { IsDropDownOpen: true } list) list.IsDropDownOpen = false;
                if(part is ScrollViewer scroller) scroller.Offset = default;
            }
            panel.IsVisible = false;
        }
        panel.DataContext = null;
        shown = null;
    }
}


// COMMENT PANEL
// What the panel shows for "Entry", which is only a comment, in place of its settings.
public record CommentPanel(TextEntry Entry);
