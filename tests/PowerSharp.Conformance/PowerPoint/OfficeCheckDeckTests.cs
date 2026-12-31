// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Charts;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Vba;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.PowerPoint;

/// <summary>
/// Decks for checks that only Office can make: what PowerPoint says about each kind of signature (T32.06.07, T32.17.02), whether it compiles a macro project again that was edited
/// here (T33.10.04), and whether PowerPoint and Excel open what comes from a workbook (T31.29.06). <see cref="PowerPointDecks"/> writes them for eng/windows/Run-WindowsTasks.ps1;
/// without PowerPoint the tests check that the decks load.
/// </summary>
[TestClass]
public sealed class OfficeCheckDeckTests
{
    [TestMethod]
    [DataRow("rsa-sha256", DocumentFormat.Pptx)]
    [DataRow("rsa-sha384", DocumentFormat.Pptx)]
    [DataRow("rsa-sha512", DocumentFormat.Pptx)]
    [DataRow("ecdsa-sha256", DocumentFormat.Pptx)]
    [DataRow("ecdsa-sha384", DocumentFormat.Pptx)]
    [DataRow("ecdsa-sha512", DocumentFormat.Pptx)]
    [DataRow("rsa-sha256", DocumentFormat.Ppt)]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void SignedDeck_HasOneSignatureAfterLoading(string algorithm, DocumentFormat format)
    {
        var hash = new HashAlgorithmName(algorithm[(algorithm.IndexOf('-', StringComparison.Ordinal) + 1)..].ToUpperInvariant());
        using X509Certificate2 certificate = MakeCertificate(algorithm.StartsWith("ecdsa", StringComparison.Ordinal), hash);
        using var deck = Presentation.Create();
        _ = deck.Slides.Add(deck.Masters[0].Layouts[0]);
        deck.Security.Signatures.Add(new SignatureRequest(certificate) { Hash = hash });
        byte[] content = Save(deck, format);
#pragma warning disable CA1308 // The extension of a file.
        string extension = format.ToString().ToLowerInvariant();
#pragma warning restore CA1308
        PowerPointDecks.Write("signed/" + extension, algorithm + "." + extension, content);
        using var loaded = Presentation.Load(content);
        Assert.HasCount(1, loaded.Security.Signatures);
    }

    [TestMethod]
    [DataRow("new-project")]
    [DataRow("edited-twice")]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void MacroDeck_KeepsTheFunctionThatPowerPointRuns(string name)
    {
        using var deck = Presentation.Create();
        _ = deck.Slides.Add(deck.Masters[0].Layouts[0]);
        MacroProject project = deck.EnsureVbaProject();
        project.Modules.AddStandardModule("Module1").SourceCode += "Public Function Probe() As String\r\n    Probe = \"" + (name == "new-project" ? "ran" : "old") + "\"\r\nEnd Function\r\n";
        byte[] content = Save(deck, DocumentFormat.Pptm);
        if (name == "edited-twice")
        {
            using var again = Presentation.Load(content);
            MacroModule edited = again.MacroProject!.Modules.Single(static module => module.Name == "Module1");
            edited.SourceCode = edited.SourceCode.Replace("\"old\"", "\"ran\"", StringComparison.Ordinal);
            content = Save(again, DocumentFormat.Pptm);
        }

        PowerPointDecks.Write("vba-recompile", name + ".pptm", content);
        using var loaded = Presentation.Load(content);
        Assert.Contains("Probe = \"ran\"", loaded.MacroProject!.Modules.Single(static module => module.Name == "Module1").SourceCode);
    }

    [TestMethod]
    [Requirement("TR-IMP-014")]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void ImportedWorkbooks_HaveTheirTablesAndChartsAfterLoading()
    {
        using var deck = Presentation.Create();
        int tables = 0, charts = 0;
        foreach (string name in new[] { "excel-formats", "excel-styles", "excel-hidden", "excel-charts" })
        {
            CorpusFile file = CorpusApi.Default.Get("team-authored/" + name);
            if (!file.IsCached)
            {
                Assert.Inconclusive(file.Id + " is not in the cache; run: " + CorpusApi.FetchCommand);
            }

            using var stream = new MemoryStream(file.ReadAllBytes(), writable: false);
            using var workbook = Workbook.Open(stream);
            foreach (WorkbookSheet sheet in workbook.Worksheets)
            {
                _ = WorkbookImporter.ImportTable(AddSlide(deck), workbook, sheet.Name + "!A1:F12");
                tables++;
                foreach (WorkbookChartInfo chart in sheet.Charts)
                {
                    _ = WorkbookImporter.ImportChart(AddSlide(deck), workbook, new WorkbookChartSelector(sheet.Name, Index: chart.Index));
                    charts++;
                }
            }
        }

        byte[] content = Save(deck, DocumentFormat.Pptx);
        PowerPointDecks.Write("import", "excel.pptx", content);
        using var loaded = Presentation.Load(content);
        Shape[] shapes = [.. loaded.Slides.SelectMany(static slide => slide.Shapes.Shapes)];
        Assert.AreEqual((5, 7), (tables, charts));
        Assert.AreEqual((tables, charts), (shapes.OfType<Table>().Count(), shapes.OfType<ChartShape>().Count()));
    }

    private static ShapeList AddSlide(Presentation deck)
    {
        return deck.Slides.Add(deck.Masters[0].Layouts.Single(static layout => layout.Name == "Blank")).Shapes.Shapes;
    }

    private static X509Certificate2 MakeCertificate(bool isEc, HashAlgorithmName hash)
    {
        using var rsa = RSA.Create(2048);
        // The curve that belongs to the hash.
        using var ec = ECDsa.Create(hash == HashAlgorithmName.SHA384 ? ECCurve.NamedCurves.nistP384 : hash == HashAlgorithmName.SHA512 ? ECCurve.NamedCurves.nistP521 : ECCurve.NamedCurves.nistP256);
        CertificateRequest request = isEc ? new CertificateRequest("CN=PowerSharp Test Signer", ec, hash) : new CertificateRequest("CN=PowerSharp Test Signer", rsa, hash, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, critical: true));
        DateTimeOffset now = DateTimeOffset.UtcNow;
        return request.CreateSelfSigned(now.AddDays(-1), now.AddDays(365));
    }

    private static byte[] Save(Presentation deck, DocumentFormat format)
    {
        using var output = new MemoryStream();
        deck.Save(output, format);
        return output.ToArray();
    }
}
