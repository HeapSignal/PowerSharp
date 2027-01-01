// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Formats;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Tests.Security.Signatures;
using PowerSharp.Vba;
using PowerSharp.Vba.Compression;
using PowerSharp.Vba.Signatures;

namespace PowerSharp.Tests.Vba.Interop;

/// <summary>
/// Two macro projects that PowerPoint 16.0 build 20729 signed with a throwaway certificate (T33.07.01, T33.10.03, T33.11.01): the hashes of the three schemes are those that
/// PowerSharp computes, a change is found, the signatures survive a save, and a signature of PowerSharp has the structure of theirs.
/// </summary>
/// <remarks>
/// The account name in a library path of the PPT was replaced before the file entered the corpus. Only the V3 scheme covers that path, so its signature tells a changed project there; the
/// original, which is not kept, had the hash that <see cref="VbaContentHasher"/> computes.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-VBA-005")]
public sealed class PowerPointMacroSignatureTests
{
    private const string Package = "team-authored/macro-signature-pptm";
    private const string Binary = "team-authored/macro-signature-ppt";

    private static byte[] Corpus(string id)
    {
        CorpusFile? file = PowerSharp.Testing.Corpus.Corpus.Query("feature:macro-signature").FirstOrDefault(candidate => candidate.Id == id);
        if (file is null)
        {
            Assert.Inconclusive("The corpus has no entry " + id + ".");
        }

        return file.ReadAllBytes();
    }

