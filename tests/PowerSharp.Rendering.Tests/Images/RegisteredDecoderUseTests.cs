// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Caching;
using PowerSharp.Rendering.Images;
using PowerSharp.Rendering.Lint;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Images.Compression;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Images;

/// <summary>A decoder that an application registers is used wherever a picture of a presentation is decoded, and without one the picture stays as it is (T14.31.01, FR-IMG-386).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-386")]
public sealed class RegisteredDecoderUseTests
{
    private static readonly byte[] s_file = TestPictureDecoder.File(200, 30, 40);
    private static readonly ApplyOptions s_services = new() { Layout = RenderingLayoutServices.Default };

    [TestMethod]
    public void Draw_WithADecoder_ShowsThePicture()
    {
        using CompressionDeck deck = Deck(s_file, registered: true);

        (byte[] pixel, string[] codes) = Draw(deck.Presentation);

        Assert.AreSequenceEqual<byte>([200, 30, 40], pixel);
        Assert.IsEmpty(codes);
    }

    [TestMethod]
    public void Draw_WithoutADecoder_ShowsThePlaceholderAndKeepsTheBytes()
    {
        using CompressionDeck deck = Deck(s_file, registered: false);

        (byte[] pixel, string[] codes) = Draw(deck.Presentation);
        using Presentation saved = Reload(deck, new LoadOptions());

        Assert.AreNotEqual(200, pixel[0]);
        Assert.Contains("PS1404", codes);
        Assert.IsTrue(CodeCatalog.TryGet(DiagnosticCode.Parse("PS1404"), out CodeInfo? info));
        Assert.Contains("ImageDecoderSet", info.Remediation!);
        Assert.AreSequenceEqual(s_file, saved.Images.Single().ReadAllBytes().ToArray());
    }

    [TestMethod]
    public void Load_WithTheOption_GivesThePresentationTheDecoders()
    {
        using CompressionDeck deck = Deck(s_file, registered: false);
        var set = new ImageDecoderSet(new TestPictureDecoder());

        using Presentation loaded = Reload(deck, new LoadOptions { ImageDecoders = set });

        Assert.AreSame(set, loaded.ImageDecoders);
        Assert.AreSequenceEqual<byte>([200, 30, 40], Draw(loaded).Pixel);
    }

    [TestMethod]
    public void Draw_WithAnotherImplementation_IsRefused()
    {
        using CompressionDeck deck = Deck(s_file, registered: false);
        deck.Presentation.ImageDecoders = new OtherDecoders();

        Assert.ThrowsExactly<ArgumentException>(() => Draw(deck.Presentation));
    }

    [TestMethod]
    public void Draw_PictureInAnSvgPicture_UsesTheDecoder()
    {
        byte[] svg = Encoding.UTF8.GetBytes(
            "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"16\" height=\"16\"><image width=\"16\" height=\"16\" href=\"data:image/jxl;base64," + Convert.ToBase64String(s_file) + "\"/></svg>");
        using CompressionDeck deck = Deck(svg, registered: true);

        Assert.AreSequenceEqual<byte>([200, 30, 40], Draw(deck.Presentation).Pixel);
    }

