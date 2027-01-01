// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp;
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

    private static readonly string[] s_listeners = ["dom:click first-page", "dom:mouseover next-page", "dom:dblclick last-page"];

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

    // LibreOffice names an effect with anim:id when something waits for its end, and gives no number to the effects of a text. It names a sound that it does not write.
    [TestMethod]
    [Requirement("FR-ODP-371")]
    public void Save_EffectWithAnIdentifier_IsAsInTheFile()
    {
        XNamespace anim = "urn:oasis:names:tc:opendocument:xmlns:animation:1.0";
        XNamespace smil = "urn:oasis:names:tc:opendocument:xmlns:smil-compatible:1.0";
        XNamespace node = "urn:oasis:names:tc:opendocument:xmlns:presentation:1.0";
        static string Effect(string id, string target)
        {
            return "<anim:par smil:begin=\"next\" smil:fill=\"hold\"><anim:par smil:begin=\"0s\" smil:fill=\"hold\"><anim:par anim:id=\"" + id + "\" smil:begin=\"0s\" smil:fill=\"hold\" presentation:node-type=\"on-click\" presentation:preset-class=\"entrance\" presentation:preset-id=\"ooo-entrance-appear\">"
                + "<anim:set smil:begin=\"0s\" smil:dur=\"0.001s\" smil:fill=\"hold\" smil:targetElement=\"" + target + "\" smil:attributeName=\"visibility\" smil:to=\"visible\"/>"
                + "<anim:set smil:begin=\"" + id + ".end+0s\" smil:dur=\"0.001s\" smil:fill=\"hold\" smil:targetElement=\"" + target + "\" smil:attributeName=\"visibility\" smil:to=\"hidden\"/><anim:audio xmlns:xlink=\"http://www.w3.org/1999/xlink\" xlink:href=\"vnd.sun.star.Package:Media/lost.wav\"/></anim:par></anim:par></anim:par>";
        }

        using Presentation presentation = Load("<draw:rect draw:id=\"shape\" draw:style-name=\"gr7\" draw:layer=\"layout\" svg:x=\"2cm\" svg:y=\"3cm\" svg:width=\"5cm\" svg:height=\"4cm\"><text:p text:id=\"text\">A</text:p></draw:rect>"
            + "<anim:par presentation:node-type=\"timing-root\"><anim:seq presentation:node-type=\"main-sequence\">" + Effect("first", "shape") + Effect("second", "text") + "</anim:seq></anim:par>");

        XDocument content = Save(presentation).Content;

        XElement[] effects = [.. content.Descendants(anim + "par").Where(item => (string?)item.Attribute(node + "node-type") == "on-click")];
        Assert.HasCount(2, effects);
        foreach (XElement effect in effects)
        {
            string id = (string)effect.Attribute(anim + "id")!;
            Assert.AreEqual(id + ".end+0s", (string?)effect.Elements().Last().Attribute(smil + "begin"));
            Assert.AreEqual(id, (string?)effect.Attribute(XNamespace.Xml + "id"));
            Assert.IsNull(effect.Attribute(node + "group-id"));
            Assert.HasCount(1, content.Descendants().Attributes().Where(item => item.Name.LocalName == "id" && item.Value == (string?)effect.Elements().First().Attribute(smil + "targetElement")).Select(static item => item.Parent).Distinct());
        }

        string[] ids = [.. content.Descendants().Where(static item => item.Attributes().Any(static attribute => attribute.Name.LocalName == "id")).Select(static item => item.Attributes().First(static attribute => attribute.Name.LocalName == "id").Value)];
        Assert.AreEqual(ids.Length, ids.Distinct(StringComparer.Ordinal).Count());
    }

    // The second outline of a master is hidden in the model, and the file has no layer for hidden shapes.
    [TestMethod]
    [Requirement("FR-ODP-091")]
    public void Save_SecondOutlineOfAMaster_IsOnNoOtherLayer()
    {
        static string Outline(string name)
        {
            return "<draw:frame draw:name=\"" + name + "\" draw:layer=\"backgroundobjects\" svg:width=\"5cm\" svg:height=\"4cm\" svg:x=\"2cm\" svg:y=\"3cm\" presentation:class=\"outline\"><draw:text-box><text:p>Text</text:p></draw:text-box></draw:frame>";
        }

        using Presentation presentation = LoadWith(string.Empty, string.Empty, "<style:master-page style:name=\"Two\" style:page-layout-name=\"PM1\">" + Outline("one") + Outline("two") + "</style:master-page>", string.Empty, "Two");
        Shape second = presentation.Masters.SelectMany(static master => master.Shapes.Shapes).Single(static shape => shape.Name == "two");
        Assert.IsTrue(second.IsHidden);

        Assert.AreEqual("backgroundobjects|backgroundobjects", Layers());
        second.Name = "three";
        Assert.AreEqual("hidden", Layers(), "The first outline is then the one of the master, which is kept beside the page.");

        string Layers()
        {
            XDocument styles = Save(presentation).Styles;
            using var again = Presentation.Load(ToBytes(presentation));
            Assert.IsTrue(again.Masters.SelectMany(static master => master.Shapes.Shapes).Single(static shape => shape.Name is "two" or "three").IsHidden);
            return string.Join('|', styles.Descendants(s_style + "master-page").Single(static page => page.Elements(s_draw + "frame").Any()).Elements(s_draw + "frame").Select(static frame => (string?)frame.Attribute(s_draw + "layer")));
        }
    }

    private const string Picture = "<office:binary-data>iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==</office:binary-data>";

    private static Presentation LoadWith(string styles, string automatic, string masters, string page, string master = "Main")
    {
        string head = Head.Replace("</office:styles>", styles + "</office:styles>", StringComparison.Ordinal)
            .Replace("</office:automatic-styles>", automatic + "</office:automatic-styles>", StringComparison.Ordinal)
            .Replace("</office:master-styles>", masters + "</office:master-styles>", StringComparison.Ordinal);
        string body = "<draw:page draw:name=\"page1\" draw:style-name=\"dp9\" draw:master-page-name=\"" + master + "\">" + page + "</draw:page>";
        return Presentation.Load(System.Text.Encoding.UTF8.GetBytes(head + body + "</office:presentation></office:body></office:document>"));
    }

    // The path of a picture is another one in each package, and the style that names it is the same.
    [TestMethod]
    [Requirement("FR-ODP-198")]
    public void Save_PicturesOfStyles_AreKept()
    {
        XNamespace xlink = "http://www.w3.org/1999/xlink";
        using Presentation presentation = LoadWith(
            "<draw:fill-image draw:name=\"Tile_20_one\" draw:display-name=\"Tile one\">" + Picture + "</draw:fill-image>",
            "<style:style style:name=\"gr9\" style:family=\"graphic\" style:parent-style-name=\"mine\"><style:graphic-properties draw:fill=\"bitmap\" draw:fill-image-name=\"Tile_20_one\" style:repeat=\"repeat\"/></style:style>"
                + "<text:list-style style:name=\"L9\"><text:list-level-style-image text:level=\"1\">" + Picture + "<style:list-level-properties text:min-label-width=\"0.5cm\" fo:width=\"0.4cm\" fo:height=\"0.4cm\"/></text:list-level-style-image></text:list-style>",
            string.Empty,
            "<draw:rect draw:style-name=\"gr9\" svg:width=\"5cm\" svg:height=\"4cm\" svg:x=\"2cm\" svg:y=\"3cm\"><text:list text:style-name=\"L9\"><text:list-item><text:p>Item</text:p></text:list-item></text:list></draw:rect>");
        Assert.IsInstanceOfType<Bullet.Picture>(((VectorShape)presentation.Slides[0].Shapes.Shapes[0]).TextBody!.Paragraphs[0].Properties.Bullet);

        (XDocument content, XDocument styles) = Save(presentation);

        XElement shape = content.Descendants(s_draw + "rect").Single();
        Assert.AreEqual("Tile_20_one", LookOf(content, shape, "fill-image-name"));
        XElement tile = styles.Descendants(s_draw + "fill-image").Single();
        Assert.AreEqual("Tile one", (string?)tile.Attribute(s_draw + "display-name"));
        XElement bullet = content.Descendants(s_text + "list-level-style-image").Single();
        Assert.StartsWith("Pictures/", (string)tile.Attribute(xlink + "href")!);
        Assert.AreEqual((string?)tile.Attribute(xlink + "href"), (string?)bullet.Attribute(xlink + "href"));
    }

    // LibreOffice writes this for a list behind a paragraph that is no item.
    [TestMethod]
    [DataRow("", true)]
    [DataRow("<text:list text:style-name=\"L9\"><text:list-item><text:p>One</text:p></text:list-item></text:list><text:p>Between</text:p>", false)]
    public void Save_ListThatGoesOn_SaysItWhenTheTextHasTheListBefore(string before, bool isWrittenAnew)
    {
        using Presentation presentation = LoadWith(
            string.Empty,
            "<text:list-style style:name=\"L9\"><text:list-level-style-number text:level=\"1\" style:num-format=\"1\" style:num-suffix=\".\"><style:list-level-properties text:min-label-width=\"0.5cm\"/></text:list-level-style-number></text:list-style>",
            string.Empty,
            "<draw:rect draw:style-name=\"gr7\" svg:width=\"5cm\" svg:height=\"4cm\" svg:x=\"2cm\" svg:y=\"3cm\">" + before
                + "<text:list text:style-name=\"L9\" text:continue-numbering=\"true\"><text:list-item><text:p>Two</text:p></text:list-item></text:list></draw:rect>");

        XDocument content = Save(presentation).Content;

        XElement list = content.Descendants(s_text + "list").Last();
        Assert.AreEqual(isWrittenAnew ? null : "true", (string?)list.Attribute(s_text + "continue-numbering"));
        Assert.AreEqual("Two", list.Value);
    }

    [TestMethod]
    [DataRow("connector", "draw:type=\"line\"")]
    [DataRow("line", "")]
    public void Save_LineBetweenNoShapes_KeepsItsElement(string name, string attributes)
    {
        using Presentation presentation = Load($"<draw:{name} draw:style-name=\"gr7\" {attributes} svg:x1=\"2cm\" svg:y1=\"3cm\" svg:x2=\"7cm\" svg:y2=\"5cm\"/>");

        XElement line = Save(presentation).Content.Descendants(s_draw + "page").Single().Elements().First();

        Assert.AreEqual(s_draw + name, line.Name);
        Assert.AreEqual(name == "line" ? null : "line", (string?)line.Attribute(s_draw + "type"));
        Assert.IsNull(line.Attribute(XName.Get("d", "urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0")), "The file left the way of the line to the reader.");
    }

    // The model has no way for the skew, and its path would be written with other commands.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Save_WayOfAConnector_StaysUntilTheShapeAtItsEndChanges(bool isMoved)
    {
        const string Path = "M7000 5000h1000v1000h3000";
        using Presentation presentation = Load(
            "<draw:rect xml:id=\"a\" draw:style-name=\"gr7\" svg:width=\"5cm\" svg:height=\"4cm\" svg:x=\"2cm\" svg:y=\"3cm\"/>"
            + "<draw:connector draw:style-name=\"gr7\" draw:line-skew=\"-1cm\" svg:x1=\"7cm\" svg:y1=\"5cm\" svg:x2=\"11cm\" svg:y2=\"6cm\" draw:start-shape=\"a\" draw:start-glue-point=\"1\" svg:d=\"" + Path + "\" svg:viewBox=\"0 0 4001 1001\"/>");
        if (isMoved)
        {
            Shape shape = presentation.Slides[0].Shapes.Shapes[0];
            shape.DeclaredTransform = shape.DeclaredTransform! with { Extent = new Size2D(Length.FromCentimeters(4), Length.FromCentimeters(4)) };
        }

        XElement connector = Save(presentation).Content.Descendants(s_draw + "connector").Single();

        Assert.AreEqual(!isMoved, (string?)connector.Attribute(XName.Get("d", "urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0")) == Path);
        Assert.AreEqual(isMoved ? null : "-1cm", (string?)connector.Attribute(s_draw + "line-skew"));
        Assert.AreEqual("1", (string?)connector.Attribute(s_draw + "start-glue-point"));
    }

    // The form of PowerPoint: a link without an address.
    [TestMethod]
    public void Save_JumpOfAText_IsAListenerInItsLink()
    {
        using Presentation presentation = Load("<draw:frame draw:style-name=\"gr7\" svg:width=\"5cm\" svg:height=\"4cm\" svg:x=\"2cm\" svg:y=\"3cm\"><draw:text-box><text:p>go</text:p></draw:text-box></draw:frame>");
        ((Run)((VectorShape)presentation.Slides[0].Shapes.Shapes[0]).TextBody!.Paragraphs[0].Items[0]).Properties.ClickHyperlink = Hyperlink.NextSlide with { Tooltip = "tip" };

        XElement link = Save(presentation).Content.Descendants().Single(static element => element.Name.LocalName == "a");

        Assert.AreEqual(string.Empty, (string?)link.Attribute(XName.Get("href", "http://www.w3.org/1999/xlink")));
        Assert.AreEqual("go", link.Value);
        XElement listener = link.Descendants().Single(static element => element.Name.LocalName == "event-listener");
        Assert.AreEqual("dom:click next-page", string.Join(' ', listener.Attributes().Select(static attribute => attribute.Value)));
    }

    // PowerPoint has an action for a click and one for the pointer over the shape.
    [TestMethod]
    [Requirement("FR-ODP-129")]
    [Requirement("FR-ODP-381")]
    public void Save_ListenersOfAShape_AreKeptInOneElement()
    {
        XNamespace office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
        XNamespace script = "urn:oasis:names:tc:opendocument:xmlns:script:1.0";
        string listeners = Listener("dom:click", "first-page") + Listener("dom:mouseover", "next-page") + Listener("dom:dblclick", "last-page");
        using Presentation presentation = Load("<draw:rect draw:style-name=\"gr7\" svg:width=\"5cm\" svg:height=\"4cm\" svg:x=\"2cm\" svg:y=\"3cm\"><office:event-listeners xmlns:script=\"" + script.NamespaceName + "\">" + listeners + "</office:event-listeners></draw:rect>");
        Shape shape = presentation.Slides[0].Shapes.Shapes[0];
        Assert.AreEqual(Hyperlink.FirstSlide, shape.ClickAction);
        Assert.AreEqual(Hyperlink.NextSlide, shape.HoverAction);

        XElement saved = Save(presentation).Content.Descendants(office + "event-listeners").Single();

        CollectionAssert.AreEqual(
            s_listeners, saved.Elements(s_presentation + "event-listener").Select(listener => (string?)listener.Attribute(script + "event-name") + " " + (string?)listener.Attribute(s_presentation + "action")).ToArray());

        static string Listener(string name, string action)
        {
            return "<presentation:event-listener script:event-name=\"" + name + "\" presentation:action=\"" + action + "\"/>";
        }
    }

    // Programs encode the name of a master in the names of its styles in more than one way.
    [TestMethod]
    [Requirement("FR-ODP-053")]
    public void Save_StylesOfAMasterPage_KeepTheirNames()
    {
        string[] roles = ["title", "subtitle", "background", "backgroundobjects", "notes", .. Enumerable.Range(1, 9).Select(static level => "outline" + level.ToString(System.Globalization.CultureInfo.InvariantCulture))];
        using Presentation presentation = LoadWith(
            string.Concat(roles.Select(static role => "<style:style style:name=\"Spare-id-" + role + "\" style:family=\"presentation\"><style:graphic-properties draw:stroke=\"none\"/></style:style>")),
            "<style:style style:name=\"pr9\" style:family=\"presentation\" style:parent-style-name=\"Spare-id-title\"><style:graphic-properties fo:min-height=\"3cm\"/></style:style>",
            "<style:master-page style:name=\"Spare-id\" style:display-name=\"Nice name\" style:page-layout-name=\"PM1\"><draw:frame presentation:style-name=\"Spare-id-title\" svg:width=\"20cm\" svg:height=\"3cm\" svg:x=\"1cm\" svg:y=\"1cm\" presentation:class=\"title\" presentation:placeholder=\"true\"><draw:text-box/></draw:frame></style:master-page>",
            "</draw:page><draw:page draw:name=\"page2\" draw:master-page-name=\"Spare-id\"><draw:frame presentation:style-name=\"pr9\" svg:width=\"20cm\" svg:height=\"3cm\" svg:x=\"1cm\" svg:y=\"1cm\" presentation:class=\"title\"><draw:text-box><text:p>Title</text:p></draw:text-box></draw:frame>");

        (XDocument content, XDocument styles) = Save(presentation);

        string? name = (string?)content.Descendants(s_draw + "frame").Single().Attribute(s_presentation + "style-name");
        Assert.AreEqual("Spare-id-title", (string?)StyleOf(content, "presentation", name).Attribute(s_style + "parent-style-name"));
        Assert.IsNotNull(StyleOf(styles, "presentation", "Spare-id-title"));
    }

    // The model has one notes master. The notes pages of the other master pages are as the file has them, each with its own size.
    [TestMethod]
    [Requirement("FR-ODP-376")]
    public void Save_NotesOfMasterPages_KeepTheirSizeAndBackground()
    {
        const string Notes = "<presentation:notes style:page-layout-name=\"{0}\" draw:style-name=\"dp8\"><draw:page-thumbnail svg:width=\"8cm\" svg:height=\"6cm\" svg:x=\"2cm\" svg:y=\"2cm\" presentation:class=\"page\"/></presentation:notes>";
        using Presentation presentation = LoadWith(
            string.Empty,
            "<style:style style:name=\"dp8\" style:family=\"drawing-page\"><style:drawing-page-properties draw:fill=\"solid\" draw:fill-color=\"#00ff00\"/></style:style><style:page-layout style:name=\"PM2\"><style:page-layout-properties fo:page-width=\"21cm\" fo:page-height=\"29.7cm\"/></style:page-layout><style:page-layout style:name=\"PM3\"><style:page-layout-properties fo:page-width=\"15cm\" fo:page-height=\"20cm\"/></style:page-layout>",
            MasterWithNotes("One", "PM2") + MasterWithNotes("Two", "PM3"),
            Shapes);

        XDocument styles = Save(presentation).Styles;

        Assert.AreEqual("21cm", WidthOf("One"));
        Assert.AreEqual("15cm", WidthOf("Two"));
        Assert.AreEqual("#00ff00", BackgroundOf("One"));
        Assert.AreEqual("#00ff00", BackgroundOf("Two"));

        // The notes master is written anew after a change of a master, with the background that the model has.
        presentation.Masters[0].Name = "Renamed";
        styles = Save(presentation).Styles;
        Assert.AreEqual("#00ff00", BackgroundOf(null));

        string? BackgroundOf(string? master)
        {
            XElement notes = styles.Descendants(s_style + "master-page").First(page => master is null || (string?)page.Attribute(s_style + "name") == master).Element(s_presentation + "notes")!;
            return (string?)StyleOf(styles, "drawing-page", (string?)notes.Attribute(s_draw + "style-name")).Element(s_style + "drawing-page-properties")!.Attribute(s_draw + "fill-color");
        }

        static string MasterWithNotes(string name, string layout)
        {
            return "<style:master-page style:name=\"" + name + "\" style:page-layout-name=\"PM1\">" + Notes.Replace("{0}", layout, StringComparison.Ordinal) + "</style:master-page>";
        }

        string? WidthOf(string master)
        {
            XElement notes = styles.Descendants(s_style + "master-page").Single(page => (string?)page.Attribute(s_style + "name") == master).Element(s_presentation + "notes")!;
            return (string?)styles.Descendants(s_style + "page-layout").Single(layout => (string?)layout.Attribute(s_style + "name") == (string?)notes.Attribute(s_style + "page-layout-name"))
                .Element(s_style + "page-layout-properties")!.Attribute(XName.Get("page-width", "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0"));
        }
    }

    // A text in the place of the footer of a master page is the same on each slide. After a change a slide can have a footer of its own, which only the field shows.
    [TestMethod]
    [Requirement("FR-ODP-380")]
    [DataRow(false, 0)]
    [DataRow(true, 1)]
    public void Save_TextInTheFooterOfAMasterPage_IsAFieldOnlyAfterAChange(bool isChanged, int fields)
    {
        using Presentation presentation = LoadWith(
            string.Empty,
            string.Empty,
            "<style:master-page style:name=\"Other\" style:page-layout-name=\"PM1\"><draw:frame svg:width=\"6cm\" svg:height=\"1cm\" svg:x=\"9cm\" svg:y=\"19cm\" presentation:class=\"footer\"><draw:text-box><text:p>Fixed</text:p></draw:text-box></draw:frame></style:master-page>",
            Shapes);
        if (isChanged)
        {
            ((VectorShape)presentation.Slides[0].Shapes.Shapes[0]).TextBody!.SetText("Changed");
        }

        XDocument styles = Save(presentation).Styles;

        Assert.HasCount(fields, styles.Descendants(s_presentation + "footer").ToArray());
        Assert.HasCount(1 - fields, styles.Descendants(s_text + "p").Where(static text => text.Value == "Fixed" && !text.Elements(s_presentation + "footer").Any()).ToArray());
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
