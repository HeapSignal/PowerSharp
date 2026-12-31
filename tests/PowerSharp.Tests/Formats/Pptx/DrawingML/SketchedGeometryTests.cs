// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.DrawingML;

/// <summary>
/// The geometry of a shape with a sketched line in a file (T10.13.03, SR-FMT-055): the bent outline is that of the shape, the one without bends stands beside the line, and the model has the latter.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-FMT-055")]
public sealed class SketchedGeometryTests
{
    private const string SlidePart = "ppt/slides/slide1.xml";

    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly XNamespace s_ask = "http://schemas.microsoft.com/office/drawing/2018/sketchyshapes";

    // The form of PowerPoint: guides that keep the sites, and a rectangle whose sides are curves.
    private const string OfficeGeometry =
        "<a:custGeom><a:avLst/><a:gdLst><a:gd name=\"connsiteX0\" fmla=\"*/ 0 w 1270000\"/><a:gd name=\"connsiteY0\" fmla=\"*/ 0 h 635000\"/></a:gdLst><a:ahLst/>"
        + "<a:cxnLst><a:cxn ang=\"0\"><a:pos x=\"connsiteX0\" y=\"connsiteY0\"/></a:cxn></a:cxnLst><a:rect l=\"l\" t=\"t\" r=\"r\" b=\"b\"/><a:pathLst><a:path w=\"1270000\" h=\"635000\" extrusionOk=\"0\">"
        + "<a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo><a:cubicBezTo><a:pt x=\"400000\" y=\"30000\"/><a:pt x=\"800000\" y=\"-20000\"/><a:pt x=\"1270000\" y=\"0\"/></a:cubicBezTo>"
        + "<a:lnTo><a:pt x=\"1270000\" y=\"635000\"/></a:lnTo><a:lnTo><a:pt x=\"0\" y=\"635000\"/></a:lnTo><a:close/></a:path></a:pathLst></a:custGeom>";

    [TestMethod]
    [DataRow(SketchedLineStyle.Curved)]
    [DataRow(SketchedLineStyle.Freehand)]
    [DataRow(SketchedLineStyle.Scribble)]
    public void ANewSketch_StoresTheBentOutline_AndTheModelKeepsThePreset(SketchedLineStyle type)
    {
        using Presentation deck = CreateDeck(new LineSketch(type, 5u), out VectorShape shape);
        shape.Geometry = PresetGeometry.Create(PresetShape.RoundRectangle);
        byte[] file = Save(deck);

        XElement properties = ShapeProperties(file);
        Assert.IsNull(properties.Element(s_a + "prstGeom"));
        XElement[] paths = [.. properties.Element(s_a + "custGeom")!.Descendants(s_a + "path")];
        Assert.HasCount(2, paths);
        Assert.AreEqual("none", paths[0].Attribute("fill")!.Value);
        Assert.AreEqual("0", paths[1].Attribute("stroke")!.Value);
        XElement path = paths[0];
        Assert.AreEqual("1270000", path.Attribute("w")!.Value);
        Assert.AreEqual("635000", path.Attribute("h")!.Value);
        Assert.IsGreaterThanOrEqualTo(8, path.Elements(s_a + "cubicBezTo").Count());
        Assert.AreEqual("roundRect", Outline(properties).Attribute("prst")!.Value);

        using var loaded = Presentation.Load(file);
        VectorShape read = Single(loaded);
        Assert.AreEqual(shape.Geometry, read.Geometry);
        Assert.AreEqual(new LineSketch(type, 5u), read.Format.Line!.Sketch);
        AssertSame(properties, ShapeProperties(Save(loaded)));
    }

    [TestMethod]
    public void ANewSketchOfCustomGeometry_StoresBothOutlines()
    {
        using Presentation deck = CreateDeck(new LineSketch(SketchedLineStyle.Curved, 7u), out VectorShape shape);
        CustomGeometry triangle = Triangle();
        shape.Geometry = triangle;
        byte[] file = Save(deck);

        XElement properties = ShapeProperties(file);
        Assert.HasCount(6, properties.Element(s_a + "custGeom")!.Descendants(s_a + "cubicBezTo"));
        Assert.HasCount(2, Outline(properties).Descendants(s_a + "lnTo"));

        using var loaded = Presentation.Load(file);
        Assert.AreEqual(triangle, Single(loaded).Geometry);
        AssertSame(properties, ShapeProperties(Save(loaded)));
    }

