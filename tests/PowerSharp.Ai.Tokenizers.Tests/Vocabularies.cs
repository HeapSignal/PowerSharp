// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Ai.Tokenizers.Tests;

/// <summary>The published vocabularies of the suite <c>token-vocabularies</c>, and the samples of <c>corpus/tokens</c> with the counts recorded for them.</summary>
internal static class Vocabularies
{
    private const string Suite = "token-vocabularies";
    private static readonly Lazy<ExternalSuites> s_suites = new(static () => ExternalSuites.Open(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory)));
    private static readonly ConcurrentDictionary<TokenEncoding, BpeTokenEstimator> s_estimators = new();

    internal static string NameOf(TokenEncoding encoding)
    {
        return encoding switch
        {
            TokenEncoding.R50kBase => "r50k_base",
            TokenEncoding.Cl100kBase => "cl100k_base",
            _ => "o200k_base",
        };
    }

    /// <summary>Reads the file of a vocabulary; without it the test ends as inconclusive.</summary>
    internal static byte[] Read(TokenEncoding encoding)
    {
        if (!s_suites.Value.AreCached(Suite))
        {
            Assert.Inconclusive($"The vocabularies are not in the cache; fetch them with: {ExternalSuites.FetchCommand} -- --only {Suite}");
        }

        return s_suites.Value.Read(Suite, NameOf(encoding) + ".tiktoken");
    }

    internal static BpeTokenEstimator Estimator(TokenEncoding encoding)
    {
        return s_estimators.GetOrAdd(encoding, static encoding => BpeTokenEstimator.Load(encoding, Read(encoding)));
    }

    /// <summary>Reads the token corpus: each file with its script, its samples and the recorded counts by the name of the tokenizer.</summary>
    internal static IEnumerable<CorpusFile> Corpus()
    {
        string corpus = Path.Combine(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory), "corpus", "tokens");
        foreach (string path in Directory.EnumerateFiles(corpus, "*.txt", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            using var sidecar = JsonDocument.Parse(File.ReadAllBytes(Path.ChangeExtension(path, ".json")));
            JsonElement root = sidecar.RootElement;
            yield return new CorpusFile(
                Path.GetRelativePath(corpus, path).Replace('\\', '/'),
                root.GetProperty("script").GetString()!,
                File.ReadAllText(path).ReplaceLineEndings("\n")[..^1].Split("\n%%\n"),
                root.GetProperty("counts").EnumerateObject().ToDictionary(static counts => counts.Name, static counts => counts.Value.EnumerateArray().Select(static count => count.GetInt32()).ToArray()));
        }
    }

    internal sealed record CorpusFile(string Name, string Script, string[] Samples, IReadOnlyDictionary<string, int[]> Counts);
}
