// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The help for F1, which is about whatever has the cursor or the focus, and the ? button of the
// dialogs, the panel and the controls for the whole script, which is about all of what it is in.

using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

public class HelpLink {
    // What the help has about a control and everything in it, as HelpTopic.Parse reads it. The
    // nearest one around the focus counts.
    public static readonly AttachedProperty<string> TopicProperty =
        AvaloniaProperty.RegisterAttached<HelpLink, Control, string>("Topic");

    // Whether a text box has a recipe, with or without its brackets, so that the help is about the
    // word that the cursor is at.
    public static readonly AttachedProperty<bool> HasRecipeProperty =
        AvaloniaProperty.RegisterAttached<HelpLink, TextBox, bool>("HasRecipe");

    // The XAML of the main window uses the properties, so this runs before any window is there. A
    // list that is open is a TopLevel of its own. Being the first to see the key, before any
    // control or window, is what has it always work.
    static HelpLink() {
        InputElement.KeyDownEvent.AddClassHandler<TopLevel>(
            OnKeyDown, RoutingStrategies.Tunnel);
    }

    public static string GetTopic(Control control) => control.GetValue(TopicProperty);
    public static void SetTopic(Control control, string value) =>
        control.SetValue(TopicProperty, value);

    public static bool GetHasRecipe(TextBox box) => box.GetValue(HasRecipeProperty);
    public static void SetHasRecipe(TextBox box, bool value) =>
        box.SetValue(HasRecipeProperty, value);

    static async void OnKeyDown(TopLevel sender, KeyEventArgs e) {
        if(e.Handled || e.Key != Key.F1 || e.KeyModifiers != KeyModifiers.None) return;
        // While a rhythm is tapped, it is a key like any other.
        if(sender is TapWindow { TakesKeys: true }) return;
        e.Handled = true;
        await ShowAsync(e.Source as StyledElement ?? sender);
    }

    // Shows the help about "from", or what is around it.
    public static async Task ShowAsync(StyledElement from) {
        HelpTopic topic = FindTopic(from) ?? new HelpTopic(HelpPages.Help, null);
        Window window = null;
        for(StyledElement at = from; at is not null; at = Around(at)) {
            if(at is not Window found) continue;
            window ??= found;
            if(found is MainWindow main) await main.ShowHelpAsync(topic, window);
        }
    }

    // Returns null if there is nothing about "from" in particular.
    public static HelpTopic FindTopic(StyledElement from) {
        for(StyledElement at = from; at is not null; at = Around(at)) {
            if(TopicOf(at) is HelpTopic topic) return topic;
        }
        return null;
    }

    static HelpTopic TopicOf(StyledElement element) {
        switch(element) {
        case TextBox box when GetHasRecipe(box) && SynthRecipe.IsRecipe(box.Text ?? ""):
            // This has the brackets.
            string text = box.Text;
            int start = text.IndexOf('[') + 1, end = text.IndexOf(']');
            if(end < 0) end = text.Length;
            return HelpTopic.ForRecipe(text[start..end],
                                       Math.Clamp(box.CaretIndex, start, end) - start);
        case TextBox box when GetHasRecipe(box) && TopLevel.GetTopLevel(box) is SynthWindow:
            return HelpTopic.ForRecipe(box.Text ?? "", box.CaretIndex);
        // The text of an entry in the script, or its row, if that is selected without the cursor.
        case FoldedBox { DataContext: TextEntry entry } box:
            return HelpTopic.ForEntry(entry, box.Start + box.CaretIndex);
        case TextBox { DataContext: TextEntry entry } box when box.Classes.Contains("line"):
            return HelpTopic.ForEntry(entry, box.CaretIndex);
        // Everything in the panel, with its ?, which is above the settings and not in them.
        case DockPanel { Name: "PanelFrame" } frame:
            object shown = frame.FindControl<ContentControl>("EntryPanel").Content;
            if((shown as CommentPanel)?.Entry is TextEntry comment) shown = comment;
            if(shown is TextEntry current) return HelpTopic.ForEntry(current, null);
            if(shown is MetadataForm) return HelpTopic.Parse("metadata");
            break;
        case ContentPresenter { Content: TextEntry entry } row when row.Parent is ItemsControl:
            return HelpTopic.ForEntry(entry, null);
        }
        return element is Control control && GetTopic(control) is string topic
            ? HelpTopic.Parse(topic) : null;
    }

    // What an element is in, which for a list that is open is the box that it belongs to, and for a
    // dialog the window that it is over.
    static StyledElement Around(StyledElement element) {
        return element is Window window ? window.Owner as Window
             : element.Parent ?? element.TemplatedParent as StyledElement ??
               (element as Visual)?.GetVisualParent() as StyledElement ??
               (element as PopupRoot)?.ParentTopLevel;
    }
}

// The ? in a corner of a dialog, or of a part of the main window. It is about the nearest thing
// around it that has a topic.
public class HelpButton: Button {
    protected override Type StyleKeyOverride => typeof(Button);

    public HelpButton() {
        Content = "?";
        Classes.Add("help");
        // The cursor stays where it is, so that F1 still is about that.
        Focusable = false;
        AutomationProperties.SetName(this, "Help");
        ToolTip.SetTip(this, "Help about this window. F1 is about where the cursor is.");
    }

    protected override async void OnClick() {
        base.OnClick();
        await HelpLink.ShowAsync(this);
    }
}
