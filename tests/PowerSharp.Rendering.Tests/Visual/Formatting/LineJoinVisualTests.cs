// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Formatting;

/// <summary>
/// The corners of thick lines against a committed picture (FR-FMT-095). The tips of the first two triangles are 1/sin(7 degrees) = 8.2 and 1/sin(8 degrees) = 7.2 line widths long, so that
/// another default than the miter limit of 8 cuts the second or draws the first, and the nightly job <c>visual</c> fails without a file of the corpus (T02.10.01).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("FR-FMT-095")]
[Requirement("FR-PLT-056")]
public sealed class LineJoinVisualTests
{
    private const double Height = 150;

    [TestMethod]
    public void Corners_LookAsExpected()
    {
        using var deck = Presentation.Create();
        Slide slide = AddSlide(deck);
        LineJoin[] joins = [new MiterJoin(), new MiterJoin(Ratio.FromFraction(2)), new RoundJoin(), new BevelJoin()];
        double[] tips = [14, 16, 40, 90];
        for (int row = 0; row < 2; row++)
        {
            for (int column = 0; column < tips.Length; column++)
            {
                // Above: the default limit at every tip. Below: every join at the same tip.
                double tip = row == 0 ? tips[column] : 40;
                double width = 2 * Height * Math.Tan(double.DegreesToRadians(tip / 2));
                VectorShape shape = AddShape(slide, $"tip of {tip} degrees, {row}, {column}", PresetShape.Triangle, 100 + (column * 200) - (width / 2) + (column == 3 ? 80 : 0), 80 + (row * 230), width, Height);
                shape.Format.Line = new LineProperties(Length.FromPoints(12), fill: Fill.Solid(Blue), join: row == 0 ? joins[0] : joins[column]);
            }
        }

        RgbaImage page = new ManagedRasterVisualRenderer(_ => deck, new RenderOptions { Fonts = TestFonts.Options }).Render(new VisualPage("powersharp-generated/line-joins", "slide", 1), VisualSettings.Default);

        ExpectedPictures.AssertMatches("Formatting", "line-joins", page);
    }
}
