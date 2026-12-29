#!/usr/bin/env dotnet
// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
//
// The layout calibration tool (T12.25.01, TR-LYT-006).
//
//   dotnet run tools/LayoutCalibration/LayoutCalibration.cs -- self-test
//   dotnet run tools/LayoutCalibration/LayoutCalibration.cs -- cases <cases.json>
//   dotnet run tools/LayoutCalibration/LayoutCalibration.cs -- compare <cases.json> <deck.pdf> [-v]
//   dotnet run tools/LayoutCalibration/LayoutCalibration.cs -- decks <out folder> <NotoSans-Regular.ttf>
//   dotnet run tools/LayoutCalibration/LayoutCalibration.cs -- pdf <out folder> <font folder>...
//   dotnet run tools/LayoutCalibration/LayoutCalibration.cs -- dump <deck.pdf> <out.json>
//
// "cases" writes the text boxes that isolate the constants of chapter 12 section 6.21. PowerPoint makes a deck of them and exports it to
// PDF (corpus/reference/calibration/New-CalibrationDecks.ps1). "compare" reads the positions of the glyphs from the text operators of the
// PDF and compares line breaks and baselines with the layout of PowerSharp.

#:project ../../src/PowerSharp.Text/PowerSharp.Text.csproj
#:property PublishAot=false
#:property InvariantGlobalization=true
#:property ImplicitUsings=enable
#:project ../../src/PowerSharp.Export.Pdf/PowerSharp.Export.Pdf.csproj
#:include PdfText.cs
#:include CalibrationDecks.cs
#:include CalibrationPictures.cs

using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp;
using PowerSharp.Export.Pdf;
using PowerSharp.Formats;
using PowerSharp.LayoutCalibration;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Text;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

switch (args)
{
    case ["self-test"]:
        return SelfTest.Run();
    case ["cases", var output]:
        File.WriteAllText(output, JsonSerializer.Serialize(Cases.All(), CaseJson.Default.ListCalibrationCase));
        return 0;
    case ["compare", var casesPath, var pdfPath, .. var rest]:
        return Comparison.Run(JsonSerializer.Deserialize(File.ReadAllText(casesPath), CaseJson.Default.ListCalibrationCase)!, PdfText.Read(File.ReadAllBytes(pdfPath)), rest is ["-v"]);
    case ["decks", var folder, var font]:
        return Decks.Write(folder, font);
    case ["pdf", var folder, .. var fonts]:
        return Decks.Export(folder, fonts);
    case ["dump", var pdfPath, var output]:
        File.WriteAllText(output, JsonSerializer.Serialize(PdfText.Read(File.ReadAllBytes(pdfPath)), DumpJson.Default.ListPdfPage));
        return 0;
    default:
        Console.Error.WriteLine("usage: self-test | cases <cases.json> | compare <cases.json> <deck.pdf> [-v]");
        return 2;
}

/// <summary>A text box on a slide of its own, which isolates one constant. Lengths are points.</summary>
internal sealed record CalibrationCase(string Id, string Constant, string Font, float Size, float Width, string[] Paragraphs)
{
    public float Left { get; init; } = 36;

    public float Top { get; init; } = 36;

    public float Height { get; init; } = 460;

    // A multiple of single spacing, or points when LineSpacingInPoints.
    public float LineSpacing { get; init; } = 1;

    public bool LineSpacingInPoints { get; init; }

    public float SpaceBefore { get; init; }

    public bool SpaceBeforeInPoints { get; init; }

    public bool Bold { get; init; }

    public bool Justify { get; init; }

    public string Anchor { get; init; } = "top";

    // Raises or lowers the second word of every paragraph, as a fraction of the size.
    public float BaselineShift { get; init; }

    public bool SmallCaps { get; init; }
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(List<CalibrationCase>))]
internal sealed partial class CaseJson : JsonSerializerContext;

// The points of a path are tuples, which are fields.
[JsonSourceGenerationOptions(IncludeFields = true, NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals)]
[JsonSerializable(typeof(List<PdfPage>))]
internal sealed partial class DumpJson : JsonSerializerContext;

