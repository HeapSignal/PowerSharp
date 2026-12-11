// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Placeholders;

/// <summary>
/// Tests of the master text style class that orphan placeholders take their text defaults from: title class to the title
/// style, body class to the body style, everything else to the other style (T07.02.05, FR-DOM-107, spec 11 section 6.1.6).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-107")]
public sealed class TextStyleClassTests
{
    [TestMethod]
    [DataRow(PlaceholderRole.Title, "Title")]
    [DataRow(PlaceholderRole.CenteredTitle, "Title")]
    [DataRow(PlaceholderRole.Body, "Body")]
    [DataRow(PlaceholderRole.Subtitle, "Body")]
    [DataRow(PlaceholderRole.Object, "Body")]
    [DataRow(PlaceholderRole.Chart, "Body")]
    [DataRow(PlaceholderRole.Table, "Body")]
    [DataRow(PlaceholderRole.ClipArt, "Body")]
    [DataRow(PlaceholderRole.Diagram, "Body")]
    [DataRow(PlaceholderRole.Media, "Body")]
    [DataRow(PlaceholderRole.Picture, "Body")]
    [DataRow(PlaceholderRole.Unknown, "Body")]
    [DataRow(PlaceholderRole.DateTime, "Other")]
    [DataRow(PlaceholderRole.Footer, "Other")]
    [DataRow(PlaceholderRole.SlideNumber, "Other")]
    [DataRow(PlaceholderRole.Header, "Other")]
    [DataRow(PlaceholderRole.SlideImage, "Other")]
    public void EveryPlaceholderType_MapsToItsClass(PlaceholderRole type, string className)
    {
        // The class is internal, so the rows name it.
        TextStyleClass expected = Enum.Parse<TextStyleClass>(className);
        var shape = new VectorShape { Placeholder = Placeholder.FromTypeToken(type == PlaceholderRole.Unknown ? "cameo" : PlaceholderTokens.ToToken(type), 4) };

        Assert.AreEqual(expected, PlaceholderChain.GetTextStyleClass(type));
        Assert.AreEqual(expected, PlaceholderChain.GetTextStyleClass(shape));
    }

    [TestMethod]
    public void DataRows_CoverEveryPlaceholderType()
    {
        // The data rows above list each member once; a new member of the enumeration must be added there.
        Assert.HasCount(17, Enum.GetValues<PlaceholderRole>());
    }

    [TestMethod]
    public void ClassFollowsTheTypeClassOfTheMatcher()
    {
        foreach (PlaceholderRole type in Enum.GetValues<PlaceholderRole>())
        {
            TextStyleClass expected = PlaceholderMatcher.ClassOf(type) switch
            {
                PlaceholderTypeClass.Title => TextStyleClass.Title,
                PlaceholderTypeClass.Body => TextStyleClass.Body,
                _ => TextStyleClass.Other,
            };

            Assert.AreEqual(expected, PlaceholderChain.GetTextStyleClass(type), type.ToString());
        }
    }

    [TestMethod]
    public void PlaceholderWithoutType_IsAnObjectInTheBodyClass()
    {
        var shape = new VectorShape { Placeholder = new Placeholder() };

        Assert.AreEqual(TextStyleClass.Body, PlaceholderChain.GetTextStyleClass(shape));
    }

    [TestMethod]
    public void ShapeThatIsNotAPlaceholder_TakesTheOtherStyle()
    {
        Assert.AreEqual(TextStyleClass.Other, PlaceholderChain.GetTextStyleClass(new VectorShape()));
        Assert.AreEqual(TextStyleClass.Other, PlaceholderChain.GetTextStyleClass(new ShapeGroup()));
    }

    [TestMethod]
    public void OrphanPlaceholder_KeepsTheClassOfItsType()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = new Guid("5e2b8c71-0a4d-4f93-b6e8-17c3d9a20f45") });
        var master = new SlideMaster(presentation);
        presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachLast(master);
        var layout = new SlideLayout(presentation);
        presentation.PageIds.AssignNewId(layout);
        master.Layouts.AttachLast(layout);
        var orphan = new VectorShape { Placeholder = new Placeholder(PlaceholderRole.CenteredTitle) };
        layout.Shapes.Shapes.Add(orphan);

        Assert.IsNull(orphan.GetPlaceholderParent(), "The master has no title placeholder.");
        Assert.AreEqual(TextStyleClass.Title, PlaceholderChain.GetTextStyleClass(orphan));
    }

    [TestMethod]
    public void NullShape_IsRejected()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => PlaceholderChain.GetTextStyleClass((Shape)null!));
    }
}
