// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Views;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Testing.Foreign;

namespace PowerSharp.Tests.Formats.Pptx.Foreign;

/// <summary>Files with one damaged part: the rest of the deck is read, the damage is reported, and the deck can be described and saved.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-010")]
[Requirement("FR-PKG-061")]
[Requirement("FR-PPTX-240")]
public sealed class DamagedDeckTests
{
    private const string Slide2Part = ForeignDeck.Slide2;

    // A block type that Deflate does not have.
    private static readonly byte[] s_noDeflate = [0xFF, 0xFF, 0xFF, 0xFF];

    [TestMethod]
    [DataRow(ForeignDeck.Slide1)]
    [DataRow(ForeignDeck.Picture)]
    [DataRow("ppt/presentation.xml")]
    [DataRow("ppt/theme/theme1.xml")]
    public void Save_APartWithAWrongChecksum_KeepsTheDeck(string item)
    {
        byte[] deck = new ForeignDeck().Build((name, entry) =>
        {
            if (name == item)
            {
                entry.Crc32 = 0x0BADC0DE;
            }
        });

        byte[] saved = LoadAndSave(deck, 3, out RecordingDiagnosticsSink sink);

        Assert.IsTrue(item == ForeignDeck.Picture || sink.Diagnostics.Any(static diagnostic => diagnostic.Code.Value == "PS0606"), string.Join('\n', sink.Diagnostics));
        AssertWhole(saved, 3);
    }

    [TestMethod]
    public void Save_APictureThatCannotBeDecompressed_KeepsTheRest()
    {
        byte[] saved = LoadAndSave(Damage(ForeignDeck.Picture), 3, out _);

        AssertWhole(saved, 3);
    }

    [TestMethod]
    public void Load_ASlideThatCannotBeDecompressed_IsLeftOutAndTheOthersAreRead()
    {
        byte[] saved = LoadAndSave(Damage(Slide2Part), 2, out RecordingDiagnosticsSink sink);

        Assert.IsTrue(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.Value == "PS0610"), string.Join('\n', sink.Diagnostics));
        Assert.IsTrue(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.Value == "PS2103"), string.Join('\n', sink.Diagnostics));
        AssertWhole(saved, 2);
    }

    [TestMethod]
    public void Load_ASlideOfZeroBytes_IsLeftOutAndTheOthersAreRead()
    {
        byte[] deck = new ForeignDeck().EditBytes(Slide2Part, static bytes => new byte[bytes.Length]).Build();

        byte[] saved = LoadAndSave(deck, 2, out RecordingDiagnosticsSink sink);

        Assert.IsTrue(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.Value == "PS2103"), string.Join('\n', sink.Diagnostics));
        AssertWhole(saved, 2);
    }

    private static byte[] Damage(string item)
    {
        return new ForeignDeck().Build((name, entry) =>
        {
            if (name == item)
            {
                entry.CompressedData = s_noDeflate;
            }
        });
    }

    private static byte[] LoadAndSave(byte[] deck, int slides, out RecordingDiagnosticsSink sink)
    {
        sink = new RecordingDiagnosticsSink();
        using var presentation = Presentation.Load(new MemoryStream(deck, writable: false), new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        Assert.HasCount(slides, presentation.Slides);
        Assert.IsGreaterThan(100, presentation.Describe(new DescribeOptions { Detail = DetailLevel.Full }).ToJson().Length);
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    // The saved file has no damage left.
    private static void AssertWhole(byte[] saved, int slides)
    {
        var sink = new RecordingDiagnosticsSink();
        using var again = Presentation.Load(new MemoryStream(saved, writable: false), new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        Assert.HasCount(slides, again.Slides);
        Assert.IsFalse(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.Value is "PS0606" or "PS0607" or "PS0610" or "PS2103"), string.Join('\n', sink.Diagnostics));
        SchemaAssert.Valid(saved, SchemaAssert.RequireSchemas(), "the saved deck");
    }
}
