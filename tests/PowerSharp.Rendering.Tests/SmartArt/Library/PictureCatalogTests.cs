// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Library;

/// <summary>The other layouts with pictures (T18.16.05 to T18.16.07) in all cases that PowerPoint laid out, and with a picture in every placeholder.</summary>
[TestClass]
[Requirement("FR-SMA-096")]
[Requirement("FR-SMA-097")]
public sealed class PictureCatalogTests
{
    private static readonly SmartArtLayout[] s_layouts =
    [
        SmartArtLayout.AlternatingPictureBlocks,
        SmartArtLayout.AlternatingPictureCircles,
        SmartArtLayout.BendingPictureAccentList,
        SmartArtLayout.BendingPictureBlocks,
        SmartArtLayout.BendingPictureCaption,
        SmartArtLayout.BendingPictureCaptionList,
        SmartArtLayout.BendingPictureSemiTransparentText,
        SmartArtLayout.ContinuousPictureList,
        SmartArtLayout.FramedTextPicture,
        SmartArtLayout.HorizontalPictureList,
        SmartArtLayout.PictureAccentList,
        SmartArtLayout.PictureAccentProcess,
        SmartArtLayout.PictureGrid,
        SmartArtLayout.PictureLineup,
    ];

    private static readonly string[] s_pictureCases = ["n1", "n3", "n7", "two"];

    public static IEnumerable<object[]> Cases => s_layouts.SelectMany(static layout => LayoutOracle.Cases("picture", layout.ToString()).Select(test => new object[] { layout, test[0] }));

    public static IEnumerable<object[]> PictureCases => s_layouts.SelectMany(static layout => s_pictureCases.Select(name => new object[] { layout, name }));

    [TestMethod]
    [DynamicData(nameof(Cases))]
    public void Layout_HasTheShapesOfPowerPoint(SmartArtLayout layout, string name)
    {
        LayoutOracle.Check("picture", layout, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(Cases))]
    public void Layout_HasThePlacesOfPowerPoint(SmartArtLayout layout, string name)
    {
        LayoutOracle.AssertPositions("picture", layout, name);
    }

    [TestMethod]
    [Requirement("FR-SMA-030")]
    [DynamicData(nameof(PictureCases))]
    public void Pictures_FillTheirPlaceholdersAndMoveNothing(SmartArtLayout layout, string name)
    {
        LayoutOracle.AssertPictures("picture", layout, name);
    }
}
