// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Security;

/// <summary>
/// Attacks on files that PowerSharp wrote, through the public API (T32.15.03, TR-SEC-003, TR-SEC-005): a deck is encrypted or signed and saved, its bytes are changed as an attacker would, and loading or
/// verifying must fail in the way that spec 32 says. The rules themselves have their tests next to the readers; here they are seen where a program meets them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SecurityNegativeTests
{
    private const string Password = "Test-Password-1";
    private const string Info = "EncryptionInfo";
    private const string Package = "EncryptedPackage";
    private const string OfficeDocument = "ppt/presentation.xml";

    private static readonly Lazy<byte[]> s_agile = new(static () => Encrypt(new EncryptionSettings { SpinCount = 10_000 }));
    private static readonly Lazy<byte[]> s_standard = new(static () => Encrypt(new EncryptionSettings { Kind = EncryptionKind.Standard }));
    private static readonly Lazy<X509Certificate2> s_certificate = new(Certificate);
    private static readonly Lazy<byte[]> s_signed = new(Sign);

    // Without the control a file that never loads would pass every test below.
    [TestMethod]
    [Requirement("TR-SEC-003")]
    [DataRow(EncryptionKind.Agile)]
    [DataRow(EncryptionKind.Standard)]
    public void UnchangedFile_Loads(EncryptionKind kind)
    {
        using Presentation deck = Load(Change(File(kind), Info, static bytes => bytes));

        Assert.AreEqual(kind, deck.Security.Encryption!.Kind);
        Assert.HasCount(1, deck.Slides);
    }

    [TestMethod]
    [Requirement("TR-SEC-003")]
    [DataRow(EncryptionKind.Agile, "test-password-1")]
    [DataRow(EncryptionKind.Agile, "Test-Password-1 ")]
    [DataRow(EncryptionKind.Agile, "")]
    [DataRow(EncryptionKind.Standard, "test-password-1")]
    [DataRow(EncryptionKind.Standard, "Test-Password-")]
    public void WrongPassword_IsRefused(EncryptionKind kind, string password)
    {
        _ = Assert.ThrowsExactly<WrongPasswordException>(() => Load(File(kind), password));
    }

    [TestMethod]
    [Requirement("TR-SEC-003")]
    [DataRow(EncryptionKind.Agile)]
    [DataRow(EncryptionKind.Standard)]
    public void MissingPassword_IsRefused(EncryptionKind kind)
    {
        _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => Presentation.Load(new MemoryStream(File(kind))));
    }

    // One bit at the start, in the middle and at the end of the encrypted data, and in the size in front of it.
    [TestMethod]
    [Requirement("TR-SEC-003")]
    [DataRow(0.0)]
    [DataRow(0.5)]
    [DataRow(1.0)]
    public void ChangedCiphertext_FailsTheIntegrityCheck(double place)
    {
        byte[] file = Change(s_agile.Value, Package, bytes =>
        {
            bytes[8 + (int)((bytes.Length - 9) * place)] ^= 1;
            return bytes;
        });

        Assert.AreEqual("PS3202", Assert.ThrowsExactly<CorruptDocumentException>(() => Load(file)).Code.Value);
    }

    [TestMethod]
    [Requirement("TR-SEC-003")]
    [DataRow(EncryptionKind.Agile, 1, "PS3208")]
    [DataRow(EncryptionKind.Agile, 16, null)]
    [DataRow(EncryptionKind.Agile, 4096, null)]
    [DataRow(EncryptionKind.Standard, 1, "PS3208")]
    [DataRow(EncryptionKind.Standard, 4096, null)]
    public void TruncatedData_IsDamaged(EncryptionKind kind, int missing, string? code)
    {
        byte[] file = Change(File(kind), Package, bytes => bytes[..^missing]);

        CorruptDocumentException failure = Assert.ThrowsExactly<CorruptDocumentException>(() => Load(file));

        // What is missing in whole blocks shows as a size that is too large, or as a wrong hash: both name the encryption and not the deck in it.
        Assert.Contains(failure.Code.Value, code is null ? ["PS3202", "PS3208"] : [code]);
    }

    [TestMethod]
    [Requirement("TR-SEC-003")]
    [DataRow(EncryptionKind.Agile)]
    [DataRow(EncryptionKind.Standard)]
    public void SizeLargerThanTheData_IsDamaged(EncryptionKind kind)
    {
        byte[] file = Change(File(kind), Package, static bytes =>
        {
            BinaryPrimitives.WriteInt64LittleEndian(bytes, bytes.Length + 100L);
            return bytes;
        });

        Assert.AreEqual("PS3208", Assert.ThrowsExactly<CorruptDocumentException>(() => Load(file)).Code.Value);
    }

    [TestMethod]
    [Requirement("TR-SEC-003")]
    [DataRow(EncryptionKind.Agile)]
    [DataRow(EncryptionKind.Standard)]
    public void TruncatedDescription_IsDamaged(EncryptionKind kind)
    {
        foreach (int length in (int[])[0, 4, 7, 40])
        {
            byte[] file = Change(File(kind), Info, bytes => bytes[..length]);

            Assert.IsNotNull(Assert.Throws<CorruptDocumentException>(() => Load(file), $"Length {length}"));
        }
    }

    // The bound is checked before the first hash: with 2^31 - 1 rounds this test would run for an hour.
    [TestMethod]
    [Requirement("TR-SEC-003")]
    [Requirement("FR-SEC-230")]
    [DataRow("2147483647")]
    [DataRow("10000001")]
    public void SpinCountBomb_IsRefusedBeforeTheWork(string count)
    {
        byte[] file = Describe("spinCount=\"10000\"", "spinCount=\"" + count + "\"");

        Assert.AreEqual(10_000_000L, Assert.ThrowsExactly<ResourceLimitExceededException>(() => Load(file)).ConfiguredValue);
    }

    [TestMethod]
    [Requirement("TR-SEC-003")]
    [Requirement("FR-SEC-022")]
    [DataRow("hashSize=\"64\"", "hashSize=\"32\"")]
    [DataRow("saltSize=\"16\"", "saltSize=\"17\"")]
    [DataRow("saltSize=\"16\"", "saltSize=\"0\"")]
    [DataRow("saltSize=\"16\"", "saltSize=\"65537\"")]
    [DataRow("blockSize=\"16\"", "blockSize=\"15\"")]
    [DataRow("keyBits=\"256\"", "keyBits=\"255\"")]
    public void ParametersThatContradict_AreDamaged(string old, string changed)
    {
        Assert.AreEqual("PS3208", Assert.Throws<PowerSharpException>(() => Load(Describe(old, changed))).Code.Value);
    }

    [TestMethod]
    [Requirement("TR-SEC-003")]
    [DataRow("cipherAlgorithm=\"AES\"", "cipherAlgorithm=\"XYZ\"")]
    [DataRow("hashAlgorithm=\"SHA512\"", "hashAlgorithm=\"XYZ\"")]
    public void UnknownAlgorithm_IsUnsupported(string old, string changed)
    {
        Assert.AreEqual("PS3207", Assert.ThrowsExactly<UnsupportedFormatException>(() => Load(Describe(old, changed))).Code.Value);
    }

    [TestMethod]
    [Requirement("TR-SEC-005")]
    public void UnchangedSignature_IsValid()
    {
        DocumentSignature signature = Verify(Edit(OfficeDocument, static text => text));

        Assert.AreEqual(SignatureValidity.Valid, signature.Validity, Text(signature));
    }

    [TestMethod]
    [Requirement("TR-SEC-005")]
    [DataRow("ppt/slides/slide1.xml", "Signed", "Forged")]
    [DataRow("ppt/_rels/presentation.xml.rels", "slides/slide1.xml", "slides/slide2.xml")]
    [DataRow("ppt/slides/_rels/slide1.xml.rels", "slideLayout11.xml", "slideLayout2.xml")]
    [DataRow("_rels/.rels", "ppt/presentation.xml", "ppt/./presentation.xml")]
    public void ChangedContent_IsNamed(string part, string old, string changed)
    {
        DocumentSignature signature = Verify(Edit(part, text => Replace(text, old, changed)));

        Assert.AreEqual(SignatureValidity.Invalid, signature.Validity);
        Assert.Contains(SignatureProblemKind.ContentChanged, signature.Problems.Select(static problem => problem.Kind), Text(signature));
        Assert.Contains("/" + part, signature.Problems.Select(static problem => problem.Part), Text(signature));
    }

    [TestMethod]
    [Requirement("TR-SEC-005")]
    [DataRow("duplicate")]
    [DataRow("duplicate-in-front")]
    [DataRow("moved")]
    [DataRow("external")]
    [DataRow("file")]
    [DataRow("whole-document")]
    [DataRow("xslt")]
    [DataRow("xpath")]
    [DataRow("doctype")]
    public void WrappedSignature_IsRejected(string attack)
    {
        DocumentSignature signature = Verify(Edit(SignaturePart(), text => Attack(text, attack)));

        Assert.AreEqual(SignatureValidity.Invalid, signature.Validity, Text(signature));
        Assert.Contains(SignatureProblemKind.MalformedSignature, signature.Problems.Select(static problem => problem.Kind), Text(signature));
    }

    private static string Attack(string text, string attack)
    {
        const string Id = "Id=\"idPackageObject\"";
        const string Uri = "URI=\"#idPackageObject\"";
        const string Forged = "<Object " + Id + "><Manifest></Manifest></Object>";
        int start = text.IndexOf("<Object " + Id, StringComparison.Ordinal);
        int end = text.IndexOf("</Object>", start, StringComparison.Ordinal) + "</Object>".Length;
        Assert.IsGreaterThan(0, start, text);
        return attack switch
        {
            "duplicate" => text[..end] + Forged + text[end..],
            "duplicate-in-front" => text[..start] + Forged + text[start..],
            "moved" => text[..start] + "<Object Id=\"idOther\">" + text[start..end] + "</Object>" + text[end..],
            "external" => Replace(text, Uri, "URI=\"http://example.com/object.xml\""),
            "file" => Replace(text, Uri, "URI=\"file:///etc/passwd\""),
            "whole-document" => Replace(text, Uri, "URI=\"\""),
            "xslt" => Transform(text, "http://www.w3.org/TR/1999/REC-xslt-19991116"),
            "xpath" => Transform(text, "http://www.w3.org/TR/1999/REC-xpath-19991116"),
            "doctype" => text.Insert(text.IndexOf("<Signature", StringComparison.Ordinal), "<!DOCTYPE Signature [<!ENTITY e \"x\">]>"),
            _ => throw new ArgumentOutOfRangeException(nameof(attack)),
        };
    }

    // The reference to the package object gets a transform of its own.
    private static string Transform(string text, string algorithm)
    {
        int reference = text.IndexOf("URI=\"#idPackageObject\"", StringComparison.Ordinal);
        int digest = text.IndexOf("<DigestMethod", reference, StringComparison.Ordinal);
        return text.Insert(digest, "<Transforms><Transform Algorithm=\"" + algorithm + "\"></Transform></Transforms>");
    }

    private static string Replace(string text, string old, string changed)
    {
        Assert.Contains(old, text);
        return text.Replace(old, changed, StringComparison.Ordinal);
    }

    private static byte[] File(EncryptionKind kind)
    {
        return kind == EncryptionKind.Agile ? s_agile.Value : s_standard.Value;
    }

    private static Presentation Load(byte[] file, string password = Password)
    {
        return Presentation.Load(new MemoryStream(file, writable: false), new PowerSharp.LoadOptions { Password = SecretValue.FromChars(password) });
    }

    private static byte[] Encrypt(EncryptionSettings settings)
    {
        using var deck = Presentation.Create();
        _ = deck.Slides.Add(deck.Layouts[^1]);
        using var password = SecretValue.FromChars(Password);
        deck.Security.SetPassword(password, settings);
        return Save(deck);
    }

    private static byte[] Save(Presentation deck)
    {
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    // The agile description is XML behind eight bytes.
    private static byte[] Describe(string old, string changed)
    {
        return Change(s_agile.Value, Info, bytes => [.. bytes[..8], .. Encoding.UTF8.GetBytes(Replace(Encoding.UTF8.GetString(bytes[8..]), old, changed))]);
    }

    private static byte[] Change(byte[] file, string stream, Func<byte[], byte[]> change)
    {
        using var scope = new OperationScope(ResourceLimits.TrustedDesktop, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var source = CompoundFile.Open(new MemoryStream(file, writable: false), scope);
        CfbStreamEntry entry = source.Root.GetStream(stream)!;
        using var content = new MemoryStream();
        using (Stream input = entry.OpenRead())
        {
            input.CopyTo(content);
        }

        entry.SetContent(change(content.ToArray()));
        using var output = new MemoryStream();
        source.Save(output, new CfbWriteOptions(), scope);
        return output.ToArray();
    }

    private static X509Certificate2 Certificate()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return new CertificateRequest("CN=Test Signer", key, HashAlgorithmName.SHA256).CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
    }

    private static byte[] Sign()
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[^1]);
        _ = slide.Shapes.Shapes.AddTextBox(new Primitives.Geometry.Rect2D(Primitives.Length.FromPoints(10), Primitives.Length.FromPoints(10), Primitives.Length.FromPoints(200), Primitives.Length.FromPoints(50)), "Signed");
        deck.Security.Signatures.Add(new SignatureRequest(s_certificate.Value));
        return Save(deck);
    }

    private static string SignaturePart()
    {
        using var zip = new ZipArchive(new MemoryStream(s_signed.Value, writable: false));
        return zip.Entries.Single(static entry => entry.FullName.StartsWith("_xmlsignatures/", StringComparison.Ordinal) && entry.FullName.EndsWith(".xml", StringComparison.Ordinal)).FullName;
    }

    // The package with one part changed; every other part keeps its bytes.
    private static byte[] Edit(string part, Func<string, string> change)
    {
        using var output = new MemoryStream();
        output.Write(s_signed.Value);
        using (var zip = new ZipArchive(output, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = zip.GetEntry(part)!;
            string text;
            using (var reader = new StreamReader(entry.Open(), new UTF8Encoding(false)))
            {
                text = reader.ReadToEnd();
            }

            entry.Delete();
            using var writer = new StreamWriter(zip.CreateEntry(part).Open(), new UTF8Encoding(false));
            writer.Write(change(text));
        }

        return output.ToArray();
    }

    private static DocumentSignature Verify(byte[] file)
    {
        using var deck = Presentation.Load(new MemoryStream(file, writable: false));
        var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck };
        policy.CustomTrustStore.Add(s_certificate.Value);
        return deck.Security.Signatures.Verify(new VerificationOptions { ChainPolicy = policy }).Single();
    }

    private static string Text(DocumentSignature signature)
    {
        return signature.Validity + ": " + string.Join("; ", signature.Problems.Select(static problem => problem.Kind + " " + problem.Part));
    }
}
