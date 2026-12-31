// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Security.Signatures;
using static PowerSharp.Tests.Security.Signatures.SigningTestPackage;
using static PowerSharp.Tests.Security.Signatures.TimestampStageTests;

namespace PowerSharp.Tests.Security.Interop;

/// <summary>
/// A signed deck for each kind of key at each XAdES level, and the same deck with another text on its slide (T32.06.07). With a folder in <c>POWERSHARP_POWERPOINT_DECKS</c> the decks go into
/// its subfolder <c>signed/pptx</c>, and the step <c>signatures</c> of <c>eng/windows/Run-WindowsTasks.ps1</c> asks PowerPoint about them. Nothing is contacted: the authorities live in the test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-148")]
[Requirement("TR-SEC-004")]
public sealed class SignatureDeckTests
{
    private const string TimeStamping = "1.3.6.1.5.5.7.3.8";
    private const string Slide = "ppt/slides/slide1.xml";
    private const string Text = "Signed text";

    [TestMethod]
    [DataRow("rsa", "SHA256", XadesLevel.BaselineB)]
    [DataRow("rsa", "SHA256", XadesLevel.BaselineT)]
    [DataRow("rsa", "SHA256", XadesLevel.BaselineLT)]
    [DataRow("rsa", "SHA256", XadesLevel.BaselineLTA)]
    [DataRow("p256", "SHA256", XadesLevel.BaselineB)]
    [DataRow("p256", "SHA256", XadesLevel.BaselineT)]
    [DataRow("p256", "SHA256", XadesLevel.BaselineLT)]
    [DataRow("p256", "SHA256", XadesLevel.BaselineLTA)]
    [DataRow("p384", "SHA384", XadesLevel.BaselineB)]
    [DataRow("p384", "SHA384", XadesLevel.BaselineT)]
    [DataRow("p384", "SHA384", XadesLevel.BaselineLT)]
    [DataRow("p384", "SHA384", XadesLevel.BaselineLTA)]
    [DataRow("p521", "SHA512", XadesLevel.BaselineB)]
    [DataRow("p521", "SHA512", XadesLevel.BaselineT)]
    [DataRow("p521", "SHA512", XadesLevel.BaselineLT)]
    [DataRow("p521", "SHA512", XadesLevel.BaselineLTA)]
    public void ASignedDeck_IsValidUntilItsTextChanges(string key, string hash, XadesLevel level)
    {
        using var authority = new TestAuthority();
        using X509Certificate2 signer = Issue(authority, key);
        X509Certificate2 stamps = authority.Issue("CN=PowerSharp Test TSA", 0x42, null, TimeStamping);
        int calls = 0;
        SignatureRequest request = new(signer)
        {
            Hash = new HashAlgorithmName(hash),
            Level = level,
            TimestampClient = level == XadesLevel.BaselineB ? null : new Tsa((digest, used) => Token(digest, Oid(used), stamps, SigningTime.AddMinutes(++calls))),
            ValidationData = level < XadesLevel.BaselineLT ? null : (_, _) => ValueTask.FromResult(new SignatureValidationData([authority.Root.RawData], [], [authority.List(SigningTime, SigningTime.AddDays(7))])),
        };

        byte[] signed = Sign(Deck(), request);
        byte[] changed = Replace(signed, Slide, Read(signed, Slide)!.Replace(Text, "Another text", StringComparison.Ordinal));

        DocumentSignature intact = Assert.ContainsSingle(Verify(signed, authority.Root));
        Assert.AreEqual(SignatureValidity.Valid, intact.Validity, string.Join('\n', intact.Problems));
        Assert.AreEqual(level, intact.XadesLevel);
        Assert.AreEqual(SignatureValidity.Invalid, Assert.ContainsSingle(Verify(changed, authority.Root)).Validity);
        if (Environment.GetEnvironmentVariable("POWERSHARP_POWERPOINT_DECKS") is { Length: > 0 } folder)
        {
            string target = Directory.CreateDirectory(Path.Combine(folder, "signed", "pptx")).FullName;
            string name = $"{key}-{hash}-{level}";
            File.WriteAllBytes(Path.Combine(target, name + ".pptx"), signed);
            File.WriteAllBytes(Path.Combine(target, name + ".changed.pptx"), changed);
        }
    }

    private static byte[] Deck()
    {
        using var deck = Presentation.Create();
        ShapeList shapes = deck.Slides.Add(deck.Masters[0].Layouts[0]).Shapes.Shapes;
        shapes.OfType<VectorShape>().First().EnsureTextBody().SetText(Text);
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static X509Certificate2 Issue(TestAuthority authority, string key)
    {
        if (key == "rsa")
        {
            return authority.Issue("CN=PowerSharp Test Signer", 0x41);
        }

        using var own = ECDsa.Create(key switch
        {
            "p256" => ECCurve.NamedCurves.nistP256,
            "p384" => ECCurve.NamedCurves.nistP384,
            _ => ECCurve.NamedCurves.nistP521,
        });
        using RSA root = authority.Root.GetRSAPrivateKey()!;
        using X509Certificate2 bare = new CertificateRequest("CN=PowerSharp Test Signer", own, HashAlgorithmName.SHA256).Create(
            authority.Root.SubjectName, X509SignatureGenerator.CreateForRSA(root, RSASignaturePadding.Pkcs1), TestAuthority.Start, TestAuthority.End.AddMonths(-6), [0x41]);
        return bare.CopyWithPrivateKey(own);
    }

    private static string Oid(HashAlgorithmName hash)
    {
        return hash.Name switch { "SHA256" => "2.16.840.1.101.3.4.2.1", "SHA384" => "2.16.840.1.101.3.4.2.2", _ => "2.16.840.1.101.3.4.2.3" };
    }
}