    [TestMethod]
    public void AFileOfPowerPoint_IsWrittenAsItWas_AndTheModelHasThePreset()
    {
        byte[] file = OfficeFile();
        using var loaded = Presentation.Load(file);

        VectorShape shape = Single(loaded);
        Assert.AreEqual(PresetShape.Rectangle, ((PresetGeometry)shape.Geometry!).Preset);
        AssertSame(ShapeProperties(file), ShapeProperties(Save(loaded)));
    }

    [TestMethod]
    public void ACopyOfAShapeOfPowerPoint_KeepsTheBends()
    {
        byte[] file = OfficeFile();
        using var loaded = Presentation.Load(file);
        ShapeList shapes = loaded.Slides[0].Shapes.Shapes;
        _ = shapes.InsertCopy(1, shapes[0]);

        XElement copy = Slide(Save(loaded)).Descendants(s_p + "spPr").Last();
        Assert.IsTrue(XNode.DeepEquals(WithoutDeclarations(ShapeProperties(file).Element(s_a + "custGeom")!), WithoutDeclarations(copy.Element(s_a + "custGeom")!)));
    }

    [TestMethod]
    public void AnotherPreset_IsBentAnew_AndNamedBesideTheLine()
    {
        using var loaded = Presentation.Load(OfficeFile());
        Single(loaded).Geometry = PresetGeometry.Create(PresetShape.Ellipse);
        byte[] file = Save(loaded);

        XElement properties = ShapeProperties(file);
        Assert.HasCount(8, properties.Element(s_a + "custGeom")!.Descendants(s_a + "cubicBezTo"));
        Assert.AreEqual("ellipse", Outline(properties).Attribute("prst")!.Value);
        using var again = Presentation.Load(file);
        Assert.AreEqual(PresetShape.Ellipse, ((PresetGeometry)Single(again).Geometry!).Preset);
    }

