// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Charts.Axes;
using PowerSharp.Rendering.Tests.Visual;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;
using AxisScale = PowerSharp.Rendering.Charts.Axes.AxisScale;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

/// <summary>Compares the scales with those that PowerPoint gave the same charts (TR-CHR-020). The head of the table describes it.</summary>
[TestClass]
public sealed class AxisScalingCorpusTests
{
    private const string Table = "tests/PowerSharp.Rendering.Tests/Charts/Axes/axis-scaling-powerpoint.tsv";
    private const string Cases = "corpus/charts/axis-scaling/cases.json";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("fit")]
    [DataRow("check")]
    public void The_scales_are_those_of_PowerPoint(string part)
    {
        SortedDictionary<string, (int Hits, int Count)> rates = new(StringComparer.Ordinal);
        List<string> misses = [];
        foreach (string line in File.ReadLines(RepositoryFiles.Path(Table)))
        {
            string[] cells = line.Split('\t');
            if (cells[0] != part)
            {
                continue;
            }

            string actual = cells[1] == "date" ? DateScale(cells) : ValueScale(cells);
            bool isHit = Matches(cells[7], actual);
            (int hits, int count) = rates.GetValueOrDefault(cells[2]);
            rates[cells[2]] = (hits + (isHit ? 1 : 0), count + 1);
            if (!isHit)
            {
                misses.Add($"{string.Join(" | ", cells)} | but {actual}");
            }
        }

        int all = rates.Values.Sum(rate => rate.Count);
        int matched = rates.Values.Sum(rate => rate.Hits);
        TestContext.WriteLine($"{part}: {matched} of {all}; {string.Join(", ", rates.Select(rate => $"{rate.Key} {rate.Value.Hits}/{rate.Value.Count}"))}");
        misses.ForEach(TestContext.WriteLine);
        Assert.IsGreaterThan(500, all);
        Assert.IsGreaterThanOrEqualTo(0.95, (double)matched / all, string.Join('\n', misses));
    }

    // Axes of 138 pt with labels of 10 pt: twelve lines of 11.499 pt, the height of the font, fit into them, and twelve of 11.5 pt, which PowerPoint for macOS counts with, do not (README.md there).
    private static readonly string[] s_hairlines =
    [
        "column-0 value: 0 to 1E-05 by 1E-06, not 0 to 1E-05 by 2E-06",
        "column-30 value: 0 to 10000000 by 1000000, not 0 to 10000000 by 2000000",
        "column-90 value: -1E-05 to 0 by 1E-06, not -1E-05 to 0 by 2E-06",
        "percent-252 value: 0 to 1 by 0.1, not 0 to 1 by 0.2",
        "percent-261 value: -1 to 0 by 0.1, not -1 to 0 by 0.2",
        "percent-270 value: -1 to 1 by 0.2, not -1 to 1 by 0.5",
    ];

    // The charts of corpus/charts/axis-scaling, laid out whole and compared with the axes in the PDF files of PowerPoint for macOS (corpus/charts/axis-scaling/README.md).
    [TestMethod]
    [Requirement("TR-CHR-020")]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void The_scales_of_the_decks_are_those_of_PowerPoint_for_macOS()
    {
        using var cases = JsonDocument.Parse(File.ReadAllBytes(RepositoryFiles.Path(Cases)));
        using var archive = new ZipArchive(new MemoryStream(PowerPointRenders.File("axis-scaling").ReadAllBytes()), ZipArchiveMode.Read);
        int count = 0;
        List<string> misses = [];
        foreach (IGrouping<string, JsonElement> deck in cases.RootElement.GetProperty("cases").EnumerateArray().GroupBy(static item => item.GetProperty("deck").GetString()!))
        {
            using var content = new MemoryStream();
            using (Stream entry = archive.GetEntry(deck.Key + ".pptx")!.Open())
            {
                entry.CopyTo(content);
            }

            using var presentation = Presentation.Load(content.ToArray());
            foreach (JsonElement item in deck)
            {
                ChartLayout layout = presentation.Slides[item.GetProperty("slide").GetInt32() - 1].Shapes.Shapes.OfType<ChartShape>().Single().GetActualLayout();
                foreach (JsonProperty axis in item.GetProperty("axes").EnumerateObject())
                {
                    count++;
                    AxisRole role = axis.Name == "x" || item.GetProperty("kind").GetString() == "date" ? AxisRole.PrimaryCategory : AxisRole.PrimaryValue;
                    string expected = Text(Read(axis.Value));
                    string actual = Text(Read(layout.Axes.Single(own => own.Role == role).Scale));
                    if (actual != expected)
                    {
                        misses.Add($"{item.GetProperty("id").GetString()} {axis.Name}: {actual}, not {expected}");
                    }
                }
            }
        }

        TestContext.WriteLine($"{count - misses.Count} of {count}\n{string.Join('\n', misses)}");
        Assert.IsGreaterThanOrEqualTo(300, count);
        CollectionAssert.AreEquivalent(s_hairlines, misses, string.Join('\n', misses));
    }

    private static (double Minimum, double Maximum, double Unit, bool IsMonths) Read(JsonElement axis)
    {
        return (axis.GetProperty("minimum").GetDouble(), axis.GetProperty("maximum").GetDouble(), axis.GetProperty("majorUnit").GetDouble(), axis.TryGetProperty("majorTimeUnit", out JsonElement unit) && unit.GetString() == "months");
    }

    // The labels of the file do not tell a year from twelve months.
    private static (double Minimum, double Maximum, double Unit, bool IsMonths) Read(PowerSharp.Rendering.Charts.AxisScale scale)
    {
        return (scale.Minimum, scale.Maximum, scale.MajorUnit * (scale.MajorTimeUnit == TimeUnit.Years ? 12 : 1), scale.MajorTimeUnit is TimeUnit.Months or TimeUnit.Years);
    }

    // 12 significant digits, of the largest number: 1E-16 beside 0.1 is zero.
    private static string Text((double Minimum, double Maximum, double Unit, bool IsMonths) scale)
    {
        double grid = scale.Unit * 1e-9;
        return string.Create(CultureInfo.InvariantCulture, $"{Round(scale.Minimum)} to {Round(scale.Maximum)} by {Round(scale.Unit)}{(scale.IsMonths ? " months" : string.Empty)}");

        string Round(double value)
        {
            return Math.Abs(value) < grid ? "0" : value.ToString("G12", CultureInfo.InvariantCulture);
        }
    }

    private static string ValueScale(string[] cells)
    {
        string kind = cells[2];
        double size = Number(cells[4]);
        bool isHorizontal = kind is "coordinates-x" or "values-horizontal";
        AxisExtent extent = new(Number(cells[3]), size * 1.15, isHorizontal, size) { LabelWidth = value => Width(General(value)) * size };
        ReadOnlyMemory<double>[] series = [.. cells[6].Split(';').Select(values => (ReadOnlyMemory<double>)Numbers(values))];
        DataRange? data = kind.StartsWith("stacked", StringComparison.Ordinal) ? StackedRangeCalculator.Stacked(series, kind.EndsWith("bar", StringComparison.Ordinal))
            : kind.StartsWith("percent", StringComparison.Ordinal) ? StackedRangeCalculator.Percent(series, kind.EndsWith("bar", StringComparison.Ordinal))
            : DataRange.Of(series[0].Span);
        AxisScaleOptions options = Options(cells[5]);
        AxisScale scale = options.LogBase is null
            ? LinearAxisScaler.Scale(data, options, extent, AxisScalingParameters.Default, kind.StartsWith("coordinates", StringComparison.Ordinal) ? AxisRangeKind.Coordinates : kind.StartsWith("percent", StringComparison.Ordinal) ? AxisRangeKind.Shares : AxisRangeKind.Values)
            : LogAxisScaler.Scale(data, options, extent, AxisScalingParameters.Default);
        return string.Create(CultureInfo.InvariantCulture, $"{scale.Minimum} {scale.Maximum} {scale.MajorUnit} {scale.MinorUnit}");
    }

    private static string DateScale(string[] cells)
    {
        double size = Number(cells[4]);
        AxisScale scale = DateAxisScaler.Scale(Numbers(cells[6]), AxisScaleOptions.Automatic, new AxisExtent(Number(cells[3]), Number(cells[5]) * size, true, size), default, AxisScalingParameters.Default);
        return string.Create(CultureInfo.InvariantCulture, $"{scale.MajorUnit} {Letter(scale.MajorTimeUnit)} {Letter(scale.BaseTimeUnit)}");
    }

    private static char Letter(TimeUnit? unit)
    {
        return unit switch { TimeUnit.Days => 'd', TimeUnit.Months => 'm', TimeUnit.Years => 'y', _ => '-' };
    }

    private static AxisScaleOptions Options(string text)
    {
        AxisScaleOptions options = new();
        foreach (string item in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] pair = item.Split('=');
            double value = Number(pair[1]);
            options = pair[0] switch
            {
                "min" => options with { Minimum = value },
                "max" => options with { Maximum = value },
                "major" => options with { MajorUnit = value },
                "minor" => options with { MinorUnit = value },
                "log" => options with { LogBase = value },
                _ => throw new InvalidDataException(item),
            };
        }

        return options;
    }

    // Numbers agree to a thousand-millionth of the largest one: the table has 12 digits.
    private static bool Matches(string expected, string actual)
    {
        string[] left = expected.Split(' ');
        string[] right = actual.Split(' ');
        double tolerance = left.Max(cell => double.TryParse(cell, CultureInfo.InvariantCulture, out double value) ? Math.Abs(value) : 0) * 1e-9;
        for (int i = 0; i < left.Length; i++)
        {
            bool isNumber = double.TryParse(left[i], CultureInfo.InvariantCulture, out double value);
            if (isNumber ? !(Math.Abs(value - Number(right[i])) <= tolerance) : left[i] != right[i])
            {
                return false;
            }
        }

        return left.Length == right.Length;
    }

    // The number format General and the advance widths of Arial in em.
    private static string General(double value)
    {
        double size = Math.Abs(value);
        string format = size >= 1e11 || size is > 0 and < 1e-9 ? "0.#####E+00" : size >= 1e10 ? "0" : "0.##########";
        return (size is >= 1 and < 1e10 ? Math.Round(value, 9 - (int)Math.Log10(size)) : value).ToString(format, CultureInfo.InvariantCulture);
    }

    private static double Width(string text)
    {
        return text.Sum(letter => letter switch { '.' => 0.278, '-' => 0.333, 'E' => 0.667, '+' => 0.584, _ => 0.556 });
    }

    private static double[] Numbers(string text)
    {
        return [.. text.Split(' ').Select(Number)];
    }

    private static double Number(string text)
    {
        return double.Parse(text, CultureInfo.InvariantCulture);
    }
}
