// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Formats;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Writer;

/// <summary>
/// Tests of <see cref="OdfShapeWriter"/> and <see cref="EnhancedGeometryWriter"/> (T23.17.01, FR-ODP-378, FR-ODP-379): shapes are saved as a flat document and read
/// again, once as the presets that the types name and once from the written paths alone, which is what a program that does not know the types draws.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-378")]
public sealed partial class OdfShapeWriterTests
{
    private const int Samples = 16;
    private static readonly XNamespace s_draw = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    private static readonly XNamespace s_svg = "urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0";

    [GeneratedRegex("draw:type=\"ooxml-[^\"]*\"")]
    private static partial Regex TypeOfPreset();

    private static IEnumerable<PresetShape> Presets()
    {
        return Enumerable.Range(0, PresetShapeTokens.Count).Select(static i => (PresetShape)i);
    }

    private static Rect2D Bounds(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromCentimeters(x), Length.FromCentimeters(y), Length.FromCentimeters(width), Length.FromCentimeters(height));
    }

    private static Presentation OneSlide(out Slide slide)
    {
        var presentation = Presentation.Create();
        slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        return presentation;
    }

    private static string SaveFlat(Presentation presentation, OdpSaveOptions? options = null)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Fodp, new SaveOptions { Odp = options ?? new OdpSaveOptions() });
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static Presentation Load(string flat)
    {
        return Presentation.Load(new MemoryStream(Encoding.UTF8.GetBytes(flat)));
    }

    private static XElement ShapeNamed(string flat, string name)
    {
        return XDocument.Parse(flat).Descendants().Single(element => (string?)element.Attribute(s_draw + "name") == name && element.Name.Namespace == s_draw);
    }

    private static List<List<(double X, double Y)>> Flatten(EvaluatedGeometry geometry)
    {
        var paths = new List<List<(double X, double Y)>>();
        foreach (EvaluatedPath path in geometry.Paths)
        {
            var points = new List<(double X, double Y)>();
            (double X, double Y) at = default;
            (double X, double Y) start = default;
            foreach (EvaluatedSegment segment in path.Segments)
            {
                (double X, double Y) from = at;
                switch (segment.Kind)
                {
                    case SegmentKind.MoveTo:
                        at = (segment.X1, segment.Y1);
                        start = at;
                        points.Add(at);
                        break;
                    case SegmentKind.LineTo:
                        at = (segment.X1, segment.Y1);
                        Sample(points, t => (from.X + ((segment.X1 - from.X) * t), from.Y + ((segment.Y1 - from.Y) * t)));
                        break;
                    case SegmentKind.CubicTo:
                        at = (segment.X3, segment.Y3);
                        Sample(points, t => (Cubic(from.X, segment.X1, segment.X2, segment.X3, t), Cubic(from.Y, segment.Y1, segment.Y2, segment.Y3, t)));
                        break;
                    case SegmentKind.Close:
                        Sample(points, t => (from.X + ((start.X - from.X) * t), from.Y + ((start.Y - from.Y) * t)));
                        at = start;
                        break;
                    default:
                        at = (segment.X2, segment.Y2);
                        Sample(points, t => (Quadratic(from.X, segment.X1, segment.X2, t), Quadratic(from.Y, segment.Y1, segment.Y2, t)));
                        break;
                }
            }

            paths.Add(points);
        }

        return paths;
    }

    private static void Sample(List<(double X, double Y)> points, Func<double, (double X, double Y)> at)
    {
        for (int i = 1; i <= Samples; i++)
        {
            points.Add(at((double)i / Samples));
        }
    }

    private static double Quadratic(double a, double b, double c, double t)
    {
        double u = 1 - t;
        return (u * u * a) + (2 * u * t * b) + (t * t * c);
    }

    private static double Cubic(double a, double b, double c, double d, double t)
    {
        double u = 1 - t;
        return (u * u * u * a) + (3 * u * u * t * b) + (3 * u * t * t * c) + (t * t * t * d);
    }

    // The largest distance of a point of the first outline from the lines of the second.
    private static double Distance(List<(double X, double Y)> from, List<(double X, double Y)> to)
    {
        double largest = 0;
        foreach ((double x, double y) in from)
        {
            double nearest = double.MaxValue;
            for (int i = 0; i < to.Count; i++)
            {
                (double ax, double ay) = to[Math.Max(i - 1, 0)];
                (double bx, double by) = to[i];
                double dx = bx - ax;
                double dy = by - ay;
                double length = (dx * dx) + (dy * dy);
                double t = length == 0 ? 0 : Math.Clamp((((x - ax) * dx) + ((y - ay) * dy)) / length, 0, 1);
                double ex = x - ax - (t * dx);
                double ey = y - ay - (t * dy);
                nearest = Math.Min(nearest, (ex * ex) + (ey * ey));
            }

            largest = Math.Max(largest, nearest);
        }

        return Math.Sqrt(largest);
    }

    private static string? Compare(ShapeGeometry expected, ShapeGeometry actual, Length width, Length height)
    {
        List<List<(double X, double Y)>> before = Flatten(GeometryEvaluator.Evaluate(expected, width, height));
        List<List<(double X, double Y)>> after = Flatten(GeometryEvaluator.Evaluate(actual, width, height));
        if (before.Count != after.Count)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{before.Count} paths became {after.Count}");
        }

        double tolerance = 0.005 * Math.Max(width.Emu, height.Emu);
        for (int i = 0; i < before.Count; i++)
        {
            double distance = Math.Max(Distance(before[i], after[i]), Distance(after[i], before[i]));
            if (distance > tolerance)
            {
                return string.Create(CultureInfo.InvariantCulture, $"path {i} is {distance / Math.Max(width.Emu, height.Emu):P2} away");
            }
        }

        return null;
    }

    /// <summary>The mark of a decorative shape is a property of its style: <c>draw:decorative</c> of ODF 1.4, and the extension that LibreOffice writes (T35.13.03).</summary>
    [TestMethod]
    [Requirement("NFR-NFR-213")]
    [DataRow(OdfVersion.Odf13, OdfExtensions.LibreOffice, true)]
    [DataRow(OdfVersion.Odf14, OdfExtensions.None, true)]
    [DataRow(OdfVersion.Odf14, OdfExtensions.LibreOffice, true)]
    [DataRow(OdfVersion.Odf13, OdfExtensions.None, false)]
    public void DecorativeShapes_ComeBack(OdfVersion version, OdfExtensions extensions, bool isKept)
    {
        using Presentation presentation = OneSlide(out Slide slide);
        ShapeList shapes = slide.Shapes.Shapes;
        shapes.AddGeometry(PresetShape.Ellipse, Bounds(1, 1, 2, 2)).Name = "Plain";
        VectorShape first = shapes.AddGeometry(PresetShape.Ellipse, Bounds(4, 1, 2, 2));
        VectorShape second = shapes.AddGeometry(PresetShape.Ellipse, Bounds(7, 1, 2, 2));
        ShapeGroup group = slide.Shapes.Group([first, second]);
        group.Name = "Group";
        group.IsDecorative = true;
        PowerSharp.Tables.Table table = shapes.AddTable(1, 1, Bounds(1, 5, 4, 1));
        table.Name = "Table";
        table.IsDecorative = true;
        VectorShape shape = shapes.AddGeometry(PresetShape.Rectangle, Bounds(1, 7, 2, 2));
        shape.Name = "Shape";
        shape.IsDecorative = true;
        var collector = new ConversionReportCollector();

        using Presentation again = Load(SaveFlat(presentation, new OdpSaveOptions { Version = version, Extensions = extensions, ReportCollector = collector }));

        string[] marked = [.. again.Slides[0].Shapes.Descendants().Where(static item => item.IsDecorative).Select(static item => item.Name!)];
        CollectionAssert.AreEqual(isKept ? ["Group", "Table", "Shape"] : Array.Empty<string>(), marked);
        Assert.AreEqual(!isKept, collector.Report!.Losses.Any(static loss => loss.Feature == "shape.decorative"));
    }

    /// <summary>What the element of a placeholder or a group cannot say is in the report.</summary>
    [TestMethod]
    [Requirement("FR-ODP-415")]
    public void WhatAPlaceholderOrGroupCannotSay_IsReported()
    {
        using Presentation presentation = OneSlide(out Slide slide);
        ShapeList shapes = slide.Shapes.Shapes;
        ShapeGroup group = slide.Shapes.Group([shapes.AddGeometry(PresetShape.Ellipse, Bounds(4, 1, 2, 2)), shapes.AddGeometry(PresetShape.Ellipse, Bounds(7, 1, 2, 2))]);
        VectorShape title = shapes.AddGeometry(PresetShape.Rectangle, Bounds(1, 5, 4, 1));
        title.Name = "Title";
        title.Placeholder = new Placeholder(PlaceholderRole.Title);

        Assert.IsEmpty(Lost());

        group.DeclaredGroupTransform = group.DeclaredGroupTransform! with { ChildOffset = default(Point2D) };
        title.Name = string.Empty;
        title.IsTextBox = true;
        title.Geometry = new PresetGeometry(PresetShape.Ellipse, []);

        // The markers bring the name and the text box back.
        Assert.AreEqual("group.frame placeholder.geometry", string.Join(' ', Lost()));
        Assert.AreEqual("group.frame placeholder.geometry placeholder.name placeholder.textBox", string.Join(' ', Lost(OdfExtensions.LibreOffice)));

        string[] Lost(OdfExtensions extensions = OdfExtensions.LibreOffice | OdfExtensions.PowerSharpRoundTrip)
        {
            var collector = new ConversionReportCollector();
            _ = SaveFlat(presentation, new OdpSaveOptions { ReportCollector = collector, Extensions = extensions });
            return [.. collector.Report!.Losses.Select(static loss => loss.Feature).Where(static feature => feature.StartsWith("group.", StringComparison.Ordinal) || feature.StartsWith("placeholder.", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
        }
    }

    // The turn itself has no place in the file, so the shapes have to be where the group showed them.
    [TestMethod]
    [Requirement("FR-ODP-415")]
    [DataRow(0, false, false, "")]
    [DataRow(90, false, false, "group.rotation")]
    [DataRow(0, true, false, "group.rotation")]
    [DataRow(0, false, true, "group.rotation")]
    [DataRow(30, true, false, "group.rotation")]
    public void TurnOfAGroup_IsReported_AndItsShapesStayWhereTheyAre(int degrees, bool horizontal, bool vertical, string expected)
    {
        using Presentation presentation = OneSlide(out Slide slide);
        ShapeList shapes = slide.Shapes.Shapes;
        ShapeGroup group = slide.Shapes.Group([shapes.AddGeometry(PresetShape.RightArrow, Bounds(4, 2, 3, 1)), shapes.AddGeometry(PresetShape.RightTriangle, Bounds(9, 4, 2, 3))]);
        group.DeclaredGroupTransform = group.DeclaredGroupTransform! with { Rotation = Angle.FromDegrees(degrees), FlipHorizontal = horizontal, FlipVertical = vertical };
        var collector = new ConversionReportCollector();

        using Presentation read = Load(SaveFlat(presentation, new OdpSaveOptions { ReportCollector = collector }));

        Assert.AreEqual(expected, string.Join(' ', collector.Report!.Losses.Select(static loss => loss.Feature).Where(static feature => feature.StartsWith("group.", StringComparison.Ordinal))));
        var after = (ShapeGroup)read.Slides[0].Shapes.Shapes.Single(static shape => shape is ShapeGroup);
        for (int i = 0; i < 2; i++)
        {
            ShapeTransform was = group.Shapes[i].GetLocalToSlideTransform();
            ShapeTransform now = after.Shapes[i].GetLocalToSlideTransform();
            foreach ((int x, int y) in new[] { (0, 0), (1, 0), (0, 1) })
            {
                (double X, double Y) from = was.TransformPoint(x * was.LocalWidth, y * was.LocalHeight);
                (double X, double Y) to = now.TransformPoint(x * now.LocalWidth, y * now.LocalHeight);
                Assert.AreEqual(from.X, to.X, 720, FormattableString.Invariant($"shape {i}, corner {x} {y}"));
                Assert.AreEqual(from.Y, to.Y, 720, FormattableString.Invariant($"shape {i}, corner {x} {y}"));
            }
        }
    }

    // PowerPoint drops a shape without a word when a formula has logwidth or logheight, and LibreOffice takes width as 0 when the view box is empty.
    [TestMethod]
    [DataRow(12.0, 5.0, "0 0 12000 5000")]
    [DataRow(12.0, 0.0, "0 0 12000 1")]
    public void Write_EveryPreset_HasAViewBoxOfItsSizeAndNoLogicalSize(double width, double height, string viewBox)
    {
        using Presentation presentation = OneSlide(out Slide slide);
        foreach (PresetShape preset in Presets())
        {
            _ = slide.Shapes.Shapes.AddGeometry(preset, Bounds(2, 3, width, height));
        }

        string flat = SaveFlat(presentation);

        Assert.DoesNotContain("logwidth", flat);
        Assert.DoesNotContain("logheight", flat);
        string[] boxes = [.. XDocument.Parse(flat).Descendants(s_draw + "page").Descendants(s_draw + "enhanced-geometry").Select(static element => (string)element.Attribute(s_svg + "viewBox")!)];
        Assert.IsGreaterThan(100, boxes.Length);
        Assert.AreEqual(viewBox, string.Join("; ", boxes.Distinct()));
    }

    [TestMethod]
    public void Write_EveryPreset_ComesBackFromItsTypeAndFromItsPaths()
    {
        using Presentation presentation = OneSlide(out Slide slide);
        var expected = new Dictionary<string, (PresetShape Preset, ShapeGeometry Geometry)>(StringComparer.Ordinal);
        foreach (PresetShape preset in Presets())
        {
            VectorShape shape = slide.Shapes.Shapes.AddGeometry(preset, Bounds(2, 3, 6, 4));
            shape.Name = "S" + PresetShapeTokens.ToToken(preset);
            expected.Add(shape.Name, (preset, shape.GetEffectiveGeometry().Value));
        }

        Assert.HasCount(187, expected);
        string flat = SaveFlat(presentation);
        using Presentation typed = Load(flat);
        using Presentation drawn = Load(TypeOfPreset().Replace(flat, "draw:type=\"non-primitive\""));

        var problems = new List<string>();
        foreach (Presentation loaded in new[] { typed, drawn })
        {
            ILookup<string, Shape> shapes = loaded.Slides[0].Shapes.Descendants().Where(static shape => shape.Name is { Length: > 1 }).ToLookup(static shape => shape.Name!, StringComparer.Ordinal);
            foreach ((string name, (PresetShape preset, ShapeGeometry geometry)) in expected)
            {
                Shape? shape = shapes[name].FirstOrDefault();
                ShapeGeometry? read = shape switch
                {
                    VectorShape auto => auto.GetEffectiveGeometry().Value,
                    Connector connector => connector.GetEffectiveGeometry().Value,
                    _ => null,
                };
                string? problem = read is null ? "was lost" : Compare(geometry, read, Length.FromCentimeters(6), Length.FromCentimeters(4));
                if (problem is null && ReferenceEquals(loaded, typed) && read is not PresetGeometry)
                {
                    problem = "is no preset " + preset;
                }

                if (problem is not null)
                {
                    problems.Add((ReferenceEquals(loaded, typed) ? "typed " : "drawn ") + name + " " + problem);
                }
            }
        }

        Assert.IsEmpty(problems, problems.Count + ": " + string.Join("; ", problems));
    }

    [TestMethod]
    [DataRow(0.0, false, false)]
    [DataRow(30.0, false, false)]
    [DataRow(30.0, true, false)]
    [DataRow(200.0, false, true)]
    [DataRow(90.0, true, true)]
    [Requirement("FR-ODP-379")]
    public void Write_RotationAndFlip_ComeBack(double degrees, bool flipHorizontal, bool flipVertical)
    {
        using Presentation presentation = OneSlide(out Slide slide);
        VectorShape shape = slide.Shapes.Shapes.AddGeometry(PresetShape.RightArrow, Bounds(5, 6, 8, 3));
        shape.Name = "Arrow";
        shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(degrees), FlipHorizontal = flipHorizontal, FlipVertical = flipVertical };

        using Presentation loaded = Load(SaveFlat(presentation));

        ShapePlacement frame = loaded.Slides[0].Shapes.Shapes.Single(static shape => shape.Name == "Arrow").GetEffectiveFrame().Value;
        ShapePlacement expected = shape.GetEffectiveFrame().Value;
        Assert.AreEqual(expected.X.ToCentimeters(), frame.X.ToCentimeters(), 0.01);
        Assert.AreEqual(expected.Y.ToCentimeters(), frame.Y.ToCentimeters(), 0.01);
        Assert.AreEqual(expected.Width.ToCentimeters(), frame.Width.ToCentimeters(), 0.01);
        Assert.AreEqual(expected.Height.ToCentimeters(), frame.Height.ToCentimeters(), 0.01);
        Assert.AreEqual(degrees, frame.Rotation.Degrees, 0.05);
        Assert.AreEqual(flipHorizontal, frame.FlipHorizontal);
        Assert.AreEqual(flipVertical, frame.FlipVertical);
    }

    [TestMethod]
    [Requirement("FR-ODP-379")]
    public void Write_Rotation_IsCounterclockwiseRadians()
    {
        using Presentation presentation = OneSlide(out Slide slide);
        VectorShape shape = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Bounds(5, 6, 8, 3));
        shape.Name = "Turned";
        shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(90) };

        string transform = (string)ShapeNamed(SaveFlat(presentation), "Turned").Attribute(s_draw + "transform")!;

        StringAssert.StartsWith(transform, "rotate (-1.57", StringComparison.Ordinal);
        Assert.Contains("translate (", transform);
    }

    [TestMethod]
    public void Write_Group_KeepsItsShapesAndTheirPlaces()
    {
        using Presentation presentation = OneSlide(out Slide slide);
        VectorShape first = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Bounds(2, 2, 3, 2));
        first.Name = "A";
        VectorShape second = slide.Shapes.Shapes.AddGeometry(PresetShape.Ellipse, Bounds(8, 6, 2, 2));
        second.Name = "B";
        ShapeGroup group = slide.Shapes.Group([first, second]);
        group.Name = "Pair";

        using Presentation loaded = Load(SaveFlat(presentation));

        ShapeGroup read = loaded.Slides[0].Shapes.Shapes.OfType<ShapeGroup>().Single(static shape => shape.Name == "Pair");
        Assert.HasCount(2, read.Shapes);
        ShapePlacement frame = read.GetEffectiveFrame().Value;
        Assert.AreEqual(2.0, frame.X.ToCentimeters(), 0.01);
        Assert.AreEqual(8.0, frame.Width.ToCentimeters(), 0.01);
        Assert.AreEqual(6.0, frame.Height.ToCentimeters(), 0.01);
    }

    [TestMethod]
    public void Write_Connector_KeepsItsEnds()
    {
        using Presentation presentation = OneSlide(out Slide slide);
        VectorShape from = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Bounds(2, 2, 3, 2));
        from.Name = "From";
        VectorShape to = slide.Shapes.Shapes.AddGeometry(PresetShape.Ellipse, Bounds(10, 8, 4, 3));
        to.Name = "To";
        Connector connector = slide.Shapes.Shapes.AddConnector(ConnectorRouting.Straight, ConnectorEndpoint.To(from, 3), ConnectorEndpoint.To(to, 1));
        connector.Name = "Link";

        using Presentation loaded = Load(SaveFlat(presentation));

        Connector read = loaded.Slides[0].Shapes.Shapes.OfType<Connector>().Single();
        Assert.AreEqual("From", loaded.Slides[0].Shapes.FindById(read.Start!.Value.ShapeId)!.Name);
        Assert.AreEqual("To", loaded.Slides[0].Shapes.FindById(read.End!.Value.ShapeId)!.Name);
        Assert.AreEqual(3, read.Start.Value.SiteIndex);
        Assert.AreEqual(1, read.End.Value.SiteIndex);
    }

    [TestMethod]
    public void Write_Description_ComesBack()
    {
        using Presentation presentation = OneSlide(out Slide slide);
        VectorShape shape = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Bounds(2, 2, 3, 2));
        shape.Name = "Box";
        shape.AltText = "A box <&> more";

        using Presentation loaded = Load(SaveFlat(presentation));

        Assert.AreEqual("A box <&> more", loaded.Slides[0].Shapes.Shapes.Single(static read => read.Name == "Box").AltText);
    }

    [TestMethod]
    [Requirement("FR-ODP-400")]
    public void Write_HiddenShape_IsOnAHiddenLayer()
    {
        using Presentation presentation = OneSlide(out Slide slide);
        VectorShape shape = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Bounds(2, 2, 3, 2));
        shape.Name = "Box";
        shape.IsHidden = true;

        string flat = SaveFlat(presentation);
        using Presentation loaded = Load(flat);

        Assert.AreEqual("hidden", (string?)ShapeNamed(flat, "Box").Attribute(s_draw + "layer"));
        Assert.IsTrue(loaded.Slides[0].Shapes.Shapes.Single(static read => read.Name == "Box").IsHidden);
    }

    [TestMethod]
    public void Write_Placeholder_RefersToTheStyleOfTheMaster()
    {
        using Presentation presentation = OneSlide(out Slide slide);
        Shape title = slide.Shapes.Shapes.First(static shape => shape.Placeholder is { Type: PlaceholderRole.CenteredTitle or PlaceholderRole.Title });
        ((VectorShape)title).TextBody!.SetText("Welcome");

        using Presentation loaded = Load(SaveFlat(presentation));

        Shape read = loaded.Slides[0].Shapes.Shapes.Single(static shape => shape.Placeholder is { Type: PlaceholderRole.CenteredTitle or PlaceholderRole.Title });
        Assert.AreEqual("Welcome", ((VectorShape)read).TextBody!.GetPlainText());
        ShapePlacement expected = title.GetEffectiveFrame().Value;
        Assert.AreEqual(expected.X.ToCentimeters(), read.GetEffectiveFrame().Value.X.ToCentimeters(), 0.01);
        Assert.AreEqual(expected.Width.ToCentimeters(), read.GetEffectiveFrame().Value.Width.ToCentimeters(), 0.01);
    }

    [TestMethod]
    public void Write_PlainShape_LosesNothing()
    {
        using Presentation presentation = OneSlide(out Slide slide);
        VectorShape shape = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Bounds(2, 2, 3, 2));
        shape.Name = "Box";
        var collector = new ConversionReportCollector();

        XElement written = ShapeNamed(SaveFlat(presentation, new OdpSaveOptions { ReportCollector = collector }), "Box");

        Assert.AreEqual("3cm", (string?)written.Attribute(s_svg + "width"));
        Assert.AreEqual("custom-shape", written.Name.LocalName);
        Assert.IsFalse(collector.Report!.Losses.Any(static loss => loss.Severity > LossSeverity.Info), collector.Report.ToJson());
    }
}
