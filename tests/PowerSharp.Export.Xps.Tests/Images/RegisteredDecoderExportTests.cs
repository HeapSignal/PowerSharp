// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Linq;
using PowerSharp.Export.Pdf;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Export.Xps.Tests.Images;

/// <summary>XPS and PDF files hold the pixels of a decoder that the application registered (T14.31.01, FR-IMG-386).</summary>
[TestClass]
[Requirement("FR-IMG-386")]
public sealed class RegisteredDecoderExportTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SaveAsXps_StoresThePixelsOfTheDecoder(bool registered)
    {
        using Presentation presentation = Deck(registered ? new TestPictureDecoder() : null);
        using var output = new MemoryStream();

        _ = presentation.SaveAsXps(output, new XpsExportOptions { Thumbnail = null });

        byte[] part = XpsTestPackage.Read(output.ToArray()).Where(static part => part.Key.Contains("Images/", System.StringComparison.Ordinal)).Select(static part => part.Value).First();
        using var image = RasterImage.Decode(part, new DecodeOptions { PreferredFormat = PixelFormat.Rgb24 });
        byte[] pixel = image.GetRowSpan(image.Height / 2).Slice(image.Width / 2 * 3, 3).ToArray();
        Assert.AreEqual(registered, pixel is [200, 30, 40], string.Join(", ", pixel));
    }

    [TestMethod]
    public void SaveAsPdf_AsksTheDecoder()
    {
        var decoder = new TestPictureDecoder();
        using Presentation presentation = Deck(decoder);
        using var output = new MemoryStream();

        _ = presentation.SaveAsPdf(output);

        Assert.IsGreaterThan(0, decoder.Calls);
    }

    private static Presentation Deck(TestPictureDecoder? decoder)
    {
        Presentation presentation = XpsTestPackage.Deck(1);
        presentation.ImageDecoders = decoder is null ? null : new ImageDecoderSet(decoder);
        PresentationImage image = presentation.Images.Add(TestPictureDecoder.File(200, 30, 40));
        var inch = Length.FromInches(1);
        _ = presentation.Slides[0].Shapes.Shapes.AddPicture(image.Reference, new Rect2D(inch, inch, inch, inch), PictureFit.Stretch);
        return presentation;
    }
}
