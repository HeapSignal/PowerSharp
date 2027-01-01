// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Xml.Linq;
using PowerSharp.Formats;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Formats.Pptx.Media;

/// <summary>Camera feeds, known by the cameo placeholder type of [MS-PPTX] 2.22 (T15.14.01, FR-MED-220, SR-MED-090).</summary>
[TestClass]
public sealed class CameraFeedMappingTests
{
    private static readonly XNamespace s_p232 = "http://schemas.microsoft.com/office/powerpoint/2023/02/main";

    [TestMethod]
    public void ACameoPlaceholderPicture_IsACameraFeed_AndItsMarkerIsKept()
    {
        byte[] package = ObjectDecks.WithShapes(ObjectDecks.Plain(out _, out _), Picture("cameo"));

        using Presentation presentation = ObjectDecks.Load(package);
        CameraFeedShape camera = presentation.Slides[0].Shapes.Shapes.OfType<CameraFeedShape>().Single();
        byte[] saved = ObjectDecks.Save(presentation);

        Assert.AreEqual(ShapeKind.CameraFeed, camera.Kind);
        Assert.IsTrue(camera.IsCameraFeed);
        Assert.AreEqual("Camera", camera.Name);
        XElement marker = ObjectDecks.Xml(saved, ObjectDecks.Slide1).Descendants(s_p232 + "cameo").Single();
        Assert.AreEqual(s_p232 + "type", marker.Parent!.Name);
        using Presentation again = ObjectDecks.Load(saved);
        Assert.HasCount(1, again.Slides[0].Shapes.Shapes.OfType<CameraFeedShape>());
    }

    [TestMethod]
    public void APlaceholderPictureOfAnotherType_StaysAPicture()
    {
        using Presentation presentation = ObjectDecks.Load(ObjectDecks.WithShapes(ObjectDecks.Plain(out _, out _), Picture("unknown")));

        PictureShape picture = presentation.Slides[0].Shapes.Shapes.OfType<PictureShape>().Single();

        Assert.AreEqual(ShapeKind.Picture, picture.Kind);
        Assert.IsFalse(picture.IsCameraFeed);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Odp, false)]
    [DataRow(DocumentFormat.Odp, true)]
    [DataRow(DocumentFormat.Ppt, false)]
    [DataRow(DocumentFormat.Ppt, true)]
    public void AnotherFormat_GetsThePicture_AndTheReportSaysWhenThereIsNone(DocumentFormat format, bool hasPicture)
    {
        using Presentation presentation = ObjectDecks.Load(ObjectDecks.WithShapes(ObjectDecks.Plain(out _, out _), Picture("cameo")));
        CameraFeedShape camera = presentation.Slides[0].Shapes.Shapes.OfType<CameraFeedShape>().Single();
        if (hasPicture)
        {
            camera.Fill = new PictureFill(new Blip(presentation.Images.Add(ImageList.TransparentPixel.ToArray()).Reference), null, new StretchMode(null));
        }

        var collector = new ConversionReportCollector();
        using var stream = new MemoryStream();
        presentation.Save(stream, format, new SaveOptions { Odp = new OdpSaveOptions { ReportCollector = collector }, Ppt = new PptSaveOptions { ReportCollector = collector } });

        ConversionLoss loss = collector.Report!.Losses.Single(static loss => loss.Code is "PS2359" or "PS2263");
        Assert.AreEqual((hasPicture ? ConversionLossKind.Rasterized : ConversionLossKind.Dropped, hasPicture ? LossSeverity.Major : LossSeverity.DataLoss), (loss.Kind, loss.Severity));
        using var loaded = Presentation.Load(stream.ToArray());
        Assert.AreEqual(hasPicture, loaded.Slides[0].Shapes.Shapes.OfType<PictureShape>().Any(static picture => picture.Image is not null));
    }

    [TestMethod]
    public void ACopyOfTheSlide_HasACameraFeedToo()
    {
        using Presentation presentation = ObjectDecks.Load(ObjectDecks.WithShapes(ObjectDecks.Plain(out _, out _), Picture("cameo")));

        Slide copy = presentation.Slides.AddCopy(presentation.Slides[0]);

        Assert.HasCount(1, copy.Shapes.Shapes.OfType<CameraFeedShape>());
        using Presentation again = ObjectDecks.Load(ObjectDecks.Save(presentation));
        Assert.HasCount(1, again.Slides[copy.Index].Shapes.Shapes.OfType<CameraFeedShape>());
    }

    internal static string Picture(string type)
    {
        return "<p:pic><p:nvPicPr><p:cNvPr id=\"20\" name=\"Camera\"/><p:cNvPicPr/><p:nvPr><p:ph type=\"body\" idx=\"10\"><p:extLst>"
            + "<p:ext uri=\"{00000000-0000-0000-0000-000000000232}\"><p232:phTypeExt xmlns:p232=\"" + s_p232.NamespaceName + "\"><p232:type><p232:" + type + "/></p232:type></p232:phTypeExt></p:ext>"
            + "</p:extLst></p:ph></p:nvPr></p:nvPicPr><p:blipFill><a:blip/><a:stretch><a:fillRect/></a:stretch></p:blipFill>"
            + "<p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"914400\" cy=\"914400\"/></a:xfrm><a:prstGeom prst=\"ellipse\"><a:avLst/></a:prstGeom></p:spPr></p:pic>";
    }
}
