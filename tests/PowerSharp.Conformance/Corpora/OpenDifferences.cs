// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Corpora;

/// <summary>
/// The differences of the round trips that are known and open (T22.26.02, T23.25.02): <c>open-differences.json</c> has their number for each file. More of them, or any in a file that is not in the list, fail the
/// test; as many or fewer leave it inconclusive, so that no file with a difference counts as passed. When a repair makes a number smaller, the smaller one goes into the list.
/// </summary>
internal static class OpenDifferences
{
    private static readonly Lazy<Dictionary<string, Dictionary<string, int>>> s_open = new(static () =>
    {
        using Stream stream = typeof(OpenDifferences).Assembly.GetManifestResourceStream("open-differences.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, int>>>(stream)!;
    });

    /// <summary>Checks the differences of a file.</summary>
    /// <param name="suite">The name of the list.</param>
    /// <param name="id">The manifest ID of the file.</param>
    /// <param name="differences">What differs.</param>
    public static void Check(string suite, string id, IReadOnlyCollection<object> differences)
    {
        int known = s_open.Value[suite].GetValueOrDefault(id);
        string text = $"{id}: {differences.Count} differences, {known} known:\n" + string.Join('\n', differences.Take(30));
        Assert.IsLessThanOrEqualTo(known, differences.Count, text);
        if (differences.Count > 0)
        {
            Assert.Inconclusive("Known and open: " + text);
        }
    }
}
