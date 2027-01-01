// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Agent.Builder;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>ODP packages with a damaged picture under both repair policies (FR-DOM-304, FR-PKG-061).</summary>
[TestClass]
public sealed class DamagedOdpTests
{
    private static readonly Size2D s_grid = new(Length.FromCentimeters(1), Length.FromCentimeters(1));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void APictureWithAWrongChecksum_FailsUnderStrictBeforeAnythingIsSavedAndIsReportedUnderRepair(bool isWhole)
    {
        byte[] deck = DeckWithPicture();
        if (!isWhole)
        {
            ChangePictureChecksum(deck);
        }

        var sink = new RecordingDiagnosticsSink();
        SaveAgain(deck, RepairPolicy.Repair, sink);
        Assert.AreEqual(!isWhole, sink.Diagnostics.Any(static diagnostic => diagnostic.Code.Value == "PS0606"), string.Join('\n', sink.Diagnostics));

        if (isWhole)
        {
            SaveAgain(deck, RepairPolicy.Strict, new RecordingDiagnosticsSink());
        }
        else
        {
            _ = Assert.ThrowsExactly<CorruptDocumentException>(() => SaveAgain(deck, RepairPolicy.Strict, new RecordingDiagnosticsSink()));
        }
    }

    /// <summary>The properties and the view settings are not the slides, so a deck is shown without them; the two other parts are the slides.</summary>
    [TestMethod]
    [Requirement("FR-ODP-453")]
    [DataRow("meta.xml", false)]
    [DataRow("meta.xml", true)]
    [DataRow("settings.xml", false)]
    [DataRow("settings.xml", true)]
    public void ADamagedOptionalPart_IsReportedAndTheDefaultsStay(string part, bool isCompressedData)
    {
        byte[] deck = Damage(DeckWithProperties(), part, isCompressedData);
        var sink = new RecordingDiagnosticsSink();

        using var presentation = Presentation.Load(new MemoryStream(deck, writable: false), new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });

        Assert.HasCount(1, presentation.Slides);
        Assert.IsTrue(presentation.Slides[0].Shapes.Shapes.OfType<VectorShape>().Any(static shape => shape.TextBody?.GetPlainText() == "Text"));
        Assert.AreEqual(part == "meta.xml" ? null : "A title", presentation.Properties.Core.Title);
        Assert.AreEqual(part != "settings.xml", presentation.ViewSettings.GridSpacing == s_grid);
        Diagnostic found = sink.Diagnostics.Single(static diagnostic => diagnostic.Code.Value == "PS2103");
        Assert.AreEqual(part, found.Location?.PartName);
        Assert.IsFalse(sink.Diagnostics.Any(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error && diagnostic.Code.Value != "PS0610"), string.Join('\n', sink.Diagnostics));

        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Odp);
        using var again = Presentation.Load(new MemoryStream(output.ToArray()));
        Assert.HasCount(1, again.Slides);
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    [DataRow("meta.xml")]
    [DataRow("settings.xml")]
    public void ADamagedOptionalPart_FailsUnderStrict(string part)
    {
        byte[] deck = Damage(DeckWithProperties(), part, isCompressedData: false);

        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => Presentation.Load(new MemoryStream(deck, writable: false), new LoadOptions { Repair = RepairPolicy.Strict }));
    }

    [TestMethod]
    [Requirement("FR-ODP-453")]
    [DataRow("content.xml")]
    [DataRow("styles.xml")]
    public void ADamagedPartOfTheSlides_StillEndsTheLoad(string part)
    {
        byte[] deck = Damage(DeckWithProperties(), part, isCompressedData: false);

        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => Presentation.Load(new MemoryStream(deck, writable: false)));
    }

    [TestMethod]
    [Requirement("FR-DOM-308")]
    public void TheProperties_OfADamagedPart_AreEmpty()
    {
        byte[] deck = Damage(DeckWithProperties(), "meta.xml", isCompressedData: false);

        Assert.IsNull(Presentation.Inspect(new MemoryStream(deck, writable: false)).ReadProperties().Core.Title);
    }

    private static byte[] DeckWithProperties()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddTextBox(
            new Rect2D(Length.FromCentimeters(2), Length.FromCentimeters(3), Length.FromCentimeters(8), Length.FromCentimeters(4)), "Text");
        presentation.Properties.Core.Title = "A title";
        presentation.ViewSettings.GridSpacing = s_grid;
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Odp);
        return output.ToArray();
    }

    // Cuts the XML of a part before its last tag, so that what comes before was read, or makes its first Deflate block one of the type that is not in use.
    private static byte[] Damage(byte[] deck, string part, bool isCompressedData)
    {
        using var changed = new MemoryStream();
        changed.Write(deck);
        using (var archive = new ZipArchive(changed, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = archive.GetEntry(part)!;
            string text;
            using (var reader = new StreamReader(entry.Open()))
            {
                text = reader.ReadToEnd();
            }

            entry.Delete();
            using var writer = new StreamWriter(archive.CreateEntry(part).Open());
            writer.Write(isCompressedData ? text : text[..text.LastIndexOf('<')]);
        }

        byte[] result = changed.ToArray();
        if (isCompressedData)
        {
            int name = result.AsSpan().IndexOf(Encoding.UTF8.GetBytes(part));
            Assert.IsGreaterThan(30, name);
            int header = name - 30;
            Assert.AreEqual(part.Length, BinaryPrimitives.ReadUInt16LittleEndian(result.AsSpan(header + 26)));
            result[name + part.Length + BinaryPrimitives.ReadUInt16LittleEndian(result.AsSpan(header + 28))] = 0xFF;
        }

        return result;
    }

    private static void SaveAgain(byte[] deck, RepairPolicy repair, RecordingDiagnosticsSink sink)
    {
        using var presentation = Presentation.Load(new MemoryStream(deck, writable: false), new LoadOptions { Repair = repair, Diagnostics = new DiagnosticsOptions { Sink = sink } });
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Odp);
        Assert.IsGreaterThan(0, output.Length);
    }

    private static byte[] DeckWithPicture()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddPicture(
            new ImageReference(presentation.Images.Add(TestPng.Create(4, 2)).Id),
            new Rect2D(Length.FromCentimeters(2), Length.FromCentimeters(3), Length.FromCentimeters(8), Length.FromCentimeters(4)));
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Odp);
        return output.ToArray();
    }

    // Changes the CRC-32 that the central directory gives for the pictures.
    private static void ChangePictureChecksum(byte[] deck)
    {
        int changed = 0;
        for (int at = deck.AsSpan().IndexOf("PK\u0001\u0002"u8); at >= 0 && at + 46 < deck.Length;)
        {
            int length = BinaryPrimitives.ReadUInt16LittleEndian(deck.AsSpan(at + 28));
            if (Encoding.UTF8.GetString(deck, at + 46, length).StartsWith("Pictures/", StringComparison.Ordinal))
            {
                deck[at + 16] ^= 0xFF;
                changed++;
            }

            int next = deck.AsSpan(at + 46).IndexOf("PK\u0001\u0002"u8);
            at = next < 0 ? -1 : at + 46 + next;
        }

        Assert.IsGreaterThan(0, changed);
    }
}
