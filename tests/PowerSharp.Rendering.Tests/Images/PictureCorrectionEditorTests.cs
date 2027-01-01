// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Effects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Imaging;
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
    // 20 by 16 pixels with an alpha channel, made by the encoder of the tests of PowerSharp.Imaging.
    private const string JpegXr =
        "SUm8AQgAAAAFAAG8AQAQAAAASgAAAIC8BAABAAAAFAAAAIG8BAABAAAAEAAAAMC8BAABAAAAWgAAAMG8BAABAAAAwQMAAAAAAAAkw91vA07+S7GFPXd2jckPV01QSE9UTwARAcFxABMAD2AAgCgCgC"
        + "AAgKAoCAAEb/8AAQAAAQCMzJEv4EwhABoZDjyTlyMoSU5Q/q4S8BgcQC2AAGfxu4SABAMRDIUQvADBC4yjIP0ZR6jEPZfnEiONyNHoPHggwZeewfNjxqfjKB88EY3o09Hj2TzwRB2nTY4dIfDLy5v8"
        + "Zfkn7iowQtB89lHdj8Mveb/GKOEYfGIIokZB8TI2JGcVOjRImd+GU3OF/DKNk4I7NGcVDcGiRMC88GcqajhOjYcDbfHU0DiDcQXRliPRFnkvNz8jxF+RWPmN8QbiC7joR4jEuebnRHgiy3dhgQ7IzT"
        + "vYYEO0y1jjwkYoij40fEQSVHTd7RmIgpgRyZiz04EcmUurFGjRiEaS80xB1GUtz1cCOHD1Gj/jc48Y08vQzUQgjXYJkGu42iORgbzjcQ+Ice8vcdRHImX7hsNojkVvcMDP4Zv8IYCO8yiUxx8SI4xR"
        + "8aJHhRMbTFtFxmz90wM6ZhNMBHDTKWcmOOoimJwFiDqLjLivseIYsLvx3AcEiEFCAPrBhAPHDrpsqiIMY0jsOnIdKYI8EcaSLKi4nyNIvCmIgxu019iLDF/xsC2RFykR4I045IL3YR4iywQQMrM0Jw"
        + "gcsRmZTQhTJGajOLChEh2biEWP+YmCNBtghA018ZuCCBdyM2dO5E0/GeETBtNy+j1GaESJNjHfrI5cDCEQhiKHQkhYoggYxgyAMQlKBAEGylCzCGAx6cqTCAyFGF/K9ZsaGoM+zPtfG+TEusFILHo4"
        + "+oJv5R1YX0lZ1JG+0oxs81TzHhwgEyzX5PCd4LptwbBm/RxwCb6ePQZYGf0er0wOxA9HHGALNr8QdNV7fT3d8F2iV5aV2mmk6rvoLA8nA4gA/wMIAJNigalCHPigb1XWmTgYGAZa7dRzD6k2LAy6FT"
        + "NxYsTvXAqN54RCFgjeGMOBbxR/HQE9XiQy9gKMbDo8KfFNnVYIFGxR5aAL1josMgkSNGiRqr5Fk4GlC2/v0ZcgS3IuBUcWGdFgZZgX8P3QU8p4l5QLU+LA2aiVpVTTILRT3GqzwiQ1B8Zsekym6Niw"
        + "fGxXqNiQ2fqrIrY7Qui4p06iAlKqTDu8JlrFoyChokaJGqgMSSkMWFgRGAUFDMFgAQ/cAN3AwCSEwa8UZaKbJI+knMLZ1ErQySXfCADH15Mm14bEn7pJTCy5JG0piyH0ZCCNIejNQxjenhQE4LzKvx"
        + "PIK+UnmRrK79DFIgIsh1c1DoxDwxlU1GsfPIO8SdVzVifkzQLdPw==";

    private static readonly ApplyOptions s_services = new() { Layout = RenderingLayoutServices.Default };

    [TestMethod]
    [Requirement("FR-AIX-110")]
    public void TheFullView_HasTheCorrectionsInTheUnitsOfTheOperation()
    {
        using var deck = new CompressionDeck();
        PictureShape frame = Picture(deck, deck.Add(CompressionDeck.Png(40, 20)));
        string target = ElementRef.Of(frame).ToString();
        string View()
        {
            return deck.Presentation.Describe(new DescribeOptions(DetailLevel.Full, IncludeHidden: true)).Deck.ToString()!;
        }

        Assert.DoesNotContain("pictureCorrections", View());
        ApplyResult result = new OperationEngine(OperationRegistry.Core).Apply(
            deck.Presentation,
            RequestReader.Read($$"""{ "ops": [ { "op": "setPictureCorrections", "target": "{{target}}", "brightness": 20, "contrast": -40, "saturation": 150, "temperature": 4700, "sharpness": 50 } ] }""", OperationRegistry.Core, null).Request!.Operations,
            s_services);

        Assert.IsEmpty(result.Errors, string.Join("; ", result.Errors));
        Assert.Contains("\"pictureCorrections\":{\"brightness\":20,\"contrast\":-40,\"saturation\":150,\"temperature\":4700,\"sharpness\":50}", View());
    }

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

            // PowerPoint takes the original of a layer as HD Photo only, with the relationship type of that.
            using var links = new StreamReader(package.Entries.Single(static entry => entry.Name == "slide1.xml.rels").Open());
            Assert.Contains("office/2007/relationships/hdphoto\" Target=\"../media/", links.ReadToEnd());
            Assert.AreEqual(1, package.Entries.Count(static entry => entry.Name.EndsWith(".wdp", StringComparison.Ordinal)));
        }

        using var loaded = Presentation.Load(file.ToArray());
        PictureShape again = loaded.Slides[0].Shapes.Shapes.OfType<PictureShape>().Single();
        Assert.AreEqual(new PictureCorrectionValues(Percent(20), default, Percent(150)), again.Fill.Blip.GetPictureCorrections());
        AssertPixels(expected, again.Image!.Value.Resolve(loaded));

        // Without corrections the picture has the pixels of the original again, and nothing is left of the layer.
        again.SetPictureCorrections(new PictureCorrectionValues());
        Assert.IsNull(again.Fill.Blip.ImageLayer);
        Assert.AreEqual(ImageFormat.Png, again.Image!.Value.Resolve(loaded).Format);
        using var pixels = RasterImage.Decode(original.ReadAllBytes().Span, new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
        AssertPixels(pixels, again.Image!.Value.Resolve(loaded));
    }

    [TestMethod]
    [Requirement("FR-IMG-384")]
    public void AnOriginalInJpegXr_IsCorrected_AndStaysInTheLayerOnly()
    {
        using var deck = new CompressionDeck();
        PresentationImage original = deck.Add(Convert.FromBase64String(JpegXr));
        PictureShape frame = Picture(deck, deck.Add(CompressionDeck.Png(20, 16)));
        SetLayer(frame, new ImageLayerInfo(original.Reference, [new SaturationCorrection(Percent(200))]));
        using var source = RasterImage.Decode(original.ReadAllBytes().Span, new DecodeOptions());

        ApplyResult result = deck.Presentation.Apply([new SetPictureCorrectionsOperation { Target = ElementRef.Of(frame).ToString(), Saturation = 150 }], s_services);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        using RasterImage expected = PictureCorrections.AdjustSaturation(source, 1.5);
        AssertPixels(expected, deck.ImageOf(frame));
        Assert.AreEqual(original.Reference, frame.Fill.Blip.ImageLayer!.Original);

        // Without corrections the picture has the pixels of the original, but not its format, which few viewers show.
        frame.SetPictureCorrections(new PictureCorrectionValues());
        Assert.IsNull(frame.Fill.Blip.ImageLayer);
        Assert.AreEqual(ImageFormat.Png, deck.ImageOf(frame).Format);
        AssertPixels(source, deck.ImageOf(frame));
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
        using var source = RasterImage.Decode(original.ReadAllBytes().Span, new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
        AssertPixels(source, deck.ImageOf(frame));
    }

    [TestMethod]
    [Requirement("FR-FMT-054")]
    public void TheOriginal_IsStoredAsHdPhoto_AndAPhotographStaysAJpegImage()
    {
        using var deck = new CompressionDeck();
        PresentationImage png = deck.Add(CompressionDeck.Png(40, 20));
        using var pixels = RasterImage.Decode(png.ReadAllBytes().Span, new DecodeOptions());
        using var jpeg = new MemoryStream();
        pixels.Encode(jpeg, new JpegEncoderOptions(90));
        PresentationImage original = deck.Add(jpeg.ToArray());
        PictureShape frame = Picture(deck, original);

        foreach (int brightness in (int[])[10, 20, 0])
        {
            frame.SetPictureCorrections(new PictureCorrectionValues(Percent(brightness)));
            Assert.AreEqual(ImageFormat.Jpeg, deck.ImageOf(frame).Format);
            if (brightness != 0)
            {
                PresentationImage layer = frame.Fill.Blip.ImageLayer!.Original!.Value.Resolve(deck.Presentation);
                Assert.AreEqual(ImageFormat.JpegXr, layer.Format);
                using var expected = RasterImage.Decode(original.ReadAllBytes().Span, new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
                AssertPixels(expected, layer);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-FMT-054")]
    public void AnOriginalReplacedByAnotherFormat_LeavesNoLayer()
    {
        using var deck = new CompressionDeck();
        PresentationImage original = deck.Add(Convert.FromBase64String(JpegXr));
        PictureShape frame = Picture(deck, deck.Add(CompressionDeck.Png(20, 16)));
        SetLayer(frame, new ImageLayerInfo(original.Reference, [new SaturationCorrection(Percent(200))]));

        deck.Presentation.Images.ReplaceEverywhere(original, deck.Add(CompressionDeck.Png(21, 16)));

        Assert.IsNull(frame.Fill.Blip.ImageLayer, "PowerPoint removes a layer whose original is not HD Photo.");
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
        PresentationImage layer = frame.Fill.Blip.ImageLayer!.Original!.Value.Resolve(deck.Presentation);
        using var source = RasterImage.Decode(original.ReadAllBytes().Span, new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
        Assert.AreEqual(ImageFormat.JpegXr, layer.Format);
        AssertPixels(source, layer);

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
