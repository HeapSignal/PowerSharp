// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt;
using PowerSharp.Objects;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Ole;
using PowerSharp.Tests.Pictures;

namespace PowerSharp.Tests.Formats.Ppt;

/// <summary>Tests of <see cref="PptInspector"/> (T22.27.03, FR-DOM-305, FR-DOM-306, FR-DOM-308, FR-DOM-309): the facts and the properties of a binary file without a load of it.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-305")]
[Requirement("FR-DOM-306")]
public sealed class PptInspectorTests
{
    private const string Password = "test-only";

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Inspect_GivesTheFactsOfTheDocument(bool hasMacros)
    {
        byte[] file = Deck(hasMacros);

        PresentationFileInfo info = Presentation.Inspect(new MemoryStream(file));

        using var loaded = Presentation.Load(file);
        Assert.AreEqual(DocumentFormat.Ppt, info.Format);
        Assert.AreEqual(3, info.SlideCount);
        Assert.AreEqual(loaded.DeckSize, info.DeckSize);
        Assert.AreEqual(hasMacros, info.HasMacros);
        Assert.IsFalse(info.HasDigitalSignatures);
        Assert.IsFalse(info.IsEncrypted);
        Assert.IsNull(info.Content);
    }

    [TestMethod]
    [Requirement("FR-DOM-309")]
    public void Inspect_WithTheSummary_CountsTheObjectsAndTheNotes()
    {
        PresentationFileInfo info = Presentation.Inspect(new MemoryStream(Deck(hasMacros: false)), new InspectOptions { IncludeContentSummary = true });

        PresentationContentSummary content = info.Content!;
        Assert.AreEqual(3, content.SlideCount);
        Assert.AreEqual(1, content.NotesPageCount);
        Assert.AreEqual(1, content.EmbeddedObjectCount);
        Assert.AreEqual(0, content.ExternalRelationshipCount);
    }

    [TestMethod]
    public void ReadProperties_GivesThoseOfALoad()
    {
        byte[] file = Deck(hasMacros: false);

        PresentationMetadata properties = Presentation.Inspect(new MemoryStream(file)).ReadProperties();

        using var loaded = Presentation.Load(file);
        Assert.AreEqual("The title", properties.Core.Title);
        Assert.AreEqual(loaded.Properties.Core.Title, properties.Core.Title);
        Assert.AreEqual(loaded.Properties.Extended.Slides, properties.Extended.Slides);
    }

    /// <summary>The slides of an encrypted file cannot be counted; its properties need the password only when they are encrypted too.</summary>
    [TestMethod]
    [Requirement("FR-DOM-308")]
    [DataRow(false)]
    [DataRow(true)]
    public void AnEncryptedFile_NeedsThePasswordForEncryptedProperties(bool encryptsProperties)
    {
        byte[] file = Deck(hasMacros: true, encryptsProperties);

        PresentationFileInfo info = Presentation.Inspect(new MemoryStream(file));

        Assert.IsTrue(info.IsEncrypted);
        Assert.IsNull(info.SlideCount);
        Assert.IsFalse(info.HasMacros);
        if (encryptsProperties)
        {
            _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => info.ReadProperties());
        }
        else
        {
            Assert.AreEqual("The title", info.ReadProperties().Core.Title);
        }

        using var password = SecretValue.FromChars(Password.AsSpan());
        Assert.AreEqual("The title", Presentation.Inspect(new MemoryStream(file), new InspectOptions { Password = password }).ReadProperties().Core.Title);
    }

    private static byte[] Deck(bool hasMacros, bool? encryptsProperties = null)
    {
        using var presentation = Presentation.Create();
        presentation.Properties.Core.Title = "The title";
        for (int i = 0; i < 3; i++)
        {
            _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        }

        byte[] storage = ObjectRecords.Cfb(new Guid("00020820-0000-0000-C000-000000000046"), ("Workbook", [1, 2, 3, 4, 5, 6, 7, 8]));
        _ = presentation.Slides[0].Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(storage, "book.xls"), PictureDeck.Box(914_400, 914_400, 1_828_800, 914_400));
        presentation.Slides[1].EnsureNotes().NotesText!.SetText("A note");
        if (hasMacros)
        {
            presentation.EnsureVbaProject().Modules.AddStandardModule("Module1").SourceCode = "Attribute VB_Name = \"Module1\"\r\nSub Hello()\r\nEnd Sub\r\n";
        }

        if (encryptsProperties is { } encrypts)
        {
            using var password = SecretValue.FromChars(Password.AsSpan());
            presentation.Security.SetPassword(password, new EncryptionSettings { Rc4KeyBits = 128 });
            presentation.Security.EncryptDocumentProperties = encrypts;
        }

        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Ppt);
        return output.ToArray();
    }
}
