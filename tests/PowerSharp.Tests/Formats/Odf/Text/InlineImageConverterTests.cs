// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Equations;
using PowerSharp.Formats;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Builder;
using PowerSharp.Tests.Formats.Odf.Media;

namespace PowerSharp.Tests.Formats.Odf.Text;

[TestClass]
public sealed class InlineImageConverterTests
{
    private const string Inline = "<draw:frame text:anchor-type=\"as-char\" svg:width=\"1cm\" svg:height=\"0.5cm\"><draw:image xlink:href=\"Pictures/a.png\"/></draw:frame>";

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-259")]
    public void ImageInText_IsAPictureBesideTheShape()
    {
        using var run = OdfPackageRun.Open(("Pictures/a.png", TestPng.Create(4, 2), "image/png"));
        _ = run.Shape(
            OdfPackageRun.Frame("<draw:text-box><text:p>one</text:p><text:p>four" + Inline + "more</text:p></draw:text-box>")
            + "<draw:rect svg:x=\"9cm\" svg:y=\"9cm\" svg:width=\"1cm\" svg:height=\"1cm\"/>");
        ShapeList shapes = run.Read.Presentation.Slides[0].Shapes.Shapes;
        Assert.HasCount(3, shapes);
        var box = (VectorShape)shapes[0];
        var picture = (PictureShape)shapes[1];
        Assert.AreEqual("fourmore", string.Concat(box.TextBody!.Paragraphs[1].Runs.Select(static run => run.Text)));

        // The insets, four characters of half their size, and one line of 1.2 times its size, from the corner of the box.
        long size = (box.TextBody.Paragraphs[1].Runs.First().Properties.Size ?? new Length(18 * 12_700)).Emu;
        long left = box.TextBody.Properties.InsetLeft?.Emu ?? 91_440;
        long top = box.TextBody.Properties.InsetTop?.Emu ?? 45_720;
        Assert.AreEqual((OdfReadRun.Cm(1) + left + (2 * size), OdfReadRun.Cm(2) + top + (size * 12 / 10), OdfReadRun.Cm(1), OdfReadRun.Cm(0.5)), OdfReadRun.Box(picture));
        Assert.AreEqual(1, run.Read.Count("PS2325"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-259")]
    public void ImageInAGroup_StaysInTheGroup()
    {
        using var run = OdfPackageRun.Open(("Pictures/a.png", TestPng.Create(4, 2), "image/png"));
        var group = (ShapeGroup)run.Shape("<draw:g><draw:rect svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"5cm\" svg:height=\"2cm\"><text:p>" + Inline + "</text:p></draw:rect></draw:g>");
        Assert.HasCount(2, group.Shapes);
        Assert.IsInstanceOfType<PictureShape>(group.Shapes[1]);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-259")]
    public void OtherFrameInText_IsKept()
    {
        using var run = OdfPackageRun.Open();
        var shape = (VectorShape)run.Shape(OdfPackageRun.Frame("<draw:text-box><text:p>a<draw:frame><draw:text-box/></draw:frame>b</text:p></draw:text-box>"));
        Assert.IsInstanceOfType<PreservedInline>(shape.TextBody!.Paragraphs[0].Items[1]);
        Assert.AreEqual(0, run.Read.Count("PS2325"));
    }

    // PowerPoint writes an equation in a text as a frame that stands in it like a character.
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-407")]
    [DataRow(false)]
    [DataRow(true)]
    public void FormulaInText_IsAnEquationOfTheText(bool isEdited)
    {
        const string Frame = "<draw:frame text:anchor-type=\"as-char\" svg:width=\"0.2in\" svg:height=\"0.5in\" style:rel-width=\"scale\"><draw:object><math xmlns=\"http://www.w3.org/1998/Math/MathML\"><mfrac><mi>a</mi><mi>b</mi></mfrac></math></draw:object></draw:frame>";
        using var presentation = Presentation.Create();
        VectorShape box = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddTextBox(new Rect2D(Length.Zero, Length.Zero, Length.FromCentimeters(9), Length.FromCentimeters(3)), "before|after");
        using var loaded = Presentation.Load(new MemoryStream(Encoding.UTF8.GetBytes(Save(presentation).Replace("|", Frame, StringComparison.Ordinal))));

        Paragraph paragraph = TextOf(loaded);
        Assert.AreEqual("before", ((Run)paragraph.Items[0]).Text);
        Assert.Contains("\\frac", MathConverter.ToLatex(((EquationItem)paragraph.Items[1]).Content));
        Assert.AreEqual("after", ((Run)paragraph.Items[2]).Text);
        if (isEdited)
        {
            ((Run)paragraph.Items[2]).Text = "changed";
        }

        string written = Save(loaded);

        Assert.Contains("text:anchor-type=\"as-char\"", written);
        Assert.Contains("rel-width=\"scale\"", written);
        using var again = Presentation.Load(new MemoryStream(Encoding.UTF8.GetBytes(written)));
        Assert.IsInstanceOfType<EquationItem>(TextOf(again).Items[1]);

        static Paragraph TextOf(Presentation deck)
        {
            return deck.Slides[0].Shapes.Shapes.OfType<VectorShape>().Single(static shape => shape.TextBody?.Paragraphs[0].Items.Count == 3).TextBody!.Paragraphs[0];
        }

        static string Save(Presentation deck)
        {
            using var stream = new MemoryStream();
            deck.Save(stream, DocumentFormat.Fodp);
            return Encoding.UTF8.GetString(stream.ToArray());
        }
    }

    // 10 pt text in a body 60 pt wide without insets: 12 characters to a line of 12 pt.
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-259")]
    [DataRow(0, 0, 0, 0)]
    [DataRow(0, 13, 5, 12)]
    [DataRow(1, 0, 0, 36, DisplayName = "after a paragraph of 25 characters")]
    [DataRow(1, 25, 5, 60)]
    public void Position_FollowsTheCharacters(int paragraph, int characters, int x, int y)
    {
        var body = new TextBody();
        body.Properties.InsetLeft = body.Properties.InsetTop = body.Properties.InsetRight = body.Properties.InsetBottom = Length.Zero;
        body.Paragraphs[0].AppendRun(new string('a', 25)).Properties.Size = Length.FromPoints(10);
        body.AddParagraph(new Paragraph()).AppendRun(new string('b', 30)).Properties.Size = Length.FromPoints(10);
        Point2D place = InlineImageConverter.GetPosition(body, body.Paragraphs[paragraph], characters, new Size2D(Length.FromPoints(60), Length.FromPoints(100)));
        Assert.AreEqual(new Point2D(Length.FromPoints(x), Length.FromPoints(y)), place);
    }
}
