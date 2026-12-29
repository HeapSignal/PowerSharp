// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp.Conformance.Import;
using PowerSharp.Import.Pdf.Tests.Conversion;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Import.Pdf.Tests.Visual;

/// <summary>
/// The slides that are made of the files of <c>corpus/pdf/import</c>, next to what the external renderer of the corpus shows of the pages (T31.29.03, T31.15.06). The gates are the medians of
/// TR-IMP-007; the output has the median of each category. Both sides are drawn at 150 DPI, the resolution at which the export is compared with other viewers and the default of the page pictures. The
/// editable slides take the fonts of the file with them, because the test fonts do not have them, and a page in another typeface cannot look the same.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-IMP-007")]
public sealed class PdfEditableVisualTests
{
    private const int Dpi = 150;

    public required TestContext TestContext { get; set; }

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void EditableSlides_LookLikeTheReference()
    {
        Check(new PdfReadOptions { Mode = PdfImportMode.Editable, RebuildFonts = true }, 0.90);
    }

    [TestMethod]
    [Requirement("RR-IMP-001")]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void PictureSlides_LookLikeTheReference()
    {
        Check(new PdfReadOptions { Mode = PdfImportMode.Picture, Rasterizer = ListRun.CreateRasterizer, Picture = new PagePictureOptions(Dpi) }, 0.98);
    }

    private void Check(PdfReadOptions options, double least)
    {
        List<(string Category, string Page, double Ssim)> scores = [];
        foreach (CorpusPdf file in PdfImportCorpus.Files)
        {
            using var presentation = Presentation.Create();
            PdfImportResult result = file.Import(presentation, options);
            Assert.HasCount(file.Pages.Count, result.Slides, file.Name);
            for (int i = 0; i < file.Pages.Count; i++)
            {
                TestContext.CancellationToken.ThrowIfCancellationRequested();
                RgbaImage theirs = TestPng.Read(PdfImportCorpus.Read(file.Pages[i].Render));
                using RenderedImage image = result.Slides[i].RenderToImage(new RasterOptions { Dpi = Dpi }, new RenderOptions { Fonts = TestFonts.Options });
                RgbaImage ours = TestPng.Read(image.Encode().Span).Over(255);

                Assert.AreEqual((theirs.Width, theirs.Height), (ours.Width, ours.Height), file.Name);
                scores.Add((file.Category, string.Create(CultureInfo.InvariantCulture, $"{file.Name} {i + 1}"), ImageComparer.Compare(theirs, ours).Ssim));
            }
        }

        foreach ((_, string page, double ssim) in scores)
        {
            TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{ssim:F4} {page}"));
        }

        foreach (IGrouping<string, double> category in scores.GroupBy(static score => score.Category, static score => score.Ssim))
        {
            TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{category.Key}: {category.Count()} pages, median {Thresholds.Median(category):F4}, least {category.Min():F4}"));
        }

        double median = Thresholds.Median(scores.Select(static score => score.Ssim));
        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"All: {scores.Count} pages, median {median:F4}"));
        Assert.IsGreaterThanOrEqualTo(least, median);
    }
}
