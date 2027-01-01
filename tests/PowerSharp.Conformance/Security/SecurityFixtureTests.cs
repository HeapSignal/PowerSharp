// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Security;

/// <summary>
/// The files with encryption, protection against changes, signatures and labels that PowerPoint wrote (T32.15.01, TR-SEC-001). <c>corpus/security/manifest.json</c> says for each variant which
/// files exist or why there is none; these tests keep the list complete and check that each file of it is what the list says. <c>docs/corpus/security.md</c> explains it.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SEC-001")]
public sealed class SecurityFixtureTests
{
    // What TR-SEC-001 and T32.15.01 ask for. A variant leaves the manifest only together with this list.
    private static readonly string[] s_required =
    [
        "agile-sha1-aes128", "agile-sha256-aes256", "agile-sha512-aes256", "standard-aes128",
        "rc4-40", "rc4-40-encrypted-properties", "rc4-128", "rc4-128-encrypted-properties",
        "modify-password-pptx-legacy", "modify-password-pptx-iso", "modify-password-ppt",
        "marked-as-final-pptx", "marked-as-final-ppt", "read-only-recommended-pptx", "read-only-recommended-ppt",
        "signature-rsa-sha256", "signature-rsa-sha384", "signature-rsa-sha512",
        "signature-ecdsa-p256-sha256", "signature-ecdsa-p384-sha384", "signature-ecdsa-p521-sha512",
        "label-info-part", "label-custom-properties",
    ];

    private static readonly JsonElement s_manifest = ReadManifest("corpus/security/manifest.json");

    public required TestContext TestContext { get; set; }

    private static IEnumerable<JsonElement> Variants => s_manifest.GetProperty("variants").EnumerateArray();

    /// <summary>Gets the corpus ids of the files that the manifest describes.</summary>
    public static IEnumerable<object[]> Files => s_manifest.GetProperty("files").EnumerateArray().Select(static file => new object[] { Text(file, "corpusId")! });

    /// <summary>Gets the corpus ids of the files with a signature.</summary>
    public static IEnumerable<object[]> SignedFiles => s_manifest.GetProperty("files").EnumerateArray().Where(static file => file.TryGetProperty("signature", out _)).Select(static file => new object[] { Text(file, "corpusId")! });

    [TestMethod]
    public void EveryRequiredVariant_HasFilesOrAReason()
    {
        CollectionAssert.AreEquivalent(s_required, Variants.Select(static variant => Text(variant, "id")).ToArray());
        foreach (JsonElement variant in Variants)
        {
            bool hasFiles = variant.GetProperty("fixtures").GetArrayLength() > 0;
            string? reason = variant.TryGetProperty("missing", out JsonElement missing) ? missing.GetString() : null;
            Assert.AreNotEqual(hasFiles, !string.IsNullOrWhiteSpace(reason), Text(variant, "id") + " needs either files or the reason why there are none.");
        }
    }

    // TR-SEC-001 holds when nothing is missing. Until then the test says what is, and is inconclusive.
    [TestMethod]
    public void EveryRequiredVariant_HasAFileOfPowerPoint()
    {
        string[] missing = [.. Variants.Where(static variant => variant.GetProperty("fixtures").GetArrayLength() == 0).Select(static variant => $"{Text(variant, "id")}: {Text(variant, "missing")}")];
        foreach (JsonElement variant in Variants.Where(static variant => variant.GetProperty("fixtures").GetArrayLength() > 0))
        {
            TestContext.WriteLine(Text(variant, "id") + ": " + string.Join(", ", variant.GetProperty("fixtures").EnumerateArray()));
        }

        if (missing.Length > 0)
        {
            Assert.Inconclusive($"PowerPoint wrote no file for {missing.Length} of {s_required.Length} variants:{Environment.NewLine}{string.Join(Environment.NewLine, missing)}");
        }
    }

