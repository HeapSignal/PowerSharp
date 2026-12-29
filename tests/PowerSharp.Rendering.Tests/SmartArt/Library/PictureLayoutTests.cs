// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Library;

/// <summary>Picture Caption List and Captioned Pictures (T18.14.03).</summary>
[TestClass]
[Requirement("FR-SMA-094")]
[Requirement("FR-SMA-095")]
public sealed class PictureLayoutTests
{
    public static IEnumerable<object[]> PictureCaptionListCases => LayoutOracle.Cases("picture", nameof(SmartArtLayout.PictureCaptionList));

    [TestMethod]
    [DynamicData(nameof(PictureCaptionListCases))]
    public void PictureCaptionList_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("picture", SmartArtLayout.PictureCaptionList, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(PictureCaptionListCases))]
    public void PictureCaptionList_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("picture", SmartArtLayout.PictureCaptionList, name);
    }

    public static IEnumerable<object[]> CaptionedPicturesCases => LayoutOracle.Cases("picture", nameof(SmartArtLayout.CaptionedPictures));

    [TestMethod]
    [DynamicData(nameof(CaptionedPicturesCases))]
    public void CaptionedPictures_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("picture", SmartArtLayout.CaptionedPictures, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(CaptionedPicturesCases))]
    public void CaptionedPictures_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("picture", SmartArtLayout.CaptionedPictures, name);
    }

    [TestMethod]
    [Requirement("FR-SMA-030")]
    [DataRow(SmartArtLayout.PictureCaptionList, "n1")]
    [DataRow(SmartArtLayout.PictureCaptionList, "n5")]
    [DataRow(SmartArtLayout.PictureCaptionList, "two")]
    [DataRow(SmartArtLayout.CaptionedPictures, "n1")]
    [DataRow(SmartArtLayout.CaptionedPictures, "n5")]
    [DataRow(SmartArtLayout.CaptionedPictures, "two")]
    public void Pictures_FillTheirPlaceholdersAndMoveNothing(SmartArtLayout layout, string name)
    {
        LayoutOracle.AssertPictures("picture", layout, name);
    }
}
