// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Emf;

/// <summary>Writes paths, solid fills and clips (spec 29 FR-SVG-117 to FR-SVG-119, FR-SVG-129, SR-SVG-041, SR-SVG-045).</summary>
/// <remarks>
/// [MS-EMFPLUS] gives a path object and the records that fill it or clip to it no fill mode, and players use the even-odd rule. A path whose nonzero fill
/// differs is therefore written as the outline of that fill (<see cref="EvenOddOutline"/>); all others keep their curves. GDI records have both rules.
/// </remarks>
internal static class EmfPathWriter
{
    /// <summary>The largest distance in points on the page between an outline that is made for a path and the exact one.</summary>
    public const float OutlineTolerance = 0.01f;

    /// <summary>The most points of one GDI record; a multiple of three ([MS-EMF] section 2.3.5.17 names 1360 points for wide lines).</summary>
    public const int MaxPoints = 1359;

    private const byte LineTo = 1;
    private const byte BezierTo = 3;
    private const byte CloseSubpath = 0x80;

    /// <summary>Gets the path whose even-odd fill a fill of a path is, in the current space.</summary>
    public static Path ToAlternate(EmfCanvas canvas, Path path, FillRule rule, CancellationToken ct)
    {
        return EvenOddOutline.Create(path, rule, Flattener.UserSpaceTolerance(canvas.State.ToPage, OutlineTolerance), ct);
    }

