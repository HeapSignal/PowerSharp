// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Import.Pdf.Tests.Api;

/// <summary>An import that interprets pages on several threads gives what one with one thread gives (T31.30.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-IMP-005")]
public sealed class ParallelImportTests
{
    // Pages with text of an embedded and of a missing font, shadings with a sampled and with a PostScript function, a pattern, an image, a soft mask and faults that are reported.
    private static byte[] Mixed(int pages)
    {
        const string Resources = "/Resources << /Font << /F1 3 0 R /F2 << /Type /Font /Subtype /Type1 /BaseFont /Missing >> >> /Shading << /S1 << /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 100 0]"
            + " /Function << /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 1] /N 1 >> >> /S2 << /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 100 0] /Function 6 0 R >> >>"
            + " /Pattern << /P1 << /PatternType 2 /Shading << /ShadingType 2 /ColorSpace [/Separation /Spot /DeviceRGB 7 0 R] /Coords [0 0 100 0] /Function << /FunctionType 2 /Domain [0 1] /C0 [0] /C1 [1] /N 1 >> >> >> >>"
            + " /ColorSpace << /C1 [/Separation /Spot /DeviceRGB 7 0 R] >> /XObject << /I1 8 0 R >> >>";
        string[] contents =
        [
            "BT /F1 20 Tf 10 50 Td (ABBA) Tj ET",
            "q 0 0 100 50 re W n /S1 sh Q",
            "BT /F2 12 Tf 10 50 Td (Hello) Tj ET",
            "q 0 0 100 50 re W n /S2 sh Q",
            "/C1 cs 0.5 scn 10 10 50 50 re f",
            "/Pattern cs /P1 scn 10 10 50 50 re f",
            "q 40 0 0 40 10 10 cm /I1 Do Q",
            "1 0 0 rg 10 10 20 20 re f nonsense 1 2 3 unknown",
            "BT /F1 20 Tf 10 50 Td (CZC) Tj /Nowhere 5 Tf (AB) Tj ET",
        ];
        return PdfPagesFile.Create(
            string.Empty,
            [.. Enumerable.Range(0, pages).Select(page => (string.Create(CultureInfo.InvariantCulture, $"{contents[page % contents.Length]} 0 g {page} 5 5 5 re f"), Resources))],
            ("<< /Type /Font /Subtype /TrueType /BaseFont /ABCDEF+Own /Encoding /WinAnsiEncoding /FirstChar 65 /Widths [200 300 400] /FontDescriptor 4 0 R >>", null),
            ("<< /Type /FontDescriptor /FontName /ABCDEF+Own /Flags 32 /FontFile2 5 0 R >>", null),
            ("<< >>", new TrueTypeFontWriter().Map(3, 1, ('A', 1), ('B', 2), ('C', 3)).Write()),
            ("<< /FunctionType 4 /Domain [0 1] /Range [0 1 0 1 0 1] >>", "{ dup dup 0 div }"u8.ToArray()),
            ("<< /FunctionType 4 /Domain [0 1] /Range [0 1 0 1 0 1] >>", "{ dup 0.5 mul 0.25 }"u8.ToArray()),
            ("<< /Type /XObject /Subtype /Image /Width 2 /Height 2 /BitsPerComponent 8 /ColorSpace [/Separation /Spot /DeviceRGB 7 0 R] >>", [0, 80, 160, 255]));
    }

    private static (byte[] File, string Report) Import(byte[] pdf, int degree, PdfReadOptions? options = null)
    {
        using var presentation = Presentation.Create(new CreateOptions { TimeProvider = new TestClock() });
        PdfImportResult result = PdfImporter.ImportPages(presentation, pdf, (options ?? new PdfReadOptions()) with { MaxDegreeOfParallelism = degree, Fonts = TestFonts.Options });
        using var file = new MemoryStream();
        presentation.Save(file, DocumentFormat.Pptx);
        return (file.ToArray(), result.Report.ToJson());
    }

    [TestMethod]
    [DataRow(PdfImportMode.Editable)]
    [DataRow(PdfImportMode.Picture)]
    [DataRow(PdfImportMode.PictureWithText)]
    [DataRow(PdfImportMode.Auto)]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void SeveralThreads_GiveTheBytesOfOne(PdfImportMode mode)
    {
        byte[] pdf = Mixed(45);
        PdfReadOptions options = new() { Mode = mode, Rasterizer = Conversion.ListRun.CreateRasterizer, RebuildFonts = true };
        (byte[] file, string report) = Import(pdf, 1, options);

        foreach (int degree in new[] { 2, 3, 8, 8 })
        {
            (byte[] parallelFile, string parallelReport) = Import(pdf, degree, options);
            Assert.AreEqual(report, parallelReport, $"degree {degree}");
            Assert.AreSequenceEqual(file, parallelFile, $"degree {degree}");
        }
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void OrderOfTheSelection_IsKept()
    {
        byte[] pdf = Mixed(20);
        PdfReadOptions options = new() { Mode = PdfImportMode.Editable, Pages = PageSelection.Parse("20,3-9,1,3") };

        Assert.AreSequenceEqual(Import(pdf, 1, options).File, Import(pdf, 4, options).File);
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void Limit_FailsAsWithOneThread_AndChangesNothing()
    {
        byte[] pdf = Mixed(20);
        PdfReadOptions options = new() { Mode = PdfImportMode.Editable, Fonts = TestFonts.Options, Limits = PdfImportLimits.Default with { MaxOperatorsPerPage = 5 } };
        string[] outcomes = [.. Enumerable.Range(0, 2).Select(run =>
        {
            using var presentation = Presentation.Create();
            try
            {
                PdfImportResult result = PdfImporter.ImportPages(presentation, pdf, options with { MaxDegreeOfParallelism = run == 0 ? 1 : 6 });
                return result.Report.ToJson();
            }
            catch (ResourceLimitExceededException exception)
            {
                Assert.IsEmpty(presentation.Slides);
                return exception.Message;
            }
        })];

        Assert.AreEqual(outcomes[0], outcomes[1]);
        Assert.AreNotEqual(string.Empty, outcomes[0]);
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void Cancellation_EndsTheThreads()
    {
        byte[] pdf = Mixed(40);
        using var source = new CancellationTokenSource();
        using var presentation = Presentation.Create();
        var progress = new CancelAtFirstPage(source);
        // Outside of the assertion: without the fonts of the corpus the test is inconclusive and does not fail.
        var options = new PdfReadOptions { MaxDegreeOfParallelism = 4, Fonts = TestFonts.Options, Progress = progress };

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => PdfImporter.ImportPages(presentation, pdf, options, source.Token));
        Assert.IsEmpty(presentation.Slides);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void Degree_IsAtLeastOne(int degree)
    {
        using var presentation = Presentation.Create();

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PdfImporter.ImportPages(presentation, Mixed(2), new PdfReadOptions { MaxDegreeOfParallelism = degree }));
    }

    private sealed class CancelAtFirstPage(CancellationTokenSource source) : IProgress<ProgressInfo>
    {
        public void Report(ProgressInfo value)
        {
            if (value.Phase == ProgressPhase.Importing)
            {
                source.Cancel();
            }
        }
    }
}
