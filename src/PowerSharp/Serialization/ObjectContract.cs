// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Serialization;

/// <summary>How a <see cref="JsonContractContext"/> makes an object that it reads.</summary>
internal enum ObjectCreation
{
    /// <summary>Not at all: the type is only written, or it is abstract.</summary>
    None,

    /// <summary>With the constructor without parameters, and the properties are set afterwards.</summary>
    New,

    /// <summary>With all the values at once.</summary>
    Arguments,
}

/// <summary>What the contract of a property says; the numbers stand in the code that <c>JsonContractGenerator</c> writes.</summary>
[Flags]
internal enum ContractMemberFlags
{
    /// <summary>The property is only written.</summary>
    None = 0,

    /// <summary>The property is set in an object initializer.</summary>
    Init = 1,

    /// <summary>The object initializer sets the property: it is an argument of <see cref="ObjectContract.New(object?[])"/>.</summary>
    Argument = 2,

    /// <summary>The property has to be there.</summary>
    Required = 4,

    /// <summary>The property never has the value <see langword="null"/>.</summary>
    NotNullGet = 8,

    /// <summary>The property does not take the value <see langword="null"/>.</summary>
    NotNullSet = 16,

    /// <summary>The argument may be <see langword="null"/>.</summary>
    NullableArgument = 32,

    /// <summary>The property is neither read nor written, but its name is known.</summary>
    Ignored = 64,

    /// <summary>The property can be set after the object was made.</summary>
    Set = 128,

    /// <summary>The property is not written when it is <see langword="null"/>.</summary>
    SkipNull = 256,

    /// <summary>The property is not written when it has the default value of its type.</summary>
    SkipDefault = 512,

    /// <summary>The property is always written.</summary>
    Always = 1024,

    /// <summary>The property cannot be read from the object.</summary>
    NoGet = 2048,

    /// <summary>The property has the attribute <c>AcceptsNull</c>, which the reader of requests asks for.</summary>
    AcceptsNull = 4096,
}

/// <summary>The contract of one type; the generator writes a class for each type, and all the contexts of the assembly share it.</summary>
internal abstract class ObjectContract
{
    /// <summary>Gets what happens to members that the type does not have, or <see langword="null"/> for what the options say.</summary>
    internal virtual JsonUnmappedMemberHandling? UnmappedMembers => null;

    /// <summary>Makes an object without values.</summary>
    /// <returns>The object.</returns>
    internal virtual object New()
    {
        throw new NotSupportedException();
    }

    /// <summary>Makes an object of the values of all its parameters.</summary>
    /// <param name="arguments">The values.</param>
    /// <returns>The object.</returns>
    internal virtual object New(object?[] arguments)
    {
        throw new NotSupportedException();
    }

    /// <summary>Gets the value of a property.</summary>
    /// <param name="value">The object.</param>
    /// <param name="index">The number of the property, in the order of <see cref="AddMembers"/>.</param>
    /// <returns>The value.</returns>
    internal abstract object? Get(object value, int index);

    /// <summary>Sets a property.</summary>
    /// <param name="value">The object.</param>
    /// <param name="index">The number of the property, in the order of <see cref="AddMembers"/>.</param>
    /// <param name="member">The value.</param>
    internal virtual void Set(object value, int index, object? member)
    {
        throw new InvalidOperationException("The property is set when the object is made.");
    }

    /// <summary>Adds the parameters and properties, both in the order in which the platform has them.</summary>
    /// <param name="members">Takes them.</param>
    protected abstract void AddMembers(ContractMembers members);

    /// <summary>Makes the properties.</summary>
    /// <param name="type">The type of the object.</param>
    /// <param name="options">The options.</param>
    /// <returns>The properties.</returns>
    internal JsonPropertyInfo[] GetProperties(Type type, JsonSerializerOptions options)
    {
        var members = new ContractMembers(this, type, options, properties: true);
        AddMembers(members);
        return members.ToProperties();
    }

    /// <summary>Makes the parameters.</summary>
    /// <param name="type">The type of the object.</param>
    /// <param name="options">The options.</param>
    /// <returns>The parameters.</returns>
    internal JsonParameterInfoValues[] GetParameters(Type type, JsonSerializerOptions options)
    {
        var members = new ContractMembers(this, type, options, properties: false);
        AddMembers(members);
        return members.ToParameters();
    }
}

/// <summary>Takes the members of an <see cref="ObjectContract"/>.</summary>
/// <param name="contract">The contract.</param>
/// <param name="type">The type of the object.</param>
/// <param name="options">The options.</param>
/// <param name="properties">Whether the properties are wanted; otherwise the parameters.</param>
internal sealed class ContractMembers(ObjectContract contract, Type type, JsonSerializerOptions options, bool properties)
{
    private readonly List<JsonPropertyInfo> _properties = [];
    private readonly List<JsonParameterInfoValues> _parameters = [];
    private Type _declaringType = type;
    private JsonConverter? _converter;

    /// <summary>Gets the properties.</summary>
    /// <returns>The properties.</returns>
    internal JsonPropertyInfo[] ToProperties()
    {
        return [.. _properties];
    }

    /// <summary>Gets the parameters.</summary>
    /// <returns>The parameters.</returns>
    internal JsonParameterInfoValues[] ToParameters()
    {
        return [.. _parameters];
    }

    /// <summary>Names the base class that declares the properties that follow.</summary>
    /// <param name="declaringType">The base class.</param>
    /// <returns>This object.</returns>
    internal ContractMembers From(Type declaringType)
    {
        _declaringType = declaringType;
        return this;
    }

