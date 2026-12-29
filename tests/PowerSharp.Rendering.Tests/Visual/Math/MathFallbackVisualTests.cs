// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using PowerSharp.Equations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Visual.Equations;

/// <summary>
/// The fallback pictures of equations as a reader sees them that knows no <c>a14</c> (T19.21.03, FR-MTH-212): the branch with the math is taken for a reader from before Office 2010 by requiring a namespace
/// that nobody knows, and what is left has to look like the slide with the equations.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("FR-MTH-212")]
public sealed class MathFallbackVisualTests
{
    private static readonly string[] s_equations =
    [
        "\\frac{-b\\pm\\sqrt{b^2-4ac}}{2a}", "\\sum_{i=0}^{n}x_i^2", "\\int_0^1 f(x)\\,dx", "\\begin{pmatrix}1&2\\\\3&4\\end{pmatrix}", "\\hat{a}+\\overline{b}", "\\lim_{n\\to\\infty}\\sqrt[3]{x}",
    ];

    // The SSIM of a rendering against a picture of 192 DPI that is drawn at 96 DPI: the scaling softens the edges.
    private const double Similarity = 0.95;

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void ReaderWithoutMath_ShowsTheSamePictures()
    {
        byte[] file = Save();
        using var normal = Presentation.Load(new MemoryStream(file));
        using var old = Presentation.Load(new MemoryStream(WithoutMath(file)));
        Assert.HasCount(s_equations.Length, Math(normal));
        Assert.IsEmpty(Math(old), "The old reader must not see the equations.");
        using RenderedImage empty = Draw(Empty());

        RgbaImage expected = Read(normal.Slides[0]);
        RgbaImage actual = Read(old.Slides[0]);

        if (expected.Pixels.ToArray().Distinct().Count() == 1)
        {
            Assert.Inconclusive("No font of this computer draws the equations.");
        }

        double ssim = Ssim.Compute(expected, actual);
        double nothing = Ssim.Compute(expected, TestPng.Read(empty.Encode().Span).Over(255));
        Assert.IsGreaterThanOrEqualTo(Similarity, ssim);

        // The control: a slide without the pictures is further away.
        Assert.IsLessThan(ssim, nothing);
    }

    private static RgbaImage Read(Slide slide)
    {
        using RenderedImage image = Draw(slide);
        return TestPng.Read(image.Encode().Span).Over(255);
    }

    private static RenderedImage Draw(Slide slide)
    {
        return slide.RenderToImage(new RasterOptions { Dpi = 96 });
    }

    private static Slide Empty()
    {
        var presentation = Presentation.Create();
        return presentation.Slides.Add(presentation.Layouts[^1]);
    }

    private static EquationItem[] Math(Presentation presentation)
    {
        return [.. presentation.Slides[0].Shapes.Shapes.OfType<VectorShape>().Where(static shape => shape.TextBody is not null).SelectMany(static shape => shape.TextBody!.Paragraphs).SelectMany(static paragraph => paragraph.Items).OfType<EquationItem>()];
    }

    private static byte[] Save()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        for (int i = 0; i < s_equations.Length; i++)
        {
            var bounds = new Rect2D(Length.FromPoints(40 + (i % 2 * 440)), Length.FromPoints(40 + (i / 2 * 150)), Length.FromPoints(400), Length.FromPoints(120));
            slide.Shapes.Shapes.AddTextBox(bounds, string.Empty).TextBody!.Paragraphs[0].InsertItem(0, EquationItem.FromLatex(s_equations[i]));
        }

        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Layout = RenderingLayoutServices.Default });
        return output.ToArray();
    }

    // The prefix a14 of each block means a namespace that this reader does not know.
    private static byte[] WithoutMath(byte[] file)
    {
        const string Part = "ppt/slides/slide1.xml";
        using var output = new MemoryStream();
        output.Write(file);
        using (var zip = new ZipArchive(output, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = zip.GetEntry(Part)!;
            string text;
            using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
            {
                text = reader.ReadToEnd();
            }

            Assert.HasCount(s_equations.Length + 1, text.Split("Requires=\"a14\""));
            entry.Delete();
            using var writer = new StreamWriter(zip.CreateEntry(Part).Open(), new UTF8Encoding(false));
            writer.Write(text.Replace("http://schemas.microsoft.com/office/drawing/2010/main", "urn:powersharp:test:unknown", System.StringComparison.Ordinal));
        }

        return output.ToArray();
    }
}
