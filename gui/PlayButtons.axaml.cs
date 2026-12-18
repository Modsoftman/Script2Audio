// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The Rewind, Play or Pause, and Loop buttons for one thing. The window that they are in does the
// work, and says what to show.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

public class PlayButtons: UserControl {
    // Whether it can be heard now, which turns Play into Pause.
    public static readonly StyledProperty<bool> IsPlayingProperty =
        AvaloniaProperty.Register<PlayButtons, bool>(nameof(IsPlaying));

    // Whether Play is waiting for the audio, which turns it into a spinner.
    public static readonly StyledProperty<bool> IsBusyProperty =
        AvaloniaProperty.Register<PlayButtons, bool>(nameof(IsBusy));

    // Whether the Loop button is down.
    public static readonly StyledProperty<bool> IsLoopingProperty =
        AvaloniaProperty.Register<PlayButtons, bool>(
            nameof(IsLooping), defaultBindingMode: BindingMode.TwoWay);

    // The tooltip of Play.
    public static readonly StyledProperty<string> PlayTipProperty =
        AvaloniaProperty.Register<PlayButtons, string>(nameof(PlayTip), "Play this, or pause it");

    // Raised when Play or Pause is clicked, and when Rewind is.
    public event EventHandler<RoutedEventArgs> PlayClick, RewindClick;

    public PlayButtons() {
        AvaloniaXamlLoader.Load(this);
        // Elsewhere another app plays it, which these can't control.
        foreach(string name in new[] { "RewindSampleButton", "LoopSampleButton" }) {
            this.FindControl<Button>(name).IsVisible = OperatingSystem.IsWindows();
        }
    }

    public bool IsPlaying {
        get => GetValue(IsPlayingProperty);
        set => SetValue(IsPlayingProperty, value);
    }

    public bool IsBusy {
        get => GetValue(IsBusyProperty);
        set => SetValue(IsBusyProperty, value);
    }

    public bool IsLooping {
        get => GetValue(IsLoopingProperty);
        set => SetValue(IsLoopingProperty, value);
    }

    public string PlayTip {
        get => GetValue(PlayTipProperty);
        set => SetValue(PlayTipProperty, value);
    }

    void OnPlay(object sender, RoutedEventArgs e) => PlayClick?.Invoke(this, e);

    void OnRewind(object sender, RoutedEventArgs e) => RewindClick?.Invoke(this, e);
}