    /// <summary>Gives the next property a converter.</summary>
    /// <param name="converter">The converter.</param>
    /// <returns>This object.</returns>
    internal ContractMembers With(JsonConverter converter)
    {
        _converter = converter;
        return this;
    }

    /// <summary>Gives the next property, whose value may be missing, a converter for the value.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="converter">The converter.</param>
    /// <returns>This object.</returns>
    internal ContractMembers WithOptional<T>(JsonConverter converter)
        where T : struct
    {
        _converter = !properties || converter.CanConvert(typeof(T?))
            ? converter
            : JsonMetadataServices.GetNullableConverter(JsonMetadataServices.CreateValueInfo<T>(options, JsonContractContext.Expand(typeof(T), converter, options)));
        return this;
    }

    /// <summary>Adds a parameter of the constructor.</summary>
    /// <typeparam name="T">The type.</typeparam>
    /// <param name="name">The name.</param>
    /// <param name="isNullable">Whether it takes <see langword="null"/>.</param>
    /// <param name="hasDefault">Whether it may be left out; it has the default value of its type then.</param>
    /// <returns>This object.</returns>
    internal ContractMembers Parameter<T>(string name, bool isNullable, bool hasDefault)
    {
        if (!properties)
        {
            _parameters.Add(new JsonParameterInfoValues
            {
                Name = name,
                ParameterType = typeof(T),
                Position = _parameters.Count,
                HasDefaultValue = hasDefault,
                DefaultValue = hasDefault ? default(T) : null,
                IsNullable = isNullable,
            });
        }

        return this;
    }

    /// <summary>Adds a property.</summary>
    /// <typeparam name="T">The type.</typeparam>
    /// <param name="name">The name in the code.</param>
    /// <param name="flags">What the contract says.</param>
    /// <param name="jsonName">The name in JSON, when the options do not make it of the name in the code.</param>
    /// <returns>This object.</returns>
    internal ContractMembers Add<T>(string name, ContractMemberFlags flags, string? jsonName = null)
    {
        if (properties)
        {
            _properties.Add(CreateProperty<T>(name, flags, jsonName));
        }
        else if (flags.HasFlag(ContractMemberFlags.Argument))
        {
            _parameters.Add(new JsonParameterInfoValues
            {
                Name = name,
                ParameterType = typeof(T),
                Position = _parameters.Count,
                IsNullable = flags.HasFlag(ContractMemberFlags.NullableArgument),
                IsMemberInitializer = true,
            });
        }

        _converter = null;
        return this;
    }

    private static void SetNothing<T>(object value, T? member)
    {
        throw new InvalidOperationException("A property that is set in an object initializer cannot be set afterwards.");
    }

    private JsonPropertyInfo CreateProperty<T>(string name, ContractMemberFlags flags, string? jsonName)
    {
        int index = _properties.Count;
        ObjectContract owner = contract;
        bool isIgnored = flags.HasFlag(ContractMemberFlags.Ignored);
        JsonPropertyInfo property = JsonMetadataServices.CreatePropertyInfo(
            options,
            new JsonPropertyInfoValues<T>
            {
                IsProperty = true,
                IsPublic = true,
                DeclaringType = _declaringType,
                Converter = _converter is null ? null : (JsonConverter<T>)JsonContractContext.Expand(typeof(T), _converter, options),
                Getter = isIgnored || flags.HasFlag(ContractMemberFlags.NoGet) ? null : value => (T?)owner.Get(value, index),
                Setter = flags.HasFlag(ContractMemberFlags.Init)
                    ? SetNothing
                    : flags.HasFlag(ContractMemberFlags.Set) ? (value, member) => owner.Set(value, index, member) : null,
                IgnoreCondition = isIgnored ? JsonIgnoreCondition.Always
                    : flags.HasFlag(ContractMemberFlags.SkipNull) ? JsonIgnoreCondition.WhenWritingNull
                    : flags.HasFlag(ContractMemberFlags.SkipDefault) ? JsonIgnoreCondition.WhenWritingDefault
                    : flags.HasFlag(ContractMemberFlags.Always) ? JsonIgnoreCondition.Never : null,
                PropertyName = name,
                JsonPropertyName = jsonName,
            });
        if (flags.HasFlag(ContractMemberFlags.Required))
        {
            property.IsRequired = true;
        }

        if (flags.HasFlag(ContractMemberFlags.NotNullGet))
        {
            property.IsGetNullable = false;
        }

        if (flags.HasFlag(ContractMemberFlags.NotNullSet))
        {
            property.IsSetNullable = false;
        }

        if (flags.HasFlag(ContractMemberFlags.AcceptsNull))
        {
            property.AttributeProvider = AcceptsNullProvider.Instance;
        }

        return property;
    }
}

/// <summary>Tells the reader of requests that a property takes <see langword="null"/>: the contract knows it without looking at the attributes of the property.</summary>
internal sealed class AcceptsNullProvider : ICustomAttributeProvider
{
    /// <summary>The only object.</summary>
    internal static readonly AcceptsNullProvider Instance = new();

    private AcceptsNullProvider()
    {
    }

    /// <inheritdoc/>
    public object[] GetCustomAttributes(bool inherit)
    {
        return [new AcceptsNullAttribute()];
    }

    /// <inheritdoc/>
    public object[] GetCustomAttributes(Type attributeType, bool inherit)
    {
        return IsDefined(attributeType, inherit) ? [new AcceptsNullAttribute()] : [];
    }

    /// <inheritdoc/>
    public bool IsDefined(Type attributeType, bool inherit)
    {
        return attributeType.IsAssignableFrom(typeof(AcceptsNullAttribute));
    }
}
