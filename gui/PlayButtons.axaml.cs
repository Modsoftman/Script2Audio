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

    // Whether pressing Play while it waits does something, which is to stop waiting.
    public static readonly StyledProperty<bool> CanCancelProperty =
        AvaloniaProperty.Register<PlayButtons, bool>(nameof(CanCancel));

    // Whether there is anything to play. If not, Play is dimmed, and PlayTip should say why.
    public static readonly StyledProperty<bool> CanPlayProperty =
        AvaloniaProperty.Register<PlayButtons, bool>(nameof(CanPlay), true);

    public static readonly StyledProperty<bool> IsLoopingProperty =
        AvaloniaProperty.Register<PlayButtons, bool>(
            nameof(IsLooping), defaultBindingMode: BindingMode.TwoWay);

    // Whether there is only Play, which turns into Stop. This is for what repeats by itself.
    public static readonly StyledProperty<bool> IsOnlyPlayProperty =
        AvaloniaProperty.Register<PlayButtons, bool>(nameof(IsOnlyPlay));

    public static readonly StyledProperty<string> PlayTextProperty =
        AvaloniaProperty.Register<PlayButtons, string>(nameof(PlayText), "▶ Play");

    public static readonly StyledProperty<string> PlayTipProperty =
        AvaloniaProperty.Register<PlayButtons, string>(nameof(PlayTip), "Play this, or pause it");

    // Raised when Play, Pause or Stop is clicked, and when Rewind is.
    public event EventHandler<RoutedEventArgs> PlayClick, RewindClick;

    public PlayButtons() {
        AvaloniaXamlLoader.Load(this);
    }

    public bool IsPlaying {
        get => GetValue(IsPlayingProperty);
        set => SetValue(IsPlayingProperty, value);
    }

    public bool IsBusy {
        get => GetValue(IsBusyProperty);
        set => SetValue(IsBusyProperty, value);
    }

    public bool CanCancel {
        get => GetValue(CanCancelProperty);
        set => SetValue(CanCancelProperty, value);
    }

    public bool CanPlay {
        get => GetValue(CanPlayProperty);
        set => SetValue(CanPlayProperty, value);
    }

    public bool IsLooping {
        get => GetValue(IsLoopingProperty);
        set => SetValue(IsLoopingProperty, value);
    }

    public bool IsOnlyPlay {
        get => GetValue(IsOnlyPlayProperty);
        set => SetValue(IsOnlyPlayProperty, value);
    }

    public string PlayText {
        get => GetValue(PlayTextProperty);
        set => SetValue(PlayTextProperty, value);
    }

    public string PlayTip {
        get => GetValue(PlayTipProperty);
        set => SetValue(PlayTipProperty, value);
    }

    void OnPlay(object sender, RoutedEventArgs e) => PlayClick?.Invoke(this, e);

    void OnRewind(object sender, RoutedEventArgs e) => RewindClick?.Invoke(this, e);
}
