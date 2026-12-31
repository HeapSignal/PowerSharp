// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Media;
using PowerSharp.Primitives;

namespace PowerSharp.Formats.Isf;

/// <summary>
/// Reads strokes of the Ink Serialized Format 1.0 (Ink Serialized Format Specification, Microsoft Open Specification Promise), which PowerPoint 2002 and 2003 keep with ink annotations
/// (spec 22 FR-PPT-157).
/// </summary>
/// <remarks>
/// <para>
/// It reads a stream completely or not at all: the caller has the picture that the file keeps beside the ink, which is better than half of the strokes. Damaged data never throws, and
/// memory is asked for only after the bytes for it were found.
/// </para>
/// <para>
/// <b>What the description leaves open.</b> It names Huffman coding with eight default tables that are "hard coded in the compression module" and prints neither the tables nor the form of the
/// code words. <see cref="IsfHuffmanTables"/> has what strokes of Windows show; ink that uses another table or group gives <see cref="IsfStatus.HuffmanTables"/>. The same strokes show that packed
/// numbers start with the highest bit. Read from the description without an example: with the bit for second differences of packed numbers, the first value and the first difference stand in front
/// as multi-byte encoded signed numbers; a translation keeps the scale 1, though the table says 0.
/// </para>
/// </remarks>
internal static class IsfReader
{
    // Appendix A of the description.
    private const uint TagInkSpaceRectangle = 0;
    private const uint TagGuidTable = 1;
    private const uint TagDrawingAttributesTable = 2;
    private const uint TagDrawingAttributesBlock = 3;
    private const uint TagStrokeDescriptorTable = 4;
    private const uint TagStrokeDescriptorBlock = 5;
    private const uint TagButtons = 6;
    private const uint TagNoX = 7;
    private const uint TagNoY = 8;
    private const uint TagDrawingAttributesIndex = 9;
    private const uint TagStroke = 10;
    private const uint TagStrokePropertyList = 11;
    private const uint TagStrokeDescriptorIndex = 13;
    private const uint TagCompressionHeader = 14;
    private const uint TagTransformTable = 15;
    private const uint TagTransform = 16;
    private const uint TagTransformIsotropicScale = 17;
    private const uint TagTransformAnisotropicScale = 18;
    private const uint TagTransformRotate = 19;
    private const uint TagTransformTranslate = 20;
    private const uint TagTransformScaleAndTranslate = 21;
    private const uint TagTransformIndex = 23;
    private const uint TagMetricTable = 24;
    private const uint TagMetricBlock = 25;
    private const uint TagMetricIndex = 26;
    private const uint TagPersistentFormat = 28;
    private const uint TagHimetricSize = 29;
    private const uint TagStrokeIds = 30;

    // Not in the description. Windows writes it behind the transform of its strokes: a size, the tag of the transform and its scale again, in eight bytes.
    private const uint TagPreciseTransform = 31;

    // Properties with a known GUID: 50 and the index of the GUID.
    private const uint KnownGuid = 50;
    private const uint NormalPressure = KnownGuid + 6;
    private const uint LastPacketProperty = KnownGuid + 16;
    private const uint PenStyle = KnownGuid + 17;
    private const uint Color = KnownGuid + 18;
    private const uint PenWidth = KnownGuid + 19;
    private const uint PenHeight = KnownGuid + 20;
    private const uint PenTip = KnownGuid + 21;
    private const uint DrawingFlags = KnownGuid + 22;
    private const uint CursorId = KnownGuid + 23;
    private const uint WordAlternates = KnownGuid + 24;
    private const uint CharacterAlternates = KnownGuid + 25;
    private const uint GuideStructure = KnownGuid + 27;
    private const uint TimeStamp = KnownGuid + 28;
    private const uint Transparency = KnownGuid + 30;
    private const uint CurveFittingError = KnownGuid + 31;
    private const uint RecognitionLattice = KnownGuid + 32;
    private const uint RasterOperation = KnownGuid + 37;
    private const uint FirstCustomGuid = 100;

    private const int GuidSize = 16;
    private const byte DeltaBit = 0x20;
    private const double DefaultMinimumPressure = 0;
    private const double DefaultMaximumPressure = 1023;

