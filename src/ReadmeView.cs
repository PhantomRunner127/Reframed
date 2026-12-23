using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using HorizontalAlignment = Avalonia.Layout.HorizontalAlignment;

namespace Reframed;

sealed class ReadmeView
{
    static readonly FontFamily Mono = new("Consolas, DejaVu Sans Mono, monospace");
    static readonly IBrush Ink = Brush.Parse("#C6D4DF");
    static readonly IBrush Bright = Brush.Parse("#FFFFFF");
    static readonly IBrush Muted = Brush.Parse("#8B929A");
    static readonly IBrush Accent = Brush.Parse("#66C0F4");
    static readonly IBrush Panel = Brush.Parse("#111215");
    static readonly IBrush Line = Brush.Parse("#3D414A");

    readonly ReadmePage _page;
    readonly Action<Uri> _open;
    readonly Dictionary<string, Control> _anchors = new(StringComparer.OrdinalIgnoreCase);

    readonly record struct Style(double Size, FontWeight Weight, FontStyle Slant, IBrush Color,
        TextDecorationCollection? Decorations, bool Code, BaselineAlignment Baseline, Uri? Link, string? Anchor);

    sealed class Flow
    {
        public readonly InlineCollection Inlines = [];
        public readonly List<(int Start, int End, Uri? Link, string? Anchor)> Links = [];
        public int Length;
        public bool Empty => Inlines.Count == 0;
        public bool EndsWithSpace = true;
    }

    ReadmeView(ReadmePage page, Action<Uri> open)
    {
        _page = page;
        _open = open;
    }

    public static Control Build(ReadmePage page, Action<Uri> open)
    {
        var view = new ReadmeView(page, open);
        var document = new HtmlParser().ParseDocument(page.Html);
        var root = document.QuerySelector("article") ?? document.Body!;
        var panel = new StackPanel { Spacing = 16 };
        view.Blocks(root, panel, view.Plain());
        return panel;
    }

    Style Plain() => new(17, FontWeight.Normal, FontStyle.Normal, Ink, null, false, BaselineAlignment.Baseline, null, null);

    static bool IsBlock(IElement e) => e.LocalName is "p" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "ul" or "ol"
        or "pre" or "blockquote" or "table" or "hr" or "div" or "details" or "section" or "dl" or "dt" or "dd"
        or "figure" or "figcaption" or "center" or "markdown-accessiblity-table"
        || e.LocalName == "math-renderer" && e.ClassList.Contains("js-display-math");

    void Blocks(INode parent, Panel into, Style style, TextAlignment align = TextAlignment.Left)
    {
        var flow = new Flow();

        void Flush()
        {
            if (!flow.Empty) into.Children.Add(Text(flow, style, align));
            flow = new Flow();
        }

        foreach (var node in parent.ChildNodes)
        {
            if (node is IElement element && IsBlock(element))
            {
                Flush();
                Block(element, into, style, align);
            }
            else Inline(node, flow, style);
        }
        Flush();
    }

    void Block(IElement e, Panel into, Style style, TextAlignment align)
    {
        align = e.GetAttribute("align") switch
        {
            "center" => TextAlignment.Center,
            "right" => TextAlignment.Right,
            "left" => TextAlignment.Left,
            _ => e.LocalName == "center" ? TextAlignment.Center : align,
        };

        switch (e.LocalName)
        {
            case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                Heading(e, into, style, align);
                break;
            case "p":
                var flow = new Flow();
                foreach (var child in e.ChildNodes) Inline(child, flow, style);
                if (!flow.Empty) into.Children.Add(Text(flow, style, align));
                break;
            case "ul" or "ol":
                into.Children.Add(List(e, style));
                break;
            case "pre":
                into.Children.Add(Code(e));
                break;
            case "blockquote":
                into.Children.Add(Quote(e, style, Line, null));
                break;
            case "table":
                into.Children.Add(Table(e, style));
                break;
            case "hr":
                into.Children.Add(new Border { Height = 2, Background = Line });
                break;
            case "details":
                into.Children.Add(Details(e, style));
                break;
            case "div" when e.ClassList.Contains("markdown-alert"):
                into.Children.Add(Alert(e, style));
                break;
            case "div" when e.ClassList.Contains("markdown-heading"):
                if (e.QuerySelector("h1,h2,h3,h4,h5,h6") is { } heading)
                    Heading(heading, into, style, align, e.QuerySelector("a.anchor")?.GetAttribute("href"));
                break;
            case "dd":
                var indented = new StackPanel { Spacing = 8, Margin = new Thickness(28, 0, 0, 0) };
                Blocks(e, indented, style, align);
                into.Children.Add(indented);
                break;
            default:
                Blocks(e, into, style, align);
                break;
        }
    }

