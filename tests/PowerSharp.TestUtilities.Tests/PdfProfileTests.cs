// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Tests.Conformance;

namespace PowerSharp.Testing.Tests;

/// <summary>Tests of <see cref="PdfProfiles"/>: the declared conformance selects the profile (T36.14.03, FR-TST-342).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-342")]
public sealed class PdfProfileTests
{
    private const string PdfA = "xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\"";
    private const string PdfUa = "xmlns:pdfuaid=\"http://www.aiim.org/pdfua/ns/id/\"";

    [TestMethod]
    [DataRow("1", "A", "1a")]
    [DataRow("1", "B", "1b")]
    [DataRow("2", "A", "2a")]
    [DataRow("2", "B", "2b")]
    [DataRow("2", "U", "2u")]
    [DataRow("3", "A", "3a")]
    [DataRow("3", "B", "3b")]
    [DataRow("3", "U", "3u")]
    [DataRow("4", null, "4")]
    [DataRow("4", "E", "4e")]
    [DataRow("4", "F", "4f")]
    public void PdfA_IsReadFromElementsAndAttributes(string part, string? level, string flavour)
    {
        string elements = PdfFixtures.Packet($"<rdf:Description rdf:about=\"\" {PdfA}><pdfaid:part>{part}</pdfaid:part>{(level is null ? "" : $"<pdfaid:conformance>{level}</pdfaid:conformance>")}</rdf:Description>");
        string attributes = PdfFixtures.Packet($"<rdf:Description rdf:about=\"\" {PdfA} pdfaid:part=\"{part}\"{(level is null ? "" : $" pdfaid:conformance=\"{level}\"")}/>");

        Assert.AreEqual(flavour, PdfProfiles.FromXmp(elements).Single().Flavour);
        Assert.AreEqual(flavour, PdfProfiles.FromXmp(attributes).Single().Flavour);
        Assert.AreEqual(flavour, PdfProfiles.FromCompliance("pdfa-" + flavour).Single().Flavour);
    }

    [TestMethod]
    [DataRow("1", "ua1")]
    [DataRow("2", "ua2")]
    public void PdfUa_IsRead(string part, string flavour)
    {
        Assert.AreEqual(flavour, PdfProfiles.FromXmp(PdfFixtures.Packet($"<rdf:Description rdf:about=\"\" {PdfUa}><pdfuaid:part>{part}</pdfuaid:part></rdf:Description>")).Single().Flavour);
        Assert.AreEqual(flavour, PdfProfiles.FromCompliance("pdfua-" + part).Single().Flavour);
    }

    [TestMethod]
    public void SeveralDeclarations_SelectAllProfiles()
    {
        string xmp = PdfFixtures.Packet(
            $"<rdf:Description rdf:about=\"\" {PdfUa} {PdfA} pdfuaid:part=\"2\" pdfaid:part=\"4\"/>"
            + "<rdf:Description rdf:about=\"\" xmlns:pdfd=\"http://pdfa.org/declarations/\"><pdfd:declarations><rdf:Bag><rdf:li rdf:parseType=\"Resource\">"
            + "<pdfd:conformsTo>http://pdfa.org/declarations/wtpdf#accessibility1.0</pdfd:conformsTo></rdf:li></rdf:Bag></pdfd:declarations></rdf:Description>");

        Assert.AreEqual("4 ua2 wt1a", string.Join(' ', PdfProfiles.FromXmp(xmp).Select(static profile => profile.Flavour)));
        Assert.AreEqual("4 ua2 wt1a", string.Join(' ', PdfProfiles.FromCompliance("pdfa-4+pdfua-2+wtpdf-accessibility").Select(static profile => profile.Flavour)));
    }

    [TestMethod]
    public void PlainFile_DeclaresNothing()
    {
        Assert.IsEmpty(PdfProfiles.FromXmp(PdfFixtures.Packet("")));
        Assert.IsEmpty(PdfProfiles.FromCompliance("pdf-1.7"));
        Assert.IsNull(PdfProfiles.FromMetadata("%PDF-1.7"u8));
    }

    [TestMethod]
    [DataRow("5", "B")]
    [DataRow("2", "X")]
    [DataRow("4", "B")]
    public void PartOrLevelThatDoesNotExist_IsRefused(string part, string level)
    {
        FormatException exception = Assert.ThrowsExactly<FormatException>(() => PdfProfiles.FromXmp(PdfFixtures.Packet($"<rdf:Description rdf:about=\"\" {PdfA} pdfaid:part=\"{part}\" pdfaid:conformance=\"{level}\"/>")));

        Assert.Contains("PDF/A-" + part, exception.Message);
        _ = Assert.ThrowsExactly<ArgumentException>(() => PdfProfiles.FromCompliance("pdfa-9z"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => PdfProfiles.FromCompliance("docx"));
    }

    // Only the metadata of the document counts: that of a picture stands before it.
    [TestMethod]
    public void LastPacketOfTheFile_Counts()
    {
        string picture = PdfFixtures.Packet($"<rdf:Description rdf:about=\"\" {PdfA} pdfaid:part=\"1\" pdfaid:conformance=\"B\"/>");

        Assert.AreEqual("4", PdfProfiles.FromMetadata([.. Encoding.UTF8.GetBytes(picture), .. PdfFixtures.GoodPdfA4()])!.Single().Flavour);
    }

    [TestMethod]
    public void MismatchOfDeclaredAndValidatedProfile_Fails()
    {
        byte[] file = PdfFixtures.GoodPdfA4();

        PdfValidation.AssertDeclares(file, PdfProfiles.Get("4"), "fixture");
        AssertFailedException other = Assert.ThrowsExactly<AssertFailedException>(() => PdfValidation.AssertDeclares(file, PdfProfiles.Get("2b"), "fixture"));
        AssertFailedException none = Assert.ThrowsExactly<AssertFailedException>(() => PdfValidation.AssertDeclares("%PDF-1.7"u8, PdfProfiles.Get("2b"), "fixture"));

        Assert.Contains("is to be checked as PDF/A-2b and declares PDF/A-4.", other.Message);
        Assert.Contains("declares no conformance", none.Message);
    }

    // The metadata of an encrypted file is encrypted too, so only veraPDF can read what it declares.
    [TestMethod]
    public void EncryptedFile_IsLeftToVeraPdf()
    {
        PdfValidation.AssertDeclares("%PDF-1.7 trailer<</Encrypt 5 0 R>>"u8, PdfProfiles.Get("ua1"), "fixture");
    }
}
