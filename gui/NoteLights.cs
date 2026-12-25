// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Lights up the notes of recipes in the script as they are played. It is one control over the whole
// page, so that the rows have nothing more to make. RecipeMarks does the same for a single box.

using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

public class NoteLights: Control {
    public static readonly StyledProperty<IBrush> BrushProperty =
        AvaloniaProperty.Register<NoteLights, IBrush>(nameof(Brush));

    static NoteLights() {
        AffectsRender<NoteLights>(BrushProperty);
    }

    public IBrush Brush {
        get => GetValue(BrushProperty);
        set => SetValue(BrushProperty, value);
    }

    // The words that are lit, with the box that each is in.
    public IReadOnlyList<(TextBox Box, SynthToken Word)> Lit { get; private set; } = [];

    public NoteLights() {
        // The rows can move under the lights.
        LayoutUpdated += (_, _) => {
            if(Lit.Count > 0) InvalidateVisual();
        };
    }

    public void Light(IReadOnlyList<(TextBox Box, SynthToken Word)> words) {
        if(words.SequenceEqual(Lit)) return;
        Lit = words;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context) {
        // The row of a sound that is playing has a color already, so the light needs an edge to show.
        var edge = new Pen(Brush, 1.5);
        foreach((TextBox box, SynthToken word) in Lit) {
            RecipeMarks.Light(context, Brush, box, word, this, edge);
        }
    }
}
