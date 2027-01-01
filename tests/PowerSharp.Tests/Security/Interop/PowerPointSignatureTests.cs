// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Tests.Security.Signatures;
using static PowerSharp.Tests.Security.Signatures.SigningTestPackage;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Security.Interop;

/// <summary>
/// Two decks that PowerPoint 16.0 build 20729 signed with a throwaway certificate (T32.06.07, T32.17.02): PowerSharp finds both signatures intact, finds a change to each signed part, and
/// signs the same deck with the same references. The files are in the corpus; <c>corpus/security/manifest.json</c> describes them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SEC-004")]
public sealed class PowerPointSignatureTests
{
    private const string Package = "team-authored/signature-rsa-sha256-pptx";
    private const string Binary = "team-authored/signature-rsa-sha256-ppt";
    private const string SignatureRelationships = "digital-signature/";

    private static byte[] Corpus(string id)
    {
        CorpusFile? file = PowerSharp.Testing.Corpus.Corpus.Query("feature:signature").FirstOrDefault(candidate => candidate.Id == id);
        if (file is null)
        {
            Assert.Inconclusive("The corpus has no entry " + id + ".");
        }

        return file.ReadAllBytes();
    }

    private static VerificationOptions Options(params X509Certificate2[] trusted)
    {
        return Trusting(trusted) with { VerificationTime = new DateTimeOffset(2027, 1, 2, 0, 0, 0, TimeSpan.Zero) };
    }

    private static DocumentSignature VerifyOne(byte[] file, params X509Certificate2[] trusted)
    {
        using var deck = Presentation.Load(file);
        return Assert.ContainsSingle(deck.Security.Signatures.Verify(Options(trusted)));
    }