    void Heading(IElement e, Panel into, Style style, TextAlignment align, string? anchor = null)
    {
        var level = e.LocalName[1] - '0';
        var size = level switch { 1 => 32, 2 => 26, 3 => 22, 4 => 19, _ => 17 };
        var own = style with { Size = size, Weight = FontWeight.Bold, Color = level == 6 ? Muted : Bright };
        var flow = new Flow();
        foreach (var child in e.ChildNodes) Inline(child, flow, own);
        if (flow.Empty) return;
        Control control = Text(flow, own, align);
        if (level <= 2)
            control = new Border
            {
                Child = control, BorderBrush = Line, BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(0, 0, 0, 8), Margin = new Thickness(0, 8, 0, 0),
            };
        anchor ??= e.GetAttribute("id");
        if (anchor is not null) Remember(anchor, control);
        into.Children.Add(control);
    }

    void Remember(string anchor, Control control)
    {
        var name = Uri.UnescapeDataString(anchor.TrimStart('#'));
        if (name.StartsWith("user-content-", StringComparison.Ordinal)) name = name["user-content-".Length..];
        _anchors.TryAdd(name, control);
    }

    void Inline(INode node, Flow flow, Style style)
    {
        if (node is IText text)
        {
            Add(flow, Collapse(text.Data, flow.EndsWithSpace), style);
            return;
        }
        if (node is not IElement e || e.ClassList.Contains("anchor") || e.LocalName is "script" or "style") return;

        if (e.GetAttribute("id") is { } id && e.LocalName is "a" or "li" or "sup" or "span")
            flow.Inlines.Add(Marker(id, flow));

        switch (e.LocalName)
        {
            case "br":
                flow.Inlines.Add(new LineBreak());
                flow.Length += Environment.NewLine.Length;
                flow.EndsWithSpace = true;
                return;
            case "img":
                Picture(e, flow, style);
                return;
            case "video":
                if (Resolve(e.GetAttribute("src"), _page.ImageBase) is { } video)
                    Add(flow, "▶ Watch the video", style with { Color = Accent, Link = video });
                return;
            case "input":
                Add(flow, e.HasAttribute("checked") ? "☑ " : "☐ ", style);
                return;
            case "strong" or "b" or "th":
                style = style with { Weight = FontWeight.Bold, Color = Bright };
                break;
            case "em" or "i" or "cite" or "var":
                style = style with { Slant = FontStyle.Italic };
                break;
            case "del" or "s" or "strike":
                style = style with { Decorations = TextDecorations.Strikethrough };
                break;
            case "ins" or "u":
                style = style with { Decorations = TextDecorations.Underline };
                break;
            case "code" or "tt" or "kbd" or "samp" or "math-renderer":
                style = style with { Code = true };
                break;
            case "sup":
                style = style with { Baseline = BaselineAlignment.Superscript, Size = style.Size * 0.72 };
                break;
            case "sub":
                style = style with { Baseline = BaselineAlignment.Subscript, Size = style.Size * 0.72 };
                break;
            case "a":
                var href = e.GetAttribute("href") ?? "";
                if (href.StartsWith('#')) style = style with { Color = Accent, Anchor = href };
                else if (Resolve(href, _page.LinkBase) is { } link) style = style with { Color = Accent, Link = link };
                break;
        }
        foreach (var child in e.ChildNodes) Inline(child, flow, style);
    }

    Avalonia.Controls.Documents.Inline Marker(string id, Flow flow)
    {
        var marker = new Border { Width = 0, Height = 0 };
        Remember(id, marker);
        flow.Length += 1;
        return new InlineUIContainer(marker);
    }

    static string Collapse(string text, bool afterSpace)
    {
        var result = new System.Text.StringBuilder(text.Length);
        foreach (var c in text)
        {
            var space = c is ' ' or '\n' or '\r' or '\t';
            if (space && afterSpace) continue;
            result.Append(space ? ' ' : c);
            afterSpace = space;
        }
        return result.ToString();
    }

    static void Add(Flow flow, string text, Style style)
    {
        if (text.Length == 0) return;
        var run = new Run(text)
        {
            FontSize = style.Size, FontWeight = style.Weight, FontStyle = style.Slant,
            Foreground = style.Color, TextDecorations = style.Decorations, BaselineAlignment = style.Baseline,
        };
        if (style.Code)
        {
            run.FontFamily = Mono;
            run.Background = Line;
        }
        if (style.Link is not null || style.Anchor is not null)
        {
            run.TextDecorations = TextDecorations.Underline;
            flow.Links.Add((flow.Length, flow.Length + text.Length, style.Link, style.Anchor));
        }
        flow.Inlines.Add(run);
        flow.Length += text.Length;
        flow.EndsWithSpace = text[^1] == ' ';
    }