    [TestMethod]
    public void Draw_WithAStore_NeverGivesAPageOfOtherDecoders()
    {
        using CompressionDeck deck = Deck(s_file, registered: false);
        var store = new MemoryRenderCacheStore();

        byte[] without = Draw(deck.Presentation, store).Pixel;
        deck.Presentation.ImageDecoders = new ImageDecoderSet(new TestPictureDecoder());
        byte[] with = Draw(deck.Presentation, store).Pixel;
        deck.Presentation.ImageDecoders = null;
        byte[] again = Draw(deck.Presentation, store).Pixel;

        Assert.AreSequenceEqual<byte>([200, 30, 40], with);
        Assert.AreSequenceEqual(without, again);
        Assert.AreNotEqual(200, without[0]);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Add_WithTranscoding_ConvertsWhatCanBeDecoded(bool registered)
    {
        using var deck = new CompressionDeck();
        deck.Presentation.ImageDecoders = registered ? new ImageDecoderSet(new TestPictureDecoder()) : null;

        PresentationImage image = deck.Presentation.Images.Add(s_file, new AddImageOptions { Transcoder = RenderingLayoutServices.Default.ImageTranscoder });

        if (!registered)
        {
            Assert.AreEqual(ImageFormat.JpegXl, image.Format);
            Assert.AreSequenceEqual(s_file, image.ReadAllBytes().ToArray());
            return;
        }

        Assert.IsTrue(image.Format is ImageFormat.Png or ImageFormat.Jpeg, image.Format.ToString());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void CompressImages_ConvertsWhatCanBeDecoded(bool registered)
    {
        using CompressionDeck deck = Deck(s_file, registered);

        ApplyResult result = deck.Presentation.Apply([new CompressImagesOperation()], s_services);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        ImageFormat format = deck.Slide.Shapes.Shapes.OfType<PictureShape>().Single().Image!.Value.Resolve(deck.Presentation).Format;
        Assert.AreEqual(!registered, format == ImageFormat.JpegXl);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Validate_OfThePictureOperations_UsesTheDecodersOfThePresentation(bool registered)
    {
        using CompressionDeck deck = Deck(s_file, registered);
        IImageProcessingService service = RenderingLayoutServices.Default.Images!.For(deck.Presentation);

        if (registered)
        {
            Assert.AreEqual(ImageFormat.JpegXl, service.ValidateDecodable(s_file, default).Format);
            return;
        }

        Assert.AreEqual("PS1404", Assert.ThrowsExactly<ImageDecodeException>(() => service.ValidateDecodable(s_file, default)).Code.ToString());
    }

    [TestMethod]
    public void DominantColors_AreReadWithTheDecoder()
    {
        using CompressionDeck deck = Deck(s_file, registered: true);

        Assert.AreEqual(200, deck.Presentation.Images.Single().GetDominantColors(1).Single().Color.R);
    }

    [TestMethod]
    public void Lint_UndecodablePicture_IsFoundUntilADecoderIsRegistered()
    {
        using CompressionDeck deck = Deck(s_file, registered: false);

        Assert.HasCount(1, Undecodable(deck));
        deck.Presentation.ImageDecoders = new ImageDecoderSet(new TestPictureDecoder());
        Assert.IsEmpty(Undecodable(deck));
        deck.Presentation.ImageDecoders = null;
        Assert.HasCount(1, Undecodable(deck));
    }

    [TestMethod]
    public void Lint_CopyOfAPicture_IsFoundOnceADecoderIsRegistered()
    {
        using CompressionDeck deck = Deck(TestPictureDecoder.File(200, 30, 40), registered: false);
        _ = deck.Picture(deck.Add(TestPictureDecoder.File(200, 30, 41)), CompressionDeck.Inch, CompressionDeck.Inch);

        Assert.IsEmpty(Findings(deck, "PSL1408"));
        deck.Presentation.ImageDecoders = new ImageDecoderSet(new TestPictureDecoder());
        Assert.HasCount(1, Findings(deck, "PSL1408"));
    }

    private static CompressionDeck Deck(byte[] picture, bool registered)
    {
        var deck = new CompressionDeck();
        deck.Presentation.ImageDecoders = registered ? new ImageDecoderSet(new TestPictureDecoder()) : null;
        _ = deck.Picture(deck.Add(picture), 4 * CompressionDeck.Inch, 4 * CompressionDeck.Inch);
        return deck;
    }

    private static Presentation Reload(CompressionDeck deck, LoadOptions options)
    {
        return Presentation.Load(deck.Save(compression: null, RenderingLayoutServices.Default), options);
    }

    // The color in the middle of the picture, and what was reported.
    private static (byte[] Pixel, string[] Codes) Draw(Presentation presentation, IRenderCacheStore? store = null)
    {
        var sink = new CollectingDiagnosticsSink();
        using RenderedImage image = presentation.Slides[0].RenderToImage(new RasterOptions { Dpi = 24 }, new RenderOptions { Diagnostics = sink, Cache = store });
        using var pixels = RasterImage.Decode(image.Encode().Span, new DecodeOptions { PreferredFormat = PixelFormat.Rgb24 });
        return (pixels.GetRowSpan(42).Slice(42 * 3, 3).ToArray(), [.. sink.Diagnostics.Select(static item => item.Code.ToString())]);
    }

    private static List<LintFinding> Undecodable(CompressionDeck deck)
    {
        return Findings(deck, "PSL1406");
    }

    private static List<LintFinding> Findings(CompressionDeck deck, string rule)
    {
        LintRuleRegistry registry = new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule()).Build();
        return [.. new DeckLinter(registry).Lint(deck.Presentation).Findings.Where(finding => finding.RuleId == rule)];
    }

    private sealed class OtherDecoders : IImageDecoders
    {
        public bool CanDecode(ImageFormat format)
        {
            return true;
        }
    }
}
