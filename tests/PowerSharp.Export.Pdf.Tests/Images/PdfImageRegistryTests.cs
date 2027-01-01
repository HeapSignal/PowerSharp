// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Pdf.Images;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Images;

[TestClass]
public sealed class PdfImageRegistryTests
{
    [TestMethod]
    [Requirement("FR-PDF-140")]
    [Requirement("FR-PDF-141")]
    public void SameImageOnThreePages_IsStoredOnce_AtTheLargestSizeOfItsUses()
    {
        using var pictures = new PictureDeck();
        ImageResource image = pictures.Png(400, 200, static (x, y) => ((byte)x, (byte)y, 128, 255));

        // 36 x 18, 72 x 36 and 144 x 72 points at 72 dpi: the largest use needs 144 x 72 pixels.
        byte[] file = pictures.Export(72f, image, new Matrix3x2(36, 0, 0, 18, 0, 0), new Matrix3x2(144, 0, 0, 72, 0, 0), new Matrix3x2(72, 0, 0, 36, 0, 0));

        string text = TestDeck.ExportedPdfText(file);
        Assert.HasCount(1, Regex.Matches(text, "/Subtype/Image"));
        Assert.Contains("/Width 144/Height 72/", text);
        ReachabilityCheck.AssertAllReachable(file);
    }

    [TestMethod]
    [Requirement("FR-PDF-142")]
    [Requirement("FR-PDF-143")]
    public void Jpeg_IsPassedThroughByteForByte_AndNeverDecoded()
    {
        using var pictures = new PictureDeck();
        byte[] jpeg = PictureDeck.Encode(64, 32, static (x, y) => ((byte)(4 * x), (byte)(8 * y), 0, 255), new Imaging.JpegEncoderOptions(90));
        ImageResource image = pictures.Add(jpeg, ImageFormat.Jpeg, 64, 32);
        pictures.Decoding = false;

        byte[] file = pictures.Export(300f, image, new Matrix3x2(64, 0, 0, 32, 0, 0));

        (int _, string dictionary, byte[] data) = ExportedPdf.TopLevelStreams(file).Single(static s => s.Dictionary.Contains("/Subtype/Image", StringComparison.Ordinal));
        Assert.Contains("/Width 64/Height 32/ColorSpace/DeviceRGB/BitsPerComponent 8", dictionary);
        Assert.Contains("/Filter/DCTDecode", dictionary);
        CollectionAssert.AreEqual(jpeg, data);
    }

    /// <summary>An opaque picture that is scaled down is a JPEG image again, in one component when it has only grays.</summary>
    [TestMethod]
    [Requirement("FR-PDF-143")]
    [DataRow(false, "DeviceRGB")]
    [DataRow(true, "DeviceGray")]
    public void ScaledJpeg_IsEncodedAgain_InTheSpaceOfItsPixels(bool isGray, string space)
    {
        using var pictures = new PictureDeck();
        byte[] jpeg = PictureDeck.Encode(64, 32, (x, y) => ((byte)(4 * x), (byte)(isGray ? 4 * x : 8 * y), (byte)(isGray ? 4 * x : 0), 255), new Imaging.JpegEncoderOptions(90));
        ImageResource image = pictures.Add(jpeg, ImageFormat.Jpeg, 64, 32);

        byte[] file = pictures.Export(72f, image, new Matrix3x2(16, 0, 0, 8, 0, 0));

        (int _, string dictionary, byte[] data) = ExportedPdf.TopLevelStreams(file).Single(static s => s.Dictionary.Contains("/Subtype/Image", StringComparison.Ordinal));
        Assert.Contains($"/Width 16/Height 8/ColorSpace/{space}/BitsPerComponent 8", dictionary);
        Assert.Contains("/Filter/DCTDecode", dictionary);
        Assert.IsLessThan(jpeg.Length, data.Length);
    }

    /// <summary>Readers take the samples of a DCTDecode stream as they are: without the profile, photos of phones would be pale.</summary>
    [TestMethod]
    [Requirement("FR-PDF-082")]
    [Requirement("FR-PDF-085")]
    public void JpegWithAProfile_IsPassedThroughInTheSpaceOfTheProfile()
    {
        using var pictures = new PictureDeck();
        ImageResource first = pictures.Add(WithProfile(Photo(30), 2), ImageFormat.Jpeg, 64, 32);
        ImageResource second = pictures.Add(WithProfile(Photo(60), 2), ImageFormat.Jpeg, 64, 32);
        pictures.Decoding = false;

        byte[] file = PictureDeck.ExportTogether(pictures.Settings(300f), first, second);

        string text = TestDeck.ExportedPdfText(file);
        string space = Regex.Match(text, @"(\d+) 0 obj\n\[/ICCBased \d+ 0 R\]").Groups[1].Value;
        Assert.HasCount(2, Regex.Matches(text, "/ColorSpace " + space + " 0 R/BitsPerComponent 8/Interpolate true/Filter/DCTDecode"));
        Assert.HasCount(1, Regex.Matches(text, "/N 3/Alternate/DeviceRGB"));
        ReachabilityCheck.AssertAllReachable(file);
    }

    [TestMethod]
    [Requirement("FR-PDF-082")]
    [DataRow(2, "/Filter/DCTDecode", 1)]
    [DataRow(4, "/ColorSpace/DeviceRGB", 0)]
    public void PdfA1_PassesOnlyProfilesOfVersion2Through(int version, string expected, int profiles)
    {
        using var pictures = new PictureDeck();
        ImageResource image = pictures.Add(WithProfile(Photo(30), (byte)version), ImageFormat.Jpeg, 64, 32);

        byte[] file = PictureDeck.ExportTogether(pictures.Settings(72f) with { MinorVersion = 4, Xmp = new Pdf.Metadata.XmpMetadata { Identification = new Pdf.Metadata.XmpIdentification { PdfAPart = 1, PdfAConformance = "B" } } }, image);

        string text = TestDeck.ExportedPdfText(file);
        Assert.Contains(expected, text);
        Assert.HasCount(profiles, Regex.Matches(text, "/ICCBased"));
    }

