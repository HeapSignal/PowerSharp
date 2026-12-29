// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization.Metadata;
using PowerSharp.Serialization;

namespace PowerSharp.Rendering.Tests.Raster.Contracts;

/// <summary>Exports the schema of a contract as <c>tools/PowerSharp.SchemaGen</c> does: the converters of enumerations tell their names, which the exporter of the platform does not ask for.</summary>
internal static class ContractSchemas
{
    internal static JsonNode Export(JsonTypeInfo contract)
    {
        return contract.GetJsonSchemaAsNode(new JsonSchemaExporterOptions { TransformSchemaNode = AddNames });
    }

    private static JsonNode AddNames(JsonSchemaExporterContext context, JsonNode node)
    {
        Type type = Nullable.GetUnderlyingType(context.TypeInfo.Type) ?? context.TypeInfo.Type;
        return context.TypeInfo.Options.GetTypeInfo(type).Converter is IEnumNameConverter converter
            ? new JsonObject { ["enum"] = new JsonArray([.. converter.Names.Select(static name => JsonValue.Create(name))]) }
            : node;
    }
}