    [TestMethod]
    public void AnotherSizeOrSeed_IsBentAnew()
    {
        using var loaded = Presentation.Load(OfficeFile());
        VectorShape shape = Single(loaded);
        shape.Transform = shape.Transform! with { Extent = new Size2D(Length.FromPoints(200), Length.FromPoints(50)) };
        XElement resized = ShapeProperties(Save(loaded));
        Assert.AreEqual("2540000", resized.Descendants(s_a + "path").First().Attribute("w")!.Value);
        Assert.AreEqual("rect", Outline(resized).Attribute("prst")!.Value);

        shape.Format.Line = shape.Format.Line! with { Sketch = new LineSketch(SketchedLineStyle.Curved, 99u) };
        XElement seeded = ShapeProperties(Save(loaded));
        Assert.IsFalse(XNode.DeepEquals(resized.Element(s_a + "custGeom"), seeded.Element(s_a + "custGeom")));
        Assert.AreEqual("99", seeded.Descendants(s_ask + "lineSketchStyleProps").Single().Attribute("sd")!.Value);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WithoutASketch_TheShapeHasItsPresetAgain(bool isNone)
    {
        using var loaded = Presentation.Load(OfficeFile());
        VectorShape shape = Single(loaded);
        shape.Format.Line = shape.Format.Line! with { Sketch = isNone ? new LineSketch(SketchedLineStyle.None, 1u) : null };

        XElement properties = ShapeProperties(Save(loaded));

        Assert.AreEqual("rect", properties.Element(s_a + "prstGeom")!.Attribute("prst")!.Value);
        Assert.IsNull(properties.Element(s_a + "custGeom"));
    }

    /// <summary>What PowerSharp wrote before: a preset shape with a sketch that names no geometry, of which PowerPoint draws nothing.</summary>
    [TestMethod]
    public void AFileWhoseSketchNamesNoGeometry_IsRepairedByTheNextSave()
    {
        byte[] file = Edit("<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>", string.Empty);
        using var loaded = Presentation.Load(file);

        XElement properties = ShapeProperties(Save(loaded));

        Assert.IsNotNull(properties.Element(s_a + "custGeom"));
        Assert.AreEqual("rect", Outline(properties).Attribute("prst")!.Value);
    }

    /// <summary>A preset beside a sketch that names it is a state of the file that nobody edited, so it stays.</summary>
    [TestMethod]
    public void AFileWithAPresetAndANamedGeometry_StaysAsItIs()
    {
        const string Preset = "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>";
        byte[] file = Edit(Preset, Preset);
        using var loaded = Presentation.Load(file);

        AssertSame(ShapeProperties(file), ShapeProperties(Save(loaded)));
    }

    [TestMethod]
    public void ANewSketchOfAConnector_StoresThePresetOnly()
    {
        using var deck = Presentation.Create();
        Slide slide = EmptySlide(deck);
        Connector connector = slide.Shapes.Shapes.AddLine(new Point2D(Length.FromPoints(10), Length.FromPoints(40)), new Point2D(Length.FromPoints(110), Length.FromPoints(40)));
        connector.Format.Line = new LineProperties(Length.FromPoints(1), sketch: new LineSketch(SketchedLineStyle.Curved, 3u));
        byte[] file = Save(deck);

        XElement properties = ShapeProperties(file);
        Assert.IsNull(properties.Element(s_a + "custGeom"), "PowerPoint repairs a slide with a connector of custom geometry and removes its shapes.");
        Assert.AreEqual("line", properties.Element(s_a + "prstGeom")!.Attribute("prst")!.Value);
        Assert.HasCount(1, properties.Descendants(s_ask + "lineSketchStyleProps"));
        using var loaded = Presentation.Load(file);
        Assert.AreEqual(PresetShape.Line, ((PresetGeometry)loaded.Slides[0].Shapes.Shapes.OfType<Connector>().Single().Geometry!).Preset);
        AssertSame(properties, ShapeProperties(Save(loaded)));
    }

    /// <summary>The bends grow with the shape when somebody resizes it, and so do the places of connectors and the box of the text.</summary>
    [TestMethod]
    public void TheBentGeometry_ScalesWithTheShape()
    {
        var size = new Size2D(Length.FromPoints(100), Length.FromPoints(50));
        CustomGeometry bent = SketchedGeometry.Bend(PresetGeometry.Create(PresetShape.Ellipse), size, new LineSketch(SketchedLineStyle.Freehand, 2u), 4)!;

        EvaluatedGeometry small = GeometryEvaluator.Evaluate(bent, size.Width, size.Height);
        EvaluatedGeometry large = GeometryEvaluator.Evaluate(bent, size.Width * 2, size.Height * 2);
        EvaluatedGeometry preset = GeometryEvaluator.Evaluate(PresetGeometry.Create(PresetShape.Ellipse), size.Width, size.Height);

        Assert.AreEqual(small.TextRect.Right * 2, large.TextRect.Right, 1);
        Assert.AreEqual(preset.TextRect.Right, small.TextRect.Right, 1);
        Assert.HasCount(preset.ConnectionSites.Count, small.ConnectionSites);
        for (int i = 0; i < preset.ConnectionSites.Count; i++)
        {
            Assert.AreEqual(preset.ConnectionSites[i].X, small.ConnectionSites[i].X, 1);
            Assert.AreEqual(small.ConnectionSites[i].Y * 2, large.ConnectionSites[i].Y, 1);
            Assert.AreEqual(preset.ConnectionSites[i].Direction, small.ConnectionSites[i].Direction, 1e-4);
        }
    }

    [TestMethod]
    public void NothingIsBent_WithoutASizeOrAStyle()
    {
        var box = PresetGeometry.Create(PresetShape.Rectangle);
        var size = new Size2D(Length.FromPoints(100), Length.FromPoints(50));

        Assert.IsNull(SketchedGeometry.Bend(box, default, new LineSketch(SketchedLineStyle.Curved), 1));
        Assert.IsNull(SketchedGeometry.Bend(box, size, new LineSketch(SketchedLineStyle.None), 1));
    }

    private static CustomGeometry Triangle()
    {
        static GeometryPoint At(long x, long y)
        {
            return new GeometryPoint(GeometryValue.Of(x), GeometryValue.Of(y));
        }

        return new CustomGeometry(
            [],
            [],
            [],
            [],
            new GeometryTextRect(GeometryValue.Guide("l"), GeometryValue.Guide("t"), GeometryValue.Guide("r"), GeometryValue.Guide("b")),
            [new OutlinePath(100, 100, PathFillMode.Normal, true, true, [new MoveToCommand(At(50, 0)), new LineToCommand(At(100, 100)), new LineToCommand(At(0, 100)), new CloseCommand()])]);
    }

    private static Slide EmptySlide(Presentation deck)
    {
        Slide slide = deck.Slides.Count > 0 ? deck.Slides[0] : deck.Slides.Add(deck.Layouts[0]);
        slide.Shapes.Shapes.Clear();
        return slide;
    }

    private static Presentation CreateDeck(LineSketch sketch, out VectorShape shape)
    {
        var deck = Presentation.Create();
        shape = EmptySlide(deck).Shapes.Shapes.AddGeometry(PresetShape.Rectangle, new Rect2D(default, default, Length.FromPoints(100), Length.FromPoints(50)));
        shape.Format.Line = new LineProperties(Length.FromPoints(1), sketch: sketch);
        return deck;
    }

    private static VectorShape Single(Presentation deck)
    {
        return (VectorShape)deck.Slides[0].Shapes.Shapes.Single();
    }

    // Writes the slide from the model, so that nothing is a copy of the part that was read.
    private static byte[] Save(Presentation deck)
    {
        using var stream = new MemoryStream();
        deck.Save(stream, DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = true } });
        return stream.ToArray();
    }

    private static byte[] OfficeFile()
    {
        return Edit(OfficeGeometry, "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>");
    }

    // A deck whose only shape has the given geometry, and the given one beside its sketched line.
    private static byte[] Edit(string geometry, string outline)
    {
        using Presentation deck = CreateDeck(new LineSketch(SketchedLineStyle.Curved, 1_219_033_472u), out _);
        using var stream = new MemoryStream();
        stream.Write(Save(deck));
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = zip.GetEntry(SlidePart)!;
            XDocument slide;
            using (Stream content = entry.Open())
            {
                slide = XDocument.Load(content);
            }

            slide.Descendants(s_a + "custGeom").First().ReplaceWith(Parse(geometry));
            XElement named = slide.Descendants(s_ask + "lineSketchStyleProps").Single().Element(s_a + "prstGeom")!;
            named.ReplaceWith(Parse(outline));
            entry.Delete();
            using Stream written = zip.CreateEntry(SlidePart).Open();
            slide.Save(written, System.Xml.Linq.SaveOptions.DisableFormatting);
        }

        return stream.ToArray();
    }

    private static IEnumerable<XElement> Parse(string xml)
    {
        return XElement.Parse("<w xmlns:a=\"" + s_a + "\">" + xml + "</w>").Elements();
    }

    private static XElement Slide(byte[] file)
    {
        using var zip = new ZipArchive(new MemoryStream(file));
        using Stream content = zip.GetEntry(SlidePart)!.Open();
        return XElement.Load(content);
    }

    private static XElement ShapeProperties(byte[] file)
    {
        return Slide(file).Descendants(s_p + "spPr").Single();
    }

    // The geometry that stands beside the line.
    private static XElement Outline(XElement properties)
    {
        return properties.Descendants(s_ask + "lineSketchStyleProps").Single().Elements().First();
    }

    private static void AssertSame(XElement expected, XElement actual)
    {
        Assert.AreEqual(WithoutDeclarations(expected).ToString(), WithoutDeclarations(actual).ToString());
    }

    private static XElement WithoutDeclarations(XElement element)
    {
        var copy = new XElement(element);
        copy.DescendantsAndSelf().Attributes().Where(static attribute => attribute.IsNamespaceDeclaration).Remove();
        return copy;
    }
}
