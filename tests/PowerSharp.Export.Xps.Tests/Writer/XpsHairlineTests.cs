// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Xml.Linq;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Export.Xps.Tests.Writer;

/// <summary>A hairline has one width on the page whatever the transform around it (spec 28 FR-XPS-027).</summary>
[TestClass]
public sealed class XpsHairlineTests
{
    [TestMethod]
    [DataRow(1f, "0.75")]
    [DataRow(4f, "0.1875")]
    [DataRow(0.25f, "3")]
    public void AScale_DividesTheThickness(float scale, string expected)
    {
        XElement path = Line(Matrix3x2.CreateScale(scale), StrokeStyle.Hairline);

        Assert.AreEqual(expected, (string?)path.Attribute("StrokeThickness"));
        Assert.IsNull(path.Attribute("RenderTransform"));
    }

    [TestMethod]
    public void ARotation_KeepsTheThickness()
    {
        XElement path = Line(Matrix3x2.CreateRotation(0.7f), StrokeStyle.Hairline);

        Assert.AreEqual(0.75, double.Parse((string)path.Attribute("StrokeThickness")!, CultureInfo.InvariantCulture), 0.001);
        Assert.IsNull(path.Attribute("RenderTransform"));
    }

    [TestMethod]
    public void TwoScales_WriteThePathInTheSpaceOfThePage()
    {
        XElement path = Line(Matrix3x2.CreateScale(4f, 0.25f), StrokeStyle.Hairline);

        Assert.AreEqual("0.75", (string?)path.Attribute("StrokeThickness"));
        Assert.AreEqual("0.25,0,0,4,0,0", (string?)path.Attribute("RenderTransform"));
    }

    [TestMethod]
    public void AStrokeWithAWidth_ScalesWithItsShape()
    {
        XElement path = Line(Matrix3x2.CreateScale(4f, 0.25f), new StrokeStyle(2f));

        Assert.AreEqual("2", (string?)path.Attribute("StrokeThickness"));
        Assert.IsNull(path.Attribute("RenderTransform"));
    }

    [TestMethod]
    public void ADashedHairline_KeepsTheLengthsOfItsDashes()
    {
        XElement path = Line(Matrix3x2.CreateScale(4f), new StrokeStyle(0f, dashArray: [3f, 1.5f]));

        Assert.AreEqual("0.1875", (string?)path.Attribute("StrokeThickness"));
        Assert.AreEqual("16 8", (string?)path.Attribute("StrokeDashArray"));
    }

    [TestMethod]
    public void ATransformThatFlattens_IsNotInverted()
    {
        Assert.IsFalse(XpsHairline.NeedsPageSpace(StrokeStyle.Hairline, Matrix3x2.CreateScale(1f, 0f), out _));
        Assert.AreSame(StrokeStyle.Hairline, XpsHairline.InSpaceOf(StrokeStyle.Hairline, Matrix3x2.CreateScale(1f, 0f)));
    }

    private static XElement Line(Matrix3x2 transform, StrokeStyle style)
    {
        return XpsTestExport.Run((builder, _) =>
        {
            builder.PushTransform(transform);
            builder.StrokePath(builder.AddPath(XpsTestExport.Box(5f, 5f, 20f, 20f)), builder.AddStroke(style), builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))));
            builder.PopTransform();
        }).One("Path");
    }
}
