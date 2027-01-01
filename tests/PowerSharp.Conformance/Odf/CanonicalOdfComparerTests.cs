// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Odf;

/// <summary>What the comparison of OpenDocument files takes for the same, and what is still a difference beside it (TR-ODP-002).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-ODP-002")]
public sealed class CanonicalOdfComparerTests
{
    private const string Set = "<anim:set smil:targetElement=\"a\" smil:attributeName=\"visibility\" smil:to=\"visible\"{0}/>";
    private const string Motion = "<anim:animateMotion smil:targetElement=\"a\" svg:path=\"M 0 0 L 1 1\"{0}/>";

    [TestMethod]
    [DataRow("<draw:g xml:id=\"a\" draw:id=\"a\"/>", "<draw:g xml:id=\"a\"/>", true)]
    [DataRow("<draw:g xml:id=\"a\" draw:id=\"b\"/>", "<draw:g xml:id=\"a\"/>", false)]
    [DataRow("<text:p xml:id=\"a\" text:id=\"a\"/>", "<text:p xml:id=\"a\"/>", true)]
    [DataRow("<text:p xml:id=\"a\" text:id=\"b\"/>", "<text:p xml:id=\"a\"/>", false)]
    [DataRow("<draw:text-box><text:p/></draw:text-box>", "<draw:text-box/>", true)]
    [DataRow("<draw:text-box><text:p/><text:p/></draw:text-box>", "<draw:text-box/>", false)]
    [DataRow("<draw:custom-shape><text:p/></draw:custom-shape>", "<draw:custom-shape/>", false)]
    [DataRow("<text:p><text:a xlink:href=\"\">A</text:a></text:p>", "<text:p>A</text:p>", true)]
    [DataRow("<text:p><text:a xlink:href=\"#A\">A</text:a></text:p>", "<text:p>A</text:p>", false)]
    [DataRow("<text:p><text:a xlink:href=\"\"><office:event-listeners/>A</text:a></text:p>", "<text:p>A</text:p>", false)]
    [DataRow("<text:p><text:span><text:a xlink:href=\"\"><office:event-listeners/>A</text:a></text:span></text:p>", "<text:p><text:a xlink:href=\"\"><office:event-listeners/><text:span>A</text:span></text:a></text:p>", true)]
    [DataRow("<office:styles/>", "", true)]
    [DataRow("<office:styles><style:default-style style:family=\"graphic\"/></office:styles>", "", false)]
    [DataRow("<office:font-face-decls/>", "", true)]
    [DataRow("<office:font-face-decls><style:font-face style:name=\"A\" svg:font-family=\"A\"/></office:font-face-decls>", "", false)]
    [DataRow("", "<office:font-face-decls><style:font-face style:name=\"A\" svg:font-family=\"A\"/></office:font-face-decls>", true)]
    [DataRow("<draw:frame style:rel-width=\"scale\"/>", "<draw:frame/>", false)]
    [DataRow("<draw:object-ole xlink:href=\"./Object 1\" xlink:show=\"replace\"/>", "<draw:object-ole xlink:href=\"Object 1/\"/>", true)]
    [DataRow("<draw:frame><draw:plugin xlink:href=\"\"/></draw:frame>", "<draw:frame/>", true)]
    [DataRow("<draw:frame><draw:plugin xlink:href=\"Media/a.wav\"/></draw:frame>", "<draw:frame/>", false)]
    [DataRow("<text:p>A<text:span><text:s/>B</text:span></text:p>", "<text:p>A<text:span> B</text:span></text:p>", true)]
    [DataRow("<text:p>A<text:s text:c=\"2\"/>B</text:p>", "<text:p>A B</text:p>", false)]
    [DataRow("<text:p><text:span>A</text:span><text:span>B</text:span></text:p>", "<text:p><text:span>AB</text:span></text:p>", true)]
    [DataRow("<text:p><text:span>A</text:span><text:span text:style-name=\"T\">B</text:span></text:p>", "<text:p><text:span>AB</text:span></text:p>", false)]
    [DataRow("<style:master-page style:name=\"A,-B\"/><draw:page draw:master-page-name=\"A,-B\"/>", "<style:master-page style:name=\"A_2C_-B\" style:display-name=\"A,-B\"/><draw:page draw:master-page-name=\"A_2C_-B\"/>", true)]
    [DataRow("<style:master-page style:name=\"A,-B\"/>", "<style:master-page style:name=\"A-B\"/>", false)]
    [DataRow("<style:master-page style:name=\"A,-B\"/>", "<style:master-page style:name=\"A_2C_-B\" style:display-name=\"A-B\"/>", false)]
    [DataRow("<draw:page draw:master-page-name=\"A,-B\"/>", "<draw:page draw:master-page-name=\"A_2C_-C\"/>", false)]
    [DataRow("<anim:par anim:id=\"a\"/><anim:set smil:begin=\"a.end+0s\"/>", "<anim:par xml:id=\"b\"/><anim:set smil:begin=\"b.end\"/>", true)]
    [DataRow("<anim:par xml:id=\"a\"/><anim:set smil:begin=\"a.end+1s\"/>", "<anim:par xml:id=\"a\"/><anim:set smil:begin=\"a.end\"/>", false)]
    [DataRow("<text:p text:id=\"a\"/>", "<text:p xml:id=\"a\"/>", true)]
    [DataRow("<office:styles><draw:stroke-dash draw:name=\"A\"/></office:styles>", "", true)]
    [DataRow("<draw:object><text:p/><office:document office:version=\"1.2\"/></draw:object>", "<draw:object><office:document office:version=\"1.3\"/><text:p/></draw:object>", true)]
    [DataRow("<draw:object><text:p>A</text:p></draw:object>", "<draw:object/>", false)]
    [DataRow("<draw:connector/>", "<draw:connector svg:viewBox=\"0 0 1 1\"/>", true)]
    [DataRow("<draw:connector/>", "<draw:connector svg:viewBox=\"0 0 1 1\" svg:d=\"M0 0\"/>", false)]
    [DataRow("<text:p>A \n B</text:p>", "<text:p>A B</text:p>", true)]
    [DataRow("<text:p>A <text:span> B</text:span></text:p>", "<text:p>A <text:span>B</text:span></text:p>", true)]
    [DataRow("<office:master-styles><style:master-page style:name=\"A\"/><style:handout-master/></office:master-styles>", "<office:master-styles><style:handout-master/><style:master-page style:name=\"A\"/></office:master-styles>", true)]
    [DataRow("<office:styles><draw:fill-image draw:name=\"A\"/></office:styles>", "", true)]
    [DataRow("<office:styles><draw:fill-image draw:name=\"A\"/></office:styles><draw:g draw:fill-image-name=\"A\"/>", "<draw:g draw:fill-image-name=\"A\"/>", false)]
    [DataRow("<draw:g xml:id=\"a\"/><draw:connector draw:end-shape=\"a\"/>", "<draw:g xml:id=\"b\"/><draw:connector draw:end-shape=\"b\"/>", true)]
    [DataRow("<draw:g xml:id=\"a\"/><draw:g xml:id=\"b\"/><draw:connector draw:start-shape=\"b\" draw:end-shape=\"a\"/>", "<draw:g xml:id=\"a\"/><draw:g xml:id=\"b\"/><draw:connector draw:start-shape=\"a\" draw:end-shape=\"b\"/>", false)]
    public void Element_ThatSaysNothing_IsNoDifference(string first, string second, bool isSame)
    {
        AssertSame(first, second, isSame);
    }

