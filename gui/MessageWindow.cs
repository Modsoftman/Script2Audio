// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// A message box, which Avalonia doesn't have.

using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

public class MessageWindow: Window {
    MessageWindow(string message, string[] buttons) {
        Title = "script2audio";
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        CanResize = false;
        ShowInTaskbar = false;

        var row = new StackPanel {
            Orientation         = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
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
            button.Click += (_, _) => Close(answer);
            row.Children.Add(button);
        }
        var text = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap };
        TextSizes.SetMaxWidth(text, 460);
        var scroller = new ScrollViewer { Classes = { "dialog" }, Content = text };
        row.Margin = new Thickness(0, 20, 0, 0);
        Grid.SetRow(row, 1);
        Content = new Grid {
            RowDefinitions = new RowDefinitions("*,Auto"),
            Margin         = new Thickness(20),
            Children       = { scroller, row },
        };
    }

    // Shows "message" over "owner" until one of "buttons" is pressed, and returns its text. Enter
    // presses the first and Escape the last. Returns null if the window is closed instead.
    public static Task<string> ShowAsync(Window owner, string message, params string[] buttons) {
        return new MessageWindow(message, buttons).ShowDialog<string>(owner);
    }
}
