// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.Eng.Dependencies;

namespace PowerSharp.Eng.Sbom;

/// <summary>The names that an SBOM of a release may contain.</summary>
/// <param name="NuGet">The NuGet packages and frameworks (eng/dependency-allowlist.json).</param>
/// <param name="Npm">The npm packages that ship to a browser (apps/web/policy/allowlist.json).</param>
internal sealed record SbomAllowList(AllowList NuGet, IReadOnlySet<string> Npm)
{
    /// <summary>The roots of the production packages of apps/web/policy/allowlist.json and what they need.</summary>
    public static IReadOnlySet<string> ReadNpm(string json)
    {
        using var document = JsonDocument.Parse(json);
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (JsonProperty root in document.RootElement.GetProperty("production").GetProperty("roots").EnumerateObject())
        {
            names.Add(root.Name);
            if (root.Value.TryGetProperty("closure", out JsonElement closure))
            {
                names.UnionWith(closure.EnumerateArray().Select(static name => name.GetString()!));
            }
        }

        return names;
    }
}

/// <summary>
/// Checks an SBOM of a release (T36.22.01, NFR-TST-008): it fits its schema (SPDX 2.2 or CycloneDX 1.6) and names no component outside the
/// allow-lists. The crates of the native core come with a list of their own, which <c>cargo deny</c> checks (native/deny.toml).
/// </summary>
internal static partial class SbomCheck
{
    /// <summary>What is wrong with the document; nothing when it is in order.</summary>
    public static IReadOnlyList<string> Check(JsonElement document, SbomAllowList allowed)
    {
        bool cycloneDx = document.TryGetProperty("bomFormat", out _);
        if (!cycloneDx && !document.TryGetProperty("spdxVersion", out _))
        {
            return ["is neither SPDX nor CycloneDX"];
        }

        List<string> findings = [.. SbomSchemas.Validate(cycloneDx ? SbomSchemas.CycloneDx16 : SbomSchemas.Spdx22, document).Select(static violation => "does not fit its schema: " + violation)];
        if (findings.Count > 0)
        {
            return findings;
        }

        foreach (string purl in (cycloneDx ? CycloneDxComponents(document) : SpdxPackages(document)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            Match match = PackageUrl().Match(purl);
            string name = Uri.UnescapeDataString(match.Groups["name"].Value);
            bool known = match.Groups["type"].Value switch
            {
                "nuget" => IsAllowed(name, allowed.NuGet),
                "npm" => name == "powersharp-web" || allowed.Npm.Contains(name),
                "cargo" => true,
                _ => false,
            };
            if (!known)
            {
                findings.Add($"has the component {purl}, which is on no allow-list");
            }
        }

        return findings;
    }

    /// <summary>Whether a NuGet package may be in a release: one of PowerSharp, one of the allow-list, or the part of an allowed framework for one platform.</summary>
    private static bool IsAllowed(string id, AllowList allowList)
    {
        if (id == "PowerSharp" || id.StartsWith("PowerSharp.", StringComparison.Ordinal))
        {
            return true;
        }

        if (allowList.Find(AllowListKind.Package, id) is not null)
        {
            return true;
        }

        // The runtime of a program without an installed one: Microsoft.NETCore.App.Runtime.NativeAOT.linux-x64, Microsoft.AspNetCore.App.Runtime.linux-x64.
        int part = id.IndexOf(".Runtime.", StringComparison.OrdinalIgnoreCase);
        return (part > 0 && allowList.Find(AllowListKind.Framework, id[..part]) is not null) || Compiler().IsMatch(id);
    }

    private static IEnumerable<string> CycloneDxComponents(JsonElement document)
    {
        List<JsonElement> components = document.TryGetProperty("components", out JsonElement list) ? [.. list.EnumerateArray()] : [];
        foreach (JsonElement component in components)
        {
            yield return component.TryGetProperty("purl", out JsonElement purl) ? purl.GetString()! : "without a package URL: " + component.GetProperty("name").GetString();
        }
    }

    // The package that the document describes is the release itself: the SBOM tool gives it a SWID tag or nothing. Everything else that ships is of a package manager.
    private static IEnumerable<string> SpdxPackages(JsonElement document)
    {
        HashSet<string> described = document.TryGetProperty("documentDescribes", out JsonElement ids) ? [.. ids.EnumerateArray().Select(static id => id.GetString()!)] : [];
        foreach (JsonElement package in document.GetProperty("packages").EnumerateArray().Where(package => !described.Contains(package.GetProperty("SPDXID").GetString()!)))
        {
            string? purl = package.TryGetProperty("externalRefs", out JsonElement references)
                ? references.EnumerateArray().Where(static reference => reference.GetProperty("referenceType").GetString() == "purl").Select(static reference => reference.GetProperty("referenceLocator").GetString()).FirstOrDefault()
                : null;
            yield return purl ?? "without a package URL: " + package.GetProperty("name").GetString();
        }
    }

    [GeneratedRegex(@"^pkg:(?<type>[a-z]+)/(?<name>[^@?#]+)")]
    private static partial Regex PackageUrl();

    // The NativeAOT compiler with the runtime that it links in: runtime.linux-x64.Microsoft.DotNet.ILCompiler.
    [GeneratedRegex(@"^(runtime\.[a-z0-9.-]+\.)?Microsoft\.DotNet\.ILCompiler$", RegexOptions.IgnoreCase)]
    private static partial Regex Compiler();
}
