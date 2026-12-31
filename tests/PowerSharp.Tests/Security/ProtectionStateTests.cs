// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Formats.Pptx;
using static PowerSharp.Tests.Security.Signatures.SigningTestPackage;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Security;

/// <summary>What the files say about their protection: the final mark, the recommendation to open read-only and the flag of a password, and what a new password leaves as it is.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ProtectionStateTests
{
    private const string First = "Test-Password-1";
    private const string Second = "Test-Password-2";

    private static readonly EncryptionSettings s_fast = new() { SpinCount = 10_000 };

    [TestMethod]
    [Requirement("FR-SEC-096")]
    [Requirement("FR-ODP-364")]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Odp)]
    public void ReadOnlyRecommended_IsInTheFile_AndGoneAgain(DocumentFormat format)
    {
        using var presentation = Presentation.Create();
        Assert.IsFalse(presentation.Security.ReadOnlyRecommended);
        presentation.Security.ReadOnlyRecommended = true;

        using var loaded = Presentation.Load(Save(presentation, format));
        Assert.IsTrue(loaded.Security.ReadOnlyRecommended);
        loaded.Security.ReadOnlyRecommended = false;

        using var again = Presentation.Load(Save(loaded, format));
        Assert.IsFalse(again.Security.ReadOnlyRecommended);
    }

    [TestMethod]
    [Requirement("FR-SEC-097")]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Ppt)]
    public void MarkedAsFinal_IsInTheFile_AndGivesTheFormerStatusBack(DocumentFormat format)
    {
        using var presentation = Presentation.Create();
        presentation.Properties.Core.ContentStatus = "Draft";
        Assert.IsFalse(presentation.Security.MarkedAsFinal);

        presentation.Security.MarkedAsFinal = true;
        presentation.Security.MarkedAsFinal = true;

        Assert.AreEqual("Final", presentation.Properties.Core.ContentStatus);
        using var loaded = Presentation.Load(Save(presentation, format));
        Assert.IsTrue(loaded.Security.MarkedAsFinal);
        loaded.Security.MarkedAsFinal = false;
        Assert.IsNull(loaded.Properties.Core.ContentStatus);

        presentation.Security.MarkedAsFinal = false;
        Assert.AreEqual((false, "Draft"), (presentation.Security.MarkedAsFinal, presentation.Properties.Core.ContentStatus));
    }

    [TestMethod]
    [Requirement("FR-SEC-098")]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Ppt)]
    public void PasswordFlag_FollowsThePassword_AndLeavesTheOtherFlags(DocumentFormat format)
    {
        using var presentation = Presentation.Create();
        presentation.Properties.Extended.DocSecurity = 4;
        EncryptedSaveTests.Set(presentation, First, format == DocumentFormat.Pptx ? s_fast : null);

        using var loaded = Presentation.Load(Save(presentation, format), EncryptedSaveTests.Options(First));
        Assert.AreEqual(5, loaded.Properties.Extended.DocSecurity);
        loaded.Security.RemovePassword();

        using var plain = Presentation.Load(Save(loaded, format));
        Assert.AreEqual(4, plain.Properties.Extended.DocSecurity);
        Assert.AreEqual(4, presentation.Properties.Extended.DocSecurity, "The save does not change the model.");
    }

    [TestMethod]
    [Requirement("FR-SEC-059")]
    [Requirement("FR-SEC-058")]
    public void ANewPassword_LeavesTheSignaturesOfAnUneditedPackageValid()
    {
        using var presentation = Presentation.Create();
        presentation.Properties.Extended.DocSecurity = 0;
        presentation.Security.Signatures.Add(new SignatureRequest(RsaCertificate));
        using var signed = Presentation.Load(Save(presentation));

        EncryptedSaveTests.Set(signed, First, s_fast);
        byte[] encrypted = Save(signed);
        EncryptedSaveTests.IsEncrypted(encrypted);
        using var changed = Presentation.Load(encrypted, EncryptedSaveTests.Options(First));
        AssertValid(changed);

        EncryptedSaveTests.Set(changed, Second, null);
        using var second = Presentation.Load(Save(changed), EncryptedSaveTests.Options(Second));
        AssertValid(second);

        second.Security.RemovePassword();
        using var plain = Presentation.Load(Save(second));
        AssertValid(plain);
        Assert.IsFalse(plain.Security.HasPassword);
    }

    [TestMethod]
    [Requirement("FR-SEC-058")]
    public void ANewPasswordOfASignedPptFile_ReplacesTheOldOne()
    {
        using var presentation = Presentation.Create();
        presentation.Security.Signatures.Add(new SignatureRequest(RsaCertificate));
        EncryptedSaveTests.Set(presentation, First, null);
        using var loaded = Presentation.Load(Save(presentation, DocumentFormat.Ppt), EncryptedSaveTests.Options(First));

        EncryptedSaveTests.Set(loaded, Second, null);
        byte[] saved = Save(loaded, DocumentFormat.Ppt);

        Assert.Throws<PowerSharpException>(() => Presentation.Load(saved, EncryptedSaveTests.Options(First)));
        using var changed = Presentation.Load(saved, EncryptedSaveTests.Options(Second));
        Assert.IsTrue(changed.Security.HasPassword);
        changed.Security.RemovePassword();
        using var plain = Presentation.Load(Save(changed, DocumentFormat.Ppt));
        Assert.IsFalse(plain.Security.HasPassword);
    }

    [TestMethod]
    [Requirement("FR-ARC-021")]
    public void ALossWithoutACodeOfItsOwn_IsNamedInTheMessage()
    {
        using var original = Presentation.Create();
        using (var password = SecretValue.FromChars(First))
        {
            original.Security.SetWriteProtection(password, new WriteProtectionSettings { SpinCount = 1000 });
        }

        // A PPTX file has only the hash of the password to modify, which a PPT file cannot hold.
        using var presentation = Presentation.Load(Save(original));
        var sink = new RecordingDiagnosticsSink();
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Ppt, new SaveOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });

        Diagnostic[] losses = [.. sink.With("PS0102")];
        Assert.IsNotEmpty(losses);
        Assert.IsTrue(losses.All(static loss => !loss.Message.Contains('{', StringComparison.Ordinal)), string.Join(" ", losses.Select(static loss => loss.Message)));
    }

    private static void AssertValid(Presentation presentation)
    {
        DocumentSignature result = Assert.ContainsSingle(presentation.Security.Signatures.Verify(Trusting(RsaCertificate)));
        Assert.AreEqual(SignatureValidity.Valid, result.Validity, string.Join(", ", result.Problems));
    }

    private static byte[] Save(Presentation presentation, DocumentFormat format = DocumentFormat.Pptx)
    {
        return EncryptedSaveTests.Save(presentation, format);
    }
}
