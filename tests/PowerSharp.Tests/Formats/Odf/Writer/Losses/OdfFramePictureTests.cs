// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Media.Models;

namespace PowerSharp.Tests.Formats.Odf.Writer.Losses;

/// <summary>A frame that ODF has no form for is written as the picture that the file stores for it, also without a service that draws (FR-ODP-405, FR-ODP-406, FR-ODP-414).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-414")]
public sealed partial class OdfFramePictureTests
{
    private static readonly Rect2D s_bounds = new(Length.FromCentimeters(2), Length.FromCentimeters(3), Length.FromCentimeters(8), Length.FromCentimeters(5));

    [TestMethod]
    [Requirement("FR-ODP-405")]
    [Requirement("FR-ODP-406")]
    [DataRow("chart", "PS2348")]
    [DataRow("smartArt", "PS2347")]
    [DataRow("zoom", "PS2359")]
    [DataRow("summaryZoom", "PS2359")]
    [DataRow("model3D", "PS2359")]
    [DataRow("legacyDiagram", "PS2359")]
    public void FrameWithAStoredPicture_IsThatPicture(string kind, string code)
    {
        (ConversionReport report, Presentation loaded, Rect2D bounds) = Save(Deck(kind, hasPicture: true));
        using (loaded)
        {
            ConversionLoss loss = report.Losses.Single(loss => loss.Code == code);
            Assert.AreEqual(ConversionLossKind.Rasterized, loss.Kind, report.ToJson());
            PictureShape picture = Assert.IsInstanceOfType<PictureShape>(loaded.Slides[0].Shapes.FindByName(Name(kind)).Single());
            Assert.AreEqual("Who", picture.AltText);
            ShapePlacement place = picture.GetEffectiveFrame().Value;
            Assert.AreEqual(bounds.X.ToCentimeters(), place.X.ToCentimeters(), 0.01);
            Assert.AreEqual(bounds.Y.ToCentimeters(), place.Y.ToCentimeters(), 0.01);
            Assert.AreEqual(bounds.Width.ToCentimeters(), place.Width.ToCentimeters(), 0.01);
            Assert.AreEqual(bounds.Height.ToCentimeters(), place.Height.ToCentimeters(), 0.01);
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-405")]
    [Requirement("FR-ODP-406")]
    [DataRow("chart", "PS2348")]
    [DataRow("smartArt", "PS2347")]
    [DataRow("zoom", "PS2359")]
    [DataRow("summaryZoom", "PS2359")]
    [DataRow("model3D", "PS2359")]
    [DataRow("legacyDiagram", "PS2359")]
    public void FrameWithoutAStoredPicture_IsReportedAsLostData(string kind, string code)
    {
        (ConversionReport report, Presentation loaded, _) = Save(Deck(kind, hasPicture: false));
        using (loaded)
        {
            ConversionLoss loss = report.Losses.Single(loss => loss.Code == code);
            Assert.AreEqual((ConversionLossKind.Dropped, LossSeverity.DataLoss), (loss.Kind, loss.Severity), report.ToJson());
            Assert.IsEmpty(loaded.Slides[0].Shapes.FindByName(Name(kind)));
        }
    }

    [TestMethod]
    public void SummaryZoom_WithPicturesOfItsSections_IsAGroupOfThem()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[^1]);
        SummaryZoomShape zoom = slide.Shapes.Shapes.AddSummaryZoom([presentation.Sections.Add("Part", slide)], s_bounds);
        zoom.Name = "Frame";
        zoom.Items[0].Image = new PictureFill(new Blip(new ImageReference(presentation.Images.Add(ObjectDecks.Png).Id)));

        (ConversionReport report, Presentation loaded, _) = Save(ObjectDecks.Save(presentation));
        using (loaded)
        {
            Assert.AreEqual(ConversionLossKind.Rasterized, report.Losses.Single(static loss => loss.Code == "PS2359").Kind, report.ToJson());
            ShapeGroup group = Assert.IsInstanceOfType<ShapeGroup>(loaded.Slides[0].Shapes.FindByName("Frame").Single());
            _ = Assert.IsInstanceOfType<PictureShape>(group.Shapes.Single());
        }
    }

