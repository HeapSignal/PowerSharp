// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;
using PowerSharp.Security.Protection;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security.Protection;

/// <summary>
/// Tests of <see cref="PptWriteProtection"/> (T32.04.05, FR-SEC-095): a PPT file holds the password to modify itself, and loading and saving keeps it. The files of PowerPoint
/// are tested by <c>SecurityFixtureTests</c> of the conformance project, which needs the corpus.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-095")]
public sealed class PptWriteProtectionTests
{
    private const string WritePassword = "Änderung-1";

    // Record version 0 with instance 3, RT_CString, 20 bytes: [MS-PPT] 2.4.7.
    private static readonly byte[] s_atom = [0x30, 0x00, 0xBA, 0x0F, 20, 0, 0, 0, .. Encoding.Unicode.GetBytes(WritePassword)];

    [TestMethod]
    public void SetAndSavedAsPpt_ComesBack_AndTheFileNeedsNoPasswordToOpen()
    {
        byte[] file = Save(Protected(), DocumentFormat.Ppt);

        using Presentation loaded = Load(file);

        Assert.IsNull(loaded.Security.Encryption);
        Assert.IsFalse(loaded.Security.HasPassword);
        Assert.AreEqual(new WriteProtection("none", 0, IsLegacyForm: false), loaded.Security.WriteProtection);
        AssertAccepts(loaded);
    }

    [TestMethod]
    [Requirement("FR-DOM-305")]
    [Requirement("FR-DOM-306")]
    public void Inspect_OfAFileWithOnlyAPasswordToModify_SaysThatItNeedsNoneToOpen()
    {
        using Presentation source = Protected();
        source.Properties.Core.Title = "Plan";
        using var stream = new MemoryStream(Save(source, DocumentFormat.Ppt));

        PresentationFileInfo info = Presentation.Inspect(stream);

        Assert.IsTrue(info.IsEncrypted);
        Assert.IsFalse(info.IsPasswordProtected);
        Assert.AreEqual(true, info.IsWriteProtected);
        Assert.AreEqual(source.Slides.Count, info.SlideCount);
        Assert.AreEqual((source.DeckSize.Width, source.DeckSize.Height), (info.DeckSize!.Value.Width, info.DeckSize.Value.Height));
        Assert.AreEqual("Plan", info.ReadProperties().Core.Title);
        Assert.IsTrue(info.VerifyModifyPassword(WritePassword));
        Assert.IsFalse(info.VerifyModifyPassword("änderung-1"));

        using var copy = new MemoryStream();
        stream.Position = 0;
        Presentation.UpdateProperties(stream, copy, static properties => properties.Core.Title = "New plan");
        using Presentation updated = Load(copy.ToArray());
        Assert.AreEqual("New plan", updated.Properties.Core.Title);
        AssertAccepts(updated);
    }

    [TestMethod]
    [Requirement("FR-DOM-306")]
    [DataRow(DocumentFormat.Ppt, null)]
    [DataRow(DocumentFormat.Pptx, null)]
    [DataRow(DocumentFormat.Ppt, "open")]
    [DataRow(DocumentFormat.Pptx, "open")]
    public void VerifyModifyPassword_ReadsTheVerifierOfTheFile(DocumentFormat format, string? open)
    {
        using Presentation source = Protected();
        if (open is not null)
        {
            source.Security.SetPassword(SecretValue.FromChars(open));
        }

        byte[] file = Save(source, format);
        PresentationFileInfo info = Presentation.Inspect(new MemoryStream(file), new InspectOptions { Password = open is null ? null : SecretValue.FromChars(open) });

        Assert.AreEqual(open is not null, info.IsPasswordProtected);
        Assert.IsTrue(info.VerifyModifyPassword(WritePassword));
        Assert.IsFalse(info.VerifyModifyPassword("other"));
        if (open is not null)
        {
            Assert.ThrowsExactly<EncryptedDocumentException>(() => Presentation.Inspect(new MemoryStream(file)).VerifyModifyPassword(WritePassword));
        }

        source.Security.RemoveWriteProtection();
        info = Presentation.Inspect(new MemoryStream(Save(source, format)), new InspectOptions { Password = open is null ? null : SecretValue.FromChars(open) });
        Assert.AreEqual(open is null ? false : null, info.IsWriteProtected);
        Assert.IsFalse(info.VerifyModifyPassword(WritePassword));
    }

    [TestMethod]
    public void LoadedPpt_KeepsThePasswordInEverySave()
    {
        using Presentation loaded = Load(Save(Protected(), DocumentFormat.Ppt));
        foreach (DocumentFormat format in (ReadOnlySpan<DocumentFormat>)[DocumentFormat.Ppt, DocumentFormat.Pps, DocumentFormat.Pot, DocumentFormat.Pptx])
        {
            using Presentation again = Load(Save(loaded, format));
            AssertAccepts(again);
            Assert.AreEqual(format == DocumentFormat.Pptx ? "SHA-512" : "none", again.Security.WriteProtection!.AlgorithmName, format.ToString());
        }
    }

