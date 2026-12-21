// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Shows a short Markdown text, such as the notes of a release on GitHub, as formatted text instead
// of its marks. It handles what release notes have: headings, paragraphs, lists, emphasis, code,
// quotes and links. Anything else shows its words as plain text, so that none are lost.

using System;
using System.Linq;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using MarkdownBlock = Markdig.Syntax.Block;
using Inline = Markdig.Syntax.Inlines.Inline;
using ShownInline = Avalonia.Controls.Documents.Inline;

public class MarkdownView: StackPanel {
    // Bare addresses become links, as they do on GitHub.
    static readonly MarkdownPipeline Pipeline =
        new MarkdownPipelineBuilder().UseAutoLinks().Build();

    // A grey that shows on both a light and a dark background, behind code.
    static readonly IBrush CodeBackground =
        new SolidColorBrush(Color.FromArgb(0x28, 0x80, 0x80, 0x80));

    static readonly FontFamily CodeFont = new("Consolas, Cascadia Mono, monospace");

    // How much larger each level of heading is than the text, from level 1.
    static readonly double[] HeadingScales = [1.5, 1.3, 1.15, 1.05];

    // How far a list or a quote is indented.
    const double Indent = 18;

    public MarkdownView() {
        Spacing = 6;
    }


    // MARKDOWN
    // The text that is shown. Setting it replaces what was shown.
    //
    public string Markdown {
        get => markdown;
        set {
            markdown = value ?? "";
            Children.Clear();
            AddBlocks(Children, Markdig.Markdown.Parse(markdown, Pipeline));
        }
    }
    string markdown = "";


    // ADD BLOCKS
    // Adds a control for each block in "container" to "children".
    //
    void AddBlocks(Controls children, ContainerBlock container) {
        foreach(MarkdownBlock block in container) {
            Control control = MakeBlock(block);
            if(control is not null) children.Add(control);
        }
    }


    // MAKE BLOCK
    // Returns the control that shows "block", or null for one that shows nothing, such as HTML.
    //
    Control MakeBlock(MarkdownBlock block) {
        switch(block) {
        case HeadingBlock heading:
            SelectableTextBlock title = MakeText(heading.Inline);
            double scale = HeadingScales[Math.Min(heading.Level, HeadingScales.Length) - 1];
            title.FontSize = GetValue(TextElement.FontSizeProperty) * scale;
            title.FontWeight = FontWeight.SemiBold;
            title.Margin = new Thickness(0, Children.Count == 0 ? 0 : 6, 0, 0);
            return title;
        case ParagraphBlock paragraph:
            return MakeText(paragraph.Inline);
        case ListBlock list:
            return MakeList(list);
        case QuoteBlock quote:
            var quoted = new StackPanel { Spacing = Spacing, Opacity = 0.8 };
            AddBlocks(quoted.Children, quote);
            return new Border {
                BorderBrush     = CodeBackground,
                BorderThickness = new Thickness(3, 0, 0, 0),
                Padding         = new Thickness(Indent - 3, 0, 0, 0),
                Child           = quoted,
            };
        case CodeBlock code:
            return new Border {
                Background   = CodeBackground,
                CornerRadius = new CornerRadius(4),
                Padding      = new Thickness(8, 6),
                Child        = new SelectableTextBlock {
                    Text         = code.Lines.ToString().TrimEnd(),
                    FontFamily   = CodeFont,
                    TextWrapping = TextWrapping.Wrap,
                },
            };
        case HtmlBlock:
            return null;
        case ThematicBreakBlock:
            return new Border { Height = 1, Background = CodeBackground };
        case LeafBlock leaf:
            return leaf.Inline is not null ? MakeText(leaf.Inline)
                : new SelectableTextBlock {
                    Text         = leaf.Lines.ToString().Trim(),
                    TextWrapping = TextWrapping.Wrap,
                };
        case ContainerBlock other:
            var panel = new StackPanel { Spacing = Spacing };
            AddBlocks(panel.Children, other);
            return panel;
        default:
            return null;
        }
    }


    // MAKE LIST
    // Returns the control that shows "list", each item with its bullet or number in a column of
    // its own, so that the lines of a long item line up after it.
    //
    Control MakeList(ListBlock list) {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        int number = int.TryParse(list.OrderedStart, out int start) ? start : 1;
        foreach(ListItemBlock item in list.OfType<ListItemBlock>()) {
            int row = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            double top = row == 0 ? 0 : 3;
            var marker = new TextBlock {
                Text     = list.IsOrdered ? $"{number++}{list.OrderedDelimiter}" : "•",
                MinWidth = Indent,
                Margin   = new Thickness(Indent / 2, top, 4, 0),
            };
            var contents = new StackPanel { Spacing = 2, Margin = new Thickness(0, top, 0, 0) };
            AddBlocks(contents.Children, item);
            Grid.SetRow(marker, row);
            Grid.SetRow(contents, row);
            Grid.SetColumn(contents, 1);
            grid.Children.Add(marker);
            grid.Children.Add(contents);
        }
        return grid;
    }


