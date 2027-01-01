// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Formats.Odf;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Odf;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>
/// Tests of what an ODF file that was read says in its own way (T23.25.02, TR-ODP-002): the geometry, the styles, the names of the master pages, the animations and the resources of what has not
/// changed are written as the file had them, and what has changed is written anew.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-371")]
public sealed class OdfSourceShapesTests
{
    private static readonly XNamespace s_draw = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    private static readonly XNamespace s_style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    private static readonly XNamespace s_presentation = "urn:oasis:names:tc:opendocument:xmlns:presentation:1.0";
    private static readonly XNamespace s_text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";

    private static readonly string[] s_formulas = ["$0 +100", "right-?f0"];
    private static readonly string[] s_masterPages = ["Main", "Spare_20_page"];

    private const string Head = """
        <?xml version="1.0" encoding="UTF-8"?>
        <office:document xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0" xmlns:style="urn:oasis:names:tc:opendocument:xmlns:style:1.0"
         xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0" xmlns:draw="urn:oasis:names:tc:opendocument:xmlns:drawing:1.0"
         xmlns:presentation="urn:oasis:names:tc:opendocument:xmlns:presentation:1.0" xmlns:svg="urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0"
         xmlns:fo="urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0" xmlns:anim="urn:oasis:names:tc:opendocument:xmlns:animation:1.0"
         xmlns:loext="urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0" xmlns:smil="urn:oasis:names:tc:opendocument:xmlns:smil-compatible:1.0"
         office:version="1.3" office:mimetype="application/vnd.oasis.opendocument.presentation">
        <office:styles>
        <draw:marker draw:name="Arrow_20_one" draw:display-name="Arrow one" svg:viewBox="0 0 20 30" svg:d="M10 0l-10 30h20z"/>
        <draw:gradient draw:name="Sky" draw:style="linear" draw:start-color="#112233" draw:end-color="#445566" draw:start-intensity="100%" draw:end-intensity="100%" draw:angle="30deg" draw:border="0%"/>
        <style:style style:name="standard" style:family="graphic"><style:graphic-properties draw:stroke="none" draw:fill="solid" draw:fill-color="#abcdef"/></style:style>
        <style:style style:name="mine" style:display-name="My look" style:family="graphic" style:parent-style-name="standard"><style:graphic-properties draw:fill-color="#fedcba"/></style:style>
        </office:styles>
        <office:automatic-styles>
        <style:page-layout style:name="PM1"><style:page-layout-properties fo:page-width="28cm" fo:page-height="21cm"/></style:page-layout>
        <style:style style:name="dp9" style:family="drawing-page"><style:drawing-page-properties presentation:background-visible="true" presentation:background-objects-visible="true" presentation:display-page-number="true"/></style:style>
        <style:style style:name="gr7" style:family="graphic" style:parent-style-name="mine"><style:graphic-properties draw:fill="gradient" draw:fill-gradient-name="Sky"/></style:style>
        <style:style style:name="P7" style:family="paragraph"><loext:graphic-properties draw:fill="none"/><style:paragraph-properties fo:text-align="center"/></style:style>
        <style:style style:name="T7" style:family="text"><style:text-properties fo:font-weight="bold"/></style:style>
        </office:automatic-styles>
        <office:master-styles>
        <style:master-page style:name="Main" style:page-layout-name="PM1"><draw:custom-shape draw:style-name="gr7" svg:width="1cm" svg:height="1cm" svg:x="0cm" svg:y="0cm"><draw:enhanced-geometry svg:viewBox="0 0 10 10" draw:enhanced-path="M 0 0 L 10 0 10 10 Z N"/></draw:custom-shape></style:master-page>
        <style:master-page style:name="Spare_20_page" style:display-name="Spare page" style:page-layout-name="PM1"/>
        </office:master-styles>
        <office:body><office:presentation>
        """;

