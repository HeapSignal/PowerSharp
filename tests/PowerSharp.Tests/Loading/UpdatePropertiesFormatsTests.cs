// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Loading;

/// <summary>Tests of <c>Presentation.UpdateProperties</c> on binary and OpenDocument presentations: only the properties differ.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-307")]
public sealed class UpdatePropertiesFormatsTests
{
    private const string Password = "open sesame";

    private static byte[] Deck(DocumentFormat format, string? password = null, bool hidesProperties = false)
    {
        using var presentation = Presentation.Create();
        var bounds = new Rect2D(Length.FromCentimeters(2), Length.FromCentimeters(3), Length.FromCentimeters(6), Length.FromCentimeters(4));
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddGeometry(PresetShape.Rectangle, bounds, "Text of the slide");
        presentation.Properties.Core.Title = "Old title";
        presentation.Properties.Core.Subject = "Subject";
        presentation.Properties.Custom.Set("Department", PropertyValue.From("Sales"));
        if (password is not null)
        {
            presentation.Security.SetPassword(SecretValue.FromChars(password));
            presentation.Security.EncryptDocumentProperties = hidesProperties;
        }

        using var stream = new MemoryStream();
        presentation.Save(stream, format);
        return stream.ToArray();
    }

    private static byte[] Update(byte[] file, string? password = null)
    {
        using var output = new MemoryStream();
        var options = new UpdatePropertiesOptions { Password = password is null ? null : SecretValue.FromChars(password) };
        Presentation.UpdateProperties(
            new MemoryStream(file),
            output,
            static properties =>
            {
                Assert.AreEqual("Old title", properties.Core.Title);
                properties.Core.Title = "New title";
            },
            options);
        return output.ToArray();
    }

    private static void AssertUpdated(byte[] file, string? password = null)
    {
        using var presentation = Presentation.Load(new MemoryStream(file), new LoadOptions { Password = password is null ? null : SecretValue.FromChars(password) });
        Assert.AreEqual("New title", presentation.Properties.Core.Title);
        Assert.AreEqual("Subject", presentation.Properties.Core.Subject);
        Assert.AreEqual(PropertyValue.From("Sales"), presentation.Properties.Custom["Department"].Value);
        Assert.AreEqual("Text of the slide", ((VectorShape)presentation.Slides[0].Shapes.Shapes[^1]).TextBody!.GetPlainText());
    }

    private static Dictionary<string, byte[]> Streams(byte[] file)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var compound = CompoundFile.Open(new MemoryStream(file, writable: false), scope);
        var streams = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (CfbStreamEntry entry in compound.Root.Entries.OfType<CfbStreamEntry>())
        {
            using Stream content = entry.OpenRead();
            using var copy = new MemoryStream();
            content.CopyTo(copy);
            streams.Add(entry.Name, copy.ToArray());
        }

