// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.Conformance.PowerPoint;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Testing.Harness;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Charts;

/// <summary>
/// Compares edits of chart data with the same edits made by a person in PowerPoint (TR-CHM-015, TR-CHM-016). A scenario of a manifest has a <c>reference</c>: null while nobody recorded it, else
/// <c>corpus</c>, the ID of a ZIP archive of the corpus store, and <c>before</c> and <c>after</c>, the decks in it before and after the edit. The edit is applied to the deck before it, and
/// the result is compared with the one after it.
/// </summary>
internal static class PowerPointEdits
{
    /// <summary>Compares every recorded scenario of a manifest, or ends the test inconclusive when there is none.</summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="isWholeChart">Whether the whole markup of the chart is compared, and not only its caches. The cells always are.</param>
    /// <param name="edit">Applies the edit of a scenario to a deck and gives the saved result.</param>
    /// <param name="context">Gets the scenarios that are not recorded.</param>
    public static void AssertRecorded(JsonElement manifest, bool isWholeChart, Func<string, byte[], byte[]> edit, TestContext context)
    {
        JsonElement[] scenarios = [.. manifest.GetProperty("scenarios").EnumerateArray()];
        JsonElement[] recorded = [.. scenarios.Where(IsRecorded)];
        string open = $"PowerPoint's files are recorded for {recorded.Length} of {scenarios.Length} scenarios; without: {string.Join(", ", scenarios.Except(recorded).Select(NameOf))}";
        context.WriteLine(open);
        if (recorded.Length == 0)
        {
            Assert.Inconclusive(open);
        }

        IReadOnlyList<string> faults = Compare(manifest, isWholeChart, edit, ReadEntry);
        Assert.IsEmpty(faults, string.Join('\n', faults));
    }

    /// <summary>Compares the recorded scenarios.</summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="isWholeChart">Whether the whole markup of the chart is compared.</param>
    /// <param name="edit">Applies the edit of a scenario to a deck and gives the saved result.</param>
    /// <param name="read">Gives a deck by the ID of the archive and its name.</param>
    /// <returns>The differences that the manifest does not accept, and what it accepts without need.</returns>
    public static IReadOnlyList<string> Compare(JsonElement manifest, bool isWholeChart, Func<string, byte[], byte[]> edit, Func<string, string, byte[]> read)
    {
        AcceptedDifference[] accepted = [.. manifest.GetProperty("acceptedDifferences").EnumerateArray().Select(AcceptedDifference.Read)];
        var used = new HashSet<AcceptedDifference>();
        var faults = new List<string>();
        foreach (JsonElement scenario in manifest.GetProperty("scenarios").EnumerateArray().Where(IsRecorded))
        {
            string name = NameOf(scenario);
            JsonElement reference = scenario.GetProperty("reference");
            byte[] expected = read(reference.GetProperty("corpus").GetString()!, reference.GetProperty("after").GetString()!);
            byte[] actual = edit(name, read(reference.GetProperty("corpus").GetString()!, reference.GetProperty("before").GetString()!));
            foreach ((string path, string text) in FindDifferences(expected, actual, isWholeChart))
            {
                AcceptedDifference[] rules = [.. accepted.Where(rule => rule.IsFor(name, path, text))];
                used.UnionWith(rules);
                if (rules.Length == 0)
                {
                    faults.Add(name + ": " + text);
                }
            }
        }

        // A rule for a scenario that is not recorded yet cannot be judged.
        string[] recorded = [.. manifest.GetProperty("scenarios").EnumerateArray().Where(IsRecorded).Select(NameOf)];
        faults.AddRange(accepted.Except(used).Where(rule => rule.Scenario is null ? recorded.Length > 0 : recorded.Contains(rule.Scenario)).Select(static rule => $"The manifest accepts {rule.Path}{(rule.Scenario is null ? string.Empty : " in " + rule.Scenario)}, and nothing differs there"));
        return faults;
    }

    /// <summary>Writes the deck that a person edits in PowerPoint, when a folder is wanted (<see cref="PowerPointDecks"/>).</summary>
    public static void WriteBefore(string suite, string scenario, byte[] before)
    {
        PowerPointDecks.Write(suite, scenario + ".before.pptx", before);
    }

