// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Isf;
using PowerSharp.Testing;
using E = PowerSharp.Tests.Formats.Isf.IsfEncoder;

namespace PowerSharp.Tests.Formats.Isf;

/// <summary>
/// The reader of the Ink Serialized Format (FR-PPT-157): the example streams of its description with numbers filled in, each way to pack points, and damaged streams. The description prints no
/// stream as bytes, and no file of PowerPoint 2003 was at hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class IsfReaderTests
{
    private static readonly int[] s_x = [100, 103, 107, 112, 116, 119, 119, 116];
    private static readonly int[] s_y = [-50, -40, -31, -20, -8, 5, 17, 30];

    /// <summary>"SIMPLE EXAMPLE": two strokes with x and y only.</summary>
    [TestMethod]
    [Requirement("FR-PPT-157")]
    public void SimpleExample_HasTwoStrokesWithTheDefaults()
    {
        // Version, size, then for each stroke its tag, its size, the count and the arrays: 5 bits for 1, -2, 15 and 4 bits for 3, -4, 7.
        byte[] stream = [0, 18, 10, 7, 3, 5, 0b00001_111, 0b10_01111_0, 4, 0b0011_1100, 0b0111_0000, 10, 7, 3, 5, 0b00001_111, 0b10_01111_0, 4, 0b0011_1100, 0b0111_0000];

        IsfResult result = IsfReader.Read(stream);

        Assert.AreEqual(IsfStatus.Ok, result.Status);
        Assert.HasCount(2, result.Strokes);
        Assert.AreEqual(6, result.PointCount);
        CollectionAssert.AreEqual(new IsfPoint[] { new(1, 3, null), new(-2, -4, null), new(15, 7, null) }, result.Strokes[0].Points);
        Assert.AreEqual(new IsfDrawingAttributes(), result.Strokes[1].Attributes);
    }

    /// <summary>"COMPLEX EXAMPLE": the first of three strokes has pressure, whose range is in the metrics.</summary>
    [TestMethod]
    [Requirement("FR-PPT-157")]
    public void ComplexExample_HasPressureInOneStroke()
    {
        byte[] plain = E.Points(2, E.Pack(8, 1, 2), E.Pack(8, 3, 4));
        byte[] stream = E.Stream(
            E.Item(E.DescriptorTable, E.Sized(), E.Sized([E.NormalPressure])),
            E.Item(E.MetricBlock, E.Item(E.NormalPressure, E.Signed(10), E.Signed(90), [2])),
            E.Numbers(E.DescriptorIndex, 1),
            E.Points(3, E.Pack(8, 1, 2, 3), E.Pack(8, 3, 4, 5), E.Pack(8, 10, 50, 90)),
            E.Numbers(E.DescriptorIndex, 0),
            plain,
            plain);

        IsfResult result = IsfReader.Read(stream);

        Assert.AreEqual(IsfStatus.Ok, result.Status);
        Assert.HasCount(3, result.Strokes);
        CollectionAssert.AreEqual(new float?[] { 0, 0.5f, 1 }, result.Strokes[0].Points.Select(static point => point.Pressure).ToArray());
        Assert.IsTrue(result.Strokes.Skip(1).All(static stroke => stroke.Points.All(static point => point.Pressure is null)));
    }

    /// <summary>"MICROSOFT WORD EXAMPLE": the ink space, a table with one block that has a blue pen of width 3, and the list of alternates.</summary>
    [TestMethod]
    [Requirement("FR-PPT-157")]
    public void WordExample_HasItsPen()
    {
        byte[][] items =
        [
            [E.InkSpaceRectangle, .. E.Signed(0), .. E.Signed(0), .. E.Signed(87_000), .. E.Signed(65_536)],
            E.Item(E.AttributesTable, E.Sized(E.Numbers(E.PenWidth, 3), E.Numbers(E.Color, 0xFF0000))),
            [E.WordAlternates, 4, 0, 1, 2, 3, 4],
            E.Points(2, E.Pack(20, 80_000, -3), E.Pack(20, 60_000, 4)),
            E.Points(2, E.Pack(20, 80_000, -3), E.Pack(20, 60_000, 4)),
        ];

        IsfResult result = IsfReader.Read(E.Stream(items));

        Assert.AreEqual(IsfStatus.Ok, result.Status);
        Assert.HasCount(2, result.Strokes);
        Assert.AreEqual(new IsfDrawingAttributes { Width = 3, ColorRef = 0xFF0000 }, result.Strokes[0].Attributes);
        Assert.AreEqual(new IsfPoint(-3, 4, null), result.Strokes[0].Points[1]);

        // The numbers of INKMETRICS are not listed anywhere, so its end can not be found.
        Assert.AreEqual(IsfStatus.UnknownItem, IsfReader.Read(E.Stream([.. items[..3], [E.InkMetrics, 1, 1], items[3]])).Status);
    }

    [TestMethod]
    [Requirement("FR-PPT-157")]
    [DataRow(8, false)]
    [DataRow(9, false)]
    [DataRow(17, false)]
    [DataRow(31, false)]
    [DataRow(32, false)]
    [DataRow(3, true)]
    [DataRow(5, true)]
    [DataRow(12, true)]
    [DataRow(32, true)]
    public void PackedPoints_AreThePointsOfTheEncoder(int bits, bool isDelta)
    {
        byte[] Pack(int[] values)
        {
            return isDelta ? E.PackDelta(bits, values) : E.Pack(bits, values);
        }

        for (int count = 1; count <= s_x.Length; count++)
        {
            IsfResult result = IsfReader.Read(E.Stream(E.Points(count, Pack(s_x[..count]), Pack(s_y[..count]))));

            Assert.AreEqual(IsfStatus.Ok, result.Status);
            CollectionAssert.AreEqual(s_x[..count].Zip(s_y, static (x, y) => new IsfPoint(x, y, null)).ToArray(), result.Strokes.Single().Points);
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-157")]
    public void Extremes_OfACoordinate_AreRead()
    {
        int[] values = [int.MinValue, int.MaxValue, int.MinValue, 0];

        IsfResult raw = IsfReader.Read(E.Stream(E.Points(4, E.Pack(32, values), E.Pack(32, values))));

        CollectionAssert.AreEqual(values.Select(static value => (double)value).ToArray(), raw.Strokes.Single().Points.Select(static point => point.X).ToArray());

        // One step above the highest coordinate.
        byte[] beyond = [32 | 1, .. E.Signed(int.MaxValue), .. E.Signed(1)];
        Assert.AreEqual(IsfStatus.Damaged, IsfReader.Read(E.Stream(E.Points(2, beyond, E.Pack(1, 0, 0)))).Status);
    }

    /// <summary>The tables of Huffman coding are not in the description, so such ink is not guessed.</summary>
    [TestMethod]
    [Requirement("FR-PPT-157")]
    [DataRow((byte)0x80)]
    [DataRow((byte)0x87)]
    [DataRow((byte)0xF0)]
    public void HuffmanPoints_AreNotRead(byte algorithm)
    {
        IsfResult result = IsfReader.Read(E.Stream(E.Points(2, E.Pack(8, 1, 2), E.Pack(8, 1, 2)), E.Points(2, [algorithm, 0, 0], [algorithm, 0, 0])));

        Assert.AreEqual(IsfStatus.HuffmanTables, result.Status);
        Assert.IsEmpty(result.Strokes);
    }

    [TestMethod]
    [Requirement("FR-PPT-157")]
    public void Transforms_MoveThePoints()
    {
        byte[] stroke = E.Points(1, E.Pack(8, 10), E.Pack(8, 20));
        (byte[] Transform, double X, double Y)[] cases =
        [
            (E.Singles(16, 2, 3, 4, 5, 6, 7), (2 * 10) + (4 * 20) + 6, (3 * 10) + (5 * 20) + 7),
            (E.Singles(17, 2), 20, 40),
            (E.Singles(18, 2, 3), 20, 60),
            (E.Numbers(19, 9000), -20, 10),
            (E.Singles(20, 1, 2), 11, 22),
            (E.Singles(21, 2, 3, 4, 5), 24, 65),
        ];
        byte[] table = E.Item(E.TransformTable, [.. cases.Select(static item => item.Transform)]);
        byte[] stream = E.Stream([table, .. cases.SelectMany((_, i) => new[] { E.Numbers(E.TransformIndex, (ulong)i), stroke })]);

        IsfResult result = IsfReader.Read(stream);

        CollectionAssert.AreEqual(cases.Select(static item => new IsfPoint(item.X, item.Y, null)).ToArray(), result.Strokes.Select(static item => item.Points[0]).ToArray());
        foreach ((byte[] transform, double x, double y) in cases)
        {
            Assert.AreEqual(new IsfPoint(x, y, null), IsfReader.Read(E.Stream(transform, stroke)).Strokes.Single().Points[0]);
        }

        Assert.AreEqual(IsfStatus.Damaged, IsfReader.Read(E.Stream(E.Singles(17, float.NaN), stroke)).Status);
        Assert.AreEqual(IsfStatus.UnknownItem, IsfReader.Read(E.Stream(E.Singles(22, 1, 1), stroke)).Status);
    }

    [TestMethod]
    [Requirement("FR-PPT-157")]
    public void DrawingAttributes_CountFromTheirIndexOn()
    {
        byte[] stroke = E.Points(1, E.Pack(8, 10), E.Pack(8, 20));
        byte[] first = E.Sized(E.Numbers(E.PenWidth, 200), E.Numbers(E.PenHeight, 100), E.Numbers(E.PenTip, 1), E.Numbers(E.Transparency, 128));

        // The raster operation as four bytes and as one, and a property of the program between them.
        byte[] second = E.Sized([E.RasterOperation, 9, 0, 0, 0], [E.Custom, 2, 0, 7, 7], E.Numbers(E.Color, 0x00FFFF));
        byte[] third = E.Sized([E.RasterOperation, 9], E.Numbers(E.PenWidth, 5));
        byte[] stream = E.Stream(
            E.Item(E.GuidTable, new byte[16]), E.Item(E.AttributesTable, first, second, third), stroke, E.Numbers(E.AttributesIndex, 1), stroke, stroke, E.Numbers(E.AttributesIndex, 2), stroke);

        IsfDrawingAttributes[] attributes = [.. IsfReader.Read(stream).Strokes.Select(static item => item.Attributes)];

        IsfDrawingAttributes marker = new() { RasterOperation = 9, ColorRef = 0x00FFFF };
        CollectionAssert.AreEqual(
            new[] { new() { Width = 200, Height = 100, Tip = 1, Transparency = 128 }, marker, marker, new IsfDrawingAttributes { RasterOperation = 9, Width = 5 } },
            attributes);
        Assert.AreEqual(IsfStatus.Damaged, IsfReader.Read(E.Stream(E.Numbers(E.AttributesIndex, 1), stroke)).Status);
    }

    /// <summary>What stands behind the coordinates: other packet properties, the bits of the buttons and the properties of the stroke.</summary>
    [TestMethod]
    [Requirement("FR-PPT-157")]
    public void OtherPacketData_IsStepped()
    {
        byte[] descriptor = E.Item(E.DescriptorBlock, [E.XTilt, E.NormalPressure, E.Custom, E.Buttons, 2, E.Custom + 1, E.Custom + 2, E.StrokePropertyList, E.Custom + 3]);
        byte[] metrics = E.Item(E.MetricTable, E.Sized(), E.Sized(E.Item(E.NormalPressure, E.Signed(-100), E.Signed(100))));
        byte[] arrays = [.. E.Pack(8, 1, 2, 3, 4, 5), .. E.Pack(8, 1, 2, 3, 4, 5), .. E.Pack(3, 1, 2, 3, 1, 2), .. E.Pack(8, 0, 0, 0, 0, 0), .. E.PackDelta(4, 5, 6, 7, 8, 9), 0xFF, 0xC0, 2, 0, 9, 9];
        byte[] stream = E.Stream(descriptor, metrics, E.Points(5, arrays), E.Numbers(E.MetricIndex, 1), E.Points(5, arrays));

        IsfResult result = IsfReader.Read(stream);

        Assert.AreEqual(IsfStatus.Ok, result.Status);
        Assert.AreEqual(0f, result.Strokes[0].Points[4].Pressure);
        Assert.AreEqual(0.5f, result.Strokes[1].Points[4].Pressure);
        Assert.AreEqual(IsfStatus.UnknownItem, IsfReader.Read(E.Stream(E.Item(E.DescriptorBlock, [E.NoX]), E.Points(1, E.Pack(8, 1)))).Status);
    }

    [TestMethod]
    [Requirement("FR-PPT-157")]
    public void OtherStreams_HaveAReason()
    {
        Assert.AreEqual(IsfStatus.Damaged, IsfReader.Read([]).Status);
        Assert.AreEqual(IsfStatus.UnknownVersion, IsfReader.Read([1, 0]).Status);
        Assert.AreEqual(IsfStatus.Empty, IsfReader.Read([0, 0]).Status);
        Assert.AreEqual(IsfStatus.Empty, IsfReader.Read(E.Stream(E.Points(0))).Status);
        Assert.AreEqual(IsfStatus.Damaged, IsfReader.Read([0, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x7F]).Status);
        Assert.AreEqual(IsfStatus.OverLimit, IsfReader.Read(E.Stream(E.Points(3, E.Pack(8, 1, 2, 3), E.Pack(8, 1, 2, 3))), maxPoints: 2).Status);

        // A stroke that says it has 2^40 points asks for no memory.
        Assert.AreEqual(IsfStatus.Damaged, IsfReader.Read(E.Stream(E.Item(E.Stroke, E.Number(1UL << 40), [1, 0, 1, 0]))).Status);
    }

    /// <summary>Every shorter stream, and every stream with one other byte, gives a result.</summary>
    [TestMethod]
    [Requirement("FR-PPT-157")]
    public void DamagedStreams_NeverThrow()
    {
        byte[] stream = E.Stream(
            E.Item(E.GuidTable, new byte[16]),
            E.Item(E.AttributesTable, E.Sized(E.Numbers(E.PenWidth, 300)), E.Sized([E.RasterOperation, 9, 0, 0, 0])),
            E.Item(E.DescriptorBlock, [E.NormalPressure, E.Buttons, 1, E.Custom]),
            E.Item(E.TransformTable, E.Singles(17, 2), E.Numbers(19, 4500)),
            E.Item(E.MetricBlock, E.Item(E.NormalPressure, E.Signed(0), E.Signed(255))),
            E.Points(8, E.PackDelta(6, s_x), E.Pack(9, s_y), E.Pack(9, s_x), [0x55]));
        Assert.AreEqual(IsfStatus.Ok, IsfReader.Read(stream).Status);

        for (int length = 0; length < stream.Length; length++)
        {
            Assert.AreEqual(IsfStatus.Damaged, IsfReader.Read(stream.AsSpan(0, length)).Status);
        }

        for (int i = 0; i < stream.Length; i++)
        {
            for (int value = 0; value < 256; value++)
            {
                byte[] damaged = [.. stream];
                damaged[i] = (byte)value;
                IsfResult result = IsfReader.Read(damaged);
                Assert.AreEqual(result.Strokes.Sum(static stroke => stroke.Points.Length), result.PointCount);
                Assert.IsTrue(result.Status == IsfStatus.Ok || result.Strokes.Count == 0);
            }
        }
    }
}
