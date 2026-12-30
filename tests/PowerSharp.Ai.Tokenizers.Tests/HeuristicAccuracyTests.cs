// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tokenizers.Tests;

/// <summary>The estimate that PowerSharp makes without a vocabulary, compared with exact counts on the token corpus (T39.20.02, FR-AIS-154, FR-AIX-013).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-154")]
[Requirement("FR-AIX-013")]
public sealed class HeuristicAccuracyTests
{
    private const double MaxAggregateError = 0.15;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(TokenEncoding.R50kBase)]
    [DataRow(TokenEncoding.Cl100kBase)]
    [DataRow(TokenEncoding.O200kBase)]
    [Timeout(TestTimeouts.Slow)]
    public void Corpus_EstimateIsWithinFifteenPercentOfTheExactCount(TokenEncoding encoding)
    {
        BpeTokenEstimator exact = Vocabularies.Estimator(encoding);
        SortedDictionary<string, (long Estimate, long Exact)> scripts = new(StringComparer.Ordinal);
        List<double> errors = [];
        List<string> wrong = [];
        foreach (Vocabularies.CorpusFile file in Vocabularies.Corpus())
        {
            int[] recorded = file.Counts[Vocabularies.NameOf(encoding)];
            for (int i = 0; i < file.Samples.Length; i++)
            {
                int count = exact.Count(file.Samples[i]);
                int estimate = HeuristicTokenEstimator.Default.Count(file.Samples[i]);
                if (count != recorded[i])
                {
                    wrong.Add($"{file.Name}, sample {i + 1}: {count}, recorded {recorded[i]}");
                }

                (long Estimate, long Exact) sum = scripts.GetValueOrDefault(file.Script);
                scripts[file.Script] = (sum.Estimate + estimate, sum.Exact + count);
                errors.Add(Math.Abs(estimate - count) / (double)Math.Max(1, count));
            }
        }

        errors.Sort();
        (long Estimate, long Exact) all = (scripts.Values.Sum(static sum => sum.Estimate), scripts.Values.Sum(static sum => sum.Exact));
        var report = new StringBuilder($"{encoding}: script, estimate, exact, deviation\n");
        foreach ((string script, (long estimate, long count)) in scripts.Append(new("all", all)))
        {
            _ = report.Append(CultureInfo.InvariantCulture, $"{script}, {estimate}, {count}, {(estimate - count) / (double)count:+0.0 %;-0.0 %}\n");
        }

        _ = report.Append(CultureInfo.InvariantCulture, $"deviation of one sample: half within {errors[errors.Count / 2]:P0}, 95 % within {errors[errors.Count * 95 / 100]:P0}, worst {errors[^1]:P0}\n");
        TestContext.WriteLine(report.ToString());

        Assert.IsEmpty(wrong, string.Join('\n', wrong.Take(20)));
        Assert.IsLessThanOrEqualTo(MaxAggregateError, Math.Abs(all.Estimate - all.Exact) / (double)all.Exact, report.ToString());
    }
}
