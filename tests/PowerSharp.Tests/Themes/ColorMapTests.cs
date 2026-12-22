// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>Tests of <see cref="ColorMap"/> and of the color maps of the pages (T08.02.01, FR-THM-120, FR-THM-121). The expected slots are written from spec 08 section 3.3.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-120")]
[Requirement("FR-THM-121")]
public sealed class ColorMapTests
{
    private static readonly ThemeColorName[] s_names =
    [
        ThemeColorName.Background1, ThemeColorName.Text1, ThemeColorName.Background2, ThemeColorName.Text2,
        ThemeColorName.Accent1, ThemeColorName.Accent2, ThemeColorName.Accent3, ThemeColorName.Accent4, ThemeColorName.Accent5, ThemeColorName.Accent6,
        ThemeColorName.Hyperlink, ThemeColorName.FollowedHyperlink, ThemeColorName.Dark1, ThemeColorName.Light1, ThemeColorName.Dark2, ThemeColorName.Light2,
    ];

    private static readonly ThemeColorSlot[] s_rest =
    [
        ThemeColorSlot.Accent1, ThemeColorSlot.Accent2, ThemeColorSlot.Accent3, ThemeColorSlot.Accent4, ThemeColorSlot.Accent5, ThemeColorSlot.Accent6,
        ThemeColorSlot.Hyperlink, ThemeColorSlot.FollowedHyperlink, ThemeColorSlot.Dark1, ThemeColorSlot.Light1, ThemeColorSlot.Dark2, ThemeColorSlot.Light2,
    ];

    [TestMethod]
    public void Default_MapsEveryName()
    {
        ColorMap map = ColorMap.Default;

        CollectionAssert.AreEqual(
            new[] { ThemeColorSlot.Light1, ThemeColorSlot.Dark1, ThemeColorSlot.Light2, ThemeColorSlot.Dark2 }.Concat(s_rest).ToArray(),
            s_names.Select(map.Map).ToArray());
        Assert.AreNotSame(map, ColorMap.Default, "A shared default could be changed by a caller.");
    }

    [TestMethod]
    public void Inverted_SwapsTheBackgroundAndTextNames()
    {
        CollectionAssert.AreEqual(
            new[] { ThemeColorSlot.Dark1, ThemeColorSlot.Light1, ThemeColorSlot.Dark2, ThemeColorSlot.Light2 }.Concat(s_rest).ToArray(),
            s_names.Select(ColorMap.Inverted.Map).ToArray());
    }

    [TestMethod]
    public void Map_PlaceholderColorAndUnknown_Throw()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ColorMap.Default.Map(ThemeColorName.PlaceholderColor));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ColorMap.Default.Map(ThemeColorName.Unknown));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ColorMap.Default.Accent1 = (ThemeColorSlot)12);
    }

    [TestMethod]
    public void Pages_MastersAlwaysHaveAMap_OthersHaveNoOverride()
    {
        var presentation = Presentation.Create();
        var master = new SlideMaster(presentation);

        Assert.AreEqual(ThemeColorSlot.Light1, master.ColorMap.Background1);
        ColorMap first = master.ColorMap;
        Assert.AreSame(first, master.ColorMap);
        Assert.AreEqual(ThemeColorSlot.Light1, new NotesMaster(presentation).ColorMap.Background1);
        Assert.AreEqual(ThemeColorSlot.Light1, new HandoutMaster(presentation).ColorMap.Background1);
        Assert.IsNull(new Slide(presentation).ColorMapOverride);
        Assert.IsNull(new SlideLayout(presentation).ColorMapOverride);
        Assert.IsNull(new NotesPage(presentation).ColorMapOverride);
    }

    [TestMethod]
    public void MasterSetter_StoresACopy()
    {
        var master = new SlideMaster(Presentation.Create());
        ColorMap value = ColorMap.Inverted;

        master.ColorMap = value;
        value.Background1 = ThemeColorSlot.Accent1;

        Assert.AreEqual(ThemeColorSlot.Dark1, master.ColorMap.Background1);
        Assert.ThrowsExactly<ArgumentNullException>(() => master.ColorMap = null!);
    }
}
