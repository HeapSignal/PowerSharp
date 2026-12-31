// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Svg.Text;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Export.Web.Semantic;
using PowerSharp.Export.Web.Text;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Spreadsheet;
using PowerSharp.Tables;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Web;

// Reads what a slide says from the model, and keeps the pictures that the document links to (FR-WEB-233 to FR-WEB-235).
internal sealed class MarkdownDeckContent
{
    private const int MaxDepth = 64;

    private readonly Presentation _presentation;
    private readonly MarkdownExportOptions _options;
    private readonly MarkdownInlineWriter _inline;
    private readonly DiagnosticsReporter _reporter;
    private readonly MarkdownImageWriter _images;
    private readonly MarkdownEscaper _escaper;
    private readonly CancellationToken _ct;
    private readonly bool _writesRefs;
    private bool _reportedMergedCells;
    private int? _slideNumber;

    public MarkdownDeckContent(Presentation presentation, MarkdownExportOptions options, MarkdownEscaper escaper, DiagnosticsReporter reporter, bool savesFiles, CancellationToken ct)
    {
        _presentation = presentation;
        _options = options;
        _escaper = escaper;
        _reporter = reporter;
        _ct = ct;
        _images = new MarkdownImageWriter(presentation, options, reporter, savesFiles, ct);
        _inline = new MarkdownInlineWriter(escaper, reporter);
        _writesRefs = options.IncludeRefs && _inline.Features.InlineHtml;
        if (options.IncludeRefs && !_writesRefs)
        {
            reporter.Report(DiagnosticDescriptors.MarkdownFlavorCannotExpressConstruct, arguments: [new KeyValuePair<string, string>("construct", "refs")]);
        }
    }

    // The pictures to write, in the order in which the document first names them.
    public IEnumerable<(string Path, ReadOnlyMemory<byte> Data)> Files => _images.Files;

    public static string? TitleOf(Slide slide)
    {
        return slide.GetTitle();
    }

    public IReadOnlyList<MarkdownShape> BodyOf(Slide slide)
    {
        _slideNumber = slide.Number;
        var shapes = new List<MarkdownShape>();
        Read(slide.Shapes.Shapes, slide, shapes, 0);
        return shapes;
    }

    public MarkdownPicture? ImageOf(Slide slide)
    {
        return _images.GetPicture(slide);
    }

    public string? RefOf(object node)
    {
        return _writesRefs ? LlmMarkdownProfile.RefOf(node) : null;
    }

    public string? NumberLineOf(Slide slide)
    {
        return _options.ShowSlideNumbers ? MarkdownSlideExtras.NumberLine(_options.SlideNumberFormat, slide.Number, _presentation.Slides.Count, _escaper) : null;
    }

    public IReadOnlyList<MarkdownParagraph> NotesOf(Slide slide)
    {
        if (!_options.IncludeNotes || slide.Notes?.NotesText is not { } notes)
        {
            return [];
        }

        _slideNumber = slide.Number;
        MarkdownParagraph[] paragraphs = [.. notes.Paragraphs.Select(paragraph => ToParagraph(paragraph, null))];
        return paragraphs.Any(static paragraph => paragraph.Lines.Count > 0) ? paragraphs : [];
    }

    public IReadOnlyList<IReadOnlyList<MarkdownComment>> CommentsOf(Slide slide)
    {
        return _options.IncludeComments ? [.. slide.Comments.Where(static comment => comment.Parent is null).Select(ToThread)] : [];
    }

    private List<MarkdownComment> ToThread(Comment first)
    {
        var thread = new List<MarkdownComment>();
        var open = new Stack<(Comment Comment, int Level)>();
        open.Push((first, 0));
        while (open.TryPop(out (Comment Comment, int Level) next))
        {
            thread.Add(new MarkdownComment(
                next.Level,
                _inline.WriteText(next.Comment.Author.Name.Trim()).Trim(),
                next.Comment.Created?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                _inline.WriteText(next.Comment.Text)));
            for (int i = next.Comment.Replies.Count - 1; i >= 0; i--)
            {
                open.Push((next.Comment.Replies[i], next.Level + 1));
            }
        }

        return thread;
    }

