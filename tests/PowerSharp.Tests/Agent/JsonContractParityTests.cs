// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Animations;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.Charts;
using PowerSharp.DeckAsCode;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent;

/// <summary>
/// The contracts that JsonContractGenerator writes against those of the generator of the platform for the same types (T35.08.05). The types here have every feature that the library uses:
/// arguments, settable properties, converters, default values, conditions, names, lists and dictionaries.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-NFR-140")]
public sealed class JsonContractParityTests
{
    [TestMethod]
    public void Contracts_OfOperations_AreThoseOfThePlatform()
    {
        Compare(ParityOperationJsonContext.Default, ChartOperationJsonContext.Default, 30, typeof(AddChartOperation), typeof(SetAxisOperation), typeof(SetDataLabelsOperation));
        Compare(ParityOperationJsonContext.Default, AnimationOperationJsonContext.Default, 5, typeof(SetTransitionOperation), typeof(SetAnimationOperation));
    }

    [TestMethod]
    public void Contracts_WithOptions_AreThoseOfThePlatform()
    {
        Compare(ParityChartSpecJsonContext.Default, ChartSpecJsonContext.Default, 20, typeof(ChartSpec), typeof(ChartSpecData));
        Compare(ParityBuildReportJsonContext.Default, BuildReportJsonContext.Default, 8, typeof(BuildReportContract));
        Compare(ParityDeckAsCodeJsonContext.Default, DeckAsCodeJsonContext.Default, 20, typeof(DeckAsCodeContract), typeof(DeckDocumentContract), typeof(PageDocumentContract));
        Compare(ParityOperationLogJsonContext.Default, OperationLogJsonContext.Default, 3, typeof(OperationLogLine));
    }

    private static void Compare(JsonSerializerContext expected, JsonSerializerContext actual, int atLeast, params Type[] roots)
    {
        var open = new Queue<Type>(roots);
        var seen = new HashSet<Type>();
        while (open.TryDequeue(out Type? type))
        {
            if (seen.Add(type))
            {
                Assert.AreEqual(Describe(expected.Options.GetTypeInfo(type), open), Describe(actual.Options.GetTypeInfo(type), open), type.FullName);
            }
        }

        Assert.IsGreaterThanOrEqualTo(atLeast, seen.Count);
    }

    private static string Describe(JsonTypeInfo info, Queue<Type> open)
    {
        var text = new StringBuilder();
        _ = text.AppendLine(CultureInfo.InvariantCulture, $"{info.Kind} {info.UnmappedMemberHandling} {info.NumberHandling} {info.CreateObject is null} {info.ElementType} {info.KeyType}");
        if (info.Kind == JsonTypeInfoKind.None)
        {
            _ = text.AppendLine(info.Options.GetConverter(info.Type).GetType().ToString());
        }

        foreach (Type? part in new[] { info.ElementType, info.KeyType, Nullable.GetUnderlyingType(info.Type) })
        {
            if (part is not null)
            {
                open.Enqueue(part);
            }
        }

        foreach (JsonPropertyInfo property in info.Properties)
        {
            JsonParameterInfo? parameter = property.AssociatedParameter;
            if (property.Get is not null || property.Set is not null || parameter is not null)
            {
                open.Enqueue(property.PropertyType);
            }

            _ = text.AppendLine(
                CultureInfo.InvariantCulture,
                $"{property.Name} {property.DeclaringType} {property.PropertyType} {property.Order} {property.IsRequired} {property.IsGetNullable} {property.IsSetNullable} {property.Get is null} {property.Set is null} {property.ShouldSerialize is null} {property.CustomConverter?.GetType()} {property.AttributeProvider?.IsDefined(typeof(AcceptsNullAttribute), false) == true}");
            _ = parameter is null ? text : text.AppendLine(
                CultureInfo.InvariantCulture,
                $"  {parameter.Name} {parameter.ParameterType} {parameter.Position} {parameter.IsNullable} {parameter.IsMemberInitializer} {parameter.HasDefaultValue} {parameter.DefaultValue}");
        }

        return text.ToString();
    }
}

// The options are those of the contexts of the library with the same names.
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(AddChartOperation))]
[JsonSerializable(typeof(SetAxisOperation))]
[JsonSerializable(typeof(SetDataLabelsOperation))]
[JsonSerializable(typeof(SetTransitionOperation))]
[JsonSerializable(typeof(SetAnimationOperation))]
internal sealed partial class ParityOperationJsonContext : JsonSerializerContext;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, UseStringEnumConverter = true, GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(ChartSpec))]
[JsonSerializable(typeof(ChartSpecData))]
internal sealed partial class ParityChartSpecJsonContext : JsonSerializerContext;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Converters = [typeof(OverflowStepConverter)], GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(BuildReportContract))]
internal sealed partial class ParityBuildReportJsonContext : JsonSerializerContext;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, Converters = [typeof(CodePageKindConverter), typeof(CodeShapeKindConverter)], GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(DeckAsCodeContract))]
[JsonSerializable(typeof(DeckDocumentContract))]
[JsonSerializable(typeof(PageDocumentContract))]
internal sealed partial class ParityDeckAsCodeJsonContext : JsonSerializerContext;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false, MaxDepth = 128, GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(OperationLogLine))]
internal sealed partial class ParityOperationLogJsonContext : JsonSerializerContext;
