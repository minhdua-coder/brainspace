using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace AzureFoundryChat.Services;

/// <summary>Chuyển markdown (Markdig AST) thành FlowDocument của WPF.</summary>
public static class MarkdownRenderer
{
    private static readonly MarkdownPipeline Pipeline =
        new MarkdownPipelineBuilder().UseAdvancedExtensions().Build();

    private static readonly FontFamily CodeFont = new("Consolas, Cascadia Mono, Courier New");

    private static SolidColorBrush B(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }

    private static readonly Brush InlineCodeBg = B("#E9ECF0");
    private static readonly Brush InlineCodeFg = B("#B3261E");
    private static readonly Brush LinkFg = B("#0B66C3");
    private static readonly Brush MutedFg = B("#5F6672");
    private static readonly Brush LineBrush = B("#D0D4DA");
    private static readonly Brush HeaderBg = B("#F0F2F5");

    private static readonly Brush CodeBg = B("#1E1E1E");
    private static readonly Brush CodeHeaderBg = B("#2D2D2D");
    private static readonly Brush CodeFg = B("#D4D4D4");
    private static readonly Brush CodeMuted = B("#A0A0A0");

    private static Brush JsonBrush(JsonTokenKind kind) => kind switch
    {
        JsonTokenKind.Key => B("#9CDCFE"),
        JsonTokenKind.String => B("#CE9178"),
        JsonTokenKind.Number => B("#B5CEA8"),
        JsonTokenKind.Literal => B("#569CD6"),
        JsonTokenKind.Punct => B("#DCDCDC"),
        _ => CodeFg
    };

    public static FlowDocument Build(string? markdown)
    {
        var doc = new FlowDocument
        {
            PagePadding = new Thickness(0),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 14,
            TextAlignment = TextAlignment.Left
        };

        var ast = Markdig.Markdown.Parse(markdown ?? "", Pipeline);
        AddBlocks(ast, doc.Blocks);

        // Đoạn cuối không cần khoảng cách dưới
        if (doc.Blocks.LastBlock is { } last)
            last.Margin = new Thickness(last.Margin.Left, last.Margin.Top, last.Margin.Right, 0);

        return doc;
    }

    // ---------------------------------------------------------------- blocks

    private static void AddBlocks(ContainerBlock container, BlockCollection target)
    {
        foreach (var block in container)
        {
            switch (block)
            {
                case HeadingBlock h:
                {
                    double size = h.Level switch { 1 => 22, 2 => 19, 3 => 17, 4 => 15, _ => 14 };
                    var p = new Paragraph
                    {
                        FontSize = size,
                        FontWeight = FontWeights.SemiBold,
                        Margin = new Thickness(0, h.Level <= 2 ? 6 : 2, 0, 6)
                    };
                    AddInlines(h.Inline, p.Inlines);
                    target.Add(p);
                    break;
                }

                case ParagraphBlock pb:
                {
                    var p = new Paragraph { Margin = new Thickness(0, 0, 0, 8) };
                    AddInlines(pb.Inline, p.Inlines);
                    target.Add(p);
                    break;
                }

                case CodeBlock cb: // gồm cả FencedCodeBlock
                {
                    string info = (cb as FencedCodeBlock)?.Info ?? "";
                    target.Add(BuildCodeBlock(GetCode(cb), info));
                    break;
                }

                case ListBlock lb:
                    target.Add(BuildList(lb));
                    break;

                case QuoteBlock qb:
                {
                    var section = new Section
                    {
                        BorderBrush = LineBrush,
                        BorderThickness = new Thickness(3, 0, 0, 0),
                        Padding = new Thickness(10, 0, 0, 0),
                        Margin = new Thickness(0, 2, 0, 8),
                        Foreground = MutedFg
                    };
                    AddBlocks(qb, section.Blocks);
                    target.Add(section);
                    break;
                }

                case ThematicBreakBlock:
                    target.Add(new BlockUIContainer(new Border
                    {
                        Height = 1,
                        Background = LineBrush,
                        Margin = new Thickness(0, 6, 0, 10)
                    }));
                    break;

                case Markdig.Extensions.Tables.Table mt:
                    target.Add(BuildTable(mt));
                    break;

                case HtmlBlock hb:
                {
                    var p = new Paragraph(new Run(hb.Lines.ToString())) { Margin = new Thickness(0, 0, 0, 8), Foreground = MutedFg };
                    target.Add(p);
                    break;
                }

                case LinkReferenceDefinitionGroup:
                case LinkReferenceDefinition:
                    break;

                case ContainerBlock inner:
                    AddBlocks(inner, target);
                    break;

                case LeafBlock leaf when leaf.Inline != null:
                {
                    var p = new Paragraph { Margin = new Thickness(0, 0, 0, 8) };
                    AddInlines(leaf.Inline, p.Inlines);
                    target.Add(p);
                    break;
                }
            }
        }
    }

    private static string GetCode(CodeBlock cb)
    {
        var lines = new List<string>();
        for (int i = 0; i < cb.Lines.Count; i++)
            lines.Add(cb.Lines.Lines[i].Slice.ToString());
        return string.Join("\n", lines).TrimEnd('\r', '\n');
    }

