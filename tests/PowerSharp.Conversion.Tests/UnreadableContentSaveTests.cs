// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Conversion.Tests.Compression;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Ppt;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Transitions;

namespace PowerSharp.Conversion.Tests;

/// <summary>
/// What a picture, font, medium or object that cannot be read does to a save: another format gets the deck without it, with a loss of data in the report, and PPTX keeps the part
/// as it is (FR-PKG-061, FR-PKG-522, FR-PPT-367, FR-ODP-416).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class UnreadableContentSaveTests
{
    private static readonly (string Name, string Folder, Func<byte[]> Create)[] s_contents =
    [
        ("pictures", "ppt/media/", static () => PartLimitTests.Pack(PartLimitTests.WithEveryUse(PartLimitTests.Bitmap(40, 30)))),
        ("video", "ppt/media/", static () => WithMedium(static (shapes, poster) => shapes.AddVideo("\0\0\0\u0018ftypmp42\0\0\0\0"u8.ToArray(), PartLimitTests.Box(2), "video/mp4", poster))),
        ("sound", "ppt/media/", static () => WithMedium(static (shapes, poster) => shapes.AddAudio(Wave(), PartLimitTests.Box(2), "audio/wav", poster))),
        ("transition", "ppt/media/", WithTransitionSound),
        ("object", "ppt/embeddings/", static () => WithMedium(static (shapes, _) => shapes.AddOleObject(new OleEmbeddingRequest(Document(), "file.docx"), PartLimitTests.Box(5)))),
        ("chart", "ppt/embeddings/", static () => WithMedium(static (shapes, _) => shapes.AddChart(Charts.ChartVariant.ClusteredColumn, PartLimitTests.Box(5)))),
        ("font", "ppt/fonts/", WithFont),
    ];

    private static readonly string[] s_damages = ["ratio", "data", "header"];
    private static readonly DocumentFormat[] s_formats = [DocumentFormat.Odp, DocumentFormat.Fodp, DocumentFormat.Ppt, DocumentFormat.Pptx];

    public static IEnumerable<object[]> Cases =>
        from content in s_contents
        from damage in s_damages
        from format in s_formats
        select new object[] { content.Name, damage, format };

    public required TestContext TestContext { get; init; }

    [TestMethod]
    [Requirement("FR-PKG-522")]
    [DynamicData(nameof(Cases))]
    public void Save_LeavesTheContentOut(string name, string damage, DocumentFormat format)
    {
        (_, string folder, Func<byte[]> create) = s_contents.Single(content => content.Name == name);
        byte[] whole = create();
        int shapes;
        using (Presentation intact = Load(whole, RepairPolicy.Repair))
        using (var expected = Presentation.Load(Save(intact, format).File))
        {
            shapes = expected.Slides[0].Shapes.Shapes.Count;
        }

        byte[] file = Break(whole, folder, damage);
        using Presentation deck = Load(file, RepairPolicy.Repair);

        (byte[] saved, ConversionReport? report, List<Diagnostic> found) = Save(deck, format);

        using var again = Presentation.Load(saved);
        Assert.HasCount(1, again.Slides);
        TestContext.WriteLine(string.Join('\n', found) + "\n" + report?.ToJson());
        if (name != "object" || damage != "header")
        {
            Assert.IsGreaterThanOrEqualTo(shapes, again.Slides[0].Shapes.Shapes.Count, "Every frame stays.");
        }

        // A chart has its values without the workbook; a sound of a transition and a part without an entry are missing, and reported, since the load.
        if (format != DocumentFormat.Pptx && !(name == "chart" || (name == "transition" && damage != "data") || (name == "object" && damage == "header")))
        {
            Assert.IsTrue(report!.Losses.Any(static loss => loss is { Kind: ConversionLossKind.Dropped, Severity: LossSeverity.DataLoss } && loss.Action.Contains("cannot be read", StringComparison.Ordinal)), report.ToJson());
        }
    }

    /// <summary>A part that a save to PPTX does not unpack goes on as it is, whatever the limit says.</summary>
    [TestMethod]
    [Requirement("FR-PKG-061")]
    [DataRow("pictures")]
    [DataRow("video")]
    [DataRow("object")]
    [DataRow("chart")]
    [DataRow("font")]
    public void SaveToPptx_KeepsAPartOverTheRatio(string name)
    {
        (_, string folder, Func<byte[]> create) = s_contents.Single(content => content.Name == name);
        byte[] file = Break(create(), folder, "ratio");
        using Presentation deck = Load(file, RepairPolicy.Repair);

        (byte[] saved, _, _) = Save(deck, DocumentFormat.Pptx);

        (string Name, uint Checksum, long Length, long Compressed)[] before = Entries(file, folder);
        CollectionAssert.IsSubsetOf(before, Entries(saved, folder));

        static (string Name, uint Checksum, long Length, long Compressed)[] Entries(byte[] package, string folder)
        {
            using var archive = new ZipArchive(new MemoryStream(package));
            return [.. archive.Entries.Where(entry => entry.FullName.StartsWith(folder, StringComparison.Ordinal)).Select(static entry => (entry.FullName, entry.Crc32, entry.Length, entry.CompressedLength))];
        }
    }

    /// <summary>Who loads with <see cref="RepairPolicy.Strict"/> relies on nothing being lost: damage ends the save before the first byte; a limit is no damage.</summary>
    [TestMethod]
    [Requirement("FR-DOM-304")]
    [DataRow("pictures", DocumentFormat.Odp)]
    [DataRow("pictures", DocumentFormat.Ppt)]
    [DataRow("video", DocumentFormat.Odp)]
    [DataRow("video", DocumentFormat.Ppt)]
    [DataRow("object", DocumentFormat.Odp)]
    [DataRow("object", DocumentFormat.Ppt)]
    public void Save_OfAStrictLoad_FailsForDamageOnly(string name, DocumentFormat format)
    {
        (_, string folder, Func<byte[]> create) = s_contents.Single(content => content.Name == name);
        byte[] whole = create();
        using (Presentation limited = Load(Break([.. whole], folder, "ratio"), RepairPolicy.Strict))
        {
            Assert.IsNotEmpty(Save(limited, format).File);
        }

        using Presentation damaged = Load(Break(whole, folder, "data"), RepairPolicy.Strict);
        using var output = new MemoryStream();
        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => damaged.Save(output, format));
        Assert.AreEqual(0, output.Length);
    }

    internal static Presentation Load(byte[] file, RepairPolicy repair)
    {
        return Presentation.Load(file, new LoadOptions { Limits = ResourceLimits.Untrusted, Repair = repair });
    }

    internal static (byte[] File, ConversionReport? Report, List<Diagnostic> Found) Save(Presentation deck, DocumentFormat format)
    {
        var collector = new ConversionReportCollector();
        var sink = new CollectingDiagnosticsSink();
        using var output = new MemoryStream();
        deck.Save(output, format, new SaveOptions
        {
            Odp = new OdpSaveOptions { ReportCollector = collector, EmbedFonts = true },
            Ppt = new PptSaveOptions { ReportCollector = collector, EmbedFonts = true },
            Layout = RenderingLayoutServices.Default,
            Diagnostics = DiagnosticsOptions.Default with { Sink = sink },
        });
        return (output.ToArray(), collector.Report, [.. sink.Diagnostics]);
    }

    // Over the ratio, with data that cannot be unpacked, or without the header that the directory points to.
    private static byte[] Break(byte[] file, string folder, string damage)
    {
        string[] names;
        using (var archive = new ZipArchive(new MemoryStream(file)))
        {
            names = [.. archive.Entries.Select(static entry => entry.FullName).Where(name => name.StartsWith(folder, StringComparison.Ordinal))];
        }

        Assert.IsNotEmpty(names);
        if (damage == "ratio")
        {
            using var changed = new MemoryStream();
            changed.Write(file);
            using (var archive = new ZipArchive(changed, ZipArchiveMode.Update, leaveOpen: true))
            {
                foreach (string name in names)
                {
                    archive.GetEntry(name)!.Delete();
                    using Stream content = archive.CreateEntry(name, CompressionLevel.SmallestSize).Open();
                    content.Write(new byte[2 << 20]);
                }
            }

            return changed.ToArray();
        }

        foreach (string name in names)
        {
            // The local header begins 30 bytes before the name; its signature is what a reader checks.
            int at = file.AsSpan().IndexOf(Encoding.UTF8.GetBytes(name)) - 30;
            Assert.IsGreaterThanOrEqualTo(0, at);
            Assert.AreEqual((byte)'P', file[at]);
            if (damage == "header")
            {
                file[at] = 0;
                continue;
            }

            // A Deflate block of the type that is not in use.
            int data = at + 30 + BitConverter.ToUInt16(file, at + 26) + BitConverter.ToUInt16(file, at + 28);
            file[data] = 0xFF;
        }

        return file;
    }

    private static byte[] WithMedium(Func<ShapeList, ImageReference, Shape> add)
    {
        Presentation deck = PartLimitTests.Deck();
        _ = add(deck.Slides[0].Shapes.Shapes, deck.Images.Add(PartLimitTests.Bitmap(8, 8)).Reference);
        return PartLimitTests.Pack(deck);
    }

    private static byte[] WithTransitionSound()
    {
        Presentation deck = PartLimitTests.Deck();
        SlideTransition transition = deck.Slides[0].GetOrCreateTransition();
        transition.Set(TransitionKind.Fade);
        transition.Sound = new StartTransitionSound(deck.Media.Add(Wave(), "audio/wav").Data, "click");
        return PartLimitTests.Pack(deck);
    }

    private static byte[] WithFont()
    {
        Presentation deck = PartLimitTests.Deck();
        VectorShape box = deck.Slides[0].Shapes.Shapes.AddTextBox(PartLimitTests.Box(1), "ab");
        foreach (Run run in box.TextBody!.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<Run>())
        {
            run.Properties.Latin = new TextFont("Broken Font");
        }

        _ = deck.Fonts.AddEmbeddedFont(CompressionDecks.Font("Broken Font"), FontEmbeddingScope.AllCharacters);
        using (deck)
        using (var output = new MemoryStream())
        {
            deck.Save(output, DocumentFormat.Pptx, new SaveOptions { Layout = RenderingLayoutServices.Default });
            return output.ToArray();
        }
    }

    private static byte[] Wave()
    {
        byte[] file = new byte[44 + 800];
        "RIFF"u8.CopyTo(file);
        BitConverter.TryWriteBytes(file.AsSpan(4), file.Length - 8);
        "WAVEfmt "u8.CopyTo(file.AsSpan(8));
        file[16] = 16;
        file[20] = 1;
        file[22] = 1;
        BitConverter.TryWriteBytes(file.AsSpan(24), 8000);
        BitConverter.TryWriteBytes(file.AsSpan(28), 8000);
        file[32] = 1;
        file[34] = 8;
        "data"u8.CopyTo(file.AsSpan(36));
        BitConverter.TryWriteBytes(file.AsSpan(40), 800);
        return file;
    }

    // A package with one part is enough for an object that nothing opens.
    private static byte[] Document()
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (Stream types = archive.CreateEntry("[Content_Types].xml").Open())
            {
                types.Write("""<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>"""u8);
            }

            using Stream main = archive.CreateEntry("word/document.xml").Open();
            main.Write("<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"/>"u8);
        }

        return output.ToArray();
    }
}