    [TestMethod]
    [Requirement("FR-PDF-045")]
    [Requirement("FR-PDF-148")]
    public void ProfileOfAPictureThatIsEncodedAgain_IsNotInTheFile()
    {
        using var pictures = new PictureDeck();
        byte[] flat = PictureDeck.Encode(64, 32, static (_, _) => (200, 40, 40, 255), new Imaging.JpegEncoderOptions(90));
        ImageResource image = pictures.Add(WithProfile(flat, 2), ImageFormat.Jpeg, 64, 32);

        byte[] file = PictureDeck.ExportTogether(pictures.Settings(300f, new PdfImageSettings { Compression = PdfImageCompression.Smallest }), image);

        Assert.DoesNotContain("/ICCBased", TestDeck.ExportedPdfText(file));
        ReachabilityCheck.AssertAllReachable(file);
    }

    [TestMethod]
    [Requirement("FR-SCN-364")]
    [DataRow(true, 0)]
    [DataRow(false, 1)]
    public void JpegThatAsksToBeTurned_IsPassedThroughOnlyWithoutOrientation(bool applyOrientation, int passed)
    {
        using var pictures = new PictureDeck();

        // An Exif segment with the orientation 3, which keeps the width and the height.
        byte[] exif = [.. "Exif\0\0II*\0"u8, 8, 0, 0, 0, 1, 0, 0x12, 1, 3, 0, 1, 0, 0, 0, 3, 0, 0, 0, 0, 0, 0, 0];
        ImageResource image = pictures.Add(WithSegment(Photo(30), 0xE1, exif), ImageFormat.Jpeg, 64, 32);

        byte[] file = PictureDeck.ExportTogether(pictures.Settings(300f, new PdfImageSettings { ApplyOrientation = applyOrientation, Compression = PdfImageCompression.Lossless }), image);

        Assert.HasCount(passed, Regex.Matches(TestDeck.ExportedPdfText(file), "/DCTDecode"));
    }

    [TestMethod]
    [Requirement("FR-PDF-144")]
    [Requirement("FR-PDF-145")]
    public void Transparency_IsAGrayImageReferencedAsSMask()
    {
        using var pictures = new PictureDeck();
        ImageResource image = pictures.Png(20, 10, static (x, y) => ((byte)(12 * x), (byte)(25 * y), 7, (byte)(12 * x)));

        byte[] file = pictures.Export(null, image, new Matrix3x2(200, 0, 0, 100, 0, 0));

        var streams = ExportedPdf.TopLevelStreams(file).Where(static s => s.Dictionary.Contains("/Subtype/Image", StringComparison.Ordinal)).ToList();
        Assert.HasCount(2, streams);
        int mask = streams.Single(static s => !s.Dictionary.Contains("/SMask", StringComparison.Ordinal)).Number;
        Assert.Contains("/SMask " + mask + " 0 R", streams.Single(static s => s.Dictionary.Contains("/SMask", StringComparison.Ordinal)).Dictionary);
        Assert.Contains("/ColorSpace/DeviceGray/BitsPerComponent 8", streams.Single(s => s.Number == mask).Dictionary);
        Assert.Contains("/S/Transparency", TestDeck.ExportedPdfText(file));
        Assert.DoesNotContain("/Matte", TestDeck.ExportedPdfText(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-157")]
    public void ImageDictionaries_HaveNoIntentAlternatesOpiOrName()
    {
        using var pictures = new PictureDeck();
        ImageResource image = pictures.Png(8, 8, static (x, y) => ((byte)x, (byte)y, 0, 255));

        byte[] file = pictures.Export(null, image, new Matrix3x2(80, 0, 0, 80, 0, 0));

        string dictionary = ExportedPdf.TopLevelStreams(file).Single(static s => s.Dictionary.Contains("/Subtype/Image", StringComparison.Ordinal)).Dictionary;
        foreach (string key in new[] { "/Intent", "/Alternates", "/OPI", "/Name" })
        {
            Assert.DoesNotContain(key, dictionary);
        }
    }

    private static byte[] Photo(int blue)
    {
        return PictureDeck.Encode(64, 32, (x, y) => ((byte)(4 * x), (byte)(8 * y), (byte)blue, 255), new Imaging.JpegEncoderOptions(90));
    }

    // Puts the sRGB profile with the primaries of red and green exchanged into the file.
    private static byte[] WithProfile(byte[] jpeg, byte version)
    {
        byte[] profile = Pdf.Color.SrgbProfileGenerator.Profile.ToArray();
        int red = profile.AsSpan().IndexOf("rXYZ"u8);
        int green = profile.AsSpan().IndexOf("gXYZ"u8);
        "gXYZ"u8.CopyTo(profile.AsSpan(red));
        "rXYZ"u8.CopyTo(profile.AsSpan(green));
        profile[8] = version;

        // Two parts, the second one first.
        return WithSegment(WithSegment(jpeg, 0xE2, [.. "ICC_PROFILE\0"u8, 1, 2, .. profile[..1000]]), 0xE2, [.. "ICC_PROFILE\0"u8, 2, 2, .. profile[1000..]]);
    }

    private static byte[] WithSegment(byte[] jpeg, byte marker, byte[] body)
    {
        int length = body.Length + 2;
        return [.. jpeg[..2], 0xFF, marker, (byte)(length >> 8), (byte)length, .. body, .. jpeg[2..]];
    }
}
