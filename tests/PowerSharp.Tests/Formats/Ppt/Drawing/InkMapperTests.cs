// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Pictures;
using PowerSharp.Tests.Formats.Ppt.Writer;
using E = PowerSharp.Tests.Formats.Isf.IsfEncoder;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Drawing;

/// <summary>
/// Ink annotations of PowerPoint 2003 whose strokes are read (FR-PPT-157, T22.28.03). The records follow [MS-ODRAW] 2.2.52 and 2.3.26 and the strokes the description of the Ink Serialized
/// Format; no file of PowerPoint 2003 was at hand. Ink that is not read is in <see cref="InkShapeTests"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class InkMapperTests
{
    private const ushort Picture = 0x0104;
    private const ushort InkData = 0x0700;

    [TestMethod]
    [Requirement("FR-PPT-157")]
    public void InkWithAPreview_IsInk()
    {
        DrawingFixture fixture = LoadPicture(Ink(Strokes()));

        var ink = (InkShape)fixture.Shapes.Single();

        Assert.HasCount(2, ink.Traces);
        InkPen pen = ink.Traces[0].Brush;
        Assert.AreEqual(ColorSpec.FromSrgb(0xFF, 0x80, 0x10), pen.Color);
        Assert.AreEqual((new Length(36_000), new Length(18_000), InkTip.Rectangle), (pen.Width, pen.Height, pen.Tip));
        Assert.AreEqual(20, Math.Round(pen.Transparency.Units / (double)Ratio.UnitsPerWhole * 100));
        Assert.IsTrue(pen.IsHighlighter);
        CollectionAssert.AreEqual(
            new InkPoint[] { new(default, default, 0, null), new(new Length(360_000), new Length(180_000), 1, null) },
            ink.Traces[0].Points.ToArray());

        Assert.AreEqual((InkTip.Ellipse, false, ColorSpec.FromSrgb(0, 0, 0)), (ink.Traces[1].Brush.Tip, ink.Traces[1].Brush.IsHighlighter, ink.Traces[1].Brush.Color));
        Assert.IsNull(ink.Traces[1].Points[0].Pressure);

        // The frame is the anchor of the shape: 100 by 50 points at (10, 20).
        Assert.AreEqual(new Size2D(Length.FromPoints(100), Length.FromPoints(50)), ink.DeclaredTransform!.Extent);
        Assert.IsEmpty(fixture.Report.Losses);

        using var view = JsonDocument.Parse(fixture.Presentation.Describe(new DescribeOptions(DetailLevel.Content)).Deck.ToString());
        JsonElement described = view.RootElement.GetProperty("slides")[0].GetProperty("shapes")[0].GetProperty("ink");
        Assert.AreEqual(2, described.GetProperty("traces").GetInt32());
        Assert.IsTrue(described.GetProperty("highlighter").GetBoolean());
    }

    /// <summary>Ink that nobody edited goes back with its bytes and its preview, also when it was moved.</summary>
    [TestMethod]
    [Requirement("FR-PPT-157")]
    [DataRow(false)]
    [DataRow(true)]
    public void UneditedInk_IsWrittenAsItWas(bool isMoved)
    {
        byte[] data = Ink(Strokes());
        DrawingFixture fixture = LoadPicture(data);
        var ink = (InkShape)fixture.Shapes.Single();
        if (isMoved)
        {
            ink.Transform = ink.DeclaredTransform! with { Offset = new Point2D(Length.FromPoints(200), Length.FromPoints(100)) };
        }

        Assert.IsNull(Form(fixture.Presentation, ink));

        var written = WrittenPpt.Write(fixture.Presentation);

        var again = (InkShape)written.Presentation.Slides[0].Shapes.Shapes.Single();
        Assert.IsTrue(again.Traces.SequenceEqual(ink.Traces));
        Assert.AreEqual(ink.DeclaredTransform!.Offset, again.DeclaredTransform!.Offset);
        CollectionAssert.AreEqual(data, Properties(again)[InkData]);
        Assert.IsNotNull(((PictureShape)again.BinaryForm!).Fill!.Blip.Image);
    }

    [TestMethod]
    [Requirement("FR-PPT-157")]
    [DataRow(false)]
    [DataRow(true)]
    public void InkWithAPathOnly_IsInk_AndKeepsThePath(bool isMoved)
    {
        byte[] data = Ink(Strokes());
        byte[] points = F.Array16(3, 8, F.Numbers(0, 0, 100, 50, 200, 0));
        var fixture = F.Load(F.Shape(0, (0x0142, 200), (0x0143, 50), (0x0145, points), (InkData, data)));
        var ink = (InkShape)fixture.Shapes.Single();
        if (isMoved)
        {
            ink.Transform = ink.DeclaredTransform! with { Offset = new Point2D(Length.FromPoints(200), Length.FromPoints(100)) };
        }

        var again = (InkShape)WrittenPpt.Write(fixture.Presentation).Presentation.Slides[0].Shapes.Shapes.Single();

        Assert.IsInstanceOfType<PowerSharp.Shapes.Geometry.CustomGeometry>(((VectorShape)again.BinaryForm!).Geometry);
        CollectionAssert.AreEqual(data, Properties(again)[InkData]);
    }

    /// <summary>The bytes of the file say nothing about edited strokes, so they do not go with them.</summary>
    [TestMethod]
    [Requirement("FR-PPT-157")]
    public void EditedInk_IsAPictureWithoutTheOldInk()
    {
        DrawingFixture fixture = LoadPicture(Ink(Strokes()));
        var ink = (InkShape)fixture.Shapes.Single();
        ink.RemoveTrace(ink.Traces[1]);
        Assert.AreEqual("PS2261", Form(fixture.Presentation, ink)!.Losses.Single().Code);

        var written = WrittenPpt.Write(fixture.Presentation);

        var picture = (PictureShape)written.Presentation.Slides[0].Shapes.Shapes.Single();
        Assert.IsFalse(Properties(picture).ContainsKey(InkData));
    }

    [TestMethod]
    [Requirement("FR-PPT-157")]
    public void SavedAsPptx_TheStrokesAreInkMl()
    {
        DrawingFixture fixture = LoadPicture(Ink(Strokes()));
        InkStroke[] before = [.. ((InkShape)fixture.Shapes.Single()).Traces];
        using var file = new MemoryStream();
        fixture.Presentation.Save(file, DocumentFormat.Pptx);
        file.Position = 0;

        using var again = Presentation.Load(file);

        var ink = (InkShape)again.Slides[0].Shapes.Shapes.Single();
        Assert.HasCount(before.Length, ink.Traces);
        for (int i = 0; i < before.Length; i++)
        {
            CollectionAssert.AreEqual(before[i].Points.Select(static point => (point.X, point.Y)).ToArray(), ink.Traces[i].Points.Select(static point => (point.X, point.Y)).ToArray());
            Assert.AreEqual(before[i].Brush.Color, ink.Traces[i].Brush.Color);
        }
    }

    /// <summary>A stroke that Windows 11 saved with its default compression, in the shape of PowerPoint 2003: ink with its 200 points and the pen of the stroke, 53 ink units wide.</summary>
    [TestMethod]
    [Requirement("FR-PPT-157")]
    public void CompressedStrokeOfWindows_IsInk()
    {
        using Stream stream = typeof(InkMapperTests).Assembly.GetManifestResourceStream("isf-samples.json")!;
        using var samples = JsonDocument.Parse(stream);
        JsonElement sample = samples.RootElement.EnumerateArray().Single(static item => item.GetProperty("name").GetString() == "walk-pressure-150");
        DrawingFixture fixture = LoadPicture(Ink(sample.GetProperty("packed").GetBytesFromBase64()));

        var ink = (InkShape)fixture.Shapes.Single();

        InkStroke trace = ink.Traces.Single();
        CollectionAssert.AreEqual(
            sample.GetProperty("points").EnumerateArray().Select(static point => (new Length(point[0].GetInt64() * 360), new Length(point[1].GetInt64() * 360), point[2].GetInt32())).ToArray(),
            trace.Points.Select(static point => (point.X, point.Y, (int)Math.Round(point.Pressure!.Value * 1023))).ToArray());
        Assert.AreEqual((new Length(53 * 360), new Length(53 * 360), InkTip.Ellipse), (trace.Brush.Width, trace.Brush.Height, trace.Brush.Tip));
        Assert.IsEmpty(fixture.Report.Losses);
    }

    /// <summary>What can not be read stays what it looks like, keeps its data and is reported with the reason.</summary>
    [TestMethod]
    [Requirement("FR-PPT-157")]
    [DataRow("huffman", "table that is not known")]
    [DataRow("class", "class")]
    [DataRow("short", "damaged")]
    [DataRow("empty", "no strokes")]
    [DataRow("far", "damaged")]
    public void OtherInk_StaysAPicture(string kind, string reason)
    {
        byte[] data = kind switch
        {
            "huffman" => Ink(E.Stream(E.Points(2, [0x80, 0], [0x80, 0]))),
            "class" => [1, .. Ink(Strokes())[1..]],
            "short" => Ink(Strokes())[..^1],
            "empty" => Ink(E.Stream()),
            _ => Ink(E.Stream(E.Singles(17, 1e30f), E.Points(1, E.Pack(8, 1), E.Pack(8, 1)))),
        };
        DrawingFixture fixture = LoadPicture(data);

        CollectionAssert.AreEqual(data, Properties((PictureShape)fixture.Shapes.Single())[InkData]);
        ConversionLoss loss = fixture.Report.Losses.Single();
        Assert.AreEqual("ink.strokes", loss.Feature);
        Assert.Contains(reason, loss.Action);
    }

    // What stands for the ink in a PPT file, or null when it has records of its own.
    private static FrameForm? Form(Presentation presentation, InkShape ink)
    {
        return new FrameForms(presentation, null, default, CancellationToken.None).Get(ink);
    }

    private static DrawingFixture LoadPicture(byte[] ink)
    {
        byte[] png = BlipRecords.PatternPng(0x8040201008040201);
        return BlipStoreReaderTests.Load([BlipRecords.Entry(6, BlipRecords.Bitmap(0xF01E, 0x6E0, png))], null, F.Shape(75, (Picture, 1), (InkData, ink)));
    }

    // A marker with pressure and a pen with the defaults, 1 cm by 0.5 cm.
    private static byte[] Strokes()
    {
        return E.Stream(
            E.Item(E.AttributesTable, E.Sized([.. E.Numbers(E.Color, 0x1080FF), .. E.Numbers(E.PenWidth, 100), .. E.Numbers(E.PenHeight, 50), E.PenTip, 1, E.Transparency, 51, E.RasterOperation, 9]), E.Sized()),
            E.Item(E.DescriptorTable, E.Sized([E.NormalPressure]), E.Sized()),
            E.Points(2, E.Pack(12, 0, 1000), E.Pack(12, 0, 500), E.Pack(12, 0, 1023)),
            E.Numbers(E.AttributesIndex, 1),
            E.Numbers(E.DescriptorIndex, 1),
            E.Points(3, E.PackDelta(8, 0, 100, 250), E.PackDelta(8, 500, 400, 350)));
    }

    // CLSID_InkDisp, cbBlob and the serialized ink.
    private static byte[] Ink(byte[] strokes)
    {
        return [.. new Guid("937C1A34-151D-4610-9CA6-A8CC9BDB5D83").ToByteArray(), .. PptRecords.U32((uint)strokes.Length), .. strokes];
    }

    // The complex properties that the shape keeps.
    private static Dictionary<ushort, byte[]> Properties(Shape shape)
    {
        Dictionary<ushort, byte[]> values = [];
        if (shape.Preserved.SingleOrDefault(static payload => payload.LocalName == PowerSharp.Formats.Ppt.Drawing.PreservedRecords.UnmappedPropertiesName) is not { } kept)
        {
            return values;
        }

        WrittenRecord table = WrittenRecord.Parse(kept.Data.ToArray()).Single();
        int data = table.Instance * 6;
        for (int i = 0; i < table.Instance; i++)
        {
            ushort id = BinaryPrimitives.ReadUInt16LittleEndian(table.Body.AsSpan(i * 6));
            if ((id & 0x8000) != 0)
            {
                int length = BinaryPrimitives.ReadInt32LittleEndian(table.Body.AsSpan((i * 6) + 2));
                values.Add((ushort)(id & 0x3FFF), table.Body[data..(data + length)]);
                data += length;
            }
        }

        return values;
    }
}
