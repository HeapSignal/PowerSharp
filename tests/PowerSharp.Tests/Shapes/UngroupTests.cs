// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.ShapeDeck;
using static PowerSharp.Tests.Shapes.ShapeEdits;

namespace PowerSharp.Tests.Shapes;

/// <summary>Tests of <see cref="ShapeTree.Ungroup"/> (T09.09.02, FR-SHP-203, FR-SHP-208): every shape stays where it is on the slide, for each way in which a group can be flipped, turned and scaled.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-203")]
[Requirement("FR-SHP-208")]
public sealed class UngroupTests
{
    private static readonly bool[] s_both = [false, true];
    private static readonly int[] s_turns = [0, 30];

    private static ShapeList Root(ShapeDeck deck)
    {
        return deck.Slide.Shapes.Shapes;
    }

    /// <summary>Each flip combination, without and with a turn of 30 degrees, with a uniform and a non-uniform scale: 16 configurations.</summary>
    public static IEnumerable<object[]> Configurations =>
        from flipH in s_both
        from flipV in s_both
        from degrees in s_turns
        from uniform in s_both
        select new object[] { flipH, flipV, degrees, uniform };

    [TestMethod]
    [DynamicData(nameof(Configurations))]
    public void TheShapes_StayWhereTheyAre(bool flipH, bool flipV, int degrees, bool uniform)
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        VectorShape below = AddBox(Root(deck), "below", Full(0, 0, 10, 10));
        ShapeGroup group = AddGroup(Root(deck), new DeclaredGroupTransform(
            At(1_000_000, 2_000_000), uniform ? Sized(3_000_000, 1_500_000) : Sized(3_000_000, 4_000_000), At(70_000, -30_000), Sized(2_000_000, 1_000_000), Degrees(degrees), flipH, flipV));
        VectorShape above = AddBox(Root(deck), "above", Full(0, 0, 10, 10));
        VectorShape plain = AddBox(group.Shapes, "plain", Full(100_000, 0, 500_000, 300_000));
        VectorShape turned = AddBox(group.Shapes, "turned", Full(900_000, 200_000, 600_000, 200_000, degrees: 25, flipV: true));
        ShapeGroup child = AddGroup(group.Shapes, new DeclaredGroupTransform(At(400_000, 500_000), Sized(800_000, 400_000), At(9, 8), Sized(100_000, 100_000), Degrees(110), true, false));
        VectorShape deep = AddBox(child.Shapes, "deep", Full(20_000, 10_000, 30_000, 50_000, degrees: 200, flipH: true));
        Connector connector = Glue(Root(deck), plain, deep);
        Shape[] shapes = [plain, turned, child, deep];
        (double X, double Y)[][] corners = [.. shapes.Select(Corners)];
        uint[] ids = [.. shapes.Select(static shape => shape.Id)];
        IReadOnlyList<Shape> result = null!;

