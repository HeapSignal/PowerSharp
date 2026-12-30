// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Serialization;
using PowerSharp.Serialization;

namespace PowerSharp.AgentInterface.Operations.Deck;

/// <summary>The serialization metadata of the deck operations.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonContract(typeof(SetPropertiesOperation))]
[JsonContract(typeof(SetSlideSizeOperation))]
[JsonContract(typeof(ResizeSlidesOperation))]
[JsonContract(typeof(SetFirstSlideNumberOperation))]
[JsonContract(typeof(SetPresentationSettingsOperation))]
[JsonContract(typeof(CustomPropertyType))]
[JsonContract(typeof(LengthJson))]
internal sealed partial class DeckOperationJsonContext : JsonContractContext;