internal static class Decks
{
    /// <summary>Writes the decks for PowerPoint, with the open font embedded, and the names of their slides.</summary>
    public static int Write(string folder, string font)
    {
        foreach (CalibrationDeck deck in CalibrationDecks.All())
        {
            using (deck)
            {
                _ = deck.Presentation.Fonts.AddEmbeddedFont(File.ReadAllBytes(font), FontEmbeddingScope.AllCharacters);
                deck.Presentation.Save(Path.Combine(folder, deck.Name + ".pptx"), new SaveOptions { Layout = RenderingLayoutServices.Default });
                File.WriteAllLines(Path.Combine(folder, deck.Name + ".txt"), deck.Cases);
            }
        }

        return 0;
    }

    /// <summary>Writes PowerSharp's PDF of the decks.</summary>
    public static int Export(string folder, string[] fontFolders)
    {
        var fonts = new FontOptions { Sources = new FontSourceSet { Folders = fontFolders } };
        foreach (CalibrationDeck deck in CalibrationDecks.All())
        {
            using (deck)
            {
                _ = deck.Presentation.SaveAsPdf(Path.Combine(folder, deck.Name + "-powersharp.pdf"), new PdfExportOptions { Rendering = new RenderOptions { Fonts = fonts } });
            }
        }

        return 0;
    }
}

internal static class Cases
{
    private const string Words = "Layout engines place every word on a line until the next one no longer fits, and then they start another line below it. "
        + "Small differences of advances, kerning and rounding move a break, so that each paragraph is a test of its own.";

    private const string Short = "Hamburgefonstiv quick brown fox";

    public static List<CalibrationCase> All()
    {
        var cases = new List<CalibrationCase>();
        foreach (string font in (string[])["Arial", "Calibri", "Times New Roman", "Verdana"])
        {
            string key = font.Split(' ')[0].ToLowerInvariant();
            cases.Add(new("single-" + key + "-18", "LineMetricsSource", font, 18, 400, [Short, Short, Short, Short]));
            cases.Add(new("single-" + key + "-40", "LineMetricsSource", font, 40, 600, [Short, Short, Short, Short]));
            foreach (int width in (int[])[200, 317, 455])
            {
                cases.Add(new("wrap-" + key + "-" + width.ToString(CultureInfo.InvariantCulture), "line breaks", font, 16, width, [Words, Words]));
            }
        }

        CalibrationCase spacing = new("percent-90", "PercentSpacingPlacement", "Arial", 24, 320, [Words, Short]) { LineSpacing = 0.9f };
        cases.Add(spacing);
        cases.Add(spacing with { Id = "percent-150", LineSpacing = 1.5f });
        cases.Add(spacing with { Id = "exact-20", Constant = "ExactSpacingBaseline", LineSpacing = 20, LineSpacingInPoints = true });
        cases.Add(spacing with { Id = "exact-40", Constant = "ExactSpacingBaseline", LineSpacing = 40, LineSpacingInPoints = true });
        cases.Add(spacing with { Id = "before-percent", Constant = "SpacePercentBase", LineSpacing = 1, SpaceBefore = 0.5f, Paragraphs = [Short, Short, Short] });
        cases.Add(spacing with { Id = "before-points", Constant = "HonorSpaceFirstLastParagraph", LineSpacing = 1, SpaceBefore = 18, SpaceBeforeInPoints = true, Paragraphs = [Short, Short] });
        cases.Add(new("super", "SuperSubScale", "Arial", 32, 700, [Short, Short]) { BaselineShift = 0.3f });
        cases.Add(new("sub", "SuperSubScale", "Arial", 32, 700, [Short, Short]) { BaselineShift = -0.25f });
        cases.Add(new("smallcaps", "SmallCapsScale", "Calibri", 28, 700, [Short, Short]) { SmallCaps = true });
        cases.Add(new("bold-wrap", "advances of bold faces", "Arial", 16, 317, [Words]) { Bold = true });
        cases.Add(new("justify", "justification", "Arial", 16, 317, [Words]) { Justify = true });
        cases.Add(new("anchor-middle", "anchoring", "Arial", 20, 320, [Short, Short]) { Anchor = "middle" });
        cases.Add(new("anchor-bottom", "anchoring", "Arial", 20, 320, [Short, Short]) { Anchor = "bottom" });
        return cases;
    }
}