    [TestMethod]
    public void LoadedPpt_SavedTwiceAsPptx_HasTheSameHash()
    {
        using Presentation loaded = Load(Save(Protected(), DocumentFormat.Ppt));

        CollectionAssert.AreEqual(Save(loaded, DocumentFormat.Pptx), Save(loaded, DocumentFormat.Pptx));
    }

    [TestMethod]
    public void PasswordToOpenToo_BothComeBack()
    {
        using Presentation presentation = Protected();
        using var open = SecretValue.FromChars("open");
        presentation.Security.SetPassword(open);
        byte[] file = Save(presentation, DocumentFormat.Ppt);

        _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => Load(file));
        using var stream = new MemoryStream(file);
        using var loaded = Presentation.Load(stream, new LoadOptions { Password = open });

        Assert.AreEqual(EncryptionKind.Rc4CryptoApi, loaded.Security.Encryption!.Kind);
        AssertAccepts(loaded);
    }

    [TestMethod]
    public void WrittenFile_IsEncryptedSoThatThePasswordIsNotInPlainSight()
    {
        byte[] file = Save(Protected(), DocumentFormat.Ppt);

        Assert.AreEqual(-1, file.AsSpan().IndexOf(Encoding.Unicode.GetBytes(WritePassword)));
    }

    [TestMethod]
    public void Atom_HasTheHeaderOfTheStandard()
    {
        using Presentation presentation = Protected();
        using var content = new MemoryStream();
        var writer = new RecordWriter(content, new DiagnosticsReporter(new CollectingDiagnosticsSink()));

        PptWriteProtection.Write(writer, presentation.Security);

        CollectionAssert.AreEqual(s_atom, content.ToArray());
    }

    [TestMethod]
    public void Removed_IsNotWritten()
    {
        using Presentation loaded = Load(Save(Protected(), DocumentFormat.Ppt));

        loaded.Security.RemoveWriteProtection();

        Assert.IsNull(loaded.Security.WriteProtection);
        using Presentation again = Load(Save(loaded, DocumentFormat.Ppt));
        Assert.IsNull(again.Security.WriteProtection);
    }

    [TestMethod]
    public void RolledBack_TheFormerPasswordIsThereAgain()
    {
        using Presentation loaded = Load(Save(Protected(), DocumentFormat.Ppt));
        using (var transaction = DeckTransaction.Begin(loaded))
        {
            using var other = SecretValue.FromChars("other");
            loaded.Security.SetWriteProtection(other, new WriteProtectionSettings { SpinCount = 1 });
            loaded.Security.RemoveWriteProtection();
            transaction.Rollback();
        }

        AssertAccepts(loaded);
        using Presentation again = Load(Save(loaded, DocumentFormat.Ppt));
        AssertAccepts(again);
    }

    [TestMethod]
    public void OnlyTheHashIsKnown_ThePptReportsTheLoss()
    {
        using Presentation presentation = Protected();
        Assert.IsFalse(Losses(presentation).Contains("security.writeProtection", StringComparer.Ordinal), "The password is known.");

        using Presentation loaded = Load(Save(presentation, DocumentFormat.Pptx));

        CollectionAssert.Contains(Losses(loaded), "security.writeProtection");
        using Presentation again = Load(Save(loaded, DocumentFormat.Ppt));
        Assert.IsNull(again.Security.WriteProtection);
    }

    [TestMethod]
    public void PasswordWithAControlCharacter_HasNoPlaceInAPpt()
    {
        using var presentation = Presentation.Create();
        using var password = SecretValue.FromChars("a\tb");
        presentation.Security.SetWriteProtection(password, new WriteProtectionSettings { SpinCount = 1 });

        Assert.IsTrue(presentation.Security.VerifyWriteProtectionPassword(password));
        CollectionAssert.Contains(Losses(presentation), "security.writeProtection");
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        using var presentation = new Presentation();
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PptWriteProtection.Write(null!, presentation.Security));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => presentation.Security.LoadWritePassword(null!));
    }

    private static string[] Losses(Presentation presentation)
    {
        return [.. PptConversion.Preview(presentation, DocumentFormat.Ppt).Losses.Select(static loss => loss.Feature)];
    }

    private static Presentation Protected()
    {
        var presentation = Presentation.Create();
        using var password = SecretValue.FromChars(WritePassword);
        presentation.Security.SetWriteProtection(password, new WriteProtectionSettings { SpinCount = 1000 });
        return presentation;
    }

    private static void AssertAccepts(Presentation presentation)
    {
        using var right = SecretValue.FromChars(WritePassword);
        using var wrong = SecretValue.FromChars(WritePassword + "x");
        Assert.IsTrue(presentation.Security.VerifyWriteProtectionPassword(right));
        Assert.IsFalse(presentation.Security.VerifyWriteProtectionPassword(wrong));
    }

    private static byte[] Save(Presentation presentation, DocumentFormat format)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, format);
        return stream.ToArray();
    }

    private static Presentation Load(byte[] file)
    {
        return Presentation.Load(new MemoryStream(file));
    }
}
