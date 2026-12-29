// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Effects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Images;
using PowerSharp.Rendering.Tests.Images.Compression;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Images;

/// <summary>Editing picture corrections (T10.13.02): the main image, the original and the image layer always say the same.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-170")]
public sealed class PictureCorrectionEditorTests
{
    private static readonly ApplyOptions s_services = new() { Layout = RenderingLayoutServices.Default };

    [TestMethod]
    public void Corrections_AreAppliedToTheOriginal_AndSurviveAFile()
    {
        using var deck = new CompressionDeck();
        PresentationImage original = deck.Add(CompressionDeck.Png(40, 20));
        PictureShape frame = Picture(deck, original);

        frame.SetPictureCorrections(new PictureCorrectionValues(Percent(20), Percent(-40), Percent(150), 4700, Percent(50)));
        frame.SetPictureCorrections(new PictureCorrectionValues(Percent(20), Saturation: Percent(150)));

        // The second edit begins with the original again and not with the result of the first.
        using var source = RasterImage.Decode(original.ReadAllBytes().Span, new DecodeOptions());
        using RasterImage saturated = PictureCorrections.AdjustSaturation(source, 1.5);
        using RasterImage expected = PictureCorrections.AdjustBrightnessContrast(saturated, 0.2, 0);
        AssertPixels(expected, deck.ImageOf(frame));

        using var file = new MemoryStream(deck.Save(null, RenderingLayoutServices.Default));
        using (var package = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true))
        {
            using var slide = new StreamReader(package.Entries.Single(static entry => entry.FullName.StartsWith("ppt/slides/slide", StringComparison.Ordinal) && entry.Name.EndsWith(".xml", StringComparison.Ordinal)).Open());
            string xml = slide.ReadToEnd();
            int saturation = xml.IndexOf("saturation sat=\"150000\"", StringComparison.Ordinal);
            Assert.IsGreaterThan(0, saturation, xml);
            Assert.IsGreaterThan(saturation, xml.IndexOf("brightnessContrast bright=\"20000\"", StringComparison.Ordinal), xml);
            Assert.DoesNotContain("colorTemperature", xml);

            // The result of the first edit is not in the file.
            Assert.AreEqual(2, package.Entries.Count(static entry => entry.FullName.StartsWith("ppt/media/", StringComparison.Ordinal)));
        }

        using var loaded = Presentation.Load(file.ToArray());
        PictureShape again = loaded.Slides[0].Shapes.Shapes.OfType<PictureShape>().Single();
        Assert.AreEqual(new PictureCorrectionValues(Percent(20), default, Percent(150)), again.Fill.Blip.GetPictureCorrections());
        AssertPixels(expected, again.Image!.Value.Resolve(loaded));