    private void Read(IEnumerable<Shape> source, Slide slide, List<MarkdownShape> shapes, int depth)
    {
        foreach (Shape shape in source)
        {
            _ct.ThrowIfCancellationRequested();
            PlaceholderRole? placeholder = shape.Placeholder?.Type;
            if (shape.IsHidden || shape.IsDecorative
                || placeholder is PlaceholderRole.Title or PlaceholderRole.CenteredTitle or PlaceholderRole.SlideNumber or PlaceholderRole.DateTime or PlaceholderRole.Footer or PlaceholderRole.Header)
            {
                continue;
            }

            int start = shapes.Count;
            switch (shape)
            {
                case ShapeGroup group when depth < MaxDepth:
                    Read(group.Shapes, slide, shapes, depth + 1);
                    break;
                case PictureShape picture:
                    if (MarkdownExportTypes.Includes(_options.ExportType, MarkdownContentKind.Picture))
                    {
                        shapes.Add(new MarkdownPictureShape(_images.GetPicture(picture)));
                    }

                    break;
                case Table table:
                    AddTable(table, shapes);
                    break;
                case DiagramShape smartArt:
                    var nodes = new List<MarkdownParagraph>();
                    AddNodes(smartArt.Diagram.Nodes, 0, nodes);
                    if (nodes.Count > 0)
                    {
                        shapes.Add(new MarkdownTextShape(nodes));
                    }

                    break;
                case ChartShape chart:
                    AddChart(chart.Chart, shapes);
                    break;
                case VectorShape { TextBody: { } text }:
                    MarkdownParagraph[] paragraphs = [.. text.Paragraphs.Select(paragraph => ToParagraph(paragraph, shape.ClickAction))];
                    if (paragraphs.Any(static paragraph => paragraph.Lines.Count > 0))
                    {
                        shapes.Add(new MarkdownTextShape(paragraphs, placeholder == PlaceholderRole.Subtitle));
                    }

                    break;
                default:
                    break;
            }

            // The shapes of a group have their own refs.
            if (shapes.Count > start && shape is not ShapeGroup && RefOf(shape) is { } reference)
            {
                shapes[start] = shapes[start] with { Ref = reference };
            }
        }
    }

    private void AddTable(Table table, List<MarkdownShape> shapes)
    {
        var rows = new List<IReadOnlyList<string>>();
        var alignments = new List<string>();
        bool isMerged = false;
        foreach (TableRow row in table.Rows)
        {
            var cells = new List<string>();
            foreach (TableCell cell in row.Cells)
            {
                bool isCovered = cell.IsHorizontalContinuation || cell.IsVerticalContinuation;
                isMerged |= isCovered;
                Paragraph[] paragraphs = isCovered || cell.TextBody is not { } body ? [] : [.. body.Paragraphs];
                if (rows.Count == 0)
                {
                    alignments.Add((cell.TextBody is { Paragraphs.Count: > 0 } first ? first.Paragraphs[0].GetEffective().Alignment : ParagraphAlignment.Left) switch
                    {
                        ParagraphAlignment.Center => "center",
                        ParagraphAlignment.Right => "right",
                        _ => "left",
                    });
                }

                cells.Add(string.Join(_inline.Features.InlineHtml ? "<br>" : " ", paragraphs.SelectMany(CellLines)));
            }

            rows.Add(cells);
        }

        if (isMerged && !_reportedMergedCells)
        {
            _reportedMergedCells = true;
            _reporter.Report(DiagnosticDescriptors.MergedTableCellsFlattenedInMarkdown);
        }

        if (rows.Count > 0)
        {
            shapes.Add(new MarkdownTableShape(rows, alignments));
        }
    }

    public void AddNodes(IReadOnlyList<SmartArtItem> nodes, int level, List<MarkdownParagraph> paragraphs)
    {
        foreach (SmartArtItem node in nodes)
        {
            if (node.IsHidden || level >= MaxDepth)
            {
                continue;
            }

            string[] lines = [.. node.Text.Paragraphs.SelectMany(paragraph => _inline.Write(Segments(paragraph)))];
            if (lines.Length > 0)
            {
                paragraphs.Add(new MarkdownParagraph(lines, MarkdownListKind.Bulleted, level) { IsMarkdown = true });
            }

            AddNodes(node.Children, level + 1, paragraphs);
        }
    }

