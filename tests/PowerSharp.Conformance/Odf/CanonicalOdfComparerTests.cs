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
    [DataRow("<office:styles/>", "", true)]
    [DataRow("<office:styles><style:default-style style:family=\"graphic\"/></office:styles>", "", false)]
    [DataRow("<office:font-face-decls/>", "", true)]
    [DataRow("<office:font-face-decls><style:font-face style:name=\"A\" svg:font-family=\"A\"/></office:font-face-decls>", "", false)]
    [DataRow("", "<office:font-face-decls><style:font-face style:name=\"A\" svg:font-family=\"A\"/></office:font-face-decls>", true)]
    [DataRow("<draw:frame style:rel-width=\"scale\"/>", "<draw:frame/>", false)]
    [DataRow("<draw:object-ole xlink:href=\"./Object 1\" xlink:show=\"replace\"/>", "<draw:object-ole xlink:href=\"Object 1/\"/>", true)]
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
    public void Attribute_WithItsDefault_IsNoDifference(string element, string first, string second, bool isSame)
    {
        AssertSame(element.Replace("{0}", first, StringComparison.Ordinal), element.Replace("{0}", second, StringComparison.Ordinal), isSame);
    }

    [TestMethod]
    [DataRow("skewX (7.75778871992116E-017) rotate (0.523598775598299) translate (1.402cm 3.768cm)", "rotate (0.523598776) translate (1.402cm 3.768cm)", true)]
    [DataRow("skewX (0.000001) rotate (0.5)", "rotate (0.5)", false)]
    [DataRow("rotate (0.5)", "rotate (0.500001)", false)]
    [DataRow("rotate (0) translate (1cm 2cm)", "translate (1cm 2cm)", false)]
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
            + " xmlns:draw=\"urn:oasis:names:tc:opendocument:xmlns:drawing:1.0\" xmlns:anim=\"urn:oasis:names:tc:opendocument:xmlns:animation:1.0\""
            + " xmlns:smil=\"urn:oasis:names:tc:opendocument:xmlns:smil-compatible:1.0\" xmlns:svg=\"urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0\" xmlns:xlink=\"http://www.w3.org/1999/xlink\">" + content + "</office:document>");
    }
}
