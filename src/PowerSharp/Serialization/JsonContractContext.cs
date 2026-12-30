// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace PowerSharp.Serialization;

/// <summary>
/// The base of the contexts whose contracts <c>JsonContractGenerator</c> of tools/PowerSharp.Analyzers writes. The contracts are those that the generator of the platform makes, with about a fifth
/// of the code: that one repeats for each property in each context what this class and <see cref="ObjectContract"/> have once (T35.08.05, NFR-NFR-140).
/// </summary>
/// <param name="options">The options.</param>
/// <remarks>Nothing is found by reflection. The options stand in a <see cref="JsonSourceGenerationOptionsAttribute"/>, and each root type in a <see cref="JsonContractAttribute"/>.</remarks>
internal abstract class JsonContractContext(JsonSerializerOptions? options) : JsonSerializerContext(options), IJsonTypeInfoResolver
{
    /// <summary>Makes a context with the options that it gets when it is asked first. Never called: with it, and because nothing below is abstract, a tool that loads the project without the generator
    /// (<c>dotnet format</c>) finds nothing to add to the contexts.</summary>
    protected JsonContractContext()
        : this(null)
    {
    }

    /// <inheritdoc/>
    protected override JsonSerializerOptions? GeneratedSerializerOptions => null;

    /// <inheritdoc/>
    public override JsonTypeInfo? GetTypeInfo(Type type)
    {
        _ = Options.TryGetTypeInfo(type, out JsonTypeInfo? info);
        return info;
    }

    /// <inheritdoc/>
    JsonTypeInfo? IJsonTypeInfoResolver.GetTypeInfo(Type type, JsonSerializerOptions options)
    {
        JsonTypeInfo? info = Create(type, options) ?? CreatePrimitive(type, options);
        if (info is not null)
        {
            info.OriginatingResolver = this;
            if (info.Kind != JsonTypeInfoKind.None)
            {
                // The values say strict when nothing is said; the options decide.
                info.NumberHandling = null;
            }
        }

        return info;
    }

    /// <summary>Makes the contract of a type that the context knows; the generator writes the method.</summary>
    /// <param name="type">The type.</param>
    /// <param name="options">The options.</param>
    /// <returns>The contract, or <see langword="null"/>.</returns>
    protected virtual JsonTypeInfo? Create(Type type, JsonSerializerOptions options)
    {
        return null;
    }

    /// <summary>Gets the contract of a root type.</summary>
    /// <typeparam name="T">The type.</typeparam>
    /// <returns>The contract.</returns>
    protected JsonTypeInfo<T> Get<T>()
    {
        return (JsonTypeInfo<T>)Options.GetTypeInfo(typeof(T));
    }

    /// <summary>Makes the contract of a type with properties.</summary>
    /// <typeparam name="T">The type.</typeparam>
    /// <param name="options">The options.</param>
    /// <param name="contract">What the generator wrote for the type.</param>
    /// <param name="creation">How an object is made.</param>
    /// <returns>The contract.</returns>
    protected static JsonTypeInfo Object<T>(JsonSerializerOptions options, ObjectContract contract, ObjectCreation creation)
        where T : notnull
    {
        if (FindConverter(typeof(T), options) is { } converter)
        {
            return JsonMetadataServices.CreateValueInfo<T>(options, converter);
        }

        JsonTypeInfo<T> info = JsonMetadataServices.CreateObjectInfo(
            options,
            new JsonObjectInfoValues<T>
            {
                ObjectCreator = creation == ObjectCreation.New ? () => (T)contract.New() : null,
                ObjectWithParameterizedConstructorCreator = creation == ObjectCreation.Arguments ? arguments => (T)contract.New(arguments) : null,
                PropertyMetadataInitializer = _ => contract.GetProperties(typeof(T), options),
                ConstructorParameterMetadataInitializer = creation == ObjectCreation.Arguments ? () => contract.GetParameters(typeof(T), options) : null,
            });
        if (contract.UnmappedMembers is { } handling)
        {
            info.UnmappedMemberHandling = handling;
        }

        return info;
    }

    /// <summary>Makes the contract of a type with a converter of its own.</summary>
    /// <typeparam name="T">The type.</typeparam>
    /// <param name="options">The options.</param>
    /// <param name="converter">The converter, or a factory of converters.</param>
    /// <returns>The contract.</returns>
    protected static JsonTypeInfo Value<T>(JsonSerializerOptions options, JsonConverter converter)
    {
        return JsonMetadataServices.CreateValueInfo<T>(options, FindConverter(typeof(T), options) ?? Expand(typeof(T), converter, options));
    }

    /// <summary>Makes the contract of an enumeration that is written as a number.</summary>
    /// <typeparam name="T">The enumeration.</typeparam>
    /// <param name="options">The options.</param>
    /// <returns>The contract.</returns>
    protected static JsonTypeInfo Enum<T>(JsonSerializerOptions options)
        where T : struct, Enum
    {
        return JsonMetadataServices.CreateValueInfo<T>(options, FindConverter(typeof(T), options) ?? JsonMetadataServices.GetEnumConverter<T>(options));
    }

    /// <summary>Makes the contract of a value that may be missing.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="options">The options.</param>
    /// <returns>The contract.</returns>
    protected static JsonTypeInfo Optional<T>(JsonSerializerOptions options)
        where T : struct
    {
        return JsonMetadataServices.CreateValueInfo<T?>(options, FindConverter(typeof(T?), options) ?? JsonMetadataServices.GetNullableConverter<T>(options));
    }