    private const string Shapes = """
        <draw:custom-shape draw:style-name="gr7" xml:id="one" draw:id="one" draw:layer="layout" svg:width="5cm" svg:height="4cm" svg:x="2cm" svg:y="3cm"><text:p text:style-name="P7"><text:span text:style-name="T7">First</text:span></text:p><draw:enhanced-geometry svg:viewBox="0 0 21600 21600" draw:mirror-horizontal="false" draw:text-areas="0 0 ?f1 21600" draw:type="non-primitive" draw:modifiers="5400" draw:enhanced-path="M ?f0 0 L 21600 21600 0 21600 Z N"><draw:equation draw:name="f0" draw:formula="$0 +100"/><draw:equation draw:name="f1" draw:formula="right-?f0"/></draw:enhanced-geometry></draw:custom-shape>
        <draw:custom-shape draw:style-name="gr7" draw:layer="layout" svg:width="5cm" svg:height="4cm" svg:x="12cm" svg:y="3cm"><text:p text:style-name="P7">Second</text:p><draw:enhanced-geometry svg:viewBox="0 0 21600 21600" draw:type="rectangle" draw:enhanced-path="M 0 0 L 21600 0 21600 21600 0 21600 0 0 Z N"/></draw:custom-shape>
        """;

    private const string Animation = """
        <anim:par presentation:node-type="timing-root"><anim:seq presentation:node-type="main-sequence"><anim:par smil:begin="next" smil:fill="hold"><anim:par smil:begin="0s"><anim:par smil:begin="0s" smil:fill="hold" presentation:node-type="on-click" presentation:preset-class="entrance" presentation:preset-id="ooo-entrance-appear"><anim:set smil:begin="0s" smil:dur="0.001s" smil:fill="hold" smil:targetElement="one" smil:attributeName="visibility" smil:to="visible"/></anim:par></anim:par></anim:par></anim:seq></anim:par>
        """;

    private static Presentation Load(string? page = null)
    {
        string body = "<draw:page draw:name=\"page1\" draw:style-name=\"dp9\" draw:master-page-name=\"Main\">" + (page ?? Shapes + Animation) + "</draw:page>";
        return Presentation.Load(System.Text.Encoding.UTF8.GetBytes(Head + body + "</office:presentation></office:body></office:document>"));
    }

