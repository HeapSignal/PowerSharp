// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;

namespace PowerSharp.Testing.Tests.Conformance;

/// <summary>
/// PDF files of one blank page for the tests of the veraPDF hook (TR-TST-012), written here so that they depend on no exporter: a PDF/A-4 and a PDF/UA-2 file that conform, and for each one that
/// declares the same and breaks a rule. veraPDF judges them in the nightly job.
/// </summary>
internal static class PdfFixtures
{
    private const string PdfA4 = "<rdf:Description rdf:about=\"\" xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\"><pdfaid:part>4</pdfaid:part><pdfaid:rev>2020</pdfaid:rev></rdf:Description>";

    private const string PdfUa2 =
        "<rdf:Description rdf:about=\"\" xmlns:pdfuaid=\"http://www.aiim.org/pdfua/ns/id/\"><pdfuaid:part>2</pdfuaid:part><pdfuaid:rev>2024</pdfuaid:rev></rdf:Description>"
        + "<rdf:Description rdf:about=\"\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Blank page</rdf:li></rdf:Alt></dc:title></rdf:Description>";

    /// <summary>A PDF/A-4 file that conforms.</summary>
    public static byte[] GoodPdfA4()
    {
        return Write(PdfA4, string.Empty, [], hasId: true);
    }

    /// <summary>A PDF/A-4 file whose trailer has no <c>/ID</c> (ISO 19005-4, 6.1.3).</summary>
    public static byte[] BadPdfA4()
    {
        return Write(PdfA4, string.Empty, [], hasId: false);
    }

    /// <summary>A PDF/UA-2 file that conforms.</summary>
    public static byte[] GoodPdfUa2()
    {
        return Tagged("/Lang(en-US)/ViewerPreferences<</DisplayDocTitle true>>");
    }

    /// <summary>A PDF/UA-2 file without a language (ISO 14289-2, 8.4.4) that does not show its title (8.11.2).</summary>
    public static byte[] BadPdfUa2()
    {
        return Tagged(string.Empty);
    }

    /// <summary>Wraps descriptions into an XMP packet.</summary>
    public static string Packet(string descriptions)
    {
        return "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">" + descriptions + "</rdf:RDF></x:xmpmeta>";
    }

    // Objects 5 to 7 are the structure: the tree, the Document element and the namespace of PDF 2.0.
    private static byte[] Tagged(string catalog)
    {
        return Write(
            PdfUa2,
            "/MarkInfo<</Marked true>>/StructTreeRoot 5 0 R" + catalog,
            [
                "<</Type/StructTreeRoot/K 6 0 R/Namespaces[7 0 R]>>",
                "<</Type/StructElem/S/Document/P 5 0 R/NS 7 0 R>>",
                "<</Type/Namespace/NS(http://iso.org/pdf2/ssn)>>",
            ],
            hasId: true);
    }

    private static byte[] Write(string descriptions, string catalog, string[] more, bool hasId)
    {
        string packet = "<?xpacket begin=\"\uFEFF\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>\n" + Packet(descriptions) + "\n<?xpacket end=\"r\"?>";
        string[] objects =
        [
            "<</Type/Catalog/Pages 2 0 R/Metadata 4 0 R" + catalog + ">>",
            "<</Type/Pages/Kids[3 0 R]/Count 1>>",
            "<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 100]/Resources<<>>>>",
            string.Create(CultureInfo.InvariantCulture, $"<</Type/Metadata/Subtype/XML/Length {Encoding.UTF8.GetByteCount(packet)}>>\nstream\n{packet}\nendstream"),
            .. more,
        ];
        using var output = new MemoryStream();
        Append("%PDF-2.0\n");
        output.Write([(byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n']);
        long[] offsets = new long[objects.Length];
        for (int i = 0; i < objects.Length; i++)
        {
            offsets[i] = output.Position;
            Append(string.Create(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n"));
        }

        long table = output.Position;
        Append(string.Create(CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n"));
        foreach (long offset in offsets)
        {
            Append(offset.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        }

        const string Id = "/ID[<00112233445566778899AABBCCDDEEFF><00112233445566778899AABBCCDDEEFF>]";
        Append(string.Create(CultureInfo.InvariantCulture, $"trailer\n<</Size {objects.Length + 1}/Root 1 0 R{(hasId ? Id : string.Empty)}>>\nstartxref\n{table}\n%%EOF\n"));
        return output.ToArray();

        void Append(string text)
        {
            output.Write(Encoding.UTF8.GetBytes(text));
        }
    }
}