        return streams;
    }

    [TestMethod]
    [DataRow(null, false)]
    [DataRow(Password, false)]
    [DataRow(Password, true)]
    [Requirement("FR-PPT-341")]
    public void BinaryPresentation_OnlyThePropertyStreamsDiffer(string? password, bool hidesProperties)
    {
        byte[] file = Deck(DocumentFormat.Ppt, password, hidesProperties);

        byte[] updated = Update(file, password);

        AssertUpdated(updated, password);
        Dictionary<string, byte[]> before = Streams(file);
        Dictionary<string, byte[]> after = Streams(updated);
        CollectionAssert.AreEquivalent(before.Keys, after.Keys);
        string[] changed = [.. before.Keys.Where(name => !before[name].AsSpan().SequenceEqual(after[name]))];
        Assert.AreEqual(hidesProperties ? "EncryptedSummary" : "\u0005SummaryInformation", string.Join(' ', changed));
    }

    [TestMethod]
    [DataRow(DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Otp)]
    [Requirement("FR-ODP-396")]
    public void OpenDocumentPackage_OnlyTheMetadataDiffers(DocumentFormat format)
    {
        byte[] file = Deck(format);

        byte[] updated = Update(file);

        AssertUpdated(updated);
        using var before = new ZipArchive(new MemoryStream(file));
        using var after = new ZipArchive(new MemoryStream(updated));
        CollectionAssert.AreEqual(before.Entries.Select(static entry => entry.FullName).ToArray(), after.Entries.Select(static entry => entry.FullName).ToArray());
        string[] changed = [.. before.Entries.Where(entry => entry.Crc32 != after.GetEntry(entry.FullName)!.Crc32).Select(static entry => entry.FullName)];
        CollectionAssert.AreEqual((string[])["meta.xml"], changed);
    }

    [TestMethod]
    [Requirement("FR-ODP-396")]
    public void OpenDocumentPackage_KeepsTheGenerator_AndGetsMetadataItDidNotHave()
    {
        byte[] file = Edit(Deck(DocumentFormat.Odp), "meta.xml", static text => System.Text.RegularExpressions.Regex.Replace(text, "(<meta:generator>)[^<]*", "$1Other/9.1$Linux"));
        using (var updated = new ZipArchive(new MemoryStream(Update(file))))
        {
            using var reader = new StreamReader(updated.GetEntry("meta.xml")!.Open());
            Assert.Contains("<meta:generator>Other/9.1$Linux<", reader.ReadToEnd());
        }

        file = Edit(Edit(file, "meta.xml", static _ => null), "META-INF/manifest.xml", static text => System.Text.RegularExpressions.Regex.Replace(text, "<manifest:file-entry[^>]*\"meta.xml\"[^>]*/>", string.Empty));
        using var output = new MemoryStream();
        Presentation.UpdateProperties(new MemoryStream(file), output, static properties => properties.Core.Title = "New title");
        using var presentation = Presentation.Load(new MemoryStream(output.ToArray()));
        Assert.AreEqual("New title", presentation.Properties.Core.Title);
        using var added = new ZipArchive(output);
        using var manifest = new StreamReader(added.GetEntry("META-INF/manifest.xml")!.Open());
        Assert.Contains("\"meta.xml\"", manifest.ReadToEnd());
        Assert.AreEqual("mimetype", added.Entries[0].FullName);
    }

    [TestMethod]
    [Requirement("FR-ODP-396")]
    public void FlatDocument_ChangesOnlyItsMetadata()
    {
        byte[] file = Deck(DocumentFormat.Fodp);

        byte[] updated = Update(file);

        AssertUpdated(updated);
        string before = Encoding.UTF8.GetString(file);
        string after = Encoding.UTF8.GetString(updated);
        Assert.AreEqual(before[before.IndexOf("<office:body", StringComparison.Ordinal)..].Trim(), after[after.IndexOf("<office:body", StringComparison.Ordinal)..].Trim());
    }

    [TestMethod]
    [Requirement("FR-ODP-396")]
    [Requirement("FR-DOM-308")]
    public void EncryptedOpenDocument_IsRefusedAndNothingIsWritten()
    {
        byte[] file = Deck(DocumentFormat.Odp, Password);
        using var output = new MemoryStream();

        _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => Presentation.UpdateProperties(new MemoryStream(file), output, static _ => { }));
        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() =>
            Presentation.UpdateProperties(new MemoryStream(file), output, static _ => { }, new UpdatePropertiesOptions { Password = SecretValue.FromChars(Password) }));

        Assert.AreEqual(0, output.Length);
    }

    private static byte[] Edit(byte[] file, string name, Func<string, string?> change)
    {
        using var copy = new MemoryStream();
        copy.Write(file);
        using (var archive = new ZipArchive(copy, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = archive.GetEntry(name)!;
            string? text;
            using (var reader = new StreamReader(entry.Open()))
            {
                text = change(reader.ReadToEnd());
            }

            entry.Delete();
            if (text is not null)
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write(text);
            }
        }

        return copy.ToArray();
    }
}