    /// <summary>Reads the strokes of a stream.</summary>
    /// <param name="data">The stream.</param>
    /// <param name="maxPoints">The most points of all strokes together.</param>
    /// <returns>The strokes, or the reason why they were not read.</returns>
    internal static IsfResult Read(ReadOnlySpan<byte> data, int maxPoints = MediaLimits.MaxInkPoints)
    {
        var state = new State(maxPoints);
        IsfStatus status = state.Read(new IsfBuffer(data));
        return status == IsfStatus.Ok
            ? new IsfResult(state.Strokes.Count == 0 ? IsfStatus.Empty : status, state.Strokes, state.PointCount)
            : new IsfResult(status, [], 0);
    }

    // The arrays that follow the coordinates of a stroke: the place of the pressure among them, how many there are, and the buttons.
    private readonly struct Descriptor(int arrays, int pressureIndex, uint buttons, bool lacksCoordinates)
    {
        public int Arrays { get; } = arrays;

        public int PressureIndex { get; } = pressureIndex;

        public uint Buttons { get; } = buttons;

        public bool LacksCoordinates { get; } = lacksCoordinates;
    }

    // A point (x, y) goes to (M11 x + M21 y + Dx, M12 x + M22 y + Dy).
    private readonly struct Transform(double m11, double m12, double m21, double m22, double dx, double dy)
    {
        public double M11 { get; } = m11;

        public double M12 { get; } = m12;

        public double M21 { get; } = m21;

        public double M22 { get; } = m22;

        public double Dx { get; } = dx;

        public double Dy { get; } = dy;

        internal static Transform Identity => new(1, 0, 0, 1, 0, 0);
    }

    private readonly struct PressureRange(double minimum, double maximum)
    {
        public double Minimum { get; } = minimum;

        public double Maximum { get; } = maximum;
    }

    private sealed class State(int maxPoints)
    {
        private readonly List<IsfDrawingAttributes> _attributes = [];
        private readonly List<Descriptor> _descriptors = [];
        private readonly List<Transform> _transforms = [];
        private readonly List<PressureRange> _metrics = [];
        private uint _attributesIndex;
        private uint _descriptorIndex;
        private uint _transformIndex;
        private uint _metricIndex;

        internal List<IsfStroke> Strokes { get; } = [];

        internal int PointCount { get; private set; }

        internal IsfStatus Read(IsfBuffer stream)
        {
            if (!stream.TryReadNumber(out ulong version))
            {
                return IsfStatus.Damaged;
            }

            if (version != 0)
            {
                return IsfStatus.UnknownVersion;
            }

            if (!stream.TryTakeSized(out IsfBuffer body))
            {
                return IsfStatus.Damaged;
            }

            while (!body.IsEmpty)
            {
                if (!body.TryReadUInt32(out uint tag))
                {
                    return IsfStatus.Damaged;
                }

                IsfStatus status = ReadItem(ref body, tag);
                if (status != IsfStatus.Ok)
                {
                    return status;
                }
            }

            return IsfStatus.Ok;
        }

        private IsfStatus ReadItem(ref IsfBuffer body, uint tag)
        {
            switch (tag)
            {
                case TagInkSpaceRectangle:
                    // Where the ink is shown; the frame of the shape says that here.
                    return Check(body.TryReadSigned(out _) && body.TryReadSigned(out _) && body.TryReadSigned(out _) && body.TryReadSigned(out _));
                case TagGuidTable:
                    return Check(body.TryTakeSized(out IsfBuffer guids) && guids.Length % GuidSize == 0);
                case TagCompressionHeader or TagPersistentFormat or TagHimetricSize or TagStrokeIds or TagPreciseTransform:
                    // The tables of Huffman coding, and items that are named only. Each has the size that every item has unless the description says otherwise.
                    return Check(body.TryTakeSized(out _));
                case TagDrawingAttributesTable or TagStrokeDescriptorTable or TagMetricTable:
                    return body.TryTakeSized(out IsfBuffer table) ? ReadTable(table, tag) : IsfStatus.Damaged;
                case TagDrawingAttributesBlock or TagStrokeDescriptorBlock or TagMetricBlock:
                    return body.TryTakeSized(out IsfBuffer block) ? ReadBlock(block, tag) : IsfStatus.Damaged;
                case TagTransformTable:
                    return body.TryTakeSized(out IsfBuffer transforms) ? ReadTransforms(transforms) : IsfStatus.Damaged;
                case >= TagTransform and <= TagTransformScaleAndTranslate:
                    return ReadTransform(ref body, tag);
                case TagDrawingAttributesIndex:
                    return Check(body.TryReadUInt32(out _attributesIndex));
                case TagStrokeDescriptorIndex:
                    return Check(body.TryReadUInt32(out _descriptorIndex));
                case TagTransformIndex:
                    return Check(body.TryReadUInt32(out _transformIndex));
                case TagMetricIndex:
                    return Check(body.TryReadUInt32(out _metricIndex));
                case TagStroke:
                    return body.TryTakeSized(out IsfBuffer stroke) ? ReadStroke(stroke) : IsfStatus.Damaged;
                case TimeStamp:
                    return Check(body.TryTake(sizeof(ulong), out _));
                case WordAlternates or CharacterAlternates or GuideStructure or RecognitionLattice or >= FirstCustomGuid:
                    return Check(body.TryTakeCompressed(out _));
                default:
                    return IsfStatus.UnknownItem;
            }
        }