        AssertOneReversibleStep(deck, () => result = deck.Slide.Shapes.Ungroup(group), () =>
        {
            CollectionAssert.AreEqual(new Shape[] { plain, turned, child }, result.ToArray());
            CollectionAssert.AreEqual(new Shape[] { below, plain, turned, child, above, connector }, Root(deck).ToArray(), "They take the place of the group.");
            for (int i = 0; i < shapes.Length; i++)
            {
                AssertSamePlace(corners[i], shapes[i], 5, shapes[i].Name);
            }

            CollectionAssert.AreEqual(ids, shapes.Select(static shape => shape.Id).ToArray());
            Assert.AreEqual(new ConnectionEnd(plain.Id, 1), connector.Start);
            Assert.AreEqual(new ConnectionEnd(deep.Id, 2), connector.End);
            Assert.AreEqual(At(9, 8), child.Transform!.ChildOffset);
            Assert.AreEqual(Sized(100_000, 100_000), child.Transform.ChildExtent);

            // The rule of section 6.11, by hand: the turns add for no flip or two, and subtract for one.
            Assert.AreEqual(Degrees(flipH == flipV ? degrees + 25 : (degrees - 25 + 360) % 360), turned.Transform!.Rotation);
            Assert.AreEqual(flipH, turned.Transform.FlipHorizontal);
            Assert.AreEqual(!flipV, turned.Transform.FlipVertical);
            Assert.AreEqual(uniform ? Sized(900_000, 300_000) : Sized(900_000, 800_000), turned.Transform.Extent);
        });
    }

    [TestMethod]
    public void AGroupInAGroupThatScalesItsAxesDifferently_KeepsTheShapesInPlace()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        ShapeGroup outer = AddGroup(Root(deck), new DeclaredGroupTransform(At(500_000, 0), Sized(3_000_000, 1_000_000), At(0, 0), Sized(1_000_000, 2_000_000), Degrees(20), false, true));
        ShapeGroup inner = AddGroup(outer.Shapes, new DeclaredGroupTransform(At(100_000, 300_000), Sized(600_000, 900_000), At(0, 0), Sized(300_000, 300_000), Degrees(40), true, false));
        VectorShape shape = AddBox(inner.Shapes, "s", Full(10_000, 200_000, 60_000, 50_000, degrees: 10));
        (double X, double Y)[] corners = Corners(shape);

        IReadOnlyList<Shape> result = deck.Slide.Shapes.Ungroup(inner);

        Assert.AreSame(shape, result.Single());
        Assert.AreSame(outer, shape.ContainingGroup);
        AssertSamePlace(corners, shape, 3, "s");
    }

    [TestMethod]
    public void GroupingAndUngrouping_RestoresTheShapes()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        VectorShape a = AddBox(Root(deck), "a", new DeclaredTransform(At(5, 6), Sized(70, 80), Degrees(30), null, null));
        VectorShape b = AddBox(Root(deck), "b", new DeclaredTransform(At(500, 6), Sized(70, 80), null, null, null));
        (DeclaredTransform A, DeclaredTransform B) before = (a.Transform!, b.Transform!);

        _ = deck.Slide.Shapes.Ungroup(deck.Slide.Shapes.Group([a, b]));

        CollectionAssert.AreEqual(new Shape[] { a, b }, Root(deck).ToArray());
        Assert.AreEqual(before, (a.Transform!, b.Transform!));
    }

    [TestMethod]
    public void AHiddenGroup_LeavesHiddenShapes_AndItsCommentsGoToTheSlide()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        ShapeGroup group = AddGroup(Root(deck), new DeclaredGroupTransform(At(0, 0), Sized(10, 10), At(0, 0), Sized(10, 10), null, null, null));
        VectorShape shape = AddBox(group.Shapes, "s", Full(0, 0, 10, 10));
        group.IsHidden = true;
        Comment onGroup = CommentOn(deck, group);
        Comment onShape = CommentOn(deck, shape);

        AssertOneReversibleStep(deck, () => deck.Slide.Shapes.Ungroup(group), () =>
        {
            Assert.IsTrue(shape.IsHidden);
            Assert.IsInstanceOfType<SlideAnchor>(onGroup.Anchor);
            Assert.AreEqual(new ShapeAnchor(shape.Id, null), onShape.Anchor);
        });
    }

    [TestMethod]
    public void WhatCannotBeUngrouped_IsRefused_AndChangesNothing()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        var transform = new DeclaredGroupTransform(At(0, 0), Sized(10, 10), At(0, 0), Sized(10, 10), null, null, null);
        ShapeGroup elsewhere = AddGroup(deck.Layout.Shapes.Shapes, transform);
        ShapeGroup tooDeep = AddGroup(Root(deck), transform);
        tooDeep.Preserved.Add(PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.BeforeChild(0), NewShapeXml.P, "grpSp", "<p:grpSp xmlns:p=\"" + NewShapeXml.P + "\"/>", prefix: "p"));
        long version = deck.Presentation.Version;

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => deck.Slide.Shapes.Ungroup(null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => deck.Slide.Shapes.Ungroup(elsewhere));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => deck.Slide.Shapes.Ungroup(tooDeep));

        Assert.AreEqual(version, deck.Presentation.Version);
    }
}
