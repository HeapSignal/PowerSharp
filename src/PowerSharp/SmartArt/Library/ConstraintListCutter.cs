// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO.Hashing;
using System.Runtime.InteropServices;
using System.Text;
using PowerSharp.Formats.Pptx.SmartArt;

namespace PowerSharp.SmartArt;

/// <summary>
/// Takes the constraint lists out of a layout definition of the library before it is parsed, and reads every different constraint once. A definition has a list for each number of nodes and for both
/// directions, so most of its text are constraints that it has several times; they are found by their bytes, which is much faster than parsing them (NFR-SMA-005).
/// </summary>
internal sealed class ConstraintListCutter : IDisposable
{
    // Longer values are left to the reader.
    private const int LongestValue = 100;

    private static readonly SearchValues<byte> s_tagEnds = SearchValues.Create("<>"u8);

    // The lists of the definition in document order, or null for one that stays where it is.
    private readonly List<IReadOnlyList<Constraint>?> _lists = [];
    private readonly Dictionary<int[], IReadOnlyList<Constraint>> _known = new(new SameNumbers());

    // The different constraints with their texts, which are parts of the bytes below.
    private readonly List<(int Start, int Length, Constraint Constraint)> _constraints = [];
    private readonly Dictionary<ulong, int> _numbers = [];
    private readonly HashSet<string> _values = new(StringComparer.Ordinal);
    private byte[] _texts = [];
    private int _length;
    private int _next;

    private static ReadOnlySpan<byte> Open => "<dgm:constrLst"u8;

    private static ReadOnlySpan<byte> Close => "</dgm:constrLst>"u8;

    private static ReadOnlySpan<byte> Tag => "<dgm:constr "u8;

    /// <summary>Empties the constraint lists of a definition.</summary>
    /// <param name="definition">The part without comments and indentation. The rest of it moves together.</param>
    /// <returns>The new length.</returns>
    public int Cut(Span<byte> definition)
    {
        // The different constraints are a part of the definition.
        _texts = ArrayPool<byte>.Shared.Rent(definition.Length);
        int written = 0;
        int position = 0;
        while (position < definition.Length)
        {
            int start = definition[position..].IndexOf(Open);
            int kept = start < 0 ? definition.Length - position : start + Open.Length;
            definition.Slice(position, kept).CopyTo(definition[written..]);
            written += kept;
            position += kept;
            if (start < 0)
            {
                break;
            }

            // What stands between the tags goes away; the end tag is copied with what follows it.
            int length = definition[position] == '>' ? definition[position..].IndexOf(Close) - 1 : -1;
            IReadOnlyList<Constraint>? list = length >= 0 ? TryRead(definition.Slice(position + 1, length)) : null;
            _lists.Add(list);
            if (list is not null)
            {
                definition[written++] = (byte)'>';
                position += 1 + length;
            }
        }

        return written;
    }

    /// <summary>Gets the constraints of the next list of the definition.</summary>
    /// <returns>The constraints, the same object for equal lists, or <see langword="null"/> when the list stayed in the definition.</returns>
    public IReadOnlyList<Constraint>? Next()
    {
        int index = _next++;
        return index < _lists.Count ? _lists[index] : null;
    }

    /// <summary>Gives the memory back that finds the constraints.</summary>
    public void Dispose()
    {
        ArrayPool<byte>.Shared.Return(_texts);
        _texts = [];
    }

    // Null for a list that has more than empty constraint elements which the model expresses.
    private IReadOnlyList<Constraint>? TryRead(ReadOnlySpan<byte> list)
    {
        var numbers = new List<int>();
        for (int position = 0; position < list.Length;)
        {
            ReadOnlySpan<byte> rest = list[position..];
            int end = rest.StartsWith(Tag) ? rest[1..].IndexOfAny(s_tagEnds) + 2 : 0;
            if (end < 4 || rest[end - 1] != '>' || rest[end - 2] != '/' || Find(rest[..end]) is not (>= 0 and var number))
            {
                return null;
            }

            numbers.Add(number);
            position += end;
        }

        int[] key = [.. numbers];
        if (!_known.TryGetValue(key, out IReadOnlyList<Constraint>? read))
        {
            _known.Add(key, read = DefinitionList.Copy(numbers.ConvertAll(number => _constraints[number].Constraint)));
        }

        return read;
    }

