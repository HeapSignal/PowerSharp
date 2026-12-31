// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Compression;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formats;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Tests.Images.Compression;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent;

/// <summary>T14.24.01: <c>compressImages</c> with the engine and the image service of this package (spec 14 section 12.3, FR-IMG-664).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-664")]
public sealed class CompressImagesOperationTests
{
    private static readonly ApplyOptions s_services = new() { Layout = RenderingLayoutServices.Default };
    private static readonly RelativeRect s_middle = new(new Ratio(25_000), Ratio.Zero, new Ratio(25_000), Ratio.Zero);

    [TestMethod]
    public void CompressImages_ScalesAndReportsTheBytes()
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Png(800, 400));
        PictureShape frame = deck.Picture(image, 2 * CompressionDeck.Inch, CompressionDeck.Inch);

        ApplyResult result = deck.Presentation.Apply([new CompressImagesOperation { TargetPpi = Ppi("96") }], s_services);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));

        // 96 pixels per inch over 2 by 1 inch.
        PresentationImage smaller = deck.ImageOf(frame);
        Assert.AreEqual((192, 96), (smaller.Info.PixelWidth, smaller.Info.PixelHeight));
        OperationDiagnostic report = result.Operations[0].Diagnostics.Single(static item => item.Code == "PS1424");
        StringAssert.Contains(report.Message, "from " + image.ByteLength.ToString(System.Globalization.CultureInfo.InvariantCulture) + " bytes to " + smaller.ByteLength.ToString(System.Globalization.CultureInfo.InvariantCulture), System.StringComparison.Ordinal);
        Assert.IsTrue(result.Operations[0].Changed.Contains(ElementRef.Of(frame)));
    }

    [TestMethod]
    public void CompressImages_NamesAPictureWhoseCropStays()
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Png(200, 100));
        PictureShape cropped = deck.Picture(image, 100 * CompressionDeck.Px, 100 * CompressionDeck.Px, s_middle);
        _ = deck.Picture(image, 200 * CompressionDeck.Px, 100 * CompressionDeck.Px);

        ApplyResult result = deck.Presentation.Apply([new CompressImagesOperation()], s_services);

        Assert.AreEqual(ElementRef.Of(cropped).ToString(), result.Operations[0].Diagnostics.Single(static item => item.Code == "PS1425").Ref);
        Assert.AreEqual(s_middle, cropped.Fill.SourceRect);
    }

    [TestMethod]
    public void CompressImages_WithAScope_LeavesTheRestAlone()
    {
        using var deck = new CompressionDeck();
        PictureShape first = deck.Picture(deck.Add(CompressionDeck.Png(800, 400)), 2 * CompressionDeck.Inch, CompressionDeck.Inch);
        PictureShape second = deck.Picture(deck.Add(CompressionDeck.Png(801, 400)), 2 * CompressionDeck.Inch, CompressionDeck.Inch);

        ApplyResult result = deck.Presentation.Apply([new CompressImagesOperation { TargetPpi = Ppi("96"), Scope = [ElementRef.Of(first).ToString()] }], s_services);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        Assert.AreEqual(192, deck.ImageOf(first).Info.PixelWidth);
        Assert.AreEqual(801, deck.ImageOf(second).Info.PixelWidth);
    }

    [TestMethod]
    public void CompressImages_ChecksItsParametersAndTheService()
    {
        using var deck = new CompressionDeck();
        _ = deck.Picture(deck.Add(CompressionDeck.Png(80, 40)), CompressionDeck.Inch, CompressionDeck.Inch);
        CompressImagesOperation[] invalid =
        [
            new() { TargetPpi = Ppi("35") },
            new() { TargetPpi = Ppi("1201") },

            new() { JpegQuality = 0 },
            new() { JpegQuality = 101 },
        ];
        foreach (CompressImagesOperation operation in invalid)
        {
            Assert.AreEqual("PSA1412", deck.Presentation.Apply([operation], s_services).Errors[0].Code, operation.ToString());
        }

        Assert.AreEqual("PSA3805", deck.Presentation.Apply([new CompressImagesOperation { TargetPpi = Ppi("\"screen\"") }], s_services).Errors[0].Code);
        Assert.AreEqual("PSA1413", deck.Presentation.Apply([new CompressImagesOperation()], ApplyOptions.Default).Errors[0].Code);
    }

    [TestMethod]
    [Requirement("FR-IMG-137")]
    public void CompressImages_ContentAware_ChoosesTheFormat()
    {
        using var deck = new CompressionDeck();
        using RasterImage photo = ContentClassifierTests.Photo(400, 300);
        using RasterImage screenshot = ContentClassifierTests.Screenshot(400, 300);
        PictureShape photoAsPng = deck.Picture(deck.Add(CompressionDeck.Encode(photo, new PngEncoderOptions())), 4 * CompressionDeck.Inch, 3 * CompressionDeck.Inch);
        PictureShape shotAsJpeg = deck.Picture(deck.Add(CompressionDeck.Encode(screenshot, new JpegEncoderOptions(95))), 4 * CompressionDeck.Inch, 3 * CompressionDeck.Inch);

        // 100 pixels per inch are below the target, so only the content can change an image.
        _ = deck.Presentation.Apply([new CompressImagesOperation()], s_services);
        Assert.AreEqual((ImageFormat.Png, ImageFormat.Jpeg), (deck.ImageOf(photoAsPng).Format, deck.ImageOf(shotAsJpeg).Format));
        Assert.AreEqual(ApplyStatus.Applied, deck.Presentation.Apply([new CompressImagesOperation { ContentAware = true }], s_services with { DryRun = true }).Status);
        Assert.AreEqual((ImageFormat.Png, ImageFormat.Jpeg), (deck.ImageOf(photoAsPng).Format, deck.ImageOf(shotAsJpeg).Format));

        ApplyResult result = deck.Presentation.Apply([new CompressImagesOperation { ContentAware = true }], s_services);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        Assert.AreEqual((ImageFormat.Jpeg, ImageFormat.Png), (deck.ImageOf(photoAsPng).Format, deck.ImageOf(shotAsJpeg).Format));
        Assert.HasCount(2, result.Operations[0].Diagnostics.Where(static item => item.Code == "PS1424"));

        // The view names the new images and their formats.
        string view = deck.Presentation.Describe(new DescribeOptions(DetailLevel.Full)).ToJson();
        StringAssert.Contains(view, "\"image\":\"image:" + deck.ImageOf(photoAsPng).Id.ToShortString(), System.StringComparison.Ordinal);
        StringAssert.Contains(view, "\"format\":\"jpeg\"", System.StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-IMG-137")]
    public void CompressPresentation_HasTheChoiceToo()
    {
        using var deck = new CompressionDeck();
        using RasterImage photo = ContentClassifierTests.Photo(400, 300);
        PictureShape frame = deck.Picture(deck.Add(CompressionDeck.Encode(photo, new PngEncoderOptions())), 4 * CompressionDeck.Inch, 3 * CompressionDeck.Inch);

        ApplyResult result = deck.Presentation.Apply([new CompressPresentationOperation { Images = new ImageCompressionJson { ContentAware = true } }], s_services);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        Assert.AreEqual(ImageFormat.Jpeg, deck.ImageOf(frame).Format);
    }

    [TestMethod]
    public void CompressImages_InADryRun_ChangesNothing()
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Png(800, 400));
        PictureShape frame = deck.Picture(image, 2 * CompressionDeck.Inch, CompressionDeck.Inch);
        _ = deck.Presentation.EnableHistory(new AgentInterface.History.HistoryOptions());

        ApplyResult result = deck.Presentation.Apply([new CompressImagesOperation { TargetPpi = Ppi("96") }], s_services with { DryRun = true });

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        Assert.AreSame(image, deck.ImageOf(frame));
    }

    private static TargetPpiJson Ppi(string json)
    {
        return new TargetPpiJson(System.Text.Json.JsonElement.Parse(json));
    }
}