        // Without corrections the picture is the original again, and nothing is left of the layer.
        again.SetPictureCorrections(new PictureCorrectionValues());
        Assert.IsNull(again.Fill.Blip.ImageLayer);
        CollectionAssert.AreEqual(original.ReadAllBytes().ToArray(), again.Image!.Value.Resolve(loaded).ReadAllBytes().ToArray());
    }

    [TestMethod]
    public void ArtisticEffects_ArePreservedOnly()
    {
        using var deck = new CompressionDeck();
        PresentationImage original = deck.Add(CompressionDeck.Png(40, 20));
        PictureShape frame = Picture(deck, deck.Add(CompressionDeck.Png(41, 20)));
        var blur = new ArtisticEffect(ArtisticEffectKind.Blur, null, 5);
        SetLayer(frame, new ImageLayerInfo(original.Reference, [blur]));
        PictureFill before = frame.Fill;

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => frame.SetPictureCorrections(new PictureCorrectionValues(Percent(10))));
        Assert.AreEqual(before, frame.Fill);

        // A hidden one is not in the pixels; it keeps its place beside the corrections.
        ArtisticEffect hidden = blur with { Visible = false };
        SetLayer(frame, new ImageLayerInfo(original.Reference, [hidden, new SaturationCorrection(Percent(200)), new BrightnessContrastCorrection(Percent(5))]));
        frame.SetPictureCorrections(new PictureCorrectionValues(Percent(10)));
        CollectionAssert.AreEqual(new ImageLayerEffect[] { hidden, new BrightnessContrastCorrection(Percent(10)) }, frame.Fill.Blip.ImageLayer!.Effects.ToArray());
        frame.SetPictureCorrections(new PictureCorrectionValues());
        CollectionAssert.AreEqual(new ImageLayerEffect[] { hidden }, frame.Fill.Blip.ImageLayer!.Effects.ToArray());
        Assert.AreEqual(original.Reference, frame.Fill.Blip.Image);
    }

    [TestMethod]
    public void WhatCannotBeCorrected_Throws()
    {
        using var deck = new CompressionDeck();
        PictureShape frame = Picture(deck, deck.Add(CompressionDeck.Png(40, 20)));
        var some = new PictureCorrectionValues(Percent(10));

        _ = Assert.ThrowsExactly<Primitives.Diagnostics.FeatureNotSupportedException>(() => frame.SetPictureCorrections(some, LayoutServices.None));
        foreach (PictureCorrectionValues invalid in new PictureCorrectionValues[] { new(Percent(101)), new(default, Percent(-101)), new(Saturation: Percent(401)), new(Temperature: 1499), new(Sharpness: Percent(-101)) })
        {
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.SetPictureCorrections(invalid));
        }

        // The pixels have corrections already, and nobody knows what they were before.
        SetLayer(frame, new ImageLayerInfo(null, [new SaturationCorrection(Percent(200))]));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => frame.SetPictureCorrections(some));
    }

    [TestMethod]
    public void TheOperation_KeepsWhatItDoesNotName()
    {
        using var deck = new CompressionDeck();
        PresentationImage original = deck.Add(CompressionDeck.Png(40, 20));
        PictureShape frame = Picture(deck, original);
        string target = ElementRef.Of(frame).ToString();

        ApplyResult result = deck.Presentation.Apply(
            [new SetPictureCorrectionsOperation { Target = target, Brightness = 10, Temperature = 5000 }, new SetPictureCorrectionsOperation { Target = target, Brightness = 0, Sharpness = -25 }], s_services);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        Assert.AreEqual(new PictureCorrectionValues(Temperature: 5000, Sharpness: Percent(-25)), frame.Fill.Blip.GetPictureCorrections());
        Assert.AreEqual(original.Reference, frame.Fill.Blip.ImageLayer!.Original);

        Assert.AreEqual("PSA3806", Error(new SetPictureCorrectionsOperation { Target = target, Saturation = 401 }));
        SetLayer(frame, new ImageLayerInfo(original.Reference, [new ArtisticEffect(ArtisticEffectKind.Cutout)]));
        Assert.AreEqual("PSA1009", Error(new SetPictureCorrectionsOperation { Target = target, Contrast = 10 }));

        string Error(DeckOperation operation)
        {
            return deck.Presentation.Apply([operation], s_services).Errors.Single().Code;
        }
    }

    private static PictureShape Picture(CompressionDeck deck, PresentationImage image)
    {
        return deck.Picture(image, CompressionDeck.Inch, CompressionDeck.Inch);
    }

    private static void SetLayer(PictureShape frame, ImageLayerInfo layer)
    {
        frame.Fill = frame.Fill with { Blip = frame.Fill.Blip with { ImageLayer = layer } };
    }

    private static Ratio Percent(int value)
    {
        return new Ratio(value * 1_000);
    }

    private static void AssertPixels(RasterImage expected, PresentationImage actual)
    {
        using var image = RasterImage.Decode(actual.ReadAllBytes().Span, new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
        Assert.AreEqual((expected.Width, expected.Height), (image.Width, image.Height));
        for (int y = 0; y < image.Height; y++)
        {
            Assert.IsTrue(expected.GetRowSpan(y)[..(4 * image.Width)].SequenceEqual(image.GetRowSpan(y)[..(4 * image.Width)]), $"row {y}");
        }
    }
}
