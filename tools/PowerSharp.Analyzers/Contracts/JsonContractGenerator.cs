// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace PowerSharp.Analyzers.Contracts;

/// <summary>
/// Writes the JSON contracts of the contexts that derive from <c>PowerSharp.Serialization.JsonContractContext</c> (T35.08.05, NFR-NFR-140). The contracts are the same as those of the
/// generator of the platform; the code is about a fifth, because a property is one call and the contract of a type is shared by all the contexts of the assembly.
/// </summary>
/// <remarks>
/// It reads the attributes of System.Text.Json that the library uses. What it does not know is an error in the code that it writes, so that no contract is wrong without notice; such a context
/// stays with the generator of the platform. tests/PowerSharp.Tests compares the contracts of both generators.
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class JsonContractGenerator : IIncrementalGenerator
{
    private const string AttributeName = "PowerSharp.Serialization.JsonContractAttribute";

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<GeneratedContext> contexts = context.SyntaxProvider.ForAttributeWithMetadataName(
            AttributeName,
            static (_, _) => true,
            static (source, token) => new ContextWriter((INamedTypeSymbol)source.TargetSymbol, source.Attributes, token).Write());
        context.RegisterSourceOutput(contexts, static (output, generated) => output.AddSource(generated.Name + ".g.cs", SourceText.From(generated.Text, Encoding.UTF8)));
        context.RegisterSourceOutput(contexts.Collect(), static (output, all) => WriteContracts(output, all));
    }

    private static void WriteContracts(SourceProductionContext output, ImmutableArray<GeneratedContext> contexts)
    {
        var contracts = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> contract in contexts.SelectMany(static context => context.Contracts))
        {
            contracts[contract.Key] = contract.Value;
        }

        if (contracts.Count > 0)
        {
            output.AddSource("JsonContracts.g.cs", SourceText.From(ContextWriter.Header + string.Concat(contracts.Values), Encoding.UTF8));
        }
    }
}

/// <summary>The code of one context and of the contracts that it needs. Two are equal when their code is, so that the compiler does not write it again.</summary>
internal sealed class GeneratedContext : IEquatable<GeneratedContext>
{
    public GeneratedContext(string name, string text, ImmutableArray<KeyValuePair<string, string>> contracts)
    {
        Name = name;
        Text = text;
        Contracts = contracts;
    }

    public string Name { get; }

    public string Text { get; }

    public ImmutableArray<KeyValuePair<string, string>> Contracts { get; }

    public bool Equals(GeneratedContext? other)
    {
        return other is not null && Name == other.Name && Text == other.Text && Contracts.SequenceEqual(other.Contracts);
    }

    public override bool Equals(object? obj)
    {
        return Equals(obj as GeneratedContext);
    }

    public override int GetHashCode()
    {
        return StringComparer.Ordinal.GetHashCode(Text);
    }
}
