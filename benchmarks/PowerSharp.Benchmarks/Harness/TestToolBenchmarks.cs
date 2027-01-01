// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Bench;
using PowerSharp.Testing.Harness;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Benchmarks.Harness;

/// <summary>The comparisons of the test infrastructure: a pair of pages of 1920 x 1080 (NFR-TST-004), and a pair of XML parts of 10 MB (NFR-TST-005).</summary>
internal static class TestToolBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        yield return Micro.Of("testing.image.compare.1080p", "testing", Pages, static pages => _ = ImageComparer.Compare(pages.Expected, pages.Actual), "NFR-TST-004");
        yield return Micro.Of("testing.xml.diff.10MB", "testing", Parts, static parts => _ = XmlSemanticDiff.Compare(parts.Expected, parts.Actual), "NFR-TST-005");
    }

    // A page of soft colors with blocks that stand for its shapes, one of which is a little darker in the other picture.
    private static Pair<RgbaImage> Pages()
    {
        RgbaImage expected = new(1920, 1080);
        for (int y = 0; y < expected.Height; y++)
        {
            for (int x = 0; x < expected.Width; x++)
            {
                bool isShape = x / 120 % 2 == 1 && y / 90 % 2 == 1;
                int offset = ((y * expected.Width) + x) * 4;
                expected.Pixels[offset] = (byte)(isShape ? 40 + (x % 120) : 255 - (y / 16));
                expected.Pixels[offset + 1] = (byte)(isShape ? 90 + (y % 90) : 250);
                expected.Pixels[offset + 2] = (byte)(isShape ? 160 : 255 - (x / 32));
                expected.Pixels[offset + 3] = 255;
            }
        }

        RgbaImage actual = expected.Clone();
        for (int y = 90; y < 180; y++)
        {
            for (int x = 120; x < 240; x++)
            {
                actual.Pixels[((y * actual.Width) + x) * 4] -= 24;
            }
        }

        return new Pair<RgbaImage>(expected, actual);
    }

    private static Pair<string> Parts()
    {
        StringBuilder text = new("<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\">");
        for (int i = 0; text.Length < 10_000_000; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"<p:sp><p:nvSpPr><p:cNvPr id=\"{i}\" name=\"Shape {i}\"/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"{i * 7}\" y=\"{i * 3}\"/></a:xfrm></p:spPr><p:txBody><a:p><a:r><a:t>Text {i}</a:t></a:r></a:p></p:txBody></p:sp>");
        }

        string expected = text.Append("</p:sld>").ToString();
        return new Pair<string>(expected, expected.Replace("name=\"Shape 500\"", "name=\"Shape x\"", StringComparison.Ordinal));
    }

    private sealed record Pair<T>(T Expected, T Actual);
}
