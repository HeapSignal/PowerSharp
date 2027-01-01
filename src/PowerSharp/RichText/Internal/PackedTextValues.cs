// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using PowerSharp.Primitives;

namespace PowerSharp.RichText;

/// <summary>
/// The declared numbers, flags and enumerations of <see cref="TextBodyProperties"/> and <see cref="ParagraphProperties"/> in few bytes: a presentation has thousands of both, and most declare
/// two or three values. The owner gives each value its place.
/// </summary>
internal readonly struct PackedTextValues : IEquatable<PackedTextValues>
{
    private const int RotationNumber = 5;
    private const int NumberCount = 6;
    private const int FlagCount = 9;
    private const int FlagShift = NumberCount;
    private const int EnumShift = FlagShift + (2 * FlagCount);
    private const int EnumBits = 5;
    private const int EnumCount = 5;
    private const int SmallShift = EnumShift + (EnumBits * EnumCount);
    private const int SmallBits = 5;

    // Bits 0 to 5: whether a number is declared. Then two bits per flag (declared, value), five bits per enumeration (value + 1, 0 when not declared) and five bits for a small number.
    private readonly ulong _bits;

    private readonly Numbers _numbers;

    // The tokens of the file that are none of the schema, at the places of the enumerations; null without one.
    private readonly string?[]? _tokens;

    private PackedTextValues(ulong bits, Numbers numbers, string?[]? tokens)
    {
        _bits = bits;
        _numbers = numbers;
        _tokens = tokens;
    }

    /// <summary>Gets the rotation.</summary>
    internal Angle? Rotation => IsDeclared(RotationNumber) ? new Angle(_numbers[RotationNumber]) : null;

    /// <summary>Gets a small number, such as the count of columns.</summary>
    internal int? Small => Bits(SmallShift, SmallBits) is var count && count != 0 ? count : null;

    /// <inheritdoc/>
    public bool Equals(PackedTextValues other)
    {
        return _bits == other._bits && ((ReadOnlySpan<int>)_numbers).SequenceEqual(other._numbers) && (ReferenceEquals(_tokens, other._tokens) || _tokens.AsSpan().SequenceEqual(other._tokens));
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is PackedTextValues other && Equals(other);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        HashCode hash = default;
        hash.Add(_bits);
        foreach (int number in _numbers)
        {
            hash.Add(number);
        }

        return hash.ToHashCode();
    }

    /// <summary>Returns the values with another rotation.</summary>
    /// <param name="value">The rotation.</param>
    internal PackedTextValues WithRotation(Angle? value)
    {
        return WithNumber(RotationNumber, value?.Units);
    }

    /// <summary>Returns the values with another small number.</summary>
    /// <param name="value">A number from 1 to 31.</param>
    internal PackedTextValues WithSmall(int? value)
    {
        return new PackedTextValues(Replace(SmallShift, SmallBits, value ?? 0), _numbers, _tokens);
    }

    /// <summary>Gets a length.</summary>
    /// <param name="place">Its place.</param>
    internal Length? GetLength(int place)
    {
        return IsDeclared(place) ? new Length(_numbers[place]) : null;
    }

    /// <summary>Returns the values with another length.</summary>
    /// <param name="place">Its place.</param>
    /// <param name="value">A length that fits in 32 bits.</param>
    internal PackedTextValues WithLength(int place, Length? value)
    {
        return WithNumber(place, value is { } length ? checked((int)length.Emu) : null);
    }

    /// <summary>Gets a flag.</summary>
    /// <param name="index">Its place.</param>
    internal bool? GetFlag(int index)
    {
        int bits = Bits(FlagShift + (2 * index), 2);
        return bits == 0 ? null : bits == 3;
    }

    /// <summary>Returns the values with another flag.</summary>
    /// <param name="index">Its place.</param>
    /// <param name="value">The flag.</param>
    internal PackedTextValues WithFlag(int index, bool? value)
    {
        return new PackedTextValues(Replace(FlagShift + (2 * index), 2, value switch { null => 0, false => 1, true => 3 }), _numbers, _tokens);
    }

    /// <summary>Gets an enumeration as a number.</summary>
    /// <param name="index">Its place.</param>
    internal int? GetEnum(int index)
    {
        int bits = Bits(EnumShift + (EnumBits * index), EnumBits);
        return bits == 0 ? null : bits - 1;
    }

    /// <summary>Gets the token of an enumeration that the schema does not have.</summary>
    /// <param name="index">The place of the enumeration.</param>
    internal string? GetToken(int index)
    {
        return _tokens?[index];
    }

    /// <summary>Returns the values with another enumeration.</summary>
    /// <param name="index">Its place.</param>
    /// <param name="slot">The member, whose number is from 0 to 30, and its token when the schema does not have it.</param>
    internal PackedTextValues WithEnum<TEnum>(int index, TextEnumSlot<TEnum>? slot)
        where TEnum : unmanaged, Enum
    {
        string? token = slot?.RawToken;
        string?[]? tokens = _tokens;
        if (!string.Equals(GetToken(index), token, StringComparison.Ordinal))
        {
            tokens = tokens is null ? new string?[EnumCount] : [.. tokens];
            tokens[index] = token;
            tokens = Array.TrueForAll(tokens, static known => known is null) ? null : tokens;
        }

        return new PackedTextValues(Replace(EnumShift + (EnumBits * index), EnumBits, slot is { } given ? Unsafe.BitCast<TEnum, int>(given.Value) + 1 : 0), _numbers, tokens);
    }

    private PackedTextValues WithNumber(int place, int? value)
    {
        Numbers numbers = _numbers;
        numbers[place] = value ?? 0;
        return new PackedTextValues(Replace(place, 1, value is null ? 0 : 1), numbers, _tokens);
    }

    private bool IsDeclared(int place)
    {
        return Bits(place, 1) != 0;
    }

    private int Bits(int shift, int count)
    {
        return (int)(_bits >> shift) & ((1 << count) - 1);
    }

    private ulong Replace(int shift, int count, int value)
    {
        return (_bits & ~(((1UL << count) - 1) << shift)) | ((ulong)(uint)value << shift);
    }

    [InlineArray(NumberCount)]
    private struct Numbers
    {
        private int _first;
    }
}
