// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Formats.Isf;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>The strokes that PowerPoint 2002 and 2003 keep with ink annotations: the Ink Serialized Format (spec 22 FR-PPT-157).</summary>
internal sealed class IsfTarget : IFuzzTarget
{
    private const int MaxPoints = 50_000;

    public string Name => "isf";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        // Two strokes of three points, 5 and 4 bits a coordinate.
        new byte[] { 0, 18, 10, 7, 3, 5, 0x0F, 0x9E, 4, 0x3C, 0x70, 10, 7, 3, 5, 0x0F, 0x9E, 4, 0x3C, 0x70 },

        // A pen, a second stroke descriptor with pressure and a button, its metrics, a rotation, and a stroke of second differences.
        new byte[]
        {
            0, 49, 1, 0, 3, 9, 69, 0x81, 1, 68, 5, 87, 9, 80, 4, 4, 6, 0, 4, 56, 6, 1, 57, 25, 6, 56, 4, 0, 0xFE, 0x0F, 1, 19, 0x94, 0x23, 13, 1,
            10, 13, 4, 0x24, 6, 2, 0x1F, 0x24, 7, 1, 0xF1, 4, 0x12, 0x34, 0xF0,
        },
    ];

    public IReadOnlyList<string> Dictionary { get; } = ["\u0002", "\u0004", "\u000A", "\u000F", "\u0010", "\u0018", "\u001D", "\u0020", "\u0080", "8", "D", "E", "d"];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        IsfResult result = IsfReader.Read(input, MaxPoints);
        var text = new StringBuilder();
        foreach (IsfStroke stroke in result.Strokes)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{stroke.Attributes}:{stroke.Points.Length}:{stroke.Points[^1]};");
        }

        return new FuzzRunResult(result.PointCount, result.Status == IsfStatus.Ok ? TextInput.Ok : result.Status.ToString(), text.ToString());
    }
}