    private static OperationScope Scope()
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
    }

    private static VerificationOptions Options(params X509Certificate2[] trusted)
    {
        return SigningTestPackage.Trusting(trusted) with { VerificationTime = new DateTimeOffset(2027, 1, 2, 0, 0, 0, TimeSpan.Zero) };
    }

    private static IReadOnlyList<DocumentSignature> Verify(byte[] file, params X509Certificate2[] trusted)
    {
        using var deck = Presentation.Load(file);
        return deck.Security.Signatures.Verify(Options(trusted));
    }

    private static string Problems(DocumentSignature signature)
    {
        return string.Join("|", signature.Problems.Select(static problem => problem.Kind));
    }

    private static byte[] Save(Presentation presentation, DocumentFormat format)
    {
        using var output = new MemoryStream();
        presentation.Save(output, format);
        return output.ToArray();
    }

    private static SignedCms Cms(ReadOnlyMemory<byte> stored)
    {
        var cms = new SignedCms();
        cms.Decode(VbaSignatureBlob.Read(stored)!.Signature.Span);
        return cms;
    }

    // MODULEOFFSET (0x0031) of the first module, which is Module1 in both files.
    private static int Module1Offset(CompoundFile file)
    {
        CfbStreamEntry stream = file.Root.GetStorage("VBA")!.GetStream("dir")!;
        byte[] stored = new byte[stream.Length];
        using (Stream content = stream.OpenRead())
        {
            content.ReadExactly(stored);
        }

        using VbaDecompressedBuffer dir = VbaDecompressor.Decompress(stored);
        int record = dir.Span.IndexOf((byte[])[0x31, 0, 4, 0, 0, 0]);
        return BinaryPrimitives.ReadInt32LittleEndian(dir.Span[(record + 6)..]);
    }

    [TestMethod]
    [Requirement("FR-VBA-123")]
    public void TheThreeSignaturesOfAPackage_AreIntact_AndOnlyTheirCertificateIsUntrusted()
    {
        byte[] file = Corpus(Package);

        IReadOnlyList<DocumentSignature> signatures = Verify(file);

        Assert.AreEqual(
            "WeakAlgorithm|CertificateUntrusted; CertificateUntrusted; CertificateUntrusted", string.Join("; ", signatures.Select(Problems)), "Legacy, agile and V3.");
        IReadOnlyList<DocumentSignature> trusted = Verify(file, signatures[0].Certificate!);
        Assert.AreEqual("Valid Valid Valid", string.Join(" ", trusted.Select(static signature => signature.Validity)));
        Assert.Contains("PROJECT", trusted[2].CoveredParts);
    }

    [TestMethod]
    [Requirement("FR-VBA-120")]
    [Requirement("FR-VBA-123")]
    public void TheSignaturesOfABinaryFile_AreFoundInItsPropertySet_AndAreIntactWhereTheFixtureIs()
    {
        byte[] file = Corpus(Binary);
        using var deck = Presentation.Load(file);
        Assert.AreEqual("Legacy Agile V3", string.Join(" ", deck.MacroProject!.Signatures.Select(static signature => signature.Scheme)));
        Assert.IsFalse(deck.MacroProject.IsLocked);

        IReadOnlyList<DocumentSignature> signatures = Verify(file, Verify(file)[0].Certificate!);

        Assert.AreEqual("WeakAlgorithm; ; ContentChanged", string.Join("; ", signatures.Select(Problems)), "See the remarks: V3 covers the path that was made anonymous.");
        Assert.Contains("Form1", signatures[1].CoveredParts);
        Assert.Contains("VBA/Z\u00E4hler", signatures[1].CoveredParts);
    }

    [TestMethod]
    [DataRow(Package, "PROJECT", "V3")]
    [DataRow(Package, "VBA/Module1", "Legacy Agile V3")]
    [DataRow(Binary, "VBA/Module1", "Legacy Agile V3")]
    [DataRow(Binary, "Form1/f", "Agile V3")]
    [Requirement("FR-VBA-123")]
    public void AChange_IsFoundByTheSchemesThatCoverIt(string id, string stream, string expected)
    {
        using var signed = Presentation.Load(Corpus(id));
        MacroProject project = signed.MacroProject!;
        using OperationScope scope = Scope();
        using var file = CompoundFile.Open(new MemoryStream(project.ToBinary()), scope);
        foreach (VbaProjectSignature signature in project.Signatures)
        {
            string name = signature.Scheme switch { VbaSignatureScheme.Legacy => "\u0005DigitalSignature", VbaSignatureScheme.Agile => "\u0005DigitalSignatureEx", _ => "\u0005DigitalSignatureExt" };
            file.Root.AddStream(name).SetContent(signature.Data.ToArray());
        }

        string[] path = stream.Split('/');
        CfbStreamEntry entry = (path.Length == 1 ? file.Root : file.Root.GetStorage(path[0])!).GetStream(path[^1])!;
        byte[] content = new byte[entry.Length];
        using (Stream source = entry.OpenRead())
        {
            source.ReadExactly(content);
        }

        byte[] edited = path[0] switch
        {
            "PROJECT" => [.. "Custom=1\r\n"u8, .. content],
            "VBA" => [.. content.AsSpan(0, Module1Offset(file)), .. VbaCompressor.Compress("Attribute VB_Name = \"Module1\"\r\nSub Other()\r\nEnd Sub\r\n"u8)],
            _ => [(byte)(content[0] ^ 1), .. content[1..]],
        };
        entry.SetContent(edited);
        using var output = new MemoryStream();
        file.Save(output, new CfbWriteOptions(), scope);
        using var changed = Presentation.Create();
        changed.MacroProject = MacroProject.FromBinary(output.ToArray());

        IReadOnlyList<DocumentSignature> signatures = Verify(Save(changed, DocumentFormat.Pptm));

        string[] schemes = ["Legacy", "Agile", "V3"];
        Assert.HasCount(3, signatures);
        Assert.AreEqual(expected, string.Join(" ", schemes.Where((_, index) => Problems(signatures[index]).Contains("ContentChanged", StringComparison.Ordinal))));
    }

    [TestMethod]
    [DataRow(Package, DocumentFormat.Pptm)]
    [DataRow(Package, DocumentFormat.Ppt)]
    [DataRow(Binary, DocumentFormat.Pptm)]
    [DataRow(Binary, DocumentFormat.Ppt)]
    [Requirement("FR-VBA-120")]
    public void ASave_KeepsTheSignatures_InBothFormats(string id, DocumentFormat format)
    {
        using var deck = Presentation.Load(Corpus(id));
        byte[][] before = [.. deck.MacroProject!.Signatures.Select(static signature => VbaSignatureBlob.Read(signature.Data)!.Signature.ToArray())];
        byte[] project = deck.MacroProject.ToBinary();

        using var again = Presentation.Load(Save(deck, format));

        CollectionAssert.AreEqual(project, again.MacroProject!.ToBinary());
        byte[][] after = [.. again.MacroProject.Signatures.Select(static signature => VbaSignatureBlob.Read(signature.Data)!.Signature.ToArray())];
        Assert.HasCount(3, after);
        for (int i = 0; i < 3; i++)
        {
            CollectionAssert.AreEqual(before[i], after[i], "signature " + i);
        }
    }

    [TestMethod]
    [DataRow(Package)]
    [DataRow(Binary)]
    [Requirement("FR-VBA-121")]
    public void ASignatureOfPowerSharp_HasTheStructureOfThatOfPowerPoint(string id)
    {
        using var deck = Presentation.Load(Corpus(id));
        VbaProjectSignature[] office = [.. deck.MacroProject!.Signatures.Where(static signature => signature.Scheme != VbaSignatureScheme.Legacy)];
        using OperationScope scope = Scope();
        VbaSignedProject signed = VbaSigner.Sign(deck.MacroProject.ToBinary(), new VbaSignatureRequest(TestSignatureBuilder.RsaCertificate), scope);

        Assert.HasCount(office.Length, signed.Signatures);
        for (int i = 0; i < office.Length; i++)
        {
            SignedCms theirs = Cms(office[i].Data);
            SignedCms ours = Cms(signed.Signatures[i].Data);
            Assert.AreEqual(theirs.ContentInfo.ContentType.Value, ours.ContentInfo.ContentType.Value);
            Assert.AreEqual(theirs.SignerInfos[0].DigestAlgorithm.Value, ours.SignerInfos[0].DigestAlgorithm.Value);
            string[] expected = [.. theirs.SignerInfos[0].SignedAttributes.Cast<System.Security.Cryptography.CryptographicAttributeObject>().Select(static attribute => attribute.Oid.Value!).Order(StringComparer.Ordinal)];
            string[] actual = [.. ours.SignerInfos[0].SignedAttributes.Cast<System.Security.Cryptography.CryptographicAttributeObject>().Select(static attribute => attribute.Oid.Value!).Order(StringComparer.Ordinal)];
            Assert.AreEqual(string.Join(" ", expected), string.Join(" ", actual));
        }
    }
}