    /// <summary>Makes the contract of a list that is only read, so that the platform chooses its class.</summary>
    /// <typeparam name="TList">The type of the list.</typeparam>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <param name="options">The options.</param>
    /// <returns>The contract.</returns>
    protected static JsonTypeInfo List<TList, T>(JsonSerializerOptions options)
        where TList : IEnumerable<T>
    {
        return FindConverter(typeof(TList), options) is { } converter
            ? JsonMetadataServices.CreateValueInfo<TList>(options, converter)
            : JsonMetadataServices.CreateIEnumerableInfo<TList, T>(options, new JsonCollectionInfoValues<TList>());
    }

    /// <summary>Makes the contract of a list that is filled item by item.</summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <param name="options">The options.</param>
    /// <returns>The contract.</returns>
    protected static JsonTypeInfo Items<T>(JsonSerializerOptions options)
    {
        return FindConverter(typeof(List<T>), options) is { } converter
            ? JsonMetadataServices.CreateValueInfo<List<T>>(options, converter)
            : JsonMetadataServices.CreateListInfo<List<T>, T>(options, new JsonCollectionInfoValues<List<T>> { ObjectCreator = static () => [] });
    }

    /// <summary>Makes the contract of an immutable array.</summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <param name="options">The options.</param>
    /// <returns>The contract.</returns>
    protected static JsonTypeInfo Immutable<T>(JsonSerializerOptions options)
    {
        return FindConverter(typeof(ImmutableArray<T>), options) is { } converter
            ? JsonMetadataServices.CreateValueInfo<ImmutableArray<T>>(options, converter)
            : JsonMetadataServices.CreateImmutableEnumerableInfo<ImmutableArray<T>, T>(options, new JsonCollectionInfoValues<ImmutableArray<T>>(), ImmutableArray.CreateRange);
    }

    /// <summary>Makes the contract of a dictionary that is only read.</summary>
    /// <typeparam name="T">The type of a value.</typeparam>
    /// <param name="options">The options.</param>
    /// <returns>The contract.</returns>
    protected static JsonTypeInfo Map<T>(JsonSerializerOptions options)
    {
        return FindConverter(typeof(IReadOnlyDictionary<string, T>), options) is { } converter
            ? JsonMetadataServices.CreateValueInfo<IReadOnlyDictionary<string, T>>(options, converter)
            : JsonMetadataServices.CreateIReadOnlyDictionaryInfo<IReadOnlyDictionary<string, T>, string, T>(
                options,
                new JsonCollectionInfoValues<IReadOnlyDictionary<string, T>> { ObjectCreator = static () => new Dictionary<string, T>() });
    }

    /// <summary>Makes the contract of a dictionary that can change.</summary>
    /// <typeparam name="T">The type of a value.</typeparam>
    /// <param name="options">The options.</param>
    /// <returns>The contract.</returns>
    protected static JsonTypeInfo Entries<T>(JsonSerializerOptions options)
    {
        return FindConverter(typeof(IDictionary<string, T>), options) is { } converter
            ? JsonMetadataServices.CreateValueInfo<IDictionary<string, T>>(options, converter)
            : JsonMetadataServices.CreateIDictionaryInfo<IDictionary<string, T>, string, T>(
                options,
                new JsonCollectionInfoValues<IDictionary<string, T>> { ObjectCreator = static () => new Dictionary<string, T>() });
    }

    /// <summary>Finds the converter that the options have for a type.</summary>
    /// <param name="type">The type.</param>
    /// <param name="options">The options.</param>
    /// <returns>The converter, or <see langword="null"/>.</returns>
    protected static JsonConverter? FindConverter(Type type, JsonSerializerOptions options)
    {
        foreach (JsonConverter converter in options.Converters)
        {
            if (converter.CanConvert(type))
            {
                return Expand(type, converter, options);
            }
        }

        return null;
    }

    /// <summary>Asks a factory for its converter.</summary>
    /// <param name="type">The type to convert.</param>
    /// <param name="converter">A converter or a factory.</param>
    /// <param name="options">The options.</param>
    /// <returns>The converter.</returns>
    internal static JsonConverter Expand(Type type, JsonConverter converter, JsonSerializerOptions options)
    {
        return converter is JsonConverterFactory factory
            ? factory.CreateConverter(type, options) ?? throw new InvalidOperationException("The converter " + factory.GetType().Name + " has none for " + type.Name + ".")
            : converter;
    }

    private static JsonTypeInfo? CreatePrimitive(Type type, JsonSerializerOptions options)
    {
        if (type == typeof(string))
        {
            return Value<string>(options, JsonMetadataServices.StringConverter);
        }

        if (type == typeof(JsonElement))
        {
            return Value<JsonElement>(options, JsonMetadataServices.JsonElementConverter);
        }

        if (type == typeof(JsonElement?))
        {
            return Optional<JsonElement>(options);
        }

        return Type.GetTypeCode(Nullable.GetUnderlyingType(type) ?? type) switch
        {
            _ when type.IsEnum || Nullable.GetUnderlyingType(type) is { IsEnum: true } => null,
            TypeCode.Boolean => Primitive<bool>(type, options, JsonMetadataServices.BooleanConverter),
            TypeCode.Int32 => Primitive<int>(type, options, JsonMetadataServices.Int32Converter),
            TypeCode.UInt32 => Primitive<uint>(type, options, JsonMetadataServices.UInt32Converter),
            TypeCode.Int64 => Primitive<long>(type, options, JsonMetadataServices.Int64Converter),
            TypeCode.Double => Primitive<double>(type, options, JsonMetadataServices.DoubleConverter),
            _ => null,
        };
    }

    private static JsonTypeInfo Primitive<T>(Type type, JsonSerializerOptions options, JsonConverter converter)
        where T : struct
    {
        return type == typeof(T) ? Value<T>(options, converter) : Optional<T>(options);
    }
}
