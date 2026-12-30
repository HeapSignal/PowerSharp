// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Formats.Isf;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formats.Ppt.Drawing;

/// <summary>
/// Makes ink of shapes that carry the strokes of PowerPoint 2002 and 2003 (FR-PPT-157, T22.28.03): <c>pInkData</c> holds an <c>IMsoInkData</c> ([MS-ODRAW] 2.2.52), whose data is in
/// the Ink Serialized Format. A shape whose strokes are not read stays the picture or the path that shows them.
/// </summary>
/// <remarks>
/// The points are in ink units of 1/1000 cm, the resolution that the format has when a stream states no other. The points are fitted into the frame of the shape like those of other ink
/// (spec 15 section 6.11), so another unit changes nothing but the pen, whose sizes are taken in the same unit.
/// </remarks>
internal sealed class InkMapper
{
    private const int GuidSize = 16;
    private const double EmuPerInkUnit = 360;

    // "Width of one" is the default of the format, without a unit: one pixel at 96 dots per inch, since one ink unit would not be seen.
    private const long DefaultPenWidth = 9525;

    // The transparencies of InkML and of this format come from the same program: 0 to 255.
    private const double FullTransparency = 255;

    // R2_MASKPEN of Windows: the pen darkens what is under it.
    private const uint MaskPen = 9;

    // CLSID_InkDisp.
    private static readonly Guid s_inkDisp = new("937C1A34-151D-4610-9CA6-A8CC9BDB5D83");

    private readonly Dictionary<OfficeArtShape, string> _problems = new(ReferenceEqualityComparer.Instance);
    private int _points = MediaLimits.MaxInkPoints;

    /// <summary>Gets whether a shape carries ink.</summary>
    /// <param name="properties">The properties of the shape.</param>
    /// <returns><see langword="true"/> when it has data of ink.</returns>
    internal static bool HasInk(OfficeArtProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        return properties.TryGetComplex(PropertyIds.InkData, out _);
    }

    /// <summary>Gets why the strokes of a shape were not read.</summary>
    /// <param name="source">The shape of the file.</param>
    /// <returns>The reason, or <see langword="null"/> when nothing went wrong.</returns>
    internal string? GetProblem(OfficeArtShape source)
    {
        return _problems.GetValueOrDefault(source);
    }

    /// <summary>Creates the ink of a shape, without its frame and formatting.</summary>
    /// <param name="source">The shape of the file.</param>
    /// <param name="contents">Its client data.</param>
    /// <returns>The ink, or <see langword="null"/> when the shape has none that was read. A placeholder, a shape with text and one with an external object stay what they are.</returns>
    internal InkShape? TryCreate(OfficeArtShape source, PptClientData contents)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(contents);
        if (contents.IsPlaceholder || contents.ExternalObjectId is not null || source.ClientTextbox is not null
            || !source.Properties.TryGetComplex(PropertyIds.InkData, out ReadOnlyMemory<byte> property))
        {
            return null;
        }

        InkShape? ink = Read(property.Span, out string? problem);
        if (problem is not null)
        {
            _problems[source] = problem;
        }

        return ink;
    }

    private InkShape? Read(ReadOnlySpan<byte> property, out string? problem)
    {
        const int HeaderSize = GuidSize + sizeof(uint);
        if (property.Length < HeaderSize || BinaryPrimitives.ReadUInt32LittleEndian(property[GuidSize..]) is var size && size > (uint)(property.Length - HeaderSize))
        {
            problem = "it is damaged";
            return null;
        }

        if (new Guid(property[..GuidSize]) != s_inkDisp)
        {
            problem = "it is of an unknown class";
            return null;
        }

        IsfResult result = IsfReader.Read(property.Slice(HeaderSize, (int)size), _points);
        problem = result.Status switch
        {
            IsfStatus.Ok => null,
            IsfStatus.Empty => "it has no strokes",
            IsfStatus.UnknownVersion => "it has an unknown version",
            IsfStatus.HuffmanTables => "it is compressed with tables that the format description does not give",
            IsfStatus.UnknownItem => "it has an item that the format description does not explain",
            IsfStatus.OverLimit => "it has too many strokes or points",
            _ => "it is damaged",
        };
        if (problem is not null)
        {
            return null;
        }

        var brushes = new Dictionary<IsfDrawingAttributes, InkPen>();
        var traces = new List<InkStroke>(result.Strokes.Count);
        foreach (IsfStroke stroke in result.Strokes)
        {
            if (!brushes.TryGetValue(stroke.Attributes, out InkPen? brush))
            {
                brush = ToBrush(stroke.Attributes);
                brushes.Add(stroke.Attributes, brush);
            }

            var points = new InkPoint[stroke.Points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                IsfPoint point = stroke.Points[i];
                double x = point.X * EmuPerInkUnit;
                double y = point.Y * EmuPerInkUnit;
                if (Math.Abs(x) > Length.MaxCoordinate.Emu || Math.Abs(y) > Length.MaxCoordinate.Emu)
                {
                    problem = "it is damaged";
                    return null;
                }

                points[i] = new InkPoint(new Length((long)Math.Round(x)), new Length((long)Math.Round(y)), point.Pressure, null);
            }

            traces.Add(new InkStroke(null, brush, points, null, null));
        }

        _points -= result.PointCount;
        return InkShape.CreateUnframed(traces);
    }

    private static InkPen ToBrush(IsfDrawingAttributes attributes)
    {
        Length width = attributes.Width is { } units and not 0 ? ToLength(units) : new Length(DefaultPenWidth);
        return new InkPen(
            null,
            ColorSpec.FromSrgb((byte)attributes.ColorRef, (byte)(attributes.ColorRef >> 8), (byte)(attributes.ColorRef >> 16)),
            width,
            attributes.Height is { } height and not 0 ? ToLength(height) : width,
            attributes.Tip == 0 ? InkTip.Ellipse : InkTip.Rectangle,
            new Ratio((int)Math.Round(Math.Min(attributes.Transparency, FullTransparency) / FullTransparency * Ratio.UnitsPerWhole)),
            IsHighlighter: attributes.RasterOperation == MaskPen,
            IgnorePressure: false,
            FitToCurve: false,
            AntiAliased: true,
            InkEffect.None,
            null);
    }

    private static Length ToLength(uint units)
    {
        return new Length((long)(units * EmuPerInkUnit));
    }
}