    [TestMethod]
    [DataRow(Package, SignatureKind.OpcXmlDsig)]
    [DataRow(Binary, SignatureKind.BinaryXmlDsig)]
    [Requirement("FR-SEC-120")]
    public void TheSignatureOfPowerPoint_IsIntact_AndOnlyItsCertificateIsUntrusted(string id, SignatureKind kind)
    {
        byte[] file = Corpus(id);

        DocumentSignature signature = VerifyOne(file);

        Assert.AreEqual(kind, signature.Kind);
        Assert.AreEqual(SignatureProblemKind.CertificateUntrusted, Assert.ContainsSingle(signature.Problems).Kind);
        DocumentSignature trusted = VerifyOne(file, signature.Certificate!);
        Assert.AreEqual(SignatureValidity.Valid, trusted.Validity, string.Join(", ", trusted.Problems));
        Assert.IsTrue(trusted.CoversDocument, string.Join(", ", trusted.UncoveredParts));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-SEC-120")]
    public void AChangeToAnySignedPart_IsFound()
    {
        byte[] file = Corpus(Package);
        DocumentSignature intact = VerifyOne(file);
        string[] items = [.. References(Signature(file)).Keys.Select(static uri => uri[1..uri.IndexOf('?', StringComparison.Ordinal)])];
        Assert.HasCount(35, items);
        foreach (string item in items)
        {
            string content = Read(file, item)!;
            string changed = item.EndsWith(".rels", StringComparison.Ordinal)
                ? content.Replace("Target=\"", "Target=\"./", StringComparison.Ordinal)
                : content + " ";
            Assert.AreNotEqual(content, changed, item);

            DocumentSignature signature = Assert.ContainsSingle(SigningTestPackage.Verify(Replace(file, item, changed), intact.Certificate!));

            Assert.AreEqual(SignatureValidity.Invalid, signature.Validity, item);
            Assert.IsTrue(signature.Problems.Any(problem => problem.Part is { } part && part.Contains(item, StringComparison.Ordinal)), item + ": " + string.Join(", ", signature.Problems.Select(static p => p.Kind + " " + p.Part)));
        }
    }

    [TestMethod]
    [Requirement("FR-SEC-142")]
    public void OurSignatureOfTheSameDeck_HasTheReferencesOfPowerPoint()
    {
        byte[] file = Corpus(Package);
        SortedDictionary<string, string> expected = References(Signature(file));

        byte[] signed = Sign(WithoutSignature(file), new SignatureRequest(RsaCertificate));

        AssertSame(expected, References(Signature(signed)));
        Assert.HasCount(35, expected);
        CollectionAssert.AreEquivalent((string[])["/docProps/app.xml", "/docProps/core.xml", "/docProps/thumbnail.jpeg"], Assert.ContainsSingle(SigningTestPackage.Verify(signed, RsaCertificate)).UncoveredParts.ToArray());
    }

    [TestMethod]
    [Requirement("FR-SEC-173")]
    public void OurSignatureOfTheSamePpt_HasTheReferencesOfPowerPoint()
    {
        byte[] file = Corpus(Binary);
        XmlDocument powerPoint = BinarySignature(file);
        using OperationScope scope = Scope(out _);
        using var unsigned = new MemoryStream();
        BinaryXmlSigner.CopyWithout(new MemoryStream(file, writable: false), new HashSet<int> { 0 }, SignatureSavePolicy.RemoveInvalidated, unsigned, scope);
        unsigned.Position = 0;
        using var signed = new MemoryStream();

        BinaryXmlSigner.Sign(unsigned, [new SignatureRequest(RsaCertificate)], SignatureSavePolicy.RemoveInvalidated, signed, scope);

        SortedDictionary<string, string> expected = References(powerPoint);
        AssertSame(expected, References(BinarySignature(signed.ToArray())));
        CollectionAssert.AreEqual(
            (string[])["/Current User?ContentType=application/octet-stream", "/Pictures?ContentType=application/octet-stream", "/PowerPoint Document?ContentType=application/octet-stream"],
            expected.Keys.ToArray());
    }

    [TestMethod]
    [DataRow("Pictures")]
    [DataRow("PowerPoint Document")]
    [Requirement("FR-SEC-173")]
    public void AChangeToASignedStream_IsFound(string name)
    {
        byte[] file = Corpus(Binary);
        X509Certificate2 certificate = VerifyOne(file).Certificate!;
        using OperationScope scope = Scope(out _);
        using var compound = CompoundFile.Open(new MemoryStream(file, writable: false), scope);
        CfbStreamEntry stream = compound.Root.GetStream(name)!;
        byte[] content = Bytes(stream);
        content[^1] ^= 1;
        stream.SetContent(content);

        DocumentSignature changed = Assert.ContainsSingle(BinaryXmlSignatureReader.Verify(compound.Root, Options(certificate), scope));

        Assert.AreEqual(SignatureValidity.Invalid, changed.Validity);
        Assert.AreEqual(SignatureProblemKind.ContentChanged, Assert.ContainsSingle(changed.Problems).Kind);
        Assert.AreEqual(name, Assert.ContainsSingle(changed.UncoveredParts));
    }

    // [MS-OFFCRYPTO] 2.5.2.4: the stream is hashed as if it were empty, and PowerPoint does that.
    [TestMethod]
    [Requirement("FR-SEC-173")]
    public void TheCurrentUserStream_IsSignedAsEmpty()
    {
        byte[] file = Corpus(Binary);

        Assert.AreEqual(
            "http://www.w3.org/2001/04/xmlenc#sha256\n" + Convert.ToBase64String(SHA256.HashData([])),
            References(BinarySignature(file))["/Current User?ContentType=application/octet-stream"]);
    }

    // Each reference of the manifest: its transforms with the identifiers that they select, and the digest. The order of the identifiers does not go into the digest, because the
    // transform sorts the relationships (ECMA-376-2:2021 clause 10.5.9), and PowerPoint writes them in no order of the file.
    private static SortedDictionary<string, string> References(XmlDocument signature)
    {
        var references = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (XmlElement reference in signature.SelectNodes("//ds:Manifest/ds:Reference", Names(signature))!)
        {
            var text = new StringBuilder();
            foreach (XmlElement transform in reference.SelectNodes("ds:Transforms/ds:Transform", Names(signature))!)
            {
                IEnumerable<string> selectors = transform.ChildNodes.OfType<XmlElement>()
                    .Select(static selector => selector.LocalName + "(" + selector.GetAttribute("SourceId") + selector.GetAttribute("SourceType") + ")").Order(StringComparer.Ordinal);
                text.Append(transform.GetAttribute("Algorithm")).Append(' ').AppendJoin(' ', selectors).Append('\n');
            }

            text.Append(((XmlElement)reference.SelectSingleNode("ds:DigestMethod", Names(signature))!).GetAttribute("Algorithm")).Append('\n');
            references.Add(reference.GetAttribute("URI"), text.Append(reference.SelectSingleNode("ds:DigestValue", Names(signature))!.InnerText).ToString());
        }

        return references;
    }

    private static void AssertSame(SortedDictionary<string, string> expected, SortedDictionary<string, string> actual)
    {
        CollectionAssert.AreEqual(expected.Keys.ToArray(), actual.Keys.ToArray(), "Only here: " + string.Join(' ', expected.Keys.Except(actual.Keys).Concat(actual.Keys.Except(expected.Keys))));
        foreach ((string uri, string content) in expected)
        {
            Assert.AreEqual(content, actual[uri], uri);
        }
    }

    internal static byte[] WithoutSignature(byte[] package)
    {
        byte[] result = package;
        foreach (string item in (string[])["[Content_Types].xml", "_rels/.rels"])
        {
            var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
            document.LoadXml(Read(package, item)!);
            foreach (XmlElement element in document.DocumentElement!.ChildNodes.OfType<XmlElement>().ToArray())
            {
                if (element.GetAttribute("PartName").StartsWith("/_xmlsignatures/", StringComparison.Ordinal) || element.GetAttribute("Extension") == "sigs"
                    || element.GetAttribute("Type").Contains(SignatureRelationships, StringComparison.Ordinal))
                {
                    _ = document.DocumentElement.RemoveChild(element);
                }
            }

            result = Replace(result, item, document.OuterXml);
        }

        var stream = new MemoryStream();
        stream.Write(result);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => entry.FullName.StartsWith("_xmlsignatures/", StringComparison.Ordinal)).ToArray())
            {
                entry.Delete();
            }
        }

        return stream.ToArray();
    }

    private static XmlDocument BinarySignature(byte[] file)
    {
        using OperationScope scope = Scope(out _);
        using var compound = CompoundFile.Open(new MemoryStream(file, writable: false), scope);
        var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        document.Load(new MemoryStream(Bytes((CfbStreamEntry)Assert.ContainsSingle(compound.Root.GetStorage("_xmlsignatures")!.Entries))));
        return document;
    }

    private static byte[] Bytes(CfbStreamEntry entry)
    {
        using Stream content = entry.OpenRead();
        using var copy = new MemoryStream();
        content.CopyTo(copy);
        return copy.ToArray();
    }
}
