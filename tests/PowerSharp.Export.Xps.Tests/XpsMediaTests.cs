// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Xps.Tests;

/// <summary>Audio and video in XPS: the picture is drawn and PS2809 says that the media is left out (spec 28 section 12).</summary>
[TestClass]
public sealed class XpsMediaTests
{
    [TestMethod]
    [DataRow(true, 1)]
    [DataRow(false, 0)]
    public void SaveAsXps_SaysOnceThatTheMediaIsLeftOut(bool video, int expected)
    {
        using Presentation presentation = XpsTestPackage.Deck(2);
        foreach (Slide slide in presentation.Slides.Where(_ => video))
        {
            _ = slide.Shapes.Shapes.AddVideo(
                Encoding.ASCII.GetBytes("\0\0\0\u0018ftypmp42 these bytes stay out"),
                new Rect2D(Length.FromPoints(40), Length.FromPoints(60), Length.FromPoints(160), Length.FromPoints(90)),
                "video/mp4");
        }

        using var output = new MemoryStream();
        XpsExportResult result = presentation.SaveAsXps(output, new XpsExportOptions { Thumbnail = null });

        Assert.AreEqual(expected, result.Summary.Diagnostics.Count(static diagnostic => diagnostic.Code.ToString() == "PS2809"));
    }
}
