// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Conformance.Charts;

/// <summary>FR-CHM-233: a chart that went from a classic type to an extended one, or the other way, is valid.</summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("FR-CHM-233")]
public sealed class TypeConversionConformanceTests
{
    public static IEnumerable<object[]> Extended => ChartTypes.All.Where(static type => type is not (ChartVariant.Combination or ChartVariant.Unknown) && ChartTypes.GetTraits(type).IsExtended).Select(static type => new object[] { type });

    [TestMethod]
    [DynamicData(nameof(Extended))]
    public void AChangedChart_IsValid(ChartVariant type)
    {
        foreach ((ChartVariant from, ChartVariant to) in new[] { (ChartVariant.LineWithMarkers, type), (ChartVariant.Pie, type), (type, ChartVariant.ClusteredColumn3D), (type, ChartVariant.ScatterWithMarkers), (type, ChartVariant.Waterfall) })
        {
            NewChartSeries[] series = ChartTypes.GetTraits(from).MaxSeries == 1 ? [new("North", [1, 2])] : [new("North", [1, 2]), new("South", [3, 4])];
            using Presentation presentation = ChartScenarios.New(from, new NewChartData(series) { Levels = [["a", "b"]] });
            using var loaded = Presentation.Load(new System.IO.MemoryStream(ChartScenarios.Save(presentation)));
            _ = ChartScenarios.ChartOf(loaded).SetType(to);

            SchemaAssert.Valid(ChartScenarios.ToPrintedSchema(ChartScenarios.Save(loaded)), message: from + " to " + to);
        }
    }
}