    /// <summary>Makes an EMF+ path object ([MS-EMFPLUS] section 2.2.1.6).</summary>
    /// <param name="path">The path.</param>
    /// <returns>The object, or <see langword="null"/> for a path without a line.</returns>
    public static byte[]? ToObject(Path path)
    {
        const int HeaderBytes = 12;
        int count = CountPoints(path);
        if (count == 0)
        {
            return null;
        }

        // The points, then a byte for each of them, up to a multiple of four.
        byte[] data = new byte[checked(HeaderBytes + (count * 9) + 3) & ~3];
        BinaryPrimitives.WriteUInt32LittleEndian(data, EmfPlusCommentWriter.Version);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), (uint)count);
        Span<byte> positions = data.AsSpan(HeaderBytes, count * 8);
        Span<byte> types = data.AsSpan(HeaderBytes + (count * 8), count);
        int written = 0;
        var figures = new FigureReader(path);
        while (figures.Read())
        {
            if (figures.IsFirst)
            {
                Put(positions, written++, figures.Start);
            }

            if (figures.IsCurve)
            {
                types[written] = BezierTo;
                Put(positions, written++, figures.Control1);
                types[written] = BezierTo;
                Put(positions, written++, figures.Control2);
            }

            types[written] = (byte)((figures.IsCurve ? BezierTo : LineTo) | (figures.Closes ? CloseSubpath : 0));
            Put(positions, written++, figures.End);
        }

        return data;

        static void Put(Span<byte> positions, int index, Vector2 point)
        {
            Span<byte> target = positions.Slice(index * 8, 8);
            BinaryPrimitives.WriteSingleLittleEndian(target, point.X);
            BinaryPrimitives.WriteSingleLittleEndian(target[4..], point.Y);
        }
    }

    /// <summary>Writes a GDI path bracket.</summary>
    /// <returns><see langword="false"/> for a path without a line, for which nothing is written.</returns>
    public static bool Bracket(EmfCanvas canvas, Path path)
    {
        var figures = new FigureReader(path);
        if (!figures.Read())
        {
            return false;
        }

        const int CountOffset = 16;
        EmfRecordWriter records = canvas.Records;
        EmfStateWriter state = canvas.State;
        EmfBuffer data = records.Data;
        records.Write(EmfRecordType.BeginPath);

        // The points of the open record and the position of their number; no record is open without points.
        int count = 0;
        int countAt = 0;
        bool isCurve = false;
        do
        {
            if (figures.IsFirst)
            {
                _ = records.Begin(EmfRecordType.MoveToEx);
                Put(data, state, figures.Start);
                records.End();
            }

            if (count != 0 && isCurve != figures.IsCurve)
            {
                EndRun();
            }

            if (count == 0)
            {
                isCurve = figures.IsCurve;
                _ = records.Begin(isCurve ? EmfRecordType.PolyBezierTo : EmfRecordType.PolyLineTo);
                countAt = data.Length + CountOffset;
                records.EmptyBounds();
                data.U32(0);
            }

            if (isCurve)
            {
                Put(data, state, figures.Control1);
                Put(data, state, figures.Control2);
                count += 2;
            }

            Put(data, state, figures.End);
            count++;
            if (figures.IsLast || count == MaxPoints)
            {
                EndRun();
            }

            if (figures.Closes)
            {
                records.Write(EmfRecordType.CloseFigure);
            }
        }
        while (figures.Read());

        records.Write(EmfRecordType.EndPath);
        return true;

        void EndRun()
        {
            data.Patch(countAt, (uint)count);
            records.End();
            count = 0;
        }

        static void Put(EmfBuffer data, EmfStateWriter state, Vector2 point)
        {
            Span<byte> target = data.Append(8);
            BinaryPrimitives.WriteInt32LittleEndian(target, state.ToUnits(point.X));
            BinaryPrimitives.WriteInt32LittleEndian(target[4..], state.ToUnits(point.Y));
        }
    }

    /// <summary>Fills a path with a color in the EMF+ records.</summary>
    /// <param name="canvas">The canvas.</param>
    /// <param name="path">A path object, for the even-odd rule.</param>
    /// <param name="color">The color.</param>
    public static void FillPlus(EmfCanvas canvas, ReadOnlySpan<byte> path, ColorF color)
    {
        const ushort IsColor = 0x8000;
        canvas.State.SetPixelOffset(half: false);
        ushort index = canvas.Use(EmfPlusObjectType.Path, path);
        canvas.Plus!.Write(EmfPlusRecordType.FillPath, (ushort)(IsColor | index), EmfColor.ToArgb(color));
    }

    /// <summary>Fills a path with a brush in the EMF+ records.</summary>
    public static void FillPlus(EmfCanvas canvas, ReadOnlySpan<byte> path, ReadOnlySpan<byte> brush)
    {
        canvas.State.SetPixelOffset(EmfTextureBrushWriter.IsTexture(brush));
        ushort brushIndex = canvas.Use(EmfPlusObjectType.Brush, brush);
        ushort index = canvas.Use(EmfPlusObjectType.Path, path);
        canvas.Plus!.Write(EmfPlusRecordType.FillPath, index, brushIndex);
    }

    /// <summary>Fills a path with an opaque color in the GDI records.</summary>
    public static void FillGdi(EmfCanvas canvas, Path path, FillRule rule, ColorF color)
    {
        canvas.State.SetFillMode(rule == FillRule.NonZero);
        if (!Bracket(canvas, path))
        {
            return;
        }

        canvas.State.SelectBrush(EmfColor.ToColorRef(color));
        _ = canvas.Records.Begin(EmfRecordType.FillPath);
        canvas.Records.EmptyBounds();
        canvas.Records.End();
    }

    /// <summary>Cuts the clip of the EMF+ records to a path.</summary>
    public static void ClipPlus(EmfCanvas canvas, Path path, FillRule rule, CancellationToken ct)
    {
        const ushort Intersect = 1 << 8;
        ushort index = canvas.Use(EmfPlusObjectType.Path, ToObject(ToAlternate(canvas, path, rule, ct)) ?? s_nothing);
        canvas.Plus!.Write(EmfPlusRecordType.SetClipPath, (ushort)(Intersect | index));
    }

    /// <summary>Cuts the clip of the GDI records to a path.</summary>
    public static void ClipGdi(EmfCanvas canvas, Path path, FillRule rule)
    {
        const uint And = 1;
        canvas.State.SetFillMode(rule == FillRule.NonZero);
        if (!Bracket(canvas, path))
        {
            _ = Bracket(canvas, Path.Empty.Equals(path) ? s_point : Collapsed(path));
        }

        canvas.Records.Write(EmfRecordType.SelectClipPath, And);
    }

    private static readonly Path s_point = new PathBuilder().MoveTo(Vector2.Zero).LineTo(Vector2.Zero).LineTo(Vector2.Zero).Close().ToPath();
    private static readonly byte[] s_nothing = ToObject(s_point)!;

    private static Path Collapsed(Path path)
    {
        RectangleF box = path.Bounds;
        var at = new Vector2(box.X, box.Y);
        return new PathBuilder().MoveTo(at).LineTo(at).LineTo(at).Close().ToPath();
    }

    // The points of the figures: one for each that has a segment, one for each line and three for each curve.
    private static int CountPoints(Path path)
    {
        int count = 0;
        bool isOpen = false;
        foreach (PathVerb verb in path.Verbs)
        {
            if (verb is PathVerb.MoveTo or PathVerb.Close)
            {
                isOpen = false;
                continue;
            }

            count = checked(count + (isOpen ? 0 : 1) + (verb == PathVerb.LineTo ? 1 : 3));
            isOpen = true;
        }

        return count;
    }

    // The control point of the cubic curve that a quadratic one is: two thirds of the way from the end to its control point.
    private static Vector2 Raise(Vector2 end, Vector2 control)
    {
        return new Vector2((float)((end.X + (2.0 * control.X)) / 3.0), (float)((end.Y + (2.0 * control.Y)) / 3.0));
    }

    // Reads the segments of a path, with quadratic curves raised to cubic ones. A figure is what has a segment: a move alone makes none, and what follows the
    // end of a closed figure starts where that one did.
    private ref struct FigureReader
    {
        private readonly ReadOnlySpan<PathVerb> _verbs;
        private readonly ReadOnlySpan<Vector2> _points;
        private int _verb;
        private int _point;
        private Vector2 _figure;
        private bool _isOpen;

        public FigureReader(Path path)
        {
            _verbs = path.Verbs;
            _points = path.Points;
        }

        public bool IsCurve { get; private set; }

        /// <summary>Gets whether the segment begins a figure, at <see cref="Start"/>.</summary>
        public bool IsFirst { get; private set; }

        public readonly bool IsLast => _verb == _verbs.Length || _verbs[_verb] is PathVerb.Close or PathVerb.MoveTo;

        /// <summary>Gets whether the segment is the last one of a figure that is closed.</summary>
        public readonly bool Closes => _verb < _verbs.Length && _verbs[_verb] == PathVerb.Close;

        public Vector2 Start { get; private set; }

        public Vector2 Control1 { get; private set; }

        public Vector2 Control2 { get; private set; }

        public Vector2 End { get; private set; }

        public bool Read()
        {
            while (_verb < _verbs.Length)
            {
                PathVerb verb = _verbs[_verb++];
                switch (verb)
                {
                    case PathVerb.MoveTo:
                        _figure = End = _points[_point++];
                        _isOpen = false;
                        continue;
                    case PathVerb.Close:
                        End = _figure;
                        _isOpen = false;
                        continue;
                    default:
                        break;
                }

                Start = End;
                IsFirst = !_isOpen;
                IsCurve = verb != PathVerb.LineTo;
                _isOpen = true;
                switch (verb)
                {
                    case PathVerb.LineTo:
                        End = _points[_point++];
                        break;
                    case PathVerb.QuadTo:
                        Vector2 control = _points[_point];
                        End = _points[_point + 1];
                        Control1 = Raise(Start, control);
                        Control2 = Raise(End, control);
                        _point += 2;
                        break;
                    default:
                        Control1 = _points[_point];
                        Control2 = _points[_point + 1];
                        End = _points[_point + 2];
                        _point += 3;
                        break;
                }

                return true;
            }

            return false;
        }
    }
}