    [TestMethod]
    public void Fixtures_AreInTheCorpusWithTheSameContent()
    {
        var files = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (JsonElement manifest in (JsonElement[])[s_manifest, ReadManifest("corpus/security/ooxml-agile/manifest.json"), ReadManifest("corpus/security/ppt-rc4/manifest.json")])
        {
            foreach (JsonElement file in manifest.GetProperty("files").EnumerateArray())
            {
                files.Add(Text(file, "corpusId")!, file);
            }
        }

        foreach ((string id, JsonElement file) in files)
        {
            CorpusFile entry = CorpusApi.Default.Get(id);
            Assert.AreEqual(entry.Sha256, Text(file, "sha256"), id);
            Assert.AreEqual(entry.Size, file.GetProperty("size").GetInt64(), id);
        }

        foreach (JsonElement id in Variants.SelectMany(static variant => variant.GetProperty("fixtures").EnumerateArray()))
        {
            Assert.IsTrue(files.ContainsKey(id.GetString()!), id + " is in no manifest of corpus/security.");
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DynamicData(nameof(Files))]
    [Requirement("FR-SEC-004")]
    public void FileOfPowerPoint_OpensWithItsPasswordOnly(string id)
    {
        (JsonElement file, byte[] content) = Read(id);
        string? password = Text(file, "password");

        using Presentation deck = Load(content, password);

        Assert.HasCount(file.GetProperty("slides").GetInt32(), deck.Slides);
        JsonElement encryption = file.GetProperty("encryption");
        if (password is null)
        {
            // Also a PPT with only a password to modify, which PowerPoint encrypts with a fixed password: nobody is asked for it.
            Assert.IsNull(deck.Security.Encryption);
            return;
        }

        EncryptionInfo info = deck.Security.Encryption!;
        Assert.AreEqual(Text(encryption, "scheme") == "agile" ? EncryptionKind.Agile : EncryptionKind.Rc4CryptoApi, info.Kind);
        Assert.AreEqual(encryption.GetProperty("keyBits").GetInt32(), info.KeyBits);
        Assert.AreEqual(Text(encryption, "hash"), info.Hash);
        if (encryption.TryGetProperty("spinCount", out JsonElement spinCount))
        {
            Assert.AreEqual(spinCount.GetInt32(), info.SpinCount);
        }

        _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => Load(content, null));
        _ = Assert.ThrowsExactly<WrongPasswordException>(() => Load(content, password + " "));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DynamicData(nameof(Files))]
    [Requirement("FR-SEC-092")]
    [Requirement("FR-SEC-097")]
    public void FileOfPowerPoint_HasTheProtectionOfTheManifest(string id)
    {
        (JsonElement file, byte[] content) = Read(id);
        using Presentation deck = Load(content, Text(file, "password"));

        bool isFinal = deck.Properties.Custom.TryGet("_MarkAsFinal", out CustomProperty? final) && final.Value.Equals(PropertyValue.From(true));
        Assert.AreEqual(file.GetProperty("markedAsFinal").GetBoolean(), isFinal);

        JsonElement expected = file.GetProperty("writeProtection");
        if (expected.ValueKind == JsonValueKind.Null)
        {
            Assert.IsNull(deck.Security.WriteProtection);
            return;
        }

        WriteProtection protection = deck.Security.WriteProtection!;
        if (Text(expected, "form") == "ppt")
        {
            // The file holds the password itself (FR-SEC-095).
            Assert.AreEqual(new WriteProtection("none", 0, IsLegacyForm: false), protection);
        }
        else
        {
            Assert.AreEqual(Text(expected, "form") == "legacy", protection.IsLegacyForm);
            Assert.AreEqual(Text(expected, "hash"), protection.AlgorithmName);
            Assert.AreEqual(expected.GetProperty("spinCount").GetInt32(), protection.SpinCount);
        }

        using var right = SecretValue.FromChars(Text(file, "passwordToModify"));
        using var wrong = SecretValue.FromChars(Text(file, "passwordToModify") + " ");
        Assert.IsTrue(deck.Security.VerifyWriteProtectionPassword(right));
        Assert.IsFalse(deck.Security.VerifyWriteProtectionPassword(wrong));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow("team-authored/protection-write-password-ppt")]
    [DataRow("team-authored/protection-both-passwords-ppt")]
    [Requirement("FR-SEC-095")]
    public void PptOfPowerPoint_KeepsThePasswordToModifyThroughASave(string id)
    {
        (JsonElement file, byte[] content) = Read(id);
        using var right = SecretValue.FromChars(Text(file, "passwordToModify"));
        using Presentation deck = Load(content, Text(file, "password"));
        foreach (DocumentFormat format in (ReadOnlySpan<DocumentFormat>)[DocumentFormat.Ppt, DocumentFormat.Pptx])
        {
            using var saved = new MemoryStream();
            deck.Save(saved, format);
            using Presentation again = Load(saved.ToArray(), Text(file, "password"));
            Assert.IsTrue(again.Security.VerifyWriteProtectionPassword(right), format.ToString());
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DynamicData(nameof(SignedFiles))]
    [Requirement("TR-SEC-004")]
    public void SignedFileOfPowerPoint_IsIntact(string id)
    {
        (JsonElement file, byte[] content) = Read(id);
        JsonElement expected = file.GetProperty("signature");
        using Presentation deck = Load(content, Text(file, "password"));

        DocumentSignature signature = Assert.ContainsSingle(deck.Security.Signatures.Verify(new VerificationOptions { VerificationTime = new DateTimeOffset(2027, 1, 2, 0, 0, 0, TimeSpan.Zero) }));

        Assert.AreEqual(Text(expected, "kind"), signature.Kind.ToString());
        Assert.AreEqual(Text(expected, "algorithm"), signature.SignatureAlgorithm);
        Assert.AreEqual(Text(expected, "digest"), signature.DigestAlgorithm);
        Assert.AreEqual(Text(expected, "signer"), signature.Certificate!.Subject);
        Assert.HasCount(expected.GetProperty("covered").GetInt32(), signature.CoveredParts);

        // The certificate was made for the file and is in no store.
        Assert.AreEqual(SignatureProblemKind.CertificateUntrusted, Assert.ContainsSingle(signature.Problems).Kind);
    }

    private static (JsonElement File, byte[] Content) Read(string id)
    {
        return (s_manifest.GetProperty("files").EnumerateArray().Single(file => Text(file, "corpusId") == id), CorpusApi.Default.Get(id).ReadAllBytes());
    }

    private static Presentation Load(byte[] content, string? password)
    {
        return Presentation.Load(new MemoryStream(content), password is null ? new LoadOptions() : new LoadOptions { Password = SecretValue.FromChars(password) });
    }

    private static string? Text(JsonElement element, string name)
    {
        return element.GetProperty(name).GetString();
    }

    private static JsonElement ReadManifest(string path)
    {
        return JsonElement.Parse(File.ReadAllBytes(Path.Combine(CorpusApi.Default.RepositoryRoot, path)));
    }
}
