// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Vba;

namespace PowerSharp.Conformance.PowerPoint;

/// <summary>
/// Decks for checks that only Office can make: what PowerPoint says about each kind of signature (T32.06.07, T32.17.02), and whether it compiles a macro project again that was
/// edited here (T33.10.04). <see cref="PowerPointDecks"/> writes them for eng/windows/Run-WindowsTasks.ps1; without PowerPoint the tests check that the decks load.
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

    private static X509Certificate2 MakeCertificate(bool isEc, HashAlgorithmName hash)
    {
        using var rsa = RSA.Create(2048);
        using var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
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
