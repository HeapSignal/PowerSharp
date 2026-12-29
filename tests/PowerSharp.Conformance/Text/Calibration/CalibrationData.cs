// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text.Json;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Conformance.Text.Calibration;

/// <summary>
/// The positions that PowerPoint for macOS gave to the text of the calibration decks (docs/research/layout-calibration), and the same text laid out by PowerSharp.
/// The fonts are built with the metrics and the advances of the measured ones, which are not redistributable, so that the tests run on every machine.
/// </summary>
internal static class CalibrationData
{
    private static readonly Lazy<JsonElement> s_root = new(Load);

    internal static JsonElement Root => s_root.Value;

    internal static JsonElement[] Cases(string constant)
    {
        return [.. Root.GetProperty("boxes").EnumerateArray().Where(item => item.GetProperty("constant").GetString() == constant)];
    }

    /// <summary>Opens fonts that have the numbers of the measured ones and squares for glyphs.</summary>
    internal static FontProvider OpenFonts(IEnumerable<JsonElement> fonts, string characters)
    {
        byte[][] files = [.. fonts.Select(font => Build(font, characters))];
        string first = fonts.First().GetProperty("font").GetString()!;
        return FontProvider.Create(new FontOptions
        {
            Sources = new FontSourceSet { MemoryFonts = [.. files.Select(static file => (ReadOnlyMemory<byte>)file)], IncludeSystemFonts = false },
            DefaultRegularFont = first,
            DefaultEastAsianFont = first,
            DefaultSymbolFont = first,
        });
    }

    internal static LayoutRunStyle Style(string font, float size)
    {
        var slot = new FontSlotRequest(font);
        return new LayoutRunStyle { Fonts = new FontSlotRequests(slot, slot, slot), SizePt = size, Language = "en-US" };
    }

    internal static LayoutParagraph Paragraph(string text, LayoutRunStyle style, LayoutParagraphStyle? format = null, LayoutBullet? bullet = null, int index = 0)
    {
        return new LayoutParagraph(format ?? new LayoutParagraphStyle(), [new LayoutInline.Text(text, style, 0, text.Length)], style, bullet, index);
    }

    internal static TextBoxSettings Box(LayoutAnchor anchor)
    {
        return new TextBoxSettings { InsetLeftPt = 0, InsetTopPt = 0, InsetRightPt = 0, InsetBottomPt = 0, Anchor = anchor };
    }

    internal static LayoutAnchor Anchor(JsonElement item)
    {
        return item.GetProperty("anchor").GetString() switch
        {
            "ctr" => LayoutAnchor.Center,
            "b" => LayoutAnchor.Bottom,
            "just" => LayoutAnchor.Justified,
            "dist" => LayoutAnchor.Distributed,
            _ => LayoutAnchor.Top,
        };
    }

    internal static SizeF Size(JsonElement item)
    {
        return new SizeF(item.GetProperty("width").GetSingle(), item.GetProperty("height").GetSingle());
    }

    /// <summary>Gets the lines of a layout like those of the measurement: the text without white space, the left edge and the baseline.</summary>
    internal static List<(string Text, double X, double Y)> Lines(TextLayout layout, IReadOnlyList<string> paragraphs)
    {
        return
        [
            .. layout.Lines.Select(line =>
            {
                string text = paragraphs[line.ParagraphIndex];
                var start = Vector2.Transform(new Vector2(line.Bounds.X, line.BaselinePt), layout.FrameTransform);
                return (Squeeze(text.Substring(line.Start, Math.Min(line.Length, text.Length - line.Start))), (double)start.X, (double)start.Y);
            }),
        ];
    }

    internal static (string Text, double X, double Y)[] Lines(JsonElement item)
    {
        return [.. item.GetProperty("lines").EnumerateArray().Select(static line => (line[0].GetString()!, line[1].GetDouble(), line[2].GetDouble()))];
    }

    internal static string Squeeze(string text)
    {
        return new string([.. text.Where(static c => !char.IsWhiteSpace(c))]);
    }

    private static byte[] Build(JsonElement font, string characters)
    {
        int Get(string name, int index = 0)
        {
            return font.TryGetProperty(name, out JsonElement value) ? value[index].GetInt32() : 0;
        }

        int unitsPerEm = font.GetProperty("unitsPerEm").GetInt32();
        bool hasAdvances = font.TryGetProperty("advances", out JsonElement advances);
        return new TrueTypeFontWriter
        {
            Family = font.GetProperty("font").GetString(),
            GlyphCount = characters.Length + 1,
            Advances = [unitsPerEm / 2, .. characters.Select(c => hasAdvances ? advances.GetProperty(c.ToString()).GetInt32() : unitsPerEm / 2)],
            Metrics = new TrueTypeFontMetrics
            {
                UnitsPerEm = unitsPerEm,
                HheaAscender = Get("hhea"),
                HheaDescender = Get("hhea", 1),
                HheaLineGap = Get("hhea", 2),
                TypoAscender = Get("typo"),
                TypoDescender = Get("typo", 1),
                TypoLineGap = Get("typo", 2),
                WinAscent = Get("win"),
                WinDescent = Get("win", 1),
                UseTypoMetrics = font.TryGetProperty("useTypoMetrics", out JsonElement use) && use.GetBoolean(),
                UnderlinePosition = Get("underline"),
                UnderlineThickness = Get("underline", 1),
                StrikeoutSize = Get("strikeout"),
                StrikeoutPosition = Get("strikeout", 1),
            },
        }.Map(3, 1, [.. characters.Select(static (c, i) => ((int)c, i + 1))]).Write();
    }

    private static JsonElement Load()
    {
        using Stream stream = typeof(CalibrationData).Assembly.GetManifestResourceStream("Calibration/powerpoint-macos.json")!;
        using var document = JsonDocument.Parse(stream);
        return document.RootElement.Clone();
    }
}