    static Uri? Resolve(string? address, Uri from) =>
        !string.IsNullOrWhiteSpace(address) && Uri.TryCreate(from, address, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            ? uri
            : null;

    void Picture(IElement e, Flow flow, Style style)
    {
        var alt = e.GetAttribute("alt") ?? "";
        var source = e.ParentElement?.LocalName == "picture"
            ? e.ParentElement.QuerySelector("source[media*=dark]")?.GetAttribute("srcset")?.Split(' ')[0]
            : null;
        if (Resolve(source ?? e.GetAttribute("src"), _page.ImageBase) is not { } uri)
        {
            Add(flow, alt, style);
            return;
        }

        var holder = new ContentControl
        {
            Content = new TextBlock { Text = alt, Foreground = Muted },
            Margin = new Thickness(0, 2),
        };
        if (style.Link is { } link)
        {
            holder.Cursor = new Cursor(StandardCursorType.Hand);
            holder.Background = Brushes.Transparent;
            holder.PointerPressed += (_, _) => _open(link);
        }
        _ = ShowAsync(holder, uri, Pixels(e, "width"), Pixels(e, "height"));
        flow.Inlines.Add(new InlineUIContainer(holder) { BaselineAlignment = BaselineAlignment.Center });
        flow.Length += 1;
        flow.EndsWithSpace = false;
    }

    static double? Pixels(IElement e, string name) =>
        double.TryParse(e.GetAttribute(name)?.Replace("px", ""), out var value) && value > 0 ? value : null;

    static async Task ShowAsync(ContentControl holder, Uri uri, double? width, double? height)
    {
        if (await Readme.ImageAsync(uri) is not { } bitmap) return;
        var image = new Image
        {
            Source = bitmap, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.Both,
        };
        var wide = width ?? (height is { } h ? bitmap.Size.Width * h / bitmap.Size.Height : bitmap.Size.Width);
        image.MaxWidth = Math.Min(wide, 900);
        if (height is { } tall) image.MaxHeight = tall;
        holder.Content = image;
    }

    TextBlock Text(Flow flow, Style style, TextAlignment align)
    {
        var block = new TextBlock
        {
            Inlines = flow.Inlines, TextWrapping = TextWrapping.Wrap, TextAlignment = align,
            FontSize = style.Size, Foreground = style.Color,
        };
        if (flow.Links.Count == 0) return block;

        (Uri? Link, string? Anchor) At(PointerEventArgs args)
        {
            var hit = block.TextLayout.HitTestPoint(args.GetPosition(block));
            if (!hit.IsInside) return default;
            var found = flow.Links.FirstOrDefault(l => hit.TextPosition >= l.Start && hit.TextPosition < l.End);
            return (found.Link, found.Anchor);
        }

        block.Background = Brushes.Transparent;
        block.PointerMoved += (_, args) =>
            block.Cursor = At(args) == default ? Cursor.Default : new Cursor(StandardCursorType.Hand);
        block.PointerReleased += (_, args) =>
        {
            var (link, anchor) = At(args);
            if (link is not null) _open(link);
            else if (anchor is not null) Jump(anchor);
        };
        return block;
    }

    void Jump(string anchor)
    {
        var name = Uri.UnescapeDataString(anchor.TrimStart('#'));
        if (name.StartsWith("user-content-", StringComparison.Ordinal)) name = name["user-content-".Length..];
        if (_anchors.TryGetValue(name, out var target)) target.BringIntoView();
    }

    Control List(IElement list, Style style)
    {
        var panel = new StackPanel { Spacing = 8 };
        var ordered = list.LocalName == "ol";
        var number = int.TryParse(list.GetAttribute("start"), out var start) ? start : 1;
        foreach (var item in list.Children.Where(c => c.LocalName == "li"))
        {
            var task = item.ClassList.Contains("task-list-item");
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("36,*") };
            row.Children.Add(new TextBlock
            {
                Text = task ? "" : ordered ? $"{number++}." : "•", Foreground = Muted, FontSize = style.Size,
                HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 10, 0),
            });
            var body = new StackPanel { Spacing = 8 };
            Blocks(item, body, style);
            Grid.SetColumn(body, 1);
            row.Children.Add(body);
            if (item.GetAttribute("id") is { } id) Remember(id, row);
            panel.Children.Add(row);
        }
        return panel;
    }

    static Control Code(IElement pre)
    {
        var text = new TextBlock { FontFamily = Mono, FontSize = 14, Foreground = Ink };
        var inlines = new InlineCollection();

        void Walk(INode node, IBrush color)
        {
            if (node is IText leaf)
            {
                inlines.Add(new Run(leaf.Data) { Foreground = color });
                return;
            }
            if (node is IElement e)
                color = e.ClassList.FirstOrDefault(c => c.StartsWith("pl-", StringComparison.Ordinal)) switch
                {
                    "pl-c" => Muted,
                    "pl-s" or "pl-pds" => Brush.Parse("#A5D6FF"),
                    "pl-k" => Brush.Parse("#FF7B72"),
                    "pl-c1" or "pl-smi" => Brush.Parse("#79C0FF"),
                    "pl-en" => Brush.Parse("#D2A8FF"),
                    "pl-v" => Brush.Parse("#FFA657"),
                    "pl-ent" => Brush.Parse("#7EE787"),
                    _ => color,
                };
            foreach (var child in node.ChildNodes) Walk(child, color);
        }

        foreach (var child in pre.ChildNodes) Walk(child, Ink);
        if (inlines.LastOrDefault() is Run last) last.Text = last.Text?.TrimEnd('\n');
        text.Inlines = inlines;
        return new Border
        {
            Background = Panel, CornerRadius = new CornerRadius(6), Padding = new Thickness(16),
            Child = new ScrollViewer
            {
                Content = text,
                HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            },
        };
    }

    Control Quote(IElement e, Style style, IBrush edge, Control? title)
    {
        var body = new StackPanel { Spacing = 12 };
        if (title is not null) body.Children.Add(title);
        Blocks(e, body, title is null ? style with { Color = Muted } : style);
        return new Border
        {
            BorderBrush = edge, BorderThickness = new Thickness(4, 0, 0, 0),
            Padding = new Thickness(16, 4), Child = body,
        };
    }

    Control Alert(IElement e, Style style)
    {
        var (name, color) = e.ClassList.Contains("markdown-alert-tip") ? ("Tip", "#3FB950")
            : e.ClassList.Contains("markdown-alert-important") ? ("Important", "#AB7DF8")
            : e.ClassList.Contains("markdown-alert-warning") ? ("Warning", "#D29922")
            : e.ClassList.Contains("markdown-alert-caution") ? ("Caution", "#F85149")
            : ("Note", "#4493F8");
        e.QuerySelector(".markdown-alert-title")?.Remove();
        var brush = Brush.Parse(color);
        return Quote(e, style, brush,
            new TextBlock { Text = name, FontSize = 17, FontWeight = FontWeight.Bold, Foreground = brush });
    }

    Control Details(IElement e, Style style)
    {
        var summary = e.Children.FirstOrDefault(c => c.LocalName == "summary");
        summary?.Remove();
        var body = new StackPanel { Spacing = 12 };
        Blocks(e, body, style);
        return new Expander
        {
            Header = summary?.TextContent.Trim() is { Length: > 0 } header ? header : "Details",
            Content = body, IsExpanded = e.HasAttribute("open"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
    }

    Control Table(IElement table, Style style)
    {
        var rows = table.QuerySelectorAll("tr").Where(r => r.Closest("table") == table).ToList();
        var grid = new Grid();
        var taken = new HashSet<(int, int)>();
        var columns = 0;
        for (var r = 0; r < rows.Count; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var c = 0;
            foreach (var cell in rows[r].Children.Where(x => x.LocalName is "td" or "th"))
            {
                while (taken.Contains((r, c))) c++;
                var across = int.TryParse(cell.GetAttribute("colspan"), out var cs) ? Math.Clamp(cs, 1, 20) : 1;
                var down = int.TryParse(cell.GetAttribute("rowspan"), out var rs) ? Math.Clamp(rs, 1, 100) : 1;
                for (var y = r; y < r + down; y++)
                    for (var x = c; x < c + across; x++)
                        taken.Add((y, x));

                var header = cell.LocalName == "th";
                var align = cell.GetAttribute("align") switch
                {
                    "center" => TextAlignment.Center,
                    "right" => TextAlignment.Right,
                    _ => TextAlignment.Left,
                };
                var body = new StackPanel { Spacing = 8 };
                Blocks(cell, body, header ? style with { Weight = FontWeight.Bold, Color = Bright, Size = 15 }
                    : style with { Size = 15 }, align);
                var box = new Border
                {
                    Child = body, BorderBrush = Line, BorderThickness = new Thickness(0, 0, 1, 1),
                    Padding = new Thickness(12, 8), Background = header ? Panel : null,
                };
                Grid.SetRow(box, r);
                Grid.SetColumn(box, c);
                Grid.SetColumnSpan(box, across);
                Grid.SetRowSpan(box, down);
                grid.Children.Add(box);
                c += across;
                columns = Math.Max(columns, c);
            }
        }
        for (var c = 0; c < columns; c++)
        {
            var longest = rows.Select(r => r.Children.ElementAtOrDefault(c)?.TextContent.Trim().Length ?? 0)
                .DefaultIfEmpty(0).Max();
            grid.ColumnDefinitions.Add(new ColumnDefinition(Math.Clamp(longest, 6, 40), GridUnitType.Star));
        }
        return new Border { BorderBrush = Line, BorderThickness = new Thickness(1, 1, 0, 0), Child = grid };
    }
}
