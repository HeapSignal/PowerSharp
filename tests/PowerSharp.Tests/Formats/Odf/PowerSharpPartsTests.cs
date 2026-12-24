// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Odf;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>Tests of <see cref="PowerSharpPartsWriter"/> and <see cref="PowerSharpPartsReader"/> through a save and a load (T23.19.02, FR-ODP-412).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-412")]
public sealed class PowerSharpPartsTests
{
    private static Presentation Deck()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        VectorShape box = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, new Rect2D(Length.FromCentimeters(1), Length.FromCentimeters(1), Length.FromCentimeters(2), Length.FromCentimeters(2)));
        box.Name = "Box";
        CustomXmlItem first = presentation.CustomXmlParts.Add("<a xmlns=\"urn:a\">1</a>");
        first.SetSchemaReferences(["urn:a"]);
        _ = presentation.CustomXmlParts.Add("<b>2</b>");
        presentation.AppData.Tags.Add("DECK", "d");
        slide.AppData.Tags.Add("SLIDE", "s <&>");
        slide.AppData.AddPart(first);
        box.AppData.Tags.Add("BOX", "b");
        return presentation;
    }

    private static byte[] Save(Presentation presentation, DocumentFormat format, OdfExtensions extensions, out ConversionReport report)
    {
        var collector = new ConversionReportCollector();
        using var stream = new MemoryStream();
        presentation.Save(stream, format, new SaveOptions { Odp = new OdpSaveOptions { Extensions = extensions, ReportCollector = collector } });
        report = collector.Report!;
        return stream.ToArray();
    }

    [TestMethod]
    public void CustomXmlAndTags_WithMarkers_ComeBack()
    {
        using Presentation presentation = Deck();
        byte[] bytes = Save(presentation, DocumentFormat.Odp, OdfExtensions.PowerSharpRoundTrip, out ConversionReport report);
        Assert.IsEmpty(OdfPackageValidator.Validate(bytes));
        OdfSchemaValidation.AssertValidWhenCached(bytes);

        using var loaded = Presentation.Load(new MemoryStream(bytes));

        Assert.IsFalse(report.Losses.Any(static loss => loss.Code is "PS2356" or "PS2357"), report.ToJson());
        Assert.HasCount(2, loaded.CustomXmlParts);
        Assert.AreEqual(presentation.CustomXmlParts[0].ItemId, loaded.CustomXmlParts[0].ItemId);
        Assert.Contains("urn:a", loaded.CustomXmlParts[0].GetXml());
        Assert.AreEqual("urn:a", loaded.CustomXmlParts[0].SchemaReferences.Single());
        Assert.AreEqual("d", loaded.AppData.Tags["DECK"]);
        Assert.AreEqual("s <&>", loaded.Slides[0].AppData.Tags["SLIDE"]);
        Assert.AreSame(loaded.CustomXmlParts[0], loaded.Slides[0].AppData.Parts.Single());
        Assert.AreEqual("b", loaded.Slides[0].Shapes.Shapes.Single(static shape => shape.Name == "Box").AppData.Tags["BOX"]);
        Assert.IsEmpty(loaded.OdfSource!.Files);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Odp, OdfExtensions.None)]
    [DataRow(DocumentFormat.Fodp, OdfExtensions.PowerSharpRoundTrip)]
    public void CustomXmlAndTags_WithoutAPlace_AreReported(DocumentFormat format, OdfExtensions extensions)
    {
        using Presentation presentation = Deck();

        _ = Save(presentation, format, extensions, out ConversionReport report);

        Assert.AreEqual(2, report.Losses.Where(static loss => loss.Code == "PS2356").Sum(static loss => loss.Occurrences));
        Assert.AreEqual(3, report.Losses.Where(static loss => loss.Code == "PS2357").Sum(static loss => loss.Occurrences));
    }

    [TestMethod]
    [Requirement("FR-ODP-412")]
    public void TagsOfLayoutsMastersAndNotes_WithMarkers_ComeBack()
    {
        using Presentation presentation = Deck();
        Slide first = presentation.Slides[0];
        Slide second = presentation.Slides.Add(first.Layout!);
        first.Layout!.AppData.Tags.Add("LAYOUT", "l");
        first.Layout.Master!.AppData.Tags.Add("MASTER", "m");
        second.EnsureNotes().AppData.Tags.Add("NOTES", "n");
        byte[] bytes = Save(presentation, DocumentFormat.Odp, OdfExtensions.PowerSharpRoundTrip, out ConversionReport report);

        using var loaded = Presentation.Load(new MemoryStream(bytes));

        Assert.IsFalse(report.Losses.Any(static loss => loss.Code == "PS2357"), report.ToJson());
        Assert.AreEqual("l", loaded.Slides[1].Layout!.AppData.Tags["LAYOUT"]);
        Assert.AreEqual("m", loaded.Slides[1].Layout!.Master!.AppData.Tags["MASTER"]);
        Assert.AreEqual("n", loaded.Slides[1].Notes!.AppData.Tags["NOTES"]);
        Assert.HasCount(1, loaded.Slides[0].Layout!.AppData.Tags);

        // Without a place for them each is told.
        _ = Save(presentation, DocumentFormat.Odp, OdfExtensions.None, out ConversionReport standard);
        Assert.AreEqual(6, standard.Losses.Where(static loss => loss.Code == "PS2357").Sum(static loss => loss.Occurrences));
    }

    [TestMethod]
    [Requirement("FR-ODP-412")]
    public void TagsOfAShapeOfALayout_AreReported()
    {
        using Presentation presentation = Deck();
        presentation.Slides[0].Layout!.Shapes.Shapes[0].AppData.Tags.Add("SHAPE", "x");

        _ = Save(presentation, DocumentFormat.Odp, OdfExtensions.PowerSharpRoundTrip, out ConversionReport report);

        Assert.AreEqual(1, report.Losses.Single(static loss => loss.Code == "PS2357").Occurrences);
    }
}
