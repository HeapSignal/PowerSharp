// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Geometry;

/// <summary>
/// Custom shapes that are saved and loaded several times: the units of paths with arcs become finer once and not again with each load (FR-ODP-142), and the edges, which are glue points of every shape, are not
/// added to the glue points of the shape with each save (FR-ODP-130).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class EnhancedGeometryRepeatedSaveTests
{
    [TestMethod]
    [Requirement("FR-ODP-142")]
    [DataRow(21600, 21600 * 256)]
    [DataRow(65535, 65535 * 256)]
    [DataRow(65536, 65536)]
    [DataRow(21600 * 256, 21600 * 256)]
    public void PathWithAnArc_BecomesFinerOnlyWhenItIsCoarse(int side, int expected)
    {
        string box = string.Create(CultureInfo.InvariantCulture, $"0 0 {side} {side}");
        string path = string.Create(CultureInfo.InvariantCulture, $"U {side / 2} {side / 2} {side / 2} {side / 2} 0 360 Z N");
        using var run = new OdfReadRun();

        VectorShape shape = EnhancedGeometryRun.Read(run, EnhancedGeometryRun.Shape("draw:enhanced-path=\"" + path + "\"", viewBox: box));

        OutlinePath only = ((CustomGeometry)shape.Geometry!).Paths[0];
        Assert.AreEqual(expected, only.Width);
        Assert.AreEqual(expected, only.Height);
    }

    [TestMethod]
    [Requirement("FR-ODP-130")]
    public void GluePoints_AreNotMoreAfterEachSave()
    {
        using var run = new OdfReadRun();
        const string Glue = "draw:enhanced-path=\"M 0 0 L 21600 0 21600 21600 Z N\" draw:glue-points=\"10800 0 21600 5400\" draw:glue-point-leaving-directions=\"up,right\"";
        VectorShape shape = EnhancedGeometryRun.Read(run, EnhancedGeometryRun.Shape(Glue));
        var geometry = (CustomGeometry)shape.Geometry!;
        Assert.HasCount(6, geometry.ConnectionSites);
        using var deck = Presentation.Create();
        deck.Slides.Add(deck.Layouts[^1]).Shapes.Shapes.AddGeometry(PresetShape.Rectangle, new Rect2D(Length.Zero, Length.Zero, Length.FromCentimeters(4), Length.FromCentimeters(2))).Geometry = geometry;
        byte[] file = Save(deck);
        for (int i = 0; i < 3; i++)
        {
            using var again = Presentation.Load(file, new LoadOptions { Format = DocumentFormat.Odp });
            CustomGeometry read = again.Slides[0].Shapes.Shapes.OfType<VectorShape>().Select(static item => item.Geometry).OfType<CustomGeometry>().Single();
            Assert.HasCount(6, read.ConnectionSites, $"Load {i + 1}");
            file = Save(again);
        }
    }

    private static byte[] Save(Presentation deck)
    {
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Odp);
        return output.ToArray();
    }
}
