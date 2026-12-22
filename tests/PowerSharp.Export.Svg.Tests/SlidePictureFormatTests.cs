// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Export.Svg.Tests;

/// <summary>The slide image choice of HTML export (T29.02.02, IR-SVG-005).</summary>
[TestClass]
public sealed class SlidePictureFormatTests
{
    [TestMethod]
    public void Svg_KeepsTheOptions()
    {
        Assert.AreSame(SvgExportOptions.Default, ((SlidePictureFormat.SvgPicture)SlidePictureFormat.Svg()).Options);
        Assert.AreSame(SvgExportOptions.Simple, ((SlidePictureFormat.SvgPicture)SlidePictureFormat.Svg(SvgExportOptions.Simple)).Options);
    }

    [TestMethod]
    [DataRow(0.1f)]
    [DataRow(10f)]
    public void Bitmap_AcceptsTheRange(float scale)
    {
        var format = (SlidePictureFormat.BitmapImage)SlidePictureFormat.Bitmap(scale, RasterFormat.Jpeg);

        Assert.AreEqual((scale, RasterFormat.Jpeg), (format.Scale, format.Format));
    }

    [TestMethod]
    [DataRow(0.09f)]
    [DataRow(10.5f)]
    [DataRow(float.NaN)]
    public void Bitmap_OutsideTheRange_IsRefused(float scale)
    {
        ArgumentOutOfRangeException error = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SlidePictureFormat.Bitmap(scale));

        Assert.AreEqual("scale", error.ParamName);
    }

    [TestMethod]
    public void Bitmap_UndefinedFormat_IsRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SlidePictureFormat.Bitmap(1, (RasterFormat)99));
    }
}
