// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Agent.Builder;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>ODP packages with a damaged picture under both repair policies (FR-DOM-304, FR-PKG-061).</summary>
[TestClass]
public sealed class DamagedOdpTests
{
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
