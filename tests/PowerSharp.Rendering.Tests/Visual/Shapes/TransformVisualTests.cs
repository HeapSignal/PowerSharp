// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Shapes;

/// <summary>
/// Shapes in groups that are nested, turned, mirrored and scaled more in one direction (T09.23.03). Every shape is a right triangle, whose corners show a mirror image, and has a color of
/// its own, by which its corners were found in the PDF file that PowerPoint wrote.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-SHP-005")]
public sealed class TransformVisualTests
{
    internal static readonly VisualFixture Fixture = new("transforms", "Shapes", CreateDeck, 0.98) { HasExpectedPictures = false };

    private const string Measured = "tests/PowerSharp.Rendering.Tests/Visual/Shapes/transform-corners.json";

    // TR-SHP-005.
    private const double Tolerance = 0.5;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Pages_LookAsInPowerPoint()
    {
        Fixture.AssertLooksAsInPowerPoint(TestContext);
    }

    [TestMethod]
    public void Corners_AreWherePowerPointHasThem()
    {
        using Presentation deck = Fixture.Load();
        using var json = JsonDocument.Parse(File.ReadAllBytes(RepositoryFiles.Path(Measured)));
        List<string> faults = [];
        double largest = 0;
        int count = 0;
        foreach ((VectorShape shape, int page) in Leaves(deck))
        {
            double[][] measured = [.. json.RootElement.GetProperty("shapes").GetProperty(shape.Name).EnumerateArray().Select(static corner => corner.EnumerateArray().Select(static value => value.GetDouble()).ToArray())];
            ShapeTransform transform = shape.GetLocalToSlideTransform();
            (double width, double height) = (transform.LocalSize.Width.ToPoints() * 12700, transform.LocalSize.Height.ToPoints() * 12700);
            foreach (((double x, double y), int corner) in new[] { (0.0, 0.0), (0.0, height), (width, height) }.Select(static (point, corner) => (point, corner)))
            {
                (double left, double top) = transform.TransformPoint(x, y);
                (left, top) = (left / 12700, top / 12700);
                double distance = measured.Min(point => Math.Max(Math.Abs(point[0] - left), Math.Abs(point[1] - top)));
                largest = Math.Max(largest, distance);
                count++;
                if (distance > Tolerance)
                {
                    faults.Add(string.Create(CultureInfo.InvariantCulture, $"slide {page}, {shape.Name}, corner {corner}: ({left:0.00}, {top:0.00}) is {distance:0.00} pt away"));
                }
            }
        }

        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{count} corners, the largest difference is {largest:0.000} pt."));
        Assert.IsEmpty(faults, string.Join('\n', faults));
    }

    private static IEnumerable<(VectorShape Shape, int Page)> Leaves(Presentation deck)
    {
        return deck.Slides.SelectMany(static (slide, index) => Below(slide.Shapes.Shapes).Select(shape => (shape, index + 1)));

        static IEnumerable<VectorShape> Below(IEnumerable<Shape> shapes)
        {
            return shapes.SelectMany(static shape => shape is ShapeGroup group ? Below(group.Shapes) : shape is VectorShape leaf && !leaf.Name.StartsWith(VisualFixture.Label, StringComparison.Ordinal) ? [leaf] : []);
        }
    }

    private static Presentation CreateDeck()
    {
        var deck = Presentation.Create();
        int color = 0;
        (string Name, double Turn, bool Horizontal, bool Vertical)[] states =
        [
            ("plain", 0, false, false), ("turned 30", 30, false, false), ("turned 90", 90, false, false), ("turned 200", 200, false, false),
            ("mirrored", 0, true, false), ("upside down", 0, false, true), ("both", 0, true, true), ("mirrored and turned 50", 50, true, false),
        ];

        // A group with one child that is not turned, one that is turned a little, and one that is turned more than 45 degrees, whose box a group turns on its side.
        foreach ((double scaleX, double scaleY) in new[] { (1.0, 1.0), (1.4, 0.7) })
        {
            Slide slide = AddSlide(deck);
            for (int i = 0; i < states.Length; i++)
            {
                double x = 30 + (i % 4 * 230);
                double y = 40 + (i / 4 * 250);
                AddLabel(slide, x, y - 24, 200, states[i].Name);
                VectorShape[] children = [Triangle(slide, x + 20, y + 20, 0, false), Triangle(slide, x + 80, y + 40, 20, false), Triangle(slide, x + 40, y + 96, 70, true)];
                ShapeGroup group = slide.Shapes.Group(children);
                Change(group, scaleX, scaleY, states[i].Turn, states[i].Horizontal, states[i].Vertical);
            }
        }

        // Groups in groups: every pair of an outer and an inner state.
        Slide nested = AddSlide(deck);
        int place = 0;
        foreach (int outer in new[] { 1, 4, 7 })
        {
            foreach (int inner in new[] { 1, 2, 5, 7 })
            {
                double x = 34 + (place % 4 * 230);
                double y = 40 + (place / 4 * 170);
                place++;
                AddLabel(nested, x, y - 26, 200, $"{states[inner].Name} in {states[outer].Name}");
                ShapeGroup first = nested.Shapes.Group([Triangle(nested, x + 24, y + 20, 0, false), Triangle(nested, x + 70, y + 30, 35, true)]);
                Change(first, 1.2, 0.8, states[inner].Turn, states[inner].Horizontal, states[inner].Vertical);
                ShapeGroup second = nested.Shapes.Group([first, Triangle(nested, x + 110, y + 70, 0, false)]);
                Change(second, 0.8, 0.9, states[outer].Turn, states[outer].Horizontal, states[outer].Vertical);
            }
        }

        return deck;

        VectorShape Triangle(Slide slide, double x, double y, double turn, bool mirrored)
        {
            // Colors that differ by at least 40 in one channel.
            color++;
            VectorShape shape = AddShape(slide, $"triangle {color}", PresetShape.RightTriangle, x, y, 54, 30, Rgb((byte)(20 + (color % 6 * 40)), (byte)(20 + (color / 6 % 5 * 40)), (byte)(20 + (color / 30 * 60))));
            shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(turn), FlipHorizontal = mirrored };
            return shape;
        }

        // Around the middle of the group, which stays where it is.
        static void Change(ShapeGroup group, double scaleX, double scaleY, double turn, bool horizontal, bool vertical)
        {
            DeclaredGroupTransform transform = group.Transform!;
            Point2D offset = transform.Offset!.Value;
            Size2D size = transform.Extent!.Value;
            Size2D scaled = new(size.Width * scaleX, size.Height * scaleY);
            group.Transform = transform with
            {
                Offset = new Point2D(offset.X + ((size.Width - scaled.Width) / 2), offset.Y + ((size.Height - scaled.Height) / 2)),
                Extent = scaled,
                Rotation = Angle.FromDegrees(turn),
                FlipHorizontal = horizontal,
                FlipVertical = vertical,
            };
        }
    }
}