    private static (XDocument Content, XDocument Styles) Save(Presentation presentation, OdfExtensions? extensions = null)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Odp, extensions is { } given ? new SaveOptions { Odp = new OdpSaveOptions { Extensions = given } } : null);
        byte[] bytes = stream.ToArray();
        IReadOnlyList<string> findings = OdfPackageValidator.Validate(bytes);
        Assert.IsEmpty(findings, string.Join("; ", findings));
        OdfSchemaValidation.AssertValidWhenCached(bytes);
        using var archive = new ZipArchive(new MemoryStream(bytes));
        return (Read(archive, "content.xml"), Read(archive, "styles.xml"));
    }

    private static XDocument Read(ZipArchive archive, string name)
    {
        using Stream part = archive.GetEntry(name)!.Open();
        return XDocument.Load(part);
    }

    private static XElement[] ShapesOf(XDocument content)
    {
        return [.. content.Descendants(s_draw + "page").Single().Elements(s_draw + "custom-shape")];
    }

    private static XElement StyleOf(XDocument part, string family, string? name)
    {
        return part.Descendants(s_style + "style").Single(style => (string?)style.Attribute(s_style + "family") == family && (string?)style.Attribute(s_style + "name") == name);
    }

    private static string? LookOf(XDocument part, XElement shape, string name)
    {
        return (string?)StyleOf(part, "graphic", (string?)shape.Attribute(s_draw + "style-name")).Element(s_style + "graphic-properties")!.Attribute(s_draw + name);
    }

    [TestMethod]
    public void Save_Unchanged_KeepsGeometryStylesAndNames()
    {
        using Presentation presentation = Load();

        (XDocument content, XDocument styles) = Save(presentation);

        XElement[] shapes = ShapesOf(content);
        XElement geometry = shapes[0].Element(s_draw + "enhanced-geometry")!;
        Assert.AreEqual("M ?f0 0 L 21600 21600 0 21600 Z N", (string?)geometry.Attribute(s_draw + "enhanced-path"));
        CollectionAssert.AreEqual(s_formulas, geometry.Elements(s_draw + "equation").Select(static equation => (string?)equation.Attribute(s_draw + "formula")).ToArray());
        Assert.AreEqual("layout", (string?)shapes[0].Attribute(s_draw + "layer"));
        Assert.IsNull(shapes[0].Attribute(s_draw + "name"), "The file gives no name, so the one that the load made up is not written.");
        XElement style = StyleOf(content, "graphic", (string?)shapes[0].Attribute(s_draw + "style-name"));
        Assert.AreEqual("mine", (string?)style.Attribute(s_style + "parent-style-name"));
        Assert.AreEqual("Sky", (string?)style.Element(s_style + "graphic-properties")!.Attribute(s_draw + "fill-gradient-name"));
        Assert.AreEqual("My look", (string?)StyleOf(styles, "graphic", "mine").Attribute(s_style + "display-name"));
        Assert.HasCount(1, styles.Descendants(s_draw + "gradient").ToArray());
        XElement paragraph = shapes[0].Element(s_text + "p")!;
        Assert.HasCount(1, StyleOf(content, "paragraph", (string?)paragraph.Attribute(s_text + "style-name")).Element(s_style + "paragraph-properties")!.Attributes().ToArray());
    }

    // PowerPoint has one protected layer, no master styles, no layer at the shapes, the date of a master as a field of the text, and an empty paragraph with a look in the footer.
    private const string MasterOfPowerPoint = """
        <draw:layer-set><draw:layer draw:name="Master1-bg" draw:protected="true"/></draw:layer-set>
        <style:master-page style:name="Main" style:page-layout-name="PM1">
        <draw:frame draw:id="id1" presentation:style-name="gr8" draw:name="Title 1" svg:width="20cm" svg:height="3cm" svg:x="1cm" svg:y="1cm" presentation:class="title" presentation:placeholder="false"><draw:text-box><text:p><text:span text:style-name="T7">Click to edit</text:span></text:p></draw:text-box></draw:frame>
        <draw:frame draw:id="id2" presentation:style-name="gr8" draw:name="Date 2" svg:width="6cm" svg:height="1cm" svg:x="1cm" svg:y="19cm" presentation:class="date-time" presentation:placeholder="false"><draw:text-box><text:p><text:span text:style-name="T7"><text:date text:fixed="false" style:data-style-name="D1">12/22/2026</text:date></text:span></text:p></draw:text-box></draw:frame>
        <draw:frame draw:id="id3" presentation:style-name="gr8" draw:name="Footer 3" svg:width="6cm" svg:height="1cm" svg:x="9cm" svg:y="19cm" presentation:class="footer" presentation:placeholder="false"><draw:text-box><text:p text:style-name="P7"><text:span text:style-name="T7"/></text:p></draw:text-box></draw:frame>
        </style:master-page>
        """;

    private const string StylesOfPowerPoint = """
        <number:date-style xmlns:number="urn:oasis:names:tc:opendocument:xmlns:datastyle:1.0" style:name="D1"><number:month/><number:text>/</number:text><number:day/><number:text>/</number:text><number:year number:style="long"/></number:date-style>
        <style:style style:name="gr8" style:family="presentation"><style:graphic-properties draw:fill="none"/></style:style>
        </office:automatic-styles>
        """;

    private static Presentation LoadLikePowerPoint(string page)
    {
        int start = Head.IndexOf("<style:master-page", StringComparison.Ordinal);
        string head = Head[..start].Replace("</office:automatic-styles>", StylesOfPowerPoint, StringComparison.Ordinal) + MasterOfPowerPoint + Head[Head.IndexOf("</office:master-styles>", StringComparison.Ordinal)..];
        string body = "<draw:page draw:name=\"page1\" draw:style-name=\"dp9\" draw:master-page-name=\"Main\">" + page + "</draw:page>";
        return Presentation.Load(System.Text.Encoding.UTF8.GetBytes(head + body + "</office:presentation></office:body></office:document>"));
    }

    [TestMethod]
    [Requirement("FR-ODP-442")]
    public void Save_MasterOfPowerPoint_SaysWhatItSaid()
    {
        using Presentation presentation = LoadLikePowerPoint(Shapes);

        XDocument styles = Save(presentation).Styles;

        XElement layer = styles.Descendants(s_draw + "layer").Single();
        Assert.AreEqual("Master1-bg", (string?)layer.Attribute(s_draw + "name"));
        Assert.AreEqual("true", (string?)layer.Attribute(s_draw + "protected"));
        XElement[] frames = [.. styles.Descendants(s_style + "master-page").Single().Elements(s_draw + "frame")];
        Assert.HasCount(3, frames);
        Assert.IsTrue(frames.All(static frame => frame.Attribute(s_draw + "layer") is null), "The shapes of the file name no layer.");
        Assert.IsTrue(frames.All(static frame => frame.Attribute(s_presentation + "placeholder") is null), "An empty paragraph is no empty placeholder.");
        XElement date = frames[1].Descendants(s_text + "date").Single();
        XElement format = styles.Descendants().Single(element => element.Name.LocalName == "date-style" && (string?)element.Attribute(s_style + "name") == (string?)date.Attribute(s_style + "data-style-name"));
        Assert.HasCount(5, format.Elements().ToArray());
        XElement empty = frames[2].Descendants(s_text + "p").Single();
        Assert.AreEqual("bold", (string?)StyleOf(styles, "text", (string?)empty.Element(s_text + "span")!.Attribute(s_text + "style-name")).Element(s_style + "text-properties")!.Attribute(XName.Get("font-weight", "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0")));
        Assert.IsFalse(styles.Descendants(s_style + "style").Any(static style => (string?)style.Attribute(s_style + "name") == "Main-title"), "Nothing refers to the styles of the master page, which the file has not.");
    }

    // PowerPoint gives the text of each cell a list and a paragraph style that say nothing, and no name to the table.
    [TestMethod]
    public void Save_TableWithEmptyStyles_KeepsTheLookOfItsCells()
    {
        const string Styles = "<text:list-style style:name=\"L8\"/><style:style style:name=\"P8\" style:family=\"paragraph\"><style:paragraph-properties/></style:style><style:style style:name=\"ce8\" style:family=\"table-cell\"><style:table-cell-properties fo:padding-left=\"0.3cm\"/></style:style></office:automatic-styles>";
        const string Frame = "<draw:frame draw:name=\"Grid\" svg:width=\"8cm\" svg:height=\"2cm\" svg:x=\"3cm\" svg:y=\"5cm\"><table:table xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\"><table:table-column/><table:table-row><table:table-cell table:style-name=\"ce8\">"
            + "<text:list text:style-name=\"L8\"><text:list-item><text:p text:style-name=\"P8\">Cell</text:p></text:list-item></text:list></table:table-cell></table:table-row></table:table></draw:frame>";
        string head = Head.Replace("</office:automatic-styles>", Styles, StringComparison.Ordinal);
        using var presentation = Presentation.Load(System.Text.Encoding.UTF8.GetBytes(
            head + "<draw:page draw:name=\"page1\" draw:master-page-name=\"Main\">" + Frame + "</draw:page></office:presentation></office:body></office:document>"));

        XDocument content = Save(presentation).Content;

        XNamespace table = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";
        XElement cell = content.Descendants(table + "table-cell").Single();
        Assert.IsNotNull(cell.Element(s_text + "list"));
        Assert.HasCount(1, StyleOf(content, "table-cell", (string?)cell.Attribute(table + "style-name")).Elements().Single().Attributes().ToArray());
        Assert.IsNull(content.Descendants(table + "table").Single().Attribute(table + "name"), "The name is that of the frame.");
    }

    [TestMethod]
    [Requirement("FR-ODP-376")]
    public void Save_FooterThatIsAFrameOfThePage_StaysOneWithItsPlace()
    {
        const string Footer = "<draw:frame presentation:style-name=\"gr8\" draw:name=\"Mine\" svg:width=\"8cm\" svg:height=\"2cm\" svg:x=\"3cm\" svg:y=\"5cm\" presentation:class=\"footer\" presentation:user-transformed=\"true\" style:rel-width=\"scale\"><draw:text-box><text:p>Here</text:p></draw:text-box></draw:frame>";
        using Presentation presentation = LoadLikePowerPoint(Footer);
        Assert.AreEqual("Here", presentation.Slides[0].HeaderFooter.FooterText);

        XDocument content = Save(presentation).Content;

        XElement frame = content.Descendants(s_draw + "page").Single().Elements(s_draw + "frame").Single();
        Assert.AreEqual("footer", (string?)frame.Attribute(s_presentation + "class"));
        Assert.AreEqual("3cm", (string?)frame.Attribute(XName.Get("x", "urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0")));
        Assert.AreEqual("scale", (string?)frame.Attribute(s_style + "rel-width"));
        Assert.IsEmpty(content.Descendants(s_presentation + "footer-decl"));
        Assert.IsNull(content.Descendants(s_draw + "page").Single().Attribute(s_presentation + "use-footer-name"));
    }

    // LibreOffice writes the graphic properties of a paragraph style in its own namespace, because the standard has none there.
    [TestMethod]
    [DataRow(OdfExtensions.None, 0)]
    [DataRow(OdfExtensions.LibreOffice, 1)]
    public void Save_ExtensionInAKeptStyle_IsWrittenOnlyWithExtensions(OdfExtensions extensions, int count)
    {
        XNamespace loext = "urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0";
        using Presentation presentation = Load();

        XDocument content = Save(presentation, extensions).Content;

        XElement[] styles = [.. content.Descendants(s_style + "style").Where(static style => (string?)style.Attribute(s_style + "family") == "paragraph")];
        Assert.IsEmpty(styles.Elements(s_style + "graphic-properties").ToArray());
        Assert.HasCount(count, styles.Elements(loext + "graphic-properties").ToArray());
    }

    [TestMethod]
    public void Save_Unchanged_KeepsTheMasterPages()
    {
        using Presentation presentation = Load();

        (XDocument content, XDocument styles) = Save(presentation);

        CollectionAssert.AreEqual(
            s_masterPages, styles.Descendants(s_style + "master-page").Select(static page => (string?)page.Attribute(s_style + "name")).ToArray());
        Assert.AreEqual("Main", (string?)content.Descendants(s_draw + "page").Single().Attribute(s_draw + "master-page-name"));
        Assert.IsNull(content.Descendants(s_draw + "page").Single().Attribute(s_presentation + "presentation-page-layout-name"));
        Assert.HasCount(1, styles.Descendants(s_style + "master-page").First().Elements(s_draw + "custom-shape").ToArray());
    }

    [TestMethod]
    public void Save_Unchanged_GetsNoDefaultsThatTheFileDoesNotHave()
    {
        using Presentation presentation = Load();

        XDocument before = Save(presentation).Styles;
        ((VectorShape)presentation.Slides[0].Shapes.Shapes[0]).Format.Fill = new SolidFill(ColorSpec.FromSrgb(1, 2, 3));
        XDocument after = Save(presentation).Styles;

        Assert.AreEqual(0, Count(before, "default-style"));
        Assert.AreEqual(0, before.Descendants(s_draw + "layer-set").Count());
        Assert.IsEmpty(before.Descendants(s_style + "style").Where(static style => (string?)style.Attribute(s_style + "family") == "presentation"));
        Assert.IsTrue(before.Descendants(s_style + "master-page").All(static page => page.Attribute(s_draw + "style-name") is null));

        // A new shape needs what the model says about texts without a style.
        Assert.AreNotEqual(0, Count(after, "default-style"));
        Assert.AreEqual(1, after.Descendants(s_draw + "layer-set").Count());

        static int Count(XDocument part, string name)
        {
            return part.Descendants(s_style + name).Count();
        }
    }

    [TestMethod]
    [DataRow("rect", "svg:x=\"2cm\" svg:y=\"3cm\" svg:width=\"5cm\" svg:height=\"4cm\" draw:corner-radius=\"0.5cm\"")]
    [DataRow("ellipse", "svg:x=\"2cm\" svg:y=\"3cm\" svg:width=\"5cm\" svg:height=\"4cm\"")]
    [DataRow("polygon", "svg:x=\"2cm\" svg:y=\"3cm\" svg:width=\"5cm\" svg:height=\"4cm\" svg:viewBox=\"0 0 5000 4000\" draw:points=\"0,0 5000,0 2500,4000\"")]
    [DataRow("path", "svg:x=\"2cm\" svg:y=\"3cm\" svg:width=\"5cm\" svg:height=\"4cm\" svg:viewBox=\"0 0 5000 4000\" svg:d=\"M0 0l5000 0-2500 4000z\"")]
    public void Save_BasicShape_KeepsItsElementUntilItChanges(string name, string attributes)
    {
        using Presentation presentation = Load($"<draw:{name} draw:style-name=\"gr7\" draw:layer=\"layout\" {attributes}><text:p>Text</text:p></draw:{name}>");

        XElement kept = Save(presentation).Content.Descendants(s_draw + "page").Single().Elements().First();
        Shape shape = presentation.Slides[0].Shapes.Shapes[0];
        shape.DeclaredTransform = shape.DeclaredTransform! with { Extent = new Size2D(Length.FromCentimeters(9), Length.FromCentimeters(4)) };
        XElement changed = Save(presentation).Content.Descendants(s_draw + "page").Single().Elements().First();

        Assert.AreEqual(s_draw + name, kept.Name);
        foreach (string outline in (string[])["corner-radius", "points"])
        {
            Assert.AreEqual(attributes.Contains("draw:" + outline, StringComparison.Ordinal), kept.Attribute(s_draw + outline) is not null, outline);
        }

        Assert.AreEqual("Text", kept.Element(s_text + "p")!.Value);
        Assert.AreEqual(s_draw + "custom-shape", changed.Name);
    }

    // Without its paragraph the shape has no text at the next load, and the style of the next file says nothing about the place of the text.
    [TestMethod]
    [Requirement("FR-ODP-371")]
    [DataRow("rect", "")]
    [DataRow("custom-shape", "<draw:enhanced-geometry svg:viewBox=\"0 0 21600 21600\" draw:type=\"rectangle\" draw:enhanced-path=\"M 0 0 L 21600 0 21600 21600 0 21600 0 0 Z N\"/>")]
    public void Save_ChangedShapeWithoutText_IsTheSameTheSecondTime(string name, string geometry)
    {
        using Presentation presentation = Load($"<draw:{name} draw:style-name=\"gr7\" draw:layer=\"layout\" svg:x=\"2cm\" svg:y=\"3cm\" svg:width=\"5cm\" svg:height=\"4cm\"><text:p/>{geometry}</draw:{name}>");
        ((VectorShape)presentation.Slides[0].Shapes.Shapes[0]).Format.Fill = new SolidFill(ColorSpec.FromSrgb(1, 2, 3));

        XDocument first = Save(presentation).Content;
        using var again = Presentation.Load(ToBytes(presentation));
        XDocument second = Save(again).Content;

        Assert.HasCount(1, first.Descendants(s_draw + "page").Single().Elements().First().Elements(s_text + "p"));
        Assert.AreEqual(LookOf(first, ShapeOf(first), "textarea-vertical-align"), LookOf(second, ShapeOf(second), "textarea-vertical-align"));
        Assert.IsNotNull(LookOf(second, ShapeOf(second), "textarea-vertical-align"));

        XElement ShapeOf(XDocument content)
        {
            return content.Descendants(s_draw + "page").Single().Element(s_draw + name)!;
        }
    }

    [TestMethod]
    public void Save_MasterChanged_WritesTheMasterPageAnew()
    {
        using Presentation presentation = Load();
        presentation.Masters[0].Name = "Renamed";
        ((VectorShape)presentation.Masters[0].Shapes.Shapes[0]).Format.Fill = new SolidFill(ColorSpec.FromSrgb(1, 2, 3));

        (XDocument content, XDocument styles) = Save(presentation);

        string page = (string)content.Descendants(s_draw + "page").Single().Attribute(s_draw + "master-page-name")!;
        XElement master = styles.Descendants(s_style + "master-page").Single(candidate => (string?)candidate.Attribute(s_style + "name") == page);
        Assert.AreEqual("#010203", LookOf(styles, master.Descendants(s_draw + "custom-shape").First(), "fill-color"));

        // The slides keep what they show although the styles of the file are not there anymore.
        using var again = Presentation.Load(ToBytes(presentation));
        Assert.IsInstanceOfType<GradientFill>(((VectorShape)again.Slides[0].Shapes.Shapes[0]).Format.Fill);
    }

    [TestMethod]
    public void Save_OneShapeChanged_WritesOnlyThatOneAnew()
    {
        using Presentation presentation = Load();
        ((VectorShape)presentation.Slides[0].Shapes.Shapes[0]).Format.Fill = new SolidFill(ColorSpec.FromSrgb(1, 2, 3));

        (XDocument content, _) = Save(presentation);

        XElement[] shapes = ShapesOf(content);
        Assert.AreEqual("#010203", LookOf(content, shapes[0], "fill-color"));
        Assert.IsNull(LookOf(content, shapes[0], "fill-gradient-name"));
        Assert.AreEqual("Sky", LookOf(content, shapes[1], "fill-gradient-name"));
    }

    [TestMethod]
    public void Save_GeometryChanged_LeavesTheOldFormulas()
    {
        using Presentation presentation = Load();
        ((VectorShape)presentation.Slides[0].Shapes.Shapes[0]).Geometry = PresetGeometry.Create(PresetShape.Ellipse);

        (XDocument content, _) = Save(presentation);

        Assert.AreEqual("ooxml-ellipse", (string?)ShapesOf(content)[0].Element(s_draw + "enhanced-geometry")!.Attribute(s_draw + "type"));
    }

    [TestMethod]
    public void Save_ShapeResized_LeavesTheOldGeometry()
    {
        using Presentation presentation = Load();
        Shape shape = presentation.Slides[0].Shapes.Shapes[0];
        shape.DeclaredTransform = shape.DeclaredTransform! with { Extent = new Size2D(Length.FromCentimeters(9), Length.FromCentimeters(4)) };

        using var again = Presentation.Load(ToBytes(presentation));

        Assert.AreEqual(Length.FromCentimeters(9), again.Slides[0].Shapes.Shapes[0].GetEffectiveFrame().Value.Width);
    }

    [TestMethod]
    public void Save_TextChanged_IsRead()
    {
        using Presentation presentation = Load();
        ((VectorShape)presentation.Slides[0].Shapes.Shapes[1]).TextBody!.SetText("Changed");

        (XDocument content, _) = Save(presentation);

        Assert.AreEqual("Changed", (string)ShapesOf(content)[1].Element(s_text + "p")!);
        Assert.AreEqual("First", (string)ShapesOf(content)[0].Element(s_text + "p")!);
    }

    [TestMethod]
    public void Save_AnimationsOfAnUnchangedSlide_AreThoseOfTheFile()
    {
        XNamespace anim = "urn:oasis:names:tc:opendocument:xmlns:animation:1.0";
        XNamespace smil = "urn:oasis:names:tc:opendocument:xmlns:smil-compatible:1.0";
        using Presentation presentation = Load();

        XDocument content = Save(presentation).Content;

        XElement set = content.Descendants(anim + "set").Single();
        Assert.AreEqual("0.001s", (string?)set.Attribute(smil + "dur"));
        Assert.AreEqual((string?)ShapesOf(content)[0].Attribute(XNamespace.Xml + "id"), (string?)set.Attribute(smil + "targetElement"));

        presentation.Slides[0].Shapes.Shapes.RemoveAt(0);
        Assert.IsEmpty(Save(presentation).Content.Descendants(anim + "set").ToArray());
    }

    [TestMethod]
    public void Save_SlideCopied_HasTheSameLook()
    {
        using Presentation presentation = Load();
        _ = presentation.Slides.AddCopy(presentation.Slides[0]);

        using var again = Presentation.Load(ToBytes(presentation));

        Assert.HasCount(2, again.Slides);
        Assert.AreEqual(((VectorShape)again.Slides[0].Shapes.Shapes[0]).Format.Fill, ((VectorShape)again.Slides[1].Shapes.Shapes[0]).Format.Fill);
        Assert.AreEqual("First", ((VectorShape)again.Slides[1].Shapes.Shapes[0]).TextBody!.GetPlainText());
    }

    // The frame of a slide takes nothing from the frame of the master page in ODF, only from the outline style of the page.
    [TestMethod]
    [Requirement("FR-ODP-053")]
    public void Load_FrameOfTheMasterPageWithAFillOfItsOwn_IsNotTheFillOfTheSlide()
    {
        using var source = Presentation.Create();
        SlideLayout layout = source.Masters[0].Layouts[0];
        VectorShape title = layout.Shapes.Shapes.OfType<VectorShape>().First(static shape => shape.Placeholder is not null);
        title.Format.Fill = new SolidFill(ColorSpec.FromSrgb(1, 2, 3));
        Slide slide = source.Slides.Add(layout);
        VectorShape own = slide.Shapes.Shapes.OfType<VectorShape>().First(shape => shape.Placeholder?.Type == title.Placeholder!.Value.Type);
        own.TextBody!.SetText("No fill");
        own.Format.Fill = Fill.None;

        using var again = Presentation.Load(ToBytes(source));

        VectorShape read = again.Slides[0].Shapes.Shapes.OfType<VectorShape>().First(shape => shape.Placeholder?.Type == title.Placeholder!.Value.Type);
        Assert.IsInstanceOfType<NoFill>(read.GetEffectiveFormat().Fill.Value);
        Assert.AreEqual(new SolidFill(ColorSpec.FromSrgb(1, 2, 3)), again.Slides[0].Layout!.Shapes.Shapes.OfType<VectorShape>().First(shape => shape.Placeholder?.Type == title.Placeholder!.Value.Type).Format.Fill);
    }

    [TestMethod]
    [Requirement("FR-ODP-089")]
    [DataRow(null)]
    [DataRow("Own name")]
    public void Save_LayoutWithOrWithoutAName_ComesBack(string? name)
    {
        using var source = Presentation.Create();
        SlideLayout layout = source.Masters[0].Layouts[0];
        layout.Name = name;
        _ = source.Slides.Add(layout);

        using var again = Presentation.Load(ToBytes(source));

        Assert.AreEqual(name, again.Slides[0].Layout!.Name);
    }

    private static byte[] ToBytes(Presentation presentation)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Odp);
        return stream.ToArray();
    }
}
