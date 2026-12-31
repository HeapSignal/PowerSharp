// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Text;

/// <summary>Tests of <see cref="RenderModes"/> (T31.13.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-223")]
public sealed class RenderModeTests
{
    [TestMethod]
    [DataRow(0, true, false, 0)]
    [DataRow(1, false, true, 0)]
    [DataRow(2, true, true, 0)]
    [DataRow(3, false, false, 0)]
    [DataRow(4, true, false, 1)]
    [DataRow(5, false, true, 1)]
    [DataRow(6, true, true, 1)]
    [DataRow(7, false, false, 1)]
    public void EachMode_SaysWhatIsPainted(int mode, bool fills, bool strokes, int clips)
    {
        using PdfContentRun run = TextRun.Open($"BT /F 10 Tf {mode} Tr (A) Tj ET 0 0 1 1 re f");
        TextMark mark = run.Mark();
        Assert.AreEqual((mode, fills, strokes, !fills && !strokes), (mark.Mode, mark.Fill is not null, mark.Stroke is not null, mark.IsInvisible));
        Assert.AreEqual(clips, run.Document.Count("PS3111"));
        Assert.AreEqual(clips == 0, run.Page.Marks[1].Clip is null);
    }

    [TestMethod]
    public void TheClipOfTheText_IsTheTextBetweenBtAndEt_UntilTheStateIsRestored()
    {
        // The font has no program, so the boxes of the glyphs stand for them: from the descent of 2 to the ascent of 8, 5 pt wide for an A.
        using PdfContentRun run = TextRun.Open("q BT /F 10 Tf 7 Tr 20 30 Td (A) Tj 10 0 Td ( ) Tj (A) Tj 0 0 1 1 re f ET 0 0 200 100 re f Q 0 0 200 100 re f");

        PageMark[] areas = [.. run.Page.Marks.OfType<PathMark>()];
        Assert.IsNull(areas[0].Clip, "The clip begins behind the text.");
        PdfRectangle clip = areas[1].Clip!.Bounds;
        Assert.AreEqual((20.0, 28.0, 38.0), (clip.X0, clip.Y0, clip.Y1));
        Assert.IsInRange(35, 40, clip.X1);
        Assert.IsNull(areas[2].Clip);
    }

    [TestMethod]
    public void TextWithoutInk_ClipsNothing()
    {
        using PdfContentRun run = TextRun.Open("BT /F 10 Tf 7 Tr ( ) Tj ET 0 0 1 1 re f");

        Assert.IsNull(run.Page.Marks.OfType<PathMark>().Single().Clip);
        Assert.AreEqual(0, run.Document.Count("PS3111"));
    }
}