        // The blocks of a table have no tag.
        private IsfStatus ReadTable(IsfBuffer table, uint tag)
        {
            while (!table.IsEmpty)
            {
                IsfStatus status = table.TryTakeSized(out IsfBuffer block) ? ReadBlock(block, tag) : IsfStatus.Damaged;
                if (status != IsfStatus.Ok)
                {
                    return status;
                }
            }

            return IsfStatus.Ok;
        }

        private IsfStatus ReadBlock(IsfBuffer block, uint tag)
        {
            return tag switch
            {
                TagDrawingAttributesTable or TagDrawingAttributesBlock => ReadDrawingAttributes(block),
                TagStrokeDescriptorTable or TagStrokeDescriptorBlock => ReadDescriptor(block),
                _ => ReadMetrics(block),
            };
        }

        private IsfStatus ReadDrawingAttributes(IsfBuffer block)
        {
            IsfDrawingAttributes attributes = IsfDrawingAttributes.Default;
            while (!block.IsEmpty)
            {
                if (!block.TryReadUInt32(out uint tag))
                {
                    return IsfStatus.Damaged;
                }

                if (tag >= FirstCustomGuid)
                {
                    if (!block.TryTakeCompressed(out _))
                    {
                        return IsfStatus.Damaged;
                    }

                    continue;
                }

                if (tag is not (PenStyle or Color or PenWidth or PenHeight or PenTip or DrawingFlags or CursorId or Transparency or CurveFittingError or RasterOperation))
                {
                    return IsfStatus.UnknownItem;
                }

                if (!block.TryReadUInt32(out uint value))
                {
                    return IsfStatus.Damaged;
                }

                switch (tag)
                {
                    case Color:
                        attributes = attributes with { ColorRef = value };
                        break;
                    case PenWidth:
                        attributes = attributes with { Width = value };
                        break;
                    case PenHeight:
                        attributes = attributes with { Height = value };
                        break;
                    case PenTip:
                        attributes = attributes with { Tip = value };
                        break;
                    case Transparency:
                        attributes = attributes with { Transparency = value };
                        break;
                    case RasterOperation:
                        // The description does not say whether it is a number of four bytes. No tag of this block is 0, so three zeros can only be the rest of one.
                        _ = block.TryTakeZeros(3);
                        attributes = attributes with { RasterOperation = value };
                        break;
                    default:
                        // The bits of the flags and the other numbers are not described.
                        break;
                }
            }

            _attributes.Add(attributes);
            return IsfStatus.Ok;
        }

        private IsfStatus ReadDescriptor(IsfBuffer block)
        {
            int arrays = 0;
            int pressure = -1;
            uint buttons = 0;
            bool lacksCoordinates = false;
            while (!block.IsEmpty)
            {
                if (!block.TryReadUInt32(out uint tag))
                {
                    return IsfStatus.Damaged;
                }

                if (tag == TagStrokePropertyList)
                {
                    // Tags of properties that stand behind the points of a stroke, where nothing is read.
                    break;
                }

                switch (tag)
                {
                    case TagNoX or TagNoY:
                        lacksCoordinates = true;
                        break;
                    case TagButtons:
                        if (!block.TryReadUInt32(out buttons) || buttons > (uint)block.Length)
                        {
                            return IsfStatus.Damaged;
                        }

                        for (uint i = 0; i < buttons; i++)
                        {
                            if (!block.TryReadUInt32(out _))
                            {
                                return IsfStatus.Damaged;
                            }
                        }

                        break;
                    case (>= KnownGuid and <= LastPacketProperty) or >= FirstCustomGuid:
                        pressure = tag == NormalPressure ? arrays : pressure;
                        arrays++;
                        break;
                    default:
                        return IsfStatus.UnknownItem;
                }
            }

            _descriptors.Add(new Descriptor(arrays, pressure, buttons, lacksCoordinates));
            return IsfStatus.Ok;
        }

