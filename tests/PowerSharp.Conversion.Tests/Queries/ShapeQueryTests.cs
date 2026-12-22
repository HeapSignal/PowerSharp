// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conversion.Tests.Traversal;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Queries;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ShapeQueryTests
{
    [TestMethod]
    [Requirement("FR-LOW-100")]
    public void FindShapeByAltText_ReturnsTheFirstInTraversalOrderWithOrdinalMatching()
    {
        (Presentation presentation, Slide first) = QueryDeck.Blank();
        Slide second = QueryDeck.AddSlide(presentation);
        ShapeGroup group = TraversalDeck.AddGroup(first, "g");
        VectorShape inGroup = TraversalDeck.AddShape(group.Shapes, "inGroup");
        VectorShape afterGroup = TraversalDeck.AddShape(first, "after");
        VectorShape onSecond = TraversalDeck.AddShape(second, "second");
        inGroup.AltText = "Logo";
        afterGroup.AltText = "Logo";
        onSecond.AltText = "Chart";

        Assert.AreSame(inGroup, presentation.FindShapeByAltText("Logo"));
        Assert.AreSame(inGroup, first.FindShapeByAltText("Logo"));
        Assert.AreSame(onSecond, presentation.FindShapeByAltText("Chart"));
        Assert.IsNull(presentation.FindShapeByAltText("logo"));
        Assert.IsNull(first.FindShapeByAltText("Chart"));
        Assert.IsNull(first.FindShapeByAltText(string.Empty));
    }

    [TestMethod]
    [Requirement("FR-LOW-101")]
    public void FindPlaceholders_ReturnsTheTypeInZOrder()
    {
        (_, Slide slide) = QueryDeck.Blank();
        VectorShape a = QueryDeck.Text(slide, "a", 0, 3_000_000);
        VectorShape title = QueryDeck.Text(slide, "t", 0, 0);
        VectorShape b = QueryDeck.Text(slide, "b", 0, 1_000_000);
        a.Placeholder = new Placeholder(PlaceholderRole.Body, 1);
        title.Placeholder = new Placeholder(PlaceholderRole.CenteredTitle);
        b.Placeholder = new Placeholder(PlaceholderRole.Body, 2);

        CollectionAssert.AreEqual(new Shape[] { a, b }, slide.FindPlaceholders(PlaceholderRole.Body).ToArray());
        Assert.IsEmpty(slide.FindPlaceholders(PlaceholderRole.Title));
    }
}