    private static IEnumerable<(string Path, string Text)> FindDifferences(byte[] expected, byte[] actual, bool isWholeChart)
    {
        if (isWholeChart)
        {
            XmlDiffResult result = XmlSemanticDiff.Compare(ChartScenarios.ReadChart(expected).ToString(), ChartScenarios.ReadChart(actual).ToString(), new XmlDiffOptions(PptxNormalizations.Profile, int.MaxValue));
            foreach (XmlDifference difference in result.Failures.Where(static one => !ChartEqualForms.IsEqual(new RoundTripFinding("PSH-RT-004", "/ppt/charts/chart1.xml", one.Path, one.Kind.ToString(), one.Expected, one.Actual, null))))
            {
                yield return (difference.Path, difference.ToString());
            }
        }
        else
        {
            foreach ((string, string) difference in FindDifferences("caches", [.. ChartScenarios.Caches(ChartScenarios.ReadChart(expected))], [.. ChartScenarios.Caches(ChartScenarios.ReadChart(actual))]))
            {
                yield return difference;
            }
        }

        foreach ((string, string) difference in FindDifferences("cells", ReadCells(expected), ReadCells(actual)))
        {
            yield return difference;
        }
    }

    private static IEnumerable<(string Path, string Text)> FindDifferences(string what, string[] expected, string[] actual)
    {
        for (int i = 0; i < Math.Max(expected.Length, actual.Length); i++)
        {
            string left = expected.ElementAtOrDefault(i) ?? "nothing";
            string right = actual.ElementAtOrDefault(i) ?? "nothing";
            if (left != right)
            {
                string path = $"{what}/{i + 1}";
                yield return (path, $"{path}: expected {left}, actual {right}");
            }
        }
    }

    private static string[] ReadCells(byte[] deck)
    {
        using var presentation = Presentation.Load(new MemoryStream(deck));
        return ChartScenarios.ChartOf(presentation).Data.HasWorkbook ? [.. ChartScenarios.Cells(presentation)] : [];
    }

    private static bool IsRecorded(JsonElement scenario)
    {
        return scenario.GetProperty("reference").ValueKind == JsonValueKind.Object;
    }

    private static string NameOf(JsonElement scenario)
    {
        return scenario.GetProperty("name").GetString()!;
    }

    private static byte[] ReadEntry(string corpus, string name)
    {
        PowerSharp.Testing.Corpus.CorpusFile file = CorpusApi.Default.Get(corpus);
        if (!file.IsCached)
        {
            Assert.Inconclusive($"The corpus cache has no {corpus}; fetch it from the corpus store.");
        }

        using var archive = new ZipArchive(new MemoryStream(file.ReadAllBytes()), ZipArchiveMode.Read);
        using Stream entry = (archive.GetEntry(name) ?? throw new AssertFailedException($"{corpus} has no {name}.")).Open();
        using var content = new MemoryStream();
        entry.CopyTo(content);
        return content.ToArray();
    }

    /// <summary>A difference that the manifest accepts.</summary>
    /// <param name="Scenario">The scenario, or null for all.</param>
    /// <param name="Path">The place in the chart part, <c>caches/n</c> or <c>cells/n</c>; an asterisk stands for any characters.</param>
    /// <param name="Difference">What the comparison says after the place, or null for any difference there.</param>
    private sealed record AcceptedDifference(string? Scenario, string Path, string? Difference)
    {
        public static AcceptedDifference Read(JsonElement rule)
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(rule.GetProperty("reason").GetString()), "An accepted difference has a reason.");
            return new AcceptedDifference(Text("scenario"), rule.GetProperty("path").GetString()!, Text("difference"));

            string? Text(string name)
            {
                return rule.TryGetProperty(name, out JsonElement value) ? value.GetString() : null;
            }
        }

        public bool IsFor(string scenario, string path, string text)
        {
            return (Scenario is null || Scenario == scenario) && (Difference is null || text == path + ": " + Difference) && Regex.IsMatch(path, "^" + Regex.Escape(Path).Replace("\\*", ".*", StringComparison.Ordinal) + "$", RegexOptions.CultureInvariant);
        }
    }
}
