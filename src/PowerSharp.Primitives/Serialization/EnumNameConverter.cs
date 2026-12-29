// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.Serialization;

/// <summary>Tells the names of an enumeration to who describes a contract: a schema export knows only the converters of System.Text.Json itself.</summary>
internal interface IEnumNameConverter
{
    /// <summary>Gets the names in the order of the values.</summary>
    IReadOnlyList<string> Names { get; }
}

/// <summary>
/// Writes an enumeration as the name of its value and reads only names: what <see cref="JsonStringEnumConverter{TEnum}"/> does without integer values, for enumerations that are not flags and
/// whose names differ in more than their case. It makes a NativeAOT program about 5 KB smaller for each enumeration (T35.08.05, NFR-NFR-141).
/// </summary>
/// <typeparam name="TEnum">The enumeration.</typeparam>
/// <param name="policy">Makes the name in JSON of the name in the code.</param>
/// <remarks>
/// The names of the code are read without regard to case, white space around a name is allowed, and several names with commas between them are combined, as the converter of the platform does.
/// The file is compiled into <c>PowerSharp</c> too, which sees no internal types of this assembly.
/// </remarks>
internal abstract class EnumNameConverter<TEnum>(JsonNamingPolicy policy) : JsonConverter<TEnum>, IEnumNameConverter
    where TEnum : struct, Enum
{
    private readonly EnumNameTable _table = new(typeof(TEnum), policy);

    /// <inheritdoc/>
    public IReadOnlyList<string> Names => _table.Names;

    /// <inheritdoc/>
    public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return EnumNameTable.FromBits<TEnum>(_table.Read(ref reader));
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(_table.TryFind(EnumNameTable.ToBits(value)) ?? throw new JsonException());
    }

    /// <inheritdoc/>
    public override TEnum ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return EnumNameTable.FromBits<TEnum>(_table.Read(ref reader));
    }

    /// <inheritdoc/>
    public override void WriteAsPropertyName(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        // The converter of the platform writes a value without a name as a number here, though never as a value.
        writer.WritePropertyName(_table.TryFind(EnumNameTable.ToBits(value)) ?? value.ToString());
    }
}

/// <summary>
/// A value of an enumeration in a contract of this library, which is not public. JSON metadata of a value type takes about 60 KB of a NativeAOT program for each type, and as much again when it can
/// be null; that of all reference types is the same code (T35.08.05, NFR-NFR-141). It converts to and from the enumeration by itself.
/// </summary>
/// <typeparam name="TEnum">The enumeration.</typeparam>
/// <remarks>
/// Its constructor and its value are not public, because the source generator would make metadata of the enumeration for them. Without a converter it is therefore written as an empty object. A
/// contract that is also part of the JSON of another context names the converter at the member: the converters of a context count only with the options of that context.
/// </remarks>
internal sealed class EnumText<TEnum>
    where TEnum : struct, Enum
{
    internal EnumText(TEnum value)
    {
        Value = value;
    }

    /// <summary>Gets the value.</summary>
    internal TEnum Value { get; }

    public static implicit operator EnumText<TEnum>(TEnum value)
    {
        return new EnumText<TEnum>(value);
    }

    [return: NotNullIfNotNull(nameof(value))]
    public static implicit operator EnumText<TEnum>?(TEnum? value)
    {
        return value is { } known ? new EnumText<TEnum>(known) : null;
    }

    public static implicit operator TEnum(EnumText<TEnum> text)
    {
        return text.Value;
    }

    public static implicit operator TEnum?(EnumText<TEnum>? text)
    {
        return text?.Value;
    }

    public static bool operator ==(EnumText<TEnum>? left, EnumText<TEnum>? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    public static bool operator !=(EnumText<TEnum>? left, EnumText<TEnum>? right)
    {
        return !(left == right);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is EnumText<TEnum> other && EnumNameTable.ToBits(Value) == EnumNameTable.ToBits(other.Value);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return EnumNameTable.ToBits(Value).GetHashCode();
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return Value.ToString();
    }
}

/// <summary>Reads and writes <see cref="EnumText{TEnum}"/> as <see cref="EnumNameConverter{TEnum}"/> does the enumeration.</summary>
/// <typeparam name="TEnum">The enumeration.</typeparam>
/// <param name="policy">Makes the name in JSON of the name in the code.</param>
internal abstract class EnumTextConverter<TEnum>(JsonNamingPolicy policy) : JsonConverter<EnumText<TEnum>>, IEnumNameConverter
    where TEnum : struct, Enum
{
    private readonly EnumNameTable _table = new(typeof(TEnum), policy);

    /// <inheritdoc/>
    public IReadOnlyList<string> Names => _table.Names;

    /// <inheritdoc/>
    public override EnumText<TEnum> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return new EnumText<TEnum>(EnumNameTable.FromBits<TEnum>(_table.Read(ref reader)));
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, EnumText<TEnum> value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        writer.WriteStringValue(_table.TryFind(EnumNameTable.ToBits(value.Value)) ?? throw new JsonException());
    }
}

