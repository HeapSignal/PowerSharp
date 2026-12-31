// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats.Odf;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Odf.Crypto;
using PowerSharp.Tests.Pictures;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>Tests of <see cref="OdfInspector"/> (T23.26.06, FR-DOM-305, FR-DOM-306, FR-DOM-308, FR-DOM-309): the facts and the properties of an OpenDocument file without a load of it.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-305")]
[Requirement("FR-DOM-306")]
public sealed class OdfInspectorTests
{
    private const string Password = "test-only";
    private const string Script = "<office:scripts><office:script script:language=\"ooo:Basic\" xmlns:script=\"urn:oasis:names:tc:opendocument:xmlns:script:1.0\"/></office:scripts>";

    [TestMethod]
    [DataRow(DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Otp)]
    [DataRow(DocumentFormat.Fodp)]
    public void Inspect_GivesTheFactsOfALoad(DocumentFormat format)
    {
        byte[] file = Deck(format);

        PresentationFileInfo info = Presentation.Inspect(new MemoryStream(file));

        using var loaded = Presentation.Load(file);
        Assert.AreEqual(format, info.Format);
        Assert.AreEqual(3, info.SlideCount);
        Assert.AreEqual(loaded.DeckSize, info.DeckSize);
        Assert.AreNotEqual(DeckSize.Default, info.DeckSize);
        Assert.IsFalse(info.HasMacros);
        Assert.IsFalse(info.HasDigitalSignatures);
        Assert.IsFalse(info.IsEncrypted);
        Assert.IsNull(info.Conformance);
        Assert.IsNull(info.Content);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Fodp)]
    [Requirement("FR-DOM-309")]
    public void Inspect_WithTheSummary_CountsWhatThePagesHold(DocumentFormat format)
    {
        PresentationFileInfo info = Presentation.Inspect(new MemoryStream(Deck(format)), new InspectOptions { IncludeContentSummary = true });

        PresentationContentSummary content = info.Content!;
        Assert.AreEqual(3, content.SlideCount);
        Assert.AreEqual(1, content.HiddenSlideCount);
        Assert.AreEqual(1, content.NotesPageCount);
        Assert.AreEqual(1, content.CommentCount);
        Assert.AreEqual(1, content.ExternalRelationshipCount);
        Assert.AreEqual(0, content.CustomXmlPartCount);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Otp)]
    [DataRow(DocumentFormat.Fodp)]
    public void ReadProperties_GivesThoseOfALoad(DocumentFormat format)
    {
        byte[] file = Deck(format);

        PresentationMetadata properties = Presentation.Inspect(new MemoryStream(file)).ReadProperties();

        using var loaded = Presentation.Load(file);
        Assert.AreEqual("The title", properties.Core.Title);
        Assert.AreEqual(PropertyValue.From(12.5), properties.Custom["Score"].Value);
        AssertSame(loaded.Properties, properties);
    }

    /// <summary>The macros of a package are files or the element in its content; an empty element is none.</summary>
    [TestMethod]
    [DataRow("<office:scripts/>", null, false)]
    [DataRow(Script, null, true)]
    [DataRow("<office:scripts/>", "Basic/Standard/Module1.xml", true)]
    [DataRow("<office:scripts/>", "Scripts/python/a.py", true)]
    [DataRow("<office:scripts/>", "Extra/Module1.xml", false)]
    public void Inspect_FindsTheMacrosOfALoad(string scripts, string? path, bool expected)
    {
        byte[] file = path is null
            ? OdpPresentationLoaderTests.Package(scripts: scripts)
            : OdpPresentationLoaderTests.Package(scripts: scripts, files: [(path, "<a/>"u8.ToArray(), "text/xml")]);

        PresentationFileInfo info = Presentation.Inspect(new MemoryStream(file));

        using var loaded = Presentation.Load(file);
        Assert.AreEqual(expected, info.HasMacros);
        Assert.AreEqual(loaded.OdfSource!.Macros.IsPresent, info.HasMacros);
    }

    [TestMethod]
    public void Inspect_FindsTheScriptsOfAFlatFile()
    {
        string flat = Encoding.UTF8.GetString(Deck(DocumentFormat.Fodp));
        int styles = flat.IndexOf("<office:styles", StringComparison.Ordinal);
        byte[] file = Encoding.UTF8.GetBytes(flat.Insert(styles, Script));

        PresentationFileInfo info = Presentation.Inspect(new MemoryStream(file));

        using var loaded = Presentation.Load(file);
        Assert.IsTrue(info.HasMacros);
        Assert.IsTrue(loaded.OdfSource!.Macros.IsPresent);
    }

    /// <summary>The slides of an encrypted file cannot be counted, but that it is encrypted and how is known without the password; with it only <c>meta.xml</c> is decrypted.</summary>
    [TestMethod]
    [Requirement("FR-DOM-308")]
    public void AnEncryptedFile_GivesItsFlagsAndNeedsThePasswordForItsProperties()
    {
        byte[] file = Deck(DocumentFormat.Odp, Password);

        PresentationFileInfo info = Presentation.Inspect(new MemoryStream(file));

        Assert.IsTrue(info.IsEncrypted);
        Assert.IsTrue(info.IsPasswordProtected);
        Assert.IsNull(info.SlideCount);
        Assert.IsNull(info.DeckSize);
        _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => info.ReadProperties());
        using var wrong = SecretValue.FromChars("another");
        _ = Assert.ThrowsExactly<WrongPasswordException>(() => Presentation.Inspect(new MemoryStream(file), new InspectOptions { Password = wrong }).ReadProperties());
        using var password = SecretValue.FromChars(Password.AsSpan());
        PresentationMetadata properties = Presentation.Inspect(new MemoryStream(file), new InspectOptions { Password = password }).ReadProperties();
        using var loaded = Presentation.Load(file, new LoadOptions { Password = password });
        AssertSame(loaded.Properties, properties);
        Assert.AreEqual("The title", properties.Core.Title);
    }

    /// <summary>The ways of LibreOffice: Blowfish and AES for each file, and one encrypted package.</summary>
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)] // Argon2id with the 64 MB of LibreOffice: a second or more for each key.
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [Requirement("FR-DOM-308")]
    public void AFileOfLibreOffice_GivesItsPropertiesWithThePassword(int kind)
    {
        byte[] file = new[] { LibreOfficeEncryptedFiles.Blowfish, LibreOfficeEncryptedFiles.AesCbc12, LibreOfficeEncryptedFiles.AesCbc13, LibreOfficeEncryptedFiles.AesGcmWholePackage }[kind];
        using var password = SecretValue.FromChars(LibreOfficeEncryptedFiles.Password.AsSpan());

        PresentationFileInfo info = Presentation.Inspect(new MemoryStream(file), new InspectOptions { Password = password });

        Assert.IsTrue(info.IsEncrypted);
        Assert.IsNull(info.SlideCount);
        Assert.AreEqual("LibreOffice", info.ReadProperties().Extended.Application);

        // The key of the encrypted package takes seconds to derive; LibreOfficeEncryptionTests loads this file, so it is not derived a second time here.
        if (kind != 3)
        {
            using var loaded = Presentation.Load(file, new LoadOptions { Password = password });
            AssertSame(loaded.Properties, info.ReadProperties());
        }
    }

    [TestMethod]
    public void AFileWithoutSlidesElement_FailsAsALoadDoes()
    {
        string flat = Encoding.UTF8.GetString(Deck(DocumentFormat.Fodp));
        int start = flat.IndexOf("<office:presentation", StringComparison.Ordinal);
        int end = flat.IndexOf("</office:presentation>", StringComparison.Ordinal) + "</office:presentation>".Length;
        byte[] file = Encoding.UTF8.GetBytes(flat.Remove(start, end - start));

        CorruptDocumentException expected = Assert.ThrowsExactly<CorruptDocumentException>(() => Presentation.Load(file));
        CorruptDocumentException actual = Assert.ThrowsExactly<CorruptDocumentException>(() => Presentation.Inspect(new MemoryStream(file)));

        Assert.AreEqual(expected.Message, actual.Message);
        Assert.AreEqual(expected.Code, actual.Code);
    }

    [TestMethod]
    public void AFileThatEndsInTheMiddle_IsCorrupt()
    {
        byte[] file = Deck(DocumentFormat.Fodp);

        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => Presentation.Inspect(new MemoryStream(file[..(file.Length - 200)])));
    }

    /// <summary>Compares every property that both sides can have.</summary>
    internal static void AssertSame(PresentationMetadata expected, PresentationMetadata actual)
    {
        Assert.AreEqual(expected.Core.Title, actual.Core.Title);
        Assert.AreEqual(expected.Core.Subject, actual.Core.Subject);
        Assert.AreEqual(expected.Core.Creator, actual.Core.Creator);
        Assert.AreEqual(expected.Core.Keywords, actual.Core.Keywords);
        Assert.AreEqual(expected.Core.Description, actual.Core.Description);
        Assert.AreEqual(expected.Core.LastModifiedBy, actual.Core.LastModifiedBy);
        Assert.AreEqual(expected.Core.Revision, actual.Core.Revision);
        Assert.AreEqual(expected.Core.Language, actual.Core.Language);
        Assert.AreEqual(expected.Core.Created, actual.Core.Created);
        Assert.AreEqual(expected.Core.Modified, actual.Core.Modified);
        Assert.AreEqual(expected.Core.LastPrinted, actual.Core.LastPrinted);
        Assert.AreEqual(expected.Extended.Application, actual.Extended.Application);
        Assert.AreEqual(expected.Extended.AppVersion, actual.Extended.AppVersion);
        Assert.AreEqual(expected.Extended.Template, actual.Extended.Template);
        Assert.AreEqual(expected.Extended.TotalEditingTime, actual.Extended.TotalEditingTime);
        CollectionAssert.AreEqual(
            expected.Custom.Select(static property => (property.Name, property.Value)).ToList(), actual.Custom.Select(static property => (property.Name, property.Value)).ToList());
    }

    private static byte[] Deck(DocumentFormat format, string? password = null)
    {
        using var presentation = Presentation.Create();
        presentation.DeckSize = DeckSize.FromPreset(SlideSizePreset.Screen4x3);
        presentation.Properties.Core.Title = "The title";
        presentation.Properties.Core.Keywords = "one; two";
        _ = presentation.Properties.Custom.Set("Score", PropertyValue.From(12.5));
        for (int i = 0; i < 3; i++)
        {
            _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        }

        presentation.Slides[1].Hidden = true;
        presentation.Slides[1].EnsureNotes().NotesText!.SetText("A note");
        _ = presentation.Slides[2].Comments.Add(presentation.Commenters.Add("Reviewer", "R"), "A comment");
        presentation.Slides[2].Shapes.Shapes.AddTextBox(PictureDeck.Box(914_400, 914_400, 1_828_800, 914_400)).ClickAction = Hyperlink.ToUrl("https://example.com/a");
        if (password is not null)
        {
            using var secret = SecretValue.FromChars(password.AsSpan());
            presentation.Security.SetPassword(secret);
        }

        using var output = new MemoryStream();
        presentation.Save(output, format);
        return output.ToArray();
    }
}
