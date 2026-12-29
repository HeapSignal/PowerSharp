// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;

namespace PowerSharp.Eng.Release;

/// <summary>What the provenance of a release must say.</summary>
/// <param name="Repository">The owner and name of the repository.</param>
/// <param name="Commit">The commit that was built, or <see langword="null"/> to accept each.</param>
internal sealed record ProvenanceExpectation(string Repository, string? Commit);

/// <summary>
/// The SLSA provenance of release files (T36.22.02, NFR-TST-009, NFR-NFR-201). <c>gh attestation verify</c> checks the signature and the identity
/// behind it; this class checks what the signed statement says: the file is a subject of it, a workflow of this repository on a computer of
/// the CI host built it (Build Level 2), and from the commit of the release.
/// </summary>
internal static class ReleaseProvenance
{
    public const string PredicateType = "https://slsa.dev/provenance/v1";

    /// <summary>The arguments of <c>gh</c> that verify the attestations of a file and write them as JSON.</summary>
    /// <param name="file">The file.</param>
    /// <param name="repository">The owner and name of the repository.</param>
    /// <param name="bundle">The bundle with the attestations, or <see langword="null"/> to ask the CI host for them.</param>
    public static IReadOnlyList<string> Arguments(string file, string repository, string? bundle)
    {
        return ["attestation", "verify", file, "--repo", repository, "--predicate-type", PredicateType, "--format", "json", .. bundle is null ? Array.Empty<string>() : ["--bundle", bundle]];
    }

    /// <summary>Why none of the verified attestations covers the file, or <see langword="null"/> when one does.</summary>
    /// <param name="json">What <c>gh attestation verify --format json</c> wrote.</param>
    /// <param name="sha256">The checksum of the file.</param>
    /// <param name="expected">What the statement must say.</param>
    public static string? Problem(string json, string sha256, ProvenanceExpectation expected)
    {
        using var document = JsonDocument.Parse(json);
        string? problem = null;
        foreach (JsonElement attestation in document.RootElement.EnumerateArray())
        {
            JsonElement result = attestation.GetProperty("verificationResult");
            problem = ProblemOf(result.GetProperty("statement"), Text(result, "signature", "certificate", "runnerEnvironment"), Text(result, "signature", "certificate", "sourceRepositoryDigest"), sha256, expected);
            if (problem is null)
            {
                return null;
            }
        }

        return problem ?? "it has no attestation";
    }

    private static string? ProblemOf(JsonElement statement, string? runner, string? commit, string sha256, ProvenanceExpectation expected)
    {
        if (Text(statement, "predicateType") != PredicateType)
        {
            return $"the attestation is no SLSA provenance but '{Text(statement, "predicateType")}'";
        }

        if (!statement.GetProperty("subject").EnumerateArray().Any(subject => Text(subject, "digest", "sha256") == sha256))
        {
            return "no subject of the attestation has the checksum of the file";
        }

        string builder = Text(statement, "predicate", "runDetails", "builder", "id") ?? string.Empty;
        return !builder.StartsWith($"https://github.com/{expected.Repository}/.github/workflows/", StringComparison.OrdinalIgnoreCase) ? $"the builder is '{builder}' and no workflow of {expected.Repository}"
            : runner != "github-hosted" ? $"it was built on a '{runner ?? "unknown"}' runner, which is below Build Level 2"
            : expected.Commit is not null && commit != expected.Commit ? $"it was built from commit '{commit}' and not from {expected.Commit}"
            : null;
    }

    private static string? Text(JsonElement element, params ReadOnlySpan<string> path)
    {
        foreach (string name in path)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element))
            {
                return null;
            }
        }

        return element.ValueKind == JsonValueKind.String ? element.GetString() : null;
    }
}
