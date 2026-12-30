// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.CodeAnalysis;

namespace PowerSharp.Analyzers.Contracts;

/// <summary>Finds the attributes of a contract by their names.</summary>
internal static class Attributes
{
    internal static AttributeData? Find(ISymbol symbol, string name)
    {
        return symbol.GetAttributes().FirstOrDefault(attribute => attribute.AttributeClass?.Name == name);
    }

    internal static INamedTypeSymbol? GetConverter(ISymbol symbol)
    {
        return GetArgument(Find(symbol, "JsonConverterAttribute")) as INamedTypeSymbol;
    }

    /// <summary>Gets the value of the only argument of an attribute.</summary>
    internal static object? GetArgument(AttributeData? attribute)
    {
        return attribute is { ConstructorArguments.Length: 1 } ? attribute.ConstructorArguments[0].Value : null;
    }
}
