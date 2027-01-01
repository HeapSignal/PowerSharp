// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Svg.Tests;

/// <summary>Audio and video in SVG and EMF: the picture is drawn and PS2914 says that the media is left out (spec 29 section 12).</summary>
[TestClass]
public sealed class MediaNotEmbeddedTests
{
    [TestMethod]
    public void Svg_SaysOnceThatTheMediaIsLeftOut()
    {
        using Presentation presentation = Deck(video: true);
        using var output = new MemoryStream();

        SvgExportResult result = presentation.Slides[0].SaveAsSvg(output);

        Assert.AreEqual(1, Count(result.Summary.Diagnostics));
        Assert.DoesNotContain("ftypmp42", Encoding.UTF8.GetString(output.ToArray()));
    }

    [TestMethod]
    public void Emf_SaysOnceThatTheMediaIsLeftOut()
    {
        using Presentation presentation = Deck(video: true);
        using var output = new MemoryStream();

        Assert.AreEqual(1, Count(presentation.Slides[0].SaveAsEmf(output).Summary.Diagnostics));
    }

    [TestMethod]
    public void WithoutMedia_NothingIsReported()
    {
        using Presentation presentation = Deck(video: false);
        using var svg = new MemoryStream();
        using var emf = new MemoryStream();

        Assert.AreEqual(0, Count(presentation.Slides[0].SaveAsSvg(svg).Summary.Diagnostics));
        Assert.AreEqual(0, Count(presentation.Slides[0].SaveAsEmf(emf).Summary.Diagnostics));
    }

    private static Presentation Deck(bool video)
    {
        Presentation presentation = ExportDecks.Shapes(1);
        for (int i = 0; video && i < 2; i++)
        {
            _ = presentation.Slides[0].Shapes.Shapes.AddVideo(Encoding.ASCII.GetBytes("\0\0\0\u0018ftypmp42 these bytes stay out"), ExportDecks.Box(40, 60, 160, 90), "video/mp4");
        }

        return presentation;
    }

    private static int Count(IReadOnlyList<Diagnostic> diagnostics)
    {
        return diagnostics.Count(static diagnostic => diagnostic.Code.ToString() == "PS2914");
    }
}
