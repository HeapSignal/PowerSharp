// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security;

/// <summary>What <see cref="Presentation.Inspect(Stream, InspectOptions?)"/> says about protection and labels, and what the labels of a deck become in a file, in every format that holds them.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class InspectAcrossFormatsTests
{
    private static readonly Guid s_label = new("3f2c8a14-7b51-4e9d-a6c0-1d8e5f7b9a23");
    private static readonly Guid s_site = new("9b6e2d41-5c83-4a07-8f1e-b3d0a7c4e592");
    private static readonly DateTimeOffset s_date = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    [TestMethod]
    [Requirement("FR-DOM-306")]
    [Requirement("FR-SEC-091")]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.PptxFlatXml)]
    [DataRow(DocumentFormat.Ppt)]
    public void PasswordToModify_IsSeenAndChecked(DocumentFormat format)
    {
        using var deck = Presentation.Create();
        deck.Security.SetWriteProtection(SecretValue.FromChars("modify"));

        PresentationFileInfo info = Inspect(Save(deck, format));

        Assert.IsTrue(info.IsWriteProtected);
        Assert.IsFalse(info.IsPasswordProtected);
        Assert.IsTrue(info.VerifyModifyPassword("modify"));
        Assert.IsFalse(info.VerifyModifyPassword("Modify"));
    }

    [TestMethod]
    [Requirement("FR-DOM-306")]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Fodp)]
    public void WithoutAPasswordToModify_NoneIsRight(DocumentFormat format)
    {
        using var deck = Presentation.Create();

        PresentationFileInfo info = Inspect(Save(deck, format));

        Assert.IsFalse(info.IsWriteProtected ?? false);
        Assert.IsFalse(info.VerifyModifyPassword("modify"));
    }

    [TestMethod]
    [Requirement("FR-DOM-306")]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Ppt)]
    public void PasswordToModifyOfAnEncryptedFile_NeedsThePasswordToOpen(DocumentFormat format)
    {
        using var deck = Presentation.Create();
        deck.Security.SetWriteProtection(SecretValue.FromChars("modify"));
        deck.Security.SetPassword(SecretValue.FromChars("open"));
        byte[] file = Save(deck, format);

        _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => Inspect(file).VerifyModifyPassword("modify"));

        using var stream = new MemoryStream(file);
        PresentationFileInfo info = Presentation.Inspect(stream, new InspectOptions { Password = SecretValue.FromChars("open") });
        Assert.IsTrue(info.IsPasswordProtected);
        Assert.IsTrue(info.VerifyModifyPassword("modify"));
    }

    [TestMethod]
    [Requirement("FR-SEC-006")]
    [DataRow(40)]
    [DataRow(56)]
    [DataRow(128)]
    public void Rc4_TheKeySizeIsTheOneOfTheFile(int keyBits)
    {
        using var deck = Presentation.Create();
        deck.Security.SetPassword(SecretValue.FromChars("open"), new EncryptionSettings { Kind = EncryptionKind.Rc4CryptoApi, Rc4KeyBits = keyBits });

        EncryptionInfo? info = Inspect(Save(deck, DocumentFormat.Ppt)).Encryption;

        Assert.IsNotNull(info);
        Assert.AreEqual(keyBits, info.KeyBits);
        Assert.IsNull(info.SpinCount, "The password is hashed once.");
    }

    [TestMethod]
    [Requirement("FR-SEC-186")]
    [Requirement("FR-SEC-187")]
    [Requirement("FR-SEC-188")]
    [DataRow(DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Pps)]
    [DataRow(DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Fodp)]
    public void Labels_OfAFormatWithoutALabelPart_AreInItsProperties(DocumentFormat format)
    {
        using Presentation deck = Labeled();
        byte[] file = Save(deck, format);

        Assert.IsTrue(Inspect(file).HasSensitivityLabels);
        Assert.HasCount(0, deck.Properties.Custom, "A save leaves the model as it is.");
        using Presentation loaded = Load(file);
        AssertLabel(Assert.ContainsSingle(loaded.Security.SensitivityLabels));

        using Presentation again = Load(Save(loaded, DocumentFormat.Pptx));
        AssertLabel(Assert.ContainsSingle(again.Security.SensitivityLabels));
    }

    [TestMethod]
    [Requirement("FR-SEC-188")]
    public void Labels_OfAFlatPackage_AreSeen()
    {
        using Presentation deck = Labeled();
        Assert.IsTrue(Inspect(Save(deck, DocumentFormat.PptxFlatXml)).HasSensitivityLabels);
        using var plain = Presentation.Create();
        Assert.IsFalse(Inspect(Save(plain, DocumentFormat.PptxFlatXml)).HasSensitivityLabels);
        Assert.IsFalse(Inspect(Save(plain, DocumentFormat.Fodp)).HasSensitivityLabels);
    }

    [TestMethod]
    [Requirement("FR-SEC-183")]
    public void LegacyProperties_AreWrittenOnRequest()
    {
        using Presentation deck = Labeled();

        using Presentation without = Load(Save(deck, DocumentFormat.Pptx));
        using Presentation with = Load(Save(deck, DocumentFormat.Pptx, Legacy()));

        Assert.HasCount(0, without.Properties.Custom);
        Assert.IsTrue(with.Properties.Custom.All(static property => property.Name.StartsWith("MSIP_Label_" + s_label, StringComparison.OrdinalIgnoreCase)));
        AssertLabel(Assert.ContainsSingle(with.Security.SensitivityLabels));
        _ = Assert.Throws<ArgumentException>(static () => new SaveOptions { Security = new SecuritySaveOptions { Labels = null! } }.Validate());
    }

    [TestMethod]
    [Requirement("FR-SEC-184")]
    [DataRow(DocumentFormat.Pptx, true)]
    [DataRow(DocumentFormat.Pptx, false)]
    [DataRow(DocumentFormat.Ppt, true)]
    [DataRow(DocumentFormat.Ppt, false)]
    [DataRow(DocumentFormat.Odp, true)]
    [DataRow(DocumentFormat.Odp, false)]
    public void ADeletedLabel_DoesNotComeBackFromTheProperties(DocumentFormat format, bool clear)
    {
        using Presentation deck = Labeled();
        using Presentation loaded = Load(Save(deck, format, Legacy()));
        _ = loaded.Properties.Custom.Set("Mine", PropertyValue.From("stays"));

        if (clear)
        {
            loaded.Security.SensitivityLabels.Clear();
        }
        else
        {
            Assert.IsTrue(loaded.Security.SensitivityLabels.Remove(s_label, LabelRemoval.Delete));
        }

        using Presentation again = Load(Save(loaded, format));
        Assert.IsEmpty(again.Security.SensitivityLabels);
        Assert.AreEqual("Mine", Assert.ContainsSingle(again.Properties.Custom).Name);
    }

    private static Presentation Labeled()
    {
        var deck = Presentation.Create();
        SensitivityLabel label = deck.Security.SensitivityLabels.Set(s_label, s_site, LabelAssignmentMethod.Privileged, ContentMarkings.Footer);
        label.Name = "Internal";
        label.SetDate = s_date;
        return deck;
    }

    private static void AssertLabel(SensitivityLabel label)
    {
        Assert.AreEqual(s_label, label.Id);
        Assert.AreEqual(s_site, label.SiteId);
        Assert.AreEqual(LabelAssignmentMethod.Privileged, label.Method);
        Assert.AreEqual(ContentMarkings.Footer, label.ContentMarkings);
        Assert.IsTrue(label.Enabled);
        Assert.IsFalse(label.Removed);
    }

    private static SaveOptions Legacy()
    {
        return new SaveOptions { Security = new SecuritySaveOptions { Labels = new LabelOptions { WriteLegacyCustomProperties = true } } };
    }

    private static byte[] Save(Presentation deck, DocumentFormat format, SaveOptions? options = null)
    {
        using var stream = new MemoryStream();
        deck.Save(stream, format, options);
        return stream.ToArray();
    }

    private static Presentation Load(byte[] file)
    {
        return Presentation.Load(file, new LoadOptions());
    }

    // The information reads on from the stream when it is asked for more.
    private static PresentationFileInfo Inspect(byte[] file)
    {
        return Presentation.Inspect(new MemoryStream(file));
    }
}
