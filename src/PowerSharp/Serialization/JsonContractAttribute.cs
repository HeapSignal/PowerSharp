// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Serialization;

/// <summary>
/// Names a type that a <see cref="JsonContractContext"/> reads and writes, as <c>JsonSerializable</c> does for the generator of the platform. The generator <c>JsonContractGenerator</c> of
/// tools/PowerSharp.Analyzers writes the contract of the type and of every type that it leads to.
/// </summary>
/// <param name="type">The type.</param>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
internal sealed class JsonContractAttribute(Type type) : Attribute
{
    /// <summary>Gets the type.</summary>
    public Type Type { get; } = type;
}