    // MAKE TEXT
    // Returns a block of text that shows "inlines", which can be selected and copied.
    //
    SelectableTextBlock MakeText(ContainerInline inlines) {
        var text = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap };
        if(inlines is not null) AddInlines(text.Inlines, inlines);
        return text;
    }


    // ADD INLINES
    // Adds what shows each part of "container" to "target".
    //
    void AddInlines(InlineCollection target, ContainerInline container) {
        foreach(Inline inline in container) {
            ShownInline made = MakeInline(inline);
            if(made is not null) target.Add(made);
        }
    }


    // MAKE INLINE
    // Returns what shows "inline", or null for one that shows nothing, such as HTML.
    //
    ShownInline MakeInline(Inline inline) {
        switch(inline) {
        case LiteralInline literal:
            return new Run(literal.Content.ToString());
        case LineBreakInline:
            // GitHub's release pages keep a single line break too.
            return new LineBreak();
        case EmphasisInline emphasis:
            Span span = emphasis.DelimiterCount >= 2 ? new Bold() : new Italic();
            AddInlines(span.Inlines, emphasis);
            return span;
        case CodeInline code:
            return new Run(code.Content) { FontFamily = CodeFont, Background = CodeBackground };
        case LinkInline { IsImage: true } image:
            return MakeSpan(image);
        case LinkInline link:
            return MakeLink(link.Url, PlainText(link), link.IsAutoLink) ?? MakeSpan(link);
        case AutolinkInline auto:
            return MakeLink(auto.Url, auto.Url, true) ?? new Run(auto.Url);
        case HtmlInline or HtmlEntityInline { Transcoded.Length: 0 }:
            return null;
        case HtmlEntityInline entity:
            return new Run(entity.Transcoded.ToString());
        case ContainerInline other:
            return MakeSpan(other);
        default:
            return new Run(inline.ToString());
        }
    }


    // MAKE SPAN
    // Returns a span of what is in "container", without anything of its own.
    //
    Span MakeSpan(ContainerInline container) {
        var span = new Span();
        AddInlines(span.Inlines, container);
        return span;
    }


    // MAKE LINK
    // Returns a link to "url" that says "text", which opens in the browser. "isBare" is whether
    // the address was written as it is, which GitHub shows shorter for its own pages. Returns null
    // for an address that isn't on the web, such as a file, which is never opened.
    //
    static ShownInline MakeLink(string url, string text, bool isBare) {
        if(!Uri.TryCreate(url, UriKind.Absolute, out Uri address)) return null;
        if(address.Scheme != Uri.UriSchemeHttps && address.Scheme != Uri.UriSchemeHttp) return null;
        if(isBare) text = ShortenGitHub(address) ?? text;
        var link = new HyperlinkButton {
            NavigateUri = address,
            Padding     = new Thickness(0),
            Content     = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
        };
        ToolTip.SetTip(link, address.ToString());
        return new InlineUIContainer(link) { BaselineAlignment = BaselineAlignment.TextBottom };
    }


    // SHORTEN GITHUB
    // Returns what GitHub shows for a bare address of a comparison, a pull request or an issue at
    // "address", such as "v1.1.0...v1.2.0" or "#12", or null for any other. A whole address would
    // often be wider than the window.
    //
    static string ShortenGitHub(Uri address) {
        if(address.Host != "github.com") return null;
        string[] parts = address.AbsolutePath.Trim('/').Split('/');
        if(parts.Length != 4) return null;
        return parts[2] switch {
            "compare" => parts[3],
            "pull" or "issues" => $"#{parts[3]}",
            _ => null,
        };
    }


    // PLAIN TEXT
    // Returns the words of "container", without any formatting.
    //
    static string PlainText(ContainerInline container) {
        var text = new StringBuilder();
        foreach(Inline inline in container.Descendants<Inline>()) {
            if(inline is LiteralInline literal) text.Append(literal.Content.ToString());
            else if(inline is CodeInline code) text.Append(code.Content);
            else if(inline is LineBreakInline) text.Append(' ');
        }
        return text.ToString();
    }
}