    [TestMethod]
    [DataRow(Set, " smil:additive=\"base\"", "", true)]
    [DataRow(Set, " smil:additive=\"none\"", "", true)]
    [DataRow(Set, " smil:additive=\"sum\"", "", false)]
    [DataRow(Set, " smil:additive=\"other\"", "", false)]
    [DataRow(Motion, "", " smil:attributeName=\"x,y\"", true)]
    [DataRow(Motion, "", " smil:attributeName=\"x\"", false)]
    [DataRow("<text:a xlink:href=\"#A\"{0}/>", " xlink:type=\"simple\" text:visited-style-name=\"\"", "", true)]
    [DataRow("<draw:gradient{0}/>", " draw:angle=\"0\" draw:border=\"0%\"", " draw:angle=\"0deg\"", true)]
    [DataRow("<draw:gradient{0}/>", " draw:angle=\"900\"", " draw:angle=\"90deg\"", false)]
    [DataRow("<draw:connector{0}/>", " draw:type=\"standard\"", "", true)]
    [DataRow("<draw:connector{0}/>", " draw:type=\"line\"", "", false)]
    [DataRow("<text:date{0}/>", " text:date-value=\"2027-01-01\"", "", true)]
    [DataRow("<text:date text:fixed=\"true\"{0}/>", " text:date-value=\"2027-01-01\"", "", false)]
    [DataRow("<anim:par{0}/>", " presentation:group-id=\"0\"", "", true)]
    [DataRow("<anim:par{0}/>", " presentation:group-id=\"1\"", "", false)]
    [DataRow("<draw:g{0}/>", " svg:x=\"-0.0001cm\"", " svg:x=\"0cm\"", true)]
    [DataRow("<draw:g{0}/>", " svg:x=\"-0.001cm\"", " svg:x=\"0cm\"", false)]
    public void Attribute_WithItsDefault_IsNoDifference(string element, string first, string second, bool isSame)
    {
        AssertSame(element.Replace("{0}", first, StringComparison.Ordinal), element.Replace("{0}", second, StringComparison.Ordinal), isSame);
    }

