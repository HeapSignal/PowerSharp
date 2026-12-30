// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Imaging.Metafiles.Wmf;

/// <summary>What a record is in a drawing through a mask.</summary>
internal enum XorMaskRole
{
    /// <summary>A shape of the first drawing with XOR; it draws nothing.</summary>
    First,

    /// <summary>The shape in black or in a pattern of black and white; it is kept and draws nothing.</summary>
    Mask,

    /// <summary>A shape of the second drawing with XOR; it is drawn within the mask.</summary>
    Second,

    /// <summary>The last shape of the second drawing, after which the mask is dropped.</summary>
    Last,
}

/// <summary>
/// Finds the drawing through a mask in a Windows metafile (FR-IMG-408, spec 14 section 6.7.7). PowerPoint writes gradients and half clear colors so: shapes are drawn with XOR, then the outline
/// in black (or, with R2_MASKPEN, in a pattern of black and white cells), then the same shapes with XOR again. The first and the second drawing cancel each other everywhere but in the black
/// cells, so the result is the shapes within them. Drawn one by one the records would need a blend mode that no format has.
/// </summary>
/// <remarks>Between the records only those that set colors, modes or objects may stand, and the shapes have no outline.</remarks>
internal sealed class XorMaskDetector
{
    private const int XorPen = 7;
    private const int MaskPen = 9;
    private const int Nop = 11;
    private const int MostRecords = 1 << 20;

    private readonly Dictionary<long, XorMaskRole> _roles = [];
    private readonly Dictionary<int, byte[]> _objects = [];
    private readonly SortedSet<int> _free = [];
    private readonly List<(long Offset, byte[] Shape, byte[] Brush)> _first = [];
    private readonly List<long> _second = [];
    private readonly Stack<(int Operation, byte[] Brush, byte[] Pen)> _saved = [];
    private long _mask = -1;
    private int _operation = DeviceContext.CopyPen;
    private byte[] _brush = [];
    private byte[] _pen = [];

    private XorMaskDetector()
    {
    }

    /// <summary>Finds the drawings of a metafile, or returns <see langword="null"/>.</summary>
    internal static XorMaskDetector? Find(ReadOnlySpan<byte> data, int start)
    {
        var detector = new XorMaskDetector();
        var reader = new WmfReader(data, start);
        for (int count = 0; count < MostRecords && reader.Read(out _); count++)
        {
            detector.Add(reader.Function, reader.Parameters, reader.Offset);
        }

        return detector._roles.Count == 0 ? null : detector;
    }

    /// <summary>Gets the role of the record at an offset.</summary>
    internal bool TryGetRole(long offset, out XorMaskRole role)
    {
        return _roles.TryGetValue(offset, out role);
    }

    private void Add(ushort function, ReadOnlySpan<byte> parameters, long offset)
    {
        var cursor = new MetafileCursor(parameters);
        switch (function)
        {
            case 0x0104:
                _operation = cursor.U16();
                break;
            case 0x02FA or 0x02FB or 0x02FC or 0x0142 or 0x01F9 or 0x00F7 or 0x06FF:
                // A new object takes the first free place.
                int place = _free.Count > 0 ? _free.Min : _objects.Count;
                _ = _free.Remove(place);
                _objects[place] = [(byte)function, (byte)(function >> 8), .. parameters];
                break;
            case 0x012D:
                Select(cursor.U16());
                break;
            case 0x01F0:
                int deleted = cursor.U16();
                _ = _objects.Remove(deleted) && _free.Add(deleted);
                break;
            case 0x001E:
                _saved.Push((_operation, _brush, _pen));
                Reset();
                break;
            case 0x0127:
                Restore(cursor.I16());
                Reset();
                break;
            case 0x0201 or 0x0209 or 0x0102 or 0x0106 or 0x0107 or 0x0214 or 0x0626:
                break;
            case 0x0940 when parameters.Length == 18 && parameters[2] == RasterOperations.PatternInvert:
                AddXor(parameters, offset);
                break;
            case 0x0324 or 0x0538 or 0x0418 or 0x041B when IsPen(5):
                if (_operation == XorPen)
                {
                    AddXor(parameters, offset);
                }
                else if (_operation != Nop)
                {
                    AddMask(offset);
                }

                break;
            case 0x0324 when _operation == Nop:
                break;
            default:
                Reset();
                break;
        }
    }

    private void Select(int index)
    {
        if (!_objects.TryGetValue(index, out byte[]? selected))
        {
            return;
        }

        switch (selected[0] | (selected[1] << 8))
        {
            case 0x02FA:
                _pen = selected;
                break;
            case 0x02FC or 0x0142 or 0x01F9:
                _brush = selected;
                break;
            default:
                break;
        }
    }

    private void Restore(int level)
    {
        int count = level < 0 ? -level : _saved.Count - level + 1;
        for (int i = 0; i < count && _saved.TryPop(out (int Operation, byte[] Brush, byte[] Pen) state); i++)
        {
            (_operation, _brush, _pen) = state;
        }
    }

    private bool IsPen(int style)
    {
        return _pen.Length > 3 && (_pen[2] | (_pen[3] << 8)) == style;
    }

    // The function, then style, color and hatch.
    private static bool IsSolid(byte[] brush)
    {
        return brush.Length >= 8 && brush[0] == 0xFC && brush[2] == 0 && brush[3] == 0;
    }

    private void AddXor(ReadOnlySpan<byte> shape, long offset)
    {
        if (_mask >= 0)
        {
            (_, byte[] expected, byte[] brush) = _first[_second.Count];
            if (shape.SequenceEqual(expected) && _brush.AsSpan().SequenceEqual(brush))
            {
                _second.Add(offset);
                if (_second.Count == _first.Count)
                {
                    Register();
                    Reset();
                }

                return;
            }

            Reset();
        }

        _first.Add((offset, shape.ToArray(), _brush));
    }

    private void AddMask(long offset)
    {
        bool isBlack = IsSolid(_brush) && _brush.AsSpan(4, 3).IndexOfAnyExcept((byte)0) < 0;
        bool isPattern = _operation == MaskPen && _brush.Length > 6 && _brush[0] == 0x42 && _brush[2] != 3
            && DibSource.FromPacked(_brush.AsSpan(6), 0).TryGetMask(out _) && _first.TrueForAll(static shape => IsSolid(shape.Brush));
        if (_first.Count == 0 || _mask >= 0 || (!isPattern && !(isBlack && (_operation is MaskPen or DeviceContext.CopyPen))))
        {
            Reset();
            return;
        }

        _mask = offset;
    }

    private void Register()
    {
        foreach ((long offset, _, _) in _first)
        {
            _roles[offset] = XorMaskRole.First;
        }

        _roles[_mask] = XorMaskRole.Mask;
        foreach (long offset in _second)
        {
            _roles[offset] = XorMaskRole.Second;
        }

        _roles[_second[^1]] = XorMaskRole.Last;
    }

    private void Reset()
    {
        _first.Clear();
        _second.Clear();
        _mask = -1;
    }
}
