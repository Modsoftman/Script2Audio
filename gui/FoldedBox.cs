// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The box for the comment or the name of a sound whose recipe is hidden. What is typed only gets
// into the script once MainWindow.ChangeFolded has made it fit there, so the text can differ from
// "Shown" for a moment, and while there is no more of a comment than its first /.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

public class FoldedBox: TextBox {
    // What the script has, which is null if the sound has no comment.
    public static readonly StyledProperty<string> ShownProperty =
        AvaloniaProperty.Register<FoldedBox, string>(nameof(Shown));

    bool isTaking;

    protected override Type StyleKeyOverride => typeof(TextBox);

    public string Shown {
        get => GetValue(ShownProperty);
        set => SetValue(ShownProperty, value);
    }

    // Whether this is for the name, and not the comment.
    public bool IsName => LineText.GetKind(this) == LineKind.Name;
    public bool IsBelow { get; set; }

    // Where its text starts in that of the entry.
    public int Start {
        get {
            FoldedSound folded = (DataContext as SoundEntry)?.Folded;
            if(folded is null) return 0;
            if(IsName) return folded.NameStart;
            if(IsBelow) return folded.Below is null ? folded.BelowStart - 1 : folded.BelowStart;
            return 0;
        }
    }

    // Changes the script to what was typed, with "change", and the text here to "text", which is
    // what that became.
    public void Take(Action change, string text, int position) {
        isTaking = true;
        try {
            change();
        } finally {
            isTaking = false;
        }
        if(Text == text) return;
        Text = text;
        CaretIndex = position;
    }

    // Shows what the script has again once the cursor has left. This can be while the focus is
    // moving, which is no time to take a box away.
    public void Leave() {
        Dispatcher.UIThread.Post(() => {
            if(IsFocused) return;
            Text = Shown ?? "";
            ShowOrHide();
        });
    }

    protected override void OnInitialized() {
        base.OnInitialized();
        ShowOrHide();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
        base.OnPropertyChanged(change);
        if(change.Property != ShownProperty) return;
        if(!isTaking) Text = Shown ?? "";
        ShowOrHide();
    }

    // The box of a comment that has been deleted stays while the cursor is in it, so that another
    // can be typed.
    void ShowOrHide() => IsVisible = IsName || Shown is not null || IsFocused;
}
