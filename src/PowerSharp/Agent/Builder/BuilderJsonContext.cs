// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Serialization;
using PowerSharp.Serialization;

namespace PowerSharp.AgentInterface.Builder;

/// <summary>The source-generated JSON contract of <see cref="DeckOutline"/>: camelCase, unknown members refused, nulls left out.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    MaxDepth = 64)]
[JsonContract(typeof(DeckOutline))]
internal sealed partial class BuilderJsonContext : JsonContractContext;
