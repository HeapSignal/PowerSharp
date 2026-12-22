// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Slides;

/// <summary>Tests of <see cref="SlideBase.GetTitle"/> (T09.29.02, FR-DOM-007).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-007")]
public sealed class GetTitleTests
{
    [TestMethod]
    public void GetTitle_WithoutATitlePlaceholder_IsNull()
    {
        Slide slide = NewSlide();
        Add(slide, PlaceholderRole.Body, "Body");

        Assert.IsNull(slide.GetTitle());
    }

    [TestMethod]
    [DataRow(PlaceholderRole.Title)]
    [DataRow(PlaceholderRole.CenteredTitle)]
    public void GetTitle_IsTheTextOfTheFirstTitleInZOrder(PlaceholderRole type)
    {
        Slide slide = NewSlide();
        Add(slide, PlaceholderRole.Body, "Body");
        Add(slide, type, "First\nSecond");
        Add(slide, PlaceholderRole.Title, "Later");

        Assert.AreEqual("First\nSecond", slide.GetTitle());
    }

    [TestMethod]
    public void GetTitle_OfAnEmptyFirstTitle_IsNullEvenWhenALaterOneHasText()
    {
        Slide slide = NewSlide();
        Add(slide, PlaceholderRole.Title, null);
        Add(slide, PlaceholderRole.Title, "Later");

        Assert.IsNull(slide.GetTitle());
    }

    private static Slide NewSlide()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = new Guid("3a0c2f61-8b0e-4f6a-b0b1-5c9d7e8f9a01") });
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    private static void Add(Slide slide, PlaceholderRole type, string? text)
    {
        VectorShape shape = slide.Shapes.Shapes.AddTextBox(default, text);
        shape.Placeholder = new Placeholder(type);
    }
}