    [TestMethod]
    [DataRow("skewX (7.75778871992116E-017) rotate (0.523598775598299) translate (1.402cm 3.768cm)", "rotate (0.523598776) translate (1.402cm 3.768cm)", true)]
    [DataRow("skewX (0.000001) rotate (0.5)", "rotate (0.5)", false)]
    [DataRow("rotate (0.5)", "rotate (0.500001)", false)]
    [DataRow("rotate (0) translate (1cm 2cm)", "translate (1cm 2cm)", false)]
    [DataRow("translate(-1.11111in -0.625in) rotate(-0.5236) translate(1.94444in 1.45833in)", "rotate (-0.523599939) translate (3.289cm 0.918cm)", true)]
    [DataRow("translate(-1.11111in -0.625in) rotate(-0.5236) translate(1.94444in 1.45833in)", "rotate (-0.523599939) translate (3.289cm 0.928cm)", false)]
    [DataRow("rotate (-5.65999)", "rotate (0.623195307)", true)]
    public void Transform_WithRoundingErrors_IsNoDifference(string first, string second, bool isSame)
    {
        AssertSame("<draw:g draw:transform=\"" + first + "\"/>", "<draw:g draw:transform=\"" + second + "\"/>", isSame);
    }

    private static void AssertSame(string first, string second, bool isSame)
    {
        IReadOnlyList<OdfDifference> differences = CanonicalOdfComparer.Compare(File(first), File(second));
        Assert.AreEqual(isSame, differences.Count == 0, string.Join("; ", differences));
    }

    private static byte[] File(string content)
    {
        return Encoding.UTF8.GetBytes("<office:document xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\""
            + " xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" xmlns:draw=\"urn:oasis:names:tc:opendocument:xmlns:drawing:1.0\" xmlns:presentation=\"urn:oasis:names:tc:opendocument:xmlns:presentation:1.0\" xmlns:anim=\"urn:oasis:names:tc:opendocument:xmlns:animation:1.0\""
            + " xmlns:smil=\"urn:oasis:names:tc:opendocument:xmlns:smil-compatible:1.0\" xmlns:svg=\"urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0\" xmlns:xlink=\"http://www.w3.org/1999/xlink\">" + content + "</office:document>");
    }
}