    private static System.Windows.Documents.List BuildList(ListBlock lb)
    {
        var list = new System.Windows.Documents.List
        {
            MarkerStyle = lb.IsOrdered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc,
            Margin = new Thickness(0, 0, 0, 8),
            Padding = new Thickness(0),
            MarkerOffset = 6
        };
        if (lb.IsOrdered && int.TryParse(lb.OrderedStart, out int start) && start != 1)
            list.StartIndex = start;

        foreach (var item in lb.OfType<ListItemBlock>())
        {
            var li = new System.Windows.Documents.ListItem();
            AddBlocks(item, li.Blocks);
            foreach (var b in li.Blocks)
                if (b is Paragraph p) p.Margin = new Thickness(0, 0, 0, 2);
            list.ListItems.Add(li);
        }
        return list;
    }

    private static System.Windows.Documents.Table BuildTable(Markdig.Extensions.Tables.Table mt)
    {
        var table = new System.Windows.Documents.Table
        {
            CellSpacing = 0,
            Margin = new Thickness(0, 4, 0, 10),
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(1, 1, 0, 0)
        };

        int columns = mt.ColumnDefinitions.Count;
        var rows = mt.OfType<Markdig.Extensions.Tables.TableRow>().ToList();
        foreach (var r in rows)
            columns = Math.Max(columns, r.Count);
        for (int i = 0; i < columns; i++)
            table.Columns.Add(new TableColumn());

        var group = new TableRowGroup();
        table.RowGroups.Add(group);

        foreach (var r in rows)
        {
            var row = new System.Windows.Documents.TableRow();
            if (r.IsHeader) { row.Background = HeaderBg; row.FontWeight = FontWeights.SemiBold; }

            int col = 0;
            foreach (var c in r.OfType<Markdig.Extensions.Tables.TableCell>())
            {
                var cell = new System.Windows.Documents.TableCell
                {
                    ColumnSpan = Math.Max(1, c.ColumnSpan),
                    BorderBrush = LineBrush,
                    BorderThickness = new Thickness(0, 0, 1, 1),
                    Padding = new Thickness(8, 4, 8, 4)
                };
                AddBlocks(c, cell.Blocks);

                var align = col < mt.ColumnDefinitions.Count ? mt.ColumnDefinitions[col].Alignment : null;
                foreach (var b in cell.Blocks)
                {
                    b.Margin = new Thickness(0);
                    b.TextAlignment = align switch
                    {
                        Markdig.Extensions.Tables.TableColumnAlign.Center => TextAlignment.Center,
                        Markdig.Extensions.Tables.TableColumnAlign.Right => TextAlignment.Right,
                        _ => TextAlignment.Left
                    };
                }
                row.Cells.Add(cell);
                col += cell.ColumnSpan;
            }
            group.Rows.Add(row);
        }
        return table;
    }

    // ------------------------------------------------------------ code block

    private static readonly Geometry CopyGeometry = Geometry.Parse(
        "M16,1H4C2.9,1 2,1.9 2,3V17H4V3H16V1ZM19,5H8C6.9,5 6,5.9 6,7V21C6,22.1 6.9,23 8,23H19C20.1,23 21,22.1 21,21V7C21,5.9 20.1,5 19,5ZM19,21H8V7H19V21Z");
    private static readonly Geometry CheckGeometry = Geometry.Parse(
        "M9,16.17L4.83,12L3.41,13.41L9,19L21,7L19.59,5.59L9,16.17Z");

    private static ControlTemplate? _flatButtonTemplate;
    private static ControlTemplate FlatButtonTemplate => _flatButtonTemplate ??= (ControlTemplate)System.Windows.Markup.XamlReader.Parse(
        "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>" +
        "<Border Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'>" +
        "<ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border></ControlTemplate>");

