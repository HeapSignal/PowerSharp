// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Pdf;
using PowerSharp.Export.Pdf.Tests.Text;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Xps;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Conformance.Text;

/// <summary>
/// The place of every glyph in each output (RR-LYT-014): read back from the PDF, XPS and SVG files, and seen in the pixels of the picture. Each one is compared with the glyph runs of the
/// scene, so what an output moves, rounds or lays out again by itself shows.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("RR-LYT-014")]
public sealed partial class TextPlacementTests
{
    // Every output rounds its numbers: PDF widths to thousandths and XPS advances to hundredths of an em, SVG lengths to thousandths of a pixel.
    private const double Tolerance = 0.02;

    private const int PixelsPerPoint = 4;

    private static readonly Lazy<Presentation> s_deck = new(CreateDeck);

    private static RenderOptions Rendering => new() { Fonts = TestFonts.Options };

    [TestMethod]
    public void Scene_HasTheTextsOfTheSlide()
    {
        List<Placed> glyphs = Expected();
        Assert.IsGreaterThan(300, glyphs.Count);
        Assert.IsGreaterThan(20, glyphs.Select(static glyph => Math.Round(glyph.At.M32, 1)).Distinct().Count(), "There are many lines.");
    }

    [TestMethod]
    public void Pdf_HasTheGlyphsWhereTheLayoutHasThem()
    {
        using var output = new MemoryStream();
        _ = s_deck.Value.SaveAsPdf(output, new PdfExportOptions { Rendering = Rendering, Compression = new PdfCompressionOptions { ObjectStreams = false } });
        PageText page = PdfTextExtractor.Extract(output.ToArray()).Single();
        float height = (float)Scene().DisplayList.PageSize.Height;
        Compare([.. page.Codes.Select(code => (code.X, height - code.Y))]);
    }

    [TestMethod]
    public void Xps_HasTheGlyphsWhereTheLayoutHasThem()
    {
        var defaults = new XpsExportOptions();
        using var output = new MemoryStream();
        _ = s_deck.Value.SaveAsXps(output, defaults with { Rendering = defaults.Rendering with { Fonts = TestFonts.Options } });
        using var zip = new ZipArchive(output, ZipArchiveMode.Read);
        using Stream content = zip.Entries.Single(static entry => entry.Name.EndsWith(".fpage", StringComparison.OrdinalIgnoreCase)).Open();

        // An advance that is the one of the font is left out.
        var faces = Runs().Select(static run => run.Run.Face).DistinctBy(static face => face.Identity).ToList();
        Assert.HasCount(1, faces);
        var places = new List<(double, double)>();
        foreach (XElement run in XDocument.Load(content).Descendants().Where(static element => element.Name.LocalName == "Glyphs"))
        {
            Matrix3x2 transform = TransformOf(run, static element => Matrix((string?)element.Attribute("RenderTransform")));
            double size = Number(run, "FontRenderingEmSize");
            double pen = Number(run, "OriginX");
            foreach (string item in ((string)run.Attribute("Indices")!).Split(';'))
            {
                string[] parts = item[(item.IndexOf(')', StringComparison.Ordinal) + 1)..].Split(',');
                double Part(int index, double missing)
                {
                    return parts.Length > index && parts[index].Length > 0 ? double.Parse(parts[index], CultureInfo.InvariantCulture) * size / 100 : missing;
                }

                places.Add(Map(transform, pen + Part(2, 0), Number(run, "OriginY") - Part(3, 0)));
                pen += Part(1, faces[0].GetHorizontalAdvance(uint.Parse(parts[0], CultureInfo.InvariantCulture)) * size);
            }
        }

        Compare([.. places.Select(static place => (place.Item1 * 0.75, place.Item2 * 0.75))]);
    }

    [TestMethod]
    public void Svg_HasTheGlyphsWhereTheLayoutHasThem()
    {
        string svg = s_deck.Value.Slides[0].ToSvgString(SvgExportOptions.Default with { Rendering = Rendering });
        var places = new List<(double, double)>();
        foreach (XElement run in XDocument.Parse(svg).Descendants().Where(static element => element.Name.LocalName == "tspan" && element.Attribute("x") is not null))
        {
            XElement line = run.Ancestors().First(static element => element.Name.LocalName == "text");
            double[] across = Numbers(run.Attribute("x")!);
            Assert.HasCount(run.Value.Length, across, "Each character of this text is a glyph with a place.");
            Assert.IsNull(run.Attribute("dx") ?? run.Attribute("dy") ?? run.Attribute("y"));
            double down = Numbers(line.Attribute("y")!).Single();
            Matrix3x2 transform = TransformOf(run, static element => Matrix((string?)element.Attribute("transform")));
            places.AddRange(across.Select(x => Map(transform, x, down)));
        }

        Compare(places);
    }