    // FR-WEB-251: the title in bold, then a table of the categories and the series.
    public void AddChart(Chart chart, List<MarkdownShape> shapes)
    {
        string title = _inline.WriteText((chart.Title?.Text?.PlainText ?? string.Empty).Trim()).Trim();
        if (title.Length > 0)
        {
            shapes.Add(new MarkdownTextShape([new MarkdownParagraph(["**" + title + "**"]) { IsMarkdown = true }]));
        }

        ChartCategories categories = chart.Data.Categories;
        if (chart.Series.Count == 0)
        {
            return;
        }

        if (HasOwnPoints(chart))
        {
            AddPoints(chart, shapes);
            return;
        }

        int count = Math.Max(categories.Count, chart.Series.Max(static series => series.Values.PointCount));
        ChartValues? labels = categories.FindValues();
        int[][] groups = SemanticChartTableWriter.GetGroups(labels);
        NumberFormatContext context = LegendEntryTexts.ContextOf(chart);
        var rows = new List<IReadOnlyList<string>>
        {
            new[] { string.Empty }.Concat(chart.Series.Select(series => Cell(series.Name.PlainText))).ToArray(),
        };
        for (int i = 0; i < count; i++)
        {
            var row = new List<string> { i < categories.Count ? Cell(SemanticChartTableWriter.GetCategory(labels, groups, i, context)) : string.Empty };
            row.AddRange(chart.Series.Select(series => i < series.Values.PointCount ? Cell(Text(series.Values[i])) : string.Empty));
            rows.Add(row);
        }

        shapes.Add(new MarkdownTableShape(rows, [.. rows[0].Select(static (_, column) => column == 0 ? "left" : "right")]));
    }

    // The points of a series may have X values that no other series has, and sizes: they do not fit in a table with a column for each series.
    private static bool HasOwnPoints(Chart chart)
    {
        if (!chart.Series.All(static series => series.Group.Kind is ChartGroupKind.Scatter or ChartGroupKind.Bubble))
        {
            return false;
        }

        ChartValues first = chart.Series[0].Categories;
        return chart.Series.Any(series => series.BubbleSizes is { PointCount: > 0 }
            || !Enumerable.Range(0, Math.Max(first.PointCount, series.Categories.PointCount)).All(i => i < first.PointCount && i < series.Categories.PointCount && first[i].Equals(series.Categories[i])));
    }

    private void AddPoints(Chart chart, List<MarkdownShape> shapes)
    {
        bool hasSizes = chart.Series.Any(static series => series.BubbleSizes is { PointCount: > 0 });
        var rows = new List<IReadOnlyList<string>> { (string[])[Cell("Series"), "X", "Y", .. hasSizes ? ["Size"] : (string[])[]] };
        foreach (DataSeries series in chart.Series)
        {
            string name = Cell(series.GetEffectiveName());
            for (int i = 0; i < Math.Max(series.Values.PointCount, series.Categories.PointCount); i++)
            {
                var row = new List<string> { name, series.Categories.PointCount == 0 ? (i + 1).ToString(CultureInfo.InvariantCulture) : Value(series.Categories, i), Value(series.Values, i) };
                if (hasSizes)
                {
                    row.Add(Value(series.BubbleSizes, i));
                }

                rows.Add(row);
            }
        }

        shapes.Add(new MarkdownTableShape(rows, [.. rows[0].Select(static (_, column) => column == 0 ? "left" : "right")]));

        string Value(ChartValues? values, int index)
        {
            return values is not null && index < values.PointCount ? Cell(Text(values[index])) : string.Empty;
        }
    }

    private static string Text(ChartValue value)
    {
        return value.Text ?? (value.Kind == ChartValueKind.Number ? value.Number.ToString("R", CultureInfo.InvariantCulture) : string.Empty);
    }

