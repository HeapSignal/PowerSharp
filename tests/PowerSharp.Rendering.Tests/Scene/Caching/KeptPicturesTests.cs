// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Images.Compression;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Scene.Caching;

/// <summary>A picture that several sessions draw is not decoded each time, and nobody can tell from the pixels (NFR-NAT-001).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class KeptPicturesTests
{
    // More renders than the garbage collector can spoil: it may take the pixels between two of them.
    private const int Rounds = 50;

    private static readonly RasterOptions s_size = new() { Dpi = 96 };

    [TestMethod]
    public void TheSamePicture_IsNotDecodedForEachRender()
    {
        (CompressionDeck deck, TestPictureDecoder decoder) = Deck();
        using (deck)
        {
            byte[] first = Draw(deck);
            byte[] second = Draw(deck);
            Assert.AreEqual(2, decoder.Calls, "A picture that is drawn once is not kept.");
            Assert.AreSequenceEqual(first, second);

            int renders = 2;
            for (; renders < Rounds && decoder.Calls == renders; renders++)
            {
                Assert.AreSequenceEqual(first, Draw(deck));
            }

            Assert.IsLessThan(renders, decoder.Calls);
            Assert.IsGreaterThan(0, KeptPictures.For(deck.Presentation).Reuses);
        }
    }

    [TestMethod]
    public void AnotherPictureOrDecoder_IsDecoded()
    {
        (CompressionDeck deck, _) = Deck();
        using (deck)
        {
            byte[] first = Repeat(deck);
            var other = new TestPictureDecoder();
            deck.Presentation.ImageDecoders = new ImageDecoderSet(other);
            Assert.AreSequenceEqual(first, Draw(deck));
            Assert.AreEqual(1, other.Calls);

            _ = deck.Picture(deck.Add(TestPictureDecoder.File(1, 2, 3, side: 256)), 4 * CompressionDeck.Inch, 4 * CompressionDeck.Inch);
            Assert.IsFalse(first.AsSpan().SequenceEqual(Draw(deck)));
        }
    }

    [TestMethod]
    public void WithASink_EveryRenderDecodes()
    {
        (CompressionDeck deck, TestPictureDecoder decoder) = Deck();
        using (deck)
        {
            _ = Repeat(deck);
            int before = decoder.Calls;
            for (int i = 0; i < 3; i++)
            {
                _ = Draw(deck, new RenderOptions { Diagnostics = new CollectingDiagnosticsSink() });
            }

            Assert.AreEqual(before + 3, decoder.Calls);
        }
    }

    [TestMethod]
    public void AfterClear_ThePictureIsDecodedAgain()
    {
        (CompressionDeck deck, TestPictureDecoder decoder) = Deck();
        using (deck)
        {
            _ = Repeat(deck);
            int before = decoder.Calls;
            KeptPictures.For(deck.Presentation).Clear();
            _ = Draw(deck);
            Assert.AreEqual(before + 1, decoder.Calls);
        }
    }

    private static byte[] Repeat(CompressionDeck deck)
    {
        _ = Draw(deck);
        _ = Draw(deck);
        return Draw(deck);
    }

    private static (CompressionDeck Deck, TestPictureDecoder Decoder) Deck()
    {
        var deck = new CompressionDeck();
        var decoder = new TestPictureDecoder();
        deck.Presentation.ImageDecoders = new ImageDecoderSet(decoder);
        _ = deck.Picture(deck.Add(TestPictureDecoder.File(200, 30, 40, side: 256)), 4 * CompressionDeck.Inch, 4 * CompressionDeck.Inch);
        return (deck, decoder);
    }

    private static byte[] Draw(CompressionDeck deck, RenderOptions? options = null)
    {
        using RenderedImage image = deck.Slide.RenderToImage(s_size, options);
        byte[] pixels = new byte[image.Width * image.Height * 4];
        for (int y = 0; y < image.Height; y++)
        {
            image.Pixels.GetRowSpan(y).CopyTo(pixels.AsSpan(y * image.Width * 4));
        }

        return pixels;
    }
}