internal static class Comparison
{
    public static int Run(List<CalibrationCase> cases, List<PdfPage> pages, bool verbose)
    {
        if (pages.Count != cases.Count)
        {
            Console.Error.WriteLine("The PDF has " + pages.Count.ToString(CultureInfo.InvariantCulture) + " pages for " + cases.Count.ToString(CultureInfo.InvariantCulture) + " cases.");
            return 1;
        }

        using var fonts = FontProvider.Create();
        var totals = new SortedDictionary<string, int[]>(StringComparer.Ordinal);
        int[] total = new int[4];
        Console.WriteLine("case | constant | paragraphs with equal breaks | baselines within 0.5 pt | largest difference (pt)");
        for (int i = 0; i < cases.Count; i++)
        {
            CalibrationCase item = cases[i];
            List<(string Text, double Baseline)> expected = PdfText.Lines(pages[i].Glyphs, item.Size);
            List<(int Paragraph, string Text, double Baseline)> actual = Layout(item, fonts);
            int[] counts = new int[4];
            double largest = 0;
            int at = 0;
            foreach (IGrouping<int, (int Paragraph, string Text, double Baseline)> paragraph in actual.GroupBy(static l => l.Paragraph))
            {
                string text = Squeeze(item.Paragraphs[paragraph.Key]);

                // The PDF lines of this paragraph: those that make up its text.
                var lines = new List<(string Text, double Baseline)>();
                var joined = new StringBuilder();
                while (at < expected.Count && joined.Length < text.Length)
                {
                    joined.Append(expected[at].Text);
                    lines.Add(expected[at++]);
                }

                List<(int Paragraph, string Text, double Baseline)> mine = [.. paragraph];
                counts[1]++;
                bool equal = mine.Count == lines.Count && mine.Zip(lines).All(static p => string.Equals(p.First.Text, p.Second.Text, StringComparison.OrdinalIgnoreCase));
                counts[0] += equal ? 1 : 0;
                for (int line = 0; line < Math.Max(mine.Count, lines.Count); line++)
                {
                    counts[3]++;
                    double difference = line < mine.Count && line < lines.Count ? mine[line].Baseline - lines[line].Baseline : double.NaN;
                    if (Math.Abs(difference) <= 0.5)
                    {
                        counts[2]++;
                    }

                    if (Math.Abs(difference) > Math.Abs(largest))
                    {
                        largest = difference;
                    }

                    if (verbose)
                    {
                        Console.WriteLine(FormattableString.Invariant($"    {(line < lines.Count ? lines[line].Baseline : 0):F2} {(line < lines.Count ? lines[line].Text : string.Empty)} | {(line < mine.Count ? mine[line].Baseline : 0):F2} {(line < mine.Count ? mine[line].Text : string.Empty)}"));
                    }
                }
            }

            Console.WriteLine(FormattableString.Invariant($"{item.Id} | {item.Constant} | {counts[0]}/{counts[1]} | {counts[2]}/{counts[3]} | {largest:F2}"));
            if (!totals.TryGetValue(item.Constant, out int[]? sums))
            {
                totals.Add(item.Constant, sums = new int[4]);
            }

            for (int c = 0; c < 4; c++)
            {
                sums[c] += counts[c];
                total[c] += counts[c];
            }
        }

        Console.WriteLine();
        foreach ((string constant, int[] sums) in totals)
        {
            Console.WriteLine(FormattableString.Invariant($"{constant}: breaks {sums[0]}/{sums[1]}, baselines {sums[2]}/{sums[3]}"));
        }

        Console.WriteLine(FormattableString.Invariant($"all: breaks {100.0 * total[0] / total[1]:F1} % (target 98), baselines {100.0 * total[2] / total[3]:F1} % (target 95)"));
        return 0;
    }

    private static string Squeeze(string text)
    {
        return new string([.. text.Where(static c => !char.IsWhiteSpace(c))]);
    }