    // Finds a constraint by its text and reads it when it is new; negative when the reader has to do that.
    private int Find(ReadOnlySpan<byte> tag)
    {
        ulong key = XxHash3.HashToUInt64(tag);
        while (_numbers.TryGetValue(key, out int number))
        {
            (int start, int length, _) = _constraints[number];
            if (tag.SequenceEqual(_texts.AsSpan(start, length)))
            {
                return number;
            }

            key++;
        }

        if (Read(tag[Tag.Length..^2]) is not { } constraint)
        {
            return -1;
        }

        tag.CopyTo(_texts.AsSpan(_length));
        _numbers.Add(key, _constraints.Count);
        _constraints.Add((_length, tag.Length, constraint));
        _length += tag.Length;
        return _constraints.Count - 1;
    }

    // Reads the attributes of a constraint, as ConstraintReader does; null for what the model does not express, which has to be kept as it is written.
    private Constraint? Read(ReadOnlySpan<byte> attributes)
    {
        ConstraintType type = ConstraintType.Unknown;
        ConstraintRelationship relationship = ConstraintRelationship.Self;
        string? forName = null;
        ElementTypeFilter pointType = ElementTypeFilter.All;
        ConstraintType referenceType = ConstraintType.None;
        ConstraintRelationship referenceFor = ConstraintRelationship.Self;
        string? referenceForName = null;
        ElementTypeFilter referencePointType = ElementTypeFilter.All;
        BoolOperator comparison = BoolOperator.None;
        double value = 0;
        double factor = 1;
        while (!(attributes = attributes.TrimStart((byte)' ')).IsEmpty)
        {
            int equals = attributes.IndexOf("=\""u8);
            int length = equals < 0 ? -1 : attributes[(equals + 2)..].IndexOf((byte)'"');
            if (equals > LongestValue || length is < 1 or > LongestValue || attributes.Slice(equals + 2, length).ContainsAny((byte)'&', (byte)'\n', (byte)'\t'))
            {
                return null;
            }

            string text = GetValue(attributes.Slice(equals + 2, length));
            bool isKnown = GetValue(attributes[..equals]) switch
            {
                "type" => DefinitionElementReader.TryToken(text, ref type),
                "for" => DefinitionElementReader.TryToken(text, ref relationship),
                "forName" => (forName = text).Length > 0,
                "ptType" => DefinitionElementReader.TryToken(text, ref pointType),
                "refType" => DefinitionElementReader.TryToken(text, ref referenceType),
                "refFor" => DefinitionElementReader.TryToken(text, ref referenceFor),
                "refForName" => (referenceForName = text).Length > 0,
                "refPtType" => DefinitionElementReader.TryToken(text, ref referencePointType),
                "op" => DefinitionElementReader.TryToken(text, ref comparison),
                "val" => DefinitionElementReader.TryNumber(text, ref value),
                "fact" => DefinitionElementReader.TryNumber(text, ref factor),
                _ => false,
            };
            if (!isKnown)
            {
                return null;
            }

            attributes = attributes[(equals + length + 3)..];
        }

        return new Constraint(type, relationship, forName, pointType, referenceType, referenceFor, referenceForName, referencePointType, comparison, value, factor);
    }

    // The values are few: tokens, names and factors.
    private string GetValue(ReadOnlySpan<byte> text)
    {
        Span<char> characters = stackalloc char[LongestValue];
        ReadOnlySpan<char> value = characters[..Encoding.UTF8.GetChars(text, characters)];
        HashSet<string>.AlternateLookup<ReadOnlySpan<char>> values = _values.GetAlternateLookup<ReadOnlySpan<char>>();
        if (!values.TryGetValue(value, out string? known))
        {
            _ = _values.Add(known = value.ToString());
        }

        return known;
    }

    private sealed class SameNumbers : IEqualityComparer<int[]>
    {
        public bool Equals(int[]? x, int[]? y)
        {
            return x.AsSpan().SequenceEqual(y);
        }

        public int GetHashCode(int[] obj)
        {
            return (int)XxHash3.HashToUInt64(MemoryMarshal.AsBytes(obj.AsSpan()));
        }
    }
}