    [TestMethod]
    public void Picture_HasTheGlyphsWhereTheLayoutHasThem()
    {
        using RenderedImage image = s_deck.Value.Slides[0].RenderToImage(new RasterOptions { Scale = PixelsPerPoint, Backend = RasterBackendKind.Managed }, Rendering);
        int width = image.Width;
        bool[,] ink = new bool[width, image.Height];
        for (int y = 0; y < image.Height; y++)
        {
            ReadOnlySpan<byte> row = image.Pixels.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                // The page is white, and the text is dark.
                ink[x, y] = row[4 * x] < 250;
            }
        }

        bool[,] allowed = new bool[width, image.Height];
        foreach (Placed glyph in Expected().Where(static glyph => !glyph.IsSpace))
        {
            RectangleF box = PathBounds.Compute(glyph.Face.GetOutline(glyph.Id), glyph.At * Matrix3x2.CreateScale(PixelsPerPoint));
            (int left, int top, int right, int bottom) = ((int)Math.Floor(box.Left), (int)Math.Floor(box.Top), (int)Math.Ceiling(box.Right), (int)Math.Ceiling(box.Bottom));
            string what = FormattableString.Invariant($"glyph {glyph.Id} of '{glyph.Text}' at ({glyph.At.M31}, {glyph.At.M32})");

            // The glyph reaches each side of its box, within two pixels, which are half a point.
            Assert.IsTrue(HasInk(left, top, left + 2, bottom), what + " is too far right.");
            Assert.IsTrue(HasInk(right - 2, top, right, bottom), what + " is too far left.");
            Assert.IsTrue(HasInk(left, top, right, top + 2), what + " is too low.");
            Assert.IsTrue(HasInk(left, bottom - 2, right, bottom), what + " is too high.");
            for (int y = top - 1; y <= bottom; y++)
            {
                for (int x = left - 1; x <= right; x++)
                {
                    allowed[x, y] = true;
                }
            }
        }

        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Assert.IsTrue(allowed[x, y] || !ink[x, y], FormattableString.Invariant($"The pixel ({x}, {y}) is painted where no glyph is."));
            }
        }

        bool HasInk(int fromX, int fromY, int toX, int toY)
        {
            for (int y = fromY; y < toY; y++)
            {
                for (int x = fromX; x < toX; x++)
                {
                    if (ink[x, y])
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }

    private static (double X, double Y) Map(Matrix3x2 transform, double x, double y)
    {
        return ((x * transform.M11) + (y * transform.M21) + transform.M31, (x * transform.M12) + (y * transform.M22) + transform.M32);
    }

    private static Matrix3x2 TransformOf(XElement element, Func<XElement, Matrix3x2> own)
    {
        return element.AncestorsAndSelf().Aggregate(Matrix3x2.Identity, (inner, outer) => inner * own(outer));
    }

    private static Matrix3x2 Matrix(string? text)
    {
        if (text is null)
        {
            return Matrix3x2.Identity;
        }

        // Every other form, such as rotate(20), has fewer numbers.
        float[] parts = [.. NumberPattern().Matches(text).Select(static match => float.Parse(match.Value, CultureInfo.InvariantCulture))];
        Assert.HasCount(6, parts, text);
        return new Matrix3x2(parts[0], parts[1], parts[2], parts[3], parts[4], parts[5]);
    }

    private static double[] Numbers(XAttribute attribute)
    {
        return [.. attribute.Value.Split(' ').Select(static number => double.Parse(number, CultureInfo.InvariantCulture))];
    }

    private static double Number(XElement element, string name)
    {
        return double.Parse((string)element.Attribute(name)!, CultureInfo.InvariantCulture);
    }

    // Each glyph of the layout is there once and nothing else is. Spaces may be left out.
    private static void Compare(List<(double X, double Y)> actual)
    {
        List<Placed> expected = Expected();
        int found = 0;
        double worst = 0;
        foreach (Placed glyph in expected)
        {
            (int Index, double Distance) best = actual.Select((place, i) => (i, Math.Max(Math.Abs(place.X - glyph.At.M31), Math.Abs(place.Y - glyph.At.M32)))).DefaultIfEmpty((-1, double.MaxValue)).MinBy(static item => item.Item2);
            if (glyph.IsSpace && best.Distance > Tolerance)
            {
                continue;
            }

            Assert.IsLessThanOrEqualTo(Tolerance, best.Distance, FormattableString.Invariant($"glyph {glyph.Id} of '{glyph.Text}' at ({glyph.At.M31}, {glyph.At.M32}) is {best.Distance} pt away"));
            worst = Math.Max(worst, best.Distance);
            actual.RemoveAt(best.Index);
            found++;
        }

        Assert.IsEmpty(actual, "The output has glyphs that the layout does not have.");
        Assert.IsGreaterThan(300, found);
    }

    private static ScenePage Scene()
    {
        return s_deck.Value.Slides[0].BuildScene(Rendering);
    }

    private static List<Placed> Expected()
    {
        var glyphs = new List<Placed>();
        foreach ((GlyphRun run, Matrix3x2 transform) in Runs())
        {
            Matrix3x2[] own = GlyphRunGeometry.GetGlyphTransforms(run);
            for (int i = 0; i < own.Length; i++)
            {
                uint id = run.GlyphIds[i];
                glyphs.Add(new Placed(id, own[i] * transform, run.SourceText, run.Face, run.Face.GetOutline(id).IsEmpty));
            }
        }

        return glyphs;
    }

    private static List<(GlyphRun Run, Matrix3x2 Transform)> Runs()
    {
        DisplayList list = Scene().DisplayList;
        var runs = new List<(GlyphRun, Matrix3x2)>();
        var transforms = new Stack<Matrix3x2>([Matrix3x2.Identity]);
        foreach (Command command in list.Commands)
        {
            switch (command.Opcode)
            {
                case Opcode.PushTransform:
                    transforms.Push(command.AsPushTransform(list.Payloads).Transform * transforms.Peek());
                    break;
                case Opcode.PopTransform:
                    _ = transforms.Pop();
                    break;
                case Opcode.DrawGlyphRun:
                    runs.Add(((GlyphRun)list.Resources.GlyphRuns[command.AsDrawGlyphRun(list.Payloads).GlyphRun], transforms.Peek()));
                    break;
                case Opcode.DrawList:
                    Assert.Fail("The scene of this slide has no list in the list.");
                    break;
                default:
                    break;
            }
        }

        return runs;
    }

    // What moves text: alignment, wrapping, justified lines, bullets, tabs, spacing, kerning, raised and lowered text, sizes in one line, columns, shrinking, vertical text and turned shapes.
    private static Presentation CreateDeck()
    {
        const string Text = "AVATAR Together we wrote Typography over two or more lines of this box";
        var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[^1]);
        Add(20, 20, static body => body.Paragraphs[0].Properties.Alignment = ParagraphAlignment.Left);
        Add(250, 20, static body => body.Paragraphs[0].Properties.Alignment = ParagraphAlignment.Center);
        Add(480, 20, static body => body.Paragraphs[0].Properties.Alignment = ParagraphAlignment.Right);
        Add(710, 20, static body => body.Paragraphs[0].Properties.Alignment = ParagraphAlignment.Justify);
        Add(20, 180, static body => body.Paragraphs[0].Runs.Single().Properties.Spacing = Length.FromPoints(2.35));
        Add(250, 180, static body => body.Paragraphs[0].Runs.Single().Properties.Baseline = Ratio.FromPercent(30));
        VectorShape turned = Add(480, 180, static _ => { });
        turned.Transform = turned.Transform! with { Rotation = Angle.FromDegrees(20) };
        Add(710, 180, static body => body.Properties.ColumnCount = 2);
        Add(20, 350, static body => body.Properties.VerticalType = VerticalTextKind.Vertical);
        Add(250, 350, static body => body.Properties.VerticalType = VerticalTextKind.Vertical270);
        Add(480, 350, static body => body.Paragraphs[0].Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 7));
        Add(710, 350, static body =>
        {
            body.Paragraphs[0].Properties.SetTabStops([new TabStop(Length.FromPoints(70), TabStopAlignment.Left), new TabStop(Length.FromPoints(160), TabStopAlignment.Right)]);
            body.Paragraphs[0].Runs.Single().Text = "One\tTwo\tThree";
        });
        return deck;

        VectorShape Add(double x, double y, Action<TextBody> change)
        {
            VectorShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(200), Length.FromPoints(140)), Text);
            RunProperties format = box.TextBody!.Paragraphs[0].Runs.Single().Properties;
            format.Latin = new TextFont("Noto Sans");
            format.Size = Length.FromPoints(17.5);
            format.KerningMinSize = Length.Zero;
            change(box.TextBody);
            return box;
        }
    }

    [GeneratedRegex(@"[-+]?(\d+\.?\d*|\.\d+)([eE][-+]?\d+)?", RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();

    private sealed record Placed(uint Id, Matrix3x2 At, string Text, IFontFaceRef Face, bool IsSpace);
}
