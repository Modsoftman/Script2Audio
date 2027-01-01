// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// A message box, which Avalonia doesn't have: a heading, what there is to say, a warning if
// something went wrong or would be lost, and the buttons.

using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;

public class MessageWindow: Window {
    MessageWindow(string heading, string text, string warning, string detail, string danger,
                  string[] buttons) {
        Title = "script2audio";
        Width = 446;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        CanResize = false;
        ShowInTaskbar = false;

        var body = new StackPanel {
            Margin   = new Thickness(20, 17, 20, 20),
            Spacing  = 10,
            Children = { new TextBlock { Text = heading, Classes = { "headline" } } },
        };
        if(!string.IsNullOrEmpty(text)) body.Children.Add(MakeText(text));
        if(warning is not null || detail is not null) {
            body.Children.Add(MakeWarning(warning, detail));
        }
        var row = new StackPanel {
            Orientation         = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment   = VerticalAlignment.Center,
            Spacing             = 8,
        };
        for(int i = 0; i < buttons.Length; i++) {
            string answer = buttons[i];
            var button = new Button {
                Content   = answer,
                MinWidth  = 80,
                IsDefault = i == 0,
                IsCancel  = i == buttons.Length - 1,
                HorizontalContentAlignment = HorizontalAlignment.Center,
            };
            button.Classes.Set("danger", answer == danger);
            button.Click += (_, _) => Close(answer);
            row.Children.Add(button);
        }
        var footer = new Border { Classes = { "footer" }, Child = row };
        Grid.SetRow(footer, 1);
        Content = new Grid {
            RowDefinitions = new RowDefinitions("*,Auto"),
            Children       = { new ScrollViewer { Content = body }, footer },
        };
    }

    static TextBlock MakeText(string text) => new() {
        Text = text, TextWrapping = TextWrapping.Wrap,
    };

    // Either can be null. The sign is beside the first that isn't.
    static Border MakeWarning(string warning, string detail) {
        TextBlock first = MakeText(warning ?? detail);
        if(warning is not null) first.Classes.Add("what");
        var texts = new StackPanel {
            Spacing  = 5,
            Children = {
                new DockPanel { Children = { new Path { Classes = { "sign" } }, first } },
            },
        };
        if(warning is not null && detail is not null) texts.Children.Add(MakeText(detail));
        return new Border { Classes = { "warning" }, Child = texts };
    }

    // Shows a message over "owner" until one of "buttons" is pressed, and returns its text. Enter
    // presses the first and Escape the last. Returns null if the window is closed instead.
    // "heading" says in a few words what it is about, and "text", which can be empty, the rest.
    // "warning" is what the user would lose, in a red box, with more about it in "detail".
    // "danger" is the button that loses it, which is red. These three can be null.
    public static Task<string> AskAsync(Window owner, string heading, string text, string[] buttons,
                                        string warning = null, string detail = null,
                                        string danger = null) {
        return new MessageWindow(heading, text, warning, detail, danger, buttons)
            .ShowDialog<string>(owner);
    }

    // Says something that there is nothing to decide about.
    public static Task TellAsync(Window owner, string heading, string text) =>
        AskAsync(owner, heading, text, ["OK"]);

    // Says that something didn't work, and why, which is "problem". "text" is what it was about,
    // such as the path of a file, or null.
    public static Task ShowErrorAsync(Window owner, string heading, string text, string problem) =>
        AskAsync(owner, heading, text, ["OK"], detail: problem);
}
