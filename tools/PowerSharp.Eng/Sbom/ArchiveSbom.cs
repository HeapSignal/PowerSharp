// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PowerSharp.Eng.Sbom;

/// <summary>
/// The two SBOMs of an archive of the release (FR-PLT-044, FR-AGT-367): the SPDX document of its build and the CycloneDX document derived from
/// it. For the agent server both also get the npm packages of the web app, whose build writes a CycloneDX document of its own
/// (apps/web/scripts/write-sbom.mjs).
/// </summary>
internal static class ArchiveSbom
{
    /// <summary>Returns both documents. The same inputs give the same bytes.</summary>
    /// <param name="spdx">The SPDX 2.2 document of the build.</param>
    /// <param name="npm">The CycloneDX document of the web app, or <see langword="null"/> for a program without one.</param>
    /// <param name="packageFolder">The NuGet packages folder with the licenses, or <see langword="null"/>.</param>
    public static (byte[] Spdx, byte[] CycloneDx) Create(byte[] spdx, byte[]? npm, string? packageFolder)
    {
        byte[] cycloneDx;
        using (var document = JsonDocument.Parse(spdx))
        {
            cycloneDx = new SpdxToCycloneDx(packageFolder).Convert(document.RootElement, nuspec: null, packageSha256: null);
        }

        if (npm is null)
        {
            return (spdx, cycloneDx);
        }

        JsonObject app = JsonNode.Parse(npm)!.AsObject();
        return (Write(IntoSpdx(JsonNode.Parse(spdx)!.AsObject(), app)), Write(IntoCycloneDx(JsonNode.Parse(cycloneDx)!.AsObject(), app)));
    }

    private static JsonObject IntoCycloneDx(JsonObject target, JsonObject app)
    {
        JsonObject root = app["metadata"]!["component"]!.AsObject();
        JsonArray components = target["components"]!.AsArray();
        components.Add(root.DeepClone());
        foreach (JsonNode? component in app["components"]!.AsArray())
        {
            components.Add(component!.DeepClone());
        }

        JsonArray dependencies = target["dependencies"]!.AsArray();
        string program = (string)target["metadata"]!["component"]!["bom-ref"]!;
        dependencies.First(node => (string)node!["ref"]! == program)!["dependsOn"]!.AsArray().Add((string)root["bom-ref"]!);
        foreach (JsonNode? dependency in app["dependencies"]!.AsArray())
        {
            dependencies.Add(dependency!.DeepClone());
        }

        return target;
    }

    private static JsonObject IntoSpdx(JsonObject target, JsonObject app)
    {
        JsonArray packages = target["packages"]!.AsArray();
        JsonArray relationships = target["relationships"]!.AsArray();
        string program = (string)target["documentDescribes"]!.AsArray()[0]!;
        Dictionary<string, string> ids = new(StringComparer.Ordinal);
        foreach (JsonNode? node in app["components"]!.AsArray().Prepend(app["metadata"]!["component"]))
        {
            JsonObject component = node!.AsObject();
            string purl = (string)component["purl"]!;
            string id = "SPDXRef-Npm-" + (ids.Count + 1).ToString(CultureInfo.InvariantCulture);
            ids.Add((string)component["bom-ref"]!, id);
            string name = component["group"] is { } group ? (string)group! + "/" + (string)component["name"]! : (string)component["name"]!;
            packages.Add((JsonNode)new JsonObject
            {
                ["name"] = name,
                ["SPDXID"] = id,
                ["downloadLocation"] = "NOASSERTION",
                ["filesAnalyzed"] = false,
                ["licenseConcluded"] = "NOASSERTION",
                ["licenseDeclared"] = License(component) ?? "NOASSERTION",
                ["copyrightText"] = "NOASSERTION",
                ["versionInfo"] = (string)component["version"]!,
                ["externalRefs"] = new JsonArray((JsonNode)new JsonObject { ["referenceCategory"] = "PACKAGE-MANAGER", ["referenceType"] = "purl", ["referenceLocator"] = purl }),
                ["supplier"] = "NOASSERTION",
            });
        }

        relationships.Add((JsonNode)DependsOn(program, "SPDXRef-Npm-1"));
        foreach (JsonNode? dependency in app["dependencies"]!.AsArray())
        {
            foreach (JsonNode? on in dependency!["dependsOn"]!.AsArray())
            {
                relationships.Add((JsonNode)DependsOn(ids[(string)dependency["ref"]!], ids[(string)on!]));
            }
        }

        return target;
    }

    private static JsonObject DependsOn(string from, string to)
    {
        return new() { ["relationshipType"] = "DEPENDS_ON", ["relatedSpdxElement"] = to, ["spdxElementId"] = from };
    }

    private static string? License(JsonObject component)
    {
        JsonNode? license = component["licenses"]?.AsArray().FirstOrDefault();
        return (string?)(license?["expression"] ?? license?["license"]?["id"]);
    }

    private static byte[] Write(JsonObject document)
    {
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream, new JsonWriterOptions { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            document.WriteTo(writer);
        }

        return stream.ToArray();
    }
}
