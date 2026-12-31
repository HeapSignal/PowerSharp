// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>
/// T19.13.03: inline and display placement. The font is that of <see cref="MathRunLayoutTests"/>: glyph g is <c>300 + 20 g</c> units wide, its ink reaches
/// <c>400 + 30 g</c> units up and <c>10 g</c> units down; the math font has 1000 units per em and the text font 2000. Italic a is glyph 4, italic b glyph 8,
/// and the plus sign is glyph 7 of the text font.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MathPlacementTests
{
    private const float Tolerance = 0.001f;

    [TestMethod]
    [Requirement("FR-MTH-188")]
    [Requirement("RR-MTH-007")]
    public void InlineMath_HasTheMetricsOfItsBoxOnTheBaseline()
    {
        var item = EquationItem.FromContent(Zone("a"));

        MathLayoutBox box = Provider().Layout(item, 10, 500);

        Assert.AreEqual(3.8f, box.Width, Tolerance);
        Assert.AreEqual(5.2f, box.Ascent, Tolerance);
        Assert.AreEqual(0.4f, box.Descent, Tolerance);
    }

    // Measured in PowerPoint for macOS 16: what is around an equation decides its form.
    [TestMethod]
    [Requirement("FR-MTH-189")]
    [DataRow("", false, false, nameof(MathZoneForm.Alone))]
    [DataRow("", true, false, nameof(MathZoneForm.Display))]
    [DataRow(" ", false, false, nameof(MathZoneForm.Inline))]
    [DataRow("a", false, false, nameof(MathZoneForm.Inline))]
    [DataRow("", false, true, nameof(MathZoneForm.Inline))]
    [DataRow("", true, true, nameof(MathZoneForm.Inline))]
    public void Form_ComesFromTheParagraph(string text, bool isDisplay, bool hasBullet, string expected)
    {
        MathZoneForm form = Enum.Parse<MathZoneForm>(expected);
        using var presentation = Presentation.Create();
        TextBody body = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddTextBox(new Rect2D(Length.Zero, Length.Zero, Length.FromInches(4), Length.FromInches(1)), text).TextBody!;
        Paragraph paragraph = body.Paragraphs[0];
        EquationItem item = isDisplay ? EquationItem.FromLatex(@"\frac{a}{b}", true) : EquationItem.FromLatex(@"\frac{a}{b}");
        paragraph.InsertItem(paragraph.Items.Count, item);
        paragraph.Properties.Alignment = ParagraphAlignment.Right;
        paragraph.Properties.Bullet = hasBullet ? new Bullet.Character("-") : new Bullet.None();

        Assert.AreEqual(form, MathZoneForms.Of(item));
        MathLayoutBox box = Provider().Layout(item, 10, 500);
        Assert.AreEqual(form == MathZoneForm.Display, box.Width == 500);
        Assert.AreEqual(form == MathZoneForm.Inline, box.Ascent + box.Descent < Provider().Layout(EquationItem.FromLatex(@"\frac{a}{b}", true), 10, 500).Height);
        TextLayoutInput input = new TextLayoutInputBuilder(measurer: Provider()).Build(body, new SizeF(200, 100));
        Assert.AreEqual(form == MathZoneForm.Alone ? LayoutAlignment.Center : LayoutAlignment.Right, input.Paragraphs[0].Style.Alignment);
    }

    [TestMethod]
    [Requirement("FR-MTH-188")]
    public void Atoms_AreSpacedByTheirClasses()
    {
        var item = EquationItem.FromContent(Zone("a+b"));

        MathLayoutBox box = Provider().Layout(item, 10, 0);

        // a 3.8, medium space 4 mu = 10 * 4 / 18, plus 2.2, medium space, b 4.6.
        Assert.AreEqual(3.8f + 2.2f + 4.6f + (2 * 40f / 18), box.Width, Tolerance);
        Assert.AreEqual(6.4f, box.Ascent, Tolerance);
    }

    [TestMethod]
    [Requirement("FR-MTH-189")]
    [Requirement("RR-MTH-008")]
    [DataRow(EquationJustification.Left, 0f, 0f)]
    [DataRow(EquationJustification.Right, 96.2f, 95.4f)]
    [DataRow(EquationJustification.Center, 48.1f, 47.7f)]
    [DataRow(EquationJustification.CenterGroup, 47.7f, 47.7f)]
    public void DisplayMath_FillsTheWidthAndPlacesEachZone(EquationJustification justification, float first, float second)
    {
        var paragraph = new EquationParagraph { Justification = justification };
        paragraph.Zones[0].Add(new EquationRun("a"));   // A new math paragraph has one empty zone.
        paragraph.AddZone(Zone("b"));

        MathLayoutBox box = Provider().Layout(EquationItem.FromContent(paragraph), 10, 100);

        Assert.AreEqual(100f, box.Width, Tolerance);
        Assert.AreEqual(first, box.Children[0].X, Tolerance);
        Assert.AreEqual(second, box.Children[1].X, Tolerance);

        // The second baseline is the descent of a (0.4) and the ascent of b (6.4) below the first.
        Assert.AreEqual(6.8f, box.Children[1].Y, Tolerance);
        Assert.AreEqual(5.2f, box.Ascent, Tolerance);
        Assert.AreEqual(7.6f, box.Descent, Tolerance);
    }

    [TestMethod]
    [Requirement("FR-MTH-189")]
    public void DisplayMathWiderThanTheParagraph_StartsAtTheLeft()
    {
        MathLayoutBox box = DisplayMathLayout.Layout([new MathLayoutBox(50, 5, 1)], EquationJustification.CenterGroup, 20);

        Assert.AreEqual(50f, box.Width, Tolerance);
        Assert.AreEqual(0f, box.Children[0].X, Tolerance);
    }

    [TestMethod]
    [Requirement("FR-MTH-188")]
    public void ATextBody_HasTheEquationInItsLineWithTheMeasuredSize()
    {
        var presentation = new Presentation();
        var master = new SlideMaster(presentation);
        presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachLast(master);
        var layout = new SlideLayout(presentation);
        presentation.PageIds.AssignNewId(layout);
        master.Layouts.AttachLast(layout);
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        slide.Layout = layout;
        var shape = new VectorShape();
        slide.Shapes.Shapes.Add(shape);
        TextBody body = shape.EnsureTextBody();
        _ = body.Paragraphs.Count == 0 ? body.InsertParagraph(0) : body.Paragraphs[0];
        EquationZone zone = Zone("a");
        body.Paragraphs[0].InsertMath(0, EquationItem.FromContent(zone));
        var builder = new TextLayoutInputBuilder(measurer: Provider());

        TextLayoutInput input = builder.Build(body, new SizeF(200, 100));

        var placed = (LayoutInline.Object)input.Paragraphs[0].Inlines[0];
        float size = (float)body.Paragraphs[0].GetEffective().DefaultRun.Size.ToPoints();
        Assert.AreEqual(0.38f * size, placed.Metrics.WidthPt, Tolerance);

        // The equation is 0.52 em high and 0.04 deep, but like a line of text it is at least as high as the math font: 0.8 and 0.2 em.
        Assert.AreEqual(0.8f * size, placed.Metrics.AscentPt, Tolerance);
        Assert.AreEqual(0.2f * size, placed.Metrics.DescentPt, Tolerance);

        // An equation with a size of its own has a line of that size (T19.21.01: PowerPoint 16.118 for macOS, 24 pt letters in a paragraph of 18 pt).
        ((EquationRun)zone.Nodes[0]).DrawingProperties!.Size = Length.FromPoints(30);
        placed = (LayoutInline.Object)builder.Build(body, new SizeF(200, 100)).Paragraphs[0].Inlines[0];
        Assert.AreEqual(24f, placed.Metrics.AscentPt, Tolerance);
        Assert.AreEqual(6f, placed.Metrics.DescentPt, Tolerance);
    }

    /// <summary>A character that neither the math font nor the font of the run has comes from the font that any text would fall back to.</summary>
    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void AMissingCharacter_ComesFromTheFallbackFont()
    {
        FontFace math = MathRunLayoutTests.TestFont.Load(1000, MathTestFont.Table(), new Dictionary<int, ushort> { [0x1D44E] = 4 });
        FontFace other = MathRunLayoutTests.TestFont.Load(1000, null, new Dictionary<int, ushort> { [0x4E2D] = 9 });
        var provider = new MathInlineObjectProvider(new FallbackProvider(math, other));

        MathLayoutBox box = provider.Layout(EquationItem.FromContent(Zone("a\u4E2D")), 10, 0);

        Assert.AreEqual(3.8f + 4.8f, box.Width, Tolerance);
    }

    /// <summary>Without a math font and without the font of the run, the letters are still drawn.</summary>
    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void WithoutAnyFontOfTheRun_TheLettersComeFromTheFallbackFont()
    {
        FontFace other = MathRunLayoutTests.TestFont.Load(1000, null, new Dictionary<int, ushort> { ['x'] = 9 });
        var provider = new MathInlineObjectProvider(new FallbackProvider(null, other));

        Assert.AreEqual(4.8f, provider.Layout(EquationItem.FromContent(Zone("x")), 10, 0).Width, Tolerance);
    }

    private sealed class FallbackProvider(FontFace? face, FontFace fallback) : IFontProvider
    {
        public long Version => 1;

        public FontResolution Resolve(in FontRequest request)
        {
            return new FontResolution(face, request);
        }

        public FontFace? FindFallback(in FallbackRequest request)
        {
            return fallback;
        }

        public IReadOnlyList<FontFamilyInfo> GetFamilies()
        {
            return [];
        }
    }

    private static EquationZone Zone(string text)
    {
        var zone = new EquationZone();
        zone.Add(new EquationRun(text));
        return zone;
    }

    private static MathInlineObjectProvider Provider()
    {
        FontFace math = MathRunLayoutTests.TestFont.Load(1000, MathTestFont.Table(), new Dictionary<int, ushort> { [0x1D44E] = 4, [0x1D44F] = 8 });
        FontFace text = MathRunLayoutTests.TestFont.Load(2000, null, new Dictionary<int, ushort> { ['+'] = 7 });
        var selection = new MathFontSelection(MathFontSource.RunFont, MathFontData.Create(math), text);
        return new MathInlineObjectProvider(_ => selection);
    }
}