    private static string Name(string kind)
    {
        return kind == "legacyDiagram" ? "Chart of the team" : "Frame";
    }

    private static (ConversionReport Report, Presentation Loaded, Rect2D Bounds) Save(byte[] deck)
    {
        using Presentation presentation = ObjectDecks.Load(deck);
        Shape frame = presentation.Slides[0].Shapes.Shapes.Single(static shape => shape is GraphicShape);
        ShapePlacement place = frame.GetEffectiveFrame().Value;
        var collector = new ConversionReportCollector();
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Odp, new SaveOptions { Layout = LayoutServices.None, Odp = new OdpSaveOptions { ReportCollector = collector } });
        stream.Position = 0;
        return (collector.Report!, Presentation.Load(stream), new Rect2D(place.X, place.Y, place.Width, place.Height));
    }

    // A deck with one frame. Its own pictures are taken away, so that only the fallback can have one.
    private static byte[] Deck(string kind, bool hasPicture)
    {
        byte[] package;
        if (kind == "legacyDiagram")
        {
            package = Pptx.Objects.LegacyDiagramMappingTests.Deck("<v:group id=\"_x0000_s1026\" editas=\"venn\"/>");
        }
        else
        {
            using var presentation = Presentation.Create();
            Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[^1]);
            Shape frame = kind switch
            {
                "chart" => slide.Shapes.Shapes.AddChart(ChartVariant.Waterfall, s_bounds),
                "smartArt" => slide.Shapes.Shapes.AddSmartArt(s_bounds),
                "zoom" => slide.Shapes.Shapes.AddSlideZoom(presentation.Slides.Add(slide.Layout!), s_bounds),
                "summaryZoom" => slide.Shapes.Shapes.AddSummaryZoom([presentation.Sections.Add("Part", slide)], s_bounds),
                _ => slide.Shapes.Shapes.AddModel3D(new MemoryStream(AddModel3DTests.Glb("0,0,0", "1,1,0")), s_bounds),
            };
            frame.Name = Name(kind);
            frame.AltText = "Who";
            package = ObjectDecks.Save(presentation);
        }

        const string Picture = "<mc:Fallback><p:pic><p:nvPicPr><p:cNvPr id=\"90\" name=\"Stored\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"rId90\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill><p:spPr/></p:pic></mc:Fallback>";
        string fallback = hasPicture ? Picture : "<mc:Fallback/>";
        return ObjectDecks.Edit(
            package,
            xml =>
            {
                xml = EmbeddedPicture().Replace(xml, string.Empty);
                return FallbackElement().IsMatch(xml)
                    ? FallbackElement().Replace(xml, fallback)
                    : FrameElement().Replace(xml, match => "<mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><mc:Choice xmlns:a14=\"http://schemas.microsoft.com/office/drawing/2010/main\" Requires=\"a14\">" + match.Value + "</mc:Choice>" + fallback + "</mc:AlternateContent>");
            },
            ObjectDecks.Relationship("rId90", ObjectDecks.ImageType, "../media/stored.png"),
            ("ppt/media/stored.png", "image/png", ObjectDecks.Png));
    }

    [GeneratedRegex(" r:embed=\"[^\"]*\"(?=[^<]*(/>|>))", RegexOptions.None, 1000)]
    private static partial Regex EmbeddedPicture();

    [GeneratedRegex("<mc:Fallback\\s*/>|<mc:Fallback[ >].*?</mc:Fallback>", RegexOptions.Singleline, 1000)]
    private static partial Regex FallbackElement();

    [GeneratedRegex("<p:graphicFrame>.*?</p:graphicFrame>", RegexOptions.Singleline, 1000)]
    private static partial Regex FrameElement();
}
