// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Charts;

/// <summary>A row of the rule table of spec 16 section 6.17.</summary>
internal sealed class ChartRecommendationRule(string reason, Func<ChartDataShape, bool> matches, params (ChartVariant Type, double Score)[] candidates)
{
    public string Reason { get; } = reason;

    public Func<ChartDataShape, bool> Matches { get; } = matches;

    public (ChartVariant Type, double Score)[] Candidates { get; } = candidates;
}

/// <summary>The rule table, in the order in which the rules add their scores. It is versioned, so that a change of a ranking is visible.</summary>
internal static class ChartRecommendationRules
{
    public const int Version = 1;

    public static IReadOnlyList<ChartRecommendationRule> Table { get; } =
    [
        new("The categories form a hierarchy.", static shape => shape.HierarchyDepth >= 2, (ChartVariant.Treemap, 0.9), (ChartVariant.Sunburst, 0.8)),
        new("One series of many values without categories is a distribution.", static shape => shape.IsDistribution, (ChartVariant.Histogram, 0.9), (ChartVariant.BoxAndWhisker, 0.7)),
        new("Every point has an X value, a value and a size.", static shape => shape.HasXYPairs && shape.HasSizes, (ChartVariant.Bubble, 0.95)),
        new("The X values are numbers.", static shape => shape.HasXYPairs && !shape.HasSizes, (ChartVariant.ScatterWithMarkers, 0.9)),
        new("The X values are numbers in rising order.", static shape => shape.HasXYPairs && !shape.HasSizes && shape.IsXSorted, (ChartVariant.ScatterWithStraightLines, 0.7)),
        new("The categories are more than six dates.", static shape => shape.CategoryKind == ChartCategoryKind.Date && shape.PointCount > 6, (ChartVariant.Line, 0.9), (ChartVariant.Area, 0.6)),
        new(
            "One series shows the shares of a whole in few categories.",
            static shape => shape.IsPartToWhole && shape.SeriesCount == 1 && shape.PointCount <= 7 && !shape.HasNegativeValues,
            (ChartVariant.Pie, 0.8),
            (ChartVariant.Doughnut, 0.7)),
        new("The series show the shares of a whole in every category.", static shape => shape.IsPartToWhole && shape.SeriesCount > 1, (ChartVariant.StackedColumn, 0.8), (ChartVariant.PercentStackedColumn, 0.7)),
        new("The category labels are long.", static shape => shape.CategoryKind == ChartCategoryKind.Text && shape.AverageLabelCharacters > 15, (ChartVariant.ClusteredBar, 0.85)),
        new("The categories are texts.", static shape => shape.CategoryKind == ChartCategoryKind.Text && shape.AverageLabelCharacters <= 15, (ChartVariant.ClusteredColumn, 0.85), (ChartVariant.ClusteredBar, 0.7)),
        new("The values are changes that add up.", static shape => shape.IsCumulative, (ChartVariant.Waterfall, 0.9)),
        new("The values fall from stage to stage.", static shape => shape.IsDecreasingStages, (ChartVariant.Funnel, 0.8)),
        new(
            "Two series differ in magnitude by more than a factor of 100, so that one needs a secondary axis.",
            static shape => shape.SeriesCount == 2 && shape.MagnitudeRatio > 100,
            (ChartVariant.Combination, 0.6)),
    ];
}