/// <summary>Reads and writes <see cref="EnumText{TEnum}"/> where the member has to have a value: null in the JSON is an error, as it is for the enumeration.</summary>
/// <typeparam name="TEnum">The enumeration.</typeparam>
/// <param name="policy">Makes the name in JSON of the name in the code.</param>
internal abstract class RequiredEnumTextConverter<TEnum>(JsonNamingPolicy policy) : EnumTextConverter<TEnum>(policy)
    where TEnum : struct, Enum
{
    /// <inheritdoc/>
    public override bool HandleNull => true;
}

/// <summary>The names of an enumeration and the bits of their values: everything of <see cref="EnumNameConverter{TEnum}"/> that needs no code for each enumeration.</summary>
internal sealed class EnumNameTable
{
    private readonly string[] _members;
    private readonly string[] _names;
    private readonly ulong[] _bits;

    internal EnumNameTable(Type type, JsonNamingPolicy policy)
    {
        _members = Enum.GetNames(type);
        _names = new string[_members.Length];
        Array values = Enum.GetValuesAsUnderlyingType(type);
        _bits = new ulong[_names.Length];
        for (int i = 0; i < _names.Length; i++)
        {
            _names[i] = policy.ConvertName(_members[i]);
            _bits[i] = values.GetValue(i) switch
            {
                int value => (uint)value,
                uint value => value,
                byte value => value,
                sbyte value => (byte)value,
                short value => (ushort)value,
                ushort value => value,
                long value => (ulong)value,
                ulong value => value,
                _ => throw new NotSupportedException("The enumeration " + type.Name + " has an underlying type that JSON names do not support."),
            };
        }
    }

    internal IReadOnlyList<string> Names => _names;

    internal static ulong ToBits<TEnum>(TEnum value)
        where TEnum : struct, Enum
    {
        return Unsafe.SizeOf<TEnum>() switch
        {
            1 => Unsafe.BitCast<TEnum, byte>(value),
            2 => Unsafe.BitCast<TEnum, ushort>(value),
            4 => Unsafe.BitCast<TEnum, uint>(value),
            _ => Unsafe.BitCast<TEnum, ulong>(value),
        };
    }

    internal static TEnum FromBits<TEnum>(ulong bits)
        where TEnum : struct, Enum
    {
        return Unsafe.SizeOf<TEnum>() switch
        {
            1 => Unsafe.BitCast<byte, TEnum>((byte)bits),
            2 => Unsafe.BitCast<ushort, TEnum>((ushort)bits),
            4 => Unsafe.BitCast<uint, TEnum>((uint)bits),
            _ => Unsafe.BitCast<ulong, TEnum>(bits),
        };
    }

    /// <summary>Gets the name of a value, of several names of one value the first, or <see langword="null"/> when the enumeration has no such value.</summary>
    internal string? TryFind(ulong bits)
    {
        int index = Array.IndexOf(_bits, bits);
        return index >= 0 ? _names[index] : null;
    }

    /// <summary>Reads a name, or several with commas between them.</summary>
    /// <exception cref="JsonException">The token is not a text with names. The serializer adds the type and the path to a message that is empty.</exception>
    internal ulong Read(ref Utf8JsonReader reader)
    {
        if (reader.TokenType is not (JsonTokenType.String or JsonTokenType.PropertyName))
        {
            throw new JsonException();
        }

        ReadOnlySpan<char> rest = reader.GetString().AsSpan().Trim();
        ulong bits = 0;
        do
        {
            int comma = rest.IndexOf(',');
            ReadOnlySpan<char> name = comma < 0 ? rest : rest[..comma].TrimEnd();
            rest = comma < 0 ? default : rest[(comma + 1)..].TrimStart();
            bits |= GetBits(name);
        }
        while (!rest.IsEmpty);

        return bits;
    }

    private ulong GetBits(ReadOnlySpan<char> name)
    {
        for (int i = 0; i < _names.Length; i++)
        {
            // The name of the code counts too, and only that without regard to case, as with the converter of the platform.
            if (name.SequenceEqual(_names[i]) || name.Equals(_members[i], StringComparison.OrdinalIgnoreCase))
            {
                return _bits[i];
            }
        }

        throw new JsonException();
    }
}