    // The lines of the layout of a case: their paragraph, their text without spaces and their baseline from the top of the slide.
    private static List<(int Paragraph, string Text, double Baseline)> Layout(CalibrationCase item, FontProvider fonts)
    {
        var slot = new FontSlotRequest(item.Font);
        var style = new LayoutRunStyle
        {
            Fonts = new FontSlotRequests(slot, slot, slot),
            SizePt = item.Size,
            Language = "en-US",
            Bold = item.Bold,
            KerningMinSizePt = 0,
            Caps = item.SmallCaps ? LayoutCaps.Small : default,
        };
        var paragraphStyle = new LayoutParagraphStyle
        {
            Alignment = item.Justify ? LayoutAlignment.Justify : default,
            LineSpacing = new LayoutSpacing(item.LineSpacingInPoints, item.LineSpacing),
            SpaceBefore = new LayoutSpacing(item.SpaceBeforeInPoints, item.SpaceBefore),
        };
        var paragraphs = new List<LayoutParagraph>();
        foreach (string text in item.Paragraphs)
        {
            var inlines = new List<LayoutInline>();
            int first = text.IndexOf(' ', StringComparison.Ordinal) + 1;
            int second = text.IndexOf(' ', first);
            if (item.BaselineShift != 0 && first > 0 && second > first)
            {
                inlines.Add(new LayoutInline.Text(text[..first], style, 0, first));
                inlines.Add(new LayoutInline.Text(text[first..second], style with { BaselineShift = item.BaselineShift }, first, second - first));
                inlines.Add(new LayoutInline.Text(text[second..], style, second, text.Length - second));
            }
            else
            {
                inlines.Add(new LayoutInline.Text(text, style, 0, text.Length));
            }

            paragraphs.Add(new LayoutParagraph(paragraphStyle, inlines, style, null, paragraphs.Count));
        }

        var input = new TextLayoutInput
        {
            TextRectangle = new SizeF(item.Width, item.Height),
            Box = new TextBoxSettings { Anchor = item.Anchor switch { "middle" => LayoutAnchor.Center, "bottom" => LayoutAnchor.Bottom, _ => LayoutAnchor.Top } },
            Paragraphs = paragraphs,
        };
        TextLayout layout = TextLayoutEngine.Layout(input, fonts);
        return
        [
            .. layout.Lines.Select(line => (
                line.ParagraphIndex,
                Squeeze(item.Paragraphs[line.ParagraphIndex].Substring(line.Start, Math.Min(line.Length, item.Paragraphs[line.ParagraphIndex].Length - line.Start))),
                (double)item.Top + Vector2.Transform(new Vector2(0, line.BaselinePt), layout.FrameTransform).Y)),
        ];
    }
}

/// <summary>A PDF with glyphs at known positions, read back.</summary>
internal static class SelfTest
{
    public static int Run()
    {
        // A page 200 high. "AB" at (10, 150) with a font of 20: A advances 500/1000 and B 700/1000; "C" one line of 30 below, after a
        // kern of -100 in a TJ, inside a translation of (5, 0).
        const string Content = "BT /F1 20 Tf 30 TL 1 0 0 1 10 150 Tm (AB) Tj ET q 1 0 0 1 5 0 cm BT /F1 20 Tf 10 120 Td [-100 (C)] TJ ET Q";
        const string Map = "1 beginbfrange <41> <43> <0041> endbfrange";
        var pdf = new MemoryStream();
        void Write(string text)
        {
            pdf.Write(Encoding.Latin1.GetBytes(text));
        }
        void Stream(int number, string body)
        {
            var packed = new MemoryStream();
            using (var deflate = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
            {
                deflate.Write(Encoding.Latin1.GetBytes(body));
            }

            Write(FormattableString.Invariant($"{number} 0 obj\n<< /Length {packed.Length} /Filter /FlateDecode >>\nstream\n"));
            pdf.Write(packed.ToArray());
            Write("\nendstream\nendobj\n");
        }

        Write("%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        Write("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 300 200] >>\nendobj\n");
        Write("3 0 obj\n<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>\nendobj\n");
        Write("4 0 obj\n<< /Type /Font /Subtype /TrueType /FirstChar 65 /Widths [500 700 600] /ToUnicode 6 0 R >>\nendobj\n");
        Stream(5, Content);
        Stream(6, Map);

        List<PdfPage> pages = PdfText.Read(pdf.ToArray());
        (string Text, double X, double Y)[] expected = [("A", 10, 50), ("B", 20, 50), ("C", 17, 80)];
        bool ok = pages.Count == 1 && pages[0].Glyphs.Count == expected.Length
            && pages[0].Glyphs.Zip(expected).All(static p => p.First.Text == p.Second.Text && Math.Abs(p.First.X - p.Second.X) < 1e-9 && Math.Abs(p.First.Y - p.Second.Y) < 1e-9)
            && PdfText.Lines(pages[0].Glyphs, 20) is [("AB", 50), ("C", 80)];
        Console.WriteLine(ok ? "self-test passed" : "self-test FAILED: " + string.Join("; ", pages.SelectMany(static p => p.Glyphs)));
        return ok ? 0 : 1;
    }
}
