// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Makes a part of a row only once it is needed, because a long script has hundreds of rows, and
// making what nearly all of them never show took most of the time that it takes to open one.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Templates;
using Avalonia.Metadata;


// LATER
// Has the contents that the XAML gives it, but doesn't make them before it is first visible, which
// it isn't unless a style says so. After that it keeps them.
public class Later: Decorator {
    static Later() => IsVisibleProperty.OverrideDefaultValue<Later>(false);

    [Content, TemplateContent]
    public object Contents { get; set; }

    // Nothing that is hidden is measured.
    protected override Size MeasureOverride(Size availableSize) {
        Child ??= TemplateContent.Load(Contents)?.Result;
        return base.MeasureOverride(availableSize);
    }
}