        private IsfStatus ReadMetrics(IsfBuffer block)
        {
            var range = new PressureRange(DefaultMinimumPressure, DefaultMaximumPressure);
            while (!block.IsEmpty)
            {
                if (!block.TryReadUInt32(out uint tag) || !block.TryTakeSized(out IsfBuffer entry))
                {
                    return IsfStatus.Damaged;
                }

                // An entry may end behind any of its fields; the others have their defaults.
                if (tag == NormalPressure && !entry.IsEmpty)
                {
                    long maximum = (long)range.Maximum;
                    if (!entry.TryReadSigned(out long minimum) || (!entry.IsEmpty && !entry.TryReadSigned(out maximum)))
                    {
                        return IsfStatus.Damaged;
                    }

                    range = new PressureRange(minimum, maximum);
                }
            }

            _metrics.Add(range);
            return IsfStatus.Ok;
        }

        private IsfStatus ReadTransforms(IsfBuffer table)
        {
            while (!table.IsEmpty)
            {
                IsfStatus status = table.TryReadUInt32(out uint tag) ? ReadTransform(ref table, tag) : IsfStatus.Damaged;
                if (status != IsfStatus.Ok)
                {
                    return status;
                }
            }

            return IsfStatus.Ok;
        }

        private IsfStatus ReadTransform(ref IsfBuffer body, uint tag)
        {
            double m11 = 1, m12 = 0, m21 = 0, m22 = 1, dx = 0, dy = 0;
            bool isRead;
            switch (tag)
            {
                case TagTransform:
                    isRead = body.TryReadSingle(out m11) && body.TryReadSingle(out m12) && body.TryReadSingle(out m21) && body.TryReadSingle(out m22)
                        && body.TryReadSingle(out dx) && body.TryReadSingle(out dy);
                    break;
                case TagTransformIsotropicScale:
                    isRead = body.TryReadSingle(out m11);
                    m22 = m11;
                    break;
                case TagTransformAnisotropicScale:
                    isRead = body.TryReadSingle(out m11) && body.TryReadSingle(out m22);
                    break;
                case TagTransformRotate:
                    isRead = body.TryReadUInt32(out uint hundredths);
                    (m12, m11) = Angle.FromDegrees(hundredths % 36_000 / 100.0).SinCos();
                    (m21, m22) = (-m12, m11);
                    break;
                case TagTransformTranslate:
                    isRead = body.TryReadSingle(out dx) && body.TryReadSingle(out dy);
                    break;
                case TagTransformScaleAndTranslate:
                    isRead = body.TryReadSingle(out m11) && body.TryReadSingle(out m22) && body.TryReadSingle(out dx) && body.TryReadSingle(out dy);
                    break;
                default:
                    return IsfStatus.UnknownItem;
            }

            _transforms.Add(new Transform(m11, m12, m21, m22, dx, dy));
            return Check(isRead);
        }

