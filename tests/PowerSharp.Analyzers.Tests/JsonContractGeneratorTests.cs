// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using PowerSharp.Analyzers.Contracts;

namespace PowerSharp.Analyzers.Tests;

/// <summary>What JsonContractGenerator writes, and that it refuses what it does not know. JsonContractParityTests of PowerSharp.Tests compares the contracts themselves with those of the platform.</summary>
[TestClass]
[TestCategory("Unit")]
public sealed class JsonContractGeneratorTests
{
    private const string Declarations = """
        #nullable enable
        using System.Collections.Generic;
        using System.Text.Json.Serialization;
        using PowerSharp.Serialization;

        namespace PowerSharp.Serialization
        {
            [System.AttributeUsage(System.AttributeTargets.Class, AllowMultiple = true)]
            internal sealed class JsonContractAttribute(System.Type type) : System.Attribute { public System.Type Type { get; } = type; }
            internal abstract class JsonContractContext { }
        }

        """;

    [TestMethod]
    public void Type_IsReachedFromTwoContexts_HasOneContract()
    {
        Dictionary<string, string> files = Generate("""
            namespace PowerSharp.Sample
            {
                internal sealed record Part { public required string Name { get; init; } public int? Count { get; init; } }
                internal sealed record Whole(IReadOnlyList<Part> Parts);
                [JsonContract(typeof(Part))] internal sealed partial class FirstJsonContext : JsonContractContext;
                [JsonContract(typeof(Whole))] internal sealed partial class SecondJsonContext : JsonContractContext;
            }
            """);
        string contracts = files["JsonContracts.g.cs"];
        Assert.HasCount(2, contracts.Split("class PartJsonContract"));
        Assert.HasCount(2, contracts.Split("class WholeJsonContract"));
        Assert.Contains("members.Add<string>(\"Name\", (global::PowerSharp.Serialization.ContractMemberFlags)31);", contracts);
        Assert.Contains("members.Add<int?>(\"Count\", (global::PowerSharp.Serialization.ContractMemberFlags)35);", contracts);
        Assert.Contains("new global::PowerSharp.Sample.PartJsonContract()", files["FirstJsonContext.g.cs"]);
        Assert.Contains("new global::PowerSharp.Sample.PartJsonContract()", files["SecondJsonContext.g.cs"]);
        Assert.DoesNotContain("#error", string.Concat(files.Values));
    }

    [TestMethod]
    [DataRow("public int[] Values { get; init; } = [];", DisplayName = "array")]
    [DataRow("[JsonPropertyOrder(2)] public int Value { get; init; }", DisplayName = "order")]
    [DataRow("[JsonInclude] internal int Value { get; init; }", DisplayName = "include")]
    [DataRow("[JsonNumberHandling(JsonNumberHandling.WriteAsString)] public int Value { get; init; }", DisplayName = "numbers")]
    public void Member_IsNotKnown_StopsTheCompiler(string member)
    {
        Dictionary<string, string> files = Generate($$"""
            namespace PowerSharp.Sample
            {
                internal sealed class Part { {{member}} }
                [JsonContract(typeof(Part))] internal sealed partial class PartJsonContext : JsonContractContext;
            }
            """);
        Assert.Contains("#error JsonContractGenerator", string.Concat(files.Values));
    }

    private static Dictionary<string, string> Generate(string source)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(Declarations + source, new CSharpParseOptions(LanguageVersion.Latest));
        ImmutableArray<MetadataReference> references =
        [
            .. new[] { typeof(object).Assembly.Location, typeof(JsonSerializer).Assembly.Location, Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "System.Runtime.dll") }
                .Select(static path => MetadataReference.CreateFromFile(path)),
        ];
        var compilation = CSharpCompilation.Create("Sample", [tree], references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.IsEmpty(compilation.GetDiagnostics().Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error && diagnostic.Id is not ("CS0534" or "CS0246")));
        GeneratorDriverRunResult result = CSharpGeneratorDriver.Create(new JsonContractGenerator()).RunGenerators(compilation).GetRunResult();
        return result.Results.Single().GeneratedSources.ToDictionary(static file => file.HintName, static file => file.SourceText.ToString());
    }
}