    private string Cell(string? text)
    {
        return MarkdownTableWriter.HasHtmlCells(_inline.Features)
            ? Html.HtmlEscaper.EscapeText(HtmlExportSession.OneLine(text))
            : _inline.WriteText(text ?? string.Empty, isCell: true);
    }

    private IReadOnlyList<string> CellLines(Paragraph paragraph)
    {
        List<MarkdownSegment> segments = Segments(paragraph);
        return MarkdownTableWriter.HasHtmlCells(_inline.Features) ? _inline.WriteHtml(segments) : _inline.Write(segments, isCell: true);
    }

    // A click on the text goes where a click on its shape goes, unless a run has a link of its own.
    private MarkdownParagraph ToParagraph(Paragraph paragraph, Hyperlink? shapeLink)
    {
        EffectiveParagraphProperties effective = paragraph.GetEffective();
        EffectiveBullet bullet = effective.Bullet;
        MarkdownListKind kind = !bullet.IsVisible ? MarkdownListKind.None
            : bullet.Kind == BulletKind.AutoNumber ? MarkdownListKind.Numbered
            : MarkdownListKind.Bulleted;
        List<MarkdownSegment> segments = Segments(paragraph);
        if (shapeLink?.Url is { Length: > 0 } url)
        {
            for (int i = 0; i < segments.Count; i++)
            {
                if (segments[i] is { Url: null, Math: null } segment && segment.Text != "\n")
                {
                    segments[i] = segment with { Url = url, Title = shapeLink.Tooltip };
                }
            }
        }

        IReadOnlyList<string> lines = _inline.Write(segments, canHoldBlocks: kind == MarkdownListKind.None);
        return new MarkdownParagraph(lines, kind, effective.Level, bullet.StartAt, bullet.Scheme?.ToString() ?? string.Empty) { IsMarkdown = true, Number = bullet.Number };
    }

    private List<MarkdownSegment> Segments(Paragraph paragraph)
    {
        var segments = new List<MarkdownSegment>();
        foreach (InlineItem item in paragraph.Items)
        {
            switch (item)
            {
                case Run run:
                    segments.Add(ReadableSegment(run.Text, run.GetEffective()));
                    break;
                case TextField field:
                    segments.Add(ReadableSegment(InlineContentMapper.GetText(field, _slideNumber), field.GetEffective()));
                    break;
                case LineBreak:
                    segments.Add(new MarkdownSegment("\n"));
                    break;
                case Equations.EquationItem math:
                    segments.Add(new MarkdownSegment(string.Empty) { Math = math });
                    break;
                default:
                    break;
            }
        }

        return segments;
    }

    // Markdown has no fonts: a check mark of Wingdings is written as the character that looks like it.
    private static MarkdownSegment ReadableSegment(string text, EffectiveRunProperties values)
    {
        string latin = values.Latin.Typeface;
        string? readable = null;
        if (text.AsSpan().ContainsAnyInRange('\uF020', '\uF0FF') && values.Symbol is { } symbol)
        {
            readable = string.Concat(text.Select(c => c is >= '\uF020' and <= '\uF0FF' && SymbolFontRemapping.TryMap(symbol.Typeface, c, out int mapped) ? char.ConvertFromUtf32(mapped) : c.ToString()));
        }

        return Segment(SymbolFontRemapping.IsRemapped(latin) ? SymbolFontRemapping.Map(latin, readable ?? text) ?? readable ?? text : readable ?? text, values);
    }

    public static MarkdownSegment Segment(string text, EffectiveRunProperties values)
    {
        double baseline = values.Baseline.ToFraction();
        Hyperlink? link = values.ClickHyperlink;
        return new MarkdownSegment(text)
        {
            IsBold = values.Bold,
            IsItalic = values.Italic,
            IsStruck = values.Strike is TextStrike.Single or TextStrike.Double,
            // A link is underlined without saying so.
            IsUnderlined = link is null && values.Underline is not (TextUnderline.None or TextUnderline.Unknown),
            Script = baseline > 0d ? 1 : baseline < 0d ? -1 : 0,
            IsCode = SvgTextWriter.GenericFamily(values.Latin.Typeface) == "monospace",
            Url = link?.Url,
            Title = link?.Tooltip,
        };
    }
}