        private IsfStatus ReadStroke(IsfBuffer stroke)
        {
            if (!TryGet(_attributes, _attributesIndex, IsfDrawingAttributes.Default, out IsfDrawingAttributes attributes)
                || !TryGet(_descriptors, _descriptorIndex, new Descriptor(0, -1, 0, false), out Descriptor descriptor)
                || !TryGet(_transforms, _transformIndex, Transform.Identity, out Transform transform)
                || !TryGet(_metrics, _metricIndex, new PressureRange(DefaultMinimumPressure, DefaultMaximumPressure), out PressureRange range)
                || !stroke.TryReadNumber(out ulong count))
            {
                return IsfStatus.Damaged;
            }

            if (count == 0)
            {
                return IsfStatus.Ok;
            }

            if (descriptor.LacksCoordinates)
            {
                return IsfStatus.UnknownItem;
            }

            // A coordinate has at least one bit, so a count that the bytes can not have asks for no memory.
            if (count > (ulong)stroke.Length * 8)
            {
                return IsfStatus.Damaged;
            }

            if (Strokes.Count >= MediaLimits.MaxInkTraces || count > MediaLimits.MaxInkPointsPerTrace || count > (ulong)(maxPoints - PointCount))
            {
                return IsfStatus.OverLimit;
            }

            long[] x = new long[(int)count];
            long[] y = new long[x.Length];
            IsfStatus status = ReadArray(ref stroke, x);
            status = status == IsfStatus.Ok ? ReadArray(ref stroke, y) : status;

            long[]? pressure = null;
            long[]? other = null;
            for (int i = 0; i < descriptor.Arrays && status == IsfStatus.Ok; i++)
            {
                long[] target = i == descriptor.PressureIndex ? pressure = new long[x.Length] : other ??= new long[x.Length];
                status = ReadArray(ref stroke, target);
            }

            // The states of the buttons and the properties of the stroke, which end with it, have no place in the model.
            if (status != IsfStatus.Ok || !stroke.TryTake(((count * descriptor.Buttons) + 7) / 8, out _))
            {
                return status == IsfStatus.Ok ? IsfStatus.Damaged : status;
            }

            var points = new IsfPoint[x.Length];
            for (int i = 0; i < points.Length; i++)
            {
                double left = (transform.M11 * x[i]) + (transform.M21 * y[i]) + transform.Dx;
                double top = (transform.M12 * x[i]) + (transform.M22 * y[i]) + transform.Dy;
                points[i] = new IsfPoint(left, top, pressure is null ? null : Normalize(pressure[i], range));
            }

            Strokes.Add(new IsfStroke(points, attributes));
            PointCount += points.Length;
            return IsfStatus.Ok;
        }

        // Compression Algorithms for Packet Data.
        private static IsfStatus ReadArray(ref IsfBuffer stroke, Span<long> values)
        {
            if (!stroke.TryReadByte(out byte algorithm))
            {
                return IsfStatus.Damaged;
            }

            switch (algorithm >> 6)
            {
                case 0:
                    break;
                case 1:
                    return IsfStatus.Damaged;
                case 2:
                    // The other bits are the number of the table. The strokes of Windows have 2 to 7.
                    IsfStatus status = stroke.Decode(IsfHuffmanTables.GetGroups(algorithm & 0x3F), values);
                    return status == IsfStatus.Ok ? AddDifferences(values, isFirstDifferencePlain: false) : status;
                default:
                    return IsfStatus.HuffmanTables;
            }

            // 32 bits, which do not fit, are stored as 0.
            int bits = algorithm & 0x1F;
            bits = bits == 0 ? 32 : bits;
            if ((algorithm & DeltaBit) == 0)
            {
                return Check(stroke.TryUnpack(bits, values));
            }

            int plain = Math.Min(2, values.Length);
            for (int i = 0; i < plain; i++)
            {
                if (!stroke.TryReadSigned(out values[i]))
                {
                    return IsfStatus.Damaged;
                }
            }

            if (!stroke.TryUnpack(bits, values[plain..]))
            {
                return IsfStatus.Damaged;
            }

            return AddDifferences(values, isFirstDifferencePlain: true);
        }

        // The first value, then the differences of the differences. The number behind the first value is the first difference where the description says so; with Huffman coding the point in front of
        // the first one is 0, so it is the first difference less the first value. A coordinate has 32 bits.
        private static IsfStatus AddDifferences(Span<long> values, bool isFirstDifferencePlain)
        {
            long difference = isFirstDifferencePlain || values.IsEmpty ? 0 : values[0];
            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0)
                {
                    difference += values[i];
                    values[i] = values[i - 1] + difference;
                }

                if (values[i] is < int.MinValue or > int.MaxValue || difference is < -uint.MaxValue or > uint.MaxValue)
                {
                    return IsfStatus.Damaged;
                }
            }

            return IsfStatus.Ok;
        }

        // Without an item of the stream the default counts, whose index is 0.
        private static bool TryGet<T>(List<T> table, uint index, T fallback, out T value)
        {
            bool isDefault = table.Count == 0 && index == 0;
            bool isKnown = index < (uint)table.Count;
            value = isKnown ? table[(int)index] : fallback;
            return isKnown || isDefault;
        }

        private static float Normalize(long value, PressureRange range)
        {
            double size = range.Maximum - range.Minimum;
            return size > 0 ? (float)Math.Clamp((value - range.Minimum) / size, 0, 1) : 0.5f;
        }

        private static IsfStatus Check(bool isRead)
        {
            return isRead ? IsfStatus.Ok : IsfStatus.Damaged;
        }
    }
}