    private static Button BuildCopyButton(string code)
    {
        var icon = new System.Windows.Shapes.Path
        {
            Data = CopyGeometry, Width = 12, Height = 12, Stretch = Stretch.Uniform,
            Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center
        };
        var label = new TextBlock { Text = "Sao chép", FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(icon);
        content.Children.Add(label);

        var button = new Button
        {
            Content = content,
            Template = FlatButtonTemplate,
            Background = Brushes.Transparent,
            Foreground = CodeMuted,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(10, 5, 12, 5),
            MinWidth = 0,
            Cursor = Cursors.Hand,
            Focusable = false,
            ToolTip = "Sao chép đoạn code"
        };
        icon.SetBinding(System.Windows.Shapes.Shape.FillProperty,
            new System.Windows.Data.Binding(nameof(Button.Foreground)) { Source = button });

        button.MouseEnter += (_, _) => button.Foreground = Brushes.White;
        button.MouseLeave += (_, _) => button.Foreground = CodeMuted;
        button.Click += async (_, _) =>
        {
            bool ok = ClipboardHelper.TrySetText(code);
            label.Text = ok ? "Đã sao chép" : "Không sao chép được";
            icon.Data = ok ? CheckGeometry : CopyGeometry;
            await Task.Delay(1500);
            label.Text = "Sao chép";
            icon.Data = CopyGeometry;
        };
        return button;
    }


    private static BlockUIContainer BuildCodeBlock(string code, string info)
    {
        string lang = info.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToLowerInvariant() ?? "";

        bool isJson = lang is "json" or "jsonc" || (lang == "" && JsonHighlighter.LooksLikeJson(code));
        if (isJson)
        {
            code = JsonHighlighter.TryPrettyPrint(code) ?? code;
            if (lang == "") lang = "json";
        }

        // Nội dung (có thể chọn / copy một phần)
        var paragraph = new Paragraph { Margin = new Thickness(0), FontFamily = CodeFont, FontSize = 13 };
        if (isJson)
        {
            foreach (var t in JsonHighlighter.Tokenize(code))
                paragraph.Inlines.Add(new Run(t.Text) { Foreground = JsonBrush(t.Kind) });
        }
        else
        {
            paragraph.Inlines.Add(new Run(code));
        }

        var body = new RichTextBox
        {
            IsReadOnly = true,
            Background = Brushes.Transparent,
            Foreground = CodeFg,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(12, 8, 12, 10),
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Document = new FlowDocument(paragraph) { PagePadding = new Thickness(0) }
        };

        // Thanh tiêu đề: tên ngôn ngữ + nút sao chép.
        // Phải là Button thật: RichTextBox chiếm chuột để bôi chọn chữ nên TextBlock + MouseLeftButtonUp không nhận được click.
        var copy = BuildCopyButton(code);

        var header = new DockPanel { Background = CodeHeaderBg };
        DockPanel.SetDock(copy, Dock.Right);
        header.Children.Add(copy);
        header.Children.Add(new TextBlock
        {
            Text = lang == "" ? "code" : lang,
            Foreground = CodeMuted,
            FontSize = 12,
            Margin = new Thickness(12, 5, 0, 5)
        });

        var stack = new StackPanel();
        stack.Children.Add(header);
        stack.Children.Add(body);

        return new BlockUIContainer(new Border
        {
            Background = CodeBg,
            CornerRadius = new CornerRadius(6),
            ClipToBounds = true,
            Margin = new Thickness(0, 4, 0, 10),
            Child = stack
        });
    }

    // --------------------------------------------------------------- inlines

    private static void AddInlines(ContainerInline? container, InlineCollection target)
    {
        if (container == null) return;

        foreach (var inline in container)
        {
            switch (inline)
            {
                case LiteralInline lit:
                    target.Add(new Run(lit.Content.ToString()));
                    break;

                case CodeInline code:
                    target.Add(new Run(code.Content)
                    {
                        FontFamily = CodeFont,
                        FontSize = 13,
                        Background = InlineCodeBg,
                        Foreground = InlineCodeFg
                    });
                    break;

                case EmphasisInline em:
                {
                    Span outer, inner;
                    if (em.DelimiterChar == '~')
                    {
                        outer = inner = new Span { TextDecorations = TextDecorations.Strikethrough };
                    }
                    else if (em.DelimiterChar is '*' or '_')
                    {
                        if (em.DelimiterCount >= 3)
                        {
                            var bold = new Bold();
                            var italic = new Italic();
                            bold.Inlines.Add(italic);
                            outer = bold; inner = italic;
                        }
                        else if (em.DelimiterCount == 2) outer = inner = new Bold();
                        else outer = inner = new Italic();
                    }
                    else
                    {
                        outer = inner = new Span();
                    }
                    AddInlines(em, inner.Inlines);
                    target.Add(outer);
                    break;
                }

                case LineBreakInline:
                    target.Add(new LineBreak());
                    break;

                case LinkInline link:
                {
                    var h = new Hyperlink { Foreground = LinkFg };
                    SetNavigateUri(h, link.Url);
                    if (link.IsImage && !link.Any()) h.Inlines.Add(new Run("[hình ảnh]"));
                    AddInlines(link, h.Inlines);
                    if (!h.Inlines.Any()) h.Inlines.Add(new Run(link.Url ?? ""));
                    target.Add(h);
                    break;
                }

                case AutolinkInline auto:
                {
                    var h = new Hyperlink(new Run(auto.Url)) { Foreground = LinkFg };
                    SetNavigateUri(h, auto.IsEmail ? "mailto:" + auto.Url : auto.Url);
                    target.Add(h);
                    break;
                }

                case HtmlEntityInline ent:
                    target.Add(new Run(ent.Transcoded.ToString()));
                    break;

                case HtmlInline html:
                    target.Add(new Run(html.Tag));
                    break;

                case Markdig.Extensions.TaskLists.TaskList task:
                    target.Add(new Run(task.Checked ? "☑ " : "☐ "));
                    break;

                case ContainerInline nested:
                    AddInlines(nested, target);
                    break;
            }
        }
    }

    private static void SetNavigateUri(Hyperlink h, string? url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeMailto))
        {
            h.NavigateUri = uri;
            h.ToolTip = uri.ToString();
        }
    }
}
