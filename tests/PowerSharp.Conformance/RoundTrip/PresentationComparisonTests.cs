// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.RoundTrip;

/// <summary>What the comparison of two presentations takes for the same place of a shape (T23.19.03, FR-ODP-412).</summary>
[TestClass]
[Requirement("FR-ODP-412")]
public sealed class PresentationComparisonTests
{
    private const long Tolerance = 720;

    /// <summary>A group of 200 by 100 points at (100, 50): the shapes in it have frames in a child space of any size.</summary>
    [TestMethod]
    [DataRow(1, 0, 0, null)]
    [DataRow(4, 0, 0, null)]
    [DataRow(4, 9000, 0, null)]
    [DataRow(4, 0, 9000, "frame")]
    public void Compare_ShapeInAGroup_IsSoughtOnTheSlide(int scale, long childOffset, long moved, string? expected)
    {
        using Presentation before = Grouped(1, 0, 0);
        using Presentation after = Grouped(scale, childOffset, moved);

        Assert.AreEqual(expected, Differences(before, after));
    }

    [TestMethod]
    public void Compare_OtherChildSpaceWithTheSameFrames_IsADifference()
    {
        using Presentation before = Grouped(1, 0, 0);
        using Presentation after = Grouped(1, 0, 0);
        var group = (ShapeGroup)after.Slides[0].Shapes.Shapes[0];
        group.Transform = group.Transform! with { ChildExtent = new Size2D(Length.FromPoints(400), Length.FromPoints(200)) };

        Assert.AreEqual("frame", Differences(before, after));
    }

    [TestMethod]
    [DataRow(180, true, false, 0, false, true, null)]
    [DataRow(180, false, true, 0, true, false, null)]
    [DataRow(180, true, true, 0, false, false, null)]
    [DataRow(180, true, false, 0, true, false, "rotation")]
    [DataRow(0, true, false, 0, false, false, "rotation")]
    [DataRow(90, true, false, 0, false, true, "rotation")]
    [DataRow(30, false, false, 31, false, false, "rotation")]
    public void Compare_HalfTurnWithAFlip_IsTheOtherFlip(int turn, bool horizontal, bool vertical, int otherTurn, bool otherHorizontal, bool otherVertical, string? expected)
    {
        using Presentation before = Turned(turn, horizontal, vertical);
        using Presentation after = Turned(otherTurn, otherHorizontal, otherVertical);

        Assert.AreEqual(expected, Differences(before, after));
    }

    /// <summary>A format may leave out a master that no slide has. The loss explains it in the suites; here nothing may be lost.</summary>
    [TestMethod]
    [DataRow(0, "masters", DisplayName = "The unused master")]
    [DataRow(1, "masters, name", DisplayName = "The used master")]
    public void Compare_MasterThatIsMissing_IsTheUnusedOne(int removed, string expected)
    {
        using Presentation before = TwoMasters();
        using Presentation after = TwoMasters();
        if (removed == 1)
        {
            after.Slides[0].Layout = after.Masters[0].Layouts[0];
        }

        after.Masters.RemoveAt(removed);

        Assert.AreEqual(expected, Differences(before, after));
    }

    [TestMethod]
    [DataRow("slidenum", "slidenum", "3", null)]
    [DataRow("datetime1", "datetime1", "1/2/2027", null)]
    [DataRow("slidenum", "datetime1", "3", "text")]
    [DataRow("slidenum", null, "3", "text")]
    public void Compare_LastTextOfAField_IsNoContent(string type, string? otherType, string otherText, string? expected)
    {
        using Presentation before = WithField(type, "‹#›");
        using Presentation after = WithField(otherType, otherText);

        Assert.AreEqual(expected, Differences(before, after));
    }

    private static Presentation TwoMasters()
    {
        var deck = Presentation.Create();
        deck.Masters.AddCopy(deck.Masters[0]).Name = "Second";
        _ = deck.Slides.Add(deck.Masters[1].Layouts[0]);
        return deck;
    }

    private static Presentation WithField(string? type, string text)
    {
        var deck = Presentation.Create();
        VectorShape box = Box(deck.Slides.Add(deck.Layouts[0]).Shapes, 100, 50, 80, 40);
        Paragraph paragraph = box.EnsureTextBody().Paragraphs[0];
        if (type is null)
        {
            _ = paragraph.AppendRun(text);
        }
        else
        {
            paragraph.InsertItem(0, new TextField(new TextFieldKind(type)) { CachedText = text });
        }

        return deck;
    }

    private static string? Differences(Presentation before, Presentation after)
    {
        var comparison = new PresentationComparison("TEST", Tolerance, [], new Dictionary<string, string[]>(), []);
        comparison.Compare(before, after);
        return comparison.Failures.Count == 0 ? null : string.Join(", ", comparison.Failures.Select(static failure => failure.Kind).Distinct());
    }

    private static Presentation Grouped(int scale, long childOffset, long moved)
    {
        var deck = Presentation.Create();
        ShapeTree shapes = deck.Slides.Add(deck.Layouts[0]).Shapes;
        while (shapes.Shapes.Count > 0)
        {
            shapes.Shapes.RemoveAt(0);
        }

        ShapeGroup group = shapes.Group([Box(shapes, 100, 50, 80, 100), Box(shapes, 220, 50, 80, 100)]);
        DeclaredGroupTransform place = group.Transform!;
        foreach (Shape shape in group.Shapes)
        {
            DeclaredTransform own = shape.Transform!;
            shape.Transform = own with
            {
                Offset = new Point2D(
                    new Length(((own.Offset!.Value.X.Emu - place.ChildOffset!.Value.X.Emu) * scale) + childOffset + (moved * scale)),
                    new Length((own.Offset.Value.Y.Emu - place.ChildOffset.Value.Y.Emu) * scale)),
                Extent = new Size2D(new Length(own.Extent!.Value.Width.Emu * scale), new Length(own.Extent.Value.Height.Emu * scale)),
            };
        }

        group.Transform = place with
        {
            ChildOffset = new Point2D(new Length(childOffset), default),
            ChildExtent = new Size2D(new Length(place.ChildExtent!.Value.Width.Emu * scale), new Length(place.ChildExtent.Value.Height.Emu * scale)),
        };
        return deck;
    }

    private static Presentation Turned(int degrees, bool horizontal, bool vertical)
    {
        var deck = Presentation.Create();
        ShapeTree shapes = deck.Slides.Add(deck.Layouts[0]).Shapes;
        Shape box = Box(shapes, 100, 50, 80, 40);
        box.Transform = box.Transform! with { Rotation = Angle.FromDegrees(degrees), FlipHorizontal = horizontal, FlipVertical = vertical };
        return deck;
    }

    private static VectorShape Box(ShapeTree shapes, double x, double y, double width, double height)
    {
        return shapes.Shapes.AddGeometry(PresetShape.Rectangle, new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height)));
    }
}
